using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Presents the frozen target-centred line as an inward-folding void rupture and a
// single committed contact. The rift is transient and owns no terrain state.
internal sealed class BattleVoidSpikePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_void_spike.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .36,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.38, .78, .08, .18, .36, .58),
        CasterLean = new(-.052f, .012f),
        Recoil = new(3.0f, -.05f, .018f, .006f, new Color(.50f, .18f, .82f), .46f, 1.30f),
        ChargeSound = new(-7, .78f),
        ReleaseSound = new(-7, .72f),
        ImpactSound = new(-7, .74f),
        BlockedSound = new(-7, .62f),
        Shake = new(.008f, new BattlePresentationShake.Wave(.16, 337, 281, .14f, .82f, .26f)),
    };

    private readonly List<BattleVoidSpikeEffect> _ground = new();
    private readonly List<BattleVoidSpikeEffect> _barriers = new();
    private readonly BattleVoidSpikeEffect _casterEffect;

    internal bool UsesVoidShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleVoidSpikePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.VoidSpike,
            BattleAnimationTemplateKind.VoidSpike, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.18f);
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
                _ground.Add(AddEffect(BattleVoidSpikeEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 127 + cell.Coord.Y * 181, width,
                    $"VoidSpikeCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"void spike {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleVoidSpikeEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 131 + contact.TargetCoord.Y * 191, width,
                    $"VoidSpikeBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleVoidSpikeEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "VoidSpikeCaster");
        BeginPlayback();
    }

    private BattleVoidSpikeEffect AddEffect(BattleVoidSpikeEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleVoidSpikeEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleVoidSpikeEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleVoidSpikeEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleVoidSpikeEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
