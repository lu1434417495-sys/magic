using System;
using System.Collections.Generic;
using Godot;

// The sand bank consumes detached ground-impact facts. It never derives range,
// saves, damage, status application, persistence, or barrier clipping.
internal sealed class BattleSandstormPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_sandstorm.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .42,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.28, .72, .13, .32, .50, .68),
        CasterLean = new(-.055f, .020f),
        Recoil = new(3.15f, .34f, .025f, .010f, new Color(1.08f, .91f, .66f), .30f, 1.35f),
        ChargeSound = new(-6, .88f),
        ReleaseSound = new(-6, .82f),
        ImpactSound = new(-6, .72f),
        BlockedSound = new(-6, .78f),
        Shake = new(.010f, new(.17, 139, 113, .8f, .3f, .42f)),
    };

    private readonly List<BattleSandstormEffect> _ground = new();
    private readonly List<BattleSandstormEffect> _barrierEffects = new();
    private readonly BattleSandstormEffect _casterEffect;

    internal bool UsesSandShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleSandstormPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.Sandstorm,
            BattleAnimationTemplateKind.Sandstorm, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                _ground.Add(AddEffect(BattleSandstormEffectKind.Cell,
                    stage.PresentationGroundPosition(cell.Coord, cell.Height),
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 79 + cell.Coord.Y * 137, width,
                    $"SandstormCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"sandstorm volume {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleSandstormEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 3,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width,
                    $"SandstormBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleSandstormEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 947, stage.PresentationTileWidth * profile.EffectScale,
            "SandstormCaster");
        BeginPlayback();
    }

    private BattleSandstormEffect AddEffect(BattleSandstormEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial sandMaterial = null)
    {
        var effect = Resources.Add(new BattleSandstormEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, sandMaterial);
        return effect;
    }

    protected override void OnAdvanceStep()
    {
        if (Fact.Released && !ImpactApplied && Elapsed >= ContactTime)
            PresentationStage.PresentTerrainFields(Fact.TerrainFieldsAfter);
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
        float fade = Fact.Released
            ? Progress(ContactTime + Profile.ImpactHoldSeconds + Profile.RecoverySeconds * .42f, EndTime)
            : frame.Fade;
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, fade);
        foreach (BattleSandstormEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, fade);
        foreach (BattleSandstormEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, fade);
    }
}
