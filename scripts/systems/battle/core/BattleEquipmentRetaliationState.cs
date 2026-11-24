using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleEquipmentRetaliationState : IBattleStateComponent
{
    string IBattleStateComponent.ComponentKey => "equipment_retaliations";
    void IBattleStateComponent.CloneForPreview(BattleState targetState) => targetState?.CopyEquipmentRetaliationStateFrom(this);
    void IBattleStateComponent.ClearForBattleReset() => Clear();
    object IBattleStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal Dictionary<string, int> NextEligibleTuBySourceReactionAttacker { get; } =
        new(StringComparer.Ordinal);

    internal BattleEquipmentRetaliationState Clone()
    {
        var copy = new BattleEquipmentRetaliationState();
        foreach ((string key, int value) in NextEligibleTuBySourceReactionAttacker)
            copy.NextEligibleTuBySourceReactionAttacker.Add(key, value);
        return copy;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot()
    {
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (
            string key in NextEligibleTuBySourceReactionAttacker.Keys.OrderBy(
                value => value,
                StringComparer.Ordinal
            )
        )
        {
            values[key] = NextEligibleTuBySourceReactionAttacker[key];
        }
        return values;
    }

    internal static string CooldownKey(
        StringName sourceEquipmentInstanceId,
        StringName bindingId,
        StringName reactionId,
        StringName attackerUnitId
    ) =>
        $"{sourceEquipmentInstanceId}\u001f{bindingId}\u001f{reactionId}\u001f{attackerUnitId}";

    internal void Clear() => NextEligibleTuBySourceReactionAttacker.Clear();
}

public partial class BattleState
{
    internal BattleEquipmentRetaliationState EquipmentRetaliationState { get; private set; } = new();

    internal void CopyEquipmentRetaliationStateFrom(BattleState source)
    {
        EquipmentRetaliationState = source?.EquipmentRetaliationState?.Clone() ?? new();
    }

    internal void CopyEquipmentRetaliationStateFrom(BattleEquipmentRetaliationState source)
    {
        EquipmentRetaliationState = source?.Clone() ?? new();
    }

    internal void ClearEquipmentRetaliationState() => EquipmentRetaliationState.Clear();
}
