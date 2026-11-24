using System;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal BattleEquipmentRuntimeStatusSnapshot QueryHudStatus(BattleUnitState unit)
    {
        BattleState state = GetBattleState();
        BattleGridService grid = GetBattleGridService();
        if (unit == null || state == null)
            return BattleEquipmentRuntimeStatusSnapshot.Empty;

        int now = Math.Max(state.timeline?.current_tu ?? 0, 0);
        int observableInsightCount = 0;
        int nearestInsightExpiry = int.MaxValue;
        foreach (var mark in unit.EquipmentInsightState.Marks)
        {
            if (
                mark.Value <= now
                || !state.TryGetUnitTyped(mark.Key, out BattleUnitState target)
                || target?.IsAlive() != true
                || !BattleObservationRules.CanTarget(state, grid, unit, target)
            )
            {
                continue;
            }
            observableInsightCount++;
            nearestInsightExpiry = Math.Min(nearestInsightExpiry, mark.Value - now);
        }

        int refundRemainingUses = 0;
        int refundCooldownRemaining = int.MaxValue;
        bool refundReady = false;
        bool hasInsightCapability = false;
        bool hasInsightRefund = false;
        foreach (ActiveEquipmentAbilityBinding active in CollectActiveBindings(unit))
        {
            foreach (EquipmentSpellModifierDefinition modifier in active.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
            {
                if (modifier == null)
                    continue;
                hasInsightCapability |= modifier.InsightDurationTu > 0;
                if (
                    modifier.RefundTrigger != EquipmentSpellRefundTrigger.InsightConsumed
                    || modifier.RefundMaxUsesPerBattle <= 0
                )
                {
                    continue;
                }
                hasInsightRefund = true;
                var source = new BattleEquipmentSpellSource(
                    modifier,
                    active.Binding.BindingId,
                    active.Source.SourceEquipmentInstanceId,
                    active.Source.EffectiveInstanceKey
                );
                int used = unit.GetPerBattleChargeTyped(source.StateKey("refund_uses"), 0);
                int remaining = Math.Max(modifier.RefundMaxUsesPerBattle - used, 0);
                if (remaining <= 0)
                    continue;
                refundRemainingUses += remaining;
                int cooldown = Math.Max(
                    unit.GetPerBattleChargeTyped(source.StateKey("refund_cooldown"), 0) - now,
                    0
                );
                if (cooldown == 0)
                    refundReady = true;
                else
                    refundCooldownRemaining = Math.Min(refundCooldownRemaining, cooldown);
            }
        }
        if (refundRemainingUses == 0 || refundReady)
            refundCooldownRemaining = 0;
        else if (refundCooldownRemaining == int.MaxValue)
            refundCooldownRemaining = 0;

        BattleEquipmentRitualState ritual = unit.EquipmentRitualState;
        bool ritualActive = ritual?.IsActive(now) == true;
        int ritualRemaining = ritualActive ? Math.Max(ritual.ExpiresAtTu - now, 0) : 0;
        int preparationRemaining = ritual?.HasPreparation(now) == true
            ? Math.Max(ritual.PreparationExpiresAtTu - now, 0)
            : 0;
        int preparationAuthorizationsRemaining = ritualActive && ritual.Profile != null
            ? Math.Max(ritual.Profile.PreparationMaxUses - ritual.PreparationsGranted, 0)
            : 0;

        int observationRadius = 0;
        bool ownerOnlyAttackBenefit = false;
        if (ritualActive && !string.IsNullOrEmpty(ritual.Token))
        {
            foreach (BattleObservationSenseSource sense in unit.ConcealmentState.ObservationSenses)
            {
                if (
                    sense.SourceKey != ritual.Token
                    || sense.OwnerUnitId != unit.unit_id
                    || sense.ExpiresAtTu <= now
                )
                {
                    continue;
                }
                observationRadius = Math.Max(observationRadius, sense.Radius);
                ownerOnlyAttackBenefit |= sense.SeeInvisible || sense.IgnoreMagicalDarkness;
            }
        }

        return new BattleEquipmentRuntimeStatusSnapshot(
            hasInsightCapability,
            observableInsightCount,
            nearestInsightExpiry == int.MaxValue ? 0 : nearestInsightExpiry,
            hasInsightRefund,
            refundRemainingUses,
            refundCooldownRemaining,
            ritualRemaining,
            observationRadius,
            ownerOnlyAttackBenefit,
            observationRadius > 0,
            preparationRemaining,
            preparationAuthorizationsRemaining,
            Math.Max(unit.PersistentHpMaxPenalty, 0)
        );
    }
}
