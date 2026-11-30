using System;
using Godot;

public sealed partial class BattleAiScoreService
{
    private static BattleEquipmentResourceActionView ResolveBattleResourceAction(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        SanitizedBattleView view = ContextView(context);
        if (!view.IsValid || context.unit_state == null || input?.command == null)
            return null;
        BattleSkillAvailabilityView availability = context.GetSkillAvailabilityView(
            BattleAiSanitizedBridge.BuildSkillAvailabilityQuery(
                view,
                context.unit_state,
                BattleSkillAvailabilityConsumer.AiScoring,
                includeKnownSkills: true,
                includeEquipmentSkills: true,
                includeScopedAutoCast: false
            )
        );
        return availability.TryResolveSkillEntry(input.command.skill_entry_id, out var entry)
            ? entry.BattleResourceAction : null;
    }

    private void PopulateBattleResourceMetrics(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        BattleEquipmentResourceActionView view = ResolveBattleResourceAction(input, context);
        if (view == null || input.preview?.allowed != true || !view.IsSelectable) return;
        // Loading exchanges one AP for a small, capped pool. Spending it has a
        // finite opportunity cost and extra reserve pressure near the empty end.
        // Conditional future damage income never increases the available balance.
        int unitValue = Math.Max((_scoreProfile?.ApCostWeight ?? 0) / 2, 1);
        int remaining = Math.Max(view.Amount - view.EffectiveCost, 0);
        int reserveShortfall = Math.Max(view.Capacity / 2 - remaining, 0);
        int actionCooldown = Math.Max(input.cooldown_tu, view.Action.CooldownTu);
        input.resource_cost_score += (actionCooldown - input.cooldown_tu) * Math.Max(_scoreProfile?.CooldownWeight ?? 0, 0);
        input.cooldown_tu = actionCooldown;
        input.resource_cost_score += view.EffectiveCost * unitValue
            + view.EffectiveCost * unitValue * reserveShortfall / Math.Max(view.Capacity, 1);
        if (view.CoolingRemainingTu > 0)
            input.resource_cost_score += view.EffectiveCost * unitValue / 2;

        int benefit = 0;
        if (view.Action.Kind == EquipmentBattleResourceActionKind.Gain)
            benefit = Math.Min(Math.Max(view.Action.GainAmount, 0), Math.Max(view.Capacity - view.Amount, 0)) * unitValue;
        else if (view.Action.Kind == EquipmentBattleResourceActionKind.MovementPreparation)
        {
            if (HasVisibleBattleResourceOpportunity(context))
                benefit = Math.Max(_scoreProfile?.StatusWeight ?? 0, 0);
        }
        else if (view.Action.Kind == EquipmentBattleResourceActionKind.Overdrive && HasVisibleBattleResourceOpportunity(context))
        {
            // At most one immediate engineering discount is valued. Form shield
            // is already included once by canonical temporary-HP preview.
            benefit = Math.Max(_scoreProfile?.StatusWeight ?? 0, 0)
                + Math.Min(remaining, Math.Max(view.Profile.FormCostReduction, 0)) * unitValue;
            // Its forthcoming cooling interrupts the conditional passive supply.
            input.resource_cost_score += view.Profile.CoolingDurationTu > 0 ? unitValue : 0;
        }
        if (benefit <= 0) return;
        input.hit_payoff_score += benefit;
        if (input.CountedEffectiveTargetIdsTyped.Add(context.unit_state.unit_id)) input.effective_target_count++;
        if (input.CountedAllyTargetIdsTyped.Add(context.unit_state.unit_id)) input.ally_target_count++;
    }

    private static bool HasVisibleBattleResourceOpportunity(IBattleAiScoreContext context)
    {
        SanitizedBattleView view = ContextView(context);
        if (!view.IsValid || context.unit_state == null || context.grid_service == null) return false;
        foreach (BattleUnitState unit in BattleAiSanitizedScoreBridge.GetUnits(view))
            if (unit?.IsAlive() == true && unit.faction_id != context.unit_state.faction_id
                && BattleAiSanitizedScoreBridge.IsKnown(view, context.grid_service, context.unit_state, unit))
                return true;
        return false;
    }

    private int EstimateBattleResourceProtectionBudget(IBattleAiScoreContext context, StringName targetId, int durationTu)
    {
        SanitizedBattleView view = ContextView(context);
        if (!view.IsValid || durationTu <= 0 || context.unit_state == null || context.grid_service == null
            || !BattleAiSanitizedScoreBridge.TryGetUnit(view, targetId, out var target) || target?.IsAlive() != true
            || target.faction_id != context.unit_state.faction_id) return 0;
        int budget = 0;
        foreach (BattleUnitState threat in GetHostileThreatUnitsForActor(context))
        {
            if (!BattleAiSanitizedScoreBridge.IsKnown(view, context.grid_service, context.unit_state, threat)
                || ResolveThreatReadyInTu(view, threat) >= durationTu) continue;
            UnitThreatReach reach = GetUnitThreatReach(context, threat);
            int distance = BattleGridDistanceService.GetDistanceBetweenUnits(threat, target);
            if (distance >= 0 && distance <= reach.MaxRange)
            {
                int damage = EstimateThreatProfileDamageAtDistance(context, threat, target, reach, distance);
                budget = (int)Math.Min((long)budget + Math.Max(damage, 0), int.MaxValue);
            }
        }
        // One projected activation per visible enemy, never duration times DPS.
        return budget;
    }
}
