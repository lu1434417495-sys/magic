using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// One sculpted construct anchors the selected cell; subordinate arcane waves
// keep the other committed cells readable without duplicating the full turret.
internal sealed class BattleArcaneTurretPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_arcane_turret.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .52,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.26, .66, .16, .38, .58, .78),
        CasterLean = new(-.052f, .012f),
        Recoil = new(3.2f, .08f, .030f, .010f, new Color(.78f, .52f, 1.30f), .48f, 1.3f),
        ChargeSound = new(-7, .96f),
        ReleaseSound = new(-6, 1.12f),
        ImpactSound = new(-5, 1.18f),
        BlockedSound = new(-5, .88f),
        Shake = new(.008f, new BattlePresentationShake.Wave(.10, 311, 269, .14f, .80f, .22f)),
    };

    private readonly List<BattleArcaneTurretEffect> _ground = new();
    private readonly List<BattleArcaneTurretEffect> _barriers = new();
    private readonly BattleArcaneTurretEffect _casterEffect;

    internal bool UsesArcaneTurretShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleArcaneTurretPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.ArcaneTurret,
            BattleAnimationTemplateKind.ArcaneTurret, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround).Length());
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0
                    : (position - TargetGround).Length() / maxDistance * .22f;
                _ground.Add(AddEffect(BattleArcaneTurretEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 149 + cell.Coord.Y * 211, width,
                    $"ArcaneTurretCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"arcane turret {cell.Coord.X},{cell.Coord.Y}"),
                    cell.Coord == fact.TargetCoord ? 1f : 0f));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleArcaneTurretEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 151 + contact.TargetCoord.Y * 223, width,
                    $"ArcaneTurretBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleArcaneTurretEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1201, stage.PresentationTileWidth * profile.EffectScale,
            "ArcaneTurretCaster");
        BeginPlayback();
    }

    private BattleArcaneTurretEffect AddEffect(BattleArcaneTurretEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null, float primaryWeight = 1)
    {
        var effect = Resources.Add(new BattleArcaneTurretEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleArcaneTurretEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material, primaryWeight);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleArcaneTurretEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleArcaneTurretEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
