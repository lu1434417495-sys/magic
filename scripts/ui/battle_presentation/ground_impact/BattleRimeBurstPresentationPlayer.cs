using System;
using System.Collections.Generic;
using Godot;

// Ground fog consumes one committed ground contact. It never derives range,
// saves, damage, status application, or barrier clipping.
internal sealed class BattleRimeBurstPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_rime_burst.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .30,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.27, .68, .10, .28, .46, .66),
        CasterLean = new(-.06f, .018f),
        Recoil = new(3.2f, .10f, .025f, .009f, new Color(.72f, 1.06f, 1.16f), .43f, 1.35f),
        ChargeSound = new(-6),
        ReleaseSound = new(-6),
        ImpactSound = new(-5),
        BlockedSound = new(-5),
        Shake = new(.009f, new(.12, 158, 131, .22f, 1.0f, .40f)),
    };

    private readonly List<BattleRimeBurstEffect> _ground = new();
    private readonly List<BattleRimeBurstEffect> _barrierEffects = new();
    private readonly BattleRimeBurstEffect _casterEffect;

    internal int GroundEffectCount => _ground.Count;

    internal BattleRimeBurstPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.RimeBurst,
            BattleAnimationTemplateKind.RimeBurst, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.16f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleRimeBurstEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 79 + cell.Coord.Y * 137, width,
                    $"RimeBurstCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"rime fog {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleRimeBurstEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 83 + contact.TargetCoord.Y * 127, width,
                    $"RimeBurstBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleRimeBurstEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 941, stage.PresentationTileWidth * profile.EffectScale,
            "RimeBurstCaster");
        BeginPlayback();
    }

    private BattleRimeBurstEffect AddEffect(BattleRimeBurstEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial fogMaterial = null)
    {
        var effect = Resources.Add(new BattleRimeBurstEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleRimeBurstEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, fogMaterial);
        return effect;
    }

    protected override void OnAdvanceStep()
    {
        if (Fact.Released && !ImpactApplied && Elapsed >= ContactTime)
            PresentationStage.PresentTerrainFields(Fact.TerrainFieldsAfter);
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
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
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
        if (HasVisibleStatus(hit, impact, "slow")) details.Add("减速");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleRimeBurstEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleRimeBurstEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
