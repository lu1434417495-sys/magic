using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The dust consumes detached ground-impact facts. It never derives range,
// saves, damage, statuses, persistence, or barrier clipping.
internal sealed class BattleGlitterDustPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_glitter_dust.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .44,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.26, .69, .11, .30, .51, .72),
        CasterLean = new(-.065f, .019f),
        Recoil = new(3.0f, .07f, .021f, .008f, new Color(1.0f, .64f, 1.12f), .35f, 1.24f),
        ChargeSound = new(-7, .82f),
        ReleaseSound = new(-7, .78f),
        ImpactSound = new(-6, .80f),
        BlockedSound = new(-6, .80f),
        Shake = new(.007f, new(.14, 142, 117, .24f, .92f, .38f)),
    };

    private readonly List<BattleGlitterDustEffect> _ground = new();
    private readonly List<BattleGlitterDustEffect> _barrierEffects = new();
    private readonly List<BattleGlitterDustEffect> _markEffects = new();
    private readonly BattleGlitterDustEffect _casterEffect;

    internal bool UsesDustShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
    internal int MarkEffectCount => _markEffects.Count;

    internal BattleGlitterDustPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.GlitterDust,
            BattleAnimationTemplateKind.GlitterDust, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleGlitterDustEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"GlitterDustCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"glitter dust volume {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleGlitterDustEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"GlitterDustBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
            foreach (BattleGroundImpactTarget result in fact.Targets)
            {
                bool marked = result.AppliedStatusIds.Contains((StringName)"marked")
                    && result.TargetAtImpact.IsAlive
                    && result.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
                if (!marked || !TryGetUnitToken(result.TargetBefore.UnitId, out Node2D token))
                    continue;
                _markEffects.Add(AddEffect(BattleGlitterDustEffectKind.Mark,
                    token.Position + stage.PresentationBodyCenter(token) * new Vector2(1, .72f),
                    token.ZIndex + 3,
                    result.TargetBefore.Anchor.X * 211 + result.TargetBefore.Anchor.Y * 337,
                    width * .72f, $"GlitterDustMark{result.TargetBefore.UnitId}"));
            }
        }
        _casterEffect = AddEffect(BattleGlitterDustEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "GlitterDustCaster");
        BeginPlayback();
    }

    private BattleGlitterDustEffect AddEffect(BattleGlitterDustEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial dustMaterial = null)
    {
        var effect = Resources.Add(new BattleGlitterDustEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleGlitterDustEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, dustMaterial);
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
        if (HasVisibleStatus(hit, impact, "marked")) details.Add("标记");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleGlitterDustEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleGlitterDustEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleGlitterDustEffect effect in _markEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
