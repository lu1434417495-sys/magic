using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Presents the frozen target-centred line as sequential ice growth and a
// single shattering contact. The edge is transient and owns no terrain state.
internal sealed class BattleGlacierEdgePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_glacier_edge.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .42,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.25, .64, .12, .30, .50, .70),
        CasterLean = new(-.072f, .022f),
        Recoil = new(3.0f, .10f, .040f, .014f, new Color(.62f, 1.14f, 1.38f), .52f, 1.30f),
        ChargeSound = new(-6, 1.02f),
        ReleaseSound = new(-5, 1.02f),
        ImpactSound = new(-4, .96f),
        BlockedSound = new(-4, 1.02f),
        Shake = new(.017f, new BattlePresentationShake.Wave(.14, 227, 181, .17f, 1.14f, .48f)),
    };

    private readonly List<BattleGlacierEdgeEffect> _ground = new();
    private readonly List<BattleGlacierEdgeEffect> _barriers = new();
    private readonly BattleGlacierEdgeEffect _casterEffect;

    internal bool UsesIceShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleGlacierEdgePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.GlacierEdge,
            BattleAnimationTemplateKind.GlacierEdge, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.16f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                MathF.Abs((stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround).Dot(CastDirection)));
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0
                    : MathF.Abs((position - TargetGround).Dot(CastDirection)) / maxDistance * .50f;
                _ground.Add(AddEffect(BattleGlacierEdgeEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 127 + cell.Coord.Y * 181, width,
                    $"GlacierEdgeCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"glacier edge {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleGlacierEdgeEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 131 + contact.TargetCoord.Y * 191, width,
                    $"GlacierEdgeBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleGlacierEdgeEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "GlacierEdgeCaster");
        BeginPlayback();
    }

    private BattleGlacierEdgeEffect AddEffect(BattleGlacierEdgeEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleGlacierEdgeEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleGlacierEdgeEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleGlacierEdgeEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleGlacierEdgeEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
