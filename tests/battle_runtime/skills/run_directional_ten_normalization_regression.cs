using System;
using System.Linq;
using Godot;

public partial class run_directional_ten_normalization_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private sealed record Spec(string Id, string Shape, string Damage, string Status, int Dice, int Range, int Cooldown);
    private static readonly Spec[] Specs =
    {
        new("arc_net", "line", "雷电", "shocked", 4, 4, 10),
        new("fault_line", "line", "钝击", "marked", 4, 5, 10),
        new("flame_spear", "line", "火焰", "burning", 4, 5, 20),
        new("glacier_edge", "line", "寒冰", "slow", 4, 5, 20),
        new("phase_beam", "line", "力场", "marked", 4, 6, 10),
        new("soul_chain", "line", "负能量", "marked", 4, 5, 10),
        new("confusion_wave", "cone", "心灵", "marked", 3, 4, 10),
        new("prism_spray", "cone", "光耀", "marked", 4, 4, 10),
        new("scorch_wave", "cone", "火焰", "burning", 4, 4, 20),
        new("snowblind", "cone", "寒冰", "slow", 3, 4, 10),
    };

    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            foreach (Spec spec in Specs) CheckDefinition(spec);
            CheckPreviewSamples();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Directional ten normalization regression")); }
    }

    private void CheckDefinition(Spec spec)
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_" + spec.Id);
        CombatSkillDefinition combat = skill.CombatProfile;
        _test.Eq(combat.TargetTeamFilter, new StringName("enemy"), $"{spec.Id} targets enemies, including confusion wave");
        _test.Eq(combat.TargetSelectionModeKind, BattleTargetSelectionMode.SingleCoord, "explicit single ground coordinate");
        _test.Eq(combat.AreaOriginMode, new StringName("target"), "preserves target-centered origin");
        _test.Eq(combat.AnimationProfileId, new StringName(spec.Id), "independent presentation binding");
        _test.Eq(skill.NonCoreMaxLevel, 5, "ordinary cap preserved");
        _test.Eq(skill.MaxLevel, 7, "promoted cap preserved");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, "growth budget preserved");
        _test.True(skill.MasteryCurve.SequenceEqual(new[] { 400, 1000, 2200, 4000, 6500, 9500, 13000 }),
            "authored practice curve is not silently rebalanced");
        for (int level = 0; level <= 7; level++)
        {
            var effective = SkillEffectiveCombatDefinition.BuildUncached(skill, level);
            var effects = combat.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            var damage = effects.Single(e => e.EffectKind == BattleEffectKind.Damage);
            int dice = spec.Dice + (level == 0 ? 0 : (level + 1) / 2);
            int area = level == 7 ? 2 : 1;
            int range = spec.Range + (level >= 3 ? 1 : 0);
            _test.Eq(damage.DiceCount, dice, $"{spec.Id} L{level} authored dice");
            _test.Eq(effective.RangeValue, range, "range preserved");
            _test.Eq(effective.AreaValue, area, "area progression preserved");
            _test.Eq(effective.AreaPattern, new StringName(spec.Shape), "directional shape preserved");
            _test.Eq(effective.ResourceCosts.ApCost, 2, "AP preserved");
            _test.Eq(effective.ResourceCosts.MpCost, 80, "MP preserved");
            _test.Eq(effective.ResourceCosts.CooldownTu, spec.Cooldown - (level >= 5 ? 5 : 0), "cooldown preserved");
            _test.Eq(effects.Count(e => e.EffectKind == BattleEffectKind.Status), level < 3 ? 0 : 1, "status unlock window");
            string text = SkillLevelDescriptionFormatter.BuildLevelDescription(skill, level, new Godot.Collections.Dictionary());
            _test.False(text.Contains('{'), "all level placeholders resolve");
            _test.True(text.Contains($"{dice}D6{spec.Damage}伤害") && text.Contains($"射程{range}格"), "text follows effective dice and range");
            _test.True(text.Contains(spec.Shape == "line" ? $"长{area * 2 + 1}格" : $"向前延伸{area}格"), "text follows actual shape extent");
            _test.Eq(text.Contains("当前等级不附加状态"), level < 3, "text follows status unlock");
            if (level >= 3)
            {
                var status = effects.Single(e => e.EffectKind == BattleEffectKind.Status);
                _test.Eq(status.StatusId, new StringName(spec.Status), "actual authored status remains");
                _test.True(text.Contains($"{status.DurationTu}TU"), "text follows real duration");
            }
        }
        var savedStatus = combat.EffectDefinitions.First(e => e.EffectKind == BattleEffectKind.Status);
        var source = BattleTestFixture.BuildUnit("source", "player", Vector2I.Zero, 3, 200);
        var target = BattleTestFixture.BuildUnit("target", "enemy", Vector2I.Right, 3, 200);
        source.attribute_snapshot.SetValue("intelligence", 16);
        using var resolver = new BattleDamageResolver();
        var failed = resolver.ResolveEffects(source, target, new[] { savedStatus },
            DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
        _test.True(failed.StatusEffectIds.Contains(savedStatus.StatusId), "failed independent status save applies status");
        target.EraseStatusEffect(savedStatus.StatusId);
        var passed = resolver.ResolveEffects(source, target, new[] { savedStatus },
            DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 20 }));
        _test.False(passed.StatusEffectIds.Contains(savedStatus.StatusId), "successful independent status save prevents status");
    }

    private void CheckPreviewSamples()
    {
        foreach (var kind in Enum.GetValues<BattleAnimationPreviewKind>().Where(BattleAnimationPreviewSample.IsDirectionalTen))
            foreach (var result in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Save,
                BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Kill, BattleAnimationPreviewResult.Blocked,
                BattleAnimationPreviewResult.Fizzle })
            {
                var sample = BattleAnimationPreviewSample.Create(new(kind, result, "battle.unit.player.mage", BattleFacing.East, 4, 2, 5));
                var fact = (BattleGroundImpactPresentation)sample.Action;
                _test.Eq(fact.UnitsBefore.Select(unit => unit.UnitId).Distinct().Count(), fact.UnitsBefore.Count,
                    "preview branch keeps unique participants");
                _test.Eq(fact.Released, result != BattleAnimationPreviewResult.Fizzle, "preview interruption is truthful");
                _test.True(fact.Targets.All(hit => fact.AllowedCells.Any(cell => cell.Coord == hit.TargetBefore.Anchor)),
                    "preview targets stay within the displayed directional area");
                _test.True(fact.BlockedCells.All(cell => !fact.AllowedCells.Contains(cell)), "preview blocking partitions the area");
                if (result == BattleAnimationPreviewResult.Save)
                {
                    string[] abilities = kind switch
                    {
                        BattleAnimationPreviewKind.ConfusionWave => new[] { "willpower" },
                        BattleAnimationPreviewKind.ArcNet => new[] { "agility", "constitution" },
                        BattleAnimationPreviewKind.GlacierEdge or BattleAnimationPreviewKind.SoulChain
                            or BattleAnimationPreviewKind.Snowblind => new[] { "constitution", "willpower" },
                        BattleAnimationPreviewKind.FlameSpear or BattleAnimationPreviewKind.ScorchWave
                            => new[] { "agility", "agility" },
                        _ => new[] { "agility", "willpower" },
                    };
                    _test.True(fact.Targets.All(hit => hit.SaveResults.Select(save => save.Ability.ToString())
                        .SequenceEqual(abilities)), "damage and status preview saves retain independent abilities");
                    string tag = kind == BattleAnimationPreviewKind.ConfusionWave ? "illusion" : "magic";
                    _test.True(fact.Targets.All(hit => hit.SaveResults.All(save => save.SaveTag == tag)),
                        "preview save tags match the authored effect category");
                }
            }
    }
}
