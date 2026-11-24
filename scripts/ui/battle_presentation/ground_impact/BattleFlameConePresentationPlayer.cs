using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A single committed ground contact; the expanding fan is presentation only.
internal sealed class BattleFlameConePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .44,
        FizzleRecoverySeconds = .22,
        AttackFrameMode = BattleGroundImpactAttackFrameMode.CastPoint,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.40, 1, 0, .10, .22, .34),
        CasterLean = new(.18f, .055f),
        Recoil = new(1, 0, 0, 0, new Color(1.45f, .89f, .56f), .67f, 1.5f),
        ChargeSound = new(-3),
        ReleaseSound = new(-4),
        ImpactSound = new(-4),
        BlockedSound = new(-4),
        Shake = new(.012f, new(.11, 170, 137, .2f, 1.1f, .42f)),
    };

    private readonly Texture2D _atlas;
    private readonly List<BattleFlameConeEffect> _ground = new();
    private readonly List<BattleFlameConeEffect> _barrierEffects = new();
    private readonly List<BattleFlameConeEffect> _clings = new();
    private readonly BattleFlameCastArt _flameArt;
    private readonly BattleFlameConeEffect _palms;
    private readonly BattleFlameConeEffect _throat;
    private readonly Vector2 _throatEnd;
    private readonly double _emitAt;
    private bool _emitted;

    internal bool UsesCastPoses => _flameArt != null || UsesAttackPoses;
    internal int GroundEffectCount => _ground.Count;

    internal BattleFlameConePresentationPlayer(IBattlePresentationStage stage, BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile, BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.FlameCone,
            BattleAnimationTemplateKind.FlameCone, Timing)
    {
        _atlas = BattleAnimationProfiles.ResolveValidatedAtlas("flame_cone", profile);
        _flameArt = BattleFlameCastArt.TryCreate(fact.SourceBefore, CastFacing, SourceToken);
        _emitAt = ReleaseTime + .16 * profile.FlightTimeScale;

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1f);
        float farthest = width;
        foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            farthest = Math.Max(farthest,
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - SourceGround).Length());
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 flow = position - SourceGround;
                _ground.Add(AddEffect(BattleFlameConeEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 1, cell.Coord.X * 73 + cell.Coord.Y * 131,
                    CastDirection, flow.Length() / farthest, width));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                Vector2 position = stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                _barrierEffects.Add(AddEffect(BattleFlameConeEffectKind.Barrier, position,
                    stage.PresentationDepth(contact.ContactCoord) + 2,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113,
                    CastDirection, 0, width));
            }
        }
        Vector2 palmsPosition = PalmMidpoint();
        _palms = AddEffect(BattleFlameConeEffectKind.Palms, palmsPosition,
            SourceToken.ZIndex + 2, 917, CastDirection, 0,
            stage.PresentationTileWidth * profile.EffectScale);
        BattleGroundImpactCell firstCell = fact.AllowedCells.FirstOrDefault(cell => cell.Coord == fact.TargetCoord);
        BattleGroundBarrierContact firstBarrier = fact.BarrierContacts
            .OrderBy(contact => contact.ContactCoord.DistanceSquaredTo(SourceCoord)).FirstOrDefault();
        if (fact.Released && (firstCell != null || firstBarrier != null))
        {
            _throatEnd = firstCell != null
                ? stage.PresentationGroundPosition(firstCell.Coord, firstCell.Height)
                : stage.PresentationGroundPosition(firstBarrier.ContactCoord, firstBarrier.Height);
            _throat = AddEffect(BattleFlameConeEffectKind.Throat, palmsPosition,
                SourceToken.ZIndex + 1, 919, CastDirection, 0, stage.PresentationTileWidth);
        }
        BeginPlayback();
    }

    private BattleFlameConeEffect AddEffect(BattleFlameConeEffectKind kind, Vector2 position,
        int depth, int seed, Vector2 direction, float distance, float width)
    {
        var effect = Resources.Add(new BattleFlameConeEffect
        {
            Name = $"FlameCone{kind}{seed}", Position = position, ZIndex = depth,
        });
        effect.Configure(kind, _atlas, width, Profile.EffectTint, seed, direction, distance);
        return effect;
    }

    protected override void OnReleaseReached()
    {
        if (!Fact.Released) Resources.Play(BattleAnimationSound.Fizzle, -4);
    }

    protected override void OnAdvanceStep()
    {
        if (Fact.Released && !_emitted && Elapsed >= _emitAt)
        {
            _emitted = true;
            Resources.Play(BattleAnimationSound.Flight, -5);
        }
    }

    private (BattleUnitAttackPose Pose, int ArtPose) ResolveFlamePose()
    {
        var pose = Elapsed < ReleaseTime * .40 ? BattleUnitAttackPose.Raise
            : Elapsed < ReleaseTime ? BattleUnitAttackPose.Backswing
            : Elapsed < _emitAt ? BattleUnitAttackPose.Swing
            : Elapsed < ContactTime + .10 ? BattleUnitAttackPose.Contact
            : Elapsed < ContactTime + .22 ? BattleUnitAttackPose.FollowThrough
            : Elapsed < ContactTime + .34 ? BattleUnitAttackPose.Retract
            : Elapsed < ContactTime + .43 ? BattleUnitAttackPose.Recover
            : BattleUnitAttackPose.ReturnGuard;
        int artPose = pose is BattleUnitAttackPose.Raise or BattleUnitAttackPose.Backswing ? 0
            : pose is BattleUnitAttackPose.Swing or BattleUnitAttackPose.Contact or BattleUnitAttackPose.FollowThrough ? 1 : 2;
        return (pose, artPose);
    }

    protected override void UpdateCasterPose()
    {
        (BattleUnitAttackPose pose, int artPose) = ResolveFlamePose();
        if (_flameArt != null)
            _flameArt.SetPose(SourceToken, artPose, SourcePose.Scale, PresentationStage.PresentationGroundBias);
        else if (AttackFrames != null)
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, pose, SourcePose.Scale);
        else
        {
            // Unsupported appearances retain their own body and still visibly brace and thrust.
            float thrust = Progress(ReleaseTime, _emitAt) * (1 - Progress(ContactTime + .10, EndTime));
            SourcePose.LeanAroundFeet(CastDirection, .18f * thrust - .07f * Progress(0, ReleaseTime),
                .055f * thrust, PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
        BattlePresentationHitFeedback.Flash(SourcePose, new Color(1.28f, .82f, .43f),
            Elapsed < ReleaseTime ? Progress(0, ReleaseTime) * .22f
            : Math.Max(0, 1 - (float)(Elapsed - ReleaseTime) / .35f) * .28f);
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (result?.Damage > 0 || result?.ShieldAbsorbed > 0)
            BattlePresentationHitFeedback.Flash(pose, new Color(1.45f, .89f, .56f),
                MathF.Exp(-recovery * 11) * .67f);
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        string label = hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add("豁免成功·半伤");
        if (hit.BurningApplied) details.Add("灼烧");
        return (label, string.Join(" · ", details));
    }

    protected override void OnTargetImpacted(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact, Node2D token)
    {
        bool burningVisible = hit.BurningApplied && impact.IsAlive
            && impact.StatusVisuals?.Any(s => s.StatusId == "burning") == true;
        if (burningVisible)
        {
            Vector2 foot = PresentationStage.PresentationPosition(impact) + PresentationStage.PresentationGroundBias;
            _clings.Add(AddEffect(BattleFlameConeEffectKind.Cling, foot,
                token.ZIndex + 1, impact.Anchor.X * 31 + impact.Anchor.Y * 17,
                CastDirection, (float)Elapsed, PresentationStage.PresentationTileWidth * .55f));
        }
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        (_, int artPose) = ResolveFlamePose();
        Vector2 leftHand = Vector2.Zero, rightHand = Vector2.Zero;
        if (_flameArt?.TryGetHandPoints(SourceToken, artPose, out leftHand, out rightHand) != true)
        {
            Vector2 center = PalmMidpoint();
            Vector2 normal = new(-CastDirection.Y, CastDirection.X);
            leftHand = center - normal * PresentationStage.PresentationTileWidth * .018f;
            rightHand = center + normal * PresentationStage.PresentationTileWidth * .018f;
        }
        _palms.Position = (leftHand + rightHand) * .5f;
        _palms.SetHandOffsets(leftHand - _palms.Position, rightHand - _palms.Position);
        if (_throat != null)
        {
            _throat.Position = _palms.Position;
            _throat.SetSpan(_throatEnd - _throat.Position);
        }
        float thrustProgress = Progress(ReleaseTime, _emitAt);
        float flow = Progress(_emitAt, ContactTime);
        _palms.Seek(f.Time, f.Gather, thrustProgress, _emitted, flow, f.Contact, f.Fade);
        _throat?.Seek(f.Time, f.Gather, thrustProgress, _emitted, flow, f.Contact, f.Fade);
        foreach (BattleFlameConeEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, thrustProgress, _emitted, flow, f.Contact, f.Fade);
        foreach (BattleFlameConeEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, thrustProgress, _emitted, flow, f.Contact, f.Fade);
        foreach (BattleFlameConeEffect effect in _clings)
            effect.Seek(f.Time, f.Gather, thrustProgress, _emitted, flow, f.Contact, f.Fade);
    }

    private Vector2 PalmMidpoint()
    {
        Vector2 chest = SourceToken.Position + PresentationStage.PresentationBodyCenter(SourceToken);
        Vector2? authored = PresentationStage.PresentationCastPoint(SourceToken);
        if (_flameArt != null && authored is Vector2 pairedHands) return pairedHands;
        // Generic mage art marks the staff tip. Blend toward that point only during
        // the thrust so the two generated palms stay near the hands, not the crystal.
        Vector2 midpoint = authored is Vector2 cast
            ? chest.Lerp(cast, .35f * Progress(ReleaseTime, _emitAt)) : chest;
        return midpoint + CastDirection * PresentationStage.PresentationTileWidth * .055f;
    }

    protected override void OnDisposed() => _flameArt?.Dispose();
}
