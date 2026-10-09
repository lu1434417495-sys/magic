using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleFrostCollapsePresentationPlayer : IBattleActionPresentationPlayer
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
    private readonly List<BattleFrostCollapseEffect> _effects = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleFrostCollapseEffect _focus;
    private readonly double _gatherAt, _contactAt, _endAt;
    private double _elapsed;
    private bool _gathered, _disposed;
    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    internal double DurationSeconds => _endAt;
    internal double ContactTime => _contactAt;
    internal bool UsesCastPoses => _frames != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }

    internal BattleFrostCollapsePresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile;
        profile.Validate();
        if (fact.Style != BattleGroundPresentationStyle.FrostCollapse || profile.Template != BattleAnimationTemplateKind.FrostCollapse)
            throw new ArgumentException("Frost collapse requires matching typed facts and profile.");
        _resources = new(stage, profile, options, "FrostCollapse"); _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (var before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source)) return;
        foreach (var after in fact.UnitsAfter) if (_units.TryGetValue(after.UnitId, out var unit)) unit.After = after;
        foreach (var impact in fact.UnitsAtImpact ?? fact.UnitsAfter) if (_units.TryGetValue(impact.UnitId, out var unit)) unit.Impact = impact;
        foreach (var result in fact.Targets) if (_units.TryGetValue(result.TargetBefore.UnitId, out var unit)) unit.Result = result;
        _source.After = fact.SourceAfter;
        var direction = fact.TargetCoord * 2 - (fact.SourceBefore.Anchor * 2 + fact.SourceBefore.Footprint - Vector2I.One);
        CastFacing = BattleFacingRules.FaceVector(direction, fact.SourceBefore.Facing);
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, CastFacing);
        _source.Pose.Capture();
        var frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, CastFacing);
        if (frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true) _frames = frames;
        _gatherAt = profile.ChargeSeconds;
        _contactAt = _gatherAt + .58 * profile.FlightTimeScale;
        _endAt = fact.Released ? _contactAt + profile.ImpactHoldSeconds + profile.RecoverySeconds : _gatherAt + .25;
        if (fact.Released)
        {
            foreach (var cell in fact.AllowedCells)
                AddEffect(BattleFrostEffectKind.Ground, stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 1, cell.Coord.X * 73 + cell.Coord.Y * 131);
            if (fact.AllowedCells.Any(c => c.Coord == fact.TargetCoord))
                AddEffect(BattleFrostEffectKind.Core, stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight),
                    stage.PresentationDepth(fact.TargetCoord) + 2, 701);
        }
        _focus = AddEffect(BattleFrostEffectKind.Focus, stage.PresentationCastPoint(_source.Token)
            ?? _source.Token.Position + stage.PresentationBodyCenter(_source.Token), _source.Token.ZIndex + 1, 917);
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -3);
        UpdatePose(); UpdateEffects();
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        var token = _stage.PreparePresentationToken(snapshot);
        if (token != null) _units.Add(snapshot.UnitId, new() { Token = token, Before = snapshot, Impact = snapshot,
            After = snapshot, Pose = new(token, _stage.PresentationGroundBias), Color = token.Modulate });
    }
    private BattleFrostCollapseEffect AddEffect(BattleFrostEffectKind kind, Vector2 position, int depth, int seed)
    {
        var effect = _resources.Add(new BattleFrostCollapseEffect { Name = $"FrostCollapse{kind}{_effects.Count}", Position = position, ZIndex = depth });
        effect.Configure(kind, _stage.PresentationTileWidth * _profile.EffectScale, _profile.EffectTint, seed, _fact.SkillLevel);
        _effects.Add(effect); return effect;
    }
    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04);
        if (!_gathered && _elapsed >= _gatherAt)
        { _gathered = true; _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, -3); }
        if (_fact.Released && !ImpactApplied && _elapsed >= _contactAt) ApplyImpact();
        UpdatePose(); UpdateEffects();
        foreach (var unit in _units.Values)
        {
            if (!ImpactApplied || unit == _source || !GodotObject.IsInstanceValid(unit.Token)) continue;
            float p = Progress(_contactAt, _endAt);
            unit.Pose.Restore(); unit.Caption?.Seek(p);
            if (unit.Result?.Damage > 0 || unit.Result?.ShieldAbsorbed > 0)
                BattlePresentationHitFeedback.Flash(unit.Pose, new Color(1.1f, 1.6f, 1.85f), MathF.Exp(-p * 9) * .8f);
            if (!unit.Impact.IsAlive) { unit.Token.Visible = true; BattlePresentationHitFeedback.Fade(unit.Token, unit.Color, Math.Clamp(p * 1.5f, 0, 1)); }
        }
        _shake.Update(_elapsed); _resources.ReapAudio();
        Stage = _elapsed < _gatherAt ? BattleActionPresentationStage.Anticipation : _elapsed < _contactAt
            ? BattleActionPresentationStage.Strike : _elapsed < _contactAt + _profile.ImpactHoldSeconds
            ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        if (_elapsed >= _endAt) Dispose();
    }
    private void UpdatePose()
    {
        _source.Pose.Restore();
        double t = _elapsed - _contactAt;
        var pose = _elapsed < _gatherAt * .4 ? BattleUnitAttackPose.Raise : _elapsed < _gatherAt ? BattleUnitAttackPose.Backswing
            : t < -.15 ? BattleUnitAttackPose.Swing : t < .16 ? BattleUnitAttackPose.Contact : t < .34 ? BattleUnitAttackPose.FollowThrough
            : t < .52 ? BattleUnitAttackPose.Retract : t < .7 ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null) _stage.SetPresentationAttackFrame(_source.Token, _frames, pose, _source.Pose.Scale);
        BattlePresentationHitFeedback.Flash(_source.Pose, new Color(.85f, 1.4f, 1.75f), t < 0 ? Progress(0, _contactAt) * .45f : Math.Max(0, 1 - (float)t / .3f) * .5f);
        if (_focus != null) _focus.Position = _stage.PresentationCastPoint(_source.Token) ?? _focus.Position;
    }
    private void UpdateEffects()
    {
        double clock = BattlePresentationHitStop.EffectTime(_elapsed, _contactAt, _profile.ImpactHoldSeconds);
        float burst = (float)Math.Clamp((clock - _contactAt) / Math.Max(.01, _profile.RecoverySeconds), 0, 1);
        float fade = _fact.Released ? burst * burst : Progress(_gatherAt, _endAt);
        foreach (var effect in _effects) effect.Seek((float)clock, Progress(0, _contactAt), ImpactApplied, burst, fade);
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
            if (hit.AppliedStatusIds.Contains((StringName)"frozen") && unit.Impact.IsAlive
                && unit.Impact.StatusVisuals?.Any(s => s.StatusId == "frozen") == true) details.Add("冰封");
            else if (hit.DamageSaveSucceeded) details.Add("豁免成功");
            unit.Caption = _resources.Add(BattleDamageCaption.Create($"FrostCollapseResult{unit.Before.UnitId}", label,
                _stage.PresentationCaptionAnchor(unit.Token), string.Join(" · ", details), hit.DamagePresentation));
        }
        _stage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing); _source.Pose.Capture();
        foreach (var barrier in _fact.BarrierContacts)
        {
            var caption = _resources.Add(BattleDamageCaption.Create($"FrostCollapseBarrier{barrier.BarrierId}", "阻断",
                _stage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height) - new Vector2(0, _stage.PresentationTileWidth * .16f)));
            caption.Seek(0);
        }
        _resources.Play(_fact.AllowedCells.Count == 0 ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, 0);
        _shake.Start(_elapsed, _stage.PresentationTileWidth * .033f * _profile.ShakeScale, BattlePresentationShake.ProjectileImpact);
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
