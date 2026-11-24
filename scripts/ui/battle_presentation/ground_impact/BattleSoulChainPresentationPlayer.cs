using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Plays one committed soul-chain ground impact. The broken chain is a brief
// contact silhouette only; it never creates a persistent link or follow-up hit.
internal sealed class BattleSoulChainPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_soul_chain.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .34,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.32, .72, .12, .32, .52, .72),
        CasterLean = new(-.052f, .015f),
        Recoil = new(3.1f, -.12f, .022f, .007f, new Color(.32f, .92f, .55f), .38f, 1.25f),
        ChargeSound = new(-8, .76f),
        ReleaseSound = new(-8, .72f),
        ImpactSound = new(-7, .76f),
        BlockedSound = new(-7, .70f),
        Shake = new(.007f, new BattlePresentationShake.Wave(.13, 139, 107, .24f, .86f, .34f)),
    };

    private readonly List<BattleSoulChainEffect> _chains = new();
    private readonly List<BattleSoulChainEffect> _locks = new();
    private readonly List<BattleSoulChainEffect> _barriers = new();
    private readonly BattleSoulChainEffect _casterEffect;

    internal bool UsesSoulShader => UsesShaderMaterials;
    internal int GroundEffectCount => _chains.Count;
    internal int LockEffectCount => _locks.Count;

    internal BattleSoulChainPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.SoulChain,
            BattleAnimationTemplateKind.SoulChain, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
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
                var effect = Resources.Add(new BattleSoulChainEffect
                {
                    Name = $"SoulChainLink{ordered[index].Cell.Coord.X}_{ordered[index].Cell.Coord.Y}",
                    Position = ordered[index].Point,
                    Rotation = CastDirection.Angle(),
                    ZIndex = stage.PresentationDepth(ordered[index].Cell.Coord) + 3,
                });
                effect.Configure(BattleSoulChainEffectKind.Chain, width,
                    stage.PresentationTileWidth * .86f, profile.EffectTint,
                    ordered[index].Cell.Coord.X * 83 + ordered[index].Cell.Coord.Y * 149,
                    index, Math.Max(1, ordered.Length),
                    OwnShaderMaterial(ShaderPath,
                        $"soul chain ribbon {ordered[index].Cell.Coord.X},{ordered[index].Cell.Coord.Y}"));
                _chains.Add(effect);
            }
            foreach (BattleGroundImpactTarget hit in fact.Targets)
            {
                Vector2 center = UnitCenter(hit.TargetBefore);
                _locks.Add(AddDecoration(BattleSoulChainEffectKind.Lock,
                    stage.PresentationGroundPosition(center, hit.TargetBefore.Height),
                    stage.PresentationDepth(center) + 5,
                    hit.TargetBefore.Anchor.X * 113 + hit.TargetBefore.Anchor.Y * 199,
                    stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.06f),
                    $"SoulChainLock{hit.TargetBefore.UnitId}"));
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddDecoration(BattleSoulChainEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"SoulChainBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddDecoration(BattleSoulChainEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 971, stage.PresentationTileWidth * profile.EffectScale,
            "SoulChainCaster");
        BeginPlayback();
    }

    private BattleSoulChainEffect AddDecoration(BattleSoulChainEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name)
    {
        var effect = Resources.Add(new BattleSoulChainEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleSoulChainEffectKind.Caster ? Resources.AdditiveMaterial : null,
            Rotation = kind is BattleSoulChainEffectKind.Caster or BattleSoulChainEffectKind.Barrier
                ? CastDirection.Angle() : 0,
        });
        effect.Configure(kind, width, width, Profile.EffectTint, seed, 0, 1);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleSoulChainEffect effect in _chains)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleSoulChainEffect effect in _locks)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleSoulChainEffect effect in _barriers)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }
}
