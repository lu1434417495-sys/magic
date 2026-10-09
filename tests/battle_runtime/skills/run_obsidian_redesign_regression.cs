using System;
using System.Linq;
using Godot;

public partial class run_obsidian_redesign_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "mage_obsidian_shards";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(SkillId);
            TestProductionDefinition(skill);
            TestTargetStatusCondition(skill);
            TestResolvedDamageMultiplier(skill);
            TestValidationContract();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Obsidian redesign regression"));
    }

    private void TestProductionDefinition(SkillDefinition skill)
    {
        _test.True(skill?.CombatProfile != null, "正式黑曜石技能可从 strict JSON 投影。");
        _test.Eq(skill.MaxLevel, 7, "绝对上限为7。");
        _test.Eq(skill.NonCoreMaxLevel, 5, "非核心上限为5。");
        int[] curve = { 60, 90, 130, 180, 240, 320, 430 };
        _test.Eq(skill.MasteryCurve.Count, curve.Length, "熟练曲线包含0到7的七段成本。");
        for (int index = 0; index < curve.Length; index++)
            _test.Eq(skill.MasteryCurve[index], curve[index], $"熟练曲线第{index}段。");

        CombatSkillDefinition combat = skill.CombatProfile;
        _test.Eq(combat.MasteryTriggerModeKind, CombatSkillMasteryTriggerMode.DamageDealt,
            "熟练触发来自实际伤害。");
        _test.Eq(combat.MasteryAmountModeKind, CombatSkillMasteryAmountMode.PerTargetRank,
            "熟练奖励按敌方目标阶级结算。");
        _test.Eq(combat.MasteryBaseAmount, 1, "熟练基础值为1。");

        int[] dice = { 3, 4, 4, 4, 4, 5, 5, 5 };
        int[] ratio = { 140, 140, 140, 160, 160, 160, 160, 180 };
        int[] mp = { 60, 60, 55, 55, 55, 55, 55, 55 };
        int[] range = { 4, 4, 4, 4, 5, 5, 5, 5 };
        int[] cooldown = { 80, 80, 80, 80, 80, 80, 40, 40 };
        for (int level = 0; level <= 7; level++)
        {
            CombatEffectDefinition[] active = combat.EffectDefinitions
                .Where(effect => effect.IsUnlockedAtSkillLevel(level)).ToArray();
            _test.Eq(active.Length, 1, $"L{level}只有一次主伤害且没有marked状态段。");
            CombatEffectDefinition effect = active[0];
            _test.Eq(effect.EffectKind, BattleEffectKind.Damage, $"L{level}唯一效果为伤害。");
            _test.Eq(effect.DiceCount, dice[level], $"L{level}伤害骰数。");
            _test.Eq(effect.DiceSides, 6, $"L{level}伤害骰面。");
            _test.Eq(effect.DamageRatioPercent, ratio[level], $"L{level}破甲联动倍率。");
            _test.Eq(effect.BonusConditionKind, BattleDamageBonusConditionKind.TargetStatus,
                $"L{level}使用通用目标状态条件。");
            _test.Eq(effect.BonusConditionTargetStatusId, new StringName("armor_break"),
                $"L{level}条件状态为armor_break。");
            _test.Eq(effect.BonusConditionTargetStatusMinStacks, 1, $"L{level}至少需要一层破甲。");
            _test.Eq(effect.EffectTargetTeamFilter, new StringName("any"),
                $"L{level}伤害保留友伤。");
            CombatSkillResourceCosts cost = combat.GetEffectiveResourceCostValues(level);
            _test.Eq(cost.ApCost, 2, $"L{level}消耗2AP。");
            _test.Eq(cost.MpCost, mp[level], $"L{level}法力消耗。");
            _test.Eq(combat.GetEffectiveRangeValue(level), range[level], $"L{level}射程。");
            _test.Eq(combat.GetEffectiveAreaValue(level), 1, $"L{level}半径固定为1。");
            _test.Eq(cost.CooldownTu, cooldown[level], $"L{level}冷却。");
        }
    }

    private void TestTargetStatusCondition(SkillDefinition skill)
    {
        CombatEffectDefinition effect = skill.CombatProfile.EffectDefinitions
            .Single(candidate => candidate.IsUnlockedAtSkillLevel(7));
        var target = new BattleUnitState { unit_id = "target", faction_id = "enemy" };
        _test.False(BattleDamageBonusConditionRules.IsMet(effect, null, target),
            "没有破甲时倍率条件不成立。");
        target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "armor_break",
            source_unit_id = "any_source",
            stacks = 1,
            duration = 40,
        });
        _test.True(BattleDamageBonusConditionRules.IsMet(effect, null, target),
            "任意来源的一层有效破甲满足条件。");
        target.GetStatusEffect("armor_break").stacks = 0;
        _test.False(BattleDamageBonusConditionRules.IsMet(effect, null, target),
            "零层状态不满足条件。");
        target.EraseStatusEffect("armor_break");
        _test.False(BattleDamageBonusConditionRules.IsMet(effect, null, target),
            "到期清除后的破甲不再满足条件。");
    }

    private void TestResolvedDamageMultiplier(SkillDefinition skill)
    {
        foreach ((int level, int ratioPercent) in new[] { (0, 140), (3, 160), (7, 180) })
        {
            CombatEffectDefinition effect = skill.CombatProfile.EffectDefinitions
                .Single(candidate => candidate.IsUnlockedAtSkillLevel(level));
            int baseDamage = effect.DiceCount * 2;

            BattleUnitState cleanTarget = DamageUnit($"clean_target_{level}", "enemy");
            int cleanHpBefore = cleanTarget.GetCurrentHp();
            AttackEffectResolutionResult clean = ResolveDamage(effect, level, cleanTarget, 1);
            DamageEventResult cleanEvent = clean.DamageEvents.Single();
            _test.Eq(cleanEvent.BaseDamage, baseDamage,
                $"L{level}无破甲分支使用相同固定骰基础伤害。");
            _test.Eq(clean.Damage, baseDamage,
                $"L{level}无破甲时不应用条件倍率。");
            _test.False(cleanEvent.BonusConditionMet,
                $"L{level}无破甲的实际伤害事件记录条件未满足。");
            _test.Eq(cleanTarget.GetCurrentHp(), cleanHpBefore - baseDamage,
                $"L{level}无破甲的目标HP与实际结算一致。");

            BattleUnitState armoredTarget = DamageUnit($"armored_target_{level}", "enemy");
            armoredTarget.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = "armor_break",
                source_unit_id = "external_armor_break_source",
                stacks = 2,
                duration = 73,
            });
            int armoredHpBefore = armoredTarget.GetCurrentHp();
            AttackEffectResolutionResult armored = ResolveDamage(effect, level, armoredTarget, 1);
            DamageEventResult armoredEvent = armored.DamageEvents.Single();
            int expectedDamage = (int)Math.Round(
                baseDamage * ratioPercent / 100.0,
                MidpointRounding.AwayFromZero
            );
            _test.True(armoredEvent.BonusConditionMet,
                $"L{level}破甲目标的实际伤害事件记录条件满足。");
            _test.Eq(armoredEvent.BaseDamage, baseDamage,
                $"L{level}条件倍率不会新增第二段伤害骰。");
            _test.Eq(armoredEvent.PreSaveDamage, expectedDamage,
                $"L{level}破甲条件在豁免前应用×{ratioPercent / 100.0:0.0}倍率。");
            _test.Eq(armored.Damage, expectedDamage,
                $"L{level}破甲目标承受正式倍率后的单段伤害。");
            _test.Eq(armoredTarget.GetCurrentHp(), armoredHpBefore - expectedDamage,
                $"L{level}破甲目标HP只扣除一次倍率后伤害。");
            BattleStatusEffectState remaining = armoredTarget.GetStatusEffect("armor_break");
            _test.True(remaining != null, $"L{level}黑曜石伤害不消耗破甲状态。");
            _test.Eq(remaining?.stacks ?? -1, 2, $"L{level}黑曜石伤害不消耗破甲层数。");
            _test.Eq(remaining?.duration ?? -1, 73, $"L{level}黑曜石伤害不缩短破甲时长。");
            _test.Eq(remaining?.source_unit_id ?? new StringName(""),
                new StringName("external_armor_break_source"),
                $"L{level}黑曜石伤害保留原破甲来源。");
        }

        CombatEffectDefinition levelThree = skill.CombatProfile.EffectDefinitions
            .Single(candidate => candidate.IsUnlockedAtSkillLevel(3));
        BattleUnitState savedTarget = DamageUnit("armored_saved_target", "enemy");
        savedTarget.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "armor_break",
            source_unit_id = "save_case_source",
            stacks = 1,
            duration = 91,
        });
        int savedHpBefore = savedTarget.GetCurrentHp();
        AttackEffectResolutionResult saved = ResolveDamage(levelThree, 3, savedTarget, 20);
        DamageEventResult savedEvent = saved.DamageEvents.Single();
        _test.True(savedEvent.BonusConditionMet,
            "成功豁免分支仍在每目标结算开始读取既有破甲。");
        _test.True(savedEvent.SaveSuccess && savedEvent.SavePartialApplied,
            "成功敏捷豁免沿用正式半伤规则。");
        _test.Eq(savedEvent.PreSaveDamage, 13,
            "L3先把固定8点基础伤害按破甲×1.6取整为13。");
        _test.Eq(savedEvent.SaveAdjustedDamage, 6,
            "L3成功豁免在倍率伤害之后执行整数半伤。");
        _test.Eq(saved.Damage, 6, "L3成功豁免提交6点实际伤害。");
        _test.Eq(savedTarget.GetCurrentHp(), savedHpBefore - 6,
            "成功豁免目标HP与倍率后半伤一致。");
        _test.Eq(savedTarget.GetStatusEffect("armor_break")?.stacks ?? -1, 1,
            "成功豁免也不消耗破甲层数。");
        _test.Eq(savedTarget.GetStatusEffect("armor_break")?.duration ?? -1, 91,
            "成功豁免也不缩短破甲时长。");
    }

    private static AttackEffectResolutionResult ResolveDamage(
        CombatEffectDefinition effect,
        int skillLevel,
        BattleUnitState target,
        int saveRoll
    )
    {
        BattleUnitState source = DamageUnit($"obsidian_source_{skillLevel}_{target.unit_id}", "player");
        source.attribute_snapshot.SetValue("intelligence", 18);
        source.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        using var resolver = new FixedRollDamageResolver(RepeatedRolls(effect.DiceCount, 2));
        return resolver.ResolveEffects(
            source,
            target,
            new[] { effect },
            DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { saveRoll })
        );
    }

    private static BattleUnitState DamageUnit(StringName unitId, StringName factionId)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(
            unitId,
            factionId,
            Vector2I.Zero,
            1,
            500
        );
        unit.attribute_snapshot.SetValue("agility", 10);
        return unit;
    }

    private static Godot.Collections.Array RepeatedRolls(int count, int value)
    {
        var rolls = new Godot.Collections.Array();
        for (int index = 0; index < count; index++)
            rolls.Add(value);
        return rolls;
    }

    private void TestValidationContract()
    {
        using var valid = DamageFixture();
        _test.Eq(TestSkillDefinitionProjection.ValidateSyntheticEffectFixture(
            valid, "valid_target_status_bonus").Count, 0,
            "合法target_status伤害条件通过正式fixture投影与validator。");

        using var missingStacks = DamageFixture();
        missingStacks.bonus_condition_target_status_min_stacks = 0;
        string stackErrors = string.Join(" | ",
            TestSkillDefinitionProjection.ValidateSyntheticEffectFixture(
                missingStacks, "invalid_target_status_stacks"));
        _test.True(stackErrors.Contains("bonus_condition_target_status_min_stacks >= 1"),
            "target_status拒绝小于一层的配置。");

        using var wrongCondition = DamageFixture();
        wrongCondition.bonus_condition = "target_low_hp";
        string conditionErrors = string.Join(" | ",
            TestSkillDefinitionProjection.ValidateSyntheticEffectFixture(
                wrongCondition, "invalid_target_status_fields"));
        _test.True(conditionErrors.Contains(
            "bonus_condition_target_status_id requires bonus_condition target_status"),
            "其他条件不得携带目标状态字段。");
    }

    private static CombatEffectDef DamageFixture() => new()
    {
        effect_type = "damage",
        damage_tag = "physical_pierce",
        dice_count = 1,
        dice_sides = 6,
        bonus_condition = "target_status",
        bonus_condition_target_status_id = "armor_break",
        bonus_condition_target_status_min_stacks = 1,
    };
}
