using System;
using System.Linq;
using Godot;

public partial class run_temporary_skill_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { PreparationAndCastUseCanonicalRulesWithoutMutation(); PreparationRequiresAnAffordableFollowup(); PreparedFollowupCanAffordTheSignedPage(); ResourceRecoveryUsesCanonicalCappedAmount(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Temporary skill v2 AI regression"));
    }
    private void PreparationAndCastUseCanonicalRulesWithoutMutation()
    {
        using var f = new TemporarySkillRuntimeFixture();
        using var scores = new BattleAiScoreService(); scores.Setup(f.Runtime.GetDamageResolver());
        var profile = BattleAiScoreProfileDefinition.Default with { DamageWeight = 1000, MpCostWeight = 1, CooldownWeight = 0 };
        scores.SetProfile(profile);
        f.Actor.TemporarySkills.Observe("mage_cinder_bolt", 5, 0, 4);
        var entry = f.EquipmentEntry("copy_cinder_bolt");
        var context = Context(f, scores, profile);
        try
        {
            var guard = new BattleAiMutationGuard(); guard.Capture(context);
            var decision = new BattleAiUnitSkillCandidateEvaluator().Evaluate(Action(entry.EntryRef.SkillId), context);
            _test.True(decision?.command != null, "AI can select an observed spell with an affordable canonical followup.");
            _test.Eq(guard.ValidateTyped(context).Count, 0, "Lookahead mutates neither live pages nor mode allowance.");
            if (decision?.command == null) return;
            _test.Eq(decision.command.CommandKind, BattleCommandKind.PrepareTemporarySkill, "AI signs through the free command.");
            int ap = f.Actor.GetCurrentAp();
            using (f.Execute(decision.command)) { }
            _test.Eq(f.Actor.GetCurrentAp(), ap, "Signing preserves AI's current action AP.");
            var temporary = f.TemporaryEntry("mage_cinder_bolt");
            _test.Eq(temporary.SkillLevel, 5, "The chosen source freezes the observed grade.");
            _test.Eq(temporary.TemporaryRemainingUses, 1, "AI receives one real paid cast.");
            f.Actor.AddKnownActiveSkill("mage_cinder_bolt"); f.Actor.SetKnownSkillLevelTyped("mage_cinder_bolt", 1);
            var entries = new BattleAiTypedActionHelper().ResolveAvailableSkillEntries(context, new StringName[] { "mage_cinder_bolt" });
            _test.Eq(entries.Count, 2, "Known and reproduced entries remain separate.");
            var selected = new BattleAiSelectedSkillScoreContext(context, temporary.EntryRef.SkillEntryId);
            _test.Eq(selected.SkillLevel ?? -1, 5, "Scoring receives the exact temporary grade.");
            _test.Eq(selected.unit_state.CurrentSkillProgressionEligibility, SkillProgressionEligibility.Ineligible, "Scoring retains no-growth origin.");
            context.RestrictedSkillEntryId = temporary.EntryRef.SkillEntryId;
            scores.BeginDecisionScope(f.State, f.Actor); guard.Capture(context);
            var cast = new BattleAiUnitSkillCandidateEvaluator().Evaluate(Action("mage_cinder_bolt"), context);
            _test.True(cast?.command != null, "AI can actually cast the signed page.");
            _test.Eq(guard.ValidateTyped(context).Count, 0, "Canonical preview consumes no page.");
            if (cast?.command == null) return;
            _test.True(cast.command.GetEquipmentPreparedSpellModifierId() != "",
                "The score and execution use the same selected preparation on the canonical command.");
            _test.Eq(cast.score_input.mp_cost, 24, "AI prices original 60 MP after ordinary reduction and one prepared half-cost option.");
            using (f.Execute(cast.command)) { }
            _test.Eq(f.Actor.TemporarySkills.Grants.Count, 0, "Actual AI submission consumes the page.");
        }
        finally { context.ClearRuntimeBindings(); }
    }
    private void PreparationRequiresAnAffordableFollowup()
    {
        using var f = new TemporarySkillRuntimeFixture();
        using var scores = new BattleAiScoreService(); scores.Setup(f.Runtime.GetDamageResolver());
        f.Actor.TemporarySkills.Observe("mage_cinder_bolt", 5, 0, 4);
        f.Actor.SetCurrentMp(0);
        var context = Context(f, scores, BattleAiScoreProfileDefinition.Default);
        try
        {
            var action = Action(f.EquipmentEntry("copy_cinder_bolt").EntryRef.SkillId);
            _test.True(new BattleAiUnitSkillCandidateEvaluator().Evaluate(action, context) == null,
                "A free signature is declined when the resulting spell cannot be paid.");
        }
        finally { context.ClearRuntimeBindings(); }
    }
    private void ResourceRecoveryUsesCanonicalCappedAmount()
    {
        using var f = new TemporarySkillRuntimeFixture();
        using var scores = new BattleAiScoreService(); scores.Setup(f.Runtime.GetDamageResolver());
        var profile = BattleAiScoreProfileDefinition.Default;
        var context = Context(f, scores, profile);
        try
        {
            f.Actor.SetCurrentMp(480);
            var recovery = new BattleAiUnitSkillCandidateEvaluator().Evaluate(Action(f.EquipmentEntry("read_mp").EntryRef.SkillId), context);
            _test.True(recovery?.score_input != null, "AI can select percentage resource recovery.");
            if (recovery?.score_input != null) _test.Eq(recovery.score_input.hit_payoff_score, 20 * profile.MpCostWeight, "MP utility caps to the actual missing twenty.");
            _test.Eq(f.Actor.GetCurrentMp(), 480, "Recovery evaluation changes no live MP.");
            f.Actor.SetCurrentMp(500);
            _test.True(new BattleAiUnitSkillCandidateEvaluator().Evaluate(Action(f.EquipmentEntry("read_mp").EntryRef.SkillId), context) == null,
                "Full MP removes the recovery candidate.");
        }
        finally { context.ClearRuntimeBindings(); }
    }
    private void PreparedFollowupCanAffordTheSignedPage()
    {
        using var f = new TemporarySkillRuntimeFixture();
        using var scores = new BattleAiScoreService(); scores.Setup(f.Runtime.GetDamageResolver());
        f.Actor.TemporarySkills.Observe("mage_cinder_bolt", 5, 0, 4);
        f.Actor.SetCurrentMp(24);
        var profile = BattleAiScoreProfileDefinition.Default with { DamageWeight = 1000, MpCostWeight = 1, CooldownWeight = 0 };
        scores.SetProfile(profile);
        var context = Context(f, scores, profile);
        try
        {
            var guard = new BattleAiMutationGuard(); guard.Capture(context);
            var decision = new BattleAiUnitSkillCandidateEvaluator().Evaluate(Action(f.EquipmentEntry("copy_cinder_bolt").EntryRef.SkillId), context);
            _test.True(decision?.command != null, "AI signs when only the prepared half-price followup is affordable.");
            _test.Eq(guard.ValidateTyped(context).Count, 0, "Signing lookahead consumes no live prepared/page ledger.");
            if (decision?.command == null) return;
            using (f.Execute(decision.command)) { }
            context.RestrictedSkillEntryId = f.TemporaryEntry("mage_cinder_bolt").EntryRef.SkillEntryId;
            scores.BeginDecisionScope(f.State, f.Actor);
            var followup = new BattleAiUnitSkillCandidateEvaluator().Evaluate(Action("mage_cinder_bolt"), context);
            _test.True(followup?.command != null && followup.command.GetEquipmentPreparedSpellModifierId() != "", "Followup carries the selected prepared option.");
            if (followup?.command == null) return;
            using (f.Execute(followup.command)) { }
            _test.Eq(f.Actor.GetCurrentMp(), 0, "The real paired command pays exactly the available 24 MP.");
            _test.Eq(f.Actor.TemporarySkills.Grants.Count, 0, "The real paired command consumes the page.");
        }
        finally { context.ClearRuntimeBindings(); }
    }
    private static UseUnitSkillActionDefinition Action(StringName id) => new("temporary_ai", "fixture", BattleAiActionIntent.Offense,
        new[] { id }, "", 1, 0, false, 0, 20, "target_unit");
    private static BattleAiContext Context(TemporarySkillRuntimeFixture f, BattleAiScoreService scores, BattleAiScoreProfileDefinition profile)
    {
        var context = new BattleAiContext();
        context.ResetForDecision(f.State, f.Actor, f.Runtime.GetGridService(), null, f.Skills, false,
            equipmentAbilityBindings: f.Bindings, itemDefinitions: f.Snapshot.Items);
        context.active_score_profile = profile; context.preview_command_callback = f.Runtime.PreviewCommand;
        context.skill_cast_block_reason_callback = (_, _) => BattleSkillCastBlockReasonKind.None;
        context.detached_preview_command_callback = f.Runtime.PreviewDetachedCommand;
        context.skill_score_input_callback = (candidate, skill, command, preview, effects, metadata, facts) =>
            scores.BuildSkillScoreInput(candidate, skill, command, preview, effects, metadata, facts);
        context.equipment_spell_cast_callback = (unit, command) => f.Runtime.CaptureEquipmentInsightCommandCast(unit, command);
        context.equipment_spell_option_callback = (unit, skill, effects) => BattleEquipmentSpellOptionRules.Query(
            f.Runtime.GetEquipmentAbilityRuntimeService(), unit, skill, effects, 0, f.State.timeline?.current_tu ?? 0);
        scores.BeginDecisionScope(f.State, f.Actor);
        return context;
    }
}
