using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

internal sealed class EngineAssetResolver : IDisposable
{
    private sealed record AssetReference(string CanonicalPath, Type AssetType);

    private readonly string _auditId = Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, Resource> _assets = new(StringComparer.Ordinal);
    private readonly HashSet<StringName> _loadedContentIds = new();
    private IReadOnlyDictionary<StringName, AssetReference> _catalogAssets =
        new ReadOnlyDictionary<StringName, AssetReference>(new Dictionary<StringName, AssetReference>());
    private EngineAssetCatalogDef _catalogRoot;
    private string _catalogCanonicalPath = "";
    private bool _catalogPublished;
    private bool _acceptingLoads = true;
    private bool _disposed;

    internal int CanonicalAssetCount => _assets.Count;
    internal int PublishedAssetCount => _catalogAssets.Count;
    internal int LoadedContentAssetCount => _loadedContentIds.Count;
    internal bool HasCatalogRoot => _catalogRoot != null;
    internal bool HasPublishedCatalog => _catalogPublished;

    internal IReadOnlySet<StringName> GetPublishedContentAssetIds<T>() where T : Resource
    {
        ThrowIfDisposed();
        RequirePublishedCatalog();
        var result = new HashSet<StringName>();
        foreach ((StringName id, AssetReference reference) in _catalogAssets)
            if (typeof(T).IsAssignableFrom(reference.AssetType))
                result.Add(id);
        return result;
    }

    internal EngineAssetCatalogDef LoadAndPublishCatalogBorrowed(string catalogPath)
    {
        ThrowIfLoadUnavailable();
        string canonicalPath = CanonicalizeResPath(catalogPath, nameof(catalogPath));
        if (_catalogRoot != null)
        {
            if (!string.Equals(_catalogCanonicalPath, canonicalPath, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"Engine asset catalog root is already anchored at {_catalogCanonicalPath}, not {canonicalPath}.");
            if (!_catalogPublished)
                PublishCatalogIndex(_catalogRoot);
            return _catalogRoot;
        }

        // Only the catalog and its inline path descriptors are loaded here.
        EngineAssetCatalogDef loaded = ResourceLoader.Load<EngineAssetCatalogDef>(
            canonicalPath, cacheMode: ResourceLoader.CacheMode.Ignore);
        if (loaded == null)
            throw new InvalidOperationException($"Failed to load engine asset catalog root {canonicalPath}.");
        _catalogRoot = loaded;
        _catalogCanonicalPath = canonicalPath;
        LifecycleAuditRegistry.Shared.RegisterEngineAssetRoot(
            AuditPath(canonicalPath, catalog: true), loaded.GetType(), loaded);
        PublishCatalogIndex(loaded);
        return loaded;
    }

    internal void ValidateContentAssetReference<T>(StringName assetId) where T : Resource =>
        _ = GetContentReference<T>(assetId);

    internal T ResolveContentAssetBorrowed<T>(StringName assetId, bool optional = false) where T : Resource
    {
        ThrowIfDisposed();
        if (IsEmptyAssetId(assetId) && optional)
            return null;
        AssetReference reference = GetContentReference<T>(assetId);
        T asset = ResolveCanonicalPathBorrowed<T>(reference.CanonicalPath);
        _loadedContentIds.Add(assetId);
        return asset;
    }

    internal T ResolveCodeAssetBorrowed<T>(string codeOwnedPath) where T : Resource
    {
        ThrowIfDisposed();
        return ResolveCanonicalPathBorrowed<T>(CanonicalizeResPath(codeOwnedPath, nameof(codeOwnedPath)));
    }

    private AssetReference GetContentReference<T>(StringName assetId) where T : Resource
    {
        ThrowIfDisposed();
        if (IsEmptyAssetId(assetId))
            throw new ArgumentException("Engine asset ID is required.", nameof(assetId));
        if (IsPathLikeAssetId(assetId))
            throw new ArgumentException($"Engine asset ID must not be a resource path: {assetId}.", nameof(assetId));
        RequirePublishedCatalog();
        if (!_catalogAssets.TryGetValue(assetId, out AssetReference reference))
            throw new KeyNotFoundException($"Engine asset ID is not registered: {assetId}.");
        // A texture descriptor can resolve a scripted Texture2D subtype. The
        // exact runtime type is checked after its first actual load.
        if (!typeof(T).IsAssignableFrom(reference.AssetType)
            && !reference.AssetType.IsAssignableFrom(typeof(T)))
            throw new InvalidOperationException(
                $"Engine asset {assetId} is {reference.AssetType.Name}, not {typeof(T).Name}.");
        return reference;
    }

    private T ResolveCanonicalPathBorrowed<T>(string canonicalPath) where T : Resource
    {
        if (_assets.TryGetValue(canonicalPath, out Resource existing))
            return existing is T typed ? typed : throw new InvalidOperationException(
                $"Canonical engine asset {canonicalPath} was loaded as {existing.GetType().Name}, not {typeof(T).Name}.");
        ThrowIfLoadUnavailable();
        Resource loaded = ResourceLoader.Load(canonicalPath);
        if (loaded == null)
            throw new InvalidOperationException($"Failed to load canonical engine asset {canonicalPath} as {typeof(T).Name}.");
        // Anchor even a mismatched resource until teardown, so failed loads do
        // not escape the same process-owned lifetime as successful loads.
        _assets.Add(canonicalPath, loaded);
        LifecycleAuditRegistry.Shared.RegisterEngineAssetRoot(AuditPath(canonicalPath), loaded.GetType(), loaded);
        return loaded is T result ? result : throw new InvalidOperationException(
            $"Canonical engine asset {canonicalPath} is {loaded.GetType().Name}, not {typeof(T).Name}.");
    }

    internal void Quiesce()
    {
        if (!_disposed)
            _acceptingLoads = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _acceptingLoads = false;
        _catalogAssets = new ReadOnlyDictionary<StringName, AssetReference>(new Dictionary<StringName, AssetReference>());
        _loadedContentIds.Clear();
        _catalogPublished = false;
        if (_catalogRoot != null)
        {
            LifecycleAuditRegistry.Shared.ReleaseEngineAssetRoot(AuditPath(_catalogCanonicalPath, catalog: true));
            _catalogRoot = null;
            _catalogCanonicalPath = "";
        }
        foreach (string path in _assets.Keys)
            LifecycleAuditRegistry.Shared.ReleaseEngineAssetRoot(AuditPath(path));
        _assets.Clear();
    }

    private void PublishCatalogIndex(EngineAssetCatalogDef catalog)
    {
        var assets = new Dictionary<StringName, AssetReference>();
        var idsByPath = new Dictionary<string, StringName>(StringComparer.Ordinal);
        RequireArray(catalog.texture_assets, "texture");
        foreach (EngineTextureAssetEntryDef entry in catalog.texture_assets)
            RegisterEntry(entry, entry?.asset_id, entry?.resource_path, typeof(Texture2D), assets, idsByPath);
        RequireArray(catalog.scene_assets, "scene");
        foreach (EngineSceneAssetEntryDef entry in catalog.scene_assets)
            RegisterEntry(entry, entry?.asset_id, entry?.resource_path, typeof(PackedScene), assets, idsByPath);
        RequireArray(catalog.audio_assets, "audio");
        foreach (EngineAudioAssetEntryDef entry in catalog.audio_assets)
            RegisterEntry(entry, entry?.asset_id, entry?.resource_path, typeof(AudioStream), assets, idsByPath);
        RequireArray(catalog.shader_assets, "shader");
        foreach (EngineShaderAssetEntryDef entry in catalog.shader_assets)
            RegisterEntry(entry, entry?.asset_id, entry?.resource_path, typeof(Shader), assets, idsByPath);
        _catalogAssets = new ReadOnlyDictionary<StringName, AssetReference>(assets);
        _catalogPublished = true;
    }

    private static void RequireArray(object entries, string assetKind)
    {
        if (entries == null)
            throw new InvalidOperationException($"Engine asset catalog {assetKind} array is missing.");
    }

    private static void RegisterEntry(Resource entry, StringName assetId, string resourcePath, Type assetType,
        Dictionary<StringName, AssetReference> assets, Dictionary<string, StringName> idsByPath)
    {
        if (entry == null || !GodotObject.IsInstanceValid(entry))
            throw new InvalidOperationException($"Engine asset catalog {assetType.Name} entry is missing.");
        if (IsEmptyAssetId(assetId))
            throw new InvalidOperationException($"Engine asset catalog {assetType.Name} entry has no asset_id.");
        if (IsPathLikeAssetId(assetId))
            throw new InvalidOperationException($"Engine asset catalog asset_id must not be a path: {assetId}.");
        if (string.IsNullOrWhiteSpace(resourcePath))
            throw new InvalidOperationException($"Engine asset catalog {assetId} has no target resource_path.");
        if (assets.ContainsKey(assetId))
            throw new InvalidOperationException($"Engine asset catalog declares duplicate asset_id {assetId}.");
        string path = CanonicalizeResPath(resourcePath, nameof(resourcePath));
        if (idsByPath.TryGetValue(path, out StringName existingId))
            throw new InvalidOperationException(
                $"Engine asset catalog registers the same underlying resource as both {existingId} and {assetId}.");
        ValidateResourcePath(path, assetType);
        assets.Add(assetId, new AssetReference(path, assetType));
        idsByPath.Add(path, assetId);
    }

    private static void ValidateResourcePath(string path, Type assetType)
    {
        if (!ResourceLoader.Exists(path))
            throw new InvalidOperationException($"Engine asset resource does not exist: {path}.");
        string extension = System.IO.Path.GetExtension(path).TrimStart('.');
        string metadataType = null;
        if (Godot.FileAccess.FileExists(path + ".import"))
        {
            using Godot.FileAccess file = Godot.FileAccess.Open(path + ".import", Godot.FileAccess.ModeFlags.Read);
            if (file == null)
                throw new InvalidOperationException($"Cannot read engine asset import metadata: {path}.");
            while (!file.EofReached())
            {
                string line = file.GetLine();
                if (line.StartsWith("[deps]", StringComparison.Ordinal))
                    break;
                Match type = Regex.Match(line, "^type=\"([^\"]+)\"");
                if (type.Success)
                {
                    metadataType = type.Groups[1].Value;
                    break;
                }
            }
        }
        else if (string.Equals(extension, "tres", StringComparison.OrdinalIgnoreCase))
        {
            if (!Godot.FileAccess.FileExists(path))
                throw new InvalidOperationException($"Cannot read engine asset type metadata: {path}.");
            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            if (file == null)
                throw new InvalidOperationException($"Cannot read engine asset metadata: {path}.");
            Match type = Regex.Match(file.GetLine(), "^\\[gd_resource[^\\]]*\\btype=\"([^\"]+)\"");
            metadataType = type.Success ? type.Groups[1].Value : "";
        }
        if (metadataType != null)
        {
            if (!ClassDB.IsParentClass(metadataType, assetType.Name))
                throw new InvalidOperationException($"Engine asset {path} is not {assetType.Name}.");
        }
        else if (!ResourceLoader.GetRecognizedExtensionsForType(assetType.Name)
            .Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Engine asset {path} is not {assetType.Name}.");
        }
    }

    private string AuditPath(string path, bool catalog = false) =>
        $"{(catalog ? "engine-asset-catalog" : "engine-asset")}:{_auditId}:{path}";

    private void RequirePublishedCatalog()
    {
        if (!_catalogPublished)
            throw new InvalidOperationException("Engine asset catalog has not been published.");
    }

    private static bool IsEmptyAssetId(StringName assetId) =>
        assetId == null || string.IsNullOrWhiteSpace(assetId.ToString());

    private static bool IsPathLikeAssetId(StringName assetId)
    {
        string value = assetId.ToString();
        return value.Contains("://", StringComparison.Ordinal) || value.Contains('/') || value.Contains('\\');
    }

    private static string CanonicalizeResPath(string resourcePath, string parameterName)
    {
        string path = ContentPathCanonicalizer.Canonicalize(resourcePath);
        if (!path.StartsWith("res://", StringComparison.Ordinal))
            throw new ArgumentException($"Engine asset paths must use the res:// scheme: {resourcePath}.", parameterName);
        return path;
    }

    private void ThrowIfLoadUnavailable()
    {
        ThrowIfDisposed();
        if (!_acceptingLoads)
            throw new InvalidOperationException("Engine assets cannot be loaded after application quiescing begins.");
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}

internal static class ContentPathCanonicalizer
{
    internal static string Canonicalize(string resourcePath)
    {
        if (string.IsNullOrWhiteSpace(resourcePath))
            throw new ArgumentException("Resource path is required.", nameof(resourcePath));

        string normalized = resourcePath.Trim().Replace('\\', '/');
        int schemeEnd = normalized.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd <= 0)
        {
            throw new ArgumentException(
                $"Resource path must use an explicit Godot scheme: {resourcePath}",
                nameof(resourcePath)
            );
        }

        string scheme = normalized[..(schemeEnd + 3)];
        string remainder = normalized[(schemeEnd + 3)..];
        var segments = new List<string>();
        foreach (string segment in remainder.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".")
                continue;
            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    throw new ArgumentException(
                        $"Resource path escapes its scheme root: {resourcePath}",
                        nameof(resourcePath)
                    );
                }
                segments.RemoveAt(segments.Count - 1);
                continue;
            }
            segments.Add(segment);
        }

        if (segments.Count == 0)
            throw new ArgumentException($"Resource path has no target: {resourcePath}", nameof(resourcePath));
        return scheme + string.Join('/', segments);
    }
}
