using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Raises committed line cells from the target origin in a heavy stepped
// sequence. Rooted, mud and bonus-damage decisions remain frozen runtime facts.
internal sealed class BattleStoneSpikePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .44,
        CasterPose = new(.24, .66, .12, .32, .52, .72),
        CasterLean = new(-.075f, .023f),
        Recoil = new(3.2f, .18f, .045f, .014f, new Color(.52f, .70f, .68f), .58f, 1.3f),
        ChargeSound = new(-6, .76f),
        ReleaseSound = new(-5, .82f),
        ImpactSound = new(-3, .78f),
        BlockedSound = new(-3, .72f),
        Shake = new(.027f, new(.24, 107, 83, .25f, .74f, .78f)),
    };

    private readonly List<BattleStoneSpikeEffect> _spikes = new(), _barriers = new();
    private readonly BattleStoneSpikeEffect _caster;

    internal BattleStoneSpikePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.StoneSpike,
            BattleAnimationTemplateKind.StoneSpike, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(c =>
                MathF.Abs((stage.PresentationGroundPosition(c.Coord, c.Height) - TargetGround).Dot(CastDirection)));
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 point = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float delay = maxDistance <= .01f ? 0 : MathF.Abs((point - TargetGround).Dot(CastDirection)) / maxDistance * .52f;
                _spikes.Add(AddEffect(BattleStoneSpikeEffectKind.Spike, point,
                    stage.PresentationDepth(cell.Coord) + 3, cell.Coord.X * 107 + cell.Coord.Y * 173,
                    width, $"StoneSpikeCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial("res://assets/shaders/battle_stone_spike.gdshader",
                        $"stone spike {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (var contact in DistinctBarrierContacts())
                _barriers.Add(AddEffect(BattleStoneSpikeEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 179, width,
                    $"StoneSpikeBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
        }
        _caster = AddEffect(BattleStoneSpikeEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 5, 1093, stage.PresentationTileWidth * profile.EffectScale, "StoneSpikeCaster");
        BeginPlayback();
    }

    private BattleStoneSpikeEffect AddEffect(BattleStoneSpikeEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleStoneSpikeEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleStoneSpikeEffectKind.Caster ? Resources.AdditiveMaterial : null
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, delay, material); return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _caster.Position = CasterCastPoint();
        _caster.Seek(f.Time, f.Gather, f.Released && Fact.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (var effect in _spikes) effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (var effect in _barriers) effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }

    protected override void OnDisposing()
    {
        foreach (var effect in _spikes) effect.DetachMaterial();
    }
}
