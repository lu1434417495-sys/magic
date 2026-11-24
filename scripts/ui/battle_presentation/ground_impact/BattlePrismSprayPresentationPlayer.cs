using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Projects one committed prism-spray contact. The fan is drawn only on the
// frozen allowed cells and marked decoration requires the committed snapshot.
internal sealed class BattlePrismSprayPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_prism_spray.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .31,
        FizzleRecoverySeconds = .22,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.36, .78, .09, .24, .46, .46),
        CasterLean = new(-.062f, .014f),
        Recoil = new(3.4f, .08f, .019f, .006f, new Color(1.16f, 1.12f, 1.22f), .43f, 1.28f),
        ChargeSound = new(-7, 1.13f),
        ReleaseSound = new(-6, 1.18f),
        ImpactSound = new(-5, 1.16f),
        BlockedSound = new(-5, 1.16f),
        Shake = new(.006f, new(.11, 181, 149, .22f, .86f, .33f)),
    };

    private readonly List<BattlePrismSprayEffect> _ground = new();
    private readonly List<BattlePrismSprayEffect> _barriers = new();
    private readonly List<BattlePrismSprayEffect> _marks = new();
    private readonly BattlePrismSprayEffect _caster;

    internal bool UsesPrismShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
    internal int MarkEffectCount => _marks.Count;

    internal BattlePrismSprayPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.PrismSpray,
            BattleAnimationTemplateKind.PrismSpray, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                _ground.Add(AddEffect(BattlePrismSprayEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2, cell.Coord.X * 97 + cell.Coord.Y * 157,
                    width, $"PrismSprayCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"prism spray {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattlePrismSprayEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 101 + contact.TargetCoord.Y * 137, width,
                    $"PrismSprayBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
            foreach (BattleGroundImpactTarget result in fact.Targets)
            {
                bool marked = result.AppliedStatusIds.Contains((StringName)"marked")
                    && result.TargetAtImpact.IsAlive
                    && result.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
                if (!marked || !TryGetUnitToken(result.TargetBefore.UnitId, out Node2D token)) continue;
                _marks.Add(AddEffect(BattlePrismSprayEffectKind.Mark,
                    token.Position + stage.PresentationBodyCenter(token) * new Vector2(1, .72f),
                    token.ZIndex + 3, result.TargetBefore.Anchor.X * 211 + result.TargetBefore.Anchor.Y * 337,
                    width * .72f, $"PrismSprayMark{result.TargetBefore.UnitId}"));
            }
        }
        _caster = AddEffect(BattlePrismSprayEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1103, stage.PresentationTileWidth * profile.EffectScale,
            "PrismSprayCaster");
        BeginPlayback();
    }

    private BattlePrismSprayEffect AddEffect(BattlePrismSprayEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattlePrismSprayEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattlePrismSprayEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, material);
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
        if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "敏捷豁免成功·半伤" : "敏捷豁免成功");
        if (HasVisibleStatus(hit, impact, "marked"))
            details.Add(BattleStatusSemanticTable.GetDisplayLabel((StringName)"marked"));
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _caster.Position = CasterCastPoint();
        _caster.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattlePrismSprayEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattlePrismSprayEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattlePrismSprayEffect effect in _marks)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
