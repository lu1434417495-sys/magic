using System.Collections.Generic;
using Godot;

// Applies reaction-only participants alongside each action's authored contact beat.
// The concrete player retains its attack pose and direct target's death animation.
internal sealed class BattlePresentationParticipantPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattlePresentationParticipantTimeline _timeline;
    private readonly Dictionary<StringName, Node2D> _tokens = new();

    internal BattlePresentationParticipantPlayer(IBattlePresentationStage stage,
        BattlePresentationParticipantTimeline timeline)
    {
        _stage = stage;
        _timeline = timeline;
        if (timeline == null) return;
        foreach (var unit in timeline.UnitsBefore)
        {
            var token = stage.PreparePresentationToken(unit);
            if (token != null) _tokens[unit.UnitId] = token;
        }
    }

    internal void Apply(BattlePresentationCheckpointKind kind, int index = 0,
        StringName preservePose = default, StringName fadingTarget = default,
        StringName attackSource = default, BattleFacing? attackFacing = null)
    {
        if (_timeline == null) return;
        foreach (var unit in _timeline.At(kind, index))
        {
            if (!_tokens.TryGetValue(unit.UnitId, out var token) || !GodotObject.IsInstanceValid(token)) continue;
            if (unit.UnitId != preservePose) _stage.SetPresentationPose(token, unit);
            if (unit.UnitId == attackSource && attackFacing is BattleFacing facing && unit.IsAlive)
                _stage.SetPresentationAttackFacing(token, unit, facing);
            _stage.SetPresentationHealth(token, unit);
            if (unit.UnitId != fadingTarget || unit.IsAlive) token.Visible = unit.IsAlive;
        }
    }
}
