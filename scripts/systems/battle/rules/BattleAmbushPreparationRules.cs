using System;
using System.Linq;
using Godot;

internal static class BattleAmbushPreparationRules
{
    internal static ApplyStatusActionPayloadDefinition FindPreparation(EquipmentAbilityBindingDefinition binding, StringName skillId)
    {
        if (binding == null || binding.GrantedActions.Count(g => g.GrantedKind == EquipmentGrantedActionKind.Skill) != 1
            || !binding.GrantedActions.Any(g => g.GrantedKind == EquipmentGrantedActionKind.Skill && g.SkillId == skillId)) return null;
        var consumedStatuses = binding.Reactions.SelectMany(r => r.Actions)
            .Select(a => a.PayloadDefinition).OfType<AddDamageDiceActionPayloadDefinition>()
            .Where(p => p.Ambush != null && !string.IsNullOrEmpty(p.Ambush.ConsumeSourceStatusId))
            .Select(p => p.Ambush.ConsumeSourceStatusId).ToHashSet(StringComparer.Ordinal);
        return binding.Reactions.Where(r => r.Trigger == EquipmentAbilityTriggerKind.OnGrantedSkillUsed
                && r.RollGate == null && r.OutcomeTable == null)
            .SelectMany(r => r.Actions).Where(a => a.RollGate == null)
            .Select(a => a.PayloadDefinition).OfType<ApplyStatusActionPayloadDefinition>()
            .FirstOrDefault(p => p.TargetSelector == "source" && p.DurationTu > 0
                && consumedStatuses.Contains(p.StatusId.ToString()));
    }
}
