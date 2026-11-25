using System;
using System.Collections.Generic;
using Godot;

public partial class BattleAiScoreService
{
    // Consumes canonical AmbushOutcome directly from BattleSkillExpectedOutcomePreview.
    private void PopulateAmbushDamageMetrics(
        BattleAiScoreInput input,
        IBattleAiScoreContext context,
        BattleSkillExpectedOutcomePreview expectedOutcome,
        BattleUnitState actor
    )
    {
        BattleAmbushExpectedOutcome ambush = expectedOutcome?.AmbushOutcome;
        SanitizedBattleView view = ContextView(context);
        if (input == null || ambush == null || !view.IsValid || actor == null)
        {
            return;
        }

        AddStealthBenefit(input, ambush.CompletionInvisibilityProbabilityBasisPoints);
        foreach (BattleAmbushStatusPreview status in ambush.StatusPreviews)
        {
            BattleUnitState target = GetUnit(view, status.TargetUnitId);
            if (target == null || target.faction_id == actor.faction_id)
            {
                continue;
            }
            int statuses =
                (target.HasStatusEffect(status.StatusId) ? 0 : status.ApplicationProbabilityBasisPoints)
                + (
                    status.AdditionalStatusId == "" || target.HasStatusEffect(status.AdditionalStatusId)
                        ? 0
                        : status.AdditionalApplicationProbabilityBasisPoints
                );
            if (statuses <= 0)
            {
                continue;
            }
            input.estimated_status_count += 1;
            input.hit_payoff_score +=
                (int)((long)statuses * Math.Max(_scoreProfile.StatusWeight, 0) / 10000);
        }
        foreach (BattleAmbushTargetDamageDelta deltaEntry in ambush.TargetDamageDeltas)
        {
            BattleUnitState target = GetUnit(view, deltaEntry.TargetUnitId);
            if (target == null || deltaEntry.DeltaHpDamage == 0)
            {
                continue;
            }
            int delta = deltaEntry.DeltaHpDamage;
            bool enemy = target.faction_id != actor.faction_id;
            input.estimated_damage += delta;
            if (enemy)
            {
                input.estimated_enemy_damage += delta;
                input.hit_payoff_score += delta * Math.Max(_scoreProfile.DamageWeight, 0);
            }
            else
            {
                input.hit_payoff_score -= delta * Math.Max(_scoreProfile.FriendlyFireDamageWeight, 0);
            }
            AppendDamageEstimatesForTarget(
                input,
                target,
                new[]
                {
                    new DamageEstimateBreakdown
                    {
                        HpDamage = delta,
                        Damage = delta,
                        PostSaveDamage = delta,
                        IncomingBudgetDamage = delta,
                        Diagnostics = new List<object> { "ambush_shared_command_expected_hp_delta" },
                    },
                }
            );
        }
    }

    private void PopulateStealthBenefitMetrics(
        BattleAiScoreInput input,
        IBattleAiScoreContext context,
        SkillDefinition skill,
        BattleUnitState actor
    )
    {
        if (input?.preview?.allowed != true || skill == null)
        {
            return;
        }
        BattleStealthBenefitPreview benefit =
            input.preview.ExpectedOutcomeTyped != null || input.preview.StealthBenefit.DurationTu > 0
                ? input.preview.StealthBenefit
                : BattleAiSanitizedScoreBridge.ForSkillStealthBenefit(
                    ContextView(context),
                    ContextGridService(context),
                    actor,
                    skill.SkillId
                );
        AddStealthBenefit(input, benefit.ProbabilityBasisPoints);
        BattleAmbushPreparationPreview preparation = input.preview.AmbushPreparationBenefit;
        if (preparation.IsUseful)
        {
            input.effective_target_count = Math.Max(input.effective_target_count, 1);
            input.ally_target_count = Math.Max(input.ally_target_count, 1);
            input.estimated_status_count += 1;
            input.hit_payoff_score +=
                preparation.ExpectedAdditionalDamage * Math.Max(_scoreProfile.DamageWeight, 0);
        }
    }

    private void AddStealthBenefit(BattleAiScoreInput input, int probability)
    {
        if (probability <= 0)
        {
            return;
        }
        input.effective_target_count = Math.Max(input.effective_target_count, 1);
        input.ally_target_count = Math.Max(input.ally_target_count, 1);
        input.estimated_status_count += 1;
        input.hit_payoff_score +=
            (int)((long)probability * Math.Max(_scoreProfile.StatusWeight, 0) / 10000);
    }
}
