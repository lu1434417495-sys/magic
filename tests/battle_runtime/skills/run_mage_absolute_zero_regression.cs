using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_mage_absolute_zero_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly StringName SkillId = "mage_absolute_zero";
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var skill = TestSkillDefinitionProjection.LoadSkillDefinition(SkillId, "absolute-zero");
            Levels(skill); SavesAndControl(skill); MasteryAndProgression(skill); CommandsAndAi(skill);
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Absolute zero regression"));
    }
    private void Levels(SkillDefinition skill)
    {
        for (int level = 0; level <= 7; level++)
        {
            var cost = skill.CombatProfile.GetEffectiveResourceCostValues(level);
            var effect = Effect(skill, level);
            _test.Eq(cost.ApCost, 1, $"L{level} only one AP");
            _test.Eq(cost.AuraCost, 0, "No aura gate");
            _test.Eq(cost.MpCost, level == 0 ? 100 : level < 6 ? 90 : 80, "MP progression");
            _test.Eq(cost.CooldownTu, level < 4 ? 160 : 120, "Cooldown progression");
            _test.Eq(effect.DiceCount, level < 3 ? 6 : level < 7 ? 8 : 10, "Damage progression");
            _test.Eq(effect.DurationTu, level < 5 ? 40 : 60, "Freeze progression");
            _test.Eq(skill.CombatProfile.GetEffectiveRangeValue(level), level < 2 ? 5 : 6, "Range progression");
            _test.Eq(skill.CombatProfile.GetEffectiveAreaValue(level), 2, "Authored radius");
            _test.True(effect.SkipTurn && effect.SaveFailureStatusId == "frozen", "Save failure genuinely disables turns");
        }
    }
    private void SavesAndControl(SkillDefinition skill)
    {
        foreach (int level in new[] { 0, 5, 7 })
        foreach (int roll in new[] { 1, 20 })
        {
            var source = Unit("source", "player", new(1, 1), skill, level);
            var target = Unit("target", "enemy", new(3, 1));
            using var resolver = new FixedHitMaxDamageResolver();
            var result = resolver.ResolveEffects(source, target, new[] { Effect(skill, level) }, DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { roll }));
            int full = Effect(skill, level).DiceCount * 6;
            _test.Eq(result.Damage, roll == 1 ? full : full / 2, "One save determines full or half damage");
            _test.Eq(result.SaveResults.Length, 1, "Damage and freeze share exactly one save");
            _test.Eq(target.HasStatusEffect("frozen"), roll == 1, "Freeze only on failed save");
            var turns = new BattleRuntimeSkillTurnResolver();
            var control = turns.ResolveTurnControlStatusResult(target, new BattleEventBatch());
            _test.Eq(control.SkipTurn, roll == 1, "Actual turn suppression matches the save");
            if (roll == 1)
            {
                _test.Eq(target.GetCurrentAp(), 0, "Freeze clears action points");
                _test.Eq(target.GetCurrentMovePoints(), 0, "Freeze clears movement");
                resolver.ResolveEffects(source, target, new[] { TestSkillDefinitionProjection.BuildEffect("damage",
                    damageTag: "physical_slash", diceCount: 1, diceSides: 1) }, DamageResolutionContext.Empty());
                _test.True(target.HasStatusEffect("frozen"), "Ordinary health loss does not clear freeze");
                turns.AdvanceUnitStatusDurations(target, Effect(skill, level).DurationTu - 5);
                _test.True(target.HasStatusEffect("frozen"), "Freeze remains before expiry");
                turns.AdvanceUnitStatusDurations(target, 5);
                _test.False(target.HasStatusEffect("frozen"), "Freeze expires at duration boundary");
            }
        }
        foreach (string branch in new[] { "kill", "shield", "immune", "vulnerable" })
        {
            var source = Unit("branch_source", "player", new(1, 1), skill);
            var target = Unit("branch_target", "enemy", new(3, 1));
            if (branch == "kill") target.SetCurrentHp(1);
            if (branch == "shield") target.ReplaceShieldStateTyped(100, 100, 100, "test_shield", target.unit_id, "test");
            if (branch == "immune") target.SetDamageResistanceTyped("freeze", "immune");
            if (branch == "vulnerable") target.SetStatusEffect(new() { status_id = "freeze_vulnerability", duration = 60,
                stacks = 1, power = 1, damage_tag = "freeze", mitigation_tier = "double" });
            using var resolver = new FixedHitMaxDamageResolver();
            var result = resolver.ResolveEffects(source, target, new[] { Effect(skill, 0) },
                DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { branch == "vulnerable" ? 20 : 1 }));
            if (branch == "kill") _test.False(target.HasStatusEffect("frozen"), "Dead targets receive no ice status");
            if (branch == "shield") { _test.Eq(result.ShieldAbsorbed, 36, "Shield absorbs damage"); _test.True(target.HasStatusEffect("frozen"), "Shield does not grant control immunity"); }
            if (branch == "immune") _test.Eq(result.Damage, 0, "Ice immunity suppresses damage");
            if (branch == "vulnerable") _test.Eq(result.Damage, 36, "Existing vulnerability doubles damage after the half save");
        }
    }
    private void MasteryAndProgression(SkillDefinition skill)
    {
        var source = Unit("mastery_source", "player", new(1, 1), skill);
        var target = Unit("mastery_target", "enemy", new(3, 1));
        using var resolver = new FixedHitMaxDamageResolver();
        using var mastery = new BattleSkillMasteryService();
        var result = resolver.ResolveEffects(source, target, new[] { Effect(skill, 0) }, DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
        mastery.RecordTargetResult(source, target, skill, result);
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 2, "One enemy receives one mastery grant for damage plus freeze");
        for (int rank = 1; rank <= 2; rank++)
        {
            mastery.Clear(); target.attribute_snapshot.SetValue("fortune_mark_target", rank);
            mastery.RecordTargetResult(source, target, skill, result);
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), (rank + 1) * 2, "Elite and boss mastery uses the configured rank multiplier");
        }
        mastery.Clear(); target.SetDamageResistanceTyped("freeze", "immune");
        result = resolver.ResolveEffects(source, target, new[] { Effect(skill, 0) }, DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 1 }));
        mastery.RecordTargetResult(source, target, skill, result);
        _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0, "No effective damage or absorption grants no direct mastery");
        _test.Eq(mastery.ResolveBattleRatingMasteryAmount(4), 4, "Rating remains an independent source");
        int[] gates = { 40, 110, 220, 380, 600, 900, 1300 };
        for (int level = 1; level <= 7; level++)
        {
            var progress = new UnitProgress { unit_id = "ice_progress" };
            var service = new ProgressionService();
            service.SetupDefinitions(progress, new Dictionary<StringName, SkillDefinition> { [SkillId] = skill }, new Dictionary<StringName, ProfessionDefinition>());
            _test.True(service.LearnSkill(SkillId), "New book skill begins at zero");
            if (level > 5) { PromotionHistoryTestFixture.Record(progress, SkillId, "mage", 5); service.RefreshRuntimeState(); }
            service.GrantSkillMastery(SkillId, gates[level - 1] - 1, "battle");
            _test.Eq(progress.GetSkillProgress(SkillId).skill_level, level - 1, "Immediately below mastery gate");
            service.GrantSkillMastery(SkillId, 1, "battle");
            _test.Eq(progress.GetSkillProgress(SkillId).skill_level, level, "Exact mastery gate");
        }
    }
    private void CommandsAndAi(SkillDefinition skill)
    {
        var source = Unit("command_source", "player", new(1, 3), skill);
        var target = Unit("command_target", "enemy", new(4, 3));
        target.SetActionProgressTyped(20);
        var ally = Unit("command_ally", "player", new(4, 2));
        using var fixture = BattleTestFixture.CreateFlatBattle("absolute_zero", new(9, 7), new[] { source, ally }, new[] { target });
        fixture.Runtime.setup(null, new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.active_unit_id = source.unit_id; fixture.State.phase = "unit_acting";
        using var scorer = new BattleAiScoreService();
        var context = new BattleAiContext { state = fixture.State, unit_state = source, grid_service = fixture.Runtime._grid_service };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = source.unit_id, skill_id = SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_coord = target.GetAnchorCoord() };
        try
        {
            var preview = fixture.Runtime.PreviewCommand(command);
            try
            {
                _test.True(preview.allowed, "One AP ground command is legal");
                _test.True(preview.StatusContributionPreviewsTyped.Any(s => s.StatusId == "frozen"), "Canonical preview carries freeze branch");
                var score = scorer.BuildSkillScoreInput(context, skill, command, preview, new[] { Effect(skill, 0) },
                    new Dictionary<string, object> { ["desired_min_distance"] = 0, ["desired_max_distance"] = 6 });
                _test.True(score.estimated_control_count > 0 || score.estimated_control_probability_basis_points > 0, "AI sees reachable freeze value");
                _test.False(target.HasStatusEffect("frozen"), "Preview and AI do not apply status");
                _test.Eq(source.GetCurrentAp(), 1, "Preview preserves AP");
                _test.Eq(source.GetCurrentMp(), 200, "Preview preserves MP");
                scorer.BeginDecisionScope(fixture.State, source);
                try
                {
                    int Control() => scorer.BuildSkillScoreInput(context, skill, command, preview, new[] { Effect(skill, 0) },
                        new Dictionary<string, object> { ["desired_min_distance"] = 0, ["desired_max_distance"] = 6 }).estimated_control_probability_basis_points;
                    _test.True(Control() > 0, "Decision cache begins with a reachable turn");
                    target.SetActionProgressTyped(0);
                    _test.Eq(Control(), 0, "Expiry before next action contributes no control, including in one decision cache");
                    target.SetActionProgressTyped(20);
                    target.SetStatusEffect(new() { status_id = "frozen", duration = 60, stacks = 1, power = 1, skip_turn = true });
                    _test.Eq(Control(), 0, "Existing longer freeze has no marginal value");
                    target.GetStatusEffect("frozen").duration = 10;
                    _test.True(Control() > 0, "Extending short freeze has marginal value and invalidates cached duration");
                    target.EraseStatusEffect("frozen");
                    target.SetStatusEffect(new() { status_id = "magic_immune", duration = 100, stacks = 1,
                        save_immunity_tags = new List<StringName> { "magic" } });
                    _test.Eq(Control(), 0, "Magic control immunity removes freeze value");
                    target.EraseStatusEffect("magic_immune");
                }
                finally { scorer.EndDecisionScope(); }
            }
            finally { BattleTestFixture.DisposeBattlePreview(preview); }
            fixture.Runtime.ConfigureDamageResolverForTests(new FixedFailedSaveDamageResolver());
            fixture.Runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
            fixture.Runtime.IssueCommand(command)?.Dispose();
            _test.Eq(source.GetCurrentAp(), 0, "Production execution spends exactly one AP");
            _test.Eq(source.GetCurrentMp(), 100, "Production execution pays MP");
            _test.Eq(ally.GetCurrentHp(), 1000, "Ground spell respects friendly filtering");
            _test.True(target.HasStatusEffect("frozen"), "Production execution freezes the enemy");
        }
        finally { BattleTestFixture.DisposeBattleCommand(command); }
    }
    private static CombatEffectDefinition Effect(SkillDefinition skill, int level) => skill.CombatProfile.EffectDefinitions.Single(e => e.IsUnlockedAtSkillLevel(level));
    private static BattleUnitState Unit(string id, string faction, Vector2I position, SkillDefinition skill = null, int level = 0)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, position, currentAp: 1, currentHp: 1000);
        unit.source_member_id = id; unit.SetCurrentMp(200); unit.attribute_snapshot.SetValue("mp_max", 200);
        unit.attribute_snapshot.SetValue("intelligence", 16); unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("action_points", 1); unit.UnlockCombatResource("mp");
        if (skill != null) { unit.AddKnownActiveSkill(skill.SkillId); unit.SetKnownSkillLevelTyped(skill.SkillId, level, preserveZero: true); }
        return unit;
    }
}
