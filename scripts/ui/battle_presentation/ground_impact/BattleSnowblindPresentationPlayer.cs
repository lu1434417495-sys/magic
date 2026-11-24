using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Plays one committed snowblind contact. Every carrier corresponds to an
// allowed cell; the slow cue is created only from the impact snapshot.
internal sealed class BattleSnowblindPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_snowblind.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .36,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.24, .57, .16, .39, .61, .61),
        CasterLean = new(-.050f, .016f),
        Recoil = new(3.0f, .09f, .022f, .007f, new Color(.72f, 1.02f, 1.20f), .40f, 1.31f),
        ChargeSound = new(-7, 1.04f),
        ReleaseSound = new(-6, 1.08f),
        ImpactSound = new(-6, 1.06f),
        BlockedSound = new(-6, 1.06f),
        Shake = new(.007f, new BattlePresentationShake.Wave(.12, 157, 127, .23f, .88f, .36f)),
    };

    private readonly List<BattleSnowblindEffect> _ground = new();
    private readonly List<BattleSnowblindEffect> _barriers = new();
    private readonly List<BattleSnowblindEffect> _slows = new();
    private readonly BattleSnowblindEffect _caster;

    internal bool UsesSnowShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
    internal int SlowEffectCount => _slows.Count;

    internal BattleSnowblindPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.Snowblind,
            BattleAnimationTemplateKind.Snowblind, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.18f);
        if (fact.Released && fact.AllowedCells.Count > 0) PreloadShader(ShaderPath);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                _ground.Add(AddEffect(BattleSnowblindEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2, cell.Coord.X * 107 + cell.Coord.Y * 163,
                    width, $"SnowblindCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"Snowblind {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleSnowblindEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 139, width,
                    $"SnowblindBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
            foreach (BattleGroundImpactTarget result in fact.Targets)
            {
                bool slowed = result.AppliedStatusIds.Contains((StringName)"slow")
                    && result.TargetAtImpact.IsAlive
                    && result.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "slow") == true;
                if (!slowed || !TryGetUnitToken(result.TargetBefore.UnitId, out Node2D token)) continue;
                _slows.Add(AddEffect(BattleSnowblindEffectKind.Slow,
                    token.Position + stage.PresentationBodyCenter(token) * new Vector2(1, .76f),
                    token.ZIndex + 3,
                    result.TargetBefore.Anchor.X * 211 + result.TargetBefore.Anchor.Y * 337,
                    width * .70f, $"SnowblindSlow{result.TargetBefore.UnitId}"));
            }
        }
        _caster = AddEffect(BattleSnowblindEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1151, stage.PresentationTileWidth * profile.EffectScale,
            "SnowblindCaster");
        BeginPlayback();
    }

    private BattleSnowblindEffect AddEffect(BattleSnowblindEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleSnowblindEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleSnowblindEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, material);
        return effect;
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float beat = MathF.Sin(Math.Min(1, recovery * 3.0f) * MathF.PI);
        pose.LeanAroundFeet(new Vector2(CastDirection.X * .09f, 1).Normalized(), beat * .022f,
            MathF.Sin(recovery * 15) * beat * .007f, PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose, new Color(.72f, 1.02f, 1.20f), beat * .40f);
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
        if (HasVisibleStatus(hit, impact, "slow"))
            details.Add(BattleStatusSemanticTable.GetDisplayLabel((StringName)"slow"));
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _caster.Position = CasterCastPoint();
        _caster.Seek(f.Time, f.Gather, f.Released && Fact.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleSnowblindEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleSnowblindEffect effect in _barriers)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleSnowblindEffect effect in _slows)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }
}
