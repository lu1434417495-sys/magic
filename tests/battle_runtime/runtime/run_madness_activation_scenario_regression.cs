using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_madness_activation_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName BoneChill = "mage_bone_chill";
    private static readonly StringName Fireball = "mage_fireball";
    private static readonly StringName ForceLance = "mage_force_lance";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var skills = new Dictionary<StringName, SkillDefinition>();
            foreach (StringName id in new[] { Fireball, ForceLance, BoneChill })
                skills.Add(id, TestSkillDefinitionProjection.LoadSkillDefinition(id.ToString(), "madness_activation_scenario"));

            AssertFailedSaveCastsOnNearestAllyThenEndsTurn(skills);
            AssertFailedSaveWithoutNearbyTargetsEndsTurn(skills);
            AssertSuccessfulSaveRestoresNormalTargeting(skills);
        }
        catch (Exception exception)
        {
            _test.Fail($"疯狂回合场景出现异常：{exception}");
        }

        RequestTestExit(_test.Finish("Madness activation scenario regression"));
    }

    private void AssertFailedSaveCastsOnNearestAllyThenEndsTurn(Dictionary<StringName, SkillDefinition> skills)
    {
        using BattleTestFixture fight = StartBattle(skills, new Vector2I(2, 2), new Vector2I(4, 2), saveRoll: 1);
        BattleUnitState caster = fight.Allies[0];
        BattleUnitState ally = fight.Allies[1];
        BattleUnitState enemy = fight.Enemies[0];
        ActivateCaster(fight, expectOverride: true);

        using (BattleEventBatch attack = fight.Runtime.advance(1))
        {
            _test.True(ally.GetCurrentHp() < 100, "疯狂接管应向最近的队友提交真实技能伤害。");
            _test.Eq(enemy.GetCurrentHp(), 100, "距离较远的合法敌人不应收到这次伤害。");
            _test.True(attack.ChangedUnitIdsTyped.Contains(ally.unit_id), "正式施法批次应标记受伤的队友。");
            _test.Eq(caster.GetCurrentAp(), 1, "成功的白骨寒意应只消耗一次行动费用。");
            _test.Eq(caster.GetCurrentMp(), 80, "接管应跳过地面技能和法力不足的技能，扣除白骨寒意费用。");
            _test.True(caster.GetCooldownTyped(BoneChill) > 0, "强制施法应提交冷却。");
        }

        int allyHp = ally.GetCurrentHp();
        using BattleEventBatch wait = fight.Runtime.advance(1);
        AssertActivationEnded(fight, wait);
        _test.Eq(ally.GetCurrentHp(), allyHp, "技能冷却中应结束行动，避免重复命中同一队友。");
        _test.Eq(caster.GetCurrentMp(), 80, "冷却后的自动等待应保留剩余法力。");
        _test.True(caster.HasStatusEffect("madness"), "失败的自救保留状态供后续回合处理。");
    }

    private void AssertFailedSaveWithoutNearbyTargetsEndsTurn(Dictionary<StringName, SkillDefinition> skills)
    {
        using BattleTestFixture fight = StartBattle(skills, new Vector2I(6, 2), new Vector2I(8, 2), saveRoll: 1);
        BattleUnitState caster = fight.Allies[0];
        ActivateCaster(fight, expectOverride: true);

        using BattleEventBatch wait = fight.Runtime.advance(1);
        AssertActivationEnded(fight, wait);
        _test.Eq(caster.GetCurrentMp(), 100, "射程内没有目标时应完整保留法力。");
        _test.Eq(caster.GetCooldownTyped(BoneChill), 0, "无法选中目标时应保留技能可用性。");
        _test.True(caster.IsRestingTyped(), "没有可执行技能的回合应走正式休息收尾。");
        _test.Eq(fight.Allies[1].GetCurrentHp(), 100, "自动等待应保留队友生命。");
        _test.Eq(fight.Enemies[0].GetCurrentHp(), 100, "自动等待应保留敌人生命。");
    }

    private void AssertSuccessfulSaveRestoresNormalTargeting(Dictionary<StringName, SkillDefinition> skills)
    {
        using BattleTestFixture fight = StartBattle(skills, new Vector2I(2, 2), new Vector2I(4, 2), saveRoll: 20);
        BattleUnitState caster = fight.Allies[0];
        BattleUnitState ally = fight.Allies[1];
        BattleUnitState enemy = fight.Enemies[0];
        ActivateCaster(fight, expectOverride: false);
        _test.False(caster.HasStatusEffect("madness"), "成功自救应在本次行动入口清除疯狂。");

        using (BattleEventBatch idle = fight.Runtime.advance(1))
            _test.False(idle.phase_changed, "手动行动窗口应等待玩家命令。");
        BattleCommand command = Cast(caster, ally);
        try
        {
            using BattleEventBatch rejected = fight.Runtime.IssueCommand(command);
            _test.Eq(ally.GetCurrentHp(), 100, "自救恢复后，敌对技能应拒绝队友目标。");
            _test.Eq(caster.GetCurrentAp(), 2, "目标被拒绝时保留玩家行动点。");
            _test.Eq(caster.GetCurrentMp(), 100, "目标被拒绝时保留玩家法力。");

            command.target_unit_id = enemy.unit_id;
            command.target_coord = enemy.GetAnchorCoord();
            using BattleEventBatch committed = fight.Runtime.IssueCommand(command);
            _test.True(enemy.GetCurrentHp() < 100, "自救后玩家可主动向合法敌人提交同一技能。");
            _test.True(committed.ChangedUnitIdsTyped.Contains(enemy.unit_id), "玩家命令批次应标记真正的受击者。");
            _test.Eq(ally.GetCurrentHp(), 100, "恢复阵营限制后队友应始终保持完好。");
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void ActivateCaster(BattleTestFixture fight, bool expectOverride)
    {
        BattleUnitState caster = fight.Allies[0];
        using BattleEventBatch started = fight.Runtime.advance(8);
        _test.True(started.phase_changed, "时间线推进应打开行动窗口。");
        _test.Eq(fight.State.PhaseKind, BattlePhaseKind.UnitActing, "当前阶段应进入正常行动。");
        _test.Eq(fight.State.active_unit_id, caster.unit_id, "速度阈值较低的施术者应首次就绪。");
        _test.Eq(caster.ai_blackboard.madness_ai_control, expectOverride, "时间线应按自救结果决定是否接管。");
        _test.Eq(caster.ai_blackboard.madness_target_any_team, expectOverride, "目标阵营规则应跟随当前接管状态。");
    }

    private void AssertActivationEnded(BattleTestFixture fight, BattleEventBatch wait)
    {
        BattleUnitState caster = fight.Allies[0];
        _test.True(wait.phase_changed, "自动等待应发布正式回合结束变更。");
        _test.Eq(fight.State.PhaseKind, BattlePhaseKind.TimelineRunning, "自动等待应把控制权还给时间线。");
        _test.Eq(fight.State.active_unit_id, new StringName(""), "结束回合时应清空活动单位。");
        _test.False(caster.ai_blackboard.madness_ai_control, "回合结束应清理本次 AI 接管。");
        _test.False(caster.ai_blackboard.madness_target_any_team, "回合结束应清理本次跨阵营目标权限。");
    }

    private static BattleTestFixture StartBattle(
        Dictionary<StringName, SkillDefinition> skills,
        Vector2I allyCoord,
        Vector2I enemyCoord,
        int saveRoll
    )
    {
        BattleUnitState caster = BuildUnit("affected_caster", "player", new Vector2I(1, 2), threshold: 40);
        BattleUnitState ally = BuildUnit("ally_witness", "player", allyCoord, threshold: 80);
        BattleUnitState enemy = BuildUnit("enemy_witness", "enemy", enemyCoord, threshold: 80);
        caster.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 2);
        caster.attribute_snapshot.SetValue(AttributeService.MP_MAX, 100);
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        caster.SetCurrentMp(100);
        foreach (StringName id in new[] { Fireball, ForceLance, BoneChill })
        {
            caster.AddKnownActiveSkill(id);
            caster.SetKnownSkillLevelTyped(id, 1);
        }
        caster.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "madness",
            source_unit_id = enemy.unit_id,
            power = 1,
            stacks = 1,
            duration = -1,
            self_save_ability = "willpower",
            self_save_tag = "willpower",
            self_save_dc = 15,
            self_save_roll_override = saveRoll,
        });

        BattleTestFixture fight = BattleTestFixture.CreateFlatBattle(
            "madness_activation_scenario", new Vector2I(9, 5), new[] { caster, ally }, new[] { enemy }
        );
        fight.Runtime.setup(null, skills);
        fight.Runtime.SetupStateForTests(fight.State);
        BattleTestFixture.ConfigureDamageResolverForTests(fight.Runtime, new FixedHitMaxDamageResolver());
        fight.Runtime.ConfigureHitResolverForTests(new FixedHitResolver());
        fight.State.PhaseKind = BattlePhaseKind.TimelineRunning;
        fight.State.active_unit_id = "";
        return fight;
    }

    private static BattleUnitState BuildUnit(StringName id, StringName faction, Vector2I coord, int threshold)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 100);
        unit.control_mode = "manual";
        unit.SetActionThresholdTyped(threshold);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 1);
        unit.attribute_snapshot.SetValue("willpower", 10);
        unit.attribute_snapshot.SetValue("willpower_modifier", 0);
        return unit;
    }

    private static BattleCommand Cast(BattleUnitState caster, BattleUnitState target) => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = caster.unit_id,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(BoneChill),
        skill_id = BoneChill,
        target_unit_id = target.unit_id,
        target_coord = target.GetAnchorCoord(),
    };
}
