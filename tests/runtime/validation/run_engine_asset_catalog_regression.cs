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
        _test.True(
            ReferenceEquals(
                resolver.ResolveContentAssetBorrowed<Texture2D>(ProductionTextureId),
                catalog.texture_assets.Single(entry => entry.asset_id == ProductionTextureId).texture
            ),
            "production texture ID resolves the catalog-owned borrowed target"
        );
        _test.True(
            ReferenceEquals(
                    resolver.ResolveContentAssetBorrowed<Texture2D>(
                        ProductionSkillIconId
                    ),
                    catalog.texture_assets.Single(entry => entry.asset_id == ProductionSkillIconId).texture
                ),
            "production skill icon ID resolves its catalog-owned borrowed texture"
        );
        _test.True(
            ReferenceEquals(
                    resolver.ResolveContentAssetBorrowed<Texture2D>(
                        ProductionItemIconId
                    ),
                    catalog.texture_assets.Single(entry => entry.asset_id == ProductionItemIconId).texture
                ),
            "production item icon ID resolves its catalog-owned borrowed texture"
        );
        _test.True(
            ReferenceEquals(
                resolver.ResolveContentAssetBorrowed<PackedScene>(ProductionSceneId),
                catalog.scene_assets[0].scene
            ),
            "production scene ID resolves the catalog-owned borrowed target"
        );
        _test.True(
            ReferenceEquals(
                resolver.ResolveContentAssetBorrowed<Shader>(ProductionShaderId),
                catalog.shader_assets[0].shader
            ),
            "production shader ID resolves the catalog-owned borrowed target"
        );
        foreach (var entry in catalog.audio_assets)
            _test.True(ReferenceEquals(resolver.ResolveContentAssetBorrowed<AudioStream>(entry.asset_id), entry.audio),
                "production audio ID resolves its catalog-owned borrowed stream: " + entry.asset_id);
        foreach (string cue in new[] { "charge", "flight", "impact", "blocked", "fizzle" })
            _test.True(resolver.ResolveContentAssetBorrowed<AudioStream>("battle.animation.aimed_shot_" + cue) != null,
                "aimed shot declares its required audio cue: " + cue);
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
        int auditBaseline =
            LifecycleAuditRegistry.Shared.CaptureSnapshot().EngineAssetRootCount;
        var resolver = new EngineAssetResolver();
        EngineAssetCatalogDef catalog = resolver.LoadAndPublishCatalogBorrowed(
            FixtureRoot + "valid_catalog.tres"
        );

        _test.True(catalog.texture_assets != null, "typed texture array is deserialized");
        _test.True(catalog.scene_assets != null, "typed scene array is deserialized");
        _test.True(catalog.audio_assets != null, "typed audio array is deserialized");
        _test.True(catalog.shader_assets != null, "typed shader array is deserialized");
        _test.Eq(resolver.PublishedAssetCount, 2, "valid catalog publishes two asset IDs");

        PackedScene first = resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId);
        PackedScene repeated = resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId);
        _test.True(
            ReferenceEquals(first, repeated),
            "asset ID lookup returns the same borrowed typed Resource"
        );
        _test.True(
            ReferenceEquals(first, catalog.scene_assets[0].scene),
            "asset ID lookup borrows the catalog-owned typed target"
        );
        _test.True(
            Throws<InvalidOperationException>(() =>
                resolver.ResolveContentAssetBorrowed<Texture2D>(ValidSceneId)
            ),
            "requesting a registered asset with the wrong Resource type is rejected"
        );
        _test.True(
            Throws<System.Collections.Generic.KeyNotFoundException>(() =>
                resolver.ResolveContentAssetBorrowed<PackedScene>("test.unknown")
            ),
            "unknown asset IDs are rejected"
        );
        _test.True(
            Throws<ArgumentException>(() =>
                resolver.ResolveContentAssetBorrowed<PackedScene>(default)
            ),
            "empty required asset IDs are rejected"
        );
        _test.True(
            resolver.ResolveContentAssetBorrowed<PackedScene>(default, optional: true) == null,
            "empty asset IDs return null only through the explicit optional lookup"
        );

        resolver.Quiesce();
        _test.True(
            ReferenceEquals(
                first,
                resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId)
            ),
            "published asset ID lookup remains available after quiesce"
        );
        _test.True(
            Throws<InvalidOperationException>(() =>
                resolver.ResolveCodeAssetBorrowed<PackedScene>(
                    "res://scenes/main/login_screen.tscn"
                )
            ),
            "quiesce rejects a new code-path engine asset load"
        );

        resolver.Dispose();
        resolver.Dispose();
        _test.Eq(resolver.PublishedAssetCount, 0, "shutdown clears the asset ID index");
        _test.False(resolver.HasCatalogRoot, "shutdown releases the catalog root");
        _test.False(resolver.HasPublishedCatalog, "shutdown invalidates catalog publication");
        _test.True(
            Throws<ObjectDisposedException>(() =>
                resolver.ResolveContentAssetBorrowed<PackedScene>(ValidSceneId)
            ),
            "shutdown rejects later asset ID lookup"
        );
        _test.Eq(
            LifecycleAuditRegistry.Shared.CaptureSnapshot().EngineAssetRootCount,
            auditBaseline,
            "resolver shutdown restores the process-root baseline"
        );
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
            EngineAssetCatalogDef firstRoot = first.LoadAndPublishCatalogBorrowed(path);
            AtlasTexture left = first.ResolveContentAssetBorrowed<AtlasTexture>("test.atlas.left");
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
