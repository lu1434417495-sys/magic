using System;
using Godot;

// Owns the actor that may be changed while evaluating one command. Nested commands
// receive a separate scope, so precision/charge consumption cannot reach their parent.
internal sealed class BattleDetachedUnitPreviewScope : IDisposable
{
    internal BattleDetachedUnitPreviewScope(BattleUnitReadView source)
    {
        Actor = source.DuplicateForPreview();
    }

    internal BattleUnitState Actor { get; private set; }
    internal BattleUnitReadView ReadView => Actor;
    public void Dispose() => Actor = null;
}
