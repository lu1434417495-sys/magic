using System;
using Godot;

public sealed partial class BattleGridService
{
    // A movement segment owns the last legal footprint while its anchor passes an occupied
    // intermediate cell. Occupants of that cell are never replaced or cleared.
    internal sealed class UnitTransitScope : IDisposable
    {
        private readonly BattleGridService _grid;
        private readonly BattleState _state;
        private readonly BattleUnitState _unit;
        private Vector2I _reservedAnchor;
        internal bool Enabled { get; }
        internal UnitTransitScope(BattleGridService grid, BattleState state, BattleUnitState unit, bool enabled)
        { _grid = grid; _state = state; _unit = unit; Enabled = enabled; _reservedAnchor = unit.GetAnchorCoord(); }

        internal bool Move(Vector2I destination, bool mustLand)
        {
            if (!Enabled) return _grid.MoveUnit(_state, _unit, destination);
            if (BattleTemporalStatusService.HasTimeStasis(_unit)
                || !_grid.CanUnitStepBetweenAnchors(_state, _unit, _unit.GetAnchorCoord(), destination, true)) return false;
            bool free = _grid.CanPlaceFootprint(_state, destination, _unit.GetFootprintSize(), _unit.unit_id, _unit);
            if (mustLand && !free) return false;
            if (free)
            {
                foreach (var coord in _grid.GetUnitTargetCoords(_unit, _reservedAnchor))
                    if (_grid.GetCellState(_state, coord)?.occupant_unit_id == _unit.unit_id)
                        _grid.SetOccupant(_state, coord, "", false);
                _unit.SetAnchorCoord(destination);
                _grid.SetOccupantsTyped(_state, _unit.GetOccupiedCoordsReadViewTyped(), _unit.unit_id, false);
                _reservedAnchor = destination;
            }
            else _unit.SetAnchorCoord(destination);
            _state.MarkMovementGeometryChanged();
            _grid.NotifyUnitPositionCommitted(_state, _unit);
            return true;
        }

        public void Dispose()
        {
            if (!Enabled || _unit.GetAnchorCoord() == _reservedAnchor) return;
            // Restore only while still in an occupied transit cell. A canonical displacement
            // to a free cell has already committed its own position and is not rolled back.
            if (_grid.CanPlaceFootprint(_state, _unit.GetAnchorCoord(), _unit.GetFootprintSize(), _unit.unit_id, _unit))
            {
                foreach (var coord in _grid.GetUnitTargetCoords(_unit, _reservedAnchor))
                    if (_grid.GetCellState(_state, coord)?.occupant_unit_id == _unit.unit_id)
                        _grid.SetOccupant(_state, coord, "", false);
                if (_unit.IsAlive())
                    _grid.SetOccupantsTyped(_state, _unit.GetOccupiedCoordsReadViewTyped(), _unit.unit_id, false);
            }
            else _unit.SetAnchorCoord(_reservedAnchor);
            if (!_unit.IsAlive())
            {
                foreach (var coord in _grid.GetUnitTargetCoords(_unit, _reservedAnchor))
                    if (_grid.GetCellState(_state, coord)?.occupant_unit_id == _unit.unit_id)
                        _grid.SetOccupant(_state, coord, "", false);
                _grid.ClearUnitOccupancy(_state, _unit);
            }
            _state.MarkMovementGeometryChanged();
            _grid.NotifyUnitPositionCommitted(_state, _unit);
        }
    }
}
