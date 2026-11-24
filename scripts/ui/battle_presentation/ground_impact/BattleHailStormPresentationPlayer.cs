using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Decorative stones share one committed ground contact. This player never
// derives range, saves, damage, status application, or barrier clipping.
internal sealed class BattleHailStormPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_hail_cloud.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .62,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.28, .72, .13, .32, .50, .68),
        CasterLean = new(-.065f, .022f),
        Recoil = new(3.4f, .18f, .032f, .014f, new Color(.72f, 1.12f, 1.24f), .48f, 1.45f),
        ChargeSound = new(-5),
        ReleaseSound = new(-5),
        ImpactSound = new(-4),
        BlockedSound = new(-4),
        Shake = new(.014f, new(.14, 172, 139, .2f, 1.1f, .48f)),
    };

    private readonly List<BattleHailStormEffect> _ground = new();
    private readonly List<BattleHailStormEffect> _barrierEffects = new();
    private readonly BattleHailStormEffect _casterEffect;
    private readonly BattleHailStormCanopy _canopy;
    private ShaderMaterial _canopyMaterial;

    internal int GroundEffectCount => _ground.Count;

    internal BattleHailStormPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.HailStorm,
            BattleAnimationTemplateKind.HailStorm, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                BattleHailStormEffect effect = AddEffect(BattleHailStormEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 73 + cell.Coord.Y * 131, width,
                    $"HailStormCell{cell.Coord.X}_{cell.Coord.Y}");
                effect.ConfigureRainBand(cell.Coord - fact.TargetCoord);
                _ground.Add(effect);
                TrackVisualCell(cell.Coord);
            }
            if (fact.AllowedCells.Count > 0)
            {
                Vector2[] groundPoints = fact.AllowedCells.Select(cell =>
                    stage.PresentationGroundPosition(cell.Coord, cell.Height)).ToArray();
                Vector2 minimum = new(groundPoints.Min(point => point.X), groundPoints.Min(point => point.Y));
                Vector2 maximum = new(groundPoints.Max(point => point.X), groundPoints.Max(point => point.Y));
                _canopyMaterial = OwnShaderMaterial(ShaderPath, "shared hail canopy");
                _canopy = Resources.Add(new BattleHailStormCanopy
                {
                    Name = "HailStormCanopy",
                    Position = new Vector2((minimum.X + maximum.X) * .5f,
                        minimum.Y - stage.PresentationTileWidth * 1.22f),
                    ZIndex = stage.PresentationDepth(fact.TargetCoord) + 5,
                    Material = _canopyMaterial,
                });
                _canopy.Configure(new Vector2(maximum.X - minimum.X + stage.PresentationTileWidth * .90f,
                    stage.PresentationTileWidth * 1.35f));
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleHailStormEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width,
                    $"HailStormBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleHailStormEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 917, stage.PresentationTileWidth * profile.EffectScale,
            "HailStormCaster");
        BeginPlayback();
    }

    private BattleHailStormEffect AddEffect(BattleHailStormEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name)
    {
        var effect = Resources.Add(new BattleHailStormEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleHailStormEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection);
        return effect;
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
        if (_canopyMaterial != null)
        {
            _canopyMaterial.SetShaderParameter("elapsed", frame.Time);
            _canopyMaterial.SetShaderParameter("formation", frame.Gather);
            _canopyMaterial.SetShaderParameter("fall", frame.Travel);
            _canopyMaterial.SetShaderParameter("contact", frame.Contact ? frame.Impact : 0f);
            _canopyMaterial.SetShaderParameter("released", frame.Contact);
        }
        foreach (BattleHailStormEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleHailStormEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }

    protected override void OnDisposing()
    {
        if (GodotObject.IsInstanceValid(_canopy)) _canopy.Material = null;
        _canopyMaterial = null;
    }
}

// One organic overhead mass, owned and seeked by the cast rather than tiled.
internal partial class BattleHailStormCanopy : Node2D
{
    private Vector2 _size;
    internal void Configure(Vector2 size)
    {
        _size = size;
        if (Material is ShaderMaterial material) material.SetShaderParameter("cloud_size", size);
        QueueRedraw();
    }
    public override void _Draw()
    {
        Vector2 half = _size * .5f;
        DrawPolygon(new[] { -half, new Vector2(half.X, -half.Y), half, new Vector2(-half.X, half.Y) },
            new[] { Colors.White }, new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down });
    }
}
