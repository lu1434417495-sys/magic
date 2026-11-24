using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleBoardController
{
    private const double MovementSecondsPerCell = 0.14;
    private sealed record MovementTrack(
        Node2D Token, BattleBoardUnitSnapshot Unit, BattleMovementPresentation Fact,
        IReadOnlyList<Vector2I> Path, Vector2[] Positions, int[] Depths);

    private readonly Queue<MovementTrack> _movementTracks = new();
    private int _movementStep = 1;
    private double _movementElapsed;
    private IReadOnlyList<BattleBarrierPresentation> _movementContacts = Array.Empty<BattleBarrierPresentation>();
    private int _movementContactIndex;
    private double _movementContactElapsed;
    private bool _movementContactsPrepared;

    internal bool IsMovementPlaying => _movementTracks.Count > 0;

    internal bool PlayMovements(IReadOnlyList<BattleMovementPresentation> movements)
    {
        if (_actionPlayer?.IsPlaying == true) return false;
        CancelMovement();
        if (_snapshot == null || movements == null)
            return false;
        foreach (BattleMovementPresentation movement in movements)
        {
            BattleBoardUnitSnapshot unit = _snapshot.GetUnit(movement.UnitId);
            if (unit == null || (movement.Path.Count < 2 && movement.BarrierInteractions.Count == 0)
                || !_unitNodesById.TryGetValue(movement.UnitId, out Node2D token))
                continue;
            var positions = new Vector2[movement.Path.Count];
            var depths = new int[movement.Path.Count];
            for (int index = 0; index < movement.Path.Count; index++)
            {
                // Translate the complete footprint, including large enemies. Heights
                // come from the board generation on which this command was issued.
                Vector2I offset = movement.Path[index] - unit.AnchorCoord;
                Vector2 sum = Vector2.Zero;
                int count = 0;
                int depth = int.MinValue;
                foreach (Vector2I occupied in unit.OccupiedCoords)
                {
                    Vector2I coord = occupied + offset;
                    BattleBoardCellSnapshot cell = _snapshot.GetCell(coord);
                    if (cell == null)
                        continue;
                    sum += _get_cell_anchor_position(coord, cell.Height);
                    depth = Math.Max(depth, _get_cell_render_depth(coord, cell.Height));
                    count++;
                }
                positions[index] = count > 0 ? sum / count + _get_unit_anchor_bias() : token.Position;
                depths[index] = count > 0 ? depth : token.ZIndex;
            }
            _movementTracks.Enqueue(new(token, unit, movement, movement.Path, positions, depths));
        }
        if (!IsMovementPlaying)
            return false;
        BeginMovementTrack();
        return true;
    }

    private void BeginMovementTrack()
    {
        _movementStep = 1;
        _movementElapsed = 0;
        ResetMovementContacts();
        MovementTrack track = _movementTracks.Peek();
        SetMovementPose(track, 0, 0, track.Positions[0]);
    }

    internal void AdvanceMovement(double delta)
    {
        if (!IsMovementPlaying)
            return;
        MovementTrack track = _movementTracks.Peek();
        if (_movementStep >= track.Path.Count)
        {
            if (AdvanceMovementContacts(track, delta, terminal: true)) return;
            EndMovementTrack();
            return;
        }
        // Never skip intermediate cells after a slow frame or a window stall.
        double stepDuration = BattleAnimationTemplate.ScaleDurationSeconds(MovementSecondsPerCell);
        _movementElapsed += Math.Clamp(delta, 0, 0.05);
        float progress = (float)Math.Min(_movementElapsed / stepDuration, 1);
        Vector2 position = track.Positions[_movementStep - 1].Lerp(
            track.Positions[_movementStep], progress);
        if (progress >= .5f && AdvanceMovementContacts(track, delta, terminal: false))
        {
            _movementElapsed = stepDuration * .5;
            SetMovementPose(track, _movementStep - 1, _movementStep,
                track.Positions[_movementStep - 1].Lerp(track.Positions[_movementStep], .5f));
            return;
        }
        SetMovementPose(track, progress < 0.5f ? _movementStep - 1 : _movementStep,
            _movementStep, position);
        if (progress < 1)
            return;
        _movementElapsed = 0;
        _movementStep++;
        ResetMovementContacts();
        if (_movementStep >= track.Path.Count
            && !track.Fact.BarrierInteractions.Any(contact => contact.PassageFrom == track.Path[^1]
                && !_playedBarrierContacts.Contains(contact))) EndMovementTrack();
    }

    private void EndMovementTrack()
    {
        _movementTracks.Dequeue();
        if (IsMovementPlaying) BeginMovementTrack();
    }

    private void ResetMovementContacts()
    {
        _movementContacts = Array.Empty<BattleBarrierPresentation>();
        _movementContactIndex = 0; _movementContactElapsed = 0; _movementContactsPrepared = false;
    }

    private bool AdvanceMovementContacts(MovementTrack track, double delta, bool terminal)
    {
        if (!_movementContactsPrepared)
        {
            _movementContactsPrepared = true;
            var from = track.Path[Math.Min(_movementStep - 1, track.Path.Count - 1)];
            _movementContacts = track.Fact.BarrierInteractions.Where(contact => contact.PassageFrom == from
                && (terminal ? contact.PassageTo != from && !_playedBarrierContacts.Contains(contact)
                    : contact.PassageTo == track.Path[_movementStep])).ToArray();
        }
        if (_movementContactIndex >= _movementContacts.Count) return false;
        var fact = _movementContacts[_movementContactIndex];
        if (_movementContactElapsed == 0) PresentBarrierContact(fact);
        _movementContactElapsed += Math.Clamp(delta, 0, .05);
        double duration = BattleAnimationTemplate.ScaleDurationSeconds(
            _movementContactIndex == _movementContacts.Count - 1 && fact.PassageStopped ? .55 : .13
        );
        if (_movementContactElapsed >= duration)
        { _movementContactIndex++; _movementContactElapsed = 0; }
        return true;
    }

    private void SetMovementPose(MovementTrack track, int index, int facingIndex, Vector2 position)
    {
        // Face the executed segment before interpolation; the nearest endpoint
        // index remains responsible only for placement depth and node state.
        BattleFacing facing = track.Fact.Facings[facingIndex];
        ApplyFacingVisual(track.Token, track.Unit, facing);
        SetPresentationFacingLock(track.Token, track.Fact.FacingLocks[index], facing);
        track.Token.Position = position;
        track.Token.ZIndex = track.Depths[index];
        track.Token.SetMeta("board_coord", track.Path[index]);
        track.Token.SetMeta("sort_anchor_y", position.Y);
        track.Token.SetMeta("sort_depth", track.Depths[index]);
    }

    internal void CancelMovement()
    {
        _movementTracks.Clear();
        ResetMovementContacts();
        _movementStep = 1;
        _movementElapsed = 0;
    }
}
