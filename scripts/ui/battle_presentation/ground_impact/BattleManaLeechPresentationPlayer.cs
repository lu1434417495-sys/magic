using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Pulses translucent organic spore membranes only over committed cells and
// sheds them after the frozen contact. It creates no summon and drains no mana.
internal sealed class BattleManaLeechPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_mana_leech.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .44,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.28, .68, .12, .30, .54, .78),
        CasterLean = new(-.044f, .012f),
        Recoil = new(3.0f, .10f, .020f, .008f, new Color(.18f, 1.12f, .68f), .40f, 1.30f),
        ChargeSound = new(-7, .82f),
        ReleaseSound = new(-6, .76f),
        ImpactSound = new(-6, .80f),
        BlockedSound = new(-6, .70f),
        Shake = new(.006f, new BattlePresentationShake.Wave(.18, 239, 197, .12f, .72f, .24f)),
    };

    private readonly List<BattleManaLeechEffect> _ground = new();
    private readonly List<BattleManaLeechEffect> _barriers = new();
    private readonly BattleManaLeechEffect _casterEffect;

    internal bool UsesSporeShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleManaLeechPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.ManaLeech,
            BattleAnimationTemplateKind.ManaLeech, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround).Length());
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float distance = (position - TargetGround).Length();
                float delay = maxDistance <= .01f ? 0
                    : distance / maxDistance * .12f
                        + Math.Abs(cell.Coord.X * 17 + cell.Coord.Y * 29) % 5 * .008f;
                _ground.Add(AddEffect(BattleManaLeechEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 127 + cell.Coord.Y * 181, width,
                    $"ManaLeechCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"mana leech {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleManaLeechEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 131 + contact.TargetCoord.Y * 191, width,
                    $"ManaLeechBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleManaLeechEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "ManaLeechCaster");
        BeginPlayback();
    }

    private BattleManaLeechEffect AddEffect(BattleManaLeechEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0,
        ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleManaLeechEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleManaLeechEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleManaLeechEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleManaLeechEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
