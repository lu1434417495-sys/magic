using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The plasma consumes detached ground-impact facts. It never derives range,
// saves, damage, statuses, persistence, or barrier clipping.
internal sealed class BattleBallLightningPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_ball_lightning.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .44,
        CasterPose = new(.26, .69, .11, .30, .51, .72),
        CasterLean = new(-.065f, .019f),
        Recoil = new(3.0f, .07f, .021f, .008f, new Color(.42f, .82f, 1.18f), .42f, 1.24f),
        ChargeSound = new(-7, .82f),
        ReleaseSound = new(-7, .78f),
        ImpactSound = new(-6, .80f),
        BlockedSound = new(-6, .80f),
        Shake = new(.007f, new BattlePresentationShake.Wave(.14, 142, 117, .24f, .92f, .38f)),
    };

    private readonly List<BattleBallLightningEffect> _ground = new();
    private readonly List<BattleBallLightningEffect> _barrierEffects = new();
    private readonly BattleBallLightningEffect _casterEffect;
    private readonly BattleBallLightningEffect _projectileEffect;
    private Vector2 _projectileLaunchPoint;
    private bool _projectileLaunchCaptured;

    internal bool UsesPlasmaShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
    internal bool ProjectileLaunchCaptured => _projectileLaunchCaptured;
    internal Vector2 ProjectileLaunchPoint => _projectileLaunchPoint;

    internal BattleBallLightningPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.BallLightning,
            BattleAnimationTemplateKind.BallLightning, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                bool affectedTarget = fact.Targets.Any(target =>
                    cell.Coord.X >= target.TargetBefore.Anchor.X
                    && cell.Coord.Y >= target.TargetBefore.Anchor.Y
                    && cell.Coord.X < target.TargetBefore.Anchor.X + target.TargetBefore.Footprint.X
                    && cell.Coord.Y < target.TargetBefore.Anchor.Y + target.TargetBefore.Footprint.Y);
                float contactIntensity = affectedTarget ? 1f
                    : cell.Coord == fact.TargetCoord ? .34f : 0f;
                _ground.Add(AddEffect(BattleBallLightningEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"BallLightningCell{cell.Coord.X}_{cell.Coord.Y}",
                    intensity: contactIntensity));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleBallLightningEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"BallLightningBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleBallLightningEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "BallLightningCaster");
        if (fact.Released)
            _projectileEffect = AddEffect(BattleBallLightningEffectKind.Projectile,
                SourceGround - new Vector2(0, stage.PresentationTileWidth * .16f),
                stage.PresentationDepth(fact.TargetCoord) + 5, 1201,
                stage.PresentationTileWidth * Math.Max(1, profile.EffectScale),
                "BallLightningProjectile",
                OwnShaderMaterial(ShaderPath, "ball lightning plasma projectile"));
        BeginPlayback();
    }

    private BattleBallLightningEffect AddEffect(BattleBallLightningEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial plasmaMaterial = null,
        float intensity = 1)
    {
        var effect = Resources.Add(new BattleBallLightningEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind is BattleBallLightningEffectKind.Caster
                or BattleBallLightningEffectKind.Projectile ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, plasmaMaterial, intensity);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        if (Fact.Released && frame.Released && !_projectileLaunchCaptured)
        {
            _projectileLaunchPoint = CasterCastPoint();
            _projectileLaunchCaptured = true;
        }
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        if (_projectileEffect != null)
        {
            Vector2 endpoint = TargetGround
                - new Vector2(0, PresentationStage.PresentationTileWidth * .16f);
            Vector2 launch = _projectileLaunchCaptured
                ? _projectileLaunchPoint : _projectileEffect.Position;
            float momentum = 1 - MathF.Pow(1 - frame.Travel, 1.72f);
            Vector2 tangent = new(-CastDirection.Y, CastDirection.X);
            float side = MathF.Sign(CastDirection.X == 0 ? CastDirection.Y : CastDirection.X);
            Vector2 control = launch.Lerp(endpoint, .46f)
                - new Vector2(0, PresentationStage.PresentationTileWidth * .56f)
                + tangent * side * PresentationStage.PresentationTileWidth * .17f;
            Vector2 first = launch.Lerp(control, momentum);
            Vector2 second = control.Lerp(endpoint, momentum);
            _projectileEffect.Position = first.Lerp(second, momentum);
            _projectileEffect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        }
        foreach (BattleBallLightningEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleBallLightningEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
    }

    protected override (string Label, string Details) DescribeTargetResult(
        BattleGroundImpactTarget hit, BattleActionUnitSnapshot impact)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        string label = missed ? "未命中"
            : hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (!missed && hit.Critical) details.Add("暴击");
        if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
            details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded)
            details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
        if (HasVisibleStatus(hit, impact, (StringName)"shocked"))
            details.Add("感电");
        return (label, string.Join(" · ", details));
    }
}
