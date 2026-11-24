using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A translucent winged sprite spirals above each committed cell, closes its
// wings for one cold flash, and falls away as inert crystal dust.
internal sealed class BattleFrostSpritePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_frost_sprite.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .66,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.28, .62, .20, .43, .65, .86),
        CasterLean = new(-.046f, -.012f),
        Recoil = new(2.7f, 0f, .012f, -.012f, new Color(.54f, 1.10f, 1.36f), .50f, 1.24f),
        ChargeSound = new(-7, 1.28f),
        ReleaseSound = new(-7, 1.30f),
        ImpactSound = new(-5, 1.32f),
        BlockedSound = new(-5, 1.04f),
        Shake = new(.007f, new BattlePresentationShake.Wave(.12, 293, 257, .18f, .82f, .24f)),
    };

    private readonly List<BattleFrostSpriteEffect> _ground = new();
    private readonly List<BattleFrostSpriteEffect> _barriers = new();
    private readonly BattleFrostSpriteEffect _casterEffect;
    private Texture2D _apparitionTexture;

    internal bool UsesFrostSpriteShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleFrostSpritePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.FrostSprite,
            BattleAnimationTemplateKind.FrostSprite, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            _apparitionTexture = EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>(
                "res://assets/main/battle/effects/frost_sprite_apparition.png");
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround).Length());
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float distance = (position - TargetGround).Length();
                float distanceRatio = maxDistance <= .01f ? 0 : distance / maxDistance;
                float variation = CoordinateVariation(cell.Coord);
                bool isPrimary = cell.Coord == fact.TargetCoord;
                float prominence = isPrimary ? 1 : .16f + (1 - distanceRatio) * .20f;
                float spiritScale = isPrimary ? 1.30f
                    : (.54f + (1 - distanceRatio) * .15f) * (.91f + variation * .17f);
                float delay = isPrimary ? 0 : distanceRatio * .24f + variation * .05f;
                _ground.Add(AddEffect(BattleFrostSpriteEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 4, cell.Coord.X * 181 + cell.Coord.Y * 241,
                    width * spiritScale, $"FrostSpriteCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"frost sprite {cell.Coord.X},{cell.Coord.Y}"),
                    prominence, isPrimary ? _apparitionTexture : null));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleFrostSpriteEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 191 + contact.TargetCoord.Y * 251, width,
                    $"FrostSpriteBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleFrostSpriteEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1511, stage.PresentationTileWidth * profile.EffectScale,
            "FrostSpriteCaster");
        BeginPlayback();
    }

    private static float CoordinateVariation(Vector2I coord)
    {
        uint value = unchecked((uint)(coord.X * 83492791 ^ coord.Y * 297121507));
        value ^= value >> 16; value *= 0x7feb352d; value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }

    private BattleFrostSpriteEffect AddEffect(BattleFrostSpriteEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null,
        float prominence = 0, Texture2D apparitionTexture = null)
    {
        var effect = Resources.Add(new BattleFrostSpriteEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleFrostSpriteEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material,
            prominence, apparitionTexture);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        if (AttackFrames != null)
        {
            double afterRelease = Elapsed - ReleaseTime;
            BattleUnitAttackPose pose = Elapsed < ReleaseTime * .28 ? BattleUnitAttackPose.Guard
                : Elapsed < ReleaseTime * .62 ? BattleUnitAttackPose.Raise
                : Elapsed < ReleaseTime ? BattleUnitAttackPose.Backswing
                : afterRelease < .20 ? BattleUnitAttackPose.Contact
                : afterRelease < .43 ? BattleUnitAttackPose.FollowThrough
                : afterRelease < .65 ? BattleUnitAttackPose.Retract
                : afterRelease < .86 ? BattleUnitAttackPose.Recover
                : BattleUnitAttackPose.ReturnGuard;
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, pose, SourcePose.Scale);
        }
        else
        {
            float cast = Progress(0, ReleaseTime) * (1 - Progress(ContactTime, EndTime));
            float sway = MathF.Sin((float)Elapsed * 8.5f) * .012f * cast;
            SourcePose.LeanAroundFeet(new Vector2(CastDirection.X, -1).Normalized(),
                -.046f * cast + sway, -.012f * cast,
                PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float chill = MathF.Sin(Math.Min(1, recovery * 2.7f) * MathF.PI);
        pose.LeanAroundFeet(Vector2.Up, MathF.Sin(recovery * 12f) * .012f * chill,
            -.012f * chill, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose, new Color(.54f, 1.10f, 1.36f), chill * .50f);
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleFrostSpriteEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleFrostSpriteEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
    }

    protected override void OnDisposing() => _apparitionTexture = null;
}
