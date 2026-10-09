using System;
using System.Linq;
using Godot;

// Production content -> effective levels, actual status consumers and practice grants.
public partial class run_arcane_grave_tempest_normalization_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (string id in new[] { "mage_arcane_cataclysm", "mage_grave_mist", "mage_tempest_ring" })
            {
                SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(id);
                CheckEffectiveContent(skill);
                CheckPractice(skill);
            }
            CheckGraveDebuff();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Arcane grave tempest normalization regression")); }
    }

    private void CheckEffectiveContent(SkillDefinition skill)
    {
        var combat = skill.CombatProfile;
        bool arcane = skill.SkillId == "mage_arcane_cataclysm";
        bool grave = skill.SkillId == "mage_grave_mist";
        _test.Eq(skill.NonCoreMaxLevel, 5, "existing ordinary cap remains five");
        _test.Eq(skill.MaxLevel, 7, "existing promoted cap remains seven");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, "advanced promotion reward remains 180");
        _test.Eq(skill.MasteryCurve.Take(5).Sum(), 800, "practice to ordinary cap is reachable");
        _test.Eq(skill.MasteryCurve.Sum(), 1680, "practice to promoted cap is explicit");
        _test.Eq(combat.MasteryTriggerModeKind, CombatSkillMasteryTriggerMode.DamageDealt,
            "practice requires effective HP or shield damage rather than exceptional dice");
        _test.Eq(combat.TargetSelectionModeKind, BattleTargetSelectionMode.SingleCoord, "one explicit ground anchor");
        for (int level = 0; level <= 7; level++)
        {
            var active = combat.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            var damage = active.Single(e => e.EffectKind == BattleEffectKind.Damage);
            int dice = (arcane ? 6 : 4) + (level + 1) / 2;
            _test.Eq(damage.DiceCount, dice, $"{skill.SkillId} L{level} preserves damage dice");
            _test.Eq(active.Length, level < 3 ? 1 : 2, "one damage plus the actual unlocked status");
            _test.Eq(damage.EffectTargetTeamFilter, new StringName("enemy"), "damage cannot hit the caster or allies");
            var costs = combat.GetEffectiveResourceCostValues(level);
            _test.Eq(costs.ApCost, grave ? 2 : 3, "AP cost preserved");
            _test.Eq(costs.MpCost, arcane ? 120 : 80, "MP cost preserved");
            _test.Eq(costs.AuraCost, arcane ? 1 : 0, "existing aura cost preserved");
            _test.Eq(combat.GetEffectiveRangeValue(level), arcane ? level < 3 ? 5 : 6 : grave ? level < 3 ? 4 : 5 : 0,
                "effective range matches the current role");
            _test.Eq(combat.GetEffectiveAreaValue(level), (grave ? 1 : 2) + (level == 7 ? 1 : 0),
                "promoted area upgrade remains real");
            _test.Eq(combat.GetEffectiveAttackResolutionMode(level), CombatSkillAttackResolutionMode.DirectEffect,
                "save-based damage has no obsolete attack check");
            string description = SkillLevelDescriptionFormatter.BuildLevelDescription(skill, level, new Godot.Collections.Dictionary());
            _test.False(description.Contains('{'), "level description resolves all variables");
            _test.True(description.Contains($"半径{combat.GetEffectiveAreaValue(level)}格"), "text exposes effective radius");
            _test.True(description.Contains($"{dice}D6"), "text exposes the active damage window");
            _test.True(description.Contains(level < 3 ? "尚未解锁" : grave ? "幻术豁免劣势" : arcane ? "承伤+10%" : "感电"),
                "text exposes only the unlocked effect");
        }
    }

    private void CheckPractice(SkillDefinition skill)
    {
        using var mastery = new BattleSkillMasteryService();
        var source = Unit("practice_source", "player");
        source.source_member_id = "practice_member";
        var target = Unit("practice_target", "enemy");
        foreach (int rank in new[] { 0, 1, 2 })
        {
            mastery.Clear();
            target.attribute_snapshot.SetValue("fortune_mark_target", rank);
            mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true, Damage = 1 });
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), rank + 1, "ordinary/elite/boss damage grants 1/2/3 practice");
        }
        mastery.Clear();
        target.attribute_snapshot.SetValue("fortune_mark_target", 0);
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true, ShieldAbsorbed = 1 });
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 1, "actual shield contact counts as practice");
        mastery.Clear();
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true }, additionalEffectApplied: true);
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0, "status-only refresh and zero damage give no damage practice");
        target.faction_id = "player";
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true, Damage = 10 });
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0, "friendly damage never grants practice");
    }

    private void CheckGraveDebuff()
    {
        var grave = TestSkillDefinitionProjection.LoadSkillDefinition("mage_grave_mist");
        var illusion = TestSkillDefinitionProjection.LoadSkillDefinition("mage_glitter_dust").CombatProfile.EffectDefinitions
            .First(e => e.EffectKind == BattleEffectKind.Damage);
        foreach (int level in new[] { 3, 5, 7 })
        {
            var effect = grave.CombatProfile.EffectDefinitions.Single(e => e.IsUnlockedAtSkillLevel(level) && e.EffectKind == BattleEffectKind.Status);
            var source = Unit("grave_source", "player");
            var target = Unit("grave_target", "enemy");
            using var resolver = new FixedRollDamageResolver();
            var context = DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 });
            var result = resolver.ResolveEffects(source, target, new[] { effect }, context);
            _test.True(result.StatusEffectIds.Contains(new StringName("hex_of_frailty")), "failed save applies real frailty");
            int penalty = level == 7 ? 3 : 2;
            _test.Eq(new BattleUnitReadView(target).GetAttackRollPenalty(), penalty, "attack resolver reads the configured penalty");
            var save = BattleSaveResolver.ResolveSaveResult(source, target, illusion,
                BattleSaveContext.WithSaveRollOverrides(new[] { 19, 2 }));
            _test.Eq(save.AdvantageState, new StringName("disadvantage"), "illusion save uses actual frailty disadvantage");
            _test.Eq(save.NaturalRoll, 2, "illusion disadvantage selects the lower die");
            resolver.ResolveEffects(source, target, new[] { effect }, context);
            _test.Eq(new BattleUnitReadView(target).GetAttackRollPenalty(), penalty, "refresh never doubles attack penalties");
            _test.Eq(target.GetStatusEffect("hex_of_frailty").stacks, 1, "frailty remains one refreshed instance");
            target.EraseStatusEffect("hex_of_frailty");
            _test.Eq(new BattleUnitReadView(target).GetAttackRollPenalty(), 0, "expiry or dispel restores attack modifiers");
            save = BattleSaveResolver.ResolveSaveResult(source, target, illusion,
                BattleSaveContext.WithSaveRollOverrides(new[] { 19, 2 }));
            _test.Eq(save.AdvantageState, new StringName("normal"), "expiry restores ordinary illusion saves");
            resolver.ResolveEffects(source, target, new[] { effect },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 20 }));
            _test.False(target.HasStatusEffect("hex_of_frailty"), "successful Will save prevents both debuffs");
        }
    }

    private static BattleUnitState Unit(StringName id, StringName faction)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, Vector2I.Zero, 1, 500);
        unit.attribute_snapshot.SetValue("intelligence", 18);
        unit.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        unit.attribute_snapshot.SetValue("willpower", 10);
        unit.attribute_snapshot.SetValue("agility", 10);
        return unit;
    }
}
