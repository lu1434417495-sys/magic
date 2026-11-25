using System;
using Godot;

public sealed partial class BattleAiScoreService
{
    private void ApplyEquipmentSpellResourceCostMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context
    )
    {
        BattleEquipmentSpellCast cast = context?.equipment_spell_cast;
        BattleUnitState actor = ContextUnitState(context);
        if (scoreInput == null || cast == null || actor == null || _scoreProfile == null)
        {
            return;
        }

        int paidMp = cast.MpCost(Math.Max(scoreInput.mp_cost, 0));
        int refundMp = EstimateInsightRefund(scoreInput, context, actor, cast, paidMp);
        scoreInput.mp_cost = Math.Max(paidMp - refundMp, 0);
        scoreInput.resource_cost_score =
            scoreInput.ap_cost * _scoreProfile.ApCostWeight
            + scoreInput.mp_cost * _scoreProfile.MpCostWeight
            + scoreInput.stamina_cost * _scoreProfile.StaminaCostWeight
            + BuildNormalizedAuraCostPercent(actor, scoreInput.aura_cost)
                * _scoreProfile.AuraCostWeight
            + scoreInput.cooldown_tu * _scoreProfile.CooldownWeight;
        scoreInput.resource_cost_score += BuildReserveResourceCost(actor, scoreInput);
    }

    private int EstimateInsightRefund(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState actor,
        BattleEquipmentSpellCast cast,
        int paidMp
    )
    {
        if (
            paidMp <= 0
            || !cast.IsSpell
            || cast.InsightTargetId == ""
            || cast.InsightEffect == null
            || !HasNonImmuneFrozenWillSave(context, actor, cast)
        )
        {
            return 0;
        }

        int now = ContextView(context).CurrentTu;
        int maxMp = actor.attribute_snapshot?.GetValue(
            AttributeService.ToStringName(AttributeIdKind.MpMax)
        ) ?? 0;
        int postPaymentMp = Math.Max(actor.GetCurrentMp() - paidMp, 0);
        int missingMp = Math.Max(maxMp - postPaymentMp, 0);
        int totalRefund = 0;
        foreach (BattleEquipmentSpellSource source in cast.Sources)
        {
            EquipmentSpellModifierDefinition modifier = source.Modifier;
            if (
                modifier == null
                || modifier.RefundTrigger != EquipmentSpellRefundTrigger.InsightConsumed
                || modifier.RefundPaidMpPercent <= 0
                || modifier.RefundMaxUsesPerBattle <= 0
                || actor.GetPerBattleChargeTyped(source.StateKey("refund_cooldown"), 0) > now
                || actor.GetPerBattleChargeTyped(source.StateKey("refund_uses"), 0)
                    >= modifier.RefundMaxUsesPerBattle
            )
            {
                continue;
            }

            int costShare = (int)((long)paidMp * modifier.RefundPaidMpPercent / 100);
            int capped = modifier.RefundCapKind == EquipmentSpellRefundCapKind.PaidCostPercentOnly
                ? costShare
                : Math.Min(modifier.RefundMaxMp, costShare);
            int amount = Math.Min(Math.Max(capped, 0), missingMp);
            if (amount <= 0)
            {
                continue;
            }
            totalRefund = checked(totalRefund + amount);
            missingMp -= amount;
        }
        return Math.Min(totalRefund, paidMp);
    }

    private bool HasNonImmuneFrozenWillSave(
        IBattleAiScoreContext context,
        BattleUnitState actor,
        BattleEquipmentSpellCast cast
    )
    {
        SanitizedBattleView view = ContextView(context);
        if (!view.IsValid || !BattleAiSanitizedScoreBridge.TryGetUnit(view, cast.InsightTargetId, out BattleUnitState target))
        {
            return false;
        }
        BattleUnitState detachedActor = actor.DuplicateForPreview();
        detachedActor.EquipmentSpellCast = cast.Clone();
        BattleSaveProbabilityResult estimate = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
            detachedActor,
            target,
            cast.InsightEffect,
            BuildAiSaveContext(view, cast.SkillId, detachedActor)
        );
        return estimate.HasSave && !estimate.Immune;
    }
}
