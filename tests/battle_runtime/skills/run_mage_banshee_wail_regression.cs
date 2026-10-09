using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_mage_banshee_wail_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly StringName SkillId = "mage_banshee_wail";
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var skill = TestSkillDefinitionProjection.LoadSkillDefinition(SkillId, "banshee-wail");
            LevelsAndSaves(skill); CommandsAndPreview(skill); Mastery(skill);
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Banshee wail regression"));
    }
    private void LevelsAndSaves(SkillDefinition skill)
    {
        for (int level = 0; level <= 7; level++)
        {
            var combat = skill.CombatProfile;
            var effect = Effect(skill, level);
            var cost = combat.GetEffectiveResourceCostValues(level);
            _test.Eq(cost.ApCost, 1, "One AP at every level");
            _test.Eq(cost.MpCost, level == 0 ? 70 : level < 6 ? 60 : 55, "MP progression");
            _test.Eq(cost.CooldownTu, level < 4 ? 160 : 120, "Cooldown progression");
            _test.Eq(combat.GetEffectiveRangeValue(level), 0, "Source centered");
            _test.Eq(combat.GetEffectiveAreaPattern(level), "radius", "Omnidirectional footprint");
            _test.Eq(combat.GetEffectiveAreaValue(level), level < 2 ? 1 : 2, "Radius progression");
            _test.Eq(effect.DiceCount, level < 3 ? 4 : level < 7 ? 5 : 7, "Damage progression");
            _test.Eq(effect.DurationTu, level < 5 ? 40 : 60, "Fear progression");
            foreach (int roll in new[] { 1, 20 })
            {
                var source = Unit("caster", "player", new(3, 3), skill, level);
                var target = Unit("target", "enemy", new(3, 4));
                using var resolver = new FixedHitMaxDamageResolver();
                var result = resolver.ResolveEffects(source, target, new[] { effect },
                    DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { roll }));
                _test.Eq(result.Damage, effect.DiceCount * 6 / (roll == 20 ? 2 : 1), "Save gives full or half damage");
                _test.Eq(result.SaveResults.Length, 1, "Fear shares the damage save");
                _test.Eq(target.HasStatusEffect("frightened"), roll == 1, "Fear follows save failure");
                _test.Eq(new BattleRuntimeSkillTurnResolver().HasCounterattackLockStatus(target), roll == 1, "Fear locks counterattack");
                _test.False(new BattleRuntimeSkillTurnResolver().ResolveTurnControlStatusResult(target, new BattleEventBatch()).SkipTurn,
                    "Fear does not remove the target's turn");
                _test.Eq(target.GetCurrentAp(), 1, "Fear preserves action points");
            }
        }
        foreach (string branch in new[] { "kill", "shield", "immune" })
        {
            var source = Unit("caster", "player", new(3, 3), skill);
            var target = Unit("target", "enemy", new(3, 4));
            if (branch == "kill") target.SetCurrentHp(1);
            if (branch == "shield") target.ReplaceShieldStateTyped(100, 100, 100, "shield", target.unit_id, "test");
            if (branch == "immune") target.SetStatusEffect(new() { status_id = "magic_immune", duration = 100, stacks = 1,
                save_immunity_tags = new List<StringName> { "magic" } });
            using var resolver = new FixedHitMaxDamageResolver();
            var result = resolver.ResolveEffects(source, target, new[] { Effect(skill, 0) },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
            _test.Eq(target.HasStatusEffect("frightened"), branch == "shield", "Dead or magic-immune targets gain no fear; a shield alone gives no control immunity");
            if (branch == "shield") _test.Eq(result.ShieldAbsorbed, 24, "Damage is absorbed once");
        }
    }
    private void CommandsAndPreview(SkillDefinition skill)
    {
        foreach (var facing in Enum.GetValues<BattleFacing>())
        {
            var source = Unit("caster", "player", new(3, 3), skill, 7); source.SetFacing(facing);
            var ally = Unit("ally", "player", new(4, 3));
            var enemies = new[] { Unit("west", "enemy", new(2, 3)), Unit("north", "enemy", new(3, 2)),
                Unit("south", "enemy", new(3, 4)), Unit("corner", "enemy", new(5, 5)), Unit("outside", "enemy", new(6, 3)) };
            using var fixture = BattleTestFixture.CreateFlatBattle("banshee_wail", new(9, 9), new[] { source, ally }, enemies);
            fixture.Runtime.setup(null, new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
            fixture.Runtime.SetupStateForTests(fixture.State);
            fixture.State.active_unit_id = source.unit_id; fixture.State.phase = "unit_acting";
            var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = source.unit_id, skill_id = SkillId,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = source.GetAnchorCoord() };
            try
            {
                var preview = fixture.Runtime.PreviewCommand(command);
                try
                {
                    _test.True(preview.allowed, "Self-centered coordinate command is legal");
                    _test.True(preview.StatusContributionPreviewsTyped.Any(s => s.StatusId == "frightened"), "Preview carries fear");
                    _test.True(preview.StatusContributionPreviewsTyped.Any(s => s.SummaryText.Contains("不能反击")), "Preview describes the actual control");
                    using var scorer = new BattleAiScoreService();
                    var context = new BattleAiContext { state = fixture.State, unit_state = source, grid_service = fixture.Runtime._grid_service };
                    context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
                    scorer.BeginDecisionScope(fixture.State, source);
                    try
                    {
                        int Control() => scorer.BuildSkillScoreInput(context, skill, command, preview, new[] { Effect(skill, 7) },
                            new Dictionary<string, object> { ["desired_min_distance"] = 0, ["desired_max_distance"] = 2 }).estimated_control_probability_basis_points;
                        int initial = Control();
                        _test.True(initial > 0, "AI values the failure-branch control");
                        foreach (var enemy in enemies.Take(4)) enemy.SetStatusEffect(new() { status_id = "frightened", duration = 100,
                            stacks = 1, power = 1, lock_counterattack = true });
                        _test.Eq(Control(), 0, "Existing longer fear has no marginal control value in the same decision");
                        foreach (var enemy in enemies) enemy.EraseStatusEffect("frightened");
                        _test.Eq(Control(), initial, "Clearing fear restores the candidate value");
                    }
                    finally { scorer.EndDecisionScope(); }
                    _test.Eq(source.GetCurrentMp(), 200, "Preview preserves resources");
                    _test.False(enemies[0].HasStatusEffect("frightened"), "Preview does not mutate targets");
                }
                finally { BattleTestFixture.DisposeBattlePreview(preview); }
                fixture.Runtime.ConfigureDamageResolverForTests(new FixedFailedSaveDamageResolver());
                fixture.Runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
                fixture.Runtime.IssueCommand(command)?.Dispose();
                _test.True(enemies.Take(4).All(t => t.HasStatusEffect("frightened") && t.GetCurrentHp() < 1000), "All sides and Chebyshev corner affected regardless of facing");
                _test.Eq(enemies[4].GetCurrentHp(), 1000, "Outside the real radius remains untouched");
                _test.Eq(ally.GetCurrentHp(), 1000, "Friendly unit inside the radius remains untouched");
                _test.Eq(source.GetCurrentMp(), 145, "One MP payment");
                _test.Eq(source.GetCurrentAp(), 0, "One AP payment");
            }
            finally { BattleTestFixture.DisposeBattleCommand(command); }
        }
    }
    private void Mastery(SkillDefinition skill)
    {
        var source = Unit("caster", "player", new(3, 3), skill);
        var target = Unit("target", "enemy", new(3, 4));
        using var resolver = new FixedHitMaxDamageResolver();
        using var mastery = new BattleSkillMasteryService();
        var result = resolver.ResolveEffects(source, target, new[] { Effect(skill, 0) }, DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
        mastery.RecordTargetResult(source, target, skill, result);
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 2, "Damage and fear grant mastery once per target");
        int[] gates = { 30, 80, 170, 310, 500, 760, 1100 };
        for (int level = 1; level <= 7; level++)
        {
            var progress = new UnitProgress { unit_id = "wail_progress" };
            var service = new ProgressionService();
            service.SetupDefinitions(progress, new Dictionary<StringName, SkillDefinition> { [SkillId] = skill }, new Dictionary<StringName, ProfessionDefinition>());
            service.LearnSkill(SkillId);
            if (level > 5) { PromotionHistoryTestFixture.Record(progress, SkillId, "mage", 5); service.RefreshRuntimeState(); }
            service.GrantSkillMastery(SkillId, gates[level - 1], "battle");
            _test.Eq(progress.GetSkillProgress(SkillId).skill_level, level, "Authored mastery gate");
        }
    }
    private static CombatEffectDefinition Effect(SkillDefinition skill, int level) => skill.CombatProfile.EffectDefinitions.Single(e => e.IsUnlockedAtSkillLevel(level));
    private static BattleUnitState Unit(string id, string faction, Vector2I position, SkillDefinition skill = null, int level = 0)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, position, currentAp: 1, currentHp: 1000);
        unit.source_member_id = id; unit.SetCurrentMp(200); unit.attribute_snapshot.SetValue("mp_max", 200);
        unit.attribute_snapshot.SetValue("intelligence", 16); unit.attribute_snapshot.SetValue("willpower", 10);
        unit.attribute_snapshot.SetValue("action_points", 1); unit.UnlockCombatResource("mp");
        if (skill != null) { unit.AddKnownActiveSkill(skill.SkillId); unit.SetKnownSkillLevelTyped(skill.SkillId, level, preserveZero: true); }
        return unit;
    }
}
