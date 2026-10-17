using System;
using Godot;

internal sealed partial class BattleEquipmentAttackModifierResolver
{
    private bool IncomingGatePasses(EquipmentRollGateDefinition gate,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active,
        StringName reactionId, StringName actionId,
        BattleIncomingDamageConversionRollSnapshot snapshot, bool isPreview)
    {
        if (gate == null)
            return true;
        string key = $"{active.Source.SourceEquipmentInstanceId}::{active.Binding.BindingId}::{reactionId}::{actionId}";
        if (isPreview && snapshot != null)
            return snapshot.GetOrEvaluatePreview(key,
                BattleEquipmentAbilityRuntimeService.EstimateRollGateSuccessBasisPoints(gate));
        bool Roll() => _owner.RollGatePasses(gate, active.Binding.BindingId,
            reactionId, actionId, forcedRollValue: 0, result: null);
        return snapshot == null ? Roll() : snapshot.GetOrEvaluate(key, Roll);
    }
}
