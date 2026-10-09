using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Production JSON -> immutable definitions -> real save/status and mitigation rules.
public partial class run_support_control_normalization_regression : LifecycleTestSceneTree
{
    private sealed record SkillSpec(string Id, string Team, int Range7, int Area7,
        string[] RequiredText, string[] ForbiddenText);

    private static readonly SkillSpec[] Specs =
    {
        new("mage_cold_snap", "enemy", 5, 2,
            new[] { "寒蚀", "寒冰易伤" }, Array.Empty<string>()),
        new("mage_dispel_wave", "enemy", 5, 2,
            new[] { "力场", "标记" }, new[] { "净化", "清理" }),
        new("mage_permafrost_field", "enemy", 5, 3,
            new[] { "寒冰", "减速" }, new[] { "持续领域", "结束行动" }),
        new("mage_arcane_aegis", "ally", 6, 1,
            new[] { "法盾" }, new[] { "净化", "命中" }),
        new("mage_mana_font", "ally", 6, 1,
            new[] { "意志护持" }, new[] { "回复", "结束行动" }),
        new("mage_mass_hypnosis", "enemy", 7, 2,
            new[] { "束缚", "意志", "魅惑" }, new[] { "低生命", "攻击检定" }),
        new("mage_null_zone", "enemy", 6, 1,
            new[] { "束缚", "力量", "魔法" }, new[] { "消耗+1", "命中-15" }),
        new("mage_sleep_dust", "enemy", 6, 1,
            new[] { "睡眠", "清醒", "伤害" }, Array.Empty<string>()),
        new("mage_spell_totem", "ally", 6, 1,
            new[] { "意志护持" }, new[] { "回复", "召唤" }),
        new("mage_spellward", "ally", 6, 1,
            new[] { "法术", "减半", "负能量", "无效" }, Array.Empty<string>()),
    };

    private static readonly HashSet<string> DamageSkills = new(StringComparer.Ordinal)
    {
        "mage_cold_snap", "mage_dispel_wave", "mage_permafrost_field",
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (SkillSpec spec in Specs)
                CheckDefinition(spec, TestSkillDefinitionProjection.LoadSkillDefinition(spec.Id));
            CheckSavedStatuses();
            CheckColdSnapCondition();
            CheckSpellwardMitigation();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Support control normalization regression")); }
    }

    private void CheckDefinition(SkillSpec spec, SkillDefinition skill)
    {
        CombatSkillDefinition combat = skill.CombatProfile;
        _test.Eq(skill.SkillId, new StringName(spec.Id), $"{spec.Id} production definition loads");
        _test.Eq(skill.NonCoreMaxLevel, 5, $"{spec.Id} ordinary cap remains five");
        _test.Eq(skill.MaxLevel, 7, $"{spec.Id} promoted cap remains seven");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180,
            $"{spec.Id} keeps its authored growth budget");
        int[] expectedCurve = spec.Id == "mage_cold_snap"
            ? new[] { 60, 100, 150, 210, 280, 380, 500 }
            : new[] { 400, 1000, 2200, 4000, 6500, 9500, 13000 };
        _test.True(skill.MasteryCurve.SequenceEqual(expectedCurve),
            $"{spec.Id} keeps its authored mastery curve");
        _test.Eq(combat.TargetSelectionModeKind, BattleTargetSelectionMode.SingleCoord,
            $"{spec.Id} selects one explicit ground coordinate");
        _test.Eq(combat.AreaOriginModeKind, CombatAreaOriginMode.Target,
            $"{spec.Id} area is centered on the selected coordinate");
        _test.Eq(combat.TargetTeamFilter, new StringName(spec.Team),
            $"{spec.Id} keeps its real target team");
        _test.Eq(combat.GetEffectiveRangeValue(7), spec.Range7,
            $"{spec.Id} keeps its promoted range");
        _test.Eq(combat.GetEffectiveAreaValue(7), spec.Area7,
            $"{spec.Id} keeps its promoted radius");
        _test.True(combat.GroundPresentationStyle != BattleGroundPresentationStyle.None,
            $"{spec.Id} publishes a typed ground style");
        _test.Eq(combat.AnimationProfileId, new StringName(spec.Id[5..]),
            $"{spec.Id} binds the stable presentation profile id");

        bool hasDamage = combat.EffectDefinitions.Any(effect => effect.EffectKind == BattleEffectKind.Damage);
        _test.Eq(hasDamage, DamageSkills.Contains(spec.Id),
            $"{spec.Id} keeps its damage versus pure-status role");
        if (spec.Id == "mage_cold_snap")
        {
            _test.Eq(combat.MasteryTriggerModeKind, CombatSkillMasteryTriggerMode.DamageDealt,
                $"{spec.Id} mastery requires real HP or shield damage");
            _test.Eq(combat.MasteryAmountModeKind, CombatSkillMasteryAmountMode.PerTargetRank,
                $"{spec.Id} mastery remains per target rank");
            _test.Eq(combat.MasteryBaseAmount, 1, $"{spec.Id} mastery base remains one");
        }

        for (int level = 0; level <= 7; level++)
        {
            string text = SkillLevelDescriptionFormatter.BuildLevelDescription(
                skill, level, new Godot.Collections.Dictionary());
            _test.False(text.Contains('{'), $"{spec.Id} L{level} resolves every placeholder");
            _test.True(spec.RequiredText.All(text.Contains),
                $"{spec.Id} L{level} describes only its real outcome");
            _test.False(spec.ForbiddenText.Any(text.Contains),
                $"{spec.Id} L{level} removes unsupported promises");
        }

        int[] windows = { 0, 3, 5, 7 };
        int[] durations = { 60, 80, 100, 120 };
        for (int i = 0; i < windows.Length; i++)
        {
            int level = windows[i];
            CombatEffectDefinition[] statuses = ActiveStatuses(skill, level);
            if (spec.Id == "mage_cold_snap")
            {
                _test.Eq(statuses.Single().DurationTu, 60,
                    "cold snap conditional vulnerability remains 60 TU");
                continue;
            }
            if (DamageSkills.Contains(spec.Id) && level == 0)
            {
                _test.Eq(statuses.Length, 0, $"{spec.Id} status remains locked below level three");
                continue;
            }
            _test.Eq(statuses.Length, spec.Id == "mage_spellward" ? 2 : 1,
                $"{spec.Id} L{level} exposes its real status count");
            foreach (CombatEffectDefinition status in statuses)
                _test.Eq(status.DurationTu, durations[i],
                    $"{spec.Id} {status.StatusId} L{level} duration reaches the immutable definition");
        }
    }

    private void CheckSavedStatuses()
    {
        var cases = new[]
        {
            ("mage_dispel_wave", "marked", 3),
            ("mage_permafrost_field", "slow", 3),
            ("mage_mass_hypnosis", "rooted", 0),
            ("mage_null_zone", "rooted", 0),
            ("mage_sleep_dust", "sleeping", 0),
        };
        foreach (var value in cases)
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(value.Item1);
            CombatEffectDefinition status = ActiveStatuses(skill, value.Item3)
                .Single(effect => effect.StatusId == new StringName(value.Item2));
            BattleUnitState source = Unit("save_source", "player");
            BattleUnitState target = Unit("save_target", "enemy");
            using var resolver = new BattleDamageResolver();
            AttackEffectResolutionResult failed = resolver.ResolveEffects(source, target, new[] { status },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
            _test.True(failed.StatusEffectIds.Contains(status.StatusId),
                $"{value.Item1} failed {status.SaveAbility}/{status.SaveTag} save applies {status.StatusId}");
            _test.Eq(target.GetStatusEffect(status.StatusId)?.duration ?? -1, status.DurationTu,
                $"{value.Item1} stores the authored duration");
            target.EraseStatusEffect(status.StatusId);
            AttackEffectResolutionResult saved = resolver.ResolveEffects(source, target, new[] { status },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 20 }));
            _test.False(saved.StatusEffectIds.Contains(status.StatusId),
                $"{value.Item1} successful save prevents {status.StatusId}");
            target.AddSaveImmunityTagTyped(status.SaveTag);
            AttackEffectResolutionResult immune = resolver.ResolveEffects(source, target, new[] { status },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
            _test.False(immune.StatusEffectIds.Contains(status.StatusId),
                $"{value.Item1} {status.SaveTag} immunity prevents {status.StatusId}");
        }
    }

    private void CheckColdSnapCondition()
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_cold_snap");
        CombatEffectDefinition vulnerability = ActiveStatuses(skill, 7).Single();
        _test.Eq(vulnerability.RequiredTargetStatusId, new StringName("bone_chill"),
            "cold snap reads the real chill status");
        _test.Eq(vulnerability.RequiredTargetStatusMinStacks, 2,
            "cold snap requires two chill stacks");
        _test.Eq(vulnerability.MitigationTier, new StringName("double"),
            "cold snap grants the real freeze vulnerability tier");
        BattleUnitState source = Unit("cold_source", "player");
        BattleUnitState target = Unit("cold_target", "enemy");
        using var resolver = new BattleDamageResolver();
        AttackEffectResolutionResult absent = resolver.ResolveEffects(source, target,
            new[] { vulnerability }, DamageResolutionContext.Empty());
        _test.False(absent.StatusEffectIds.Contains(new StringName("freeze_vulnerability")),
            "cold snap does not invent vulnerability without chill");
        target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "bone_chill", source_unit_id = "other_mage", source_skill_id = "mage_bone_chill",
            stacks = 2, duration = 60, power = 1,
        });
        AttackEffectResolutionResult applied = resolver.ResolveEffects(source, target,
            new[] { vulnerability }, DamageResolutionContext.Empty());
        _test.True(applied.StatusEffectIds.Contains(new StringName("freeze_vulnerability")),
            "cold snap applies vulnerability to a surviving two-stack target");
        _test.Eq(target.GetStatusEffect("bone_chill")?.stacks ?? 0, 2,
            "cold snap does not consume chill stacks");
    }

    private void CheckSpellwardMitigation()
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_spellward");
        CombatEffectDefinition[] statuses = ActiveStatuses(skill, 7);
        CombatEffectDefinition spellward = statuses.Single(effect => effect.StatusId == "spellward");
        CombatEffectDefinition deathWard = statuses.Single(effect => effect.StatusId == "death_ward");
        _test.Eq(spellward.DamageCategory, new StringName("magic"),
            "spellward mitigates the real magic damage category");
        _test.Eq(spellward.MitigationTier, new StringName("half"),
            "spellward halves matching damage");
        _test.Eq(deathWard.DamageTag, new StringName("negative_energy"),
            "death ward is scoped to negative energy");
        _test.Eq(deathWard.MitigationTier, new StringName("immune"),
            "death ward grants negative-energy immunity");

        BattleUnitState source = Unit("ward_source", "player");
        BattleUnitState target = Unit("ward_target", "player");
        using var resolver = new FixedHitMaxDamageResolver();
        AttackEffectResolutionResult applied = resolver.ResolveEffects(source, target, statuses,
            DamageResolutionContext.Empty());
        _test.True(applied.StatusEffectIds.Contains(new StringName("spellward"))
            && applied.StatusEffectIds.Contains(new StringName("death_ward")),
            "one spellward cast applies both real statuses");

        CombatEffectDefinition force = TestSkillDefinitionProjection.BuildEffect(
            "damage", damageTag: "force", diceCount: 2, diceSides: 6);
        CombatEffectDefinition negative = TestSkillDefinitionProjection.BuildEffect(
            "damage", damageTag: "negative_energy", diceCount: 2, diceSides: 6);
        CombatEffectDefinition physical = TestSkillDefinitionProjection.BuildEffect(
            "damage", damageTag: "physical_slash", diceCount: 2, diceSides: 6);
        int hp = target.GetCurrentHp();
        AttackEffectResolutionResult forceResult = resolver.ResolveEffects(source, target,
            new[] { force }, DamageResolutionContext.Empty());
        _test.Eq(forceResult.HpDamage, 6, "spellward halves maximum 2D6 force damage");
        target.SetCurrentHp(hp);
        AttackEffectResolutionResult negativeResult = resolver.ResolveEffects(source, target,
            new[] { negative }, DamageResolutionContext.Empty());
        _test.Eq(negativeResult.HpDamage, 0, "death ward prevents negative-energy damage");
        target.SetCurrentHp(hp);
        AttackEffectResolutionResult physicalResult = resolver.ResolveEffects(source, target,
            new[] { physical }, DamageResolutionContext.Empty());
        _test.Eq(physicalResult.HpDamage, 12, "spellward does not halve physical damage");
    }

    private static CombatEffectDefinition[] ActiveStatuses(SkillDefinition skill, int level) =>
        skill.CombatProfile.EffectDefinitions
            .Where(effect => effect.EffectKind == BattleEffectKind.Status
                && effect.IsUnlockedAtSkillLevel(level))
            .ToArray();

    private static BattleUnitState Unit(StringName id, StringName faction)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, Vector2I.Zero, 3, 500);
        unit.attribute_snapshot.SetValue("intelligence", 18);
        unit.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        unit.attribute_snapshot.SetValue("strength", 10);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("willpower", 10);
        return unit;
    }
}
