using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentStealthSource(string Key, string OwnerKey,
    StringName BindingId, EquipmentStealthProfileDefinition Profile);

internal sealed class BattleEquipmentStealthState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "equipment_stealth_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentStealthState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        Sources = Array.Empty<BattleEquipmentStealthSource>();
        CheckBonuses = Array.Empty<AbilityCheckEquipmentBonus>();
        UsedActionGroups.Clear();
        EffectGroups.Clear();
        OpportunityAvailable = true;
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal IReadOnlyList<BattleEquipmentStealthSource> Sources { get; set; } = Array.Empty<BattleEquipmentStealthSource>();
    internal IReadOnlyList<AbilityCheckEquipmentBonus> CheckBonuses { get; set; } = Array.Empty<AbilityCheckEquipmentBonus>();
    internal HashSet<string> UsedActionGroups { get; } = new(StringComparer.Ordinal);
    internal Dictionary<StringName, string> EffectGroups { get; } = new();
    internal bool OpportunityAvailable { get; private set; } = true;
    internal void BeginAcceptedAction() { UsedActionGroups.Clear(); OpportunityAvailable = true; }
    internal bool TryConsumeOpportunity()
    {
        if (!OpportunityAvailable) return false;
        OpportunityAvailable = false;
        return true;
    }
    internal BattleEquipmentStealthState Clone()
    {
        var result = new BattleEquipmentStealthState { Sources = Sources, CheckBonuses = CheckBonuses, OpportunityAvailable = OpportunityAvailable };
        foreach (var key in UsedActionGroups) result.UsedActionGroups.Add(key);
        foreach (var pair in EffectGroups) result.EffectGroups.Add(pair.Key, pair.Value);
        return result;
    }
    internal Dictionary<string, object> ToPlainSnapshot() => new()
    {
        ["sources"] = Sources.Select(s => s.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray(),
        ["used_action_groups"] = UsedActionGroups.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
        ["effect_groups"] = EffectGroups.ToDictionary(p => p.Key.ToString(), p => (object)p.Value),
        ["opportunity_available"] = OpportunityAvailable,
    };
}

public partial class BattleUnitState
{
    internal BattleEquipmentStealthState EquipmentStealthState { get; set; } = new();
}
