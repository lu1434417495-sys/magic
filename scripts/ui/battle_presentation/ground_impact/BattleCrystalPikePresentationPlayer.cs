using System;
using System.Collections.Generic;
using Godot;

// Crystal clusters share one committed ground contact. This player never
// derives range, saves, damage, statuses, or barrier clipping.
internal sealed class BattleCrystalPikePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .34,
        CasterPose = new(.28, .72, .10, .24, .42, .58),
        CasterLean = new(-.07f, .024f),
        Recoil = new(3.8f, .12f, .036f, .012f, new Color(.88f, .70f, 1.22f), .52f, 1.5f),
        ChargeSound = new(-5),
        ReleaseSound = new(-5),
        ImpactSound = new(-3),
        BlockedSound = new(-3),
        Shake = new(.018f, new BattlePresentationShake.Wave(.16, 184, 151, .18f, 1.15f, .52f)),
    };

    private readonly List<BattleCrystalPikeEffect> _ground = new();
    private readonly List<BattleCrystalPikeEffect> _barrierEffects = new();
    private readonly BattleCrystalPikeEffect _casterEffect;

    internal int GroundEffectCount => _ground.Count;

    internal BattleCrystalPikePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.CrystalPike,
            BattleAnimationTemplateKind.CrystalPike, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.18f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleCrystalPikeEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"CrystalPikeCell{cell.Coord.X}_{cell.Coord.Y}"));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleCrystalPikeEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"CrystalPikeBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleCrystalPikeEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 983, stage.PresentationTileWidth * profile.EffectScale,
            "CrystalPikeCaster");
        BeginPlayback();
    }

    private BattleCrystalPikeEffect AddEffect(BattleCrystalPikeEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name)
    {
        var effect = Resources.Add(new BattleCrystalPikeEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleCrystalPikeEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleCrystalPikeEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleCrystalPikeEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
    }

    protected override (string Label, string Details) DescribeTargetResult(
        BattleGroundImpactTarget hit, BattleActionUnitSnapshot impact)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        string label = missed ? "未命中"
            : hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (!missed && hit.Critical) details.Add("暴击");
        if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0)
            details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
        if (HasVisibleStatus(hit, impact, (StringName)"marked"))
            details.Add("标记");
        return (label, string.Join(" · ", details));
    }
}
