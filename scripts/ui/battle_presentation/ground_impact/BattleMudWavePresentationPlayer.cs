using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Rolls outward across the committed cone footprint, then applies the frozen
// unit and barrier snapshots once. Mud terrain and damage remain runtime facts.
internal sealed class BattleMudWavePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_mud_wave.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .46,
        CasterPose = new(.24, .66, .12, .32, .52, .72),
        CasterLean = new(-.075f, .023f),
        Recoil = new(3.2f, .18f, .045f, .014f, new Color(.46f, .60f, .25f), .58f, 1.3f),
        ChargeSound = new(-6, .72f),
        ReleaseSound = new(-5, .68f),
        ImpactSound = new(-3, .66f),
        BlockedSound = new(-3, .74f),
        Shake = new(.024f, new BattlePresentationShake.Wave(.22, 123, 97, .35f, .8f, .72f)),
    };

    private readonly List<BattleMudWaveEffect> _waves = new();
    private readonly List<BattleMudWaveEffect> _barriers = new();
    private readonly BattleMudWaveEffect _caster;

    internal BattleMudWavePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.MudWave,
            BattleAnimationTemplateKind.MudWave, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(c =>
                (stage.PresentationGroundPosition(c.Coord, c.Height) - TargetGround).Length());
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 point = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0
                    : (point - TargetGround).Length() / maxDistance * .36f;
                _waves.Add(AddEffect(BattleMudWaveEffectKind.Wave, point,
                    stage.PresentationDepth(cell.Coord) + 3, cell.Coord.X * 107 + cell.Coord.Y * 173,
                    width, $"MudWaveCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"mud wave {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
                _barriers.Add(AddEffect(BattleMudWaveEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 179, width,
                    $"MudWaveBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
        }
        _caster = AddEffect(BattleMudWaveEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 5, 1093, stage.PresentationTileWidth * profile.EffectScale,
            "MudWaveCaster");
        BeginPlayback();
    }

    private BattleMudWaveEffect AddEffect(BattleMudWaveEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleMudWaveEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleMudWaveEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, delay, material);
        effect.SetFlowAngle(CastDirection.Angle());
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _caster.Position = CasterCastPoint();
        _caster.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleMudWaveEffect effect in _waves)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleMudWaveEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }

    protected override void OnDisposing()
    {
        foreach (BattleMudWaveEffect effect in _waves) effect.DetachMaterial();
    }
}
