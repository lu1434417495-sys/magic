using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_prepared_spell_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            foreach (string route in new[] { FlameMageSpellCommandFixture.GroundId, FlameMageSpellCommandFixture.UnitId, FlameMageSpellCommandFixture.MultiId })
                TestDiscountedCandidateUsesCanonicalPreviewAndExecutes(route);
            TestExhaustedAllowanceIsNotSelected();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Prepared spell AI regression"));
    }

    private void TestDiscountedCandidateUsesCanonicalPreviewAndExecutes(string route)
    {
        using var fixture = new FlameMageSpellCommandFixture(15);
        InstallPreparation(fixture);
        fixture.Actor.SetCurrentMp(3); // Original cost is 5; only the prepared candidate is affordable.
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Actor);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Actor, context);
        BattleAiDecision decision = null;
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            int canonicalPreviewCount = 0;
            var preview = context.preview_command_callback;
            context.preview_command_callback = command =>
            {
                canonicalPreviewCount++;
                _test.Eq(command.GetEquipmentPreparedSpellModifierId().ToString(), "prepared-probe",
                    "The selected preparation enters canonical command preview.");
                return preview(command);
            };
            decision = BattleAiDecisionResult.Capture(context, Evaluate(route, context), captureTrace: false).Decision;
            _test.True(decision?.command != null, $"{route}: AI retains a discounted candidate that full-price MP would reject.");
            if (decision?.command == null) return;
            _test.True(canonicalPreviewCount > 0, "Prepared candidates use canonical preview even on the fast unit/multi routes.");
            _test.Eq(decision.command.GetEquipmentPreparedSpellModifierId().ToString(), "prepared-probe",
                "The detached AI command retains its selected preparation.");
            _test.Eq(decision.command.GetEquipmentSpellModifierId(), fixture.Option(route).ModifierId,
                "Preparation coexists with a separately selected lethal-gain damage option.");
            _test.True(before.MatchesCurrentState(context),
                $"AI candidate generation preserves resources, allowance and RNG: {string.Join(" | ", before.CompareCurrentState(context))}");
            _test.Eq(Used(fixture), 0, "AI preview does not consume preparation.");
            BattleAiDecisionCommitter.Commit(fixture.Actor, decision);
            fixture.Runtime.IssueCommand(decision.command);
            _test.Eq(fixture.Actor.GetCurrentMp(), 0, "The selected command pays the canonical rounded prepared cost of 3 MP.");
            _test.Eq(Used(fixture), 1, "Real execution consumes exactly one preparation.");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void TestExhaustedAllowanceIsNotSelected()
    {
        using var fixture = new FlameMageSpellCommandFixture(100);
        InstallPreparation(fixture);
        var owner = BattleEquipmentUsageOwnerKey.GearSetBattle(fixture.Actor.unit_id, "prepared-set");
        fixture.State.TryCommitEquipmentPeriodUse(owner, "prepared-usage", 2, 0, 0);
        fixture.State.TryCommitEquipmentPeriodUse(owner, "prepared-usage", 2, 0, 0);
        var context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Actor);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Actor, context);
        BattleAiDecision decision = null;
        try
        {
            decision = BattleAiDecisionResult.Capture(context, Evaluate(FlameMageSpellCommandFixture.UnitId, context), captureTrace: false).Decision;
            _test.True(decision?.command != null, "An affordable ordinary spell remains a candidate after preparation is exhausted.");
            _test.Eq(decision?.command?.GetEquipmentPreparedSpellModifierId().ToString() ?? "", "",
                "AI does not select exhausted preparation.");
            _test.Eq(Used(fixture), 2, "Exhausted candidate evaluation preserves the battle ledger.");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private static int Used(FlameMageSpellCommandFixture fixture) => fixture.State.GetEquipmentPeriodUses(
        BattleEquipmentUsageOwnerKey.GearSetBattle(fixture.Actor.unit_id, "prepared-set"), "prepared-usage");

    private static void InstallPreparation(FlameMageSpellCommandFixture fixture)
    {
        fixture.Runtime._equipmentAbilityBindingIndex["binding.prepared-probe"] = new EquipmentAbilityBindingDefinition
        {
            BindingId = "binding.prepared-probe", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { new EquipmentSpellModifierDefinition
            { ModifierId = "prepared-probe", PreparedMpCostReductionPercent = 50, PreparedMaxUsesPerBattle = 2, PreparedUsageKey = "prepared-usage" } }),
        };
        var sources = fixture.Actor.GetEquipmentAbilitySourcesReadViewTyped().Select(source => new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = source.EffectiveInstanceKey, EquipmentDefId = source.EquipmentDefId,
            SourceEquipmentInstanceId = source.SourceEquipmentInstanceId, GearSetId = source.GearSetId,
            SourceKind = source.SourceKind, AbilityIds = new List<StringName>(source.AbilityIds),
        }).ToList();
        sources.Add(new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = "prepared-source", EquipmentDefId = "prepared-probe", SourceEquipmentInstanceId = "prepared-instance",
            GearSetId = "prepared-set", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold,
            AbilityIds = new() { "binding.prepared-probe" },
        });
        fixture.Actor.ReplaceEquipmentAbilityProjectionTyped(sources, null);
    }

    private static BattleAiDecision Evaluate(string route, BattleAiContext context)
    {
        StringName[] skills = { route };
        if (route == FlameMageSpellCommandFixture.GroundId)
            return new BattleAiGroundSkillActionEvaluator().Evaluate(new UseGroundSkillActionDefinition(
                "prepared_ground", "", BattleAiActionIntent.Positioning, skills, 1, false, false, 0, 0, 0, false, 0, 0, 0, 6, "target_coord"), context);
        if (route == FlameMageSpellCommandFixture.MultiId)
            return new BattleAiMultiUnitSkillEvaluator().Evaluate(new UseMultiUnitSkillActionDefinition(
                "prepared_multi", "", BattleAiActionIntent.Positioning, skills, "nearest_enemy", 0, 6, "target_unit", 4, 4), context);
        return new BattleAiUnitSkillCandidateEvaluator().Evaluate(new UseUnitSkillActionDefinition(
            "prepared_unit", "", BattleAiActionIntent.Positioning, skills, "nearest_enemy", 1, 0, false, 0, 6, "target_unit"), context);
    }
}
