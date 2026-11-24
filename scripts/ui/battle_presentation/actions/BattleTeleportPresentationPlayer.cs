using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleTeleportPresentationPlayer : IBattleActionPresentationPlayer
{
    internal const double DepartureAt = 0.10;
    internal const double HiddenAt = 0.20;
    internal const double ArrivalAt = 0.24;
    internal const double VisibleAt = 0.39;
    internal const double Duration = 0.56;
    private enum Beat { Prepare, Depart, Arrive, Complete }
    private readonly IBattlePresentationStage _stage;
    private readonly BattleTeleportPresentation _fact;
    private readonly BattlePresentationPlaybackOptions _options;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationEventCursor<Beat> _events;
    private readonly List<BattleTeleportEffect> _effects = new();
    private readonly Node2D _source;
    private readonly BattlePresentationBodyPose _pose;
    private readonly Material _originalMaterial;
    private readonly CanvasItem[] _overlays;
    private readonly Color[] _overlayColors;
    private NativeLeaseScope _lease;
    private ShaderMaterial _dissolve;
    private double _elapsed;
    private readonly BattleBarrierPassagePlayback _barrierPassages;
    private bool _disposed, _cleaned;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    public double DurationSeconds => _source != null
        ? (_fact.Relocated ? Duration : 0.28) + _barrierPassages.DurationSeconds : 0;

    internal BattleTeleportPresentationPlayer(IBattlePresentationStage stage, BattleTeleportPresentation fact,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _options = options;
        _barrierPassages = new(stage, fact);
        if (fact?.SourceBefore == null || fact.SourceAfter == null) return;
        _resources = new BattlePresentationResources(stage);
        _participants = new BattlePresentationParticipantPlayer(stage, fact.Participants);
        _source = stage.PreparePresentationToken(fact.SourceBefore);
        if (_source == null) return;
        _pose = new BattlePresentationBodyPose(_source, stage.PresentationGroundBias);
        _originalMaterial = _pose.Body?.Material;
        _overlays = new CanvasItem[] { _source.TokenDecoration(), _source.TokenHealthBar(), _source.TokenGlyph() };
        _overlayColors = Array.ConvertAll(_overlays, item => item?.Modulate ?? Colors.White);
        if (_pose.Body != null)
        {
            _lease = new NativeLeaseScope(nameof(BattleTeleportPresentationPlayer), LifetimeDomain.SceneTree);
            _dissolve = _lease.Own(new ShaderMaterial
            {
                Shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                    "res://assets/shaders/battle_teleport_dissolve.gdshader"),
            }, "teleport character dissolve");
            _pose.Body.Material = _dissolve;
        }
        AddEndpoint(fact.SourceBefore, false, _source.ZIndex);
        var events = new List<BattlePresentationTimedEvent<Beat>>
        {
            new(0, Beat.Prepare), new(DepartureAt, Beat.Depart),
        };
        if (fact.Relocated) events.Add(new(ArrivalAt, Beat.Arrive));
        events.Add(new(fact.Relocated ? Duration : 0.28, Beat.Complete));
        _events = new BattlePresentationEventCursor<Beat>(events, ApplyBeat);
        IsPlaying = true;
        Advance(0);
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || _disposed) return;
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        if (_elapsed + delta >= DepartureAt && _barrierPassages.Advance(delta)) return;
        _elapsed += delta;
        _events.AdvanceTo(_elapsed);
        if (!IsPlaying) return;
        Stage = _elapsed < DepartureAt ? BattleActionPresentationStage.Anticipation
            : !_fact.Relocated || _elapsed < ArrivalAt ? BattleActionPresentationStage.Departure
            : _elapsed < VisibleAt ? BattleActionPresentationStage.Arrival : BattleActionPresentationStage.Recovery;
        SampleBody();
        foreach (var effect in _effects) effect.Seek(_elapsed);
    }

    private void ApplyBeat(BattlePresentationTimedEvent<Beat> entry)
    {
        switch (entry.Value)
        {
            case Beat.Prepare:
                PlaySound("gather", entry.At, -17);
                break;
            case Beat.Depart:
                _participants.Apply(BattlePresentationCheckpointKind.Prelude, preservePose: _fact.SourceBefore.UnitId);
                PlaySound(_fact.Relocated ? "depart" : "fizzle", entry.At, -13);
                break;
            case Beat.Arrive:
                _pose.Restore();
                _stage.SetPresentationPose(_source, _fact.SourceAfter);
                _stage.SetPresentationHealth(_source, _fact.SourceAfter);
                _pose.Capture();
                _participants.Apply(BattlePresentationCheckpointKind.Landing, preservePose: _fact.SourceBefore.UnitId);
                ImpactApplied = true;
                // A skipped animation still applies every fact, without spawning stale flashes/audio.
                if (_elapsed < Duration) AddEndpoint(_fact.SourceAfter, true, _source.ZIndex);
                PlaySound("arrive", entry.At, -12);
                break;
            case Beat.Complete:
                Finish();
                break;
        }
    }

    private void SampleBody()
    {
        _pose.Restore();
        float hidden = !_fact.Relocated ? 0 : _elapsed < ArrivalAt
            ? Progress(DepartureAt, HiddenAt) : 1 - Progress(ArrivalAt, VisibleAt);
        _dissolve?.SetShaderParameter("dissolve_amount", hidden);
        _dissolve?.SetShaderParameter("radiance", _fact.Relocated
            ? MathF.Sin(Progress(0, VisibleAt) * MathF.PI) : 0);
        if (GodotObject.IsInstanceValid(_pose.Body))
        {
            _pose.Body.Scale = _pose.Scale * new Vector2(1 - hidden * 0.09f, 1 + hidden * 0.025f);
            _pose.Body.Position += _stage.PresentationGroundBias - _pose.Body.Transform * _pose.FootLocal;
        }
        // HP and the defensive-facing marker fade, but never become spell fragments.
        SetOverlayAlpha(1 - hidden);
    }

    private void AddEndpoint(BattleActionUnitSnapshot unit, bool arrival, int depth)
    {
        float size = _stage.PresentationTileWidth * Math.Max(1, Math.Max(unit.Footprint.X, unit.Footprint.Y));
        float height = _pose.Body == null ? size * 1.6f
            : Math.Max(size, _pose.Body.GetRect().Size.Y * Math.Abs(_pose.Scale.Y));
        for (int layer = 0; layer < 2; layer++)
        {
            var effect = _resources.Add(new BattleTeleportEffect
            {
                Name = $"Teleport{(arrival ? "Arrival" : "Departure")}{(layer == 0 ? "Ring" : "Shards")}",
                Position = _stage.PresentationPosition(unit) + _stage.PresentationGroundBias,
                ZIndex = depth + (layer == 0 ? -1 : 1),
            });
            effect.Configure(size, height, arrival, layer == 1, !_fact.Relocated);
            _effects.Add(effect);
        }
    }

    private float Progress(double from, double to) => (float)Math.Clamp((_elapsed - from) / (to - from), 0, 1);

    private void SetOverlayAlpha(float alpha)
    {
        for (int i = 0; i < _overlays.Length; i++)
            if (GodotObject.IsInstanceValid(_overlays[i]))
                _overlays[i].Modulate = _overlayColors[i] with { A = _overlayColors[i].A * alpha };
    }

    private void PlaySound(string name, double at, float volume)
    {
        if (_options?.Muted == true || DisplayServer.GetName() == "headless" || _elapsed - at > 0.09) return;
        var audio = _resources.Add(new AudioStreamPlayer
        {
            Name = "TeleportAudio", VolumeDb = volume,
            Stream = EngineAssetAccess.ResolveCodeAssetBorrowed<AudioStream>(
                $"res://assets/main/battle/effects/teleport/{name}.wav"),
        });
        audio.Play();
    }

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
        if (GodotObject.IsInstanceValid(_pose?.Body)) _pose.Body.Material = _originalMaterial;
        if (_overlays != null) SetOverlayAlpha(1);
        _resources?.Dispose();
        _effects.Clear();
        _dissolve = null;
        _lease?.Dispose(); _lease = null;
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
