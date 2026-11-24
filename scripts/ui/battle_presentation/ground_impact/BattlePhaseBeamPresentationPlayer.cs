using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Plays a single committed phase-beam contact over the exact frozen line cells.
// The spectral bands never infer penetration, range, damage, or extra contacts.
internal sealed class BattlePhaseBeamPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_phase_beam.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .17,
        FizzleRecoverySeconds = .21,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.24, .74, .08, .23, .42, .63),
        CasterLean = new(-.058f, .016f),
        Recoil = new(4.2f, 0f, .018f, .006f, new Color(.89f, .74f, 1.24f), .40f, 1.38f),
        ChargeSound = new(-7, 1.18f),
        ReleaseSound = new(-7, 1.24f),
        ImpactSound = new(-6, 1.26f),
        BlockedSound = new(-6, 1.02f),
        Shake = new(.006f, new(.09, 223, 191, .18f, .82f, .26f)),
    };

    private readonly List<BattlePhaseBeamEffect> _bands = new();
    private readonly List<BattlePhaseBeamEffect> _barriers = new();
    private readonly BattlePhaseBeamEffect _casterEffect;

    internal bool UsesPhaseShader => UsesShaderMaterials;
    internal int GroundEffectCount => _bands.Count;

    internal BattlePhaseBeamPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.PhaseBeam,
            BattleAnimationTemplateKind.PhaseBeam, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.10f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells) TrackVisualCell(cell.Coord);
            var ordered = fact.AllowedCells
                .Select(cell => (Cell: cell,
                    Point: stage.PresentationGroundPosition(cell.Coord, cell.Height)))
                .OrderBy(entry => (entry.Point - TargetGround).Dot(CastDirection)).ToArray();
            for (int index = 0; index < ordered.Length; index++)
            {
                var effect = Resources.Add(new BattlePhaseBeamEffect
                {
                    Name = $"PhaseBeamBand{ordered[index].Cell.Coord.X}_{ordered[index].Cell.Coord.Y}",
                    Position = ordered[index].Point,
                    Rotation = CastDirection.Angle(),
                    ZIndex = stage.PresentationDepth(ordered[index].Cell.Coord) + 3,
                });
                effect.Configure(BattlePhaseBeamEffectKind.Band, width,
                    stage.PresentationTileWidth * .88f, profile.EffectTint,
                    ordered[index].Cell.Coord.X * 83 + ordered[index].Cell.Coord.Y * 149,
                    index, Math.Max(1, ordered.Length),
                    OwnShaderMaterial(ShaderPath,
                        $"phase beam band {ordered[index].Cell.Coord.X},{ordered[index].Cell.Coord.Y}"));
                _bands.Add(effect);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddDecoration(BattlePhaseBeamEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"PhaseBeamBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddDecoration(BattlePhaseBeamEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 953, stage.PresentationTileWidth * profile.EffectScale,
            "PhaseBeamCaster");
        BeginPlayback();
    }

    private BattlePhaseBeamEffect AddDecoration(BattlePhaseBeamEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name)
    {
        var effect = Resources.Add(new BattlePhaseBeamEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattlePhaseBeamEffectKind.Caster ? Resources.AdditiveMaterial : null,
            Rotation = CastDirection.Angle(),
        });
        effect.Configure(kind, width, width, Profile.EffectTint, seed, 0, 1);
        return effect;
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float phase = MathF.Sin(Math.Min(1, recovery * 4.2f) * MathF.PI);
        float sign = (result.TargetBefore.Anchor.X + result.TargetBefore.Anchor.Y) % 2 == 0 ? 1 : -1;
        pose.LeanAroundFeet(new Vector2(-CastDirection.Y * sign, 1).Normalized(),
            phase * .018f, phase * .006f, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose, new Color(.89f, .74f, 1.24f), phase * .40f);
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattlePhaseBeamEffect effect in _bands)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattlePhaseBeamEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
