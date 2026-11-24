using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleDirectionalBeamPresentationPlayer : IBattleActionPresentationPlayer
{
    private sealed class ContactVisual
    {
        internal BattleDirectionalBeamContact Fact;
        internal Node2D Token;
        internal BattlePresentationBodyPose Pose;
        internal Color Modulate;
        internal double At;
        internal BattleDamageCaption Caption;
        internal BattleDirectionalBeamPressureEffect Impact;
    }
    private readonly IBattlePresentationStage _stage;
    private readonly BattleDirectionalBeamPresentation _fact;
    private readonly BattleSpellVisualProfile _profile;
    private readonly BattlePresentationResources _resources;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationShake _shake;
    private readonly Node2D _source;
    private readonly BattlePresentationBodyPose _sourcePose;
    private readonly BattleUnitAttackFrames _frames;
    private readonly BattleDirectionalBeamEffect _beam;
    private readonly BattleDirectionalBeamPressureEffect _ground;
    private readonly Texture2D _dragonTexture;
    private readonly int[] _depths;
    private readonly BattleGroundBarrierContact _barrier;
    private BattleDirectionalBeamPressureEffect _barrierImpact;
    private BattleDamageCaption _barrierCaption;
    private readonly List<ContactVisual> _contacts = new();
    private readonly Vector2[] _path;
    private readonly Vector2 _direction;
    private readonly double _releaseAt, _arrivalAt, _endAt;
    private double _elapsed;
    private bool _released, _disposed, _shook;
    private int _nextContact;
    public bool IsPlaying { get; private set; }
    public bool ImpactApplied => _nextContact > 0 || _barrierImpact != null;
    public BattleActionPresentationStage Stage { get; private set; }
    internal int AppliedContactCount => _nextContact;
    internal double DurationSeconds => _endAt;
    internal Vector2 ReleasePoint => _path[0];
    internal Vector2 EndPoint => _path[^1];

    internal BattleDirectionalBeamPresentationPlayer(IBattlePresentationStage stage, BattleDirectionalBeamPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
    {
        _stage = stage; _fact = fact; _profile = profile;
        _resources = new(stage, profile, options, "DirectionalBeam"); _shake = new(stage);
        _participants = new(stage, fact.Participants);
        _source = stage.PreparePresentationToken(fact.SourceBefore);
        if (_source == null) return;
        _participants.Apply(BattlePresentationCheckpointKind.Prelude);
        stage.SetPresentationAttackFacing(_source, fact.SourceBefore, fact.AttackFacing);
        _sourcePose = new(_source, stage.PresentationGroundBias);
        _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, fact.AttackFacing);
        Vector2 origin = _source.Position + stage.PresentationBodyCenter(_source);
        Vector2 heightOffset = origin - stage.PresentationGroundPosition(fact.SourceBefore.Anchor, fact.SourceBefore.Height);
        // Use committed raster crossings, never a fresh visual ray cast.
        _barrier = fact.BarrierContacts.OrderBy(c => c.ContactCoord.DistanceSquaredTo(fact.SourceBefore.Anchor)).FirstOrDefault();
        var allowed = new HashSet<Vector2I>(fact.AllowedCells.Select(c => c.Coord));
        var points = new List<Vector2> { origin };
        foreach (var cell in fact.Path)
        {
            if (!allowed.Contains(cell.Coord)) break;
            points.Add(stage.PresentationGroundPosition(cell.Coord, cell.Height) + heightOffset);
        }
        if (_barrier != null) points.Add(stage.PresentationGroundPosition(_barrier.ContactCoord, _barrier.Height) + heightOffset);
        if (points.Count < 2) points.Add(origin);
        _path = points.ToArray();
        _depths = Enumerable.Range(0, _path.Length - 1).Select(i =>
        {
            int before = stage.PresentationDepth(i == 0 ? fact.SourceBefore.Anchor : fact.Path[i - 1].Coord);
            int after = i < fact.AllowedCells.Count ? stage.PresentationDepth(fact.Path[i].Coord)
                : _barrier != null ? stage.PresentationDepth(_barrier.ContactCoord) : before;
            // A strip spans both endpoints: its nearer ground band must win.
            // Using only the destination lets the departure tile erase its belly
            // when the dragon travels toward the rear of the isometric board.
            return Math.Max(before, after);
        }).ToArray();
        _dragonTexture = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(profile.Assets.Atlas);
        _direction = (stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight) + heightOffset - origin).Normalized();
        _releaseAt = profile.ChargeSeconds;
        _arrivalAt = _releaseAt + Math.Clamp((_path.Length - 1) * .075, .24, .60) * profile.FlightTimeScale;
        _endAt = fact.Released ? _arrivalAt + profile.RecoverySeconds : _releaseAt + .2;
        foreach (var contact in fact.Contacts)
        {
            var initial = fact.Participants?.UnitsBefore.FirstOrDefault(u => u.UnitId == contact.Before.UnitId) ?? contact.Before;
            Node2D token = stage.PreparePresentationToken(initial);
            // Keep absent tokens in their fact slots so participant checkpoint indices cannot shift.
            double at = _releaseAt + (_arrivalAt - _releaseAt) * Math.Clamp((contact.PathIndex + 1.0) / (_path.Length - 1), 0, 1);
            if (_contacts.Count > 0) at = Math.Max(at, _contacts[^1].At);
            _contacts.Add(new() { Fact = contact, Token = token, Pose = token == null ? null : new(token, stage.PresentationGroundBias), Modulate = token?.Modulate ?? Colors.White, At = at });
        }
        _beam = _resources.Add(new BattleDirectionalBeamEffect { Name = "DirectionalBeamDragon", ZIndex = _source.ZIndex + 1 });
        ConfigureDragon();
        _ground = _resources.Add(new BattleDirectionalBeamPressureEffect { Name = "DirectionalBeamGroundPressure",
            Position = stage.PresentationGroundPosition(fact.SourceBefore.Anchor, fact.SourceBefore.Height), ZIndex = _source.ZIndex - 1 });
        _ground.Configure(_direction, stage.PresentationTileWidth * profile.EffectScale, profile.EffectTint, ground: true);
        _participants.Apply(BattlePresentationCheckpointKind.Prelude);
        IsPlaying = true; Stage = BattleActionPresentationStage.Anticipation;
        _resources.Play(BattleAnimationSound.Charge, -6);
        UpdatePose(); _beam.Seek(false, 0, 0, 0);
    }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        _elapsed += Math.Clamp(delta, 0, .04); UpdatePose();
        if (!_released && _elapsed >= _releaseAt)
        {
            _released = true;
            if (_source.TokenBody() is { Texture: BattleUnitSpriteTexture art } body && art.BladeTipPoint != Vector2.Zero)
                _path[0] = _source.Transform * (body.Transform * (art.BladeBasePoint.Lerp(art.BladeTipPoint, .78f) - art.GetSize() * .5f));
            else _path[0] = _stage.PresentationCastPoint(_source) ?? _path[0];
            ConfigureDragon();
            _resources.Play(_fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle, -4);
            if (_fact.Released) _shake.Start(_elapsed, _stage.PresentationTileWidth * .018f * _profile.ShakeScale, BattlePresentationShake.ProjectileImpact);
        }
        while (_fact.Released && _nextContact < _contacts.Count && _elapsed >= _contacts[_nextContact].At)
            ApplyContact(_nextContact++);
        float travel = Progress(_releaseAt, _arrivalAt), fade = Progress(_arrivalAt, _endAt);
        _beam.Seek(_released && _fact.Released, Progress(0, _releaseAt), travel, _fact.Released ? fade : Progress(_releaseAt, _endAt));
        _ground.Seek(Progress(_releaseAt, _releaseAt + .42), Progress(0, _releaseAt), _released);
        if (_fact.Path.Count > 0)
        {
            var cell = _fact.Path[Math.Clamp((int)(travel * (_path.Length - 1)), 0, _fact.Path.Count - 1)];
            _beam.ZIndex = _stage.PresentationDepth(cell.Coord) + 1;
        }
        if (_fact.Released && _barrier != null && _elapsed >= _arrivalAt)
        {
            if (_barrierImpact == null)
            {
                foreach (var contact in _fact.BarrierInteractions) _stage.PresentBarrierContact(contact);
                _barrierImpact = _resources.Add(new BattleDirectionalBeamPressureEffect { Name = "DirectionalBeamBarrierImpact", Position = EndPoint, ZIndex = _stage.PresentationDepth(_barrier.ContactCoord) + 1 });
                _barrierImpact.Configure(_direction, _stage.PresentationTileWidth * _profile.EffectScale, _profile.EffectTint, shield: true);
                _barrierCaption = _resources.Add(BattleDamageCaption.Create("DirectionalBeamBarrierResult", "阻断", EndPoint - new Vector2(0, _stage.PresentationTileWidth * .25f)));
                _resources.Play(BattleAnimationSound.Blocked, -6);
                _shake.Start(_elapsed, _stage.PresentationTileWidth * .024f * _profile.ShakeScale, BattlePresentationShake.ProjectileImpact);
            }
            _barrierImpact.Seek(fade);
            _barrierCaption.Seek(fade);
        }
        Stage = !_released ? BattleActionPresentationStage.Anticipation : _elapsed < _arrivalAt
            ? BattleActionPresentationStage.Strike : _elapsed < _arrivalAt + _profile.ImpactHoldSeconds ? BattleActionPresentationStage.Impact : BattleActionPresentationStage.Recovery;
        for (int i = 0; i < _nextContact; i++)
        {
            var c = _contacts[i];
            if (!GodotObject.IsInstanceValid(c.Token)) continue;
            float p = (float)Math.Clamp((_elapsed - c.At) / Math.Max(.001, _endAt - c.At), 0, 1);
            c.Caption?.Seek(p); c.Pose.Restore();
            float recoil = MathF.Sin(Math.Min(1, p * 3) * MathF.PI);
            if (c.Fact.Damage > 0)
            {
                c.Pose.LeanAroundFeet(_direction, recoil * .085f, 0, _stage.PresentationTileWidth, _stage.PresentationBodyCenter(c.Token));
                BattlePresentationHitFeedback.Flash(c.Pose, new Color(1.15f, 1.65f, 1.7f), recoil * .6f);
            }
            if (!c.Fact.After.IsAlive)
            {
                // Later contacts must not abruptly hide an earlier target mid-fade.
                c.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(c.Token, c.Modulate, p);
            }
            c.Impact?.Seek((float)Math.Clamp((_elapsed - c.At) / .42, 0, 1));
        }
        _shake.Update(_elapsed); _resources.ReapAudio();
        if (_elapsed >= _endAt) Dispose();
    }

    private void UpdatePose()
    {
        _sourcePose.Restore();
        float charge = Progress(0, _releaseAt); double t = _elapsed - _releaseAt;
        var pose = t < 0 ? (charge < .25 ? BattleUnitAttackPose.Raise : charge < .7 ? BattleUnitAttackPose.Backswing : BattleUnitAttackPose.Swing)
            : t < .10 ? BattleUnitAttackPose.Contact : t < .35 ? BattleUnitAttackPose.FollowThrough : t < .52 ? BattleUnitAttackPose.Retract
            : t < .72 ? BattleUnitAttackPose.Recover : BattleUnitAttackPose.ReturnGuard;
        if (_frames != null) _stage.SetPresentationAttackFrame(_source, _frames, pose, _sourcePose.Scale);
        BattlePresentationHitFeedback.Flash(_sourcePose, new Color(1.2f, 1.65f, 1.75f),
            t < 0 ? charge * .45f : Math.Max(0, 1 - (float)t / .3f) * .5f);
    }

    private void ConfigureDragon() => _beam.Configure(_path, _depths,
        _stage.PresentationTileWidth * _profile.EffectScale, _profile.EffectTint, _fact.SkillLevel, _dragonTexture,
        _barrier != null, _resources.AdditiveMaterial);

    private void ApplyContact(int index)
    {
        var c = _contacts[index];
        _participants.Apply(BattlePresentationCheckpointKind.BeforeContact, index, preservePose: _fact.SourceBefore.UnitId);
        if (c.Token != null) _stage.SetPresentationHealth(c.Token, c.Fact.After);
        _participants.Apply(BattlePresentationCheckpointKind.Contact, index, preservePose: _fact.SourceBefore.UnitId, fadingTarget: c.Fact.Before.UnitId);
        if (c.Token != null)
        {
            c.Pose.Capture();
            string label = c.Fact.Immune ? "免疫" : c.Fact.Damage > 0 ? $"−{c.Fact.Damage}" : c.Fact.ShieldAbsorbed > 0 ? $"护盾 −{c.Fact.ShieldAbsorbed}" : "抵消";
            string detail = c.Fact.Damage > 0 && c.Fact.ShieldAbsorbed > 0 ? $"护盾 −{c.Fact.ShieldAbsorbed}" : "";
            c.Caption = _resources.Add(BattleDamageCaption.Create($"DirectionalBeamResult{index}", label, _stage.PresentationCaptionAnchor(c.Token), detail, c.Fact.DamagePresentation));
            if (c.Fact.Damage > 0 || c.Fact.ShieldAbsorbed > 0)
            {
                Vector2 at = c.Token.Position + _stage.PresentationBodyCenter(c.Token);
                c.Impact = _resources.Add(new BattleDirectionalBeamPressureEffect { Name = $"DirectionalBeamImpact{index}", Position = at, ZIndex = c.Token.ZIndex + 1 });
                c.Impact.Configure(_direction, _stage.PresentationTileWidth * _profile.EffectScale, _profile.EffectTint, shield: c.Fact.ShieldAbsorbed > 0);
                c.Impact.Seek(0);
                if (index < 3) _resources.Play(c.Fact.ShieldAbsorbed > 0 ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, -7, 1 + index * .06f);
                if (!_shook && c.Fact.Damage > 0)
                { _shook = true; _shake.Start(_elapsed, _stage.PresentationTileWidth * .032f * _profile.ShakeScale, BattlePresentationShake.ProjectileImpact); }
            }
        }
        _participants.Apply(BattlePresentationCheckpointKind.Landing, index, preservePose: _fact.SourceBefore.UnitId, fadingTarget: c.Fact.Before.UnitId);
        UpdatePose();
    }

    private float Progress(double start, double end) => (float)Math.Clamp((_elapsed - start) / Math.Max(.001, end - start), 0, 1);
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; IsPlaying = false; Stage = BattleActionPresentationStage.None;
        _shake.Dispose(); _sourcePose?.Restore();
        foreach (var c in _contacts) { c.Pose?.Restore(); if (GodotObject.IsInstanceValid(c.Token)) c.Token.Modulate = c.Modulate; }
        _resources.Dispose(); _participants?.Apply(BattlePresentationCheckpointKind.Terminal);
        _stage.SetPresentationPose(_source, _fact.SourceAfter); _stage.SetPresentationHealth(_source, _fact.SourceAfter);
    }
}
