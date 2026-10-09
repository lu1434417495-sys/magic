using System;
using System.Collections.Generic;
using Godot;

internal enum BattleUnitSpellEffectPhase
{
    Charge,
    Flight,
    Impact,
    Miss,
    Fizzle,
}

internal readonly record struct BattleUnitSpellTiming(
    double ChargeScale,
    double SecondsPerTile,
    double MinimumFlightSeconds,
    double MaximumFlightSeconds,
    double RecoveryScale,
    float MissPassTiles,
    float RecoilStrength,
    float ShakeStrength,
    float SoundPitch);

internal readonly record struct BattleUnitSpellEffectContext(
    Vector2 Origin,
    Vector2 Aim,
    Vector2 Endpoint,
    Vector2 Direction,
    float TileWidth,
    Color Tint,
    bool Released,
    bool Hit,
    bool Critical,
    bool Blocked,
    bool Shielded,
    int Seed,
    Vector2 SourceGround,
    Vector2 TargetGround,
    Vector2 EndpointGround);

internal readonly record struct BattleUnitSpellEffectFrame(
    BattleUnitSpellEffectPhase Phase,
    float PhaseProgress,
    float ElapsedSeconds,
    float ChargeProgress,
    float FlightProgress,
    float RecoveryProgress);

// A unit-spell effect receives only detached visual facts and a finite local clock.
// Concrete effects own their silhouette and choreography; the shared player owns
// contact projection, captions, pose restoration and transient-resource cleanup.
internal abstract partial class BattleUnitSpellEffect : Node2D
{
    internal abstract void Configure(BattleUnitSpellEffectContext context, ShaderMaterial material);
    internal abstract void Seek(BattleUnitSpellEffectFrame frame);

    internal virtual void DetachMaterial()
    {
        Material = null;
    }
}

internal abstract class BattleUnitSpellPresentationPlayerBase : IBattleActionPresentationPlayer
{
    private readonly BattleUnitSpellTiming _timing;
    private readonly BattlePresentationParticipantPlayer _participants;
    private readonly BattlePresentationShake _shake;
    private readonly BattleUnitAttackFrames _frames;
    private readonly Color _targetModulate;
    private readonly double _releaseAt;
    private readonly double _contactAt;
    private readonly double _endAt;
    private NativeLeaseScope _materialLease;
    private Shader _shader;
    private ShaderMaterial _material;
    private BattleDamageCaption _caption;
    private bool _released;
    private bool _disposed;

    protected IBattlePresentationStage PresentationStage { get; }
    protected BattleUnitSpellPresentation Fact { get; }
    protected BattleSpellVisualProfile Profile { get; }
    protected BattlePresentationResources Resources { get; }
    protected BattleUnitSpellEffect Effect { get; private set; }
    protected Node2D Source { get; }
    protected Node2D Target { get; }
    protected BattlePresentationBodyPose SourcePose { get; }
    protected BattlePresentationBodyPose TargetPose { get; }
    protected Vector2 Origin { get; private set; }
    protected Vector2 Aim { get; }
    protected Vector2 Endpoint { get; }
    protected Vector2 Direction { get; }
    private readonly Vector2 _sourceGround, _targetGround, _endpointGround;
    protected double Elapsed { get; private set; }
    protected double ReleaseTime => _releaseAt;
    protected double ContactTime => _contactAt;
    protected double EndTime => _endAt;
    protected bool Ready => Source != null && Target != null;

    public bool IsPlaying { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public bool ImpactApplied { get; private set; }
    internal double DurationSeconds => _endAt;
    internal Vector2 VisualOrigin => Origin;
    internal Vector2 VisualAim => Aim;
    internal Vector2 VisualEndpoint => Endpoint;
    internal Vector2 FlightDirection => Direction;

    protected BattleUnitSpellPresentationPlayerBase(
        IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact,
        BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options,
        BattleUnitSpellTiming timing)
    {
        PresentationStage = stage;
        Fact = fact;
        Profile = profile;
        _timing = timing;
        profile.Validate();
        Resources = new BattlePresentationResources(stage, profile, options, GetType().Name);
        _shake = new BattlePresentationShake(stage);
        Source = stage.PreparePresentationToken(fact.SourceBefore);
        Target = stage.PreparePresentationToken(fact.TargetBefore);
        if (Source == null || Target == null)
            return;

        _participants = new BattlePresentationParticipantPlayer(stage, fact.Participants);
        _participants.Apply(BattlePresentationCheckpointKind.Prelude);
        stage.SetPresentationAttackFacing(Source, fact.SourceBefore, fact.AttackFacing);
        SourcePose = new BattlePresentationBodyPose(Source, stage.PresentationGroundBias);
        TargetPose = new BattlePresentationBodyPose(Target, stage.PresentationGroundBias);
        _targetModulate = Target.Modulate;
        _frames = stage.ResolvePresentationAttackFrames(fact.SourceBefore, fact.AttackFacing);

        Origin = stage.PresentationCastPoint(Source)
            ?? Source.Position + stage.PresentationBodyCenter(Source);
        Aim = Target.Position + stage.PresentationBodyCenter(Target);
        _sourceGround = Source.Position + stage.PresentationGroundBias;
        _targetGround = Target.Position + stage.PresentationGroundBias;
        Vector2 rawDirection = Aim - Origin;
        Direction = rawDirection.LengthSquared() > .001f ? rawDirection.Normalized() : Vector2.Right;
        Vector2 normal = Direction.Orthogonal();
        Endpoint = fact.Blocked && fact.BlockedCoord is { } blocked
            ? stage.PresentationGroundPosition(blocked, fact.BlockedHeight)
                + stage.PresentationBodyCenter(Target) + stage.PresentationGroundBias
            : !fact.Hit
                ? Aim + Direction * stage.PresentationTileWidth * timing.MissPassTiles
                    + normal * stage.PresentationTileWidth * .24f
                : Aim;
        _endpointGround = fact.Blocked && fact.BlockedCoord is { } groundContact
            ? stage.PresentationGroundPosition(groundContact, fact.BlockedHeight)
            : _targetGround + (Endpoint - Aim);

        _releaseAt = Math.Max(.08, profile.ChargeSeconds * timing.ChargeScale);
        double tiles = Math.Max(.1, Origin.DistanceTo(Endpoint) / stage.PresentationTileWidth);
        double flight = Math.Clamp(tiles * timing.SecondsPerTile,
            timing.MinimumFlightSeconds, timing.MaximumFlightSeconds) * profile.FlightTimeScale;
        _contactAt = _releaseAt + (fact.Released ? flight : 0);
        _endAt = fact.Released
            ? _contactAt + profile.ImpactHoldSeconds + Math.Max(.12, profile.RecoverySeconds * timing.RecoveryScale)
            : _releaseAt + .24;
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
    }

    protected void AttachEffect(BattleUnitSpellEffect effect, string shaderPath)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!Ready)
        {
            effect.Free();
            return;
        }
        if (Effect != null)
            throw new InvalidOperationException("A unit-spell player may own only one authored effect.");

        _materialLease = new NativeLeaseScope(GetType().Name, LifetimeDomain.SceneTree);
        _shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(shaderPath);
        _material = _materialLease.Own(new ShaderMaterial { Shader = _shader }, $"{GetType().Name} material");
        Effect = Resources.Add(effect);
        Effect.Name = GetType().Name.Replace("PresentationPlayer", "Effect");
        Vector2 depthCoord = Fact.Blocked && Fact.BlockedCoord is { } blocked
            ? blocked
            : Fact.TargetBefore.Anchor;
        Effect.ZIndex = Math.Max(Math.Max(Source.ZIndex, Target.ZIndex),
            PresentationStage.PresentationDepth(depthCoord)) + 3;
        Effect.Configure(CreateEffectContext(), _material);
        Resources.Play(BattleAnimationSound.Charge, -10, _timing.SoundPitch);
        UpdateVisuals();
    }

    protected virtual BattleUnitAttackPose ResolveCasterPose(double elapsedAfterRelease)
    {
        if (Elapsed < _releaseAt)
        {
            float charge = Progress(0, _releaseAt);
            return charge < .24f ? BattleUnitAttackPose.Raise
                : charge < .68f ? BattleUnitAttackPose.Backswing
                : BattleUnitAttackPose.Swing;
        }
        return elapsedAfterRelease < .08 ? BattleUnitAttackPose.Contact
            : elapsedAfterRelease < .20 ? BattleUnitAttackPose.FollowThrough
            : elapsedAfterRelease < .36 ? BattleUnitAttackPose.Retract
            : elapsedAfterRelease < .52 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    protected virtual void ApplyCasterAccent(float chargeProgress, float recoveryProgress)
    {
        if (_frames != null)
            return;
        float cast = MathF.Sin(chargeProgress * MathF.PI * .5f) * (1 - recoveryProgress);
        SourcePose.LeanAroundFeet(new Vector2(Direction.X, -1).Normalized(), -.06f * cast,
            .018f * cast, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(Source));
    }

    protected virtual void OnReleased() { }
    protected virtual void OnImpactApplied() { }

    public void Advance(double delta)
    {
        if (!IsPlaying || Effect == null || !double.IsFinite(delta))
            return;
        Elapsed += Math.Clamp(delta, 0, .04);
        // Project the authored release frame before sampling its spell focus.
        // The effect clock and committed contact still advance only once below.
        UpdateCasterVisual();
        if (!_released && Elapsed >= _releaseAt)
        {
            _released = true;
            if (Fact.Released)
            {
                Origin = PresentationStage.PresentationCastPoint(Source)
                    ?? Source.Position + PresentationStage.PresentationBodyCenter(Source);
                Effect.Configure(CreateEffectContext(), _material);
            }
            Resources.Play(Fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle,
                -8, _timing.SoundPitch);
            OnReleased();
        }
        if (Fact.Released && !ImpactApplied && Elapsed >= _contactAt)
            ApplyImpact();

        UpdateEffectVisual();
        if (ImpactApplied)
            UpdateTargetFeedback();
        _shake.Update(Elapsed);
        Resources.ReapAudio();
        Stage = Elapsed < _releaseAt ? BattleActionPresentationStage.Anticipation
            : !Fact.Released ? BattleActionPresentationStage.Recovery
            : Elapsed < _contactAt ? BattleActionPresentationStage.Strike
            : Elapsed < _contactAt + Profile.ImpactHoldSeconds ? BattleActionPresentationStage.Impact
            : BattleActionPresentationStage.Recovery;
        if (Elapsed >= _endAt)
            Dispose();
    }

    private BattleUnitSpellEffectContext CreateEffectContext() => new(
        Origin, Aim, Endpoint, Direction, PresentationStage.PresentationTileWidth * Profile.EffectScale,
        Profile.EffectTint, Fact.Released, Fact.Hit, Fact.CriticalHit, Fact.Blocked,
        Fact.ShieldAbsorbed > 0, Fact.SourceBefore.Anchor.X * 193
            + Fact.SourceBefore.Anchor.Y * 389 + Fact.TargetBefore.Anchor.X * 769
            + Fact.TargetBefore.Anchor.Y * 1543, _sourceGround, _targetGround, _endpointGround);

    private void UpdateVisuals()
    {
        UpdateCasterVisual();
        UpdateEffectVisual();
    }

    private void UpdateCasterVisual()
    {
        SourcePose.Restore();
        if (_frames != null)
            PresentationStage.SetPresentationAttackFrame(Source, _frames,
                ResolveCasterPose(Elapsed - _releaseAt), SourcePose.Scale);
        ApplyCasterAccent(Progress(0, _releaseAt), Progress(_contactAt, _endAt));
    }

    private void UpdateEffectVisual()
    {
        BattleUnitSpellEffectPhase phase;
        float phaseProgress;
        if (Elapsed < _releaseAt)
        {
            phase = BattleUnitSpellEffectPhase.Charge;
            phaseProgress = Progress(0, _releaseAt);
        }
        else if (!Fact.Released)
        {
            phase = BattleUnitSpellEffectPhase.Fizzle;
            phaseProgress = Progress(_releaseAt, _endAt);
        }
        else if (Elapsed < _contactAt)
        {
            phase = BattleUnitSpellEffectPhase.Flight;
            phaseProgress = Progress(_releaseAt, _contactAt);
        }
        else
        {
            phase = Fact.Hit || Fact.Blocked
                ? BattleUnitSpellEffectPhase.Impact
                : BattleUnitSpellEffectPhase.Miss;
            double effectTime = BattlePresentationHitStop.EffectTime(
                Elapsed, _contactAt, Profile.ImpactHoldSeconds);
            phaseProgress = (float)Math.Clamp(
                (effectTime - _contactAt) / Math.Max(.1, _endAt - _contactAt - Profile.ImpactHoldSeconds), 0, 1);
        }
        Effect.Seek(new BattleUnitSpellEffectFrame(phase, phaseProgress, (float)Elapsed,
            Progress(0, _releaseAt), Progress(_releaseAt, _contactAt), Progress(_contactAt, _endAt)));
    }

    private void ApplyImpact()
    {
        foreach (var barrier in Fact.BarrierInteractions)
            PresentationStage.PresentBarrierContact(barrier, Endpoint);
        ImpactApplied = true;
        PresentationStage.SetPresentationPose(Target, Fact.TargetAtImpact);
        PresentationStage.SetPresentationHealth(Target, Fact.TargetAtImpact);
        _participants.Apply(BattlePresentationCheckpointKind.Contact, 0,
            fadingTarget: Fact.TargetBefore.UnitId,
            attackSource: Fact.SourceBefore.UnitId,
            attackFacing: Fact.AttackFacing);
        // Participant projection may refresh the source standing art. Keep the
        // current authored spell pose without resampling or advancing the effect.
        UpdateCasterVisual();
        Target.Visible = Fact.TargetBefore.IsAlive || Fact.TargetAtImpact.IsAlive;
        TargetPose.Capture();

        var details = new List<string>();
        if (Fact.CriticalHit && Fact.Hit)
            details.Add("暴击");
        if (Fact.Damage > 0 && Fact.ShieldAbsorbed > 0)
            details.Add($"护盾 −{Fact.ShieldAbsorbed}");
        if (Fact.Hit && Fact.AppliedStatuses != null)
            foreach (var status in Fact.AppliedStatuses)
                details.Add(status.DurationTu > 0
                    ? $"{BattleStatusSemanticTable.GetDisplayLabel(status.StatusId)} {status.DurationTu} TU"
                    : BattleStatusSemanticTable.GetDisplayLabel(status.StatusId));

        bool statusApplied = Fact.Hit && Fact.AppliedStatuses?.Count > 0;
        string text = Fact.Blocked ? "阻挡"
            : !Fact.Hit ? "未命中"
            : Fact.Damage > 0 ? $"−{Fact.Damage}"
            : Fact.ShieldAbsorbed > 0 ? $"护盾 −{Fact.ShieldAbsorbed}"
            : statusApplied ? "生效"
            : "抵消";
        Vector2 captionAt = Fact.Blocked ? Endpoint : PresentationStage.PresentationCaptionAnchor(Target);
        _caption = Resources.Add(BattleDamageCaption.Create($"{GetType().Name}Result", text,
            captionAt, string.Join(" · ", details), Fact.DamagePresentation));
        Resources.Play(Fact.Blocked || Fact.ShieldAbsorbed > 0
                ? BattleAnimationSound.Blocked
                : Fact.Hit ? BattleAnimationSound.Impact : BattleAnimationSound.Fizzle,
            -7, _timing.SoundPitch);
        if (Fact.Hit && Fact.Damage > 0 && !Fact.Blocked)
            _shake.Start(Elapsed,
                PresentationStage.PresentationTileWidth * _timing.ShakeStrength * Profile.ShakeScale,
                BattlePresentationShake.ProjectileImpact);
        OnImpactApplied();
    }

    private void UpdateTargetFeedback()
    {
        float recovery = Progress(_contactAt, _endAt);
        _caption?.Seek(recovery);
        TargetPose.Restore();
        bool applied = !Fact.Blocked && Fact.Hit && (Fact.Damage > 0
            || Fact.ShieldAbsorbed > 0 || Fact.AppliedStatuses?.Count > 0);
        if (applied)
        {
            float recoil = MathF.Sin(Math.Min(1, recovery * 3.1f) * MathF.PI);
            TargetPose.LeanAroundFeet(Direction, recoil * _timing.RecoilStrength, recoil * .012f,
                PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(Target));
            Color flash = Fact.ShieldAbsorbed > 0
                ? new Color(.70f, .92f, 1.35f)
                : Profile.EffectTint.Lerp(Colors.White, .72f) * 1.25f;
            BattlePresentationHitFeedback.Flash(TargetPose, flash, recoil * .62f);
        }
        if (!Fact.TargetAtImpact.IsAlive)
            BattlePresentationHitFeedback.Fade(Target, _targetModulate, recovery);
    }

    protected float Progress(double start, double end) =>
        (float)Math.Clamp((Elapsed - start) / Math.Max(.001, end - start), 0, 1);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        _shake.Dispose();
        SourcePose?.Restore();
        TargetPose?.Restore();
        if (GodotObject.IsInstanceValid(Target))
            Target.Modulate = _targetModulate;
        if (GodotObject.IsInstanceValid(Source))
        {
            PresentationStage.SetPresentationPose(Source, Fact.SourceAfter);
            PresentationStage.SetPresentationHealth(Source, Fact.SourceAfter);
            Source.Visible = Fact.SourceAfter.IsAlive;
        }
        if (GodotObject.IsInstanceValid(Target))
        {
            PresentationStage.SetPresentationPose(Target, Fact.TargetAfter);
            PresentationStage.SetPresentationHealth(Target, Fact.TargetAfter);
            Target.Visible = Fact.TargetAfter.IsAlive;
        }
        Effect?.DetachMaterial();
        Resources.Dispose();
        Effect = null;
        _material = null;
        _shader = null;
        _materialLease?.Dispose();
        _materialLease = null;
        _participants?.Apply(BattlePresentationCheckpointKind.Terminal);
    }
}
