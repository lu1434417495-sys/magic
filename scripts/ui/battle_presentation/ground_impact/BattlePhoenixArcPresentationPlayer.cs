using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Sweeps a feathered fire wing from the target origin across committed line
// cells, while all kill, damage and granted-status results stay frozen facts.
internal sealed class BattlePhoenixArcPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_phoenix_arc.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .38,
        CasterPose = new(.24, .66, .12, .32, .52, .72),
        CasterLean = new(-.075f, .023f),
        Recoil = new(3.2f, .18f, .045f, .014f, new Color(1.32f, .74f, .16f), .58f, 1.3f),
        ChargeSound = new(-5, 1.12f),
        ReleaseSound = new(-4, 1.18f),
        ImpactSound = new(-3, 1.18f),
        BlockedSound = new(-3, .96f),
        Shake = new(.014f, new BattlePresentationShake.Wave(.13, 217, 173, .5f, 1.1f, .42f)),
    };

    private readonly List<BattlePhoenixArcEffect> _arcs = new();
    private readonly List<BattlePhoenixArcEffect> _barriers = new();
    private readonly BattlePhoenixArcEffect _caster;

    internal BattlePhoenixArcPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.PhoenixArc,
            BattleAnimationTemplateKind.PhoenixArc, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(c =>
                MathF.Abs((stage.PresentationGroundPosition(c.Coord, c.Height) - TargetGround).Dot(CastDirection)));
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 point = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0
                    : MathF.Abs((point - TargetGround).Dot(CastDirection)) / maxDistance * .42f;
                _arcs.Add(AddEffect(BattlePhoenixArcEffectKind.Arc, point,
                    stage.PresentationDepth(cell.Coord) + 3, cell.Coord.X * 107 + cell.Coord.Y * 173,
                    width, $"PhoenixArcCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"phoenix arc {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
                _barriers.Add(AddEffect(BattlePhoenixArcEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 179, width,
                    $"PhoenixArcBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
        }
        _caster = AddEffect(BattlePhoenixArcEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 5, 1093, stage.PresentationTileWidth * profile.EffectScale,
            "PhoenixArcCaster");
        BeginPlayback();
    }

    private BattlePhoenixArcEffect AddEffect(BattlePhoenixArcEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattlePhoenixArcEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattlePhoenixArcEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, delay, material);
        effect.Rotation = CastDirection.Angle();
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _caster.Position = CasterCastPoint();
        _caster.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattlePhoenixArcEffect effect in _arcs)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattlePhoenixArcEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }

    protected override void OnDisposing()
    {
        foreach (BattlePhoenixArcEffect effect in _arcs) effect.DetachMaterial();
    }
}
