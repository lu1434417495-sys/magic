using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Consumes the existing ground-impact facts; three decorative rings still have one contact.
internal sealed class BattleRadialWavePresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class UnitVisual
    {
        internal Node2D Token;
        internal BattlePresentationBodyPose Pose;
        internal Color Color;
        internal BattleActionUnitSnapshot Before, Impact, After;
        internal BattleGroundImpactTarget Result;
        internal BattleDamageCaption Caption;
    }
    private readonly IBattlePresentationStage _stage;
    private readonly BattleGroundImpactPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, UnitVisual> _units = new();
    private readonly List<BattleRadialWaveEffect> _ground = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleRadialApparitionEffect _apparition;
    private readonly double _releaseAt, _contactAt, _endAt;
    private double _elapsed;
    private bool _released, _disposed;
    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesCastPoses => _frames != null;
    internal BattleFacing CastFacing => _fact.SourceBefore.Facing;
    internal int AppliedUnitCount { get; private set; }
    internal float ApparitionBottomOffset => _apparition?.BottomOffset ?? 0;
    internal int GroundEffectCount => _ground.Count;
    internal Rect2 ApparitionBounds => new(_source.Token.Position + new Vector2(-_stage.PresentationTileWidth * .75f,
        ApparitionBottomOffset - _stage.PresentationTileWidth * (1.25f * _profile.EffectScale + .6f)),
        new Vector2(_stage.PresentationTileWidth * 1.5f, _stage.PresentationTileWidth * (1.25f * _profile.EffectScale + .6f)));

    internal BattleRadialWavePresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.RadialWave || profile.Template != BattleAnimationTemplateKind.RadialWave)
            throw new ArgumentException("Radial wave requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "RadialWave"); _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source)) return;
        foreach (var after in fact.UnitsAfter) if (_units.TryGetValue(after.UnitId, out var unit)) unit.After = after;
        foreach (var impact in fact.UnitsAtImpact ?? fact.UnitsAfter) if (_units.TryGetValue(impact.UnitId, out var unit)) unit.Impact = impact;
        foreach (var result in fact.Targets) if (_units.TryGetValue(result.TargetBefore.UnitId, out var unit)) unit.Result = result;
        _source.After = fact.SourceAfter;
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, CastFacing);
        _source.Pose.Capture();
        var frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _frames = frames;
        _releaseAt = profile.ChargeSeconds;
        _contactAt = _releaseAt + .14 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds : _releaseAt + .25;
        float width = stage.PresentationTileWidth;
        float reach = width * .5f;
        foreach (var cell in fact.RawCells)
        {
            Vector2 delta = stage.PresentationGroundPosition(cell.Coord, cell.Height)
                - stage.PresentationGroundPosition(fact.TargetCoord, cell.Height);
            reach = Math.Max(reach, new Vector2(delta.X, delta.Y * 2).Length() + width * .5f);
        }
        if (fact.Released)
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                var ground = _resources.Add(new BattleRadialWaveEffect { Name = $"RadialWaveCell{_ground.Count}",
                    Position = position, ZIndex = stage.PresentationDepth(cell.Coord) + 1 });
                ground.Configure(width, stage.PresentationGroundPosition(fact.TargetCoord, cell.Height) - position,
                    reach, profile.EffectTint, cell.Coord == fact.TargetCoord);
                _ground.Add(ground);
            }
        // Anchor to the stationary caster, never to a target or facing vector. The
        // complete apparition, including its lowest veil, stays above the hat.
        float bottom = stage.PresentationCaptionAnchor(_source.Token).Y - _source.Token.Position.Y - width * .16f;
        _apparition = _resources.Add(new BattleRadialApparitionEffect { Name = "RadialWaveApparition",
            Position = _source.Token.Position, ZIndex = _source.Token.ZIndex + 2 });
        _apparition.Configure(EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(profile.Assets.Atlas),
            width, bottom, profile.EffectScale, profile.EffectTint);
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -2);
        UpdateVisuals();
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        var token = _stage.PreparePresentationToken(snapshot);
        if (token != null) _units.Add(snapshot.UnitId, new() { Token = token, Before = snapshot, Impact = snapshot,
            After = snapshot, Pose = new(token, _stage.PresentationGroundBias), Color = token.Modulate });
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, 0);
        }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdateVisuals();
        float p = Progress(_contactAt, _endAt);
        foreach (var unit in _units.Values)
        {
            if (!ImpactApplied || unit == _source || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Pose.Restore(); unit.Caption?.Seek(p);
            if (unit.Result?.Damage > 0 || unit.Result?.ShieldAbsorbed > 0)
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(1.1f, 1.35f, 1.65f), MathF.Exp(-p * 12) * .65f);
            if (!unit.Impact.IsAlive)
            { unit.Token.Visible = true; BattlePresentationHitFeedback.Fade(unit.Token, unit.Color, Math.Clamp(p * 1.5f, 0, 1)); }
        }
        foreach (var caption in _barrierCaptions) caption.Seek(p);
        _shake.Update(_elapsed); _resources.ReapAudio();
        Stage = _elapsed < _releaseAt ? BattleActionPresentationStage.Anticipation : _elapsed < _contactAt
            ? BattleActionPresentationStage.Strike : _elapsed < _contactAt + _profile.ImpactHoldSeconds
            ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        if (_elapsed >= _endAt) Dispose();
    }

    private void UpdateVisuals()
    {
        _source.Pose.Restore();
        double t = _elapsed - _contactAt;
        var pose = _elapsed < _releaseAt * .45 ? BattleUnitAttackPose.Raise : _elapsed < _releaseAt ? BattleUnitAttackPose.Backswing
            : t < 0 ? BattleUnitAttackPose.Swing : t < .18 ? BattleUnitAttackPose.Contact : t < .34 ? BattleUnitAttackPose.FollowThrough
            : t < .5 ? BattleUnitAttackPose.Retract : t < .65 ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null) _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        float fade = _fact.Released ? Progress(_contactAt + .28, _endAt) : Progress(_releaseAt, _endAt);
        float gather = Progress(0, _releaseAt);
        float wave = Progress(_releaseAt, _contactAt);
        _apparition.Seek((float)_elapsed, gather, _released && _fact.Released, wave, fade);
        foreach (var ground in _ground) ground.Seek((float)_elapsed, gather, _released, wave, fade);
    }

    private void ApplyImpact()
    {
        foreach (var contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact);
        ImpactApplied = true;
        foreach (var unit in _units.Values)
        {
            unit.Pose.Restore();
            _stage.SetPresentationPose(unit.Token, unit.Impact); _stage.SetPresentationHealth(unit.Token, unit.Impact);
            unit.Token.Visible = unit.Impact.IsAlive || unit.Before.IsAlive;
            unit.Pose.Capture(); AppliedUnitCount++;
            if (unit.Result is not { } hit) continue;
            string label = hit.Damage > 0 ? $"−{hit.Damage}" : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}" : hit.Immune ? "免疫" : "抵消";
            var details = new List<string>();
            if (hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
            if (hit.AppliedStatusIds.Contains((StringName)"frightened") && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(s => s.StatusId == "frightened") == true) details.Add("恐惧");
            else if (hit.DamageSaveSucceeded) details.Add("豁免成功");
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"RadialWaveResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details), hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing); _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts)
            _barrierCaptions.Add(_resources.Add(BattleDamageCaption.Create($"RadialWaveBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height) - new Vector2(0, _stage.PresentationTileWidth * .16f))));
        _resources.Play(_fact.AllowedCells.Count == 0 ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -3);
        _shake.Start(_elapsed, _stage.PresentationTileWidth * .015f * _profile.ShakeScale,
            new BattlePresentationShake.Wave(.08, 175, 141, .5f, 1.2f, .4f));
    }

    private float Progress(double start, double end) => (float)Math.Clamp((_elapsed - start) / Math.Max(.001, end - start), 0, 1);
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _shake.Dispose(); _resources.Dispose();
        foreach (var unit in _units.Values)
        {
            if (!GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Pose.Restore(); unit.Token.Modulate = unit.Color;
            _stage.SetPresentationPose(unit.Token, unit.After); _stage.SetPresentationHealth(unit.Token, unit.After);
            unit.Token.Visible = unit.After.IsAlive;
        }
    }
}
