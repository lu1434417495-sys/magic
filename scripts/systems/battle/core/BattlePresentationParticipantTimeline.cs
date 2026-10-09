using System;
using System.Collections.Generic;

// Checkpoints describe committed visual state, not another combat event stream.
internal enum BattlePresentationCheckpointKind { Prelude, BeforeContact, Contact, Landing, Terminal }

internal sealed record BattlePresentationParticipantCheckpoint(
    BattlePresentationCheckpointKind Kind,
    int Index,
    IReadOnlyList<BattleActionUnitSnapshot> Units);

internal sealed record BattlePresentationParticipantTimeline(
    IReadOnlyList<BattleActionUnitSnapshot> UnitsBefore,
    IReadOnlyList<BattlePresentationParticipantCheckpoint> Checkpoints)
{
    internal IReadOnlyList<BattleActionUnitSnapshot> At(BattlePresentationCheckpointKind kind, int index = 0)
    {
        foreach (var checkpoint in Checkpoints)
            if (checkpoint.Kind == kind && checkpoint.Index == index) return checkpoint.Units;
        return Array.Empty<BattleActionUnitSnapshot>();
    }
}
