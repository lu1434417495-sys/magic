using System;
using System.Linq;
using Godot;

public partial class run_elemental_ten_normalization_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private sealed record Spec(
        string Id,
        string Pattern,
        string DamageTag,
        string DamageAbility,
        string Status,
        string StatusAbility,
        int BaseDice,
        int Range,
        int Ap,
        int Mp,
        int Cooldown);

    private static readonly Spec[] Specs =
    {
        new("mage_inferno_pillar", "line", "fire", "agility", "burning", "agility", 4, 5, 2, 80, 10),
        new("mage_mud_wave", "cone", "physical_blunt", "agility", "marked", "willpower", 4, 4, 2, 80, 10),
        new("mage_phoenix_arc", "line", "fire", "agility", "burning", "agility", 4, 5, 2, 80, 10),
        new("mage_plasma_beam", "line", "lightning", "agility", "shocked", "constitution", 5, 6, 3, 100, 15),
        new("mage_stone_spike", "line", "physical_pierce", "agility", "marked", "willpower", 3, 4, 2, 60, 20),
        new("mage_thunder_lance", "line", "lightning", "agility", "shocked", "constitution", 4, 5, 2, 80, 20),
        new("mage_void_spike", "line", "negative_energy", "constitution", "marked", "willpower", 4, 5, 2, 80, 10),
        new("mage_ember_mine", "cross", "fire", "agility", "burning", "agility", 3, 4, 2, 60, 10),
        new("mage_runic_trap", "cross", "force", "agility", "marked", "willpower", 3, 4, 2, 60, 10),
        new("mage_mana_leech", "cross", "force", "agility", "marked", "willpower", 4, 4, 2, 80, 15),
    };

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (Spec spec in Specs)
                CheckDefinition(spec);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Elemental ten normalization regression"));
        }
    }

    private void CheckDefinition(Spec spec)
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(spec.Id);
        CombatSkillDefinition combat = skill.CombatProfile;
        _test.Eq(combat.TargetTeamFilter, new StringName("enemy"), $"{spec.Id} targets enemies");
        _test.Eq(combat.TargetSelectionModeKind, BattleTargetSelectionMode.SingleCoord, $"{spec.Id} uses one ground coordinate");
        _test.Eq(combat.AreaOriginMode, new StringName("target"), $"{spec.Id} is target centered");
        _test.Eq(combat.AreaDirectionMode, new StringName("target_vector"), $"{spec.Id} follows target direction");
        bool crossLadder = spec.Id is "mage_ember_mine" or "mage_runic_trap" or "mage_mana_leech";
        _test.Eq(combat.GetEffectiveAreaPattern(0), new StringName(crossLadder ? "single" : spec.Pattern), $"{spec.Id} keeps the authored area pattern");
        _test.Eq(combat.AnimationProfileId, new StringName(spec.Id[5..]), $"{spec.Id} has its own animation profile");
        _test.Eq(skill.NonCoreMaxLevel, 5, $"{spec.Id} ordinary cap preserved");
        _test.Eq(skill.MaxLevel, 7, $"{spec.Id} promoted cap preserved");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, $"{spec.Id} growth budget preserved");
        _test.True(skill.MasteryCurve.SequenceEqual(new[] { 400, 1000, 2200, 4000, 6500, 9500, 13000 }),
            $"{spec.Id} mastery curve preserved");

        for (int level = 0; level <= 7; level++)
        {
            var effective = SkillEffectiveCombatDefinition.BuildUncached(skill, level);
            var effects = combat.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            var damage = effects.Single(e => e.EffectKind == BattleEffectKind.Damage);
            int dice = spec.BaseDice + (level == 0 ? 0 : (level + 1) / 2);
            StringName expectedPattern = crossLadder && level < 3 ? "single" : spec.Pattern;
            int area = crossLadder ? (level < 3 ? 0 : level == 7 ? 2 : 1) : level == 7 ? 2 : 1;
            int range = spec.Range + (level >= 3 ? 1 : 0);
            _test.Eq(damage.DiceCount, dice, $"{spec.Id} L{level} damage dice preserved");
            _test.Eq(effective.RangeValue, range, $"{spec.Id} range preserved");
            _test.Eq(effective.AreaPattern, expectedPattern, $"{spec.Id} L{level} effective shape preserved");
            _test.Eq(effective.AreaValue, area, $"{spec.Id} L{level} area progression preserved");
            _test.Eq(effective.ResourceCosts.ApCost, spec.Ap, $"{spec.Id} AP preserved");
            _test.Eq(effective.ResourceCosts.MpCost, spec.Mp, $"{spec.Id} MP preserved");
            _test.Eq(effective.ResourceCosts.CooldownTu, spec.Cooldown - (level >= 5 ? 5 : 0), $"{spec.Id} cooldown preserved");
            _test.Eq(effects.Count(e => e.EffectKind == BattleEffectKind.Status), level < 3 ? 0 : 1,
                $"{spec.Id} status unlock window");
            string text = SkillLevelDescriptionFormatter.BuildLevelDescription(skill, level, new Godot.Collections.Dictionary());
            _test.False(text.Contains('{'), $"{spec.Id} L{level} description placeholders resolve");
            _test.True(text.Contains($"{dice}D6") && text.Contains($"射程{range}格"),
                $"{spec.Id} L{level} description follows effective values");
            if (crossLadder)
                _test.True(text.Contains(level < 3 ? "单格" : $"各臂延伸{area}格的十字范围"),
                    $"{spec.Id} L{level} description follows effective shape");
            else
                _test.True(text.Contains(spec.Pattern == "line" ? $"长{area * 2 + 1}格" : $"向前延伸{area}格"),
                    $"{spec.Id} L{level} text matches actual directional extent");
            _test.Eq(text.Contains("当前等级不附加状态"), level < 3, "description follows status unlock");
            _test.True(text.Contains("魔法豁免成功时伤害减半"), "damage save is explained");
            if (level >= 3)
            {
                var status = effects.Single(e => e.EffectKind == BattleEffectKind.Status);
                _test.Eq(status.StatusId, new StringName(spec.Status), $"{spec.Id} status remains authored");
                _test.Eq(status.SaveAbility, new StringName(spec.StatusAbility), $"{spec.Id} status has an independent save");
                _test.True(text.Contains("附加"), $"{spec.Id} L{level} description exposes the status");
                _test.True(text.Contains($"{status.DurationTu}TU"), "description follows authored status duration");
            }
        }

        var savedStatus = combat.EffectDefinitions.First(e => e.EffectKind == BattleEffectKind.Status);
        var source = BattleTestFixture.BuildUnit("source", "player", Vector2I.Zero, 3, 200);
        var target = BattleTestFixture.BuildUnit("target", "enemy", Vector2I.Right, 3, 200);
        source.attribute_snapshot.SetValue("intelligence", 16);
        using var resolver = new BattleDamageResolver();
        var failed = resolver.ResolveEffects(source, target, new[] { savedStatus },
            DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
        _test.True(failed.StatusEffectIds.Contains(savedStatus.StatusId), $"{spec.Id} failed status save applies status");
        target.EraseStatusEffect(savedStatus.StatusId);
        var passed = resolver.ResolveEffects(source, target, new[] { savedStatus },
            DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 20 }));
        _test.False(passed.StatusEffectIds.Contains(savedStatus.StatusId), $"{spec.Id} successful status save prevents status");
    }
}
