using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Plays one committed scorch-wave contact. Every carrier corresponds to an
// allowed cell; burning decoration is created only from the impact snapshot.
internal sealed class BattleScorchWavePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_scorch_wave.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .43,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.24, .57, .16, .39, .61, .61),
        CasterLean = new(.052f, .019f, -.65f),
        Recoil = new(3.0f, .14f, .029f, .010f, new Color(1.18f, .48f, .12f), .46f, 1.31f),
        ChargeSound = new(-6, .88f),
        ReleaseSound = new(-5, .91f),
        ImpactSound = new(-4, .90f),
        BlockedSound = new(-4, .90f),
        Shake = new(.011f, new BattlePresentationShake.Wave(.14, 167, 131, .27f, 1.0f, .44f)),
    };

    private readonly List<BattleScorchWaveEffect> _ground = new();
    private readonly List<BattleScorchWaveEffect> _barriers = new();
    private readonly List<BattleScorchWaveEffect> _burns = new();
    private readonly BattleScorchWaveEffect _caster;

    internal bool UsesHeatShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
    internal int BurningEffectCount => _burns.Count;

    internal BattleScorchWavePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.ScorchWave,
            BattleAnimationTemplateKind.ScorchWave, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.18f);
        if (fact.Released && fact.AllowedCells.Count > 0) PreloadShader(ShaderPath);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                _ground.Add(AddEffect(BattleScorchWaveEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2, cell.Coord.X * 107 + cell.Coord.Y * 163,
                    width, $"ScorchWaveCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"scorch wave {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleScorchWaveEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 139, width,
                    $"ScorchWaveBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
            foreach (BattleGroundImpactTarget result in fact.Targets)
            {
                bool burning = result.AppliedStatusIds.Contains((StringName)"burning")
                    && result.TargetAtImpact.IsAlive
                    && result.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "burning") == true;
                if (!burning || !TryGetUnitToken(result.TargetBefore.UnitId, out Node2D token)) continue;
                _burns.Add(AddEffect(BattleScorchWaveEffectKind.Burning,
                    token.Position + stage.PresentationBodyCenter(token) * new Vector2(1, .76f),
                    token.ZIndex + 3,
                    result.TargetBefore.Anchor.X * 211 + result.TargetBefore.Anchor.Y * 337,
                    width * .70f, $"ScorchWaveBurning{result.TargetBefore.UnitId}"));
            }
        }
        _caster = AddEffect(BattleScorchWaveEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1151, stage.PresentationTileWidth * profile.EffectScale,
            "ScorchWaveCaster");
        BeginPlayback();
    }

    private BattleScorchWaveEffect AddEffect(BattleScorchWaveEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleScorchWaveEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleScorchWaveEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, material);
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
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "敏捷豁免成功·半伤" : "敏捷豁免成功");
        if (HasVisibleStatus(hit, impact, "burning"))
            details.Add(BattleStatusSemanticTable.GetDisplayLabel((StringName)"burning"));
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _caster.Position = CasterCastPoint();
        _caster.Seek(f.Time, f.Gather, f.Released && Fact.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleScorchWaveEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleScorchWaveEffect effect in _barriers)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleScorchWaveEffect effect in _burns)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }
}
