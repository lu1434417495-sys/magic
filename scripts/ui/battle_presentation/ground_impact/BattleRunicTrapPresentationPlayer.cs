using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Weaves gold runes on committed cells, closes them onto the target centre,
// and shatters at the frozen contact. It leaves no waiting trap marker.
internal sealed class BattleRunicTrapPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_runic_trap.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .42,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.32, .76, .14, .34, .56, .78),
        CasterLean = new(-.060f, .016f),
        Recoil = new(3.0f, .10f, .028f, .010f, new Color(1.22f, .78f, .20f), .42f, 1.30f),
        ChargeSound = new(-6, .96f),
        ReleaseSound = new(-5, 1.02f),
        ImpactSound = new(-4, 1.08f),
        BlockedSound = new(-4, .88f),
        Shake = new(.008f, new BattlePresentationShake.Wave(.11, 271, 229, .16f, .86f, .30f)),
    };

    private readonly List<BattleRunicTrapEffect> _ground = new();
    private readonly List<BattleRunicTrapEffect> _barriers = new();
    private readonly BattleRunicTrapEffect _casterEffect;

    internal bool UsesRunicShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleRunicTrapPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.RunicTrap,
            BattleAnimationTemplateKind.RunicTrap, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (float)(Math.Abs(cell.Coord.X - fact.TargetCoord.X)
                    + Math.Abs(cell.Coord.Y - fact.TargetCoord.Y)));
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float distance = Math.Abs(cell.Coord.X - fact.TargetCoord.X)
                    + Math.Abs(cell.Coord.Y - fact.TargetCoord.Y);
                float delay = maxDistance <= .01f ? 0 : (1 - distance / maxDistance) * .32f;
                _ground.Add(AddEffect(BattleRunicTrapEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 127 + cell.Coord.Y * 181, width,
                    $"RunicTrapCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"runic trap {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleRunicTrapEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 131 + contact.TargetCoord.Y * 191, width,
                    $"RunicTrapBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleRunicTrapEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "RunicTrapCaster");
        BeginPlayback();
    }

    private BattleRunicTrapEffect AddEffect(BattleRunicTrapEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleRunicTrapEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleRunicTrapEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleRunicTrapEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleRunicTrapEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
