using System;
using System.Collections.Generic;
using Godot;

// Projects the committed ground-jump fact as one continuous physical body arc.
// All legality, relocation, height and participant outcomes are already frozen in the fact.
internal sealed class BattleJumpPresentationPlayer : IBattleActionPresentationPlayer
{
    internal const double CrouchEnd = 0.12;
    internal const double TakeoffAt = 0.18;
    internal const double LandingAt = 0.64;
    internal const double RecoveryEnd = 0.82;
    internal const double FailedDuration = 0.34;

    private enum Beat { Prepare, Takeoff, Land, Complete }

    private readonly IBattlePresentationStage _stage;
    private readonly BattleJumpPresentation _fact;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationEventCursor<Beat> _events;
    private readonly BattleBarrierPassagePlayback _barrierPassages;
    private readonly Node2D _source;
    private readonly BattlePresentationBodyPose _pose;
    private readonly Vector2 _origin;
    private readonly Vector2 _destination;
    private readonly Vector2 _layerScreenVector;
    private readonly Vector2 _travelDirection;
    private readonly int _apexHeight;
    private readonly int _originalDepth;
    private readonly List<(BattleJumpDustEffect Effect, double At)> _dust = new();
    private double _elapsed;
    private bool _disposed;
    private bool _cleaned;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    public double DurationSeconds => _source != null
        ? (_fact.Relocated ? RecoveryEnd : FailedDuration) + _barrierPassages.DurationSeconds : 0;

    internal float CurrentAirProgress => Progress(TakeoffAt, LandingAt);
    internal float CurrentArcLiftLayers => ArcLiftLayers(CurrentAirProgress);
    internal Vector2 OriginScreenPosition => _origin;
    internal Vector2 DestinationScreenPosition => _destination;
    internal Vector2 LayerScreenVector => _layerScreenVector;

    internal BattleJumpPresentationPlayer(IBattlePresentationStage stage,
        BattleJumpPresentation fact, BattlePresentationPlaybackOptions options)
    {
        _stage = stage;
        _fact = fact;
        _barrierPassages = new(stage, fact);
        if (fact?.SourceBefore == null || fact.SourceAfter == null) return;
        _resources = new BattlePresentationResources(stage);
        _participants = new BattlePresentationParticipantPlayer(stage, fact.Participants);
        _source = stage.PreparePresentationToken(fact.SourceBefore);
        if (_source == null) return;
        _pose = new BattlePresentationBodyPose(_source, stage.PresentationGroundBias);
        _origin = stage.PresentationPosition(fact.SourceBefore);
        _destination = stage.PresentationPosition(fact.SourceAfter);
        _layerScreenVector = stage.PresentationGroundPosition(fact.SourceBefore.Anchor, 1)
            - stage.PresentationGroundPosition(fact.SourceBefore.Anchor, 0);
        Vector2 travel = _destination - _origin;
        _travelDirection = travel.LengthSquared() > .01f ? travel.Normalized() : Vector2.Right;
        _apexHeight = Math.Max(fact.SourceBefore.Height, fact.SourceAfter.Height) + Math.Max(0, fact.ArcHeight);
        _originalDepth = _source.ZIndex;

        var events = new List<BattlePresentationTimedEvent<Beat>>
        {
            new(0, Beat.Prepare), new(TakeoffAt, Beat.Takeoff),
        };
        if (fact.Relocated) events.Add(new(LandingAt, Beat.Land));
        events.Add(new(fact.Relocated ? RecoveryEnd : FailedDuration, Beat.Complete));
        _events = new BattlePresentationEventCursor<Beat>(events, ApplyBeat);
        IsPlaying = true;
        Advance(0);
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || _disposed) return;
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        if (_elapsed + delta >= TakeoffAt && _barrierPassages.Advance(delta)) return;
        _elapsed += delta;
        _events.AdvanceTo(_elapsed);
        if (!IsPlaying) return;

        Stage = _elapsed < TakeoffAt ? BattleActionPresentationStage.Anticipation
            : !_fact.Relocated || _elapsed < LandingAt ? BattleActionPresentationStage.Departure
            : _elapsed < RecoveryEnd ? BattleActionPresentationStage.Arrival
            : BattleActionPresentationStage.Recovery;
        SampleBody();
        for (int i = 0; i < _dust.Count; i++)
            _dust[i].Effect.Seek((float)Math.Clamp((_elapsed - _dust[i].At) / .28, 0, 1));
    }

    private void ApplyBeat(BattlePresentationTimedEvent<Beat> entry)
    {
        switch (entry.Value)
        {
            case Beat.Prepare:
                break;
            case Beat.Takeoff:
                _participants.Apply(BattlePresentationCheckpointKind.Prelude,
                    preservePose: _fact.SourceBefore.UnitId);
                AddDust(_fact.SourceBefore, landing: false, entry.At);
                break;
            case Beat.Land:
                _pose.Restore();
                _stage.SetPresentationPose(_source, _fact.SourceAfter);
                _stage.SetPresentationHealth(_source, _fact.SourceAfter);
                _pose.Capture();
                _participants.Apply(BattlePresentationCheckpointKind.Landing,
                    preservePose: _fact.SourceBefore.UnitId);
                ImpactApplied = true;
                if (_elapsed < RecoveryEnd) AddDust(_fact.SourceAfter, landing: true, entry.At);
                break;
            case Beat.Complete:
                Finish();
                break;
        }
    }

    private void SampleBody()
    {
        _pose.Restore();
        if (!GodotObject.IsInstanceValid(_source)) return;

        if (_fact.Relocated && _elapsed >= TakeoffAt && _elapsed < LandingAt)
        {
            float t = CurrentAirProgress;
            _source.Position = _origin.Lerp(_destination, t) + _layerScreenVector * ArcLiftLayers(t);
            Vector2 coord = ((Vector2)_fact.SourceBefore.Anchor).Lerp(_fact.SourceAfter.Anchor, t);
            _source.ZIndex = _stage.PresentationDepth(coord) + 2;
            if (GodotObject.IsInstanceValid(_pose.Body))
            {
                float stretch = MathF.Sin(t * MathF.PI);
                _pose.Body.Scale = _pose.Scale * new Vector2(1 - stretch * .055f, 1 + stretch * .085f);
                _pose.Body.Rotation = _pose.Rotation + _travelDirection.X * .055f * MathF.Sin(t * MathF.PI);
                _pose.Body.Position += _stage.PresentationGroundBias - _pose.Body.Transform * _pose.FootLocal;
            }
            return;
        }

        BattleActionUnitSnapshot grounded = _fact.Relocated && _elapsed >= LandingAt
            ? _fact.SourceAfter : _fact.SourceBefore;
        _source.Position = _stage.PresentationPosition(grounded);
        _source.ZIndex = _stage.PresentationDepth(grounded.Anchor);
        float squash;
        if (_elapsed < TakeoffAt)
            squash = .18f * EaseOut(Progress(0, CrouchEnd)) * (1 - EaseOut(Progress(CrouchEnd, TakeoffAt)));
        else if (_fact.Relocated)
            squash = .20f * (1 - EaseOut(Progress(LandingAt, RecoveryEnd)));
        else
            squash = .12f * (1 - EaseOut(Progress(TakeoffAt, FailedDuration)));
        _pose.LeanAroundFeet(_travelDirection, .018f * (1 - squash), squash,
            _stage.PresentationTileWidth, _stage.PresentationBodyCenter(_source));
    }

    private float ArcLiftLayers(float t)
    {
        float baseHeight = Mathf.Lerp(_fact.SourceBefore.Height, _fact.SourceAfter.Height, t);
        return 4 * (_apexHeight - baseHeight) * t * (1 - t);
    }

    private void AddDust(BattleActionUnitSnapshot unit, bool landing, double at)
    {
        float width = _stage.PresentationTileWidth * Math.Max(1, Math.Max(unit.Footprint.X, unit.Footprint.Y));
        var effect = _resources.Add(new BattleJumpDustEffect
        {
            Name = landing ? "JumpLandingDust" : "JumpTakeoffDust",
            Position = _stage.PresentationPosition(unit) + _stage.PresentationGroundBias,
            ZIndex = _stage.PresentationDepth(unit.Anchor) + 1,
        });
        effect.Configure(width, landing);
        _dust.Add((effect, at));
    }

    private float Progress(double from, double to) =>
        (float)Math.Clamp((_elapsed - from) / Math.Max(.0001, to - from), 0, 1);

    private static float EaseOut(float value) => 1 - MathF.Pow(1 - Mathf.Clamp(value, 0, 1), 2);

    private void Finish()
    {
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        Cleanup();
        _participants.Apply(BattlePresentationCheckpointKind.Terminal);
        _stage.SetPresentationPose(_source, _fact.SourceAfter);
        _stage.SetPresentationHealth(_source, _fact.SourceAfter);
        if (GodotObject.IsInstanceValid(_source)) _source.Visible = _fact.SourceAfter.IsAlive;
    }

    private void Cleanup()
    {
        if (_cleaned) return;
        _cleaned = true;
        _pose?.Restore();
        if (GodotObject.IsInstanceValid(_source))
        {
            _source.Position = _stage.PresentationPosition(_fact.SourceAfter);
            _source.ZIndex = _originalDepth;
        }
        _resources?.Dispose();
        _dust.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _events?.Cancel();
        if (IsPlaying) Finish();
        else Cleanup();
    }
}
