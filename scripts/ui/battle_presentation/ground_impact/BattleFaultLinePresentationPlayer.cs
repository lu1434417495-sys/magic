using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Presents the frozen target-centred line as a compressed fault and one
// settlement pulse. Decorative cracks never become terrain or repeat damage.
internal sealed class BattleFaultLinePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_fault_line.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .38,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.28, .68, .13, .32, .52, .72),
        CasterLean = new(.052f, -.012f, 1f),
        Recoil = new(2.8f, .12f, .046f, .011f, new Color(1.26f, .70f, .24f), .47f, 1.28f),
        ChargeSound = new(-6, .82f),
        ReleaseSound = new(-6, .80f),
        ImpactSound = new(-3, .74f),
        BlockedSound = new(-3, .82f),
        Shake = new(.023f, new BattlePresentationShake.Wave(.18, 211, 167, .18f, 1.22f, .55f)),
    };

    private readonly List<BattleFaultLineEffect> _ground = new();
    private readonly List<BattleFaultLineEffect> _barriers = new();
    private readonly BattleFaultLineEffect _casterEffect;

    internal bool UsesFaultShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleFaultLinePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.FaultLine,
            BattleAnimationTemplateKind.FaultLine, Timing)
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
                    : MathF.Abs((position - TargetGround).Dot(CastDirection)) / maxDistance * .46f;
                _ground.Add(AddEffect(BattleFaultLineEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 1,
                    cell.Coord.X * 109 + cell.Coord.Y * 173, width,
                    $"FaultLineCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"fault line {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleFaultLineEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 3,
                    contact.TargetCoord.X * 113 + contact.TargetCoord.Y * 179, width,
                    $"FaultLineBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleFaultLineEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 953, stage.PresentationTileWidth * profile.EffectScale,
            "FaultLineCaster");
        BeginPlayback();
    }

    private BattleFaultLineEffect AddEffect(BattleFaultLineEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleFaultLineEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleFaultLineEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleFaultLineEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleFaultLineEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
    }
}
