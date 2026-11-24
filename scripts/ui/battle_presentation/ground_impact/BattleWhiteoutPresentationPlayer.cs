using System;
using System.Collections.Generic;
using Godot;

// Consumes one committed Whiteout ground impact. It never derives area, saves,
// damage, slow, or terrain state from the decorative storm.
internal sealed class BattleWhiteoutPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_whiteout.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .34,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.25, .66, .12, .32, .52, .72),
        CasterLean = new(-.065f, .020f),
        Recoil = new(3.1f, .12f, .028f, .009f, new Color(.70f, .94f, 1.15f), .43f, 1.35f),
        ChargeSound = new(-6),
        ReleaseSound = new(-6),
        ImpactSound = new(-5),
        BlockedSound = new(-5),
        Shake = new(.009f, new(.12, 167, 139, .24f, 1.0f, .42f)),
    };

    private readonly List<BattleWhiteoutEffect> _ground = new();
    private readonly List<BattleWhiteoutEffect> _barriers = new();
    private readonly BattleWhiteoutEffect _casterEffect;
    private readonly Vector2 _wind;

    internal bool UsesSnowShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleWhiteoutPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.Whiteout,
            BattleAnimationTemplateKind.Whiteout, Timing)
    {
        _wind = (CastDirection + Vector2.Up * .16f).Normalized();

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.18f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            float[] positions = new float[fact.AllowedCells.Count];
            for (int index = 0; index < fact.AllowedCells.Count; index++)
            {
                BattleGroundImpactCell cell = fact.AllowedCells[index];
                positions[index] = (stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround).Dot(_wind);
            }
            float minimum = positions.Length == 0 ? 0 : float.PositiveInfinity;
            float maximum = positions.Length == 0 ? 0 : float.NegativeInfinity;
            foreach (float pos in positions)
            {
                if (pos < minimum) minimum = pos;
                if (pos > maximum) maximum = pos;
            }
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                BattleWhiteoutEffect effect = AddEffect(BattleWhiteoutEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"WhiteoutCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"whiteout volume {cell.Coord.X},{cell.Coord.Y}"));
                effect.ConfigureSweep(TargetGround, minimum, maximum, stage.PresentationTileWidth);
                _ground.Add(effect);
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleWhiteoutEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 131, width,
                    $"WhiteoutBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleWhiteoutEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 967, stage.PresentationTileWidth * profile.EffectScale,
            "WhiteoutCaster");
        BeginPlayback();
    }

    private BattleWhiteoutEffect AddEffect(BattleWhiteoutEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial volumeMaterial = null)
    {
        var effect = Resources.Add(new BattleWhiteoutEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleWhiteoutEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, _wind, volumeMaterial);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        if (AttackFrames != null)
        {
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, ResolveCasterPose(),
                SourcePose.Scale);
            float sweep = MathF.Sin(Progress(ReleaseTime * .66, ContactTime) * MathF.PI)
                * (1 - Progress(ContactTime, EndTime));
            SourcePose.LeanAroundFeet(new Vector2(_wind.X, -.4f).Normalized(),
                sweep * .045f, sweep * .006f, PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
        else
        {
            float cast = Progress(0, ReleaseTime) * (1 - Progress(ContactTime, EndTime));
            SourcePose.LeanAroundFeet(new Vector2(_wind.X, -1).Normalized(),
                -.065f * cast, .020f * cast, PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float recoil = MathF.Sin(Math.Min(1, recovery * 3.1f) * MathF.PI);
        pose.LeanAroundFeet(new Vector2(_wind.X * .12f, 1).Normalized(),
            recoil * .028f, recoil * .009f, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose, new Color(.70f, .94f, 1.15f), recoil * .43f);
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        string label = missed ? "未命中" : hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (!missed && hit.Critical) details.Add("暴击");
        if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
            details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "体质豁免成功·半伤" : "体质豁免成功");
        if (!missed && HasVisibleStatus(hit, impact, "slow")) details.Add("减速");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleWhiteoutEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleWhiteoutEffect effect in _barriers)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }
}
