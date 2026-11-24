using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Projects one committed line-shaped ground impact. The spear path is clipped
// to AllowedCells and applies the frozen unit/barrier result once at contact.
internal sealed class BattleThunderLancePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_thunder_lance.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .14,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.28, .72, .10, .28, .48, .68),
        CasterLean = new(-.086f, .026f),
        Recoil = new(3.4f, 1f, .030f, .010f, new Color(.82f, .54f, 1.34f), .56f, 1.30f),
        ChargeSound = new(-5, .92f),
        ReleaseSound = new(-5, 1.22f),
        ImpactSound = new(-4, 1.26f),
        BlockedSound = new(-4, .74f),
        Shake = new(.009f, new BattlePresentationShake.Wave(.10, 311, 263, .18f, 1.12f, .34f)),
    };

    private readonly List<BattleThunderLanceEffect> _segments = new();
    private readonly List<BattleThunderLanceEffect> _barriers = new();
    private readonly BattleThunderLanceEffect _casterEffect;

    internal bool UsesLightningShader => UsesShaderMaterials;
    internal int GroundEffectCount => _segments.Count;

    internal BattleThunderLancePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.ThunderLance,
            BattleAnimationTemplateKind.ThunderLance, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale * 1.10f, 1.30f);
        if (fact.Released && fact.AllowedCells.Count > 0) PreloadShader(ShaderPath);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells) TrackVisualCell(cell.Coord);
            var ordered = fact.AllowedCells
                .Select(cell => (Cell: cell,
                    Point: stage.PresentationGroundPosition(cell.Coord, cell.Height)))
                .OrderBy(entry => (entry.Point - TargetGround).Dot(CastDirection)).ToArray();
            for (int index = 0; index < ordered.Length; index++)
            {
                Vector2 endpoint = ordered[index].Point;
                var effect = Resources.Add(new BattleThunderLanceEffect
                {
                    Name = $"ThunderLanceSegment{ordered[index].Cell.Coord.X}_{ordered[index].Cell.Coord.Y}",
                    Position = endpoint,
                    Rotation = CastDirection.Angle(),
                    ZIndex = stage.PresentationDepth(ordered[index].Cell.Coord) + 3,
                });
                // Each carrier stays centered on one committed cell. The visible
                // lance therefore follows the frozen symmetric target-origin line
                // and never fills the uncommitted gap back to the caster.
                effect.Configure(BattleThunderLanceEffectKind.Segment, width,
                    stage.PresentationTileWidth * .92f,
                    profile.EffectTint, ordered[index].Cell.Coord.X * 83 + ordered[index].Cell.Coord.Y * 149,
                    index, Math.Max(1, ordered.Length),
                    OwnShaderMaterial(ShaderPath,
                        $"thunder lance segment {ordered[index].Cell.Coord.X},{ordered[index].Cell.Coord.Y}"));
                _segments.Add(effect);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddDecoration(BattleThunderLanceEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"ThunderLanceBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddDecoration(BattleThunderLanceEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 947, stage.PresentationTileWidth * profile.EffectScale,
            "ThunderLanceCaster");
        BeginPlayback();
    }

    private BattleThunderLanceEffect AddDecoration(BattleThunderLanceEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name)
    {
        var effect = Resources.Add(new BattleThunderLanceEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleThunderLanceEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, width, Profile.EffectTint, seed, 0, 1);
        effect.Rotation = CastDirection.Angle();
        return effect;
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float recoil = MathF.Sin(Math.Min(1, recovery * 3.4f) * MathF.PI);
        pose.LeanAroundFeet(new Vector2(CastDirection.X, .42f).Normalized(),
            recoil * .030f, recoil * .010f, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose,
            new Color(.82f, .54f, 1.34f), recoil * .56f);
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleThunderLanceEffect effect in _segments)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleThunderLanceEffect effect in _barriers)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }
}
