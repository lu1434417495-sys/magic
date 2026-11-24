using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Asset contract only: the scene regression separately proves these frames reach UnitSprite.
public partial class run_battle_unit_attack_art_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            EngineAssetResolver resolver = Root.GetNode<ApplicationLifetimeCoordinator>(
                "ApplicationLifetimeCoordinator").ContentHost.EngineAssets;
            _test.True(resolver.HasCatalogRoot && resolver.HasPublishedCatalog,
                "进程启动后已经持有并发布正式资产catalog。");
            int loadedBefore = resolver.CanonicalAssetCount;
            EngineAssetCatalogDef catalog = EngineAssetCatalogBootstrap.LoadAndPublish(resolver);
            _test.True(catalog != null && !string.IsNullOrEmpty(catalog.ResourcePath),
                "动作资产所在catalog根由process engine-asset owner持有。");
            _test.True(BattleUnitFacingArt.Appearances.Contains(new StringName("battle.unit.player.greatsword_warrior")),
                "巨剑战士纳入正式动作资源检查。");
            foreach (StringName appearance in BattleUnitFacingArt.Appearances)
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>()) AssertDirection(appearance, facing, catalog, resolver);
            _test.False(BattleUnitAttackArt.TryGetFrames("test.unregistered.appearance", BattleFacing.East, out _),
                "未制作动作的外观不能冒用战士动作帧。");
            LifecycleAuditSnapshot after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(after.EngineAssetRootCount - baseline.EngineAssetRootCount,
                resolver.CanonicalAssetCount - loadedBefore,
                "首次读取只为实际使用的canonical动作资源登记根。");
            int rootsAfterLoad = after.EngineAssetRootCount;
            foreach (StringName appearance in BattleUnitFacingArt.Appearances)
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                AssertDirection(appearance, facing, catalog, resolver);
            _test.Eq(LifecycleAuditRegistry.Shared.CaptureSnapshot().EngineAssetRootCount, rootsAfterLoad,
                "重复读取动作资源不增加根。");
            _test.Eq(after.ActiveOwnerCount, baseline.ActiveOwnerCount, "读取正式动作资产不创建额外native owner。");
            _test.Eq(after.ActiveScopeCount, baseline.ActiveScopeCount, "资产检查结束后scope不增长。");
            _test.Eq(after.ActiveLeaseCount, baseline.ActiveLeaseCount, "资产检查结束后lease不增长。");
        }
        catch (Exception exception) { _test.Fail($"Battle attack artwork: {exception}"); }
        finally { RequestTestExit(_test.Finish("Battle unit attack art regression")); }
    }

    private void AssertDirection(StringName appearance, BattleFacing facing, EngineAssetCatalogDef catalog, EngineAssetResolver resolver)
    {
        _test.True(BattleUnitAttackArt.TryGetFrames(appearance, facing, out StringName[] ids),
            $"{appearance} {facing} 方向有已登记动作帧。");
        _test.Eq(ids.Length, Enum.GetValues<BattleUnitAttackPose>().Length, "每个已定义动作姿势都有对应资源。");
        BattleUnitFacingArt.TryGetFrames(appearance, out StringName[] standingIds);
        foreach (StringName standingId in standingIds)
            _test.True(BattleUnitAttackArt.TryGetFrames(standingId, facing, out StringName[] aliasIds)
                && ids.SequenceEqual(aliasIds), "使用显式四向站姿ID的同一外观也解析自身动作集。");
        var standing = EngineAssetAccess.ResolveContentAssetBorrowed<BattleUnitSpriteTexture>(standingIds[(int)facing]);
        var poses = new Dictionary<BattleUnitAttackPose, (Vector2I Size, byte[] Pixels)>();
        for (int index = 0; index < ids.Length; index++)
        {
            var pose = (BattleUnitAttackPose)index;
            BattleUnitSpriteTexture frame = EngineAssetAccess.ResolveContentAssetBorrowed<BattleUnitSpriteTexture>(ids[index]);
            _test.True(frame.Atlas != null && frame.Region.HasArea(), $"{ids[index]} 实际指向有效图集区域。");
            // Catalog descriptors resolve through the same canonical process cache.
            EngineTextureAssetEntryDef entry = catalog.texture_assets.FirstOrDefault(candidate => candidate.asset_id == ids[index]);
            _test.True(entry != null && ReferenceEquals(frame, resolver.ResolveCodeAssetBorrowed<BattleUnitSpriteTexture>(entry.resource_path)),
                $"{ids[index]} 借用process catalog实际持有的同一动作资源。");
            _test.True(ReferenceEquals(frame, resolver.ResolveContentAssetBorrowed<BattleUnitSpriteTexture>(ids[index])),
                $"{ids[index]} 重复解析沿用同一已发布动作资源，不创建副本。");
            _test.True(frame.GetWidth() > 0 && frame.GetHeight() > 0, "每张裁剪动作帧具有有效逻辑尺寸。");
            if (frame.Atlas != null)
                _test.True(new Rect2(Vector2.Zero, frame.Atlas.GetSize()).Encloses(frame.Region),
                    $"{ids[index]} 区域完整位于正式图集中。");
            using Image image = frame.GetImage();
            if (image.IsCompressed()) _test.Eq(image.Decompress(), Error.Ok, "动作图可解压以验证透明边缘与脚点。");
            image.Convert(Image.Format.Rgba8);
            foreach (Vector2 contact in new[] { frame.LeftFootContact, frame.RightFootContact })
            {
                Vector2I pixel = (Vector2I)(contact - frame.Margin.Position).Round();
                _test.True(pixel.X >= 0 && pixel.Y >= 0 && pixel.X < image.GetWidth() && pixel.Y < image.GetHeight()
                    && image.GetPixelv(pixel).A >= 0.5f, $"{ids[index]} authored脚点落在真实不透明鞋底。");
            }
            if (pose is BattleUnitAttackPose.Guard or BattleUnitAttackPose.Backswing
                or BattleUnitAttackPose.Contact or BattleUnitAttackPose.Retract)
                poses.Add(pose, (image.GetSize(), image.GetData()));
        }
        _test.False(SamePixels(poses[BattleUnitAttackPose.Backswing], poses[BattleUnitAttackPose.Contact]),
            $"{appearance}/{facing} 蓄挥和接触必须是不同人物姿势像素，不能重复同一站姿。");
        _test.False(SamePixels(poses[BattleUnitAttackPose.Contact], poses[BattleUnitAttackPose.Retract]),
            $"{appearance}/{facing} 接触和回收必须是不同人物姿势像素。");
        _test.False(SamePixels(poses[BattleUnitAttackPose.Backswing], poses[BattleUnitAttackPose.Retract]),
            $"{appearance}/{facing} 接触前和回收不是同一帧的占位重复。");
        using Image idleImage = standing.GetImage();
        if (idleImage.IsCompressed()) idleImage.Decompress();
        idleImage.Convert(Image.Format.Rgba8);
        _test.True(SamePixels(poses[BattleUnitAttackPose.Guard], (idleImage.GetSize(), idleImage.GetData())),
            $"{appearance}/{facing} 正式站姿与动作起手保持同一角色外观。");
    }

    private static bool SamePixels((Vector2I Size, byte[] Pixels) left, (Vector2I Size, byte[] Pixels) right) =>
        left.Size == right.Size && left.Pixels.AsSpan().SequenceEqual(right.Pixels);
}
