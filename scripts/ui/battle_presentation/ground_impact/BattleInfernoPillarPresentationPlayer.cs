using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Erupts only on committed cells, then applies the frozen unit and barrier
// snapshots once. The presentation never infers stagger or recomputes damage.
internal sealed class BattleInfernoPillarPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_inferno_pillar.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .34,
        CasterPose = new(.24, .66, .12, .32, .52, .72),
        CasterLean = new(-.075f, .023f),
        Recoil = new(3.2f, .18f, .045f, .014f, new Color(1.28f, .42f, .07f), .58f, 1.3f),
        ChargeSound = new(-5, .86f),
        ReleaseSound = new(-4, .92f),
        ImpactSound = new(-3, .88f),
        BlockedSound = new(-3, .82f),
        Shake = new(.020f, new BattlePresentationShake.Wave(.18, 199, 167, .15f, .9f, .62f)),
    };

    private readonly List<BattleInfernoPillarEffect> _pillars = new();
    private readonly List<BattleInfernoPillarEffect> _barriers = new();
    private readonly BattleInfernoPillarEffect _caster;

    internal BattleInfernoPillarPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.InfernoPillar,
            BattleAnimationTemplateKind.InfernoPillar, Timing)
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
                    : MathF.Abs((point - TargetGround).Dot(CastDirection)) / maxDistance * .28f;
                _pillars.Add(AddEffect(BattleInfernoPillarEffectKind.Pillar, point,
                    stage.PresentationDepth(cell.Coord) + 3, cell.Coord.X * 107 + cell.Coord.Y * 173,
                    width, $"InfernoPillarCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"inferno pillar {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
                _barriers.Add(AddEffect(BattleInfernoPillarEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 179, width,
                    $"InfernoPillarBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
        }
        _caster = AddEffect(BattleInfernoPillarEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 5, 1093, stage.PresentationTileWidth * profile.EffectScale,
            "InfernoPillarCaster");
        BeginPlayback();
    }

    private BattleInfernoPillarEffect AddEffect(BattleInfernoPillarEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleInfernoPillarEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleInfernoPillarEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, delay, material);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _caster.Position = CasterCastPoint();
        _caster.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleInfernoPillarEffect effect in _pillars)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleInfernoPillarEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }

    protected override void OnDisposing()
    {
        foreach (BattleInfernoPillarEffect effect in _pillars) effect.DetachMaterial();
    }
}
