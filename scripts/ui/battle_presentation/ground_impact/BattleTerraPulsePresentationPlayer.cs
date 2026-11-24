using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Self-centered strata wave consumes one committed ground contact. It
// never derives range, saves, damage, status application, or barrier clipping.
internal sealed class BattleTerraPulsePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_terra_pulse.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .38,
        KeepDefensiveFacing = true,
        UseFacingDirection = true,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.24, .67, .09, .27, .46, .66),
        CasterLean = new(-.058f, .022f),
        Recoil = new(3.5f, 0f, 0f, 0f, new Color(1.08f, .76f, .38f), .46f, 1.45f),
        ChargeSound = new(-5, .94f),
        ReleaseSound = new(-5, 1.04f),
        ImpactSound = new(-4, 1.06f),
        BlockedSound = new(-4, .92f),
        Shake = new(.012f, new BattlePresentationShake.Wave(.15, 181, 149, .35f, .92f, .48f)),
    };

    private readonly List<BattleTerraPulseEffect> _ground = new();
    private readonly List<BattleTerraPulseEffect> _barrierEffects = new();
    private readonly List<(Node2D Token, BattleTerraPulseEffect Effect)> _markedEffects = new();
    private readonly BattleTerraPulseEffect _casterEffect;
    private readonly int _maxRing;

    internal bool UsesStrataShader => UsesShaderMaterials;
    internal int MarkedEffectCount => _markedEffects.Count;
    internal int GroundEffectCount => _ground.Count;
    internal int TexturedGroundEffectCount => _ground.Count(effect => effect.UsesStrataMaterial);
    internal IReadOnlyList<int> VisualWaveBands => _ground.Select(effect => effect.RingIndex).ToArray();

    internal BattleTerraPulsePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.TerraPulse,
            BattleAnimationTemplateKind.TerraPulse, Timing)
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
                _ground.Add(AddEffect(BattleTerraPulseEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 139, width,
                    $"TerraPulseCell{cell.Coord.X}_{cell.Coord.Y}", radial, ring,
                    OwnShaderMaterial(ShaderPath, $"terra pulse strata {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                Vector2 ground = stage.PresentationGroundPosition(contact.ContactCoord, contact.Height);
                Vector2 radial = (ground - SourceGround).Normalized();
                if (radial == Vector2.Zero) radial = CastDirection;
                _barrierEffects.Add(AddEffect(BattleTerraPulseEffectKind.Barrier, ground,
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 79 + contact.TargetCoord.Y * 127, width,
                    $"TerraPulseBarrierArc{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}",
                    radial));
            }
        }
        _casterEffect = AddEffect(BattleTerraPulseEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "TerraPulseCaster", CastDirection);
        BeginPlayback();
    }

    private BattleTerraPulseEffect AddEffect(BattleTerraPulseEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name,
        Vector2 radialDirection, int ring = 0, ShaderMaterial strataMaterial = null)
    {
        var effect = Resources.Add(new BattleTerraPulseEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleTerraPulseEffectKind.Cell ? null : Resources.AdditiveMaterial,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, radialDirection,
            ring, _maxRing, position, strataMaterial);
        return effect;
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float recoil = MathF.Sin(Math.Min(1, recovery * 3.5f) * MathF.PI);
        // Impact is a blunt vibration, not a displacement cue. Keep the
        // token planted and let light plus the board shake sell contact.
        BattlePresentationHitFeedback.Flash(pose,
            new Color(1.08f, .76f, .38f), recoil * .46f);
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
        if (HasVisibleStatus(hit, impact, "marked")) details.Add("标记");
        return (label, string.Join(" · ", details));
    }

    protected override void OnTargetImpacted(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact, Node2D token)
    {
        if (!HasVisibleStatus(hit, impact, "marked")) return;
        _markedEffects.Add((token, AddEffect(BattleTerraPulseEffectKind.MarkedStatus,
            token.Position + PresentationStage.PresentationBodyCenter(token),
            token.ZIndex + 5, 1201 + AppliedUnitCount * 53,
            PresentationStage.PresentationTileWidth * Profile.EffectScale,
            $"TerraPulseMarked{hit.TargetBefore.UnitId}", CastDirection)));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        float fade = Fact.Released
            ? Progress(ContactTime + Profile.ImpactHoldSeconds + Profile.RecoverySeconds * .38f, EndTime)
            : f.Fade;
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, fade);
        foreach (BattleTerraPulseEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        foreach (BattleTerraPulseEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        foreach ((Node2D token, BattleTerraPulseEffect effect) in _markedEffects)
        {
            effect.Position = token.Position + PresentationStage.PresentationBodyCenter(token);
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, fade);
        }
    }
}
