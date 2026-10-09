using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_battle_facing_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestSectorsAndAttackChecks();
            TestCloneCodecAndMutationGuard();
            TestMovement();
            TestTurnCompletion();
            TestManualPolicyCompletion();
            TestCommittedAttack();
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        RequestTestExit(_test.Finish("Battle facing regression"));
    }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100);
        unit.ControlModeKind = BattleUnitControlMode.Manual;
        unit.attribute_snapshot.SetValue("armor_class", 15);
        unit.attribute_snapshot.SetValue("base_attack_bonus", 5);
        unit.SetCurrentMovePoints(12);
        return unit;
    }

    private void TestSectorsAndAttackChecks()
    {
        foreach (BattleFacing facing in Enum.GetValues<BattleFacing>())
        {
            Vector2I front = BattleFacingRules.Direction(facing);
            Vector2I side = new(-front.Y, front.X);
            _test.Eq(BattleFacingRules.GetAttackSide(front * 5, facing), BattleAttackSide.Front, "正面方向");
            _test.Eq(BattleFacingRules.GetAttackSide(-front * 5, facing), BattleAttackSide.Rear, "背面方向");
            _test.Eq(BattleFacingRules.GetAttackSide(side, facing), BattleAttackSide.Side, "侧面方向");
            _test.Eq(BattleFacingRules.GetAttackSide(front + side, facing), BattleAttackSide.Side, "前45度边界算侧面");
            _test.Eq(BattleFacingRules.GetAttackSide(-front + side, facing), BattleAttackSide.Side, "后45度边界算侧面");
        }
        BattleUnitState attacker = Unit("a", "player", new(4, 3));
        BattleUnitState defender = Unit("d", "enemy", new(3, 3));
        using var fixture = BattleTestFixture.CreateFlatBattle("facing_ac", new(8, 8), new[] { attacker }, new[] { defender });
        using var resolver = new BattleHitResolver();
        AttackCheckInput frontCheck = resolver.BuildSkillAttackCheck(attacker, defender, null);
        attacker.SetAnchorCoord(new(3, 2));
        AttackCheckInput sideCheck = resolver.BuildSkillAttackCheck(attacker, defender, null);
        attacker.SetAnchorCoord(new(2, 3));
        AttackCheckInput rearCheck = resolver.BuildSkillAttackCheck(attacker, defender, null);
        _test.Eq(frontCheck.TargetArmorClass, 15, "正面原AC");
        _test.Eq(sideCheck.TargetArmorClass, 14, "侧击本次AC-1");
        _test.Eq(rearCheck.TargetArmorClass, 13, "背击本次AC-2");
        _test.Eq(sideCheck.RequiredRoll, frontCheck.RequiredRoll - 1, "侧击命中阈值");
        _test.Eq(rearCheck.HitRatePercent, frontCheck.HitRatePercent + 10, "背击命中率增加10个百分点");
        _test.Eq(defender.attribute_snapshot.GetValue("armor_class"), 15, "不污染真实AC");
        _test.True(resolver.FormatFateAwareAttackCheckPreview(rearCheck).Contains("背击 AC -2"), "HUD解释修正来源");
        AttackCheckInput fate = resolver.BuildFateAwareAttackCheckPreview(fixture.State, attacker, defender, rearCheck);
        _test.Eq(fate.FacingArmorClassPenalty, 2, "命运检定复制保留背击来源");
        defender.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
        attacker.SetAnchorCoord(new(3, 5));
        defender.SetFacing(BattleFacing.South);
        _test.Eq(BattleFacingRules.GetAttackSide(attacker, defender), BattleAttackSide.Front, "大体型以占地中心判定");
    }

    private void TestCloneCodecAndMutationGuard()
    {
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(5, 2));
        using var fixture = BattleTestFixture.CreateFlatBattle("facing_codec", new(8, 8), new[] { actor }, new[] { enemy });
        actor.SetFacing(BattleFacing.North);
        BattleUnitState clone = actor.DuplicateForPreview();
        _test.Eq(clone.Facing, BattleFacing.North, "单位复制保留面向");
        BattleTestFixture.DisposeBattleUnit(clone);
        using var payload = actor.ToDictionaryLease(LifetimeDomain.Request, "facing roundtrip");
        BattleUnitState restored = BattleUnitState.FromDictionary(payload.Value);
        _test.Eq(restored.Facing, BattleFacing.North, "严格codec保留面向");
        BattleTestFixture.DisposeBattleUnit(restored);
        payload.Value["facing"] = 4;
        _test.True(BattleUnitState.FromDictionary(payload.Value) == null, "codec拒绝非法方向");
        payload.Value.Remove("facing");
        _test.True(BattleUnitState.FromDictionary(payload.Value) == null, "codec不隐式迁移缺失面向");
        var context = new BattleAiContext { state = fixture.State, unit_state = actor };
        var guard = new BattleAiMutationGuard();
        _test.True(guard.Capture(context), "捕获AI只读快照");
        actor.SetFacing(BattleFacing.West);
        _test.True(guard.ValidateTyped(context).Any(s => s.Contains("facing")), "AI只读守卫识别面向写入");
    }

    private void TestMovement()
    {
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 6));
        using var fixture = BattleTestFixture.CreateFlatBattle("facing_movement", new(8, 8), new[] { actor }, new[] { enemy });
        using var batch = new BattleEventBatch();
        actor.SetFacing(BattleFacing.North);
        var path = new[] { new Vector2I(2, 2), new(3, 2), new(3, 3), new(2, 3) };
        BattleValidatedMoveExecutionResult moved = fixture.Runtime._movement_service.MoveUnitAlongValidatedPathTyped(actor, path, path[^1], batch);
        _test.True(moved.ReachedTarget, "真实路径执行成功");
        _test.Eq(actor.Facing, BattleFacing.West, "停止保留最后成功一步方向");
        _test.True(moved.ExecutedFacings.SequenceEqual(new[]
            { BattleFacing.North, BattleFacing.East, BattleFacing.South, BattleFacing.West }),
            "未锁向移动发布每一步实际方向，包含起点姿态");
        _test.True(moved.ExecutedFacingLocks.All(value => !value), "未锁向移动不伪造锁向标记");
        _test.Eq(actor.GetCurrentAp(), 2, "转向无额外AP费用");
        actor.SetFacing(BattleFacing.East);
        int retreatSteps = fixture.Runtime._movement_service.ExecuteSourceRetreat(actor, new(3, 3), Vector2I.Left, 1, batch);
        _test.Eq(retreatSteps, 1, "后撤路径实际执行");
        _test.Eq(actor.Facing, BattleFacing.East, "后撤保留原面向");
        actor.SetFacing(BattleFacing.South);
        Vector2I before = actor.GetAnchorCoord();
        var invalidPath = new[] { before, new Vector2I(-1, -1) };
        fixture.Runtime._movement_service.MoveUnitAlongValidatedPathTyped(actor, invalidPath, invalidPath[^1], batch);
        _test.Eq(actor.Facing, BattleFacing.South, "起步失败不得转向");
        fixture.Runtime._grid_service.MoveUnit(fixture.State, actor, new(2, 3));
        _test.Eq(actor.Facing, BattleFacing.South, "直接强制位移保留面向");
    }

    private void TestTurnCompletion()
    {
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 2));
        using var fixture = BattleTestFixture.CreateFlatBattle("facing_end", new(8, 8), new[] { actor }, new[] { enemy });
        BattleRuntimeModule runtime = fixture.Runtime;
        BattleState state = fixture.State;
        actor.SetStatusEffect(new BattleStatusEffectState { status_id = "turn_marker", stacks = 1, consume_after_normal_turn = true });
        using var wait = runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = actor.unit_id });
        _test.Eq(state.PhaseKind, BattlePhaseKind.ChoosingFacing, "等待进入面向选择");
        _test.True(actor.HasStatusEffect("turn_marker"), "确认前不运行回合结束效果");
        int tu = state.timeline.current_tu;
        using var paused = runtime.advance(100);
        _test.Eq(state.timeline.current_tu, tu, "选择面向期间时间冻结");
        using var invalid = runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Move, unit_id = actor.unit_id, target_coord = new(3, 2) });
        _test.Eq(actor.GetAnchorCoord(), new Vector2I(2, 2), "选择期间拒绝普通移动");
        using var cancel = runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.CancelFacing, unit_id = actor.unit_id });
        _test.Eq(state.PhaseKind, BattlePhaseKind.UnitActing, "剩余AP允许取消结束");
        _test.True(actor.HasStatusEffect("turn_marker"), "取消不结算回合效果");
        actor.SetCurrentAp(0);
        using var exhausted = runtime.advance(0);
        _test.Eq(state.PhaseKind, BattlePhaseKind.ChoosingFacing, "耗尽AP自动进入选择");
        using var deniedCancel = runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.CancelFacing, unit_id = actor.unit_id });
        _test.Eq(state.PhaseKind, BattlePhaseKind.ChoosingFacing, "耗尽AP不可取消结束");
        var confirm = new BattleCommand { CommandKind = BattleCommandKind.ConfirmFacing, unit_id = actor.unit_id, Facing = BattleFacing.North };
        var preview = runtime.PreviewCommand(confirm);
        _test.True(preview.allowed, "确认方向可以预览");
        _test.Eq(actor.Facing, BattleFacing.East, "预览不改真实面向");
        using var committed = runtime.IssueCommand(confirm);
        _test.Eq(actor.Facing, BattleFacing.North, "确认写入朝向");
        _test.Eq(state.PhaseKind, BattlePhaseKind.TimelineRunning, "确认才结束激活");
        _test.False(actor.HasStatusEffect("turn_marker"), "回合结束状态已消费");
        _test.Eq(state.timeline.current_tu, tu, "确认不额外推进TU");
        confirm.Facing = BattleFacing.West;
        using var duplicate = runtime.IssueCommand(confirm);
        _test.Eq(actor.Facing, BattleFacing.North, "重复确认不得在回合结束后再次转向");
        state.PhaseKind = BattlePhaseKind.UnitActing; state.active_unit_id = actor.unit_id;
        actor.ControlModeKind = BattleUnitControlMode.Ai;
        actor.SetCurrentAp(1);
        using var ai = runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = actor.unit_id });
        _test.Eq(actor.Facing, BattleFacing.East, "AI面对唯一敌人");
        _test.Eq(state.PhaseKind, BattlePhaseKind.TimelineRunning, "AI不等待手动选择");
        state.PhaseKind = BattlePhaseKind.UnitActing; state.active_unit_id = actor.unit_id;
        actor.ControlModeKind = BattleUnitControlMode.Manual;
        actor.SetCurrentAp(0);
        actor.SetFacing(BattleFacing.West);
        actor.SetStatusEffect(new BattleStatusEffectState { status_id = "paralyzed", stacks = 1 });
        using var controlled = runtime.advance(0);
        _test.Eq(state.PhaseKind, BattlePhaseKind.TimelineRunning, "失去行动能力不打开面向选择");
        _test.Eq(actor.Facing, BattleFacing.West, "失去行动能力不可免费转向");
    }

    private void TestManualPolicyCompletion()
    {
        BattleUnitState actor = Unit("actor", "player", new(2, 2));
        BattleUnitState enemy = Unit("enemy", "enemy", new(6, 2));
        using var fixture = BattleTestFixture.CreateFlatBattle("facing_policy", new(8, 8), new[] { actor }, new[] { enemy });
        var loop = new BattleSimExecutionLoop();
        actor.SetFacing(BattleFacing.North);
        int tu = fixture.State.timeline.current_tu;
        using var wait = loop.AdvanceStep(fixture.Runtime, fixture.State, "wait", 1);
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "自动驱动手动等待先进入选择");
        using var confirm = loop.AdvanceStep(fixture.Runtime, fixture.State, "wait", 1);
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning, "自动驱动确认默认面向不滞留");
        _test.Eq(actor.Facing, BattleFacing.North, "自动驱动手动策略保留默认面向");
        _test.Eq(fixture.State.timeline.current_tu, tu, "自动确认不推进时间");
    }

    private void TestCommittedAttack()
    {
        const string id = "facing_strike";
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(id, combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile(id,
                effects: new[] { TestSkillDefinitionProjection.BuildEffect("damage", power: 1, damageTag: "physical_blunt") },
                rangeValue: 4, rangePattern: "diamond", apCost: 1, attackResolutionMode: "fate_attack"));
        BattleUnitState actor = Unit("actor", "player", new(3, 3));
        BattleUnitState enemy = Unit("enemy", "enemy", new(2, 3));
        actor.AddKnownActiveSkill(id); actor.SetKnownSkillLevelTyped(id, 1);
        var state = BattleTestFixture.BuildFlatState("facing_attack", new(8, 8));
        BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { enemy });
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [id] = skill });
            runtime.SetupStateForTests(state);
            var miss = new FacingMissResolver();
            BattleTestFixture.ConfigureHitResolverForTests(runtime, miss);
            var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id,
                skill_id = id, skill_entry_id = BattleSkillEntryIds.KnownSkill(id), target_unit_id = enemy.unit_id };
            var preview = runtime.PreviewCommand(command);
            _test.True(preview.allowed, "非面向敌人仍可攻击: " + string.Join(" | ", preview.log_lines));
            _test.Eq(actor.Facing, BattleFacing.East, "攻击预览不转向");
            var context = new BattleAiContext { state = state, unit_state = actor, grid_service = runtime.GetGridService() };
            context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [id] = skill });
            using var scores = new BattleAiScoreService();
            scores.Setup(runtime.GetDamageResolver());
            BattleAiScoreInput frontScore = scores.BuildSkillScoreInput(context, skill, command, preview, skill.CombatProfile.EffectDefinitions);
            enemy.SetFacing(BattleFacing.West);
            var rearPreview = runtime.PreviewCommand(command);
            BattleAiScoreInput rearScore = scores.BuildSkillScoreInput(context, skill, command, rearPreview, skill.CombatProfile.EffectDefinitions);
            _test.Eq(rearScore.estimated_hit_rate_percent, frontScore.estimated_hit_rate_percent + 10,
                "AI评分使用与玩家预览相同的背击命中率");
            _test.Eq(actor.Facing, BattleFacing.East, "AI预览不转向");
            enemy.SetFacing(BattleFacing.East);
            using var batch = runtime.IssueCommand(command);
            _test.True(miss.Called, "实际命中结算已发生");
            _test.Eq(miss.SourceFacing, BattleFacing.West, "掷骰前攻击者已经转向");
            _test.Eq(actor.Facing, BattleFacing.West, "未命中也保留攻击朝向");
            _test.Eq(enemy.Facing, BattleFacing.East, "被攻击者不自动转向");
            _test.Eq(actor.GetCurrentAp(), 1, "只支付技能原有AP");
            actor.SetFacing(BattleFacing.North);
            using (runtime.EffectExecutionContext.Push(BattleEffectOrigin.Timeline("delayed_release")))
                runtime.FaceCommittedSkill(actor, command, batch);
            _test.Eq(actor.Facing, BattleFacing.North, "延迟触发不能改确认面向");
            command.target_unit_id = "missing";
            using var rejected = runtime.IssueCommand(command);
            _test.Eq(actor.Facing, BattleFacing.North, "非法攻击不转向");
            _test.Eq(actor.GetCurrentAp(), 1, "非法攻击不扣费");
            SkillDefinition blink = TestSkillDefinitionProjection.LoadSkillDefinition("mage_blink");
            command.target_unit_id = ""; command.target_coord = new(5, 3);
            runtime.FaceCommittedSkill(actor, command, batch, blink);
            _test.Eq(actor.Facing, BattleFacing.North, "纯闪现的目标是落点，不作为攻击朝向");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private sealed class FacingMissResolver : BattleHitResolver
    {
        internal bool Called;
        internal BattleFacing SourceFacing;
        public override AttackResolutionMetadata ResolveAttackMetadata(BattleUnitState source, BattleUnitState target,
            AttackCheckInput check, AttackContext context)
        {
            Called = true; SourceFacing = source.Facing;
            context.AttackRollOverride = 1;
            return base.ResolveAttackMetadata(source, target, check, context);
        }
    }
}
