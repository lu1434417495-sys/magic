using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Checks differentiated authored levels and player-visible statements through production definitions.
public partial class run_spectral_ten_normalization_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    private sealed record Spec(string Id, bool Ground, int DiceSides, int StartDice, int EndDice,
        int StartRange, int EndRange, int Ap, int Mp, int Cooldown, string DamageTag,
        string Status, int StatusStartLevel);

    private static readonly Spec[] Specs =
    {
        new("bone_chill", false, 4, 1, 3, 4, 5, 1, 20, 180, "negative_energy", "bone_chill", 0),
        new("life_drain", false, 8, 4, 9, 2, 3, 2, 80, 10, "negative_energy", "marked", 3),
        new("phantom_cage", false, 4, 2, 6, 6, 9, 2, 80, 10, "psychic", "marked", 3),
        new("seal_of_binding", false, 8, 1, 4, 3, 5, 1, 60, 10, "force", "marked", 3),
        new("soul_cage", false, 6, 3, 6, 5, 7, 2, 80, 15, "negative_energy", "marked", 3),
        new("time_dilate", false, 10, 2, 6, 4, 5, 2, 80, 10, "force", "marked", 3),
        new("arcane_turret", true, 6, 4, 8, 6, 8, 2, 80, 15, "force", "marked", 3),
        new("crystal_sentinel", true, 10, 3, 7, 2, 3, 3, 100, 20, "physical_blunt", "marked", 3),
        new("ember_wisp", true, 6, 2, 5, 4, 5, 2, 80, 15, "fire", "burning", 3),
        new("frost_sprite", true, 4, 2, 5, 3, 4, 2, 80, 15, "freeze", "slow", 0),
    };

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var profiles = BattleAnimationProfiles.Load(BattleAnimationProfiles.DefaultPath);
            _test.Eq(Specs.Length, 10, "exact selected batch");
            _test.Eq(Specs.Select(spec => profiles.Variants[spec.Id].Template).Distinct().Count(), 10,
                "ten separately registered animation families");
            var skills = Specs.ToDictionary(spec => spec.Id,
                spec => TestSkillDefinitionProjection.LoadSkillDefinition("mage_" + spec.Id));
            foreach (Spec spec in Specs)
                CheckDefinition(spec, skills[spec.Id]);
            CheckTacticalRelationships(skills);
            CheckGroundFootprints(skills);
            CheckLocalBurstShapeValidation(skills["ember_wisp"]);
            CheckFrostSlow(skills["frost_sprite"]);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Spectral ten normalization regression")); }
    }

    private void CheckDefinition(Spec spec, SkillDefinition skill)
    {
        CombatSkillDefinition combat = skill.CombatProfile;
        bool bone = spec.Id == "bone_chill";
        _test.Eq(combat.AnimationProfileId, new StringName(spec.Id), $"{spec.Id} dedicated animation profile");
        _test.Eq(skill.NonCoreMaxLevel, 5, $"{spec.Id} normal cap retained");
        _test.Eq(skill.MaxLevel, 7, $"{spec.Id} promotion cap retained");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, $"{spec.Id} advanced growth retained");
        _test.True(skill.MasteryCurve.SequenceEqual(new[] { 400, 1000, 2200, 4000, 6500, 9500, 13000 }),
            $"{spec.Id} existing mastery pace retained");
        _test.Eq(combat.MasteryTriggerMode, new StringName(bone ? "status_applied" : "skill_damage_dice_max"),
            $"{spec.Id} mastery trigger retained");
        _test.Eq(combat.MasteryAmountMode, new StringName("per_target_rank"),
            $"{spec.Id} rank-based mastery retained");
        if (!spec.Ground)
            _test.True(BattleUnitSpellContentRules.Enabled(skill), $"{spec.Id} single-contact eligibility");
        else
            _test.Eq(combat.TargetSelectionModeKind, BattleTargetSelectionMode.SingleCoord,
                $"{spec.Id} uses one ground anchor");

        int priorDice = -1;
        int priorRange = -1;
        for (int level = 0; level <= 7; level++)
        {
            SkillEffectiveCombatDefinition effective = Effective(skill, level);
            CombatEffectDefinition[] effects = combat.EffectDefinitions
                .Where(effect => effect.IsUnlockedAtSkillLevel(level)).ToArray();
            CombatEffectDefinition damage = effects.Single(effect => effect.EffectKind == BattleEffectKind.Damage);
            CombatEffectDefinition status = effects.SingleOrDefault(effect => effect.EffectKind == BattleEffectKind.Status);

            _test.Eq(damage.DiceSides, spec.DiceSides, $"{spec.Id} L{level} dice family");
            _test.Eq(damage.DamageTag, new StringName(spec.DamageTag), $"{spec.Id} L{level} damage type");
            _test.True(damage.DiceCount >= priorDice, $"{spec.Id} L{level} damage does not regress");
            _test.True(effective.RangeValue >= priorRange, $"{spec.Id} L{level} reach does not regress");
            priorDice = damage.DiceCount;
            priorRange = effective.RangeValue;
            _test.Eq(effective.ResourceCosts.ApCost, spec.Ap, $"{spec.Id} L{level} AP retained");
            _test.Eq(effective.ResourceCosts.MpCost, bone && level >= 2 ? 15 : spec.Mp,
                $"{spec.Id} L{level} MP retained");
            _test.Eq(effective.ResourceCosts.CooldownTu,
                spec.Cooldown - (level >= 5 ? bone ? 20 : 5 : 0),
                $"{spec.Id} L{level} cooldown retained");
            _test.Eq(status != null, level >= spec.StatusStartLevel, $"{spec.Id} L{level} status unlock");
            if (status != null)
                _test.Eq(status.StatusId, new StringName(spec.Status), $"{spec.Id} L{level} status identity");

            using var arguments = new Godot.Collections.Dictionary();
            string description = SkillLevelDescriptionFormatter.BuildLevelDescription(skill, level, arguments);
            _test.False(description.Contains('{') || description.Contains("++"),
                $"{spec.Id} L{level} description tokens resolve");
            _test.True(description.Contains($"{damage.DiceCount}D{damage.DiceSides}"),
                $"{spec.Id} L{level} description exposes actual damage");
            _test.True(description.Contains($"射程{effective.RangeValue}"),
                $"{spec.Id} L{level} description exposes actual reach");
            _test.True(description.Contains($"{effective.ResourceCosts.ApCost}AP/{effective.ResourceCosts.MpCost}法力"),
                $"{spec.Id} L{level} description exposes actual cost");
            _test.Eq(description.Contains("当前等级不附加状态"), status == null,
                $"{spec.Id} L{level} description matches status availability");
            if (status != null)
                _test.True(description.Contains($"{status.DurationTu}TU"),
                    $"{spec.Id} L{level} description exposes actual status duration");
            if (spec.Ground)
            {
                _test.True(description.Contains("豁免成功减半"), $"{spec.Id} L{level} damage save is explicit");
                if (status != null)
                    _test.True(description.Contains("豁免失败"), $"{spec.Id} L{level} status save is explicit");
            }
            _test.True(effects.All(effect => effect.EffectKind is BattleEffectKind.Damage or BattleEffectKind.Status),
                $"{spec.Id} L{level} remains damage/status only");
        }

        _test.Eq(DamageAt(skill, 0).DiceCount, spec.StartDice, $"{spec.Id} opening damage identity");
        _test.Eq(DamageAt(skill, 7).DiceCount, spec.EndDice, $"{spec.Id} final damage identity");
        _test.Eq(Effective(skill, 0).RangeValue, spec.StartRange, $"{spec.Id} opening reach identity");
        _test.Eq(Effective(skill, 7).RangeValue, spec.EndRange, $"{spec.Id} final reach identity");
    }

    private void CheckTacticalRelationships(IReadOnlyDictionary<string, SkillDefinition> skills)
    {
        foreach (int level in new[] { 0, 7 })
        {
            int lifeDamage = MaximumDamage(DamageAt(skills["life_drain"], level));
            int soulDamage = MaximumDamage(DamageAt(skills["soul_cage"], level));
            int boneDamage = MaximumDamage(DamageAt(skills["bone_chill"], level));
            _test.True(lifeDamage > soulDamage && soulDamage > boneDamage,
                $"L{level} negative-energy damage pays for shorter reach");
            _test.True(Effective(skills["life_drain"], level).RangeValue
                    < Effective(skills["soul_cage"], level).RangeValue
                && Effective(skills["soul_cage"], level).RangeValue
                    > Effective(skills["bone_chill"], level).RangeValue,
                $"L{level} negative-energy reach separates burst, stable output and anti-heal");

            int sealDamage = MaximumDamage(DamageAt(skills["seal_of_binding"], level));
            int timeDamage = MaximumDamage(DamageAt(skills["time_dilate"], level));
            _test.True(sealDamage < timeDamage,
                $"L{level} force economy spell pays damage for its lower action cost");
            _test.True(Effective(skills["seal_of_binding"], level).ResourceCosts.ApCost
                    < Effective(skills["time_dilate"], level).ResourceCosts.ApCost,
                $"L{level} force economy spell keeps lower AP cost");
            _test.True(Effective(skills["arcane_turret"], level).RangeValue
                    > Effective(skills["time_dilate"], level).RangeValue,
                $"L{level} force turret pays damage for longest reach");
        }
        _test.True(MaximumDamage(DamageAt(skills["time_dilate"], 7))
                > MaximumDamage(DamageAt(skills["arcane_turret"], 7)),
            "final force impact spell exceeds the long-range turret's single-target damage");
    }

    private void CheckGroundFootprints(IReadOnlyDictionary<string, SkillDefinition> skills)
    {
        var state = new BattleState { map_size = new Vector2I(11, 11) };
        Vector2I center = new(5, 5);
        using var grid = new BattleGridService();
        for (int level = 0; level <= 7; level++)
        {
            List<Vector2I> fire = Area(grid, state, center, skills["ember_wisp"], level);
            List<Vector2I> frost = Area(grid, state, center, skills["frost_sprite"], level);
            _test.True(fire.Count > frost.Count, $"L{level} fire footprint remains larger than control frost");
        }

        List<Vector2I> fireFinal = Area(grid, state, center, skills["ember_wisp"], 7);
        _test.Eq(fireFinal.Count, 13, "fire diamond radius two has thirteen cells");
        _test.True(fireFinal.Contains(center + new Vector2I(2, 0)), "fire diamond includes axial distance two");
        _test.False(fireFinal.Contains(center + new Vector2I(2, 2)), "fire diamond excludes diagonal distance four");

        List<Vector2I> frostFinal = Area(grid, state, center, skills["frost_sprite"], 7);
        _test.Eq(frostFinal.Count, 5, "frost cross one has five cells");
        _test.True(frostFinal.Contains(center + Vector2I.Right), "frost cross includes one axial neighbor");
        _test.False(frostFinal.Contains(center + new Vector2I(1, 1)), "frost cross excludes diagonal neighbor");

        _test.Eq(Area(grid, state, center, skills["arcane_turret"], 7).Count, 1,
            "turret affects only its target cell");
        _test.Eq(Area(grid, state, center, skills["crystal_sentinel"], 3).Count, 5,
            "crystal sentinel unlocks a five-cell cross");
    }

    private void CheckLocalBurstShapeValidation(SkillDefinition ember)
    {
        var validator = new SkillDefinitionCombatProfileValidator(
            new SkillDefinitionDamageEffectValidator(), new SkillDefinitionExecuteEffectValidator());
        foreach (StringName shape in new StringName[] { "single", "cross", "diamond" })
        {
            var errors = new Godot.Collections.Array<string>();
            validator.AppendCombatProfileValidationErrors(errors, ember.SkillId,
                ember.CombatProfile.WithArea(shape, shape == "single" ? 0 : 1), ember);
            _test.False(errors.Any(error => error.Contains("requires a single/cross/diamond area")),
                $"local burst accepts target-centered {shape}");
        }
        foreach (StringName shape in new StringName[] { "line", "cone" })
        {
            var errors = new Godot.Collections.Array<string>();
            validator.AppendCombatProfileValidationErrors(errors, ember.SkillId,
                ember.CombatProfile.WithArea(shape, 2), ember);
            _test.True(errors.Any(error => error.Contains("requires a single/cross/diamond area")),
                $"local burst rejects directional {shape}");
        }
    }

    private void CheckFrostSlow(SkillDefinition frost)
    {
        int[] levels = { 0, 3, 5, 7 };
        int[] durations = { 60, 90, 120, 160 };
        int[] powers = { 1, 2, 2, 3 };
        for (int index = 0; index < levels.Length; index++)
        {
            int level = levels[index];
            CombatEffectDefinition slow = frost.CombatProfile.EffectDefinitions.Single(effect =>
                effect.IsUnlockedAtSkillLevel(level) && effect.EffectKind == BattleEffectKind.Status);
            _test.Eq(slow.StatusId, new StringName("slow"), $"frost L{level} applies slow");
            _test.Eq(slow.DurationTu, durations[index], $"frost L{level} slow duration");
            _test.Eq(slow.Power, powers[index], $"frost L{level} slow power");
            _test.Eq(slow.SaveAbility, new StringName("constitution"),
                $"frost L{level} slow uses constitution save");
            using var arguments = new Godot.Collections.Dictionary();
            string description = SkillLevelDescriptionFormatter.BuildLevelDescription(frost, level, arguments);
            _test.True(description.Contains("体质") && description.Contains("豁免失败"),
                $"frost L{level} description exposes independent constitution save");
        }

        CombatEffectDefinition finalSlow = frost.CombatProfile.EffectDefinitions.Single(effect =>
            effect.IsUnlockedAtSkillLevel(7) && effect.EffectKind == BattleEffectKind.Status);
        BattleStatusEffectState state = BattleStatusSemanticTable.MergeStatus(finalSlow, "spectral_test_source");
        _test.Eq(BattleStatusSemanticTable.GetMoveCostDelta(state), 3,
            "slow power resolves through the shared movement-cost semantic owner");
    }

    private static SkillEffectiveCombatDefinition Effective(SkillDefinition skill, int level) =>
        SkillEffectiveCombatDefinition.BuildUncached(skill, level);

    private static CombatEffectDefinition DamageAt(SkillDefinition skill, int level) =>
        skill.CombatProfile.EffectDefinitions.Single(effect =>
            effect.IsUnlockedAtSkillLevel(level) && effect.EffectKind == BattleEffectKind.Damage);

    private static int MaximumDamage(CombatEffectDefinition damage) =>
        checked(damage.DiceCount * damage.DiceSides + damage.DiceBonus);

    private static List<Vector2I> Area(BattleGridService grid, BattleState state,
        Vector2I center, SkillDefinition skill, int level)
    {
        SkillEffectiveCombatDefinition effective = Effective(skill, level);
        return grid.GetAreaCoords(state, center, effective.AreaPattern, effective.AreaValue);
    }
}
