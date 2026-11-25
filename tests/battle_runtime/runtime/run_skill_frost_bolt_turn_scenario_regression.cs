using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_skill_frost_bolt_turn_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_frost_bolt";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            RunFailedMoveCastCommitAndAdvanceScenario();
        }
        catch (Exception exception)
        {
            _test.Fail($"Frost-bolt turn scenario threw unexpectedly: {exception}");
        }

        RequestTestExit(_test.Finish("Frost-bolt turn scenario regression"));
    }

    private void RunFailedMoveCastCommitAndAdvanceScenario()
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(
            SkillId.ToString(),
            "frost_bolt_turn_scenario"
        );
        BattleUnitState caster = BuildCaster();
        BattleUnitState target = BuildTarget();

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "frost_bolt_turn_scenario",
            new Vector2I(9, 5),
            new[] { caster },
            new[] { target }
        );
        fixture.Runtime.setup(
            null,
            new Dictionary<StringName, SkillDefinition> { [SkillId] = skill }
        );
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.Runtime.ConfigureDamageResolverForTests(new FixedHitMaxDamageResolver());
        fixture.Runtime.ConfigureHitResolverForTests(new FixedHitResolver());
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.State.active_unit_id = caster.unit_id;

        AssertOutOfRangeCastIsAtomic(fixture, caster, target);
        MoveIntoRangeThroughCanonicalCommand(fixture, caster);
        CommitFrostBoltAndAssertFrozenState(fixture, caster, target);
        AssertSameTurnRetryIsAtomic(fixture, caster, target);
        EndActivationAndAdvanceTimeline(fixture, caster, target);
        AssertCooldownStillRejectsNextActivation(fixture, caster, target);
    }

    private void AssertOutOfRangeCastIsAtomic(
        BattleTestFixture fixture,
        BattleUnitState caster,
        BattleUnitState target
    )
    {
        BattleCommand command = BuildCast(caster, target);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.False(preview.allowed, "距离 5 超过 L3 霜击术射程 4，canonical preview 必须拒绝。");

        Vector2I beforeCoord = caster.GetAnchorCoord();
        int beforeAp = caster.GetCurrentAp();
        int beforeMp = caster.GetCurrentMp();
        int beforeHp = target.GetCurrentHp();
        using BattleEventBatch rejected = fixture.Runtime.IssueCommand(command);

        _test.Eq(caster.GetAnchorCoord(), beforeCoord, "越界命令不得移动施术者。");
        _test.Eq(caster.GetCurrentAp(), beforeAp, "越界命令不得消耗 AP。");
        _test.Eq(caster.GetCurrentMp(), beforeMp, "越界命令不得消耗 MP。");
        _test.Eq(target.GetCurrentHp(), beforeHp, "越界命令不得伤害目标。");
        _test.Eq(rejected.ActionPresentations.Count, 0, "越界命令不得发布动作表现事实。");
        Dispose(command, preview);
    }

    private void MoveIntoRangeThroughCanonicalCommand(
        BattleTestFixture fixture,
        BattleUnitState caster
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = caster.unit_id,
            target_coord = new Vector2I(2, 2),
        };
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "向前一格的正式移动预览必须合法。");
        _test.Eq(caster.GetAnchorCoord(), new Vector2I(1, 2), "移动预览不得改写 live 坐标。");

        using BattleEventBatch moved = fixture.Runtime.IssueCommand(command);
        _test.Eq(caster.GetAnchorCoord(), new Vector2I(2, 2), "正式移动命令提交到预览落点。");
        _test.Eq(caster.GetCurrentMovePoints(), 1, "正式地格计价使该一格普通移动消耗两点移动力。");
        _test.Eq(caster.GetCurrentAp(), 2, "普通移动不消耗行动点。");
        _test.True(moved.ChangedUnitIdsTyped.Contains(caster.unit_id), "移动批次标记施术者状态变化。");
        Dispose(command, preview);
    }

    private void CommitFrostBoltAndAssertFrozenState(
        BattleTestFixture fixture,
        BattleUnitState caster,
        BattleUnitState target
    )
    {
        BattleCommand command = BuildCast(caster, target);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "移动至射程 4 后，同一霜击术命令必须合法。");
        _test.Eq(preview.SourceRetreatPathTyped.Count, 2, "预览冻结起点和一格后撤终点。");
        _test.Eq(caster.GetAnchorCoord(), new Vector2I(2, 2), "技能预览不得提前执行后撤。");
        _test.Eq(target.GetCurrentHp(), 100, "技能预览不得提前造成伤害。");

        int movePointsBeforeCast = caster.GetCurrentMovePoints();
        using BattleEventBatch committed = fixture.Runtime.IssueCommand(command);
        _test.Eq(target.GetCurrentHp(), 88, "L3 霜击术通过正式伤害解析造成最大 2D6 伤害。");
        _test.True(target.HasStatusEffect("slow"), "命中后正式提交 slow 状态。");
        _test.Eq(target.GetStatusEffect("slow")?.duration ?? -1, 60, "slow 使用正式 60 TU 持续时间。");
        _test.Eq(caster.GetAnchorCoord(), new Vector2I(1, 2), "结算后执行无需移动力的来源后撤。");
        _test.Eq(caster.GetCurrentMovePoints(), movePointsBeforeCast, "技能后撤不消耗普通移动力。");
        _test.Eq(caster.GetCurrentAp(), 1, "成功命令原子提交 1 AP 费用。");
        _test.Eq(caster.GetCurrentMp(), 0, "成功命令原子提交 20 MP 费用。");
        _test.Eq(caster.GetCooldownTyped(SkillId), 180, "成功命令启动正式 180 TU 冷却。");
        _test.True(committed.ChangedUnitIdsTyped.Contains(caster.unit_id), "成功批次包含施术者变化。");
        _test.True(committed.ChangedUnitIdsTyped.Contains(target.unit_id), "成功批次包含目标变化。");
        Dispose(command, preview);
    }

    private void AssertSameTurnRetryIsAtomic(
        BattleTestFixture fixture,
        BattleUnitState caster,
        BattleUnitState target
    )
    {
        BattleCommand retry = BuildCast(caster, target);
        BattlePreview preview = fixture.Runtime.PreviewCommand(retry);
        _test.False(preview.allowed, "已进入冷却且法力耗尽时，canonical preview 拒绝同回合重施。");

        int beforeHp = target.GetCurrentHp();
        int beforeAp = caster.GetCurrentAp();
        int beforeCooldown = caster.GetCooldownTyped(SkillId);
        using BattleEventBatch rejected = fixture.Runtime.IssueCommand(retry);
        _test.Eq(target.GetCurrentHp(), beforeHp, "重施失败不得追加伤害。");
        _test.Eq(caster.GetCurrentAp(), beforeAp, "重施失败不得扣除剩余 AP。");
        _test.Eq(caster.GetCooldownTyped(SkillId), beforeCooldown, "重施失败不得重置冷却锚点。");
        _test.Eq(rejected.ActionPresentations.Count, 0, "重施失败不得发布技能动作。");
        Dispose(retry, preview);
    }

    private void EndActivationAndAdvanceTimeline(
        BattleTestFixture fixture,
        BattleUnitState caster,
        BattleUnitState target
    )
    {
        var wait = new BattleCommand
        {
            CommandKind = BattleCommandKind.Wait,
            unit_id = caster.unit_id,
        };
        using (BattleEventBatch waitBatch = fixture.Runtime.IssueCommand(wait))
        {
            _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "等待后进入正式朝向确认阶段。");
            _test.True(waitBatch.phase_changed, "等待批次公开 phase change。");
        }
        BattleTestFixture.DisposeBattleCommand(wait);

        var confirm = new BattleCommand
        {
            CommandKind = BattleCommandKind.ConfirmFacing,
            unit_id = caster.unit_id,
            Facing = BattleFacing.East,
        };
        using (BattleEventBatch confirmBatch = fixture.Runtime.IssueCommand(confirm))
        {
            _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning, "确认朝向后结束当前 activation。");
            _test.Eq(fixture.State.active_unit_id, new StringName(""), "回合结束后清除 active unit。");
            _test.True(confirmBatch.phase_changed, "朝向确认批次公开 phase change。");
        }
        BattleTestFixture.DisposeBattleCommand(confirm);

        using BattleEventBatch advanced = fixture.Runtime.advance(12);
        _test.Eq(fixture.State.timeline.current_tu, 60, "十二个正式 tick 推进 60 TU。");
        _test.False(target.HasStatusEffect("slow"), "slow 在 60 TU 边界由 timeline owner 到期清除。");
        _test.Eq(caster.GetCooldownTyped(SkillId), 120, "同一 60 TU 推进把技能冷却从 180 降到 120。");
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.UnitActing, "timeline 推进后激活已就绪单位。");
        _test.Eq(fixture.State.active_unit_id, caster.unit_id, "40 TU 阈值施术者先于 80 TU 目标再激活。");
        _test.Eq(caster.GetCurrentAp(), 2, "新 activation 从属性快照恢复行动点。");
        _test.True(advanced.phase_changed, "timeline 批次公开新 activation 的 phase change。");
    }

    private void AssertCooldownStillRejectsNextActivation(
        BattleTestFixture fixture,
        BattleUnitState caster,
        BattleUnitState target
    )
    {
        BattleCommand command = BuildCast(caster, target);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.False(preview.allowed, "新 activation 中未结束的 120 TU 冷却仍拒绝施法。");

        int beforeHp = target.GetCurrentHp();
        int beforeAp = caster.GetCurrentAp();
        using BattleEventBatch rejected = fixture.Runtime.IssueCommand(command);
        _test.Eq(target.GetCurrentHp(), beforeHp, "跨 activation 的冷却拒绝不造成伤害。");
        _test.Eq(caster.GetCurrentAp(), beforeAp, "跨 activation 的冷却拒绝不消耗 AP。");
        _test.Eq(caster.GetCooldownTyped(SkillId), 120, "冷却拒绝保持 timeline 已推进后的剩余值。");
        _test.Eq(rejected.ActionPresentations.Count, 0, "冷却拒绝不产生动作表现。");
        Dispose(command, preview);
    }

    private static BattleCommand BuildCast(BattleUnitState caster, BattleUnitState target) =>
        new()
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId),
            skill_id = SkillId,
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
            source_retreat_direction = Vector2I.Left,
        };

    private static void Dispose(BattleCommand command, BattlePreview preview)
    {
        BattleTestFixture.DisposeBattlePreview(preview);
        BattleTestFixture.DisposeBattleCommand(command);
    }

    private static BattleUnitState BuildCaster()
    {
        BattleUnitState unit = BuildUnit("scenario_caster", "player", new Vector2I(1, 2));
        unit.AddKnownActiveSkill(SkillId);
        unit.SetKnownSkillLevelTyped(SkillId, 3);
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        unit.SetCurrentMp(20);
        unit.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 100);
        unit.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 100);
        unit.SetActionThresholdTyped(40);
        return unit;
    }

    private static BattleUnitState BuildTarget()
    {
        BattleUnitState unit = BuildUnit("scenario_target", "enemy", new Vector2I(6, 2));
        unit.SetActionThresholdTyped(80);
        return unit;
    }

    private static BattleUnitState BuildUnit(
        StringName id,
        StringName faction,
        Vector2I coord
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = id,
            display_name = id.ToString(),
            faction_id = faction,
            control_mode = "manual",
        };
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 1);
        unit.attribute_snapshot.SetValue(AttributeService.MP_MAX, 20);
        unit.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        unit.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 2);
        unit.SetCurrentHp(100);
        unit.SetCurrentMp(20);
        unit.SetCurrentAp(2);
        unit.SetCurrentStamina(100);
        unit.SetCurrentMovePoints(3);
        unit.SetAnchorCoord(coord);
        return unit;
    }
}
