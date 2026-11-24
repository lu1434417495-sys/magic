using System;
using System.Collections.Generic;
using Godot;

// The flame consumes detached ground-impact facts. It never derives range,
// saves, damage, statuses, persistence, or barrier clipping.
internal sealed class BattleSunflareBombPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .44,
        CasterPose = new(.26, .69, .11, .30, .51, .72),
        CasterLean = new(-.065f, .019f),
        Recoil = new(3.0f, .07f, .021f, .008f, new Color(1.16f, .72f, .20f), .42f, 1.24f),
        ChargeSound = new(-7, .82f),
        ReleaseSound = new(-7, .78f),
        ImpactSound = new(-6, .80f),
        BlockedSound = new(-6, .80f),
        Shake = new(.007f, new(.14, 142, 117, .24f, .92f, .38f)),
    };

    private readonly List<BattleSunflareBombEffect> _ground = new();
    private readonly List<BattleSunflareBombEffect> _barrierEffects = new();
    private readonly BattleSunflareBombEffect _casterEffect;
    private readonly BattleSunflareBombEffect _projectileEffect;
    private Vector2 _projectileLaunchPoint;
    private bool _projectileLaunchCaptured;

    internal bool UsesFlameShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
    internal bool ProjectileLaunchCaptured => _projectileLaunchCaptured;
    internal Vector2 ProjectileLaunchPoint => _projectileLaunchPoint;

    internal BattleSunflareBombPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.SunflareBomb,
            BattleAnimationTemplateKind.SunflareBomb, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleSunflareBombEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"SunflareBombCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial("res://assets/shaders/battle_sunflare_bomb.gdshader",
                        $"sunflare bomb volume {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
                _barrierEffects.Add(AddEffect(BattleSunflareBombEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"SunflareBombBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
        }
        _casterEffect = AddEffect(BattleSunflareBombEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "SunflareBombCaster");
        if (fact.Released)
            _projectileEffect = AddEffect(BattleSunflareBombEffectKind.Projectile,
                SourceGround - new Vector2(0, stage.PresentationTileWidth * .16f),
                stage.PresentationDepth(fact.TargetCoord) + 5, 1201,
                stage.PresentationTileWidth * profile.EffectScale, "SunflareBombProjectile");
        BeginPlayback();
    }

    private BattleSunflareBombEffect AddEffect(BattleSunflareBombEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial flameMaterial = null)
    {
        var effect = Resources.Add(new BattleSunflareBombEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind is BattleSunflareBombEffectKind.Caster
                or BattleSunflareBombEffectKind.Projectile ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, flameMaterial);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        if (Fact.Released && f.Released && !_projectileLaunchCaptured)
        {
            _projectileLaunchPoint = CasterCastPoint();
            _projectileLaunchCaptured = true;
        }
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, f.Fade);
        if (_projectileEffect != null)
        {
            float easedTravel = f.Travel * f.Travel * (3 - 2 * f.Travel);
            Vector2 endpoint = TargetGround
                - new Vector2(0, PresentationStage.PresentationTileWidth * .16f);
            Vector2 launch = _projectileLaunchCaptured
                ? _projectileLaunchPoint : _projectileEffect.Position;
            _projectileEffect.Position = launch.Lerp(endpoint, easedTravel)
                - new Vector2(0, PresentationStage.PresentationTileWidth
                    * MathF.Sin(f.Travel * MathF.PI) * .09f);
            _projectileEffect.Seek(f.Time, f.Gather, f.Released, f.Travel,
                f.Contact, f.Impact, f.Fade);
        }
        foreach (BattleSunflareBombEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleSunflareBombEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }
}
