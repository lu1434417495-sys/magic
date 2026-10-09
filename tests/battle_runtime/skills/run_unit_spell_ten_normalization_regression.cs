using System;
using System.Linq;
using Godot;

public partial class run_unit_spell_ten_normalization_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private sealed record Spec(string Id, int Dice, int Ap, int Mp, int Range, int Cooldown, string Tag);
    private static readonly Spec[] Specs =
    {
        new("ashen_mark", 2, 1, 60, 5, 10, "fire"),
        new("black_flame", 3, 2, 80, 5, 10, "negative_energy"),
        new("boulder_throw", 3, 2, 80, 5, 10, "physical_blunt"),
        new("cinder_bolt", 2, 1, 60, 5, 10, "fire"),
        new("conductive_mark", 2, 1, 60, 5, 10, "lightning"),
        new("cryo_lock", 2, 2, 80, 5, 10, "freeze"),
        new("earthen_grasp", 2, 1, 70, 4, 10, "physical_blunt"),
        new("ether_pull", 2, 1, 60, 5, 10, "force"),
        new("fear_whisper", 2, 1, 60, 5, 10, "psychic"),
        new("glacial_prison", 2, 2, 80, 5, 15, "freeze"),
    };
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { foreach (var spec in Specs) Check(spec); }
        catch (Exception e) { _test.Fail(e.ToString()); }
        finally { RequestTestExit(_test.Finish("Unit spell ten normalization regression")); }
    }
    private void Check(Spec spec)
    {
        var skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_" + spec.Id);
        var combat = skill.CombatProfile;
        _test.True(BattleUnitSpellContentRules.Enabled(skill), "production single-unit spell eligible");
        _test.Eq(combat.AnimationProfileId, new StringName(spec.Id), "independent profile bound");
        _test.Eq(skill.NonCoreMaxLevel, 5, "ordinary cap retained");
        _test.Eq(skill.MaxLevel, 7, "promotion cap retained");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, "advanced promotion budget retained");
        _test.True(skill.MasteryCurve.SequenceEqual(new[] { 400, 1000, 2200, 4000, 6500, 9500, 13000 }), "mastery pace retained");
        for (int level = 0; level <= 7; level++)
        {
            var effective = SkillEffectiveCombatDefinition.BuildUncached(skill, level);
            var active = combat.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            var damage = active.Single(e => e.EffectKind == BattleEffectKind.Damage);
            int dice = spec.Dice + (level == 0 ? 0 : (level + 1) / 2);
            int range = spec.Range + (level >= 3 ? 1 : 0) + (level == 7 ? 1 : 0);
            _test.Eq(damage.DiceCount, dice, $"{spec.Id} L{level} authored damage");
            _test.Eq(damage.DamageTag, new StringName(spec.Tag), "damage type retained");
            _test.Eq(effective.RangeValue, range, "range retained");
            _test.Eq(effective.ResourceCosts.ApCost, spec.Ap, "AP retained");
            _test.Eq(effective.ResourceCosts.MpCost, spec.Mp, "MP retained");
            _test.Eq(effective.ResourceCosts.CooldownTu, spec.Cooldown - (level >= 5 ? 5 : 0), "cooldown retained");
            using var arguments = new Godot.Collections.Dictionary();
            string text = SkillLevelDescriptionFormatter.BuildLevelDescription(skill, level, arguments);
            _test.False(text.Contains('{'), "level text resolves placeholders");
            _test.True(text.Contains($"{dice}D6") && text.Contains($"射程{range}格"), "description matches effective damage/range");
            _test.True(text.Contains($"{spec.Ap}AP/{spec.Mp}法力"), "description exposes full costs");
            var statuses = active.Where(e => e.EffectKind == BattleEffectKind.Status).ToArray();
            _test.Eq(text.Contains("当前等级不附加状态"), statuses.Length == 0, "status lock is visible");
            foreach (var status in statuses)
            {
                _test.True(text.Contains($"{status.DurationTu}TU"), "status duration agrees with effective level");
                _test.False(BattleStatusSemanticTable.GetDisplayLabel(status.StatusId) == status.StatusId.ToString(),
                    "batch statuses have readable localized labels");
            }
            _test.True(active.All(e => e.EffectKind is BattleEffectKind.Damage or BattleEffectKind.Status), "no unapproved movement/extra mechanic added");
        }
    }
}
