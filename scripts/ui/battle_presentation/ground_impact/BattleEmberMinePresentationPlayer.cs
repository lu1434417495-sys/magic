using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Swells committed ground cells into a brief charcoal blister and applies the
// frozen fire contact once. No mine or delayed terrain state survives recovery.
internal sealed class BattleEmberMinePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_ember_mine.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .46,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.20, .56, .15, .36, .58, .76),
        CasterLean = new(-.092f, .030f),
        Recoil = new(3.0f, .10f, .054f, .018f, new Color(1.26f, .32f, .055f), .58f, 1.30f),
        ChargeSound = new(-6, .84f),
        ReleaseSound = new(-5, .88f),
        ImpactSound = new(-3, .90f),
        BlockedSound = new(-3, .76f),
        Shake = new(.014f, new BattlePresentationShake.Wave(.15, 193, 157, .24f, 1.04f, .42f)),
    };

    private readonly List<BattleEmberMineEffect> _ground = new();
    private readonly List<BattleEmberMineEffect> _barriers = new();
    private readonly BattleEmberMineEffect _casterEffect;

    internal bool UsesEmberShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleEmberMinePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.EmberMine,
            BattleAnimationTemplateKind.EmberMine, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.13f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround).Length());
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0
                    : (position - TargetGround).Length() / maxDistance * .36f;
                _ground.Add(AddEffect(BattleEmberMineEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 127 + cell.Coord.Y * 181, width,
                    $"EmberMineCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"ember mine {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleEmberMineEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 131 + contact.TargetCoord.Y * 191, width,
                    $"EmberMineBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleEmberMineEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "EmberMineCaster");
        BeginPlayback();
    }

    private BattleEmberMineEffect AddEffect(BattleEmberMineEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleEmberMineEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleEmberMineEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleEmberMineEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleEmberMineEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
