using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Self-centered radial lightning consumes one committed ground contact. It
// never derives range, saves, damage, status application, or barrier clipping.
internal sealed class BattleTempestRingPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_tempest_ring_plasma.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .38,
        KeepDefensiveFacing = true,
        UseFacingDirection = true,
        UseRadialRecoil = true,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.24, .67, .09, .27, .46, .66),
        CasterLean = new(-.058f, .022f),
        Recoil = new(3.5f, .22f, .031f, .012f, new Color(.72f, 1.10f, 1.27f), .46f, 1.45f),
        ChargeSound = new(-5, .94f),
        ReleaseSound = new(-5, 1.04f),
        ImpactSound = new(-4, 1.06f),
        BlockedSound = new(-4, .92f),
        Shake = new(.012f, new BattlePresentationShake.Wave(.15, 181, 149, .35f, .92f, .48f)),
    };

    private readonly List<BattleTempestRingEffect> _ground = new();
    private readonly List<BattleTempestRingEffect> _barrierEffects = new();
    private readonly List<(Node2D Token, BattleTempestRingEffect Effect)> _shockedEffects = new();
    private readonly BattleTempestRingEffect _casterEffect;
    private readonly int _maxRing;

    internal bool UsesPlasmaShader => UsesShaderMaterials;
    internal int ShockedPulseCount => _shockedEffects.Count;
    internal int GroundEffectCount => _ground.Count;
    internal IReadOnlyList<int> VisualCellRings => _ground.Select(effect => effect.RingIndex).ToArray();

    internal BattleTempestRingPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.TempestRing,
            BattleAnimationTemplateKind.TempestRing, Timing)
    {
        _maxRing = Math.Max(1, fact.RawCells.Count == 0 ? 1 : fact.RawCells.Max(cell =>
            Math.Max(Math.Abs(cell.Coord.X - fact.TargetCoord.X),
                Math.Abs(cell.Coord.Y - fact.TargetCoord.Y))));

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.08f);
        if (fact.Released && fact.AllowedCells.Count > 0) PreloadShader(ShaderPath);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 radial = (ground - SourceGround).Normalized();
                if (radial == Vector2.Zero) radial = CastDirection;
                int ring = Math.Max(Math.Abs(cell.Coord.X - fact.TargetCoord.X),
                    Math.Abs(cell.Coord.Y - fact.TargetCoord.Y));
                _ground.Add(AddEffect(BattleTempestRingEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 139, width,
                    $"TempestRingCell{cell.Coord.X}_{cell.Coord.Y}", radial, ring,
                    OwnShaderMaterial(ShaderPath, $"tempest ring plasma {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                Vector2 ground = stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                Vector2 radial = (ground - SourceGround).Normalized();
                if (radial == Vector2.Zero) radial = CastDirection;
                _barrierEffects.Add(AddEffect(BattleTempestRingEffectKind.Barrier, ground,
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 79 + contact.TargetCoord.Y * 127, width,
                    $"TempestRingBarrierArc{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}",
                    radial));
            }
        }
        _casterEffect = AddEffect(BattleTempestRingEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "TempestRingCaster", CastDirection);
        BeginPlayback();
    }

    private BattleTempestRingEffect AddEffect(BattleTempestRingEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name,
        Vector2 radialDirection, int ring = 0, ShaderMaterial plasmaMaterial = null)
    {
        var effect = Resources.Add(new BattleTempestRingEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleTempestRingEffectKind.Cell ? null : Resources.AdditiveMaterial,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, radialDirection,
            ring, _maxRing, position - SourceGround, plasmaMaterial, PresentationStage.PresentationTileWidth);
        return effect;
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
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
        if (hit.DamageSaveSucceeded)
            details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
        if (HasVisibleStatus(hit, impact, "shocked")) details.Add("感电");
        return (label, string.Join(" · ", details));
    }

    protected override void OnTargetImpacted(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact, Node2D token)
    {
        if (!HasVisibleStatus(hit, impact, "shocked")) return;
        _shockedEffects.Add((token, AddEffect(BattleTempestRingEffectKind.ShockedStatus,
            token.Position + PresentationStage.PresentationBodyCenter(token),
            token.ZIndex + 5, 1201 + AppliedUnitCount * 53,
            PresentationStage.PresentationTileWidth * Profile.EffectScale,
            $"TempestRingShocked{hit.TargetBefore.UnitId}", RadialDirectionFromSource(impact))));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        float fade = Fact.Released
            ? Progress(ContactTime + Profile.ImpactHoldSeconds + Profile.RecoverySeconds * .38f, EndTime)
            : f.Fade;
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, fade);
        foreach (BattleTempestRingEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        foreach (BattleTempestRingEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        foreach ((Node2D token, BattleTempestRingEffect effect) in _shockedEffects)
        {
            effect.Position = token.Position + PresentationStage.PresentationBodyCenter(token);
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        }
    }
}
