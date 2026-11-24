using System;
using System.Collections.Generic;
using Godot;

// Both occupied cells are projected from the committed snapshots in one landing beat.
// The player never draws or traverses the cells between them.
internal sealed class BattlePositionSwapPresentationPlayer : IBattleActionPresentationPlayer
{
    internal const double DepartureAt = 0.32;
    internal const double HiddenAt = 0.49;
    internal const double ArrivalAt = 0.57;
    internal const double VisibleAt = 0.75;
    internal const double Duration = 1.02;

    private enum Beat { Gather, Depart, Resolve, Arrive, Complete }

    private sealed class TokenVisual
    {
        internal readonly Node2D Token;
        internal readonly BattlePresentationBodyPose Pose;
        internal readonly Material OriginalMaterial;
        internal readonly Color OriginalTokenColor;
        internal readonly CanvasItem[] Overlays;
        internal readonly Color[] OverlayColors;
        internal ShaderMaterial Dissolve;

        internal TokenVisual(Node2D token, Vector2 groundBias)
        {
            Token = token;
            Pose = new BattlePresentationBodyPose(token, groundBias);
            OriginalMaterial = Pose.Body?.Material;
            OriginalTokenColor = token.Modulate;
            Overlays = new CanvasItem[] { token.TokenDecoration(), token.TokenHealthBar(), token.TokenGlyph() };
            OverlayColors = Array.ConvertAll(Overlays, item => item?.Modulate ?? Colors.White);
        }

        internal void Restore()
        {
            Pose.Restore();
            if (!GodotObject.IsInstanceValid(Token)) return;
            Token.Modulate = OriginalTokenColor;
            if (GodotObject.IsInstanceValid(Pose.Body)) Pose.Body.Material = OriginalMaterial;
            SetOverlayAlpha(1);
        }

        internal void SetOverlayAlpha(float alpha)
        {
            for (int i = 0; i < Overlays.Length; i++)
                if (GodotObject.IsInstanceValid(Overlays[i]))
                    Overlays[i].Modulate = OverlayColors[i] with { A = OverlayColors[i].A * alpha };
        }
    }

    private readonly IBattlePresentationStage _stage;
    private readonly BattlePositionSwapPresentation _fact;
    private readonly BattlePresentationPlaybackOptions _options;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationEventCursor<Beat> _events;
    private readonly List<BattlePositionSwapEffect> _effects = new();
    private readonly TokenVisual _source;
    private readonly TokenVisual _target;
    private readonly BattleUnitAttackFrames _castFrames;
    private readonly BattleFacing _castFacing;
    private NativeLeaseScope _lease;
    private BattleDamageCaption _caption;
    private double _elapsed;
    private bool _disposed, _cleaned;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    public double DurationSeconds => _source != null && _target != null ? Duration : 0;

    internal BattlePositionSwapPresentationPlayer(IBattlePresentationStage stage,
        BattlePositionSwapPresentation fact, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _options = options;
        if (fact?.SourceBefore == null || fact.TargetBefore == null
            || fact.SourceAfter == null || fact.TargetAfter == null) return;

        _resources = new BattlePresentationResources(stage);
        Node2D source = stage.PreparePresentationToken(fact.SourceBefore);
        Node2D target = stage.PreparePresentationToken(fact.TargetBefore);
        if (source == null || target == null || source == target) return;
        _participants = new BattlePresentationParticipantPlayer(stage, fact.Participants);
        _source = new TokenVisual(source, stage.PresentationGroundBias);
        _target = new TokenVisual(target, stage.PresentationGroundBias);

        Vector2I sourceCenter = fact.SourceBefore.Anchor * 2 + fact.SourceBefore.Footprint - Vector2I.One;
        Vector2I targetCenter = fact.TargetBefore.Anchor * 2 + fact.TargetBefore.Footprint - Vector2I.One;
        _castFacing = BattleFacingRules.FaceVector(targetCenter - sourceCenter, fact.SourceBefore.Facing);
        BattleUnitAttackFrames frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, _castFacing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _castFrames = frames;

        AttachDissolve(_source, new Color(0.29f, 0.87f, 1.0f));
        AttachDissolve(_target, new Color(0.75f, 0.52f, 1.0f));
        AddEndpoint(fact.SourceBefore, _source, sourceEnd: true, arrival: false);
        AddEndpoint(fact.TargetBefore, _target, sourceEnd: false, arrival: false);

        var beats = new List<BattlePresentationTimedEvent<Beat>>
        {
            new(0, Beat.Gather), new(DepartureAt, Beat.Depart),
        };
        beats.Add(fact.Outcome == BattlePositionSwapOutcome.Swapped
            ? new(ArrivalAt, Beat.Arrive) : new(HiddenAt, Beat.Resolve));
        beats.Add(new(Duration, Beat.Complete));
        _events = new BattlePresentationEventCursor<Beat>(beats, ApplyBeat);
        IsPlaying = true;
        Advance(0);
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || _disposed) return;
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        _elapsed += delta;
        _events.AdvanceTo(_elapsed);
        if (!IsPlaying) return;

        Stage = _elapsed < DepartureAt ? BattleActionPresentationStage.Anticipation
            : _elapsed < ArrivalAt ? BattleActionPresentationStage.Departure
            : _elapsed < VisibleAt ? BattleActionPresentationStage.Arrival
            : BattleActionPresentationStage.Recovery;
        SampleBodies();
        foreach (BattlePositionSwapEffect effect in _effects) effect.Seek(_elapsed);
        _caption?.Seek(Progress(HiddenAt, Duration));
    }

    private void ApplyBeat(BattlePresentationTimedEvent<Beat> beat)
    {
        switch (beat.Value)
        {
            case Beat.Gather:
                PlaySound("gather", beat.At, -16);
                break;
            case Beat.Depart:
                RestorePoses();
                _participants.Apply(BattlePresentationCheckpointKind.Prelude);
                CapturePoses();
                if (_fact.Outcome == BattlePositionSwapOutcome.Swapped)
                    PlaySound("depart", beat.At, -12);
                break;
            case Beat.Resolve:
                RestorePoses();
                // Returning from the authored cast frame must also restore facing
                // metadata and the health bar's artwork-dependent vertical offset.
                _stage.SetPresentationPose(_source.Token, _fact.SourceBefore);
                _stage.SetPresentationPose(_target.Token, _fact.TargetBefore);
                CapturePoses();
                ImpactApplied = true;
                if ((_fact.Outcome is BattlePositionSwapOutcome.Resisted or BattlePositionSwapOutcome.Immune)
                    && _elapsed < Duration)
                    _caption = _resources.Add(BattleDamageCaption.Create("PositionSwapResult",
                        _fact.Outcome == BattlePositionSwapOutcome.Resisted ? "抵抗" : "免疫",
                        _stage.PresentationCaptionAnchor(_target.Token)));
                PlaySound("fizzle", beat.At, -14);
                break;
            case Beat.Arrive:
                // Restore both authored poses before a checkpoint projects either unit.
                // Apply has only one preservePose slot, so never capture a temporary cast frame.
                RestorePoses();
                _participants.Apply(BattlePresentationCheckpointKind.Landing);
                ProjectAfterBoth();
                CapturePoses();
                ImpactApplied = true;
                // The destination effect inherits the depth after both token poses land.
                if (_elapsed < Duration)
                {
                    AddEndpoint(_fact.SourceAfter, _source, sourceEnd: false, arrival: true);
                    AddEndpoint(_fact.TargetAfter, _target, sourceEnd: true, arrival: true);
                }
                PlaySound("arrive", beat.At, -11);
                break;
            case Beat.Complete:
                Finish();
                break;
        }
    }

    private void SampleBodies()
    {
        bool swapped = _fact.Outcome == BattlePositionSwapOutcome.Swapped;
        float hidden = swapped ? _elapsed < ArrivalAt
            ? Progress(DepartureAt, HiddenAt) : 1 - Progress(ArrivalAt, VisibleAt) : 0;
        SampleBody(_source, hidden, casting: _elapsed < HiddenAt);
        SampleBody(_target, hidden, casting: false);
    }

    private void SampleBody(TokenVisual visual, float hidden, bool casting)
    {
        visual.Pose.Restore();
        if (casting && _castFrames != null && _fact.SourceBefore.IsAlive)
        {
            _stage.SetPresentationAttackFacing(visual.Token, _fact.SourceBefore, _castFacing);
            BattleUnitAttackPose pose = _elapsed < 0.10 ? BattleUnitAttackPose.Guard
                : _elapsed < 0.22 ? BattleUnitAttackPose.Raise
                : _elapsed < DepartureAt ? BattleUnitAttackPose.Backswing
                : _elapsed < 0.38 ? BattleUnitAttackPose.Swing
                : BattleUnitAttackPose.Contact;
            _stage.SetPresentationAttackFrame(visual.Token, _castFrames, pose, visual.Pose.Scale);
        }
        if (visual.Dissolve != null)
        {
            visual.Dissolve.SetShaderParameter("dissolve_amount", hidden);
            visual.Dissolve.SetShaderParameter("radiance", _fact.Outcome == BattlePositionSwapOutcome.Swapped
                ? MathF.Sin(Progress(0, VisibleAt) * MathF.PI) : 0.12f * MathF.Sin(Progress(0, HiddenAt) * MathF.PI));
        }
        visual.SetOverlayAlpha(1 - hidden);
    }

    private void RestorePoses()
    {
        _source.Pose.Restore();
        _target.Pose.Restore();
    }

    private void CapturePoses()
    {
        _source.Pose.Capture();
        _target.Pose.Capture();
    }

    private void ProjectAfterBoth()
    {
        ProjectAfter(_source.Token, _fact.SourceAfter);
        ProjectAfter(_target.Token, _fact.TargetAfter);
    }

    private void ProjectAfter(Node2D token, BattleActionUnitSnapshot snapshot)
    {
        _stage.SetPresentationPose(token, snapshot);
        _stage.SetPresentationHealth(token, snapshot);
        if (GodotObject.IsInstanceValid(token)) token.Visible = snapshot.IsAlive;
    }

    private void AttachDissolve(TokenVisual visual, Color edge)
    {
        if (!GodotObject.IsInstanceValid(visual.Pose.Body)) return;
        _lease ??= new NativeLeaseScope(nameof(BattlePositionSwapPresentationPlayer), LifetimeDomain.SceneTree);
        visual.Dissolve = _lease.Own(new ShaderMaterial
        {
            Shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(
                "res://assets/shaders/battle_teleport_dissolve.gdshader"),
        }, "position swap character dissolve");
        visual.Dissolve.SetShaderParameter("edge_color", edge);
        visual.Pose.Body.Material = visual.Dissolve;
    }

    private void AddEndpoint(BattleActionUnitSnapshot unit, TokenVisual visual, bool sourceEnd, bool arrival)
    {
        float size = _stage.PresentationTileWidth * Math.Max(1, Math.Max(unit.Footprint.X, unit.Footprint.Y));
        float height = visual.Pose.Body == null ? size * 1.6f
            : Math.Max(size, visual.Pose.Body.GetRect().Size.Y * Math.Abs(visual.Pose.Scale.Y));
        for (int layer = 0; layer < 2; layer++)
        {
            var effect = _resources.Add(new BattlePositionSwapEffect
            {
                Name = $"PositionSwap{(arrival ? "Arrival" : "Departure")}{(sourceEnd ? "Source" : "Target")}{layer}",
                Position = _stage.PresentationPosition(unit) + _stage.PresentationGroundBias,
                ZIndex = visual.Token.ZIndex + (layer == 0 ? -1 : 1),
            });
            effect.Configure(size, height, arrival, layer == 1, sourceEnd,
                _fact.Outcome != BattlePositionSwapOutcome.Swapped);
            _effects.Add(effect);
        }
    }

    private float Progress(double from, double to) =>
        (float)Math.Clamp((_elapsed - from) / (to - from), 0, 1);

    private void PlaySound(string name, double at, float volume)
    {
        if (_options?.Muted == true || DisplayServer.GetName() == "headless" || _elapsed - at > 0.09) return;
        var audio = _resources.Add(new AudioStreamPlayer
        {
            Name = "PositionSwapAudio", VolumeDb = volume,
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
        ProjectAfterBoth();
    }

    private void Cleanup()
    {
        if (_cleaned) return;
        _cleaned = true;
        _source?.Restore();
        _target?.Restore();
        _resources?.Dispose();
        _effects.Clear();
        if (_source != null) _source.Dissolve = null;
        if (_target != null) _target.Dissolve = null;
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
