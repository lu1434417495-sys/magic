using System;
using System.Collections.Generic;
using Godot;

// Incoming contact must be visible before an independently resolved reaction.
// The runtime remains synchronous; only detached display facts are sequenced here.
internal sealed class BattleReactionSequencePresentationPlayer : IBattleActionPresentationPlayer
{
    private readonly IBattlePresentationStage _stage;
    private readonly BattleActionPresentation _fact;
    private readonly Func<BattleActionPresentation, IBattleActionPresentationPlayer> _create;
    private readonly BattlePresentationResources _resources;
    private BattleDamageCaption _incomingCaption;
    private double _captionElapsed;
    private readonly Dictionary<StringName, (Node2D Token, BattleActionUnitSnapshot Before)> _held = new();
    private IBattleActionPresentationPlayer _current;
    private int _next;
    private bool _main = true, _disposed;
    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage => _current?.Stage ?? BattleActionPresentationStage.None;
    public bool ImpactApplied => _current?.ImpactApplied == true;
    public double DurationSeconds => _current?.DurationSeconds ?? 0;
    internal IBattleActionPresentationPlayer Current => _current;

    internal BattleReactionSequencePresentationPlayer(IBattlePresentationStage stage, BattleActionPresentation fact,
        Func<BattleActionPresentation, IBattleActionPresentationPlayer> create)
    {
        _stage = stage; _fact = fact; _create = create;
        _resources = new(stage);
        // Register before constructing the main player, which restores its earlier baseline.
        foreach (var reaction in fact.FollowUps)
            foreach (var unit in reaction.ReactionBaseline)
                if (!_held.ContainsKey(unit.UnitId)) _held[unit.UnitId] = (stage.PreparePresentationToken(unit), unit);
        _current = create(fact with { FollowUps = Array.Empty<BattleActionPresentation>() });
        IsPlaying = true;
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        if (_incomingCaption != null)
        {
            _captionElapsed += Math.Clamp(delta, 0, 0.04);
            _incomingCaption.Seek((float)Math.Min(1, _captionElapsed / 0.5));
        }
        _current?.Advance(delta);
        if (_main && (_current?.ImpactApplied == true || _current?.IsPlaying != true)) HoldReactionState();
        // The committed incoming contact launches the counter in this same tick.
        // Do not wait through the attacker's recovery or add a second windup.
        bool handoffAtContact = _main && _current?.ImpactApplied == true;
        if (_current?.IsPlaying == true && !handoffAtContact) return;
        if (handoffAtContact && _current is BattleRangedShotPresentationPlayer shot)
            _incomingCaption = shot.TransferContactCaptionTo(_resources);
        _current?.Dispose();
        if (_main) { HoldReactionState(); _main = false; }
        if (_next < _fact.FollowUps.Count) _current = _create(_fact.FollowUps[_next++]);
        else Dispose();
    }

    private void HoldReactionState()
    {
        foreach (var (token, before) in _held.Values)
        {
            if (!GodotObject.IsInstanceValid(token)) continue;
            _stage.SetPresentationHealth(token, before);
            token.Visible = before.IsAlive;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false;
        _current?.Dispose();
        _resources.Dispose();
        // Cancellation never leaves unplayed reaction damage or spent charges hidden.
        foreach (var followUp in _fact.FollowUps)
            if (followUp is BattleOrbitReactionPresentation reaction)
                foreach (var unit in new[] { reaction.SourceAfter, reaction.TargetAfter }) Restore(unit);
        foreach (var unit in _fact.Participants?.At(BattlePresentationCheckpointKind.Terminal)
            ?? Array.Empty<BattleActionUnitSnapshot>()) Restore(unit);
    }

    private void Restore(BattleActionUnitSnapshot unit)
    {
        var token = _stage.PreparePresentationToken(unit);
        if (GodotObject.IsInstanceValid(token)) { token.Visible = unit.IsAlive; token.Modulate = Colors.White; }
    }
}
