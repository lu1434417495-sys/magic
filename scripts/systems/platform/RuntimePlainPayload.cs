using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

internal static class RuntimePlainPayload
{
    // A child path is materialized only for a container owner or an error diagnostic.
    private readonly struct ProjectionPath
    {
        private readonly string _parent;
        private readonly string _key;
        private readonly StringName _nameKey;
        private readonly int _index;
        private readonly byte _kind;

        private ProjectionPath(string parent, string key, StringName nameKey, int index, byte kind)
        {
            _parent = parent;
            _key = key;
            _nameKey = nameKey;
            _index = index;
            _kind = kind;
        }

        internal static ProjectionPath Child(string parent, string key) => new(parent, key, null, 0, 1);
        internal static ProjectionPath Child(string parent, StringName key) => new(parent, null, key, 0, 2);
        internal static ProjectionPath Child(string parent, int index) => new(parent, null, null, index, 3);
        public static implicit operator ProjectionPath(string path) => new(path, null, null, 0, 0);

        public override string ToString() => _kind switch
        {
            1 => $"{_parent}.{_key}",
            2 => $"{_parent}.{_nameKey}",
            3 => $"{_parent}[{_index}]",
            _ => _parent,
        };
    }

    // Only immutable text Variants are shared, and only during one projection call.
    // Native containers copy the Variant value on insertion, so this cache can close
    // before the returned container lease is consumed.
    private sealed class ProjectionCache : System.IDisposable
    {
        private readonly Dictionary<string, Variant> _values = new(System.StringComparer.Ordinal);

        internal Variant Get(string text)
        {
            if (_values.TryGetValue(text, out Variant cached))
                return cached;
            using var name = new StringName(text);
            Variant value = Variant.From(name);
            try
            {
                _values.Add(text, value);
                return value;
            }
            catch
            {
                value.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            foreach (Variant value in _values.Values)
                value.Dispose();
            _values.Clear();
        }
    }

    internal static GodotProjectionLease<GDictionary> ProjectDictionaryLease(
        IReadOnlyDictionary<string, object> source,
        string ownerId,
        LifetimeDomain domain,
        string reason,
        bool minimizeStrings = false
    )
    {
        using ProjectionCache strings = minimizeStrings ? new ProjectionCache() : null;
        GDictionary root = new();
        GodotProjectionLease<GDictionary> lease =
            GodotProjectionLease<GDictionary>.CreateOwnedRoot(
                root,
                ownerId,
                domain,
                reason
            );
        try
        {
            PopulateOwnedDictionary(lease, root, source, reason, minimizeStrings, strings);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    internal static GodotProjectionLease<GArray> ProjectArrayLease(
        IReadOnlyList<object> source,
        string ownerId,
        LifetimeDomain domain,
        string reason,
        bool minimizeStrings = false
    )
    {
        using ProjectionCache strings = minimizeStrings ? new ProjectionCache() : null;
        GArray root = new();
        GodotProjectionLease<GArray> lease =
            GodotProjectionLease<GArray>.CreateOwnedRoot(
                root,
                ownerId,
                domain,
                reason
            );
        try
        {
            if (source != null)
            {
                for (int index = 0; index < source.Count; index++)
                {
                    root.Add(
                        ProjectOwnedValue(
                            lease,
                            source[index],
                            ProjectionPath.Child(reason, index),
                            minimizeStrings,
                            strings
                        )
                    );
                }
            }
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    internal static GodotProjectionLease<GArray> ProjectDictionaryArrayLease(
        IEnumerable<IReadOnlyDictionary<string, object>> source,
        string ownerId,
        LifetimeDomain domain,
        string reason,
        bool minimizeStrings = false
    )
    {
        using ProjectionCache strings = minimizeStrings ? new ProjectionCache() : null;
        GArray root = new();
        GodotProjectionLease<GArray> lease =
            GodotProjectionLease<GArray>.CreateOwnedRoot(root, ownerId, domain, reason);
        try
        {
            if (source != null)
            {
                int index = 0;
                foreach (IReadOnlyDictionary<string, object> entry in source)
                {
                    string childReason = ProjectionPath.Child(reason, index).ToString();
                    GDictionary dictionary = lease.Own(new GDictionary(), childReason);
                    PopulateOwnedDictionary(
                        lease,
                        dictionary,
                        entry,
                        childReason,
                        minimizeStrings,
                        strings
                    );
                    root.Add(dictionary);
                    index++;
                }
            }
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    internal static GDictionary ProjectDictionaryInto<TLeaseRoot>(
        GodotProjectionLease<TLeaseRoot> lease,
        IReadOnlyDictionary<string, object> source,
        string reason,
        bool minimizeStrings = false
    )
        where TLeaseRoot : class, System.IDisposable
    {
        System.ArgumentNullException.ThrowIfNull(lease);
        using ProjectionCache strings = minimizeStrings ? new ProjectionCache() : null;
        GDictionary dictionary = lease.Own(new GDictionary(), reason);
        PopulateOwnedDictionary(lease, dictionary, source, reason, minimizeStrings, strings);
        return dictionary;
    }

    internal static GArray ProjectArrayInto<TLeaseRoot>(
        GodotProjectionLease<TLeaseRoot> lease,
        IReadOnlyList<object> source,
        string reason,
        bool minimizeStrings = false
    )
        where TLeaseRoot : class, System.IDisposable
    {
        System.ArgumentNullException.ThrowIfNull(lease);
        using ProjectionCache strings = minimizeStrings ? new ProjectionCache() : null;
        GArray array = lease.Own(new GArray(), reason);
        if (source == null)
            return array;
        for (int index = 0; index < source.Count; index++)
        {
            array.Add(
                ProjectOwnedValue(
                    lease,
                    source[index],
                    ProjectionPath.Child(reason, index),
                    minimizeStrings,
                    strings
                )
            );
        }
        return array;
    }

    internal static Dictionary<string, object> RestoreSaveDictionary(
        GDictionary source,
        string ownerPath
    )
    {
        var result = new Dictionary<string, object>(System.StringComparer.Ordinal);
        if (source == null)
            return result;

        foreach (Variant rawKey in source.Keys)
        {
            string key = rawKey.VariantType switch
            {
                Variant.Type.String => rawKey.AsString(),
                Variant.Type.StringName => rawKey.AsStringName().ToString(),
                _ => throw new System.InvalidOperationException(
                    $"Save payload dictionary key at {ownerPath} must be String or StringName, got {rawKey.VariantType}."
                ),
            };
            if (string.IsNullOrEmpty(key))
            {
                throw new System.InvalidOperationException(
                    $"Save payload dictionary key at {ownerPath} must not be empty."
                );
            }
            if (result.ContainsKey(key))
            {
                throw new System.InvalidOperationException(
                    $"Save payload dictionary at {ownerPath} contains duplicate normalized key '{key}'."
                );
            }

            string childPath = string.IsNullOrEmpty(ownerPath) ? key : $"{ownerPath}.{key}";
            result[key] = RestoreSaveValue(source[rawKey], childPath);
        }
        return result;
    }

    internal static bool TryRestoreSaveVariantDictionary(
        Variant value,
        string ownerPath,
        out Dictionary<string, object> result
    ) => TryRestoreSaveVariantDictionary(value, ownerPath, out result, out _);

    /// <paramref name="failureDetail"/> 带出 RestoreSaveDictionary 抛出的定位信息（具体是哪个
    /// key、什么类型）。丢掉它的话上游只能报一个无法排查的 InvalidData。
    internal static bool TryRestoreSaveVariantDictionary(
        Variant value,
        string ownerPath,
        out Dictionary<string, object> result,
        out string failureDetail
    )
    {
        if (value.VariantType != Variant.Type.Dictionary)
        {
            result = new Dictionary<string, object>(System.StringComparer.Ordinal);
            failureDetail =
                $"root variant at '{ownerPath}' is {value.VariantType}, expected Dictionary";
            return false;
        }

        using GDictionary dictionary = value.AsGodotDictionary();
        try
        {
            result = RestoreSaveDictionary(dictionary, ownerPath);
            failureDetail = "";
            return true;
        }
        catch (System.InvalidOperationException exception)
        {
            result = new Dictionary<string, object>(System.StringComparer.Ordinal);
            failureDetail = exception.Message;
            return false;
        }
    }

    internal static object RestoreSaveVariantToPlain(Variant value, string ownerPath) =>
        RestoreSaveVariant(value, ownerPath);

    internal static Dictionary<string, object> NormalizeDictionary(
        GDictionary source,
        string ownerPath
    )
    {
        var result = new Dictionary<string, object>(System.StringComparer.Ordinal);
        if (source == null)
            return result;

        foreach (Variant rawKey in source.Keys)
        {
            string key = rawKey.VariantType switch
            {
                Variant.Type.String => rawKey.AsString(),
                Variant.Type.StringName => rawKey.AsStringName().ToString(),
                _ => "",
            };
            if (string.IsNullOrEmpty(key))
                continue;

            string childPath = string.IsNullOrEmpty(ownerPath) ? key : $"{ownerPath}.{key}";
            result[key] = NormalizeValue(source[rawKey], childPath);
        }
        return result;
    }

    internal static Dictionary<string, object> CloneDictionary(
        IReadOnlyDictionary<string, object> source
    )
    {
        var result = new Dictionary<string, object>(System.StringComparer.Ordinal);
        if (source == null)
            return result;

        foreach (KeyValuePair<string, object> entry in source)
        {
            if (string.IsNullOrEmpty(entry.Key))
            {
                throw new System.InvalidOperationException(
                    "Plain runtime payload clone does not accept an empty dictionary key."
                );
            }
            result[entry.Key] = CloneValue(entry.Value);
        }
        return result;
    }

    internal static object CloneValue(object value)
    {
        return value switch
        {
            null => null,
            Dictionary<string, object> dictionaryValue => CloneDictionary(dictionaryValue),
            IReadOnlyDictionary<string, object> dictionaryValue => CloneDictionary(dictionaryValue),
            List<object> listValue => CloneList(listValue),
            IReadOnlyList<object> listValue => CloneList(listValue),
            bool or byte or short or int or long or float or double or string or StringName
                or Vector2 or Vector2I or Rect2 or Rect2I or Vector3 or Vector3I
                or Transform2D or Vector4 or Vector4I or Plane or Quaternion or Aabb
                or Basis or Transform3D or Projection or Color => value,
            Variant => throw UnsupportedCloneValue(value),
            GodotObject => throw UnsupportedCloneValue(value),
            System.IDisposable => throw UnsupportedCloneValue(value),
            System.Collections.IDictionary dictionaryValue =>
                CloneStringKeyedDictionary(dictionaryValue),
            System.Collections.IEnumerable enumerableValue => CloneEnumerable(enumerableValue),
            _ => throw UnsupportedCloneValue(value),
        };
    }

    private static Dictionary<string, object> CloneStringKeyedDictionary(
        System.Collections.IDictionary source
    )
    {
        var result = new Dictionary<string, object>(System.StringComparer.Ordinal);
        if (source == null)
            return result;

        foreach (System.Collections.DictionaryEntry entry in source)
        {
            string key = entry.Key switch
            {
                string stringKey => stringKey,
                StringName stringNameKey => stringNameKey.ToString(),
                _ => throw UnsupportedCloneValue(source),
            };
            if (string.IsNullOrEmpty(key))
            {
                throw new System.InvalidOperationException(
                    "Plain runtime payload clone does not accept an empty dictionary key."
                );
            }
            if (!result.TryAdd(key, CloneValue(entry.Value)))
            {
                throw new System.InvalidOperationException(
                    $"Plain runtime payload clone contains duplicate normalized key '{key}'."
                );
            }
        }
        return result;
    }

    private static List<object> CloneList(IReadOnlyList<object> source)
    {
        var result = new List<object>();
        if (source == null)
            return result;

        for (int index = 0; index < source.Count; index++)
            result.Add(CloneValue(source[index]));
        return result;
    }

    private static List<object> CloneEnumerable(System.Collections.IEnumerable source)
    {
        var result = new List<object>();
        if (source == null)
            return result;

        foreach (object value in source)
            result.Add(CloneValue(value));
        return result;
    }

    private static System.InvalidOperationException UnsupportedCloneValue(object value) =>
        new(
            $"Plain runtime payload clone does not support value type {value?.GetType().FullName ?? "<null>"}."
        );

    internal static List<Dictionary<string, object>> NormalizeDictionaryArray(
        GArray source,
        string ownerPath
    )
    {
        var result = new List<Dictionary<string, object>>();
        if (source == null)
            return result;

        int index = 0;
        foreach (object rawValue in source)
        {
            if (TryAsDictionary(rawValue, out GDictionary dictionaryValue))
            {
                result.Add(NormalizeDictionary(dictionaryValue, $"{ownerPath}[{index}]"));
            }
            index++;
        }
        return result;
    }

    internal static List<object> NormalizeArray(GArray source, string ownerPath)
    {
        var result = new List<object>();
        if (source == null)
            return result;

        int index = 0;
        foreach (object rawValue in source)
        {
            result.Add(NormalizeValue(rawValue, $"{ownerPath}[{index}]"));
            index++;
        }
        return result;
    }

    internal static object NormalizeValue(object rawValue, string path)
    {
        if (rawValue is Variant variantValue)
            return NormalizeVariant(variantValue, path);
        if (rawValue is GDictionary dictionaryValue)
            return NormalizeDictionary(dictionaryValue, path);
        if (rawValue is GArray arrayValue)
            return NormalizeArray(arrayValue, path);
        if (rawValue is GodotObject godotObject)
        {
            throw new System.InvalidOperationException(
                $"Plain runtime payload does not accept Godot Object at {path}. type={godotObject.GetType().Name}"
            );
        }
        return rawValue;
    }

    internal static Dictionary<string, object> NormalizeDictionaryStrict(
        GDictionary source,
        string ownerPath
    )
    {
        var result = new Dictionary<string, object>(System.StringComparer.Ordinal);
        if (source == null)
            return result;

        foreach (Variant rawKey in source.Keys)
        {
            string key = rawKey.VariantType switch
            {
                Variant.Type.String => rawKey.AsString(),
                Variant.Type.StringName => rawKey.AsStringName().ToString(),
                _ => throw new System.InvalidOperationException(
                    $"Plain runtime payload dictionary key at {ownerPath} must be String or StringName, got {rawKey.VariantType}."
                ),
            };
            if (string.IsNullOrEmpty(key))
            {
                throw new System.InvalidOperationException(
                    $"Plain runtime payload dictionary key at {ownerPath} must not be empty."
                );
            }
            if (result.ContainsKey(key))
            {
                throw new System.InvalidOperationException(
                    $"Plain runtime payload dictionary at {ownerPath} contains duplicate normalized key '{key}'."
                );
            }

            string childPath = string.IsNullOrEmpty(ownerPath) ? key : $"{ownerPath}.{key}";
            result[key] = NormalizeRuntimeValueStrict(source[rawKey], childPath);
        }
        return result;
    }

    internal static List<object> NormalizeArrayStrict(GArray source, string ownerPath)
    {
        var result = new List<object>();
        if (source == null)
            return result;

        int index = 0;
        foreach (Variant rawValue in source)
        {
            result.Add(NormalizeRuntimeVariantStrict(rawValue, $"{ownerPath}[{index}]"));
            index++;
        }
        return result;
    }

    internal static object NormalizeRuntimeValueStrict(object rawValue, string path)
    {
        if (rawValue is Variant variantValue)
            return NormalizeRuntimeVariantStrict(variantValue, path);
        if (rawValue is GDictionary dictionaryValue)
            return NormalizeDictionaryStrict(dictionaryValue, path);
        if (rawValue is GArray arrayValue)
            return NormalizeArrayStrict(arrayValue, path);
        if (rawValue is GodotObject godotObject)
        {
            throw new System.InvalidOperationException(
                $"Plain runtime payload does not accept Godot Object at {path}. type={godotObject.GetType().Name}"
            );
        }
        return CloneValue(rawValue);
    }

    private static object NormalizeRuntimeVariantStrict(Variant value, string path)
    {
        switch (value.VariantType)
        {
            case Variant.Type.Nil:
                return null;
            case Variant.Type.Bool:
                return value.AsBool();
            case Variant.Type.Int:
                return value.AsInt64();
            case Variant.Type.Float:
                return value.AsDouble();
            case Variant.Type.String:
                return value.AsString();
            case Variant.Type.StringName:
                return value.AsStringName();
            case Variant.Type.Vector2I:
                return value.AsVector2I();
            case Variant.Type.Vector2:
                return value.AsVector2();
            case Variant.Type.Vector3I:
                return value.AsVector3I();
            case Variant.Type.Vector3:
                return value.AsVector3();
            case Variant.Type.Rect2:
                return value.AsRect2();
            case Variant.Type.Rect2I:
                return value.AsRect2I();
            case Variant.Type.Transform2D:
                return value.AsTransform2D();
            case Variant.Type.Vector4:
                return value.AsVector4();
            case Variant.Type.Vector4I:
                return value.AsVector4I();
            case Variant.Type.Plane:
                return value.AsPlane();
            case Variant.Type.Quaternion:
                return value.AsQuaternion();
            case Variant.Type.Aabb:
                return value.AsAabb();
            case Variant.Type.Basis:
                return value.AsBasis();
            case Variant.Type.Transform3D:
                return value.AsTransform3D();
            case Variant.Type.Projection:
                return value.AsProjection();
            case Variant.Type.Color:
                return value.AsColor();
            case Variant.Type.Dictionary:
            {
                using GDictionary dictionary = value.AsGodotDictionary();
                return NormalizeDictionaryStrict(dictionary, path);
            }
            case Variant.Type.Array:
            {
                using GArray array = value.AsGodotArray();
                return NormalizeArrayStrict(array, path);
            }
            case Variant.Type.PackedStringArray:
            {
                var result = new List<object>();
                foreach (string entry in value.AsStringArray())
                    result.Add(entry ?? "");
                return result;
            }
            case Variant.Type.Object:
                throw new System.InvalidOperationException(
                    $"Plain runtime payload does not accept Godot Object at {path}."
                );
            default:
                throw new System.InvalidOperationException(
                    $"Plain runtime payload does not support Variant type {value.VariantType} at {path}."
                );
        }
    }

    private static bool TryAsDictionary(object value, out GDictionary dictionary)
    {
        if (value is GDictionary dictionaryValue)
        {
            dictionary = dictionaryValue;
            return true;
        }
        if (value is Variant variantValue && variantValue.VariantType == Variant.Type.Dictionary)
        {
            dictionary = variantValue.AsGodotDictionary();
            return true;
        }
        dictionary = null;
        return false;
    }

    internal static object NormalizeVariant(Variant value, string path)
    {
        return value.VariantType switch
        {
            Variant.Type.Nil => null,
            Variant.Type.Bool => value.AsBool(),
            Variant.Type.Int => value.AsInt64(),
            Variant.Type.Float => value.AsDouble(),
            Variant.Type.String => value.AsString(),
            Variant.Type.StringName => value.AsStringName(),
            Variant.Type.Vector2I => value.AsVector2I(),
            Variant.Type.Vector2 => value.AsVector2(),
            Variant.Type.Rect2 => value.AsRect2(),
            Variant.Type.Rect2I => value.AsRect2I(),
            Variant.Type.Vector3I => value.AsVector3I(),
            Variant.Type.Vector3 => value.AsVector3(),
            Variant.Type.Transform2D => value.AsTransform2D(),
            Variant.Type.Vector4 => value.AsVector4(),
            Variant.Type.Vector4I => value.AsVector4I(),
            Variant.Type.Plane => value.AsPlane(),
            Variant.Type.Quaternion => value.AsQuaternion(),
            Variant.Type.Aabb => value.AsAabb(),
            Variant.Type.Basis => value.AsBasis(),
            Variant.Type.Transform3D => value.AsTransform3D(),
            Variant.Type.Projection => value.AsProjection(),
            Variant.Type.Color => value.AsColor(),
            Variant.Type.Dictionary => NormalizeDictionary(value.AsGodotDictionary(), path),
            Variant.Type.Array => NormalizeArray(value.AsGodotArray(), path),
            Variant.Type.Object => throw new System.InvalidOperationException(
                $"Plain runtime payload does not accept Godot Object at {path}."
            ),
            _ => value.ToString() ?? "",
        };
    }

    private static void PopulateOwnedDictionary<TLeaseRoot>(
        GodotProjectionLease<TLeaseRoot> lease,
        GDictionary target,
        IReadOnlyDictionary<string, object> source,
        string reason,
        bool minimizeStrings,
        ProjectionCache strings
    )
        where TLeaseRoot : class, System.IDisposable
    {
        if (source == null)
            return;

        foreach (KeyValuePair<string, object> entry in source)
        {
            if (string.IsNullOrEmpty(entry.Key))
            {
                throw new System.InvalidOperationException(
                    $"Plain projection does not accept an empty dictionary key at {reason}."
                );
            }
            Variant key = minimizeStrings
                ? strings.Get(entry.Key)
                : Variant.From(entry.Key);
            target[key] = ProjectOwnedValue(
                lease,
                entry.Value,
                ProjectionPath.Child(reason, entry.Key),
                minimizeStrings,
                strings
            );
        }
    }

    private static Variant ProjectOwnedValue<TLeaseRoot>(
        GodotProjectionLease<TLeaseRoot> lease,
        object value,
        ProjectionPath reason,
        bool minimizeStrings,
        ProjectionCache strings
    )
        where TLeaseRoot : class, System.IDisposable
    {
        switch (value)
        {
            case null:
                return default;
            case Variant variant:
                return ProjectOwnedVariant(lease, variant, reason, minimizeStrings, strings);
            case bool boolValue:
                return boolValue;
            case byte byteValue:
                return (long)byteValue;
            case short shortValue:
                return (long)shortValue;
            case int intValue:
                return intValue;
            case long longValue:
                return longValue;
            case float floatValue:
                return floatValue;
            case double doubleValue:
                return doubleValue;
            case string stringValue:
                return minimizeStrings
                    ? strings.Get(stringValue)
                    : Variant.From(stringValue);
            case StringName stringNameValue:
                return minimizeStrings
                    ? Variant.From(stringNameValue)
                    : Variant.From(stringNameValue);
            case Vector2I vector2IValue:
                return vector2IValue;
            case Vector2 vector2Value:
                return vector2Value;
            case Rect2 rect2Value:
                return rect2Value;
            case Rect2I rect2IValue:
                return rect2IValue;
            case Vector3I vector3IValue:
                return vector3IValue;
            case Vector3 vector3Value:
                return vector3Value;
            case Transform2D transform2DValue:
                return transform2DValue;
            case Vector4 vector4Value:
                return vector4Value;
            case Vector4I vector4IValue:
                return vector4IValue;
            case Plane planeValue:
                return planeValue;
            case Quaternion quaternionValue:
                return quaternionValue;
            case Aabb aabbValue:
                return aabbValue;
            case Basis basisValue:
                return basisValue;
            case Transform3D transform3DValue:
                return transform3DValue;
            case Projection projectionValue:
                return projectionValue;
            case Color colorValue:
                return colorValue;
            case IReadOnlyDictionary<StringName, int> stringNameIntMap:
            {
                string containerReason = reason.ToString();
                GDictionary dictionary = lease.Own(new GDictionary(), containerReason);
                foreach (KeyValuePair<StringName, int> entry in stringNameIntMap)
                {
                    if (entry.Key == "")
                    {
                        throw new System.InvalidOperationException(
                            $"Plain projection does not accept an empty StringName dictionary key at {reason}."
                        );
                    }
                    dictionary[entry.Key] = entry.Value;
                }
                return Variant.From(dictionary);
            }
            case IReadOnlyDictionary<StringName, object> stringNameObjectMap:
            {
                string containerReason = reason.ToString();
                GDictionary dictionary = lease.Own(new GDictionary(), containerReason);
                foreach (KeyValuePair<StringName, object> entry in stringNameObjectMap)
                {
                    if (entry.Key == "")
                    {
                        throw new System.InvalidOperationException(
                            $"Plain projection does not accept an empty StringName dictionary key at {reason}."
                        );
                    }
                    dictionary[entry.Key] = ProjectOwnedValue(
                        lease,
                        entry.Value,
                        ProjectionPath.Child(containerReason, entry.Key),
                        minimizeStrings,
                        strings
                    );
                }
                return Variant.From(dictionary);
            }
            case IReadOnlyDictionary<string, object> dictionaryValue:
            {
                string containerReason = reason.ToString();
                GDictionary dictionary = lease.Own(new GDictionary(), containerReason);
                PopulateOwnedDictionary(
                    lease,
                    dictionary,
                    dictionaryValue,
                    containerReason,
                    minimizeStrings,
                    strings
                );
                return Variant.From(dictionary);
            }
            case IReadOnlyList<object> listValue:
            {
                string containerReason = reason.ToString();
                GArray array = lease.Own(new GArray(), containerReason);
                for (int index = 0; index < listValue.Count; index++)
                {
                    array.Add(
                        ProjectOwnedValue(
                            lease,
                            listValue[index],
                            ProjectionPath.Child(containerReason, index),
                            minimizeStrings,
                            strings
                        )
                    );
                }
                return Variant.From(array);
            }
            default:
                throw new System.InvalidOperationException(
                    $"Plain projection does not support value type {value.GetType().FullName} at {reason}."
                );
        }
    }

    private static Variant ProjectOwnedVariant<TLeaseRoot>(
        GodotProjectionLease<TLeaseRoot> lease,
        Variant value,
        ProjectionPath reason,
        bool minimizeStrings,
        ProjectionCache strings
    )
        where TLeaseRoot : class, System.IDisposable
    {
        object plain = RestoreSaveVariant(value, reason);
        return ProjectOwnedValue(lease, plain, reason, minimizeStrings, strings);
    }

    private static object RestoreSaveValue(object rawValue, string path)
    {
        if (rawValue is Variant variantValue)
            return RestoreSaveVariant(variantValue, path);
        if (rawValue is GDictionary dictionaryValue)
            return RestoreSaveDictionary(dictionaryValue, path);
        if (rawValue is GArray arrayValue)
            return RestoreSaveArray(arrayValue, path);
        if (rawValue is GodotObject godotObject)
        {
            throw new System.InvalidOperationException(
                $"Save payload does not accept Godot Object at {path}. type={godotObject.GetType().Name}"
            );
        }
        return rawValue is StringName stringName ? stringName.ToString() : rawValue;
    }

    private static object RestoreSaveVariant(Variant value, ProjectionPath path)
    {
        switch (value.VariantType)
        {
            case Variant.Type.Nil:
                return null;
            case Variant.Type.Bool:
                return value.AsBool();
            case Variant.Type.Int:
                return value.AsInt64();
            case Variant.Type.Float:
                return value.AsDouble();
            case Variant.Type.String:
                return value.AsString();
            case Variant.Type.StringName:
                return value.AsStringName().ToString();
            case Variant.Type.Vector2I:
                return value.AsVector2I();
            case Variant.Type.Vector2:
                return value.AsVector2();
            case Variant.Type.Vector3I:
                return value.AsVector3I();
            case Variant.Type.Vector3:
                return value.AsVector3();
            case Variant.Type.Rect2:
                return value.AsRect2();
            case Variant.Type.Rect2I:
                return value.AsRect2I();
            case Variant.Type.Transform2D:
                return value.AsTransform2D();
            case Variant.Type.Vector4:
                return value.AsVector4();
            case Variant.Type.Vector4I:
                return value.AsVector4I();
            case Variant.Type.Plane:
                return value.AsPlane();
            case Variant.Type.Quaternion:
                return value.AsQuaternion();
            case Variant.Type.Aabb:
                return value.AsAabb();
            case Variant.Type.Basis:
                return value.AsBasis();
            case Variant.Type.Transform3D:
                return value.AsTransform3D();
            case Variant.Type.Projection:
                return value.AsProjection();
            case Variant.Type.Color:
                return value.AsColor();
            case Variant.Type.Dictionary:
            {
                using GDictionary dictionary = value.AsGodotDictionary();
                return RestoreSaveDictionary(dictionary, path.ToString());
            }
            case Variant.Type.Array:
            {
                using GArray array = value.AsGodotArray();
                return RestoreSaveArray(array, path.ToString());
            }
            case Variant.Type.Object:
                throw new System.InvalidOperationException(
                    $"Save payload does not accept Godot Object at {path}."
                );
            default:
                throw new System.InvalidOperationException(
                    $"Save payload does not support Variant type {value.VariantType} at {path}."
                );
        }
    }

    private static List<object> RestoreSaveArray(GArray source, string ownerPath)
    {
        var result = new List<object>();
        if (source == null)
            return result;
        int index = 0;
        foreach (Variant rawValue in source)
        {
            result.Add(RestoreSaveVariant(rawValue, $"{ownerPath}[{index}]"));
            index++;
        }
        return result;
    }
}
