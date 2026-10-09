using System;
using System.Linq;
using Godot;

// Production definitions, effective text and runtime practice, without visual fixtures.
public partial class run_sunflare_terra_thunder_normalization_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (string id in new[] { "mage_sunflare_bomb", "mage_terra_pulse", "mage_thunderclap" })
            {
                SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(id);
                CheckContent(skill);
                CheckActualStatus(skill);
                CheckPractice(skill);
            }
            var thunder = TestSkillDefinitionProjection.LoadSkillDefinition("mage_thunderclap");
            _test.True(thunder.ContingencyAutomationProfile.CanBeStoredInContingency,
                "existing thunderclap contingency eligibility remains available");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Sunflare terra thunder normalization regression")); }
    }

    private void CheckContent(SkillDefinition skill)
    {
        var c = skill.CombatProfile;
        bool sun = skill.SkillId == "mage_sunflare_bomb";
        bool terra = skill.SkillId == "mage_terra_pulse";
        _test.Eq(skill.NonCoreMaxLevel, 5, "ordinary cap is preserved");
        _test.Eq(skill.MaxLevel, 7, "promotion cap is preserved");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, "advanced promotion budget is preserved");
        _test.Eq(skill.MasteryCurve.Take(5).Sum(), 800, "ordinary cap uses the normalized practice pace");
        _test.Eq(skill.MasteryCurve.Sum(), 1680, "promoted cap uses the normalized practice pace");
        _test.Eq(c.TargetSelectionModeKind, BattleTargetSelectionMode.SingleCoord, "one ground anchor");
        _test.Eq(c.MasteryTriggerModeKind, CombatSkillMasteryTriggerMode.DamageDealt, "actual damage practice");
        _test.Eq(c.GroundPresentationStyle, sun ? BattleGroundPresentationStyle.SunflareBomb
            : terra ? BattleGroundPresentationStyle.TerraPulse : BattleGroundPresentationStyle.Thunderclap,
            "each production skill binds its own fact style");
        for (int level = 0; level <= 7; level++)
        {
            var active = c.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            var damage = active.Single(e => e.EffectKind == BattleEffectKind.Damage);
            int dice = (sun ? 5 : 4) + (level + 1) / 2;
            _test.Eq(damage.DiceCount, dice, "damage dice are preserved at every level");
            _test.Eq(active.Length, level < 3 ? 1 : 2, "status unlock remains at level three");
            _test.True(active.All(e => e.EffectTargetTeamFilter == "enemy"), "all effects exclude allies");
            _test.Eq(c.GetEffectiveRangeValue(level), sun ? level < 3 ? 5 : 6 : 0, "range is preserved");
            _test.Eq(c.GetEffectiveAreaValue(level), (sun || terra ? 2 : 1) + (level == 7 ? 1 : 0), "radius is preserved");
            var costs = c.GetEffectiveResourceCostValues(level);
            _test.Eq(costs.ApCost, sun || terra ? 3 : 2, "AP is preserved");
            _test.Eq(costs.MpCost, sun ? 100 : 80, "MP is preserved");
            _test.Eq(costs.AuraCost, sun ? 1 : 0, "aura is preserved");
            _test.Eq(costs.CooldownTu, (sun ? 20 : terra ? 15 : 10) - (level >= 5 ? 5 : 0), "cooldown is preserved");
            string text = SkillLevelDescriptionFormatter.BuildLevelDescription(skill, level, new Godot.Collections.Dictionary());
            _test.False(text.Contains('{'), "all text placeholders resolve");
            _test.True(text.Contains($"半径{c.GetEffectiveAreaValue(level)}格") && text.Contains($"{dice}D6"), "text exposes effective damage and area");
            _test.True(text.Contains(level < 3 ? "尚未解锁" : sun ? "燃烧" : terra ? "后续承伤+10%" : "感电"), "text names the actual unlocked status");
            _test.False(text.Contains("致盲") || text.Contains("击退") || text.Contains("踉跄"), "text does not invent unsupported results");
        }
    }

    private void CheckActualStatus(SkillDefinition skill)
    {
        bool sun = skill.SkillId == "mage_sunflare_bomb";
        bool terra = skill.SkillId == "mage_terra_pulse";
        StringName statusId = sun ? "burning" : terra ? "marked" : "shocked";
        foreach (int level in new[] { 3, 5, 7 })
        {
            var effect = skill.CombatProfile.EffectDefinitions.Single(e => e.IsUnlockedAtSkillLevel(level)
                && e.EffectKind == BattleEffectKind.Status);
            var source = Unit("status_source", "player");
            var target = Unit("status_target", "enemy");
            var start = target.GetAnchorCoord();
            using var resolver = new BattleDamageResolver();
            var result = resolver.ResolveEffects(source, target, new[] { effect },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
            _test.True(result.StatusEffectIds.Contains(statusId), "failed independent save applies the configured status");
            _test.Eq(target.GetStatusEffect(statusId).duration, level == 3 ? 80 : level == 5 ? 100 : 120, "duration matches the authored level window");
            _test.Eq(target.GetAnchorCoord(), start, "status application does not move the target");
            _test.False(target.HasStatusEffect("blind") || target.HasStatusEffect("staggered"), "no invented blind or staggered state");
            if (sun)
            {
                var status = target.GetStatusEffect(statusId);
                _test.Eq(status.tick_interval_tu, 10, "burning ticks at its actual interval");
                _test.Eq(BattleStatusSemanticTable.RollTimelineTickDamage(status), level == 7 ? 3 : 2,
                    "single-source burning uses the actual intensity");
            }
            target.EraseStatusEffect(statusId);
            resolver.ResolveEffects(source, target, new[] { effect },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 20 }));
            _test.False(target.HasStatusEffect(statusId), "successful independent save prevents the status");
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
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), rank + 1, "ordinary elite boss contacts grant 1 2 3 practice");
        }
        mastery.Clear();
        target.attribute_snapshot.SetValue("fortune_mark_target", 0);
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true, ShieldAbsorbed = 1 });
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 1, "shield absorption is effective damage practice");
        mastery.Clear();
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true }, additionalEffectApplied: true);
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0, "status-only refresh gives no damage practice");
        target.faction_id = "player";
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true, Damage = 10 });
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0, "friendly damage gives no practice");
    }

    private static BattleUnitState Unit(StringName id, StringName faction)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, Vector2I.Zero, 1, 500);
        unit.attribute_snapshot.SetValue("intelligence", 18);
        unit.attribute_snapshot.SetValue("spell_proficiency_bonus", 2);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("willpower", 10);
        return unit;
    }
}
