using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Caster pose thresholds: the first two are fractions of the charge, and the rest
// are seconds after release.
internal readonly record struct BattleGroundImpactCasterPose(
    double RaiseUntil, double BackswingUntil,
    double ContactFor, double FollowThroughFor, double RetractFor, double RecoverFor);

internal readonly record struct BattleGroundImpactLean(float Angle, float Lift, float DirectionY = -1f);

internal readonly record struct BattleGroundImpactRecoil(
    float Frequency, float Sideways, float Angle, float Lift,
    Color Flash, float FlashStrength, float DeathFadeRate);

internal readonly record struct BattlePresentationSoundCue(float VolumeDb, float Pitch = 1f);

internal readonly record struct BattleGroundImpactShake(float Strength, BattlePresentationShake.Wave Wave);

internal enum BattleGroundImpactAttackFrameMode { Any, CastPoint, ProjectilePoint, None }

// Authored per-skill constants. Each skill states every value so the shared
// choreography never silently changes another skill's rhythm.
internal sealed record BattleGroundImpactTiming
{
    internal required double ContactDelay { get; init; }
    internal double FizzleRecoverySeconds { get; init; } = .24;
    internal double ExtraDurationSeconds { get; init; }
    internal bool UseAllowedCellsFallbackDirection { get; init; }
    internal bool KeepDefensiveFacing { get; init; }
    internal bool UseFacingDirection { get; init; }
    internal bool AllowMissingSourceToken { get; init; }
    internal BattleGroundImpactAttackFrameMode AttackFrameMode { get; init; } = BattleGroundImpactAttackFrameMode.Any;
    internal bool UseRadialRecoil { get; init; }
    internal bool RecoilRequiresDamage { get; init; }
    internal bool DistinctBarrierCaptions { get; init; } = true;
    internal bool SeekBarrierCaptions { get; init; } = true;
    internal bool CreateCaptionsInUnitOrder { get; init; }
    internal bool CountAllUnitsAsApplied { get; init; }
    internal bool IncludeStatusOnlyResultLabel { get; init; } = true;
    internal bool ShakeWhenBlocked { get; init; }
    internal required BattleGroundImpactCasterPose CasterPose { get; init; }
    internal required BattleGroundImpactLean CasterLean { get; init; }
    internal required BattleGroundImpactRecoil Recoil { get; init; }
    internal required BattlePresentationSoundCue ChargeSound { get; init; }
    internal required BattlePresentationSoundCue ReleaseSound { get; init; }
    internal required BattlePresentationSoundCue ImpactSound { get; init; }
    internal required BattlePresentationSoundCue BlockedSound { get; init; }
    internal required BattleGroundImpactShake Shake { get; init; }
}

internal readonly record struct BattleGroundImpactFrame(
    float Time, float Gather, bool Released, float Travel, bool Contact, float Impact, float Fade);

// A ground-impact player consumes detached facts only. It never derives range,
// saves, damage, statuses, persistence, or barrier clipping. The shared player
// owns participant projection, the single contact, captions, hit feedback and
// cleanup; concrete players own their effect nodes, materials and motion.
internal abstract class BattleGroundImpactPresentationPlayerBase : IBattleActionPresentationPlayer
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

    private readonly BattleGroundImpactTiming _timing;
    private readonly BattlePresentationShake _shake;
    private readonly Dictionary<StringName, UnitVisual> _units = new();
    private readonly List<BattleDamageCaption> _barrierCaptions = new();
    private readonly List<Vector2I> _visualCells = new();
    private readonly Dictionary<string, Shader> _shaders = new();
    private readonly UnitVisual _source;
    private readonly BattleUnitAttackFrames _frames;
    private NativeLeaseScope _materialLease;
    private bool _disposed;

    protected IBattlePresentationStage PresentationStage { get; }
    protected BattleGroundImpactPresentation Fact { get; }
    protected BattleSpellVisualProfile Profile { get; }
    protected BattlePresentationResources Resources { get; }
    protected string PresentationName { get; }
    protected Node2D SourceToken => _source?.Token;
    protected BattlePresentationBodyPose SourcePose => _source?.Pose;
    protected BattleUnitAttackFrames AttackFrames => _frames;
    protected bool HasSourceToken => _source != null;
    protected Vector2 CastDirection { get; }
    protected Vector2 SourceCoord { get; }
    protected Vector2 SourceGround { get; }
    protected Vector2 TargetGround { get; }
    protected double Elapsed { get; private set; }
    protected double ReleaseTime { get; }
    protected bool ReleaseReached { get; private set; }
    protected double EndTime { get; }
    protected bool UsesShaderMaterials => _materialLease != null;

    public bool IsPlaying { get; private set; }
    public bool ImpactApplied { get; private set; }
    public BattleActionPresentationStage Stage { get; private set; }
    public double DurationSeconds => EndTime;
    internal double ContactTime { get; }
    internal bool UsesAttackPoses => _frames != null;
    internal BattleFacing CastFacing { get; }
    internal int AppliedUnitCount { get; private set; }
    internal IReadOnlyList<Vector2I> VisualCellCoords => _visualCells.AsReadOnly();

    protected BattleGroundImpactPresentationPlayerBase(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options, BattleGroundPresentationStyle style,
        BattleAnimationTemplateKind template, BattleGroundImpactTiming timing)
    {
        PresentationStage = stage;
        Fact = fact;
        Profile = profile;
        _timing = timing;
        profile.Validate();
        PresentationName = ShortName(GetType().Name);
        if (fact.Style != style || profile.Template != template)
            throw new ArgumentException($"{PresentationName} requires matching typed facts and profile.");
        Resources = new(stage, profile, options, PresentationName);
        _shake = new(stage);
        Register(fact.SourceBefore);
        foreach (BattleActionUnitSnapshot before in fact.UnitsBefore) Register(before);
        if (!_units.TryGetValue(fact.SourceBefore.UnitId, out _source))
        {
            if (timing.AllowMissingSourceToken) return;
            throw new InvalidOperationException($"{PresentationName} caster has no presentation token.");
        }
        foreach (BattleActionUnitSnapshot after in fact.UnitsAfter)
            if (_units.TryGetValue(after.UnitId, out UnitVisual unit)) unit.After = after;
        foreach (BattleActionUnitSnapshot impact in fact.UnitsAtImpact ?? fact.UnitsAfter)
            if (_units.TryGetValue(impact.UnitId, out UnitVisual unit)) unit.Impact = impact;
        foreach (BattleGroundImpactTarget result in fact.Targets)
            if (_units.TryGetValue(result.TargetBefore.UnitId, out UnitVisual unit)) unit.Result = result;
        _source.After = fact.SourceAfter;

        Vector2I castVector = fact.TargetCoord * 2 - (fact.SourceBefore.Anchor * 2
            + fact.SourceBefore.Footprint - Vector2I.One);
        CastFacing = timing.KeepDefensiveFacing
            ? fact.SourceBefore.Facing
            : BattleFacingRules.FaceVector(castVector, fact.SourceBefore.Facing);
        stage.SetPresentationAttackFacing(_source.Token, fact.SourceBefore, CastFacing);
        _source.Pose.Capture();
        _frames = ResolveAttackFrames(stage, fact.SourceBefore, CastFacing, timing.AttackFrameMode);

        Vector2 sourceCenter = UnitCenter(fact.SourceBefore);
        SourceCoord = sourceCenter;
        SourceGround = stage.PresentationGroundPosition(sourceCenter, fact.SourceBefore.Height);
        TargetGround = stage.PresentationGroundPosition(fact.TargetCoord, fact.TargetHeight);
        Vector2 direction;
        if (timing.UseFacingDirection)
        {
            Vector2I facingCell = BattleFacingRules.Direction(CastFacing);
            Vector2 facingGround = stage.PresentationGroundPosition(
                sourceCenter + (Vector2)facingCell, fact.SourceBefore.Height);
            direction = (facingGround - SourceGround).Normalized();
        }
        else
        {
            direction = (TargetGround - SourceGround).Normalized();
            if (direction == Vector2.Zero && timing.UseAllowedCellsFallbackDirection)
            {
                direction = fact.AllowedCells.Select(cell =>
                    stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround)
                    .OrderByDescending(offset => offset.LengthSquared()).FirstOrDefault().Normalized();
            }
        }
        CastDirection = direction == Vector2.Zero ? Vector2.Right : direction;

        ReleaseTime = profile.ChargeSeconds;
        ContactTime = ReleaseTime + timing.ContactDelay * profile.FlightTimeScale;
        EndTime = fact.Released
            ? ContactTime + timing.ExtraDurationSeconds + profile.ImpactHoldSeconds + profile.RecoverySeconds
            : ReleaseTime + timing.FizzleRecoverySeconds;
    }

    private static BattleUnitAttackFrames ResolveAttackFrames(IBattlePresentationStage stage,
        BattleActionUnitSnapshot source, BattleFacing facing, BattleGroundImpactAttackFrameMode mode)
    {
        if (mode == BattleGroundImpactAttackFrameMode.None) return null;
        BattleUnitAttackFrames frames = stage.ResolvePresentationAttackFrames(source, facing);
        return mode switch
        {
            BattleGroundImpactAttackFrameMode.CastPoint =>
                frames?.Textures[(int)BattleUnitAttackPose.Contact]?.HasCastPoint == true ? frames : null,
            BattleGroundImpactAttackFrameMode.ProjectilePoint =>
                frames?.Textures[(int)BattleUnitAttackPose.Contact]?.ProjectilePoint != Vector2.Zero ? frames : null,
            _ => frames,
        };
    }

    protected static Vector2 UnitCenter(BattleActionUnitSnapshot snapshot) =>
        new(snapshot.Anchor.X + (snapshot.Footprint.X - 1) * .5f,
            snapshot.Anchor.Y + (snapshot.Footprint.Y - 1) * .5f);

    protected Vector2 UnitGroundPosition(BattleActionUnitSnapshot snapshot) =>
        PresentationStage.PresentationGroundPosition(UnitCenter(snapshot), snapshot.Height);

    private static string ShortName(string typeName)
    {
        const string prefix = "Battle", suffix = "PresentationPlayer";
        string name = typeName.StartsWith(prefix, StringComparison.Ordinal)
            ? typeName[prefix.Length..] : typeName;
        return name.EndsWith(suffix, StringComparison.Ordinal) ? name[..^suffix.Length] : name;
    }

    private void Register(BattleActionUnitSnapshot snapshot)
    {
        if (_units.ContainsKey(snapshot.UnitId)) return;
        Node2D token = PresentationStage.PreparePresentationToken(snapshot);
        if (token != null)
            _units.Add(snapshot.UnitId, new UnitVisual
            {
                Token = token, Before = snapshot, Impact = snapshot, After = snapshot,
                Pose = new(token, PresentationStage.PresentationGroundBias), Color = token.Modulate,
            });
    }

    // Concrete constructors call this once their effect nodes exist.
    protected void BeginPlayback()
    {
        if (_source == null) return;
        IsPlaying = true;
        Stage = BattleActionPresentationStage.Anticipation;
        Resources.Play(BattleAnimationSound.Charge, _timing.ChargeSound.VolumeDb, _timing.ChargeSound.Pitch);
        UpdateVisuals();
    }

    protected void PreloadShader(string shaderPath)
    {
        _materialLease ??= new NativeLeaseScope(GetType().Name, LifetimeDomain.SceneTree);
        if (!_shaders.ContainsKey(shaderPath))
            _shaders.Add(shaderPath, EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(shaderPath));
    }

    protected ShaderMaterial OwnShaderMaterial(string shaderPath, string label)
    {
        _materialLease ??= new NativeLeaseScope(GetType().Name, LifetimeDomain.SceneTree);
        if (!_shaders.TryGetValue(shaderPath, out Shader shader))
            _shaders.Add(shaderPath, shader = EngineAssetAccess.ResolveCodeAssetBorrowed<Shader>(shaderPath));
        return _materialLease.Own(new ShaderMaterial { Shader = shader }, label);
    }

    protected void TrackVisualCell(Vector2I coord) => _visualCells.Add(coord);

    protected bool TryGetUnitToken(StringName unitId, out Node2D token)
    {
        if (_units.TryGetValue(unitId, out UnitVisual unit)) { token = unit.Token; return true; }
        token = null;
        return false;
    }

    protected IEnumerable<BattleGroundBarrierContact> DistinctBarrierContacts()
    {
        var seen = new HashSet<(StringName BarrierId, Vector2 ContactCoord)>();
        foreach (BattleGroundBarrierContact contact in Fact.BarrierContacts)
            if (seen.Add((contact.BarrierId, contact.ContactCoord)))
                yield return contact;
    }

    protected Vector2 CasterCastPoint() => PresentationStage.PresentationCastPoint(_source.Token)
        ?? _source.Token.Position + PresentationStage.PresentationBodyCenter(_source.Token);

    protected abstract void SeekEffects(BattleGroundImpactFrame frame);

    protected virtual void OnReleaseReached()
    {
        BattlePresentationSoundCue release = _timing.ReleaseSound;
        Resources.Play(Fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle,
            release.VolumeDb, release.Pitch);
    }

    protected virtual void OnAdvanceStep() { }

    protected virtual void UpdateCasterPose() => ApplyDefaultCasterPose();

    protected void ApplyDefaultCasterPose()
    {
        if (_frames != null)
            PresentationStage.SetPresentationAttackFrame(_source.Token, _frames, ResolveCasterPose(),
                _source.Pose.Scale);
        else
        {
            float cast = Progress(0, ReleaseTime) * (1 - Progress(ContactTime, EndTime));
            _source.Pose.LeanAroundFeet(new Vector2(CastDirection.X, _timing.CasterLean.DirectionY).Normalized(),
                _timing.CasterLean.Angle * cast, _timing.CasterLean.Lift * cast,
                PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(_source.Token));
        }
    }

    protected virtual void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery) =>
        ApplyDefaultTargetHitFeedback(impact, result, token, pose, recovery);

    protected bool IsUnitStruck(BattleGroundImpactTarget result) => result is not null
        && (!result.HasAttackRoll || result.Hit)
        && (result.Damage > 0 || result.ShieldAbsorbed > 0
            || (!_timing.RecoilRequiresDamage && result.AppliedStatusIds.Count > 0));

    protected void ApplyDefaultTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        BattleGroundImpactRecoil recoil = _timing.Recoil;
        Vector2 direction = _timing.UseRadialRecoil ? RadialDirectionFromSource(impact) : CastDirection;
        float wave = MathF.Sin(Math.Min(1, recovery * recoil.Frequency) * MathF.PI);
        pose.LeanAroundFeet(new Vector2(direction.X * recoil.Sideways, 1).Normalized(),
            wave * recoil.Angle, wave * recoil.Lift, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose, recoil.Flash, wave * recoil.FlashStrength);
    }

    protected Vector2 RadialDirectionFromSource(BattleActionUnitSnapshot snapshot)
    {
        Vector2 away = (UnitGroundPosition(snapshot) - SourceGround).Normalized();
        return away == Vector2.Zero ? CastDirection : away;
    }

    protected virtual void OnUnitImpactApplied(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token) { }

    protected virtual (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact) => DescribeResult(hit, impact, _timing.IncludeStatusOnlyResultLabel);

    protected virtual void OnTargetImpacted(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact, Node2D token) { }

    protected virtual Vector2 BarrierCaptionPosition(BattleGroundBarrierContact barrier) =>
        PresentationStage.PresentationGroundPosition(barrier.ContactCoord, barrier.Height)
            - new Vector2(0, PresentationStage.PresentationTileWidth * .16f);

    protected virtual BattleGroundImpactShake? ResolveImpactShake(bool blocked) =>
        !blocked || _timing.ShakeWhenBlocked ? _timing.Shake : null;

    protected virtual void OnDisposing() { }

    protected virtual void OnDisposed() { }

    public void Advance(double delta)
    {
        if (!IsPlaying || !double.IsFinite(delta)) return;
        Elapsed += Math.Clamp(delta, 0, .04);
        if (!ReleaseReached && Elapsed >= ReleaseTime)
        {
            ReleaseReached = true;
            OnReleaseReached();
        }
        OnAdvanceStep();
        if (Fact.Released && !ImpactApplied && Elapsed >= ContactTime) ApplyImpact();
        UpdateVisuals();
        UpdateHitFeedback(Progress(ContactTime, EndTime));
        _shake.Update(Elapsed);
        Resources.ReapAudio();
        Stage = Elapsed < ReleaseTime ? BattleActionPresentationStage.Anticipation
            : Elapsed < ContactTime ? BattleActionPresentationStage.Strike
            : Elapsed < ContactTime + Profile.ImpactHoldSeconds ? BattleActionPresentationStage.Impact
            : BattleActionPresentationStage.Recovery;
        if (Elapsed >= EndTime) Dispose();
    }

    private void UpdateVisuals()
    {
        _source.Pose.Restore();
        UpdateCasterPose();
        SeekEffects(new BattleGroundImpactFrame((float)Elapsed, Progress(0, ReleaseTime), ReleaseReached,
            Progress(ReleaseTime, ContactTime), ImpactApplied, Progress(ContactTime, EndTime),
            Fact.Released ? Progress(ContactTime + Profile.ImpactHoldSeconds, EndTime)
                : Progress(ReleaseTime, EndTime)));
    }

    protected BattleUnitAttackPose ResolveCasterPose()
    {
        BattleGroundImpactCasterPose pose = _timing.CasterPose;
        double afterRelease = Elapsed - ReleaseTime;
        return Elapsed < ReleaseTime * pose.RaiseUntil ? BattleUnitAttackPose.Raise
            : Elapsed < ReleaseTime * pose.BackswingUntil ? BattleUnitAttackPose.Backswing
            : Elapsed < ReleaseTime ? BattleUnitAttackPose.Swing
            : afterRelease < pose.ContactFor ? BattleUnitAttackPose.Contact
            : afterRelease < pose.FollowThroughFor ? BattleUnitAttackPose.FollowThrough
            : afterRelease < pose.RetractFor ? BattleUnitAttackPose.Retract
            : afterRelease < pose.RecoverFor ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
    }

    private void UpdateHitFeedback(float recovery)
    {
        BattleGroundImpactRecoil recoil = _timing.Recoil;
        foreach (UnitVisual unit in _units.Values)
        {
            if (!ImpactApplied || !GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Caption?.Seek(recovery);
            if (unit == _source) continue;
            unit.Pose.Restore();
            UpdateTargetHitFeedback(unit.Impact, unit.Result, unit.Token, unit.Pose, recovery);
            if (!unit.Impact.IsAlive)
            {
                unit.Token.Visible = true;
                BattlePresentationHitFeedback.Fade(unit.Token, unit.Color,
                    Math.Clamp(recovery * recoil.DeathFadeRate, 0, 1));
            }
        }
        if (_timing.SeekBarrierCaptions)
            foreach (BattleDamageCaption caption in _barrierCaptions) caption.Seek(recovery);
    }

    private void ApplyImpact()
    {
        foreach (BattleBarrierPresentation contact in Fact.BarrierInteractions)
            PresentationStage.PresentBarrierContact(contact);
        ImpactApplied = true;
        foreach (UnitVisual unit in _units.Values)
        {
            unit.Pose.Restore();
            PresentationStage.SetPresentationPose(unit.Token, unit.Impact);
            PresentationStage.SetPresentationHealth(unit.Token, unit.Impact);
            unit.Token.Visible = unit.Impact.IsAlive || unit.Before.IsAlive;
            OnUnitImpactApplied(unit.Impact, unit.Result, unit.Token);
            unit.Pose.Capture();
            if (_timing.CountAllUnitsAsApplied) AppliedUnitCount++;
            if (_timing.CreateCaptionsInUnitOrder && unit.Result is { } unitHit)
            {
                if (!_timing.CountAllUnitsAsApplied) AppliedUnitCount++;
                CreateTargetCaption(unit, unitHit);
            }
        }
        if (!_timing.CreateCaptionsInUnitOrder)
        {
            foreach (BattleGroundImpactTarget hit in Fact.Targets)
            {
                if (!_units.TryGetValue(hit.TargetBefore.UnitId, out UnitVisual unit)) continue;
                if (!_timing.CountAllUnitsAsApplied) AppliedUnitCount++;
                CreateTargetCaption(unit, hit);
            }
        }
        PresentationStage.SetPresentationAttackFacing(_source.Token, _source.Impact, CastFacing);
        _source.Pose.Capture();
        IEnumerable<BattleGroundBarrierContact> barriers = _timing.DistinctBarrierCaptions
            ? Fact.BarrierContacts.DistinctBy(contact => contact.BarrierId)
            : Fact.BarrierContacts;
        foreach (BattleGroundBarrierContact barrier in barriers)
        {
            BattleDamageCaption caption = Resources.Add(BattleDamageCaption.Create(
                $"{PresentationName}Barrier{barrier.BarrierId}", "阻断",
                BarrierCaptionPosition(barrier)));
            if (_timing.SeekBarrierCaptions) _barrierCaptions.Add(caption);
            else caption.Seek(0);
        }
        bool blocked = Fact.AllowedCells.Count == 0;
        BattlePresentationSoundCue cue = blocked ? _timing.BlockedSound : _timing.ImpactSound;
        Resources.Play(blocked ? BattleAnimationSound.Blocked : BattleAnimationSound.Impact, cue.VolumeDb, cue.Pitch);
        if (ResolveImpactShake(blocked) is { } shake)
            _shake.Start(Elapsed, PresentationStage.PresentationTileWidth * shake.Strength
                * Profile.ShakeScale, shake.Wave);
    }

    private void CreateTargetCaption(UnitVisual unit, BattleGroundImpactTarget hit)
    {
        (string label, string details) = DescribeTargetResult(hit, unit.Impact);
        OnTargetImpacted(hit, unit.Impact, unit.Token);
        unit.Caption = Resources.Add(BattleDamageCaption.Create(
            $"{PresentationName}Result{unit.Before.UnitId}", label,
            PresentationStage.PresentationCaptionAnchor(unit.Token), details, hit.DamagePresentation));
    }

    protected static bool HasVisibleStatus(BattleGroundImpactTarget hit, BattleActionUnitSnapshot impact,
        StringName statusId) => hit != null && (!hit.HasAttackRoll || hit.Hit)
            && impact.IsAlive && hit.AppliedStatusIds.Contains(statusId)
            && impact.StatusVisuals?.Any(status => status.StatusId == statusId) == true;

    // A status counts only when it is still visible on the committed impact snapshot.
    internal static (string Label, string Details) DescribeResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact, bool includeStatusOnlyLabel = true)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        List<StringName> visibleStatuses = !missed && impact.IsAlive
            ? hit.AppliedStatusIds.Distinct()
                .Where(id => impact.StatusVisuals?.Any(status => status.StatusId == id) == true)
                .ToList()
            : new List<StringName>();
        string label = missed ? "未命中"
            : hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : includeStatusOnlyLabel && visibleStatuses.Count > 0 ? "生效"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (!missed && hit.Critical) details.Add("暴击");
        if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
            details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
        details.AddRange(visibleStatuses.Select(BattleStatusSemanticTable.GetDisplayLabel));
        return (label, string.Join(" · ", details));
    }

    protected float Progress(double start, double end) =>
        (float)Math.Clamp((Elapsed - start) / Math.Max(.001, end - start), 0, 1);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsPlaying = false;
        Stage = BattleActionPresentationStage.None;
        _shake.Dispose();
        OnDisposing();
        Resources.Dispose();
        _shaders.Clear();
        _materialLease?.Dispose();
        _materialLease = null;
        foreach (UnitVisual unit in _units.Values)
        {
            if (!GodotObject.IsInstanceValid(unit.Token)) continue;
            unit.Pose.Restore();
            unit.Token.Modulate = unit.Color;
            PresentationStage.SetPresentationPose(unit.Token, unit.After);
            PresentationStage.SetPresentationHealth(unit.Token, unit.After);
            unit.Token.Visible = unit.After.IsAlive;
        }
        OnDisposed();
    }
}
