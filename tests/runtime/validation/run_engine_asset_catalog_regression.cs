using System;
using System.Linq;
using Godot;

public partial class run_engine_asset_catalog_regression : LifecycleTestSceneTree
{
    private const string FixtureRoot =
        "res://tests/runtime/fixtures/engine_asset_catalog/";
    private static readonly StringName ValidSceneId = "test.login_scene";
    private static readonly StringName ProductionTextureId =
        "battle.terrain.marker_preview";
    private static readonly StringName ProductionItemIconId =
        "ui.item.icon.default";
    private static readonly StringName ProductionSkillIconId =
        "archer_aimed_shot";
    private static readonly StringName ProductionSceneId =
        "battle.board.prop_scene";
    private static readonly StringName ProductionShaderId =
        "ui.skill_icon.grayscale_shader";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            AssertProcessCatalogOwner();
            AssertDuplicateIdRejected();
            AssertDuplicateTargetRejected();
            AssertMissingTargetRejected();
            AssertCatalogRejected(
                FixtureRoot + "nonexistent_target_catalog.tres",
                "does not exist",
                "catalog entries pointing to missing resource paths are rejected"
            );
            AssertCatalogRejected(
                FixtureRoot + "wrong_kind_catalog.tres",
                "not Texture2D",
                "catalog entries declaring the wrong resource kind are rejected"
            );
            AssertSnapshotBuildFailureKeepsCatalogWhole();
            AssertTypedLookupOptionalAndLifecycle();
            AssertCatalogDependencySharing();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected engine asset catalog regression exception: {exception}");
        }

        RequestTestExit(_test.Finish("Engine asset catalog regression"));
    }

    private void AssertProcessCatalogOwner()
    {
        ApplicationLifetimeCoordinator coordinator =
            Root.GetNode<ApplicationLifetimeCoordinator>(
                "ApplicationLifetimeCoordinator"
            );
        EngineAssetResolver resolver = coordinator.ContentHost.EngineAssets;
        EngineAssetCatalogDef catalog = EngineAssetCatalogBootstrap.LoadAndPublish(resolver);
        _test.True(
            resolver.HasCatalogRoot,
            "process content host anchors the bootstrap engine asset catalog root"
        );
        _test.True(
            resolver.HasPublishedCatalog,
            "process content host publishes the bootstrap engine asset catalog before tests run"
        );
        _test.True(
            catalog.texture_assets != null && catalog.texture_assets.Count > 0,
            "production bootstrap deserializes all typed texture entries"
        );
        _test.True(
            catalog.scene_assets != null && catalog.scene_assets.Count == 1,
            "production bootstrap deserializes the typed scene entry"
        );
        _test.True(
            catalog.audio_assets != null && catalog.audio_assets.Count > 0,
            "production bootstrap deserializes the explicit typed audio array"
        );
        _test.True(
            catalog.shader_assets != null && catalog.shader_assets.Count == 1,
            "production bootstrap deserializes the typed shader entry"
        );
        _test.Eq(
            resolver.PublishedAssetCount,
            catalog.texture_assets.Count + catalog.scene_assets.Count
                + catalog.audio_assets.Count + catalog.shader_assets.Count,
            "production bootstrap publishes every declared engine asset"
        );
        _test.Eq(resolver.LoadedContentAssetCount, 0,
            "production content validation publishes asset metadata without loading media");
        _test.True(resolver.GetPublishedContentAssetIds<Texture2D>().Contains(ProductionTextureId),
            "production texture metadata is published under its declared kind");
        _test.True(resolver.GetPublishedContentAssetIds<Texture2D>().Contains(ProductionSkillIconId),
            "production skill icon metadata is published under its declared kind");
        _test.True(resolver.GetPublishedContentAssetIds<Texture2D>().Contains(ProductionItemIconId),
            "production item icon metadata is published under its declared kind");
        _test.True(resolver.GetPublishedContentAssetIds<PackedScene>().Contains(ProductionSceneId),
            "production scene metadata is published under its declared kind");
        _test.True(resolver.GetPublishedContentAssetIds<Shader>().Contains(ProductionShaderId),
            "production shader metadata is published under its declared kind");
        foreach (string cue in new[] { "charge", "flight", "impact", "blocked", "fizzle" })
            _test.True(resolver.GetPublishedContentAssetIds<AudioStream>().Contains(
                new StringName("battle.animation.aimed_shot_" + cue)),
                "aimed shot declares its required audio cue: " + cue);
        _test.Eq(resolver.LoadedContentAssetCount, 0,
            "typed asset discovery does not load production media");

        EngineTextureAssetEntryDef textureEntry = catalog.texture_assets.Single(
            entry => entry.asset_id == ProductionTextureId);
        _test.True(ReferenceEquals(
            resolver.ResolveContentAssetBorrowed<Texture2D>(ProductionTextureId),
            resolver.ResolveCodeAssetBorrowed<Texture2D>(textureEntry.resource_path)),
            "production content ID and canonical path share one borrowed resource");
    }

    private void AssertDuplicateIdRejected() =>
        AssertCatalogRejected(
            FixtureRoot + "duplicate_id_catalog.tres",
            "duplicate asset_id",
            "duplicate asset IDs are rejected"
        );

    private void AssertDuplicateTargetRejected() =>
        AssertCatalogRejected(
            FixtureRoot + "duplicate_target_catalog.tres",
            "same underlying resource",
            "one underlying engine asset cannot be registered under multiple IDs"
        );

    private void AssertMissingTargetRejected() =>
        AssertCatalogRejected(
            FixtureRoot + "missing_target_catalog.tres",
            "has no target",
            "catalog entries without a typed target are rejected"
        );

    private void AssertCatalogRejected(
        string fixturePath,
        string expectedMessageFragment,
        string assertionLabel
    )
    {
        int auditBaseline =
            LifecycleAuditRegistry.Shared.CaptureSnapshot().EngineAssetRootCount;
        var resolver = new EngineAssetResolver();
        Exception failure = null;
        try
        {
            resolver.LoadAndPublishCatalogBorrowed(fixturePath);
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        _test.True(failure is InvalidOperationException, assertionLabel);
        _test.True(
            failure?.Message.Contains(expectedMessageFragment, StringComparison.Ordinal) == true,
            $"{assertionLabel}: stable failure reason"
        );
        _test.True(
            resolver.HasCatalogRoot,
            $"{assertionLabel}: failed catalog remains anchored for owner cleanup"
        );
        _test.False(
            resolver.HasPublishedCatalog,
            $"{assertionLabel}: failed catalog does not publish a partial index"
        );
        _test.Eq(resolver.PublishedAssetCount, 0,
            $"{assertionLabel}: failed catalog publishes no asset IDs");
        _test.Eq(resolver.CanonicalAssetCount, 0,
            $"{assertionLabel}: catalog validation failure loads no media");
        resolver.Dispose();
        _test.Eq(
            LifecycleAuditRegistry.Shared.CaptureSnapshot().EngineAssetRootCount,
            auditBaseline,
            $"{assertionLabel}: resolver cleanup restores the process-root baseline"
        );
    }

    private void AssertSnapshotBuildFailureKeepsCatalogWhole()
    {
        LifecycleAuditSnapshot auditBaseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        var resolver = new EngineAssetResolver();
        var publication = new ContentSnapshotPublication();
        int rollbackCount = 0;
        try
        {
            resolver.LoadAndPublishCatalogBorrowed(FixtureRoot + "valid_catalog.tres");
            _test.True(
                Throws<InvalidOperationException>(() =>
                    publication.BuildAndSeal(
                        901,
                        () => throw new InvalidOperationException(
                            "injected snapshot projection failure"
                        ),
                        () => rollbackCount++,
                        _ => { },
                        _ => { }
                    )
                ),
                "snapshot projection failure propagates after catalog publication"
            );
            _test.Eq(rollbackCount, 1, "snapshot projection failure runs rollback once");
            _test.False(
                publication.IsSealed,
                "snapshot projection failure does not publish a partial snapshot"
            );
            _test.True(
                resolver.HasPublishedCatalog && resolver.PublishedAssetCount == 2,
                "snapshot projection failure leaves the independently owned catalog index whole"
            );
            _test.True(
                resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId) != null,
                "snapshot projection failure does not invalidate the published catalog lookup"
            );
        }
        finally
        {
            resolver.Dispose();
        }

        LifecycleAuditSnapshot auditAfter = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(
            auditAfter.EngineAssetRootCount,
            auditBaseline.EngineAssetRootCount,
            "snapshot build failure cleanup restores the process-root baseline"
        );
        _test.Eq(
            auditAfter.ViolationCount,
            auditBaseline.ViolationCount,
            "snapshot build failure cleanup adds no lifecycle violation"
        );
    }

    private void AssertTypedLookupOptionalAndLifecycle()
    {
        LifecycleAuditSnapshot auditBaseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        var resolver = new EngineAssetResolver();
        try
        {
            EngineAssetCatalogDef catalog = resolver.LoadAndPublishCatalogBorrowed(
                FixtureRoot + "valid_catalog.tres"
            );
            _test.True(catalog.texture_assets != null, "typed texture array is deserialized");
            _test.True(catalog.scene_assets != null, "typed scene array is deserialized");
            _test.True(catalog.audio_assets != null, "typed audio array is deserialized");
            _test.True(catalog.shader_assets != null, "typed shader array is deserialized");
            _test.Eq(resolver.PublishedAssetCount, 2, "valid catalog publishes two asset IDs");
            _test.Eq(resolver.LoadedContentAssetCount, 0, "publishing descriptors does not resolve media");
            _test.Eq(resolver.CanonicalAssetCount, 0, "publishing descriptors creates no media cache roots");
            _test.True(resolver.GetPublishedContentAssetIds<PackedScene>().SetEquals(new[] { ValidSceneId }),
                "typed discovery selects the declared scene kind");
            _test.True(resolver.GetPublishedContentAssetIds<Texture2D>().SetEquals(new[] { ProductionItemIconId }),
                "typed discovery selects the declared texture kind");
            _test.Eq(resolver.CanonicalAssetCount, 0, "typed discovery does not load media");
            _test.True(Throws<InvalidOperationException>(() =>
                resolver.ResolveContentAssetBorrowed<Texture2D>(ValidSceneId)),
                "requesting a registered asset with the wrong Resource type is rejected");
            _test.Eq(resolver.LoadedContentAssetCount, 0, "wrong-kind lookup does not load media");

            string scenePath = catalog.scene_assets[0].resource_path;
            catalog.scene_assets[0].resource_path = "res://tests/runtime/fixtures/engine_asset_catalog/does_not_exist.tres";
            PackedScene first = resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId);
            PackedScene repeated = resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId);
            _test.True(ReferenceEquals(first, repeated),
                "asset ID lookup returns the same borrowed typed Resource");
            _test.True(ReferenceEquals(first, resolver.ResolveCodeAssetBorrowed<PackedScene>(scenePath)),
                "content and code paths reuse one canonical media resource");
            _test.Eq(first.ResourcePath, scenePath,
                "published descriptors remain independent of subsequent authoring Resource mutation");
            _test.Eq(resolver.LoadedContentAssetCount, 1, "first successful content lookup records one loaded ID");
            _test.Eq(resolver.CanonicalAssetCount, 1, "repeated content and code lookups share one loaded root");
            _test.True(Throws<System.Collections.Generic.KeyNotFoundException>(() =>
                resolver.ResolveContentAssetBorrowed<PackedScene>("test.unknown")),
                "unknown asset IDs are rejected");
            _test.True(Throws<ArgumentException>(() =>
                resolver.ResolveContentAssetBorrowed<PackedScene>(default)),
                "empty required asset IDs are rejected");
            _test.True(resolver.ResolveContentAssetBorrowed<PackedScene>(default, optional: true) == null,
                "empty asset IDs return null only through the explicit optional lookup");

            resolver.Quiesce();
            _test.True(ReferenceEquals(first, resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId)),
                "loaded content lookup remains available after quiesce");
            _test.True(ReferenceEquals(first, resolver.ResolveCodeAssetBorrowed<PackedScene>(scenePath)),
                "loaded canonical code lookup remains available after quiesce");
            _test.True(Throws<InvalidOperationException>(() =>
                resolver.ResolveContentAssetBorrowed<Texture2D>(ProductionItemIconId)),
                "quiesce rejects an unloaded content asset");
            _test.True(Throws<InvalidOperationException>(() =>
                resolver.ResolveCodeAssetBorrowed<Texture2D>("res://icon.svg")),
                "quiesce rejects a new code-path engine asset load");
            _test.Eq(resolver.LoadedContentAssetCount, 1, "rejected quiesce lookup does not record another loaded ID");
            _test.Eq(resolver.CanonicalAssetCount, 1, "rejected quiesce lookup does not create another media root");
        }
        finally
        {
            resolver.Dispose();
        }
        resolver.Dispose();
        _test.Eq(resolver.PublishedAssetCount, 0, "shutdown clears the asset ID index");
        _test.Eq(resolver.LoadedContentAssetCount, 0, "shutdown clears loaded content IDs");
        _test.Eq(resolver.CanonicalAssetCount, 0, "shutdown clears canonical media roots");
        _test.False(resolver.HasCatalogRoot, "shutdown releases the catalog root");
        _test.False(resolver.HasPublishedCatalog, "shutdown invalidates catalog publication");
        _test.True(Throws<ObjectDisposedException>(() =>
            resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId)),
            "shutdown rejects later asset ID lookup");
        LifecycleAuditSnapshot auditAfter = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(auditAfter.EngineAssetRootCount, auditBaseline.EngineAssetRootCount,
            "resolver shutdown restores the process-root baseline");
        _test.Eq(auditAfter.ViolationCount, auditBaseline.ViolationCount,
            "resolver shutdown adds no lifecycle violation");
    }

    private void AssertCatalogDependencySharing()
    {
        LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        var first = new EngineAssetResolver();
        var second = new EngineAssetResolver();
        var other = new EngineAssetResolver();
        try
        {
            string path = FixtureRoot + "shared_atlas_catalog_a.tres";
            string framePath = FixtureRoot + "shared_atlas_left.tres";
            _test.False(ResourceLoader.HasCached(framePath), "fresh fixture frame has not been loaded");
            EngineAssetCatalogDef firstRoot = first.LoadAndPublishCatalogBorrowed(path);
            _test.False(ResourceLoader.HasCached(framePath), "publishing catalog metadata does not load its frame");
            _test.Eq(first.LoadedContentAssetCount, 0, "atlas catalog publication resolves no media");
            AtlasTexture left = first.ResolveContentAssetBorrowed<AtlasTexture>("test.atlas.left");
            _test.True(ResourceLoader.HasCached(framePath), "first content lookup loads its frame on demand");
            AtlasTexture right = first.ResolveContentAssetBorrowed<AtlasTexture>("test.atlas.right");
            _test.True(left.GetInstanceId() != right.GetInstanceId(), "distinct atlas frames remain distinct resources");
            _test.Eq(left.Region, new Rect2(0, 0, 4, 8), "left atlas frame retains its region");
            _test.Eq(right.Region, new Rect2(4, 0, 4, 8), "right atlas frame retains its region");
            _test.True(left.Atlas.GetInstanceId() == right.Atlas.GetInstanceId(),
                "distinct external atlas frames share their external base texture");

            // The audit tracks one root per catalog path; release the first owner while
            // retaining its borrowed root before loading the same path again.
            first.Dispose();
            EngineAssetCatalogDef secondRoot = second.LoadAndPublishCatalogBorrowed(path);
            _test.True(firstRoot.GetInstanceId() != secondRoot.GetInstanceId(),
                "separate catalog loads retain independent roots");
            _test.True(firstRoot.texture_assets[0].GetInstanceId() != secondRoot.texture_assets[0].GetInstanceId(),
                "separate catalog loads retain independent inline entries");
            firstRoot.texture_assets.RemoveAt(0);
            _test.Eq(secondRoot.texture_assets.Count, 2, "catalog entry arrays are independent");

            EngineAssetCatalogDef otherRoot = other.LoadAndPublishCatalogBorrowed(
                FixtureRoot + "shared_atlas_catalog_b.tres"
            );
            AtlasTexture secondFrame = second.ResolveContentAssetBorrowed<AtlasTexture>("test.atlas.left");
            AtlasTexture otherFrame = other.ResolveContentAssetBorrowed<AtlasTexture>("test.atlas.left");
            _test.True(secondFrame.Atlas.GetInstanceId() == otherFrame.Atlas.GetInstanceId(),
                "different catalog owners share the external base texture");
            second.Dispose();
            AtlasTexture surviving = other.ResolveContentAssetBorrowed<AtlasTexture>("test.atlas.left");
            _test.Eq(surviving.Region, new Rect2(0, 0, 4, 8), "remaining owner resolves its frame after peer disposal");
            _test.Eq(surviving.Atlas.GetSize(), new Vector2(8, 8), "shared base remains readable after peer disposal");
            _test.True(otherRoot.texture_assets.Count == 2, "remaining catalog stays readable after peer disposal");
        }
        finally
        {
            first.Dispose();
            second.Dispose();
            other.Dispose();
        }

        LifecycleAuditSnapshot after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(after.EngineAssetRootCount, baseline.EngineAssetRootCount,
            "shared atlas catalog cleanup restores engine root baseline");
        _test.Eq(after.ViolationCount, baseline.ViolationCount,
            "shared atlas catalog cleanup adds no lifecycle violations");
    }

    private static bool Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TException)
        {
            return true;
        }
    }
}
