using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Self-centered thunderclap consumes frozen ground-impact facts and applies
// every committed result at one visual contact.
internal sealed class BattleThunderclapPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_thunderclap.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .14,
        KeepDefensiveFacing = true,
        UseFacingDirection = true,
        UseRadialRecoil = true,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.18, .56, .08, .22, .40, .62),
        CasterLean = new(-.07f, .025f),
        Recoil = new(4f, .18f, .045f, .015f, new Color(.76f, .94f, 1.28f), .58f, 1.5f),
        ChargeSound = new(-5, .88f),
        ReleaseSound = new(-5, .90f),
        ImpactSound = new(-3, .90f),
        BlockedSound = new(-3, .84f),
        Shake = new(.017f, new BattlePresentationShake.Wave(.19, 211, 167, .42f, 1f, .56f)),
    };

    private readonly List<BattleThunderclapEffect> _ground = new();
    private readonly List<BattleThunderclapEffect> _barriers = new();
    private readonly List<(Node2D Token, BattleThunderclapEffect Effect)> _shocked = new();
    private readonly BattleThunderclapEffect _caster;
    private readonly BattleThunderclapEffect _pressureCore;
    private readonly int _maxRing;

    internal bool UsesCloudShader => UsesShaderMaterials;
    internal int ShockedPulseCount => _shocked.Count;
    internal int GroundEffectCount => _ground.Count;

    internal BattleThunderclapPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.Thunderclap,
            BattleAnimationTemplateKind.Thunderclap, Timing)
    {
        _maxRing = Math.Max(1, fact.RawCells.Count == 0 ? 1 : fact.RawCells.Max(cell =>
            Math.Max(Math.Abs(cell.Coord.X - fact.TargetCoord.X),
                Math.Abs(cell.Coord.Y - fact.TargetCoord.Y))));

        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released && fact.AllowedCells.Count > 0)
        {
            PreloadShader(ShaderPath);
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 radial = (ground - SourceGround).Normalized();
                if (radial == Vector2.Zero) radial = CastDirection;
                int ring = Math.Max(Math.Abs(cell.Coord.X - fact.TargetCoord.X),
                    Math.Abs(cell.Coord.Y - fact.TargetCoord.Y));
                _ground.Add(AddEffect(BattleThunderclapEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 139, width,
                    $"ThunderclapCell{cell.Coord.X}_{cell.Coord.Y}", radial,
                    OwnShaderMaterial(ShaderPath, $"thunderclap cloud {cell.Coord.X},{cell.Coord.Y}"),
                    ring));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                Vector2 ground = stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                Vector2 radial = (ground - SourceGround).Normalized();
                if (radial == Vector2.Zero) radial = CastDirection;
                _barriers.Add(AddEffect(BattleThunderclapEffectKind.Barrier, ground,
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 79 + contact.TargetCoord.Y * 127, width,
                    $"ThunderclapBarrierArc{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}",
                    radial));
            }
        }
        _caster = AddEffect(BattleThunderclapEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "ThunderclapCaster", CastDirection);
        _pressureCore = AddEffect(BattleThunderclapEffectKind.GroundCore, SourceGround,
            SourceToken.ZIndex + 3, 991, stage.PresentationTileWidth * profile.EffectScale * 1.28f,
            "ThunderclapPressureCore", CastDirection);
        BeginPlayback();
    }

    private BattleThunderclapEffect AddEffect(BattleThunderclapEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name, Vector2 direction,
        ShaderMaterial cloud = null, int ring = 0)
    {
        var effect = Resources.Add(new BattleThunderclapEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleThunderclapEffectKind.Cell ? null : Resources.AdditiveMaterial,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, direction, position, cloud,
            ring, _maxRing);
        return effect;
    }

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        string label = missed ? "未命中" : hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}" : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (!missed && hit.Critical) details.Add("暴击");
        if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
        if (HasVisibleStatus(hit, impact, "shocked")) details.Add("感电");
        return (label, string.Join(" · ", details));
    }

    protected override void OnTargetImpacted(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact, Node2D token)
    {
        if (!HasVisibleStatus(hit, impact, "shocked")) return;
        _shocked.Add((token, AddEffect(BattleThunderclapEffectKind.ShockedStatus,
            token.Position + PresentationStage.PresentationBodyCenter(token), token.ZIndex + 5,
            1201 + AppliedUnitCount * 53, PresentationStage.PresentationTileWidth * Profile.EffectScale,
            $"ThunderclapShocked{hit.TargetBefore.UnitId}", RadialDirectionFromSource(impact))));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        float fade = Fact.Released
            ? Progress(ContactTime + Profile.ImpactHoldSeconds + Profile.RecoverySeconds * .30f, EndTime)
            : f.Fade;
        _caster.Position = CasterCastPoint();
        _caster.Seek(f.Time, f.Gather, f.Released && Fact.Released, f.Travel, f.Contact, f.Impact, fade);
        _pressureCore.Seek(f.Time, f.Gather, f.Released && Fact.Released, f.Travel, f.Contact, f.Impact, fade);
        foreach (BattleThunderclapEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        foreach (BattleThunderclapEffect effect in _barriers)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        foreach ((Node2D token, BattleThunderclapEffect effect) in _shocked)
        {
            effect.Position = token.Position + PresentationStage.PresentationBodyCenter(token);
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        }
    }
}
