using System;
using System.Linq;
using Godot;

// Production definitions, effective levels, save/status outcomes and practice.
public partial class run_ball_whiteout_glitter_normalization_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (string id in new[] { "mage_ball_lightning", "mage_whiteout", "mage_glitter_dust" })
            {
                SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(id);
                CheckContent(skill);
                CheckStatusSaves(skill);
                CheckPractice(skill);
            }
            CheckGlitterIllusionSaveImmunity();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Ball whiteout glitter normalization regression")); }
    }

    private void CheckContent(SkillDefinition skill)
    {
        var combat = skill.CombatProfile;
        bool ball = skill.SkillId == "mage_ball_lightning";
        bool whiteout = skill.SkillId == "mage_whiteout";
        bool glitter = skill.SkillId == "mage_glitter_dust";
        string statusId = ball ? "shocked" : whiteout ? "slow" : "marked";
        StringName damageTag = ball ? "lightning" : whiteout ? "freeze" : "psychic";
        StringName damageSave = ball ? "agility" : whiteout ? "constitution" : "willpower";
        StringName statusSave = glitter ? "willpower" : ball ? "constitution" : "willpower";
        StringName saveTag = glitter ? "illusion" : "magic";

        _test.Eq(skill.NonCoreMaxLevel, 5, $"{skill.SkillId} ordinary cap remains five");
        _test.Eq(skill.MaxLevel, 7, $"{skill.SkillId} promoted cap remains seven");
        _test.Eq(skill.AttributeGrowthProgress.Values.Sum(), 180, $"{skill.SkillId} promotion budget remains 180");
        _test.Eq(skill.MasteryCurve.Take(5).Sum(), 800, $"{skill.SkillId} ordinary practice pace is normalized");
        _test.Eq(skill.MasteryCurve.Sum(), 1680, $"{skill.SkillId} promoted practice pace is normalized");
        _test.Eq(combat.TargetSelectionModeKind, BattleTargetSelectionMode.SingleCoord, $"{skill.SkillId} uses one ground coordinate");
        _test.Eq(combat.MasteryTriggerModeKind, CombatSkillMasteryTriggerMode.DamageDealt, $"{skill.SkillId} practice uses actual damage");

        for (int level = 0; level <= 7; level++)
        {
            var active = combat.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            var damage = active.Single(e => e.EffectKind == BattleEffectKind.Damage);
            int expectedDice = (glitter ? 3 : 4) + (level + 1) / 2;
            _test.Eq(damage.DiceCount, expectedDice, $"{skill.SkillId} L{level} damage dice");
            _test.Eq(damage.DamageTag, damageTag, $"{skill.SkillId} L{level} damage tag");
            _test.Eq(damage.SaveAbility, damageSave, $"{skill.SkillId} L{level} damage save ability");
            _test.Eq(damage.SaveTag, saveTag, $"{skill.SkillId} L{level} damage save tag");
            _test.True(damage.SavePartialOnSuccess, $"{skill.SkillId} L{level} save halves damage");
            _test.True(active.All(e => e.EffectTargetTeamFilter == "enemy"), $"{skill.SkillId} L{level} effects exclude allies");
            _test.Eq(active.Length, level < 3 ? 1 : 2, $"{skill.SkillId} L{level} status unlock window");
            if (level >= 3)
            {
                var status = active.Single(e => e.EffectKind == BattleEffectKind.Status);
                _test.Eq(status.StatusId, statusId, $"{skill.SkillId} L{level} status id");
                _test.Eq(status.SaveAbility, statusSave, $"{skill.SkillId} L{level} status save ability");
                _test.Eq(status.SaveTag, saveTag, $"{skill.SkillId} L{level} status save tag");
                _test.Eq(status.Power, level == 7 ? 3 : 2, $"{skill.SkillId} L{level} status power");
                _test.Eq(status.DurationTu, level < 5 ? 80 : level < 7 ? 100 : 120, $"{skill.SkillId} L{level} status duration");
            }

            var costs = combat.GetEffectiveResourceCostValues(level);
            _test.Eq(combat.GetEffectiveAttackResolutionMode(level), CombatSkillAttackResolutionMode.DirectEffect,
                $"{skill.SkillId} L{level} uses direct effect resolution");
            _test.Eq(combat.GetEffectiveRangeValue(level), (ball || glitter) && level >= 3 ? 5 : whiteout && level >= 3 ? 6 : ball || glitter ? 4 : 5,
                $"{skill.SkillId} L{level} range");
            _test.Eq(combat.GetEffectiveAreaValue(level), (whiteout ? 2 : 1) + (level == 7 ? 1 : 0),
                $"{skill.SkillId} L{level} radius");
            _test.Eq(costs.ApCost, whiteout ? 3 : 2, $"{skill.SkillId} L{level} AP cost");
            _test.Eq(costs.MpCost, ball ? 80 : whiteout ? 100 : 60, $"{skill.SkillId} L{level} MP cost");
            _test.Eq(costs.CooldownTu, (ball ? 10 : whiteout ? 15 : 20) - (level >= 5 ? 5 : 0), $"{skill.SkillId} L{level} cooldown");

            if (glitter)
            {
                _test.True(damage.EffectCategories.Contains(new StringName("mental_attack"))
                    && damage.EffectCategories.Contains(new StringName("psychic")),
                    $"{skill.SkillId} L{level} damage keeps mental effect categories");
            }

            string text = SkillLevelDescriptionFormatter.BuildLevelDescription(skill, level, new Godot.Collections.Dictionary());
            _test.False(text.Contains('{'), $"{skill.SkillId} L{level} text resolves placeholders");
            _test.True(text.Contains($"半径{combat.GetEffectiveAreaValue(level)}格") && text.Contains($"{expectedDice}D6"),
                $"{skill.SkillId} L{level} text exposes radius and damage");
            _test.True(text.Contains("豁免") && text.Contains(glitter ? "幻术" : "魔法"),
                $"{skill.SkillId} L{level} text exposes save semantics");
            _test.True(text.Contains(level < 3 ? "尚未解锁" : statusId switch
            {
                "shocked" => "感电",
                "slow" => "减速",
                _ => "标记",
            }), $"{skill.SkillId} L{level} text names the actual status");
            _test.False(text.Contains("召唤") || text.Contains("盲目") || text.Contains("禁止反击"),
                $"{skill.SkillId} L{level} text has no unsupported legacy result");
        }
    }

    private void CheckStatusSaves(SkillDefinition skill)
    {
        foreach (int level in new[] { 3, 5, 7 })
        {
            var status = skill.CombatProfile.EffectDefinitions.Single(e =>
                e.IsUnlockedAtSkillLevel(level) && e.EffectKind == BattleEffectKind.Status);
            var source = Unit("status_source", "player");
            var target = Unit("status_target", "enemy");
            using var resolver = new BattleDamageResolver();
            var failed = resolver.ResolveEffects(source, target, new[] { status },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
            _test.True(failed.StatusEffectIds.Contains(status.StatusId), $"{skill.SkillId} L{level} failed save applies status");
            _test.Eq(target.GetStatusEffect(status.StatusId).duration, status.DurationTu,
                $"{skill.SkillId} L{level} status duration reaches runtime");
            target.EraseStatusEffect(status.StatusId);
            var saved = resolver.ResolveEffects(source, target, new[] { status },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 20 }));
            _test.False(saved.StatusEffectIds.Contains(status.StatusId), $"{skill.SkillId} L{level} successful save prevents status");
        }
    }

    private void CheckGlitterIllusionSaveImmunity()
    {
        SkillDefinition glitter = TestSkillDefinitionProjection.LoadSkillDefinition("mage_glitter_dust");
        var status = glitter.CombatProfile.EffectDefinitions.First(e => e.EffectKind == BattleEffectKind.Status);
        var source = Unit("illusion_source", "player");
        var target = Unit("illusion_immune", "enemy");
        target.AddSaveImmunityTagTyped("illusion");
        using var resolver = new BattleDamageResolver();
        var result = resolver.ResolveEffects(source, target, new[] { status },
            DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
        _test.False(result.StatusEffectIds.Contains(status.StatusId), "illusion save immunity blocks Glitter Dust status");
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
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), rank + 1, $"{skill.SkillId} rank {rank} grants per-target practice");
        }
        mastery.Clear();
        target.attribute_snapshot.SetValue("fortune_mark_target", 0);
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true, ShieldAbsorbed = 1 });
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 1, $"{skill.SkillId} shield absorption grants practice");
        mastery.Clear();
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true }, additionalEffectApplied: true);
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0, $"{skill.SkillId} status-only result grants no practice");
        target.faction_id = "player";
        mastery.RecordTargetResult(source, target, skill, new AttackEffectResolutionResult { Applied = true, Damage = 10 });
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0, $"{skill.SkillId} friendly damage grants no practice");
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
