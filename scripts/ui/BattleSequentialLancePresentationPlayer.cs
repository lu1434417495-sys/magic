using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleSequentialLancePresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class ContactVisual
    {
        internal BattleSequentialLanceContact Fact;
        internal Node2D Token;
        internal BattlePresentationBodyPose Pose;
        internal Color Modulate;
        internal Vector2 Point;
        internal double At;
        internal BattleDamageCaption Caption;
        internal BattleSequentialLanceEffect Impact;
    }

    private readonly IBattlePresentationStage _stage;
    private readonly BattleSequentialLancePresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, (Node2D Token, BattlePresentationBodyPose Pose, Color Modulate)> _visuals = new();
    private readonly List<ContactVisual> _contacts = new();
    private readonly Node2D _source;
    private readonly BattlePresentationBodyPose _sourcePose;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleSequentialLanceEffect _lance;
    private readonly Vector2[] _path;
    private readonly float[] _contactProgress;
    private readonly Vector2 _direction;
    private readonly double _releaseAt, _terminalAt, _endAt, _flightSeconds;
    private double _elapsed, _lastContactAt = -1;
    private bool _released, _disposed, _prelude, _terminalCuePlayed;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied => AppliedContactCount > 0;
    public BattleActionPresentationStage Stage { get; private set; }
    internal int AppliedContactCount { get; private set; }
    internal double DurationSeconds => _endAt;
    internal Vector2 ReleasePoint => _path.Length == 0 ? Vector2.Zero : _path[0];
    internal Vector2 EndPoint => _path.Length == 0 ? Vector2.Zero : _path[^1];

    internal BattleSequentialLancePresentationPlayer(IBattlePresentationStage stage,
        BattleSequentialLancePresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile;
        _resources = new(stage, profile, options, "SequentialLance");
        _shake = new(stage);
        _participants = new(stage, fact.Participants);

        if (fact.Participants != null)
            foreach (var unit in fact.Participants.UnitsBefore) Register(unit);
        Register(fact.SourceBefore);
        foreach (var contact in fact.Contacts) Register(contact.TargetBefore);
        if (!_visuals.TryGetValue(fact.SourceBefore.UnitId, out var source)) return;
        _source = source.Token;

        Vector2 terminalGround = stage.PresentationGroundPosition(fact.TerminalCoord, fact.TerminalHeight);
        Vector2I facingVector = fact.Contacts.Count > 0
            ? fact.Contacts[0].TargetBefore.Anchor - fact.SourceBefore.Anchor
            : new Vector2I(Math.Sign(fact.TerminalCoord.X - fact.SourceBefore.Anchor.X),
                Math.Sign(fact.TerminalCoord.Y - fact.SourceBefore.Anchor.Y));
        BattleFacing facing = facingVector != Vector2I.Zero
            ? BattleFacingRules.FaceVector(facingVector, fact.SourceBefore.Facing) : fact.SourceBefore.Facing;
        stage.SetPresentationAttackFacing(_source, fact.SourceBefore, facing);
        _sourcePose = new(_source, stage.PresentationGroundBias);
        _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, facing);
        Vector2 sourceCenter = _source.Position + stage.PresentationBodyCenter(_source);
        if (_frames != null)
        {
            // Freeze the authored Contact-frame focus before calculating travel clocks.
            // Later sampling may change the visible pose, but never the committed route.
            stage.SetPresentationAttackFrame(_source, _frames, BattleUnitAttackPose.Contact, _sourcePose.Scale);
            sourceCenter = CastPoint();
            _sourcePose.Restore();
        }

        Vector2 heightOffset = sourceCenter - stage.PresentationGroundPosition(fact.SourceBefore.Anchor, fact.SourceBefore.Height);
        var points = new List<Vector2> { sourceCenter };
        foreach (var contact in fact.Contacts)
        {
            Vector2 point = ContactPoint(contact);
            points.Add(point);
            var target = _visuals.TryGetValue(contact.TargetBefore.UnitId, out var visual) ? visual : default;
            _contacts.Add(new ContactVisual
            {
                Fact = contact,
                Token = target.Token,
                Pose = target.Pose,
                Modulate = target.Token?.Modulate ?? Colors.White,
                Point = point,
            });
        }
        bool usesTerminal = fact.Stop is BattleSequentialLanceStop.Obstruction
            or BattleSequentialLanceStop.RangeEnd or BattleSequentialLanceStop.NonHostile;
        Vector2 terminal = terminalGround + heightOffset;
        if (usesTerminal && points[^1].DistanceSquaredTo(terminal) > 1f) points.Add(terminal);
        _path = points.ToArray();
        _direction = (_path[^1] - _path[0]).LengthSquared() > 0.001f
            ? (_path[^1] - _path[0]).Normalized() : Vector2.Right;

        _releaseAt = profile.ChargeSeconds;
        _contactProgress = new float[_contacts.Count];
        float totalDistance = 0;
        var cumulative = new float[_path.Length];
        for (int i = 1; i < _path.Length; i++)
        {
            totalDistance += _path[i - 1].DistanceTo(_path[i]);
            cumulative[i] = totalDistance;
        }
        for (int i = 0; i < _contacts.Count; i++)
            _contactProgress[i] = totalDistance < 0.001f ? 1 : cumulative[i + 1] / totalDistance;
        double travel = fact.Contacts.Count == 0 ? 0.16
            : Math.Clamp(totalDistance / stage.PresentationTileWidth * 0.052, 0.16, 0.72) * profile.FlightTimeScale;
        _flightSeconds = travel;
        _terminalAt = _releaseAt + travel + _contacts.Count * profile.ImpactHoldSeconds;
        _endAt = _terminalAt + (fact.Contacts.Count == 0 ? 0.18 : profile.RecoverySeconds);
        for (int i = 0; i < _contacts.Count; i++)
            _contacts[i].At = _releaseAt + travel * _contactProgress[i] + i * profile.ImpactHoldSeconds;

        int depth = Math.Max(_source.ZIndex, stage.PresentationDepth(fact.TerminalCoord));
        foreach (var contact in _contacts) if (contact.Token != null) depth = Math.Max(depth, contact.Token.ZIndex);
        _lance = _resources.Add(new BattleSequentialLanceEffect
        {
            Name = "SequentialForceLance",
            ZAsRelative = false,
            ZIndex = depth + 2,
        });
        ConfigureLance();
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -12, 1.08f);
        UpdatePose();
        _lance.Position = CastPoint() - ReleasePoint;
        _lance.Seek(BattleSequentialLanceEffect.Phase.Charge, 0);
    }

    private void Register(BattleActionUnitSnapshot unit)
    {
        if (unit == null || _visuals.ContainsKey(unit.UnitId)) return;
        var initial = _fact.Participants?.UnitsBefore.FirstOrDefault(candidate => candidate.UnitId == unit.UnitId) ?? unit;
        Node2D token = _stage.PreparePresentationToken(initial);
        if (token != null) _visuals[unit.UnitId] = (token,
            new BattlePresentationBodyPose(token, _stage.PresentationGroundBias), token.Modulate);
    }

    private Vector2 ContactPoint(BattleSequentialLanceContact contact)
    {
        if (contact.BlockedCoord is { } blocked && contact.Outcome == BattleSequentialLanceOutcome.Blocked)
            return _stage.PresentationGroundPosition(blocked, contact.BlockedHeight) + _stage.PresentationGroundBias
                - new Vector2(0, _stage.PresentationTileWidth * 0.28f);
        if (_visuals.TryGetValue(contact.TargetBefore.UnitId, out var visual))
            return _stage.PresentationPosition(contact.TargetBefore) + _stage.PresentationBodyCenter(visual.Token);
        return _stage.PresentationPosition(contact.TargetBefore) + _stage.PresentationGroundBias
            - new Vector2(0, _stage.PresentationTileWidth * 0.32f);
    }

    private Vector2 CastPoint() => _stage.PresentationCastPoint(_source)
        ?? _source.Position + _stage.PresentationBodyCenter(_source);

    private void ConfigureLance()
    {
        _lance.ConfigureRoute(_path, _stage.PresentationTileWidth * _profile.EffectScale,
            _profile.EffectTint, _fact.Stop);
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, 0.04);
        UpdatePose();
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            _lance.Position = Vector2.Zero;
            if (!_prelude)
            {
                _prelude = true;
                _participants.Apply(BattlePresentationCheckpointKind.Prelude,
                    preservePose: _fact.SourceBefore.UnitId);
            }
            _resources.Play(_fact.Contacts.Count == 0 ? BattleAnimationSound.Fizzle
                : BattleAnimationSound.Flight, -10, 1.04f);
        }
        while (AppliedContactCount < _contacts.Count && _elapsed >= _contacts[AppliedContactCount].At)
            ApplyContact(AppliedContactCount++);

        if (!_terminalCuePlayed && _elapsed >= _terminalAt)
        {
            _terminalCuePlayed = true;
            if (_fact.Stop == BattleSequentialLanceStop.Obstruction
                && (_fact.Contacts.Count == 0 || _fact.Contacts[^1].Outcome != BattleSequentialLanceOutcome.Blocked))
                _resources.Play(BattleAnimationSound.Blocked, -16);
            else if (_fact.Stop is BattleSequentialLanceStop.RangeEnd or BattleSequentialLanceStop.NonHostile)
                _resources.Play(BattleAnimationSound.Fizzle, -20);
        }

        if (!_released)
        {
            // Follow the authored wand focus while forming, then freeze the route
            // at the Contact pose. This offset never changes a contact clock.
            _lance.Position = CastPoint() - ReleasePoint;
            _lance.Seek(BattleSequentialLanceEffect.Phase.Charge, Progress(0, _releaseAt));
        }
        else if (_fact.Contacts.Count == 0)
            _lance.Seek(BattleSequentialLanceEffect.Phase.Fizzle, Progress(_releaseAt, _endAt));
        else if (_elapsed < _terminalAt)
            _lance.Seek(BattleSequentialLanceEffect.Phase.Flight, FlightProgress());
        else
            _lance.Seek(BattleSequentialLanceEffect.Phase.Terminal, Progress(_terminalAt, _endAt));

        foreach (var contact in _contacts)
        {
            if (contact.At > _elapsed) break;
            float progress = Progress(contact.At, _endAt);
            contact.Caption?.Seek(progress);
            contact.Impact?.Seek(BattleSequentialLanceEffect.Phase.Contact,
                Progress(contact.At, contact.At + 0.36));
            if (!GodotObject.IsInstanceValid(contact.Token)) continue;
            contact.Pose?.Restore();
            if (contact.Fact.Outcome == BattleSequentialLanceOutcome.Hit)
            {
                float recoil = MathF.Sin(Progress(contact.At, contact.At + 0.24) * MathF.PI);
                if (contact.Fact.Damage > 0)
                    contact.Pose.LeanAroundFeet(_direction, recoil * (contact.Fact.Critical ? 0.075f : 0.047f), 0,
                        _stage.PresentationTileWidth, _stage.PresentationBodyCenter(contact.Token));
                if (contact.Fact.Damage > 0 || contact.Fact.ShieldAbsorbed > 0)
                    BattlePresentationHitFeedback.Flash(contact.Pose, new Color(1.18f, 1.28f, 1.5f), recoil * 0.48f);
                if (contact.Fact.TargetAtImpact != null && !contact.Fact.TargetAtImpact.IsAlive)
                {
                    contact.Token.Visible = true;
                    BattlePresentationHitFeedback.Fade(contact.Token, contact.Modulate, progress);
                }
            }
        }

        Stage = !_released ? BattleActionPresentationStage.Anticipation
            : _elapsed < _terminalAt ? (_lastContactAt >= 0 && _elapsed - _lastContactAt < 0.09
                ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Strike)
            : BattleActionPresentationStage.Recovery;
        _shake.Update(_elapsed);
        _resources.ReapAudio();
        if (_elapsed >= _endAt) Dispose();
    }

    private void ApplyContact(int index)
    {
        ContactVisual contact = _contacts[index];
        _participants.Apply(BattlePresentationCheckpointKind.BeforeContact, index,
            preservePose: _fact.SourceBefore.UnitId);
        if (contact.Token != null && contact.Fact.TargetAtImpact != null)
            _stage.SetPresentationHealth(contact.Token, contact.Fact.TargetAtImpact);
        _participants.Apply(BattlePresentationCheckpointKind.Contact, index,
            preservePose: _fact.SourceBefore.UnitId, fadingTarget: contact.Fact.TargetBefore.UnitId);
        contact.Pose?.Capture();

        if (contact.Fact.BarrierContact != null)
        {
            Vector2 barrierPoint = contact.Fact.BlockedCoord is { } blocked
                ? _stage.PresentationGroundPosition(blocked, contact.Fact.BlockedHeight) + _stage.PresentationGroundBias
                    - new Vector2(0, _stage.PresentationTileWidth * 0.28f)
                : contact.Point;
            _stage.PresentBarrierContact(contact.Fact.BarrierContact, barrierPoint);
        }

        bool shield = contact.Fact.ShieldAbsorbed > 0 || contact.Fact.Outcome == BattleSequentialLanceOutcome.Blocked;
        contact.Impact = _resources.Add(new BattleSequentialLanceEffect
        {
            Name = $"SequentialLanceContact{index}",
            ZAsRelative = false,
            ZIndex = (contact.Token?.ZIndex ?? _lance.ZIndex) + 2,
        });
        contact.Impact.ConfigureContact(contact.Point, _direction,
            _stage.PresentationTileWidth * _profile.EffectScale, _profile.EffectTint,
            contact.Fact.Outcome, shield, contact.Fact.Critical);
        contact.Impact.Seek(BattleSequentialLanceEffect.Phase.Contact, 0);

        string text = contact.Fact.Outcome == BattleSequentialLanceOutcome.Miss ? "未命中"
            : contact.Fact.Outcome == BattleSequentialLanceOutcome.Blocked ? "阻挡"
            : contact.Fact.Outcome == BattleSequentialLanceOutcome.Fizzle ? "消散"
            : contact.Fact.Immune ? "免疫"
            : contact.Fact.Damage > 0 ? $"−{contact.Fact.Damage}"
            : contact.Fact.ShieldAbsorbed > 0 ? $"护盾 −{contact.Fact.ShieldAbsorbed}" : "抵消";
        var details = new List<string>();
        if (contact.Fact.Critical && contact.Fact.Outcome == BattleSequentialLanceOutcome.Hit) details.Add("暴击");
        if (contact.Fact.Damage > 0 && contact.Fact.ShieldAbsorbed > 0)
            details.Add($"护盾 −{contact.Fact.ShieldAbsorbed}");
        Vector2 captionAt = contact.Token != null && contact.Fact.Outcome != BattleSequentialLanceOutcome.Blocked
            ? _stage.PresentationCaptionAnchor(contact.Token) : contact.Point;
        contact.Caption = _resources.Add(BattleDamageCaption.Create($"SequentialLanceResult{index}",
            text, captionAt, string.Join("  ", details), contact.Fact.DamagePresentation));

        BattleAnimationSound sound = contact.Fact.Outcome == BattleSequentialLanceOutcome.Blocked || shield
            ? BattleAnimationSound.Blocked
            : contact.Fact.Outcome == BattleSequentialLanceOutcome.Hit ? BattleAnimationSound.Impact
            : BattleAnimationSound.Fizzle;
        _resources.Play(sound, -13, 1.08f + index * 0.035f);
        if (contact.Fact.Damage > 0)
            _shake.Start(_elapsed, _stage.PresentationTileWidth
                * (contact.Fact.Critical ? 0.015f : 0.006f) * _profile.ShakeScale,
                BattlePresentationShake.ChainImpact);
        _lastContactAt = _elapsed;
        _participants.Apply(BattlePresentationCheckpointKind.Landing, index,
            preservePose: _fact.SourceBefore.UnitId, fadingTarget: contact.Fact.TargetBefore.UnitId);
        UpdatePose();
    }

    private void UpdatePose()
    {
        _sourcePose?.Restore();
        if (_frames == null || !GodotObject.IsInstanceValid(_source)) return;
        BattleUnitAttackPose pose;
        if (_elapsed < _releaseAt)
        {
            float charge = Progress(0, _releaseAt);
            pose = charge < 0.2f ? BattleUnitAttackPose.Raise
                : charge < 0.66f ? BattleUnitAttackPose.Backswing : BattleUnitAttackPose.Swing;
        }
        else
        {
            double releaseTime = _elapsed - _releaseAt;
            double recoveryTime = _elapsed - _terminalAt;
            pose = releaseTime < 0.1 ? BattleUnitAttackPose.Contact
                : _elapsed < _terminalAt ? BattleUnitAttackPose.FollowThrough
                : recoveryTime < 0.14 ? BattleUnitAttackPose.Retract
                : recoveryTime < 0.3 ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
        }
        _stage.SetPresentationAttackFrame(_source, _frames, pose, _sourcePose.Scale);
        float glow = _elapsed < _releaseAt ? Progress(0, _releaseAt) * 0.42f
            : Math.Max(0, 1 - (float)(_elapsed - _releaseAt) / 0.28f) * 0.5f;
        BattlePresentationHitFeedback.Flash(_sourcePose, new Color(1.18f, 1.2f, 1.78f), glow);
    }

    private float Progress(double start, double end) => (float)Math.Clamp(
        (_elapsed - start) / Math.Max(0.001, end - start), 0, 1);

    private float FlightProgress()
    {
        double flightElapsed = _elapsed - _releaseAt;
        foreach (var contact in _contacts)
            flightElapsed -= Math.Clamp(_elapsed - contact.At, 0, _profile.ImpactHoldSeconds);
        return (float)Math.Clamp(flightElapsed / Math.Max(0.001, _flightSeconds), 0, 1);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        _shake.Dispose();
        foreach (var visual in _visuals.Values)
        {
            visual.Pose?.Restore();
            if (GodotObject.IsInstanceValid(visual.Token)) visual.Token.Modulate = visual.Modulate;
        }
        _resources.Dispose();
        _participants.Apply(BattlePresentationCheckpointKind.Terminal);
        foreach (var unit in _fact.UnitsAfter)
            if (_visuals.TryGetValue(unit.UnitId, out var visual) && GodotObject.IsInstanceValid(visual.Token))
            {
                _stage.SetPresentationPose(visual.Token, unit);
                _stage.SetPresentationHealth(visual.Token, unit);
                visual.Token.Visible = unit.IsAlive;
            }
    }
}
