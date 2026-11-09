using Godot;
using System.Collections.Generic;

/// <param name="ReviveRecoveryDelayTu">Nominal normal-action threshold after revival, not a simulated time-to-action prediction; haste and slow can change actual timeline progress.</param>
internal sealed record BattleHealingPreviewEntry(StringName TargetUnitId, int MinimumHealing,
    int MaximumHealing, bool Revives, IReadOnlyList<StringName> CleansedStatusIds,
    IReadOnlyList<StringName> ProtectedStatusIds, int ReviveRecoveryDelayTu = 0);
