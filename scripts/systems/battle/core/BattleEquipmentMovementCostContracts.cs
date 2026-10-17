using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentMovementCostAuraContext
{
    public BattleState BattleState { get; init; }
    public BattleUnitState TargetUnit { get; init; }

    // The edge origin is explicit because a path query evaluates future steps without
    // mutating TargetUnit.Coord. An aura that covers TargetCell charges the step leaving it.
    public Vector2I TargetCell { get; init; }
    public Vector2I DestinationCell { get; init; }
}

internal sealed class BattleEquipmentMovementCostAuraResult
{
    public StringName BindingId { get; init; } = "";
    public StringName AuraId { get; init; } = "";
    public StringName SourceUnitId { get; init; } = "";
    public int MoveCostDelta { get; init; }
    public IReadOnlyList<StringName> DoesNotStackWithStatusIds { get; init; } =
        Array.Empty<StringName>();
    public string Label { get; init; } = "";
}

internal sealed class BattleEquipmentTerrainMoveCostSurchargeContext
{
    public BattleState BattleState { get; init; }
    public BattleUnitState TargetUnit { get; init; }
    public Vector2I TargetCell { get; init; }
    public Vector2I DestinationCell { get; init; }
}

internal sealed class BattleEquipmentTerrainMoveCostSurchargeExemptionResult
{
    public StringName BindingId { get; init; } = "";
    public StringName SourceUnitId { get; init; } = "";
    public IReadOnlyList<StringName> TerrainIds { get; init; } = Array.Empty<StringName>();
}
