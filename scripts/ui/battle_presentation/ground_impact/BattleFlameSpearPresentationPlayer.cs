using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Projects one committed line-shaped ground impact. The spear path is clipped
// to AllowedCells and applies the frozen unit/barrier result once at contact.
internal sealed class BattleFlameSpearPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_flame_spear.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .25,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.28, .72, .10, .28, .48, .68),
        CasterLean = new(-.072f, .022f),
        Recoil = new(3.4f, 1f, .030f, .010f, new Color(1.18f, .54f, .12f), .48f, 1.30f),
        ChargeSound = new(-5, .92f),
        ReleaseSound = new(-4, 1.08f),
        ImpactSound = new(-3, 1.12f),
        BlockedSound = new(-3, .86f),
        Shake = new(.012f, new BattlePresentationShake.Wave(.12, 181, 151, .22f, 1.0f, .38f)),
    };

    private readonly List<BattleFlameSpearEffect> _segments = new();
    private readonly List<BattleFlameSpearEffect> _barriers = new();
    private readonly BattleFlameSpearEffect _casterEffect;

    internal bool UsesFlameShader => UsesShaderMaterials;
    internal int GroundEffectCount => _segments.Count;

    internal BattleFlameSpearPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.FlameSpear,
            BattleAnimationTemplateKind.FlameSpear, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released && fact.AllowedCells.Count > 0)
            PreloadShader(ShaderPath);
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
                var effect = Resources.Add(new BattleFlameSpearEffect
                {
                    Name = $"FlameSpearSegment{ordered[index].Cell.Coord.X}_{ordered[index].Cell.Coord.Y}",
                    Position = endpoint,
                    Rotation = CastDirection.Angle(),
                    ZIndex = stage.PresentationDepth(ordered[index].Cell.Coord) + 3,
                });
                // Each carrier stays centered on one committed cell. The visible
                // lance therefore follows the frozen symmetric target-origin line
                // and never fills the uncommitted gap back to the caster.
                effect.Configure(BattleFlameSpearEffectKind.Segment, width,
                    stage.PresentationTileWidth * .86f,
                    profile.EffectTint, ordered[index].Cell.Coord.X * 83 + ordered[index].Cell.Coord.Y * 149,
                    index, Math.Max(1, ordered.Length),
                    OwnShaderMaterial(ShaderPath,
                        $"flame spear segment {ordered[index].Cell.Coord.X},{ordered[index].Cell.Coord.Y}"));
                _segments.Add(effect);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddDecoration(BattleFlameSpearEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"FlameSpearBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddDecoration(BattleFlameSpearEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 947, stage.PresentationTileWidth * profile.EffectScale,
            "FlameSpearCaster");
        BeginPlayback();
    }

    private BattleFlameSpearEffect AddDecoration(BattleFlameSpearEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name)
    {
        var effect = Resources.Add(new BattleFlameSpearEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleFlameSpearEffectKind.Caster ? Resources.AdditiveMaterial : null,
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
        BattlePresentationHitFeedback.Flash(pose, new Color(1.18f, .54f, .12f), recoil * .48f);
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleFlameSpearEffect effect in _segments)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleFlameSpearEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
    }
}
