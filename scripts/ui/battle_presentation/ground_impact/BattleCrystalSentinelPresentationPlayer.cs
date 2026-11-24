using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Raises a half-body crystal guard on each committed cell for one shield slam.
// The silhouette sinks back into the ground during the same action.
internal sealed class BattleCrystalSentinelPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_crystal_sentinel.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .62,
        FizzleRecoverySeconds = .26,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.38, .72, .28, .48, .68, .88),
        CasterLean = new(.018f, .044f, 1f),
        Recoil = new(2.6f, 0f, .012f, .052f, new Color(.40f, .96f, 1.26f), .44f, 1.22f),
        ChargeSound = new(-7, .74f),
        ReleaseSound = new(-6, .72f),
        ImpactSound = new(-3, .62f),
        BlockedSound = new(-3, .68f),
        Shake = new(.016f, new BattlePresentationShake.Wave(.20, 87, 71, .32f, 1.10f, .52f)),
    };

    private readonly List<BattleCrystalSentinelEffect> _ground = new();
    private readonly List<BattleCrystalSentinelEffect> _barriers = new();
    private readonly BattleCrystalSentinelEffect _casterEffect;

    internal bool UsesCrystalSentinelShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleCrystalSentinelPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.CrystalSentinel,
            BattleAnimationTemplateKind.CrystalSentinel, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround).Length());
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0
                    : (position - TargetGround).Length() / maxDistance * .28f;
                _ground.Add(AddEffect(BattleCrystalSentinelEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 163 + cell.Coord.Y * 227, width,
                    $"CrystalSentinelCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"crystal sentinel {cell.Coord.X},{cell.Coord.Y}"),
                    cell.Coord == fact.TargetCoord ? 1f : 0f));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleCrystalSentinelEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 167 + contact.TargetCoord.Y * 229, width,
                    $"CrystalSentinelBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleCrystalSentinelEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1301, stage.PresentationTileWidth * profile.EffectScale,
            "CrystalSentinelCaster");
        BeginPlayback();
    }

    private BattleCrystalSentinelEffect AddEffect(BattleCrystalSentinelEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null, float primaryWeight = 1)
    {
        var effect = Resources.Add(new BattleCrystalSentinelEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleCrystalSentinelEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material, primaryWeight);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        if (AttackFrames != null)
        {
            double afterRelease = Elapsed - ReleaseTime;
            BattleUnitAttackPose pose = Elapsed < ReleaseTime * .38 ? BattleUnitAttackPose.Guard
                : Elapsed < ReleaseTime * .72 ? BattleUnitAttackPose.Raise
                : Elapsed < ReleaseTime ? BattleUnitAttackPose.Backswing
                : afterRelease < .28 ? BattleUnitAttackPose.Swing
                : afterRelease < .48 ? BattleUnitAttackPose.Contact
                : afterRelease < .68 ? BattleUnitAttackPose.Retract
                : afterRelease < .88 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard;
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, pose, SourcePose.Scale);
        }
        else
        {
            float cast = Progress(0, ReleaseTime) * (1 - Progress(ContactTime, EndTime));
            SourcePose.LeanAroundFeet(Vector2.Down, .018f * cast, .044f * cast,
                PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float crush = MathF.Sin(Math.Min(1, recovery * 2.6f) * MathF.PI);
        pose.LeanAroundFeet(Vector2.Down, .012f * crush, .052f * crush,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose, new Color(.40f, .96f, 1.26f), crush * .44f);
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleCrystalSentinelEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleCrystalSentinelEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
    }
}
