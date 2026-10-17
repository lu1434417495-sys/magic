using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleEquipmentRangedAugmentSelectionSnapshot(
    BattleEquipmentRangedAugmentOptionSnapshot Option,
    BattleEquipmentRangedAugmentMode SelectedMode,
    StringName AnchorUnitId,
    string AnchorDisplayName,
    IReadOnlyList<StringName> AdditionalTargetUnitIds,
    GameRuntimeBattleSelectionStage SelectionStage
)
{
    internal static BattleEquipmentRangedAugmentSelectionSnapshot Empty { get; } = new(
        null,
        BattleEquipmentRangedAugmentMode.None,
        "",
        "",
        Array.Empty<StringName>(),
        GameRuntimeBattleSelectionStage.Target
    );

    internal bool IsValid => Option != null && Option.ModifierId != "";

    internal bool CanConfirmScatter =>
        IsValid
        && Option.Available
        && SelectedMode == BattleEquipmentRangedAugmentMode.Scatter
        && AnchorUnitId != ""
        && SelectionStage == GameRuntimeBattleSelectionStage.EquipmentRangedScatterTargets;
}
