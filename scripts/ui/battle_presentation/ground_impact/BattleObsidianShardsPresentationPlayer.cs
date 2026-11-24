using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A low black-glass blade front sweeps every allowed cell, then commits one
// shared impact. Range, saves, damage, status and barrier clipping stay frozen
// in BattleGroundImpactPresentation.
internal sealed class BattleObsidianShardsPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_obsidian_shards.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .42,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.28, .72, .11, .26, .44, .61),
        CasterLean = new(-.055f, .020f),
        Recoil = new(4.1f, .18f, .026f, .008f, new Color(.74f, .78f, .82f), .46f, 1.55f),
        ChargeSound = new(-7, .84f),
        ReleaseSound = new(-6, .78f),
        ImpactSound = new(-4, .76f),
        BlockedSound = new(-4, .86f),
        Shake = new(.015f, new(.15, 172, 137, .34f, 1.08f, .44f)),
    };

    private readonly List<BattleObsidianShardsEffect> _ground = new();
    private readonly List<BattleObsidianShardsEffect> _barrierEffects = new();
    private readonly BattleObsidianShardsEffect _casterEffect;

    internal bool UsesObsidianSurfaceShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleObsidianShardsPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.ObsidianShards,
            BattleAnimationTemplateKind.ObsidianShards, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.16f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            var cells = fact.AllowedCells.Select(cell => new
            {
                Cell = cell,
                Position = stage.PresentationGroundPosition(cell.Coord, cell.Height),
            }).ToArray();
            float min = cells.Length == 0 ? 0 : cells.Min(entry => entry.Position.Dot(CastDirection));
            float max = cells.Length == 0 ? 1 : cells.Max(entry => entry.Position.Dot(CastDirection));
            float span = Math.Max(stage.PresentationTileWidth * .5f, max - min);
            foreach (var entry in cells)
            {
                float sweepDelay = .30f * (entry.Position.Dot(CastDirection) - min) / span;
                _ground.Add(AddEffect(BattleObsidianShardsEffectKind.Cell,
                    entry.Position, stage.PresentationDepth(entry.Cell.Coord) + 1,
                    entry.Cell.Coord.X * 97 + entry.Cell.Coord.Y * 163, width,
                    $"ObsidianShardsCell{entry.Cell.Coord.X}_{entry.Cell.Coord.Y}", sweepDelay,
                    OwnShaderMaterial(ShaderPath, $"obsidian surface {entry.Cell.Coord.X},{entry.Cell.Coord.Y}")));
                TrackVisualCell(entry.Cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleObsidianShardsEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 2,
                    contact.TargetCoord.X * 101 + contact.TargetCoord.Y * 137, width,
                    $"ObsidianShardsBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleObsidianShardsEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1297, stage.PresentationTileWidth * profile.EffectScale,
            "ObsidianShardsCaster");
        BeginPlayback();
    }

    private BattleObsidianShardsEffect AddEffect(BattleObsidianShardsEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name, float sweepDelay = 0,
        ShaderMaterial surfaceMaterial = null)
    {
        var effect = Resources.Add(new BattleObsidianShardsEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleObsidianShardsEffectKind.Caster
                ? Resources.AdditiveMaterial : surfaceMaterial,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection,
            sweepDelay, surfaceMaterial);
        return effect;
    }

    protected override void OnReleaseReached() => Resources.Play(
        Fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle,
        -6, Fact.Released ? .78f : .9f);

    protected override (string Label, string Details) DescribeTargetResult(BattleGroundImpactTarget hit,
        BattleActionUnitSnapshot impact)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        string label = missed ? "未命中"
            : hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}"
            : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (hit.BonusConditionMet) details.Add("破甲联动");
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
        foreach (BattleObsidianShardsEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleObsidianShardsEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
