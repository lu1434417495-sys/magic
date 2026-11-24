using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentMeleeOptionSnapshot(StringName PoolId, int AvailableCharges,
    int PendingCharges, StringName BurstModifierId, int BurstRemaining);
internal static class BattleEquipmentMeleeOptionRules
{
    internal static IReadOnlyList<BattleEquipmentMeleeOptionSnapshot> Query(BattleUnitState unit,
        BattleState state,IReadOnlyDictionary<StringName,EquipmentAbilityBindingDefinition> bindings)
    {
        var result = new List<BattleEquipmentMeleeOptionSnapshot>();
        var seenPools = new HashSet<StringName>();
        foreach (var active in BattleEquipmentMeleeCommandRules.CollectProjectedMeleeBindings(unit,bindings))
        {
            foreach (var p in active.Binding.GetProfiles<EquipmentChargeProfileDefinition>())
                if (p.AllowsDischarge && seenPools.Add(p.PoolId))
                    result.Add(new(p.PoolId,unit.EquipmentChargeState.Available(p.PoolId),
                        unit.EquipmentChargeState.Pending(p.PoolId),"",0));
            foreach (var b in active.Binding.GetProfiles<EquipmentMeleeBurstDefinition>())
            {
                string sourceKey = BattleEquipmentMeleeCommandRules.ChargeSourceKey(active);
                int reserved = unit.EquipmentChargeState.Commands.Where(command => command.BurstSourceKey == sourceKey
                    && command.BurstModifierId == b.ModifierId).Sum(command => command.BurstRemaining);
                result.Add(new("",0,0,b.ModifierId,Math.Max(0,
                    BattleEquipmentMeleeCommandRules.GetMeleeBurstRemaining(unit,active.Source,b,state)-reserved)));
            }
        }
        return result;
    }
}
