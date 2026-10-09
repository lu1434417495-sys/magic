using System;
using System.Linq;
using Godot;

public partial class run_distinct_spell_ten_normalization_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private sealed record Spec(string Id, int Dice, int Ap, int Mp, int Cooldown, int Hit,
        string DamageTag, string Status, int StatusUnlock, int[] StatusDurations);
    private static readonly Spec[] Specs =
    {
        new("hex_of_frailty", 2, 1, 60, 10, 1, "negative_energy", "hex_of_frailty", 0, new[] { 60, 80, 100, 120 }),
        new("ice_lance", 3, 1, 90, 15, 2, "freeze", "frozen", 3, new[] { 0, 40, 60, 80 }),
        new("mana_burst", 3, 2, 80, 10, 0, "force", "marked", 3, new[] { 0, 80, 100, 120 }),
        new("memory_spike", 2, 1, 60, 10, 2, "psychic", "marked", 3, new[] { 0, 80, 100, 120 }),
        new("mirror_shard", 3, 2, 80, 10, 0, "force", "marked", 3, new[] { 0, 80, 100, 120 }),
        new("phantasmal_blade", 3, 2, 80, 10, 2, "psychic", "marked", 3, new[] { 0, 80, 100, 120 }),
        new("shadow_bolt", 2, 1, 60, 10, 1, "negative_energy", "marked", 3, new[] { 0, 80, 100, 120 }),
        new("shatter_lance", 3, 2, 80, 10, 2, "freeze", "frozen", 3, new[] { 0, 80, 100, 120 }),
        new("spark_javelin", 2, 1, 60, 10, 1, "lightning", "shocked", 3, new[] { 0, 60, 80, 80 }),
        new("spellbreaker", 3, 2, 80, 10, 2, "force", "marked", 3, new[] { 0, 80, 100, 120 }),
    };

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var profiles = BattleAnimationProfiles.Load(BattleAnimationProfiles.DefaultPath);
            foreach (Spec spec in Specs) Check(spec, profiles);
            _test.Eq(Specs.Select(spec => spec.Id).Distinct().Count(), 10, "exact ten-skill batch");
            _test.Eq(Specs.Select(spec => profiles.Variants[spec.Id].Template).Distinct().Count(), 10,
                "each skill binds its own animation template");
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        finally { RequestTestExit(_test.Finish("Distinct spell ten normalization regression")); }
    }

    private void Check(Spec spec, BattleAnimationProfiles profiles)
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_" + spec.Id);
        var combat = skill.CombatProfile;
        _test.True(BattleUnitSpellContentRules.Enabled(skill), $"{spec.Id} supported frozen single-contact path");
        _test.Eq(combat.AnimationProfileId, new StringName(spec.Id), "dedicated production profile");
        _test.True(BattleUnitSpellTemplateRules.Contains(profiles.Variants[spec.Id].Template), "profile accepts the captured single-target facts");
        _test.Eq(skill.NonCoreMaxLevel, 5, "ordinary cap preserved");
        _test.Eq(skill.MaxLevel, 7, "promotion cap preserved");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, "promotion growth preserved");
        _test.True(skill.MasteryCurve.SequenceEqual(new[] { 400, 1000, 2200, 4000, 6500, 9500, 13000 }), "mastery thresholds preserved");
        _test.Eq(combat.MasteryTriggerMode, new StringName("skill_damage_dice_max"), "existing mastery event preserved");
        _test.Eq(combat.MasteryAmountMode, new StringName("per_target_rank"), "existing mastery reward policy preserved");
        string unsupportedPromise = spec.Id switch
        {
            "mana_burst" => "不消耗冷却", "memory_spike" => "消耗+1", "mirror_shard" => "60%",
            "phantasmal_blade" => "140%", "shadow_bolt" => "奥脆", "shatter_lance" => "额外伤害",
            "spellbreaker" => "拆除", _ => "不存在的机制承诺",
        };
        _test.False(skill.Description.Contains(unsupportedPromise), "description omits the unsupported legacy promise");
        for (int level = 0; level <= 7; level++)
        {
            var effective = SkillEffectiveCombatDefinition.BuildUncached(skill, level);
            var effects = combat.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            var damage = effects.Single(e => e.EffectKind == BattleEffectKind.Damage);
            int dice = spec.Dice + (level == 0 ? 0 : (level + 1) / 2);
            int range = 5 + (level >= 3 ? 1 : 0) + (level == 7 ? 1 : 0);
            int hit = spec.Hit + (level == 7 && spec.Hit > 0 ? 1 : 0);
            _test.Eq(damage.DiceCount, dice, $"{spec.Id} L{level} damage retained");
            _test.Eq(damage.DamageTag, new StringName(spec.DamageTag), "damage type retained");
            _test.Eq(effective.RangeValue, range, "range retained");
            _test.Eq(effective.ResourceCosts.ApCost, spec.Ap, "AP retained");
            _test.Eq(effective.ResourceCosts.MpCost, spec.Mp, "MP retained");
            _test.Eq(effective.ResourceCosts.CooldownTu, spec.Cooldown - (level >= 5 ? 5 : 0), "cooldown retained");
            using var arguments = new Godot.Collections.Dictionary();
            string text = SkillLevelDescriptionFormatter.BuildLevelDescription(skill, level, arguments);
            _test.False(text.Contains('{') || text.Contains("++"), "resolved level text has no broken tokens or double plus");
            _test.False(text.Contains(unsupportedPromise), "level text does not restore an unsupported promise");
            _test.True(text.Contains($"{dice}D6") && text.Contains($"射程{range}格")
                && text.Contains($"{spec.Ap}AP/{spec.Mp}法力") && text.Contains($"加值+{hit}"), "description reflects authored values");
            var statuses = effects.Where(e => e.EffectKind == BattleEffectKind.Status).ToArray();
            _test.Eq(statuses.Length, level >= spec.StatusUnlock ? 1 : 0, "actual unlock window preserved");
            _test.Eq(text.Contains("当前等级不附加状态"), statuses.Length == 0, "locked status is not promised");
            foreach (var status in statuses)
            {
                int duration = spec.StatusDurations[level < 3 ? 0 : level < 5 ? 1 : level < 7 ? 2 : 3];
                _test.Eq(status.StatusId, new StringName(spec.Status), "status kind retained");
                _test.Eq(status.DurationTu, duration, "status duration retained");
                int power = spec.Id == "ice_lance" ? 1 : spec.Id == "spark_javelin" ? level == 7 ? 2 : 1
                    : level < 3 ? 1 : level < 7 ? 2 : 3;
                _test.Eq(status.Power, power, "status intensity retained");
                if (spec.Id == "hex_of_frailty")
                {
                    _test.Eq(status.DamageCategory, new StringName("magic"), "frailty remains magic-category vulnerability");
                    _test.Eq(status.MitigationTier, new StringName("double"), "frailty retains its authored mitigation tier");
                }
                _test.True(text.Contains($"{duration}TU") && text.Contains(BattleStatusSemanticTable.GetDisplayLabel(status.StatusId)), "status name and duration are readable");
            }
            _test.True(effects.All(e => e.EffectKind is BattleEffectKind.Damage or BattleEffectKind.Status), "no speculative gameplay effects added");
        }
    }
}
