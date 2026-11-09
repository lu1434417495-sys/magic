using System;
using Godot;

public sealed partial class BattleAiScoreService
{
    private static BattleEquipmentResourceActionView ResolveBattleResourceAction(BattleAiScoreInput input, IBattleAiScoreContext context)
    {
        if (context?.state == null || context.unit_state == null || input?.command == null)
            return null;
        var availability = new BattleSkillAvailabilityService(context.skill_definitions,
            context.equipment_ability_bindings, context.item_definitions).BuildView(new BattleSkillAvailabilityQuery
            { User = context.unit_state, BattleState = context.state, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.AiScoring });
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
        if (context?.state == null || context.unit_state == null || context.grid_service == null) return false;
        foreach (BattleUnitState unit in context.state.GetUnitsTyped())
            if (unit?.IsAlive() == true && unit.faction_id != context.unit_state.faction_id
                && BattleObservationRules.IsKnown(context.state, context.grid_service, context.unit_state, unit))
                return true;
        return false;
    }

    private int EstimateBattleResourceProtectionBudget(IBattleAiScoreContext context, StringName targetId, int durationTu)
    {
        BattleState state = context?.state;
        if (state == null || durationTu <= 0 || context.unit_state == null || context.grid_service == null
            || !state.TryGetUnitTyped(targetId, out var target) || target?.IsAlive() != true
            || target.faction_id != context.unit_state.faction_id) return 0;
        int budget = 0;
        foreach (BattleUnitState threat in GetHostileThreatUnitsForActor(context))
        {
            if (!BattleObservationRules.IsKnown(state, context.grid_service, context.unit_state, threat)
                || ResolveThreatReadyInTu(state, threat) >= durationTu) continue;
            ThreatProfile profile = GetUnitThreatProfile(context, threat);
            int distance = BattleGridDistanceService.GetDistanceBetweenUnits(threat, target);
            if (distance >= 0 && distance <= profile.Range)
                budget = (int)Math.Min((long)budget + Math.Max(EstimateThreatProfileDamageAtDistance(profile, distance), 0), int.MaxValue);
        }
        // One projected activation per visible enemy, never duration times DPS.
        return budget;
    }
}
