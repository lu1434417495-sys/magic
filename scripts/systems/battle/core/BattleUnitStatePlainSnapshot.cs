using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal static class BattleUnitStatePlainSnapshot
{
    internal static Dictionary<string, object> Build(BattleUnitState state) =>
        state?.BuildPlainSnapshotDetached()
        ?? new Dictionary<string, object>(StringComparer.Ordinal);

    internal static GDictionary WriteOwned<TLeaseRoot>(
        GodotProjectionLease<TLeaseRoot> lease,
        BattleUnitState state,
        string reason
    )
        where TLeaseRoot : class, IDisposable =>
        TraceDictionaryProjection.WriteDictionary(lease, Build(state), reason);
}

public partial class BattleUnitState
{
    internal Dictionary<string, object> BuildPlainSnapshotDetached(BattleState observationState = null) =>
        UnitCodec.Write(this, UnitCodec.Projection.Detached, observationState);
}
