using System;
using Godot;

internal static class BattleEquipmentSummonAvailabilityRules
{

    internal static bool CanUse(
        BattleUnitState sourceUnit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentGrantedActionDefinition grant,
        BattleState state,
        out StringName disabledReason
    )
    {
        disabledReason = "";
        SummonUnitsActionPayloadDefinition payload = FindSummonPayload(
            binding,
            grant?.SkillId ?? new StringName("")
        );
        if (payload == null)
            return true;
        if (sourceUnit == null || source == null || state == null)
        {
            disabledReason = "summon_state_unavailable";
            return false;
        }

        if (payload.RitualProfile != null && sourceUnit.EquipmentRitualState.Phase
            is BattleEquipmentRitualPhase.Active or BattleEquipmentRitualPhase.Ending)
        {
            disabledReason = "ritual_already_active";
            return false;
        }
        int living = 0;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            BattleAiBlackboard blackboard = unit?.ai_blackboard;
            if (
                unit?.IsAlive() == true
                && blackboard?.summoned == true
                && blackboard.summon_source_unit_id == sourceUnit.unit_id
                && blackboard.summon_source_equipment_instance_id == source.SourceEquipmentInstanceId
                && blackboard.summon_binding_id == binding.BindingId
                && blackboard.summon_state_key == payload.StateKey
            )
            {
                living++;
            }
        }
        if (living >= Math.Max(payload.MaxLivingUnits, 0))
        {
            disabledReason = "summon_capacity_full";
            return false;
        }

        using var grid = new BattleGridService();
        Vector2I anchor = sourceUnit.GetAnchorCoord();
        int radius = Math.Max(payload.SpawnRadius, 0);
        for (int y = anchor.Y - radius; y <= anchor.Y + radius; y++)
        for (int x = anchor.X - radius; x <= anchor.X + radius; x++)
        {
            Vector2I coord = new(x, y);
            if (
                grid.GetDistance(anchor, coord) <= radius
                && grid.CanPlaceFootprint(state, coord, Vector2I.One, "", sourceUnit)
            )
            {
                return true;
            }
        }
        disabledReason = "summon_no_legal_space";
        return false;
    }

    internal static SummonUnitsActionPayloadDefinition FindSummonPayload(
        EquipmentAbilityBindingDefinition binding,
        StringName skillId
    )
    {
        int grantedSkillCount = 0;
        foreach (
            EquipmentGrantedActionDefinition grant
            in binding?.GrantedActions ?? Array.Empty<EquipmentGrantedActionDefinition>()
        )
        {
            if (grant?.GrantedKind == EquipmentGrantedActionKind.Skill)
                grantedSkillCount++;
        }
        foreach (
            EquipmentAbilityReactionDefinition reaction
            in binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>()
        )
        {
            if (
                reaction?.Trigger != EquipmentAbilityTriggerKind.OnGrantedSkillUsed
                || (grantedSkillCount > 1
                    && !ConditionGroupSelectsSkill(reaction.ConditionGroup, skillId))
            )
            {
                continue;
            }
            foreach (
                EquipmentAbilityActionDefinition action
                in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>()
            )
            {
                if (
                    action?.Kind == EquipmentAbilityActionKind.SummonUnits
                    && action.PayloadDefinition is SummonUnitsActionPayloadDefinition payload
                )
                {
                    return payload;
                }
            }
        }
        return null;
    }

    private static bool ConditionGroupSelectsSkill(
        EquipmentConditionGroupDefinition group,
        StringName skillId
    )
    {
        if (group == null || skillId == "")
            return false;
        foreach (
            EquipmentAbilityConditionDefinition condition
            in group.Conditions ?? Array.Empty<EquipmentAbilityConditionDefinition>()
        )
        {
            if (
                condition?.Kind == EquipmentAbilityConditionKind.CompareFact
                && condition.PayloadDefinition
                    is CompareFactConditionPayloadDefinition compare
                && compare.Compare == "eq"
                && IsSkillFactEqualLiteral(compare.Left, compare.Right, skillId)
            )
            {
                return true;
            }
        }
        foreach (
            EquipmentConditionGroupDefinition child
            in group.Groups ?? Array.Empty<EquipmentConditionGroupDefinition>()
        )
        {
            if (ConditionGroupSelectsSkill(child, skillId))
                return true;
        }
        return false;
    }

    private static bool IsSkillFactEqualLiteral(
        EquipmentAbilityFactQueryDefinition left,
        EquipmentAbilityFactQueryDefinition right,
        StringName skillId
    ) =>
        (left?.QueryKind == "fact"
            && left.FactId == EquipmentAbilityFactKind.SkillId
            && right?.QueryKind == "literal"
            && right.StringNameLiteral == skillId)
        || (right?.QueryKind == "fact"
            && right.FactId == EquipmentAbilityFactKind.SkillId
            && left?.QueryKind == "literal"
            && left.StringNameLiteral == skillId);
}
