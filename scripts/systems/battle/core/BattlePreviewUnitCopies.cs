using System.Collections.Generic;
using Godot;

// One local rule evaluation owns each requested unit at most once. Source == target
// therefore observes the same detached owner, including when callers supply a projection.
internal sealed class BattlePreviewUnitCopies
{
    private readonly BattleStateReadView _source;
    private readonly Dictionary<StringName, BattleUnitState> _copies = new();
    internal BattlePreviewUnitCopies(BattleStateReadView source) => _source = source;
    internal BattleUnitState Get(BattleUnitReadView unit)
    {
        if (!unit.IsValid) return null;
        if (!_copies.TryGetValue(unit.UnitId, out var copy))
        {
            copy = unit.DuplicateForPreview();
            _copies.Add(unit.UnitId, copy);
        }
        return copy;
    }
    internal BattleUnitState GetUnit(StringName id) => Get(_source.GetUnit(id));
    internal bool TryGetUnit(StringName id, out BattleUnitState unit)
    {
        unit = GetUnit(id);
        return unit != null;
    }
}
