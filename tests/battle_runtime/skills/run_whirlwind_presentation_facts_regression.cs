using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_whirlwind_presentation_facts_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            foreach (int count in new[] { 1, 3, 6 }) foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
                {
                    using var f = new Fixture(); Vector2I direction = BattleFacingRules.Direction(facing);
                    using var batch = f.Execute(f.Actor.GetAnchorCoord() + direction * count);
                    var fact = Fact(batch);
                    _test.Eq(fact.Steps.Count(s => s.Moved), count, "捕获每个真实进格，包括空路。");
                    _test.True(fact.Steps.All(s => s.AttackExecuted), "空路仍包含实际执行的范围阶段。");
                    _test.Eq(fact.Steps[^1].SourceAtEntry.Anchor, f.Actor.GetAnchorCoord(), "最终进格与正式状态一致。");
                    _test.Eq(BattlePresentationDeltaFactory.Create(batch).ActionPresentations.Single().As<BattlePathSweepPresentation>(), fact, "公共delta保留同一不可变事实。");
                    Vector2I original = fact.SourceBefore.Anchor; f.Actor.SetAnchorCoord(Vector2I.Zero);
                    _test.Eq(fact.SourceBefore.Anchor, original, "源快照不受后续live变更污染。");
                }
            TestContacts(); TestBlocked(); TestPushAndLocked(); TestClip(); TestTerrainBeforeSweep(); TestLargeSourceAndFinisher();
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        finally { RequestTestExit(_test.Finish("Whirlwind presentation facts regression")); }
    }
    private BattlePathSweepPresentation Fact(
        BattleEventBatch batch,
        int expectedPresentationCount = 1
    )
    {
        _test.Eq(batch.ActionPresentations.Count, expectedPresentationCount, $"聚合内部动作而非重复排队。{string.Join(" | ", batch.LogLinesTyped)}");
        BattlePathSweepPresentation[] facts = batch.ActionPresentations
            .OfType<BattlePathSweepPresentation>()
            .ToArray();
        _test.Eq(facts.Length, 1, "每次旋风斩命令只发布一个路径旋斩事实。");
        return facts.Single();
    }
    private void TestContacts()
    {
        foreach (string branch in new[] { "hit", "miss", "shield", "critical", "kill" })
        {
            using var f = new Fixture();
            f.Target.SetAnchorCoord(new(8, 8)); f.Target.SetBodySizeProjection(BattleUnitState.BodySizeLarge); f.Install();
            if (branch == "shield") f.Target.ReplaceShieldStateTyped(500, 500, 100, "test", f.Target.unit_id, "test");
            if (branch == "kill") f.Target.SetCurrentHp(1);
            ComboStrikePresentationFixture.Configure(f.Runtime, branch == "miss" ? 0 : 100, branch == "critical");
            using var batch = f.Execute(new(10, 7)); var fact = Fact(batch); var hits = fact.Steps.SelectMany(s => s.Contacts).ToArray();
            _test.Eq(hits.Length, branch == "kill" ? 1 : 2, "大目标每步去重，跨步重复；击杀后停止受击。");
            _test.True(hits.All(h => h.Hit == (branch != "miss")), "命中来自真实解析。");
            if (branch == "shield") _test.True(hits.All(h => h.HpDamage == 0 && h.ShieldAbsorbed > 0), "护盾吸收与HP独立。");
            if (branch == "critical") _test.True(hits[0].Critical, "保留真实暴击。");
            if (branch == "kill") _test.False(fact.UnitsAfter.Single(u => u.UnitId == f.Target.unit_id).IsAlive, "倒地保留到接触之后。");
            foreach (var step in fact.Steps)
                _test.Eq(step.Contacts.Select(c => c.TargetBefore.UnitId).Distinct().Count(), step.Contacts.Count, "同一步不按占格重复攻击。");
        }
    }
    private void TestBlocked()
    {
        foreach (int open in new[] { 0, 2 })
        {
            using var f = new Fixture(); f.State.GetCell(new(8 + open, 7)).SetBaseHeight(8);
            f.State.RebuildCellColumns(); f.State.MarkRuntimeEdgesDirty();
            using var batch = f.Execute(new(12, 7)); var fact = Fact(batch);
            _test.Eq(fact.Steps.Count(s => s.Moved), open, "只记录成功步骤。");
            _test.False(fact.Steps[^1].AttackExecuted, "未进格不能补旋斩。");
            _test.True(fact.StopReason.Length > 0, "记录真实停止原因。");
        }
        using (var f = new Fixture())
        {
            f.State.GetCell(new(9, 7)).terrain_effect_ids.Add("trap_test");
            using var batch = f.Execute(new(12, 7)); var fact = Fact(batch);
            _test.Eq(fact.Steps.Count(s => s.Moved), 2, "陷阱在真实第二格停止。");
            _test.True(fact.Steps[^1].AttackExecuted, "普通陷阱保留该格已经发生的AOE。");
        }
    }
    private void TestPushAndLocked()
    {
        using var f = new Fixture(); f.Target.SetAnchorCoord(new(8, 7)); f.Install();
        f.Actor.SetFacing(BattleFacing.North);
        f.Actor.SetStatusEffect(new BattleStatusEffectState { status_id = "facing_locked", lock_facing = true, stacks = 1, duration = 100 });
        using var batch = f.Execute(new(10, 7)); var fact = Fact(batch);
        var step = fact.Steps[0];
        _test.True(step.Before.Single(u => u.UnitId == f.Target.unit_id).Anchor != step.BeforeMove.Single(u => u.UnitId == f.Target.unit_id).Anchor, "推挤事实在进格之前。");
        _test.True(fact.Steps.Where(s => s.Moved).All(s => s.SourceAtEntry.Facing == BattleFacing.North), "旋转表现不能改变锁定防御朝向。");
    }
    private void TestClip()
    {
        using var f = new Fixture(); f.Target.SetAnchorCoord(new(8, 8)); f.Install();
        var barrier = new BattleBarrierInstanceState
        {
            BarrierInstanceId = "whirl_test_barrier",
            ProfileId = "test",
            DisplayName = "test",
            SourceUnitId = "barrier_owner",
            AnchorCoord = f.Target.GetAnchorCoord(),
            RadiusCells = 0,
            AreaPattern = "diamond",
            RemainingTu = 100,
            CatchAllProjectedEffects = true
        };
        barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "test", DisplayName = "test" } }); f.State.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        using var batch = f.Execute(new(9, 7)); var fact = Fact(batch, 2);
        BattleBarrierPresentation[] barrierFacts = batch.ActionPresentations
            .OfType<BattleBarrierPresentation>()
            .ToArray();
        _test.Eq(barrierFacts.Length, 1, "屏障裁剪额外发布一次独立阻挡反馈。");
        BattleBarrierPresentation barrierFact = barrierFacts.Single();
        _test.Eq(barrierFact.Kind, BattleBarrierPresentationKind.Blocked, "裁剪反馈保留阻挡类型。");
        _test.True(barrierFact.IsGroundContact, "路径范围裁剪标记为地面效果接触。");
        _test.False(barrierFact.PassageFrom.HasValue || barrierFact.PassageTo.HasValue, "范围裁剪不是单位跨界事实。");
        _test.Eq(fact.BarrierInteractions.Count, 0, "路径事实只嵌入单位跨界，不重复嵌入独立范围裁剪反馈。");
        _test.True(fact.Steps.SelectMany(s => s.Cells).Any(c => !c.Allowed), "保存权威屏障裁剪格。");
        _test.Eq(f.Target.GetCurrentHp(), 500, "被裁剪目标没有虚假命中。");
    }
    private void TestTerrainBeforeSweep()
    {
        using var f = new Fixture();
        f.State.GetCell(new(9, 7)).timed_terrain_effects.Add(new BattleTerrainEffectState
        {
            field_instance_id = "whirl_tripwire",
            effect_id = "tripwire",
            effect_type = "status",
            terrain_contact_mode = "interrupt_movement_on_failed_save",
            terrain_remaining_effective_triggers = 1,
            contact_save_dc = 99,
            contact_save_ability = "agility",
            contact_save_tag = "movement",
            target_team_filter = "any",
            remaining_tu = 100,
        });
        f.Runtime._terrain_effect_system.ConfigureMovementContactSaveRollOverridesForTests(new[] { 1 });
        using var batch = f.Execute(new(12, 7)); var fact = Fact(batch);
        _test.Eq(fact.Steps.Count(s => s.Moved), 2, "地形接触中断仍保存已经完成的第二次进格。");
        _test.True(fact.Steps[0].AttackExecuted, "第一格AOE仍保留。");
        _test.False(fact.Steps[1].AttackExecuted, "进格后被绊索拦停，不补该格AOE。");
        _test.Eq(fact.StopReason, "terrain_contact", "保留真实地形停止原因。");
    }
    private void TestLargeSourceAndFinisher()
    {
        using var f = new Fixture();
        f.Actor.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
        f.Target.SetBodySizeProjection(BattleUnitState.BodySizeGargantuan);
        f.Target.SetAnchorCoord(new(9, 9)); f.Install();
        f.State.GetCell(new(10, 9)).SetBaseHeight(1);
        using var batch = f.Execute(new(12, 7)); var fact = Fact(batch);
        _test.Eq(fact.SourceBefore.Footprint, new Vector2I(2, 2), "大施术者保留完整占地。");
        _test.Eq(fact.Steps.Sum(s => s.Contacts.Count(c => c.TargetBefore.UnitId == f.Target.unit_id)), 4,
            "完整占地合并范围使同一大目标在四步各受击一次。");
        _test.True(fact.Steps.SelectMany(s => s.Cells).Any(c => c.Coord == new Vector2I(10, 9) && c.Height == 1), "保存局部高差。");
        _test.True(fact.AppliedStatuses.Any(s => s.UnitId == f.Target.unit_id && s.StatusId == new StringName("staggered")),
            "四次有效命中产生正式路径收尾踉跄事实。");
        _test.True(f.Target.HasStatusEffect("staggered"), "动画状态提示对应已结算状态。");
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor, Target;
        internal Fixture()
        {
            var skill = TestSkillDefinitionProjection.LoadSkillDefinition(WhirlwindPresentationFixture.SkillId);
            Runtime.setup(null, new Dictionary<StringName, SkillDefinition> { { skill.SkillId, skill } });
            State = BattleTestFixture.BuildFlatState("whirlwind", new(16, 16));
            Actor = WhirlwindPresentationFixture.Actor(new(7, 7));
            Target = ComboStrikePresentationFixture.Unit("whirl_target", "enemy", new(14, 14), "battle.unit.player.shield_warrior", 500);
            Install(); Runtime.SetupStateForTests(State); ComboStrikePresentationFixture.Configure(Runtime, 100);
        }
        internal void Install() => BattleTestFixture.InstallUnits(State, new[] { Actor }, new[]{Target,
            ComboStrikePresentationFixture.Unit("sentinel","enemy",new(0,0),"battle.unit.player.archer",100)});
        internal BattleEventBatch Execute(Vector2I target) => Runtime.IssueCommand(WhirlwindPresentationFixture.Command(Actor, target));
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
