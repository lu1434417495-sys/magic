using System;
using System.Collections.Generic;
using Godot;

// Detached command facts. Only ordinary Move commands publish these paths;
// skill relocations keep their own presentation semantics.
internal sealed record BattleMovementPresentation : BattleActionPresentation
{
    internal BattleMovementPresentation(StringName unitId, IReadOnlyList<Vector2I> path,
        IReadOnlyList<BattleFacing> facings, IReadOnlyList<bool> facingLocks)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(facings);
        ArgumentNullException.ThrowIfNull(facingLocks);
        if (facings.Count != path.Count || facingLocks.Count != path.Count)
            throw new ArgumentException("Movement presentation orientation facts must match the path.");
        UnitId = unitId;
        var copy = new Vector2I[path.Count];
        for (int index = 0; index < copy.Length; index++)
            copy[index] = path[index];
        Path = Array.AsReadOnly(copy);
        Facings = Array.AsReadOnly(new List<BattleFacing>(facings).ToArray());
        FacingLocks = Array.AsReadOnly(new List<bool>(facingLocks).ToArray());
    }

    internal StringName UnitId { get; }
    internal IReadOnlyList<Vector2I> Path { get; }
    internal IReadOnlyList<BattleFacing> Facings { get; }
    internal IReadOnlyList<bool> FacingLocks { get; }
    internal override IEnumerable<StringName> PresentedUnitIds => new[] { UnitId };
}
