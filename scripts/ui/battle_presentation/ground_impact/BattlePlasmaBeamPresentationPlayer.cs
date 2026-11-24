using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Locks a nearly simultaneous magnetic beam onto the committed line cells,
// then projects the frozen resistance, HP, status and barrier outcomes once.
internal sealed class BattlePlasmaBeamPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_plasma_beam.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .20,
        CasterPose = new(.24, .66, .12, .32, .52, .72),
        CasterLean = new(-.075f, .023f),
        Recoil = new(3.2f, .18f, .045f, .014f, new Color(.40f, 1.12f, 1.36f), .58f, 1.3f),
        ChargeSound = new(-6, 1.28f),
        ReleaseSound = new(-3, 1.34f),
        ImpactSound = new(-3, 1.32f),
        BlockedSound = new(-3, 1.10f),
        Shake = new(.011f, new BattlePresentationShake.Wave(.11, 263, 211, .1f, 1.4f, .30f)),
    };

    private readonly List<BattlePlasmaBeamEffect> _beamCells = new();
    private readonly List<BattlePlasmaBeamEffect> _barriers = new();
    private readonly BattlePlasmaBeamEffect _caster;

    internal BattlePlasmaBeamPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.PlasmaBeam,
            BattleAnimationTemplateKind.PlasmaBeam, Timing)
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
                    : MathF.Abs((point - TargetGround).Dot(CastDirection)) / maxDistance * .12f;
                _beamCells.Add(AddEffect(BattlePlasmaBeamEffectKind.Beam, point,
                    stage.PresentationDepth(cell.Coord) + 3, cell.Coord.X * 107 + cell.Coord.Y * 173,
                    width, $"PlasmaBeamCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"plasma beam {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
                _barriers.Add(AddEffect(BattlePlasmaBeamEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 179, width,
                    $"PlasmaBeamBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
        }
        _caster = AddEffect(BattlePlasmaBeamEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 5, 1093, stage.PresentationTileWidth * profile.EffectScale,
            "PlasmaBeamCaster");
        BeginPlayback();
    }

    private BattlePlasmaBeamEffect AddEffect(BattlePlasmaBeamEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattlePlasmaBeamEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattlePlasmaBeamEffectKind.Caster ? Resources.AdditiveMaterial : null,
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
        foreach (BattlePlasmaBeamEffect effect in _beamCells)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattlePlasmaBeamEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }

    protected override void OnDisposing()
    {
        foreach (BattlePlasmaBeamEffect effect in _beamCells) effect.DetachMaterial();
    }
}
