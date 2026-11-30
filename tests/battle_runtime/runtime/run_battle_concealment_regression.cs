using System;
using System.Linq;
using Godot;

public partial class run_battle_concealment_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestFactionDiscoveryAndFrozenRoll();
            TestInvisibilityLocationAndExpiry();
            TestSoundSmokeAndSources();
            TestPresentationAndClone();
            TestHudConcealmentTimersAndLocation();
            TestLocalLightOverridesNight();
            TestObservedPreviewAndPathMask();
            TestFrozenReciprocalObservation();
            TestObservedLanding();
            TestBarrierPropagation();
            TestPositionObservationRefreshInvalidatesChangedBoardFacts();
            TestPositionObservationRefreshRetainsExpiryAndFootsteps();
            RequestTestExit(_test.Finish("Battle concealment regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure($"Battle concealment regression crashed: {exception}");
            RequestTestExit(_test.Finish("Battle concealment regression", 1));
        }
    }

    private void TestFactionDiscoveryAndFrozenRoll()
    {
        using var grid = new BattleGridService();
        var state = Board();
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        var actor = Unit(state, "actor", "player", new(0, 1));
        var weak = Unit(state, "weak", "red", new(4, 1));
        var strong = Unit(state, "strong", "blue", new(4, 2));
        int rolls = 0;
        var service = new BattleConcealmentService(state, grid, () => { rolls++; return 15; },
            (unit, kind) => unit == strong && kind == AbilityCheckKind.Perception ? 10 : 0);
        _test.True(service.TryHide(actor, "cloak").Attempted, "夜间无局部照明允许藏锋检定。");
        _test.True(BattleConcealmentRules.CaptureQualification(actor, "red").HiddenUndetected, "较低感知阵营没有发现。");
        _test.False(BattleConcealmentRules.CaptureQualification(actor, "blue").HiddenUndetected, "高感知阵营独立发现。");
        service.OnPositionChanged(weak);
        _test.Eq(rolls, 1, "移动重查复用原骰，不额外投骰。");
        _test.False(service.TryHide(actor, "cloak").Attempted, "同一正常行动不重复藏锋。");
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "day" }));
        service.RefreshObservations();
        _test.False(BattleConcealmentRules.CaptureQualification(actor, "red").HiddenUndetected, "明亮无遮挡会被发现。");
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        service.RefreshObservations();
        _test.False(BattleConcealmentRules.CaptureQualification(actor, "red").HiddenUndetected, "返回暗处不自动清除阵营发现。");
        service.OnAcceptedActionStart(actor);
        _test.True(service.TryHide(actor, "cloak").Attempted, "下一次正常行动可以重新隐匿。");
        _test.Eq(rolls, 2, "新尝试只追加一枚骰。");
        weak.AddVisionTagTyped("darkvision");
        service.RefreshObservations();
        _test.False(BattleConcealmentRules.CaptureQualification(actor, "red").HiddenUndetected,
            "黑暗视觉观察者将普通暗光背景按明亮处理。");
    }

    private void TestInvisibilityLocationAndExpiry()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "player", new(1, 1));
        var observer = Unit(state, "observer", "red", new(5, 1));
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.GrantInvisibility(actor, "veil", 60);
        _test.False(BattleObservationRules.CanTarget(state, grid, observer, actor), "明处隐形仍未知，不能锁定。");
        observer.SetAnchorCoord(new(2, 1));
        service.OnPositionChanged(observer);
        _test.Eq(BattleObservationRules.ResolveForFaction(state, grid, "red", actor).Kind,
            BattleObservationKind.LocatedInvisible, "近1格是定位而非揭示。");
        _test.True(BattleConcealmentRules.CaptureQualification(actor, "red").Invisible, "定位不取消不可见背刺资格。");
        observer.SetAnchorCoord(new(5, 1));
        _test.True(service.Search(observer).Executed, "主动搜索执行一次并扣1AP。");
        _test.Eq(observer.GetCurrentAp(), 2, "搜索扣除恰好1AP。");
        _test.Eq(actor.ConcealmentState.Observations["red"].SearchLocatedUntilTu, 60, "搜索定位60TU。");
        state.timeline.current_tu = 20;
        service.GrantInvisibility(actor, "veil", 60);
        _test.Eq(actor.ConcealmentState.Observations["red"].SearchLocatedUntilTu, 60, "重新影遁不刷新或清除定位。");
        state.timeline.current_tu = 60;
        service.AdvanceTime();
        _test.True(BattleConcealmentRules.IsInvisible(actor), "刷新后的隐形仍持续到80TU。");
        _test.False(BattleObservationRules.CanTarget(state, grid, observer, actor), "搜索60TU到期后不能继续远程锁定。");
        service.OnHpDamage(actor, 0);
        _test.True(BattleConcealmentRules.IsInvisible(actor), "全盾吸收不揭示。");
        service.OnHpDamage(actor, 1);
        _test.False(BattleConcealmentRules.IsInvisible(actor), "真实HP损失揭示。");
        service.GrantInvisibility(actor, "veil", 60);
        _test.True(service.DispelInvisibility(actor), "正式驱散可以解除隐形。");
    }

    private void TestSoundSmokeAndSources()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "player", new(1, 1));
        var observer = Unit(state, "observer", "red", new(3, 1));
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.GrantInvisibility(actor, "veil");
        service.EmitSound(actor, BattleSoundKind.Footstep);
        _test.True(actor.ConcealmentState.Observations["red"].LastKnownCoord == new Vector2I(1, 1), "脚步仅留下最后已知格。");
        _test.False(BattleObservationRules.CanTarget(state, grid, observer, actor), "声音不授予精确锁定。");
        service.GrantSoundSuppression(actor, "boots", 0, 0, untilNextAcceptedActionEnd: true);
        actor.SetAnchorCoord(new(1, 2));
        service.EmitSound(actor, BattleSoundKind.OrdinaryWeapon);
        _test.True(actor.ConcealmentState.Observations["red"].LastKnownCoord == new Vector2I(1, 1), "消音保留旧线索但不新增线索。");
        service.OnAcceptedActionEnd(actor);
        _test.Eq(actor.ConcealmentState.SoundSuppressions.Count, 1, "施放当次行动结束不提前失效。");
        service.OnAcceptedActionStart(actor);
        service.OnAcceptedActionEnd(actor);
        _test.Eq(actor.ConcealmentState.SoundSuppressions.Count, 0, "下一次正常行动结束清理消音。");
        state.GetCell(new(2, 2)).SetPassable(false);
        service.PlaceSmoke(actor, "tool", new(1, 2), 3);
        _test.True(BattleObservationRules.IsSmokeCell(state, new(1, 2)), "烟雾覆盖中心。");
        _test.False(BattleObservationRules.IsSmokeCell(state, new(3, 2)), "烟雾不穿过实体墙格。");
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, actor, observer), "烟雾进入统一视觉劣势查询。");
        service.RemoveSource(actor, "tool");
        _test.True(BattleObservationRules.IsSmokeCell(state, new(1, 2)), "已经扔出的烟雾不因卸装消失。");
        service.OnDeath(actor);
        _test.True(BattleObservationRules.IsSmokeCell(state, new(1, 2)), "烟雾不因施放者死亡消失。");
        state.timeline.current_tu = 60;
        service.AdvanceTime();
        _test.False(BattleObservationRules.IsSmokeCell(state, new(1, 2)), "烟雾仍在自己的绝对期限结束。");
        service.RemoveSource(actor, "veil");
        _test.False(BattleConcealmentRules.IsInvisible(actor), "来源失效解除隐形。");
    }

    private void TestPresentationAndClone()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "red", new(1, 1));
        var player = Unit(state, "player", "player", new(5, 1));
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.GrantInvisibility(actor, "veil");
        var projection = new BattleBoardSnapshotBuilder().Build(state);
        _test.True(projection.GetUnit(actor.unit_id) == null, "未知敌人不进入正式棋盘投影。");
        var copy = actor.ConcealmentState.Clone();
        service.Search(player);
        _test.False(copy.Observations.TryGetValue("player", out var prior) && prior.SearchLocatedUntilTu > 0,
            "clone没有共享定位可写状态。");
        _test.True(new BattleBoardSnapshotBuilder().Build(state).GetUnit(actor.unit_id)?.LocatedInvisible == true,
            "搜索后棋盘投影区分已定位不可见。");
    }

    private void TestHudConcealmentTimersAndLocation()
    {
        using var grid = new BattleGridService();
        using var adapter = new BattleHudAdapter();
        var state = Board();
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        var player = Unit(state, "player", "player", new(1, 1));
        var enemy = Unit(state, "secret_observer_name", "red", new(5, 1));
        state.ally_unit_ids.Add(player.unit_id);
        state.enemy_unit_ids.Add(enemy.unit_id);
        state.GetCell(player.GetAnchorCoord()).SetOccupant(player.unit_id);
        state.GetCell(enemy.GetAnchorCoord()).SetOccupant(enemy.unit_id);
        var service = new BattleConcealmentService(state, grid, () => 20);
        _test.True(service.TryHide(player, "cloak").Attempted, "HUD fixture 应正式获得隐匿。");
        service.GrantInvisibility(player, "veil");
        _test.True(service.Search(enemy).Executed, "敌方正式搜索友方隐形者。");
        service.GrantInvisibility(enemy, "enemy_veil");
        _test.True(service.Search(player).Executed, "友方正式搜索敌方隐形者。");
        state.timeline.current_tu = 20;
        service.AdvanceTime();
        var friendly = adapter.BuildHoverPreview(state, player.GetAnchorCoord(), "", "", Array.Empty<Vector2I>(), null).TargetUnit;
        _test.True(friendly?.AttributesText.Contains("隐形：剩余 40 TU") == true, "正式友方悬停使用当前战斗 TU 计算隐形剩余。");
        _test.True(friendly?.AttributesText.Contains("隐匿：剩余 100 TU") == true, "正式友方悬停显示隐匿期限。");
        _test.True(friendly?.AttributesText.Contains("被定位：1 个敌方阵营") == true
            && friendly.AttributesText.Contains("搜索定位最长剩余 40 TU"), "友方显示有效敌方定位及其期限。");
        _test.False(friendly?.AttributesText.Contains("secret_observer_name") == true, "友方状态不能透露未知观察者姓名。");
        var enemyHover = adapter.BuildHoverPreview(state, enemy.GetAnchorCoord(), "", "", Array.Empty<Vector2I>(), null).TargetUnit;
        _test.True(enemyHover?.AttributesText.Contains("被定位（隐形）") == true
            && enemyHover.AttributesText.Contains("搜索定位剩余 40 TU"), "敌方已定位不可见目标只显示我方定位状态。");
        _test.False(enemyHover?.AttributesText.Contains("隐形：剩余") == true, "敌方隐形来源真实剩余期限不能泄漏。");
        var focusStatuses = BattleHudAdapter.BuildStatusEffectSnapshots(player, state);
        _test.True(focusStatuses.Any(s => s.StatusId == "observation::invisible" && s.RemainingTu == 40)
            && focusStatuses.Any(s => s.StatusId == "observation::located" && s.RemainingTu == 40),
            "正式焦点卡与悬停应共享 typed 隐形/被定位状态快照。");
        state.timeline.current_tu = 60;
        service.AdvanceTime();
        _test.False(BattleHudAdapter.BuildStatusEffectSnapshots(player, state)
            .Any(s => s.StatusId == "observation::invisible" || s.StatusId == "observation::located"),
            "隐形和定位到期后正式 HUD 不保留过期状态。");
    }

    private void TestLocalLightOverridesNight()
    {
        using var grid = new BattleGridService();
        var state = Board();
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        var actor = Unit(state, "actor", "player", new(1, 1));
        var enemy = Unit(state, "enemy", "red", new(5, 1));
        var service = new BattleConcealmentService(state, grid, () => 20);
        _test.True(service.CanHide(actor), "真实夜间背景提供暗光。");
        state.GetCell(new(1, 1)).timed_terrain_effects.Add(new BattleTerrainEffectState
        {
            field_instance_id = "local_light", effect_id = "local_light", power = 2,
            remaining_tu = 100, effect_tags = new() { BattleLocalIlluminationRules.MoonlightEffectTag },
        });
        _test.Eq(BattleObservationRules.GetIllumination(state, grid, actor.GetAnchorCoord()),
            BattleIlluminationKind.Bright, "正式局部月光覆盖夜间背景。");
        _test.False(service.CanHide(actor), "月光覆盖且有敌方视线拒绝普通藏锋。");
        service.GrantInvisibility(actor, "veil");
        _test.True(BattleConcealmentRules.IsInvisible(actor), "局部灯光不驱散魔法隐形。");
        _test.False(BattleObservationRules.CanTarget(state, grid, enemy, actor), "远处灯光不能替代隐形搜索定位。");
    }

    private void TestObservedPreviewAndPathMask()
    {
        using var grid = new BattleGridService();
        using var movement = new BattleMovementQueryService();
        var state = Board();
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        var actor = Unit(state, "actor", "player", new(0, 1));
        var enemy = Unit(state, "enemy", "red", new(2, 1));
        state.GetCell(enemy.GetAnchorCoord()).SetOccupant(enemy.unit_id);
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.TryHide(enemy, "cloak");
        var observed = BattleObservationRules.CreateObservedPreviewState(state, grid, actor);
        _test.True(observed.GetUnit(enemy.unit_id) == null, "观察预览完全移除未知单位，AOE估值无法读取其HP或坐标。");
        _test.Eq(observed.State.GetCell(new(2, 1)).occupant_unit_id, (StringName)"", "观察预览同步移除未知占用。");
        _test.Eq(state.GetCell(new(2, 1)).occupant_unit_id, enemy.unit_id, "观察预览不改真实格占用。");
        movement.Setup(1, state, grid, (_, _, _) => 1);
        var reachable = movement.CollectReachableAnchors(actor.unit_id, actor.GetAnchorCoord(), 3);
        _test.True(reachable.Ok && reachable.Coords.Contains(new Vector2I(2, 1)), "纯移动查询不泄漏未知占用。");
        service.Reveal(enemy);
        movement.Setup(1, state, grid, (_, _, _) => 1);
        var revealed = movement.CollectReachableAnchors(actor.unit_id, actor.GetAnchorCoord(), 3);
        _test.True(revealed.Ok && !revealed.Coords.Contains(new Vector2I(2, 1)), "揭示后占用正式阻挡落点。");
    }

    private void TestFrozenReciprocalObservation()
    {
        using var grid = new BattleGridService();
        var state = Board();
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        var actor = Unit(state, "actor", "player", new(1, 1));
        var enemy = Unit(state, "enemy", "red", new(2, 1));
        var ally = Unit(state, "ally", "player", new(2, 2));
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.GrantInvisibility(actor, "veil");
        service.GrantInvisibility(ally, "ally_veil");
        service.TryHide(enemy, "cloak");
        _test.Eq(BattleObservationRules.ResolveForFaction(state, grid, "red", actor).Kind,
            BattleObservationKind.LocatedInvisible, "未知敌人仍可近身定位我方隐形者。");
        _test.Eq(BattleObservationRules.ResolveForFaction(state, grid, "red", ally).Kind,
            BattleObservationKind.LocatedInvisible, "未知敌人仍可近身定位保留的友方隐形者。");
        var first = BattleObservationRules.CreateObservedPreviewState(state, grid, actor);
        _test.True(first.GetUnit(enemy.unit_id) == null, "观察裁剪移除未知敌方观察者。");
        var second = BattleObservationRules.CreateObservedPreviewState(first.State, grid, first.GetUnit(actor.unit_id));
        _test.Eq(BattleObservationRules.ResolveForFaction(second.State, grid, "red", second.GetUnit(actor.unit_id)).Kind,
            BattleObservationKind.LocatedInvisible, "双重观察克隆保留裁剪前的反向察觉，不能凭缺失观察者获得未察觉资格。");
        first.State.TryResolveUnitReadOnly(ally.unit_id, out var borrowedAlly);
        _test.Eq(BattleObservationRules.ResolveForFaction(first.State, grid, "red", borrowedAlly).Kind,
            BattleObservationKind.LocatedInvisible, "初始裁剪后借用的友方仍保留被移除观察者的反向察觉。");
        var forked = BattleDetachedPreviewState.Fork(first.State, borrowedAlly);
        _test.Eq(BattleObservationRules.ResolveForFaction(forked.State, grid, "red", forked.GetUnit(ally.unit_id)).Kind,
            BattleObservationKind.LocatedInvisible, "按同 ID 所需单位投影的 Fork 物化借用友方的反向察觉。");
        var fullCopy = BattleDetachedPreviewState.CreateFullCopy(first.State);
        _test.Eq(BattleObservationRules.ResolveForFaction(fullCopy.State, grid, "red", fullCopy.GetUnit(ally.unit_id)).Kind,
            BattleObservationKind.LocatedInvisible, "完整拷贝物化借用友方的反向察觉。");
        var writableAlly = first.GetUnit(ally.unit_id);
        _test.Eq(BattleObservationRules.ResolveForFaction(first.State, grid, "red", writableAlly).Kind,
            BattleObservationKind.LocatedInvisible, "首次写入物化友方时继承反向察觉。");
        first.State.SetUnit(ally.DuplicateForPreview());
        first.State.TryResolveUnitReadOnly(ally.unit_id, out var replacementAlly);
        _test.Eq(BattleObservationRules.ResolveForFaction(first.State, grid, "red", replacementAlly).Kind,
            BattleObservationKind.Unknown, "同 ID 替代单位不继承被替代单位的冻结观察。");
        _test.True(actor.ConcealmentState.FrozenObservationProjection == null, "观察冻结不写回正式单位。");
        _test.True(ally.ConcealmentState.FrozenObservationProjection == null, "已物化的友方观察不写回借用的正式单位。");
    }

    private void TestObservedLanding()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "player", new(1, 1));
        var enemy = Unit(state, "enemy", "red", new(4, 1));
        state.GetCell(enemy.GetAnchorCoord()).SetOccupant(enemy.unit_id);
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.GrantInvisibility(enemy, "veil");
        _test.Eq(BattleObservationRules.GetObservedLandingBlockReason(state, grid, actor, new(4, 1), 4), "",
            "观察落点校验不提前曝光未知隐形占用。");
        _test.False(grid.CanPlaceUnit(state, actor, new(4, 1), true), "正式提交仍拒绝真实占用。");
        _test.True(BattleObservationRules.GetObservedLandingBlockReason(state, grid, actor, new(4, 3), 4).Length > 0,
            "观察落点使用曼哈顿距离，拒绝切比雪夫范围内的远对角格。");
        state.GetCell(new(2, 1)).SetPassable(false);
        _test.True(BattleObservationRules.GetObservedLandingBlockReason(state, grid, actor, new(4, 1), 4).Length > 0,
            "实体墙阻止观察落点，不因空格或隐形目标而穿墙。");
        state.GetCell(new(2, 1)).SetPassable(true);
        service.Reveal(enemy);
        _test.True(BattleObservationRules.GetObservedLandingBlockReason(state, grid, actor, new(4, 1), 4).Length > 0,
            "已经观察到的占用在提交前拒绝。");
    }

    private void TestBarrierPropagation()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "player", new(1, 1));
        var listener = Unit(state, "listener", "red", new(4, 1));
        var barrier = new BattleBarrierInstanceState
        {
            BarrierInstanceId = "smoke_sound_barrier", ProfileId = "test_barrier",
            SourceUnitId = listener.unit_id, AnchorCoord = actor.GetAnchorCoord(),
            RadiusCells = 1, AreaPattern = "diamond", RemainingTu = 60,
        };
        barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "wall", Broken = false } });
        state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.PlaceSmoke(actor, "smoke", actor.GetAnchorCoord(), 3);
        _test.True(BattleObservationRules.IsSmokeCell(state, new(2, 1)), "烟雾保留屏障内部合法范围。");
        _test.False(BattleObservationRules.IsSmokeCell(state, new(3, 1)), "烟雾不穿越正式活动屏障边界。");
        _test.False(BattleObservationRules.HasSoundPropagationPath(state, grid, actor, listener), "普通声音线索被正式屏障裁剪。");
        _test.True(BattleObservationRules.GetObservedLandingBlockReason(state, grid, actor, new(4, 1), 4).Length > 0,
            "影步不能越过正式屏障。");
    }

    private void TestPositionObservationRefreshInvalidatesChangedBoardFacts()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "player", new(1, 1));
        var observer = Unit(state, "observer", "red", new(3, 1));
        var service = new BattleConcealmentService(state, grid, () => 20);
        var positionRefresh = new BattleConcealmentService.PositionObservationRefresh();

        grid.SetBaseTerrain(state, new(2, 1), "deep_water");
        service.OnPositionChanged(actor, ordinaryFootstep: false, positionRefresh: positionRefresh);
        var memory = actor.ConcealmentState.Observations[observer.faction_id];
        _test.False(memory.LastKnownCoord.HasValue, "位置提交时，深水阻断的视线不会更新坐标记忆。");

        grid.SetBaseTerrain(state, new(2, 1), "land");
        service.AdvanceTime(positionRefresh: positionRefresh);
        _test.Eq(memory.LastKnownCoord, actor.GetAnchorCoord(), "同 TU 内打开视线会更新坐标记忆。");

        var tagRefresh = new BattleConcealmentService.PositionObservationRefresh();
        service.OnPositionChanged(actor, ordinaryFootstep: false, positionRefresh: tagRefresh);
        actor.AddCreatureTypeTagTyped("undead");
        service.AdvanceTime(positionRefresh: tagRefresh);
        _test.True(memory.KnownCreatureTypeTags.Contains((StringName)"undead"),
            "同TU内变更的生物标签不能复用过期观察记忆。");
    }

    private void TestPositionObservationRefreshRetainsExpiryAndFootsteps()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "player", new(1, 1));
        var observer = Unit(state, "observer", "red", new(3, 2));
        var service = new BattleConcealmentService(state, grid, () => 20);
        var positionRefresh = new BattleConcealmentService.PositionObservationRefresh();

        service.OnPositionChanged(actor, ordinaryFootstep: false, positionRefresh: positionRefresh);
        service.GrantInvisibility(actor, "veil", 10);
        actor.SetAnchorCoord(new(1, 2));
        _test.False(BattleObservationRules.ResolveForFaction(state, grid, observer.faction_id, actor).CanTarget,
            "脚步测试位置超出邻接定位范围。");
        service.OnPositionChanged(actor, ordinaryFootstep: true);
        _test.Eq(actor.ConcealmentState.Observations[observer.faction_id].LastKnownCoord, new Vector2I(1, 2),
            "普通脚步在移动后独立记录最新位置，不依赖位置检查缓存。");

        state.timeline.current_tu = 10;
        service.AdvanceTime(positionRefresh: positionRefresh);
        _test.False(BattleConcealmentRules.IsInvisible(actor),
            "未改动普通棋盘事实的刷新复用仍须处理到期隐形。");
    }

    private static BattleState Board()
    {
        var state = new BattleState { map_size = new(8, 5), timeline = new() { current_tu = 0 } };
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "day" }));
        for (int y = 0; y < 5; y++)
        for (int x = 0; x < 8; x++)
        {
            Vector2I coord = new(x, y);
            var cell = new BattleCellState { coord = coord };
            cell.SetBaseTerrain("land");
            state.SetCell(coord, cell);
        }
        return state;
    }

    private static BattleUnitState Unit(BattleState state, string id, string faction, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = faction, display_name = id }
            .WithCombatResourcesForTest(hp: 100, ap: 3, isAlive: true);
        unit.SetAnchorCoord(coord);
        state.SetUnit(unit);
        return unit;
    }
}
