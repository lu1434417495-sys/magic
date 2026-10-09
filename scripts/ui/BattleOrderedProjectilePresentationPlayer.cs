using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleOrderedProjectilePresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class Visual
    {
        internal Node2D Token;
        internal BattlePresentationBodyPose Pose;
        internal Color Color;
        internal double HitAt = -1;
        internal bool Damaged, Dead;
    }
    private sealed record Caption(BattleDamageCaption Node, double At, StringName TargetId);
    private readonly IBattlePresentationStage _stage;
    private readonly BattleOrderedProjectilePresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, Visual> _visuals = new();
    private readonly List<Caption> _captions = new();
    private readonly List<BattleOrderedProjectileEffect> _effects = new();
    private readonly List<double> _starts = new(), _contacts = new(), _ends = new();
    private readonly Visual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleFacing _facing;
    private readonly BattleOrderedProjectileEffect _charge;
    private double _elapsed;
    private int _begun, _ended;
    private bool _disposed, _prelude;
    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied => AppliedSlotCount > 0;
    internal int AppliedSlotCount { get; private set; }
    internal double DurationSeconds { get; }

    internal BattleOrderedProjectilePresentationPlayer(IBattlePresentationStage stage,
        BattleOrderedProjectilePresentation fact, BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile;
        _resources = new(stage, profile, options, "OrderedProjectile"); _shake = new(stage);
        if (fact.Participants != null)
            foreach (var unit in fact.Participants.UnitsBefore) Register(unit);
        Register(fact.SourceBefore);
        foreach (var slot in fact.Slots) Register(slot.TargetBefore);
        _source = _visuals[fact.SourceBefore.UnitId];
        _participants = new(stage, fact.Participants);
        var first = fact.Slots.Count > 0 ? fact.Slots[0].TargetBefore : null;
        _facing = first == null ? fact.SourceBefore.Facing : BattleFacingRules.FaceVector(
            first.Anchor * 2 + first.Footprint - fact.SourceBefore.Anchor * 2 - fact.SourceBefore.Footprint, fact.SourceBefore.Facing);
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, _facing);
        _source.Pose.Capture();
        var frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, _facing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _frames = frames;
        double cursor = profile.ChargeSeconds;
        foreach (var slot in fact.Slots)
        {
            _starts.Add(cursor);
            double distance = slot.TargetBefore == null ? 0 : stage.PresentationPosition(slot.SourceBefore)
                .DistanceTo(stage.PresentationPosition(slot.TargetBefore)) / stage.PresentationTileWidth;
            double travel = slot.Outcome == BattleOrderedProjectileOutcome.Fizzle ? 0.15
                : Math.Clamp(0.18 + distance * 0.035, 0.22, 0.43) * profile.FlightTimeScale;
            _contacts.Add(cursor + travel);
            cursor += travel + 0.11 + profile.ImpactHoldSeconds;
            _ends.Add(cursor);
        }
        DurationSeconds = Math.Max(cursor,
            (fact.Slots.Count == 0 ? profile.ChargeSeconds : _contacts[^1]) + profile.RecoverySeconds);
        _charge = Effect("Charge", _source.Token.ZIndex + 2);
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation;
        PoseCaster(); UpdateCharge(); _resources.Play(BattleAnimationSound.Charge, -15, 1.2f);
    }

    private void Register(BattleActionUnitSnapshot unit)
    {
        if (unit == null || _visuals.ContainsKey(unit.UnitId)) return;
        var token = _stage.PreparePresentationToken(unit);
        if (token != null) _visuals.Add(unit.UnitId, new() { Token = token,
            Pose = new(token, _stage.PresentationGroundBias), Color = token.Modulate });
    }

    public void Advance(double delta)
    {
        if (!IsPlaying) return;
        // Retain every short contact even when rendering stalls.
        _elapsed += Math.Clamp(delta, 0, 0.04);
        if (!_prelude && _elapsed >= _profile.ChargeSeconds)
        {
            _prelude = true; _participants.Apply(BattlePresentationCheckpointKind.Prelude);
            if (_fact.Slots.Count == 0) _resources.Play(BattleAnimationSound.Fizzle, -18);
        }
        if (_ended < AppliedSlotCount && _elapsed >= _ends[_ended])
        {
            ApplyCheckpoint(BattlePresentationCheckpointKind.Landing, _ended);
            _ended++;
        }
        PoseCaster();
        if (_begun < _fact.Slots.Count && _elapsed >= _starts[_begun]) Launch(_begun++);
        if (AppliedSlotCount < _begun && _elapsed >= _contacts[AppliedSlotCount]) Contact(AppliedSlotCount++);
        PoseCaster(); UpdateCharge();
        for (int i = 0; i < _effects.Count; i++)
        {
            var slot = _fact.Slots[i];
            if (_elapsed < _contacts[i])
                _effects[i].Seek(slot.Outcome == BattleOrderedProjectileOutcome.Fizzle
                    ? BattleOrderedProjectileEffect.Phase.Fizzle : BattleOrderedProjectileEffect.Phase.Flight,
                    Progress(_starts[i], _contacts[i]));
            else _effects[i].Seek(slot.Outcome == BattleOrderedProjectileOutcome.Fizzle
                    ? BattleOrderedProjectileEffect.Phase.Fizzle : BattleOrderedProjectileEffect.Phase.Impact,
                    slot.Outcome == BattleOrderedProjectileOutcome.Fizzle ? 1 :
                    (float)Math.Clamp((BattlePresentationHitStop.EffectTime(_elapsed, _contacts[i], _profile.ImpactHoldSeconds)
                        - _contacts[i]) / 0.3, 0, 1));
        }
        foreach (var caption in _captions) caption.Node.Seek(Progress(caption.At, caption.At + _profile.RecoverySeconds));
        foreach (var visual in _visuals.Values)
        {
            if (visual == _source || visual.HitAt < 0) continue;
            visual.Pose.Restore();
            float t = Progress(visual.HitAt, visual.HitAt + 0.28);
            if (visual.Damaged) BattlePresentationHitFeedback.Flash(visual.Pose, new Color(1.65f, 1.45f, 2),
                MathF.Sin(t * MathF.PI) * 0.6f);
            if (visual.Dead) BattlePresentationHitFeedback.Fade(visual.Token, visual.Color, t, true);
        }
        _shake.Update(_elapsed); _resources.ReapAudio();
        Stage = !_prelude ? BattleActionPresentationStage.Anticipation
            : AppliedSlotCount < _begun ? BattleActionPresentationStage.Strike
            : AppliedSlotCount > 0 && _elapsed < _ends[AppliedSlotCount - 1]
                ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        if (_elapsed >= DurationSeconds) Dispose();
    }

    private void Launch(int index)
    {
        ApplyCheckpoint(BattlePresentationCheckpointKind.BeforeContact, index);
        PoseCaster();
        var slot = _fact.Slots[index];
        Vector2 from = CastPoint();
        Vector2 to = slot.TargetBefore == null ? from : _stage.PresentationPosition(slot.TargetBefore)
            + _stage.PresentationBodyCenter(_visuals[slot.TargetBefore.UnitId].Token);
        if (slot.Outcome == BattleOrderedProjectileOutcome.Blocked && slot.BlockedCoord is { } blocked)
            to = _stage.PresentationGroundPosition(blocked, slot.BlockedHeight) + _stage.PresentationGroundBias
                + new Vector2(0, -_stage.PresentationTileWidth * 0.28f);
        int depth = slot.TargetBefore == null ? _source.Token.ZIndex : Math.Max(_source.Token.ZIndex,
            _visuals[slot.TargetBefore.UnitId].Token.ZIndex);
        var effect = Effect($"Slot{index}", depth + 2);
        effect.Configure(from, to, _stage.PresentationTileWidth * _profile.EffectScale,
            _profile.EffectTint, index, shield: slot.ShieldAbsorbed > 0 || slot.Outcome == BattleOrderedProjectileOutcome.Blocked);
        _effects.Add(effect);
        _resources.Play(slot.Outcome == BattleOrderedProjectileOutcome.Fizzle ? BattleAnimationSound.Fizzle
            : BattleAnimationSound.Flight, -16, 1.05f + index * 0.055f);
    }

    private void Contact(int index)
    {
        var slot = _fact.Slots[index];
        if (slot.BarrierContact != null && slot.BlockedCoord is { } blocked)
            _stage.PresentBarrierContact(slot.BarrierContact,
                _stage.PresentationGroundPosition(blocked, slot.BlockedHeight) + _stage.PresentationGroundBias
                    - new Vector2(0, _stage.PresentationTileWidth * .28f));
        ApplyCheckpoint(BattlePresentationCheckpointKind.Contact, index);
        if (slot.TargetAtImpact == null || slot.Outcome == BattleOrderedProjectileOutcome.Fizzle) return;
        var target = _visuals[slot.TargetAtImpact.UnitId];
        _stage.SetPresentationHealth(target.Token, slot.TargetAtImpact);
        target.HitAt = _elapsed; target.Dead = !slot.TargetAtImpact.IsAlive; target.Damaged = slot.Damage > 0;
        _resources.Play(slot.Outcome == BattleOrderedProjectileOutcome.Blocked || slot.ShieldAbsorbed > 0
            ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -19, 1.3f + index * 0.04f);
        if (slot.Damage > 0) _shake.Start(_elapsed, _stage.PresentationTileWidth * 0.012f * _profile.ShakeScale,
            BattlePresentationShake.ChainImpact);
        string text = slot.Outcome == BattleOrderedProjectileOutcome.Blocked ? "阻挡" : slot.Immune ? "免疫"
            : slot.Damage == 0 && slot.ShieldAbsorbed > 0 ? $"护盾 −{slot.ShieldAbsorbed}"
            : slot.Damage == 0 ? "抵消" : $"−{slot.Damage}";
        string detail = slot.Damage > 0 && slot.ShieldAbsorbed > 0 ? $"护盾 −{slot.ShieldAbsorbed}" : "";
        // Retire the previous number on this target so fast repeat hits stay legible.
        foreach (var old in _captions) if (old.TargetId == slot.TargetAtImpact.UnitId) old.Node.Visible = false;
        var caption = _resources.Add(BattleDamageCaption.Create($"OrderedProjectileCaption_{slot.TargetAtImpact.UnitId}", text,
            _stage.PresentationCaptionAnchor(target.Token), detail, slot.DamagePresentation));
        _captions.Add(new(caption, _elapsed, slot.TargetAtImpact.UnitId));
    }

    private void ApplyCheckpoint(BattlePresentationCheckpointKind kind, int index)
    {
        var slot = _fact.Slots[index];
        _source.Pose.Restore();
        _participants.Apply(kind, index, fadingTarget: slot.TargetBefore?.UnitId ?? default);
        foreach (var unit in _fact.Participants?.At(kind, index) ?? Array.Empty<BattleActionUnitSnapshot>())
            if (_visuals.TryGetValue(unit.UnitId, out var visual)) visual.Pose.Capture();
    }

    private void PoseCaster()
    {
        _source.Pose.Restore();
        if (_frames == null || !_source.Token.Visible) return;
        BattleUnitAttackPose pose;
        if (_elapsed < _profile.ChargeSeconds)
        {
            float t = Progress(0, _profile.ChargeSeconds);
            pose = t < 0.16 ? BattleUnitAttackPose.Raise : t < 0.6 ? BattleUnitAttackPose.Backswing : BattleUnitAttackPose.Swing;
        }
        else if (_begun < _fact.Slots.Count || _elapsed < (_starts.Count == 0 ? _profile.ChargeSeconds : _starts[^1]) + 0.09)
            pose = BattleUnitAttackPose.Contact;
        else
        {
            double t = _elapsed - (_starts.Count == 0 ? _profile.ChargeSeconds : _starts[^1]);
            pose = t < 0.17 ? BattleUnitAttackPose.FollowThrough : t < 0.25 ? BattleUnitAttackPose.Retract
                : t < 0.34 ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
        }
        _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
    }

    private Vector2 CastPoint() => _frames != null && _stage.PresentationCastPoint(_source.Token) is { } point
        ? point : _source.Token.Position + _stage.PresentationBodyCenter(_source.Token);

    private void UpdateCharge()
    {
        int remaining = _fact.Slots.Count - _begun;
        _charge.Visible = remaining > 0 || _elapsed < _profile.ChargeSeconds + 0.16;
        _charge.Configure(CastPoint(), CastPoint(), _stage.PresentationTileWidth * _profile.EffectScale,
            _profile.EffectTint, count: Math.Max(1, remaining));
        bool charging = remaining > 0 || _elapsed < _profile.ChargeSeconds;
        _charge.Seek(charging ? BattleOrderedProjectileEffect.Phase.Charge : BattleOrderedProjectileEffect.Phase.Fizzle,
            charging ? Progress(0, _profile.ChargeSeconds) : Progress(_profile.ChargeSeconds, _profile.ChargeSeconds + 0.16));
    }

    private BattleOrderedProjectileEffect Effect(string suffix, int depth) => _resources.Add(
        new BattleOrderedProjectileEffect { Name = "OrderedProjectile" + suffix, ZIndex = depth });
    private float Progress(double from, double to) => (float)Math.Clamp((_elapsed - from) / Math.Max(0.001, to - from), 0, 1);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        foreach (var visual in _visuals.Values) { visual.Pose.Restore(); visual.Token.Modulate = visual.Color; }
        _resources.Dispose(); _shake.Dispose();
        foreach (var unit in _fact.UnitsAfter)
            if (_visuals.TryGetValue(unit.UnitId, out var visual))
            {
                _stage.SetPresentationPose(visual.Token, unit); _stage.SetPresentationHealth(visual.Token, unit);
                visual.Token.Visible = unit.IsAlive;
            }
        _participants.Apply(BattlePresentationCheckpointKind.Terminal);
    }
}
