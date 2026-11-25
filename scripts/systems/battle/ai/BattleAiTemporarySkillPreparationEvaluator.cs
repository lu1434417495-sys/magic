using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleAiTemporarySkillPreparationEvaluator
{
    private readonly BattleAiTypedActionHelper _helper = new();

    internal bool TryEvaluate(
        UseUnitSkillActionDefinition action, BattleAiContext context,
        BattleAvailableSkillEntry preparationEntry, out BattleAiDecision decision)
    {
        decision = null;
        var bindings = context.GetEquipmentAbilityBindingIndexTyped();
        if (preparationEntry.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill
            || !bindings.TryGetValue(preparationEntry.EquipmentBindingId, out var binding)
            || !BattleTemporarySkillRules.TryGetPreparation(binding, preparationEntry.EquipmentGrantedActionId,
                out _, out EquipmentTemporarySkillActionDefinition preparation)
            || preparation.Kind == EquipmentTemporarySkillActionKind.Review)
            return false;

        // Preparation has value only if its exact new entry has a legal, useful follow-up now.
        if (!BattleAiSanitizedEvalBridge.HasDetachedPreviewSupport(context))
            return true;
        BattleCommand command = _helper.BuildUnitSkillCommand(context, preparationEntry, context.unit_state, "");
        command.CommandKind = BattleCommandKind.PrepareTemporarySkill;
        BattlePreview preview = context.PreviewCommand(command);
        if (preview?.allowed != true)
            return true;
        var costs = SkillEffectiveCombatDefinition.BuildUncached(preparationEntry.SkillDefinition,
            preparationEntry.SkillLevel).GetResourceCostsForTargetSlots(1);
        SanitizedBattleView sourceView =
            BattleAiSanitizedEvalBridge.CreateSanitizedViewForTemporaryPreparation(context);
        if (!sourceView.IsValid)
            return true;
        (SanitizedBattleView detachedView, BattleUnitState actor) =
            BattleAiSanitizedBridge.CreateDetachedBranch(sourceView);
        if (!detachedView.IsValid || actor == null || actor.GetCurrentAp() < costs.ApCost)
            return true;
        actor.SetCurrentAp(actor.GetCurrentAp() - costs.ApCost);
        if (!BattleAiSanitizedRulesBridge.TryPrepareTemporarySkill(detachedView, actor, preparationEntry, bindings,
                out BattleTemporarySkillGrant grant, commitAllowance: true)
            || grant == null)
            return true;
        actor.CurrentSkillProgressionEligibility = SkillProgressionEligibility.Ineligible;

        var followupContext = new BattleAiContext();
        try
        {
            followupContext.ResetForDecision(detachedView, context.grid_service, null,
                context.GetSkillDefinitionIndexTyped(), false, context.skill_catalog,
                ((IBattleAiScoreContext)context).barrier_profile_definitions, bindings,
                context.GetItemDefinitionIndexTyped(), context.basic_attack_skill_id);
            followupContext.active_score_profile = context.active_score_profile;
            followupContext.skill_score_input_callback = context.skill_score_input_callback;
            followupContext.skill_cast_block_reason_callback = context.skill_cast_block_reason_callback;
            followupContext.equipment_spell_cast_callback = context.equipment_spell_cast_callback;
            if (context.equipment_spell_option_callback != null)
                followupContext.equipment_spell_option_callback = (unit, candidate, effects) =>
                {
                    var options = context.equipment_spell_option_callback(unit, candidate, effects)
                        ?? BattleEquipmentSpellOptionSnapshot.None;
                    // The upstream callback may close over the live runtime. Preserve
                    // its optional-damage facts, but query battle allowances on this
                    // detached branch, never on the live wearer's ledger.
                    var probe = followupContext.equipment_spell_cast_callback?.Invoke(unit,
                        new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = unit.unit_id,
                            skill_id = candidate.SkillId, skill_entry_id = followupContext.RestrictedSkillEntryId });
                    int baseMp = BattleTargetSlotCostRules.Resolve(candidate.CombatProfile,
                        unit.GetKnownSkillLevelTyped(candidate.SkillId), 1).MpCost;
                    return options with { Prepared = probe == null ? BattlePreparedSpellOptionSnapshot.None
                        : BattleAiSanitizedRulesBridge.QueryPreparedSpell(detachedView, unit, probe, probe.NormalMpCost(baseMp)) };
                };
            followupContext.preview_command_callback = candidate =>
                context.PreviewDetachedCommand(detachedView, candidate);
            BattleAvailableSkillEntry temporaryEntry = null;
            foreach (BattleAvailableSkillEntry entry in _helper.ResolveAvailableSkillEntries(followupContext, new[] { grant.SkillId }))
                if (entry.TemporaryGrantId == grant.GrantId) { temporaryEntry = entry; break; }
            if (temporaryEntry == null)
                return true;
            followupContext.RestrictedSkillEntryId = temporaryEntry.EntryRef.SkillEntryId;
            SkillDefinition skill = temporaryEntry.SkillDefinition;
            int range = BattleRangeService.GetEffectiveSkillRange(actor, skill, temporaryEntry.SkillLevel, context.skill_catalog);
            StringName distanceReference = EnemyAiDistanceReferences.ToStringName(EnemyAiDistanceReference.TargetUnit);
            BattleAiDecision followup;
            if (skill.CombatProfile.TargetModeKind == BattleTargetMode.Unit)
            {
                var followupAction = new UseUnitSkillActionDefinition(action.ActionId, action.ScoreBucketId,
                    BattleAiActionIntent.InferForSkill(skill, skill.CombatProfile.EffectDefinitions),
                    new[] { grant.SkillId }, "", 1, action.MaximumFriendlyFireTargetCount,
                    action.AllowFriendlyLethal, 0, Math.Max(range, 0), distanceReference);
                followup = new BattleAiUnitSkillCandidateEvaluator().Evaluate(followupAction, followupContext);
            }
            else if (skill.CombatProfile.TargetModeKind == BattleTargetMode.Ground)
            {
                var followupAction = new UseGroundSkillActionDefinition(action.ActionId, action.ScoreBucketId,
                    BattleAiActionIntent.InferForSkill(skill, skill.CombatProfile.EffectDefinitions),
                    new[] { grant.SkillId }, 1, false, false, 0, 0,
                    action.MaximumFriendlyFireTargetCount, action.AllowFriendlyLethal,
                    0, 0, 0, Math.Max(range, 0), distanceReference);
                followup = new BattleAiGroundSkillActionEvaluator().Evaluate(followupAction, followupContext);
            }
            else return true;
            BattleAiScoreInput future = followup?.score_input ?? followup?.skill_score_input;
            if (future == null || future.effective_target_count <= 0)
                return true;
            BattleAiScoreInput score = context.BuildSkillScoreInputTyped(preparationEntry.SkillDefinition,
                command, preview, Array.Empty<CombatEffectDefinition>(), new Dictionary<string, object>
                {
                    ["score_bucket_id"] = action.ScoreBucketId,
                    ["action_kind"] = "skill",
                    ["action_intent"] = action.ActionIntent,
                });
            if (score == null)
                return true;
            var profile = context.active_score_profile ?? BattleAiScoreProfileDefinition.Default;
            // Score one immediately available use. Extra charges and future targets are uncertain.
            int scarceUseCost = EquipmentAbilityUsagePeriodKinds.IsLimited(preparationEntry.EquipmentUsagePeriodKind)
                ? Math.Max(profile.ApCostWeight, 0) : 0;
            int preparationCost = score.resource_cost_score + scarceUseCost;
            score.effective_target_count = future.effective_target_count;
            score.hit_payoff_score = future.hit_payoff_score;
            score.resource_cost_score += future.resource_cost_score + scarceUseCost;
            score.total_score = future.total_score - preparationCost;
            decision = _helper.CreateScoredDecision(action, command, score,
                $"{actor.display_name} 准备临时法术 {skill.DisplayName}，随后可实际施放。");
            return true;
        }
        finally { followupContext.ClearRuntimeBindings(); }
    }
}
