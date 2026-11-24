using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Presents the frozen, target-centred line as a woven electric net. All unit
// results settle once at contact; the visual lattice never derives extra hits.
internal sealed class BattleArcNetPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_arc_net.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .30,
        FizzleRecoverySeconds = .22,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.24, .62, .10, .26, .44, .62),
        CasterLean = new(-.066f, .020f),
        Recoil = new(3.2f, .18f, .032f, .008f, new Color(.48f, .86f, 1.48f), .58f, 1.35f),
        ChargeSound = new(-5, 1.08f),
        ReleaseSound = new(-5, 1.15f),
        ImpactSound = new(-4, 1.14f),
        BlockedSound = new(-4, .92f),
        Shake = new(.012f, new BattlePresentationShake.Wave(.11, 191, 157, .20f, 1.08f, .38f)),
    };

    private readonly List<BattleArcNetEffect> _ground = new();
    private readonly List<BattleArcNetEffect> _barriers = new();
    private readonly BattleArcNetEffect _casterEffect;

    internal bool UsesArcShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleArcNetPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.ArcNet,
            BattleAnimationTemplateKind.ArcNet, Timing)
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
                    : MathF.Abs((position - TargetGround).Dot(CastDirection)) / maxDistance * .42f;
                _ground.Add(AddEffect(BattleArcNetEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 97 + cell.Coord.Y * 157, width,
                    $"ArcNetCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"arc net {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleArcNetEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 101 + contact.TargetCoord.Y * 163, width,
                    $"ArcNetBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleArcNetEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 941, stage.PresentationTileWidth * profile.EffectScale,
            "ArcNetCaster");
        BeginPlayback();
    }

    private BattleArcNetEffect AddEffect(BattleArcNetEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleArcNetEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleArcNetEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleArcNetEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleArcNetEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
