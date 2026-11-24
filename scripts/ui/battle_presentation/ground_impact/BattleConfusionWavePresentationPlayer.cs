using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Plays one committed confusion-wave ground impact. Area, damage and marked
// status visibility come only from the detached fact.
internal sealed class BattleConfusionWavePresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_confusion_wave.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .38,
        CasterPose = new(.30, .72, .13, .34, .56, .56),
        CasterLean = new(-.055f, .010f),
        Recoil = new(3.2f, -.05f, .018f, .008f, new Color(1.08f, .42f, 1.06f), .32f, 1.25f),
        ChargeSound = new(-7, .76f),
        ReleaseSound = new(-7, .72f),
        ImpactSound = new(-6, .74f),
        BlockedSound = new(-6, .74f),
        Shake = new(.006f, new BattlePresentationShake.Wave(.15, 139, 117, .22f, .82f, .35f)),
    };

    private readonly List<BattleConfusionWaveEffect> _ground = new();
    private readonly List<BattleConfusionWaveEffect> _barriers = new();
    private readonly List<BattleConfusionWaveEffect> _marks = new();
    private readonly BattleConfusionWaveEffect _caster;

    internal bool UsesWaveShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
    internal int MarkEffectCount => _marks.Count;

    internal BattleConfusionWavePresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.ConfusionWave,
            BattleAnimationTemplateKind.ConfusionWave, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.16f);
        if (fact.Released && fact.AllowedCells.Count > 0)
            PreloadShader(ShaderPath);
        if (fact.Released)
        {
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                _ground.Add(AddEffect(BattleConfusionWaveEffectKind.Cell, ground,
                    stage.PresentationDepth(cell.Coord) + 2, cell.Coord.X * 83 + cell.Coord.Y * 149,
                    width, $"ConfusionWaveCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"confusion wave {cell.Coord.X},{cell.Coord.Y}")));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleConfusionWaveEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"ConfusionWaveBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
            foreach (BattleGroundImpactTarget result in fact.Targets)
            {
                bool marked = result.AppliedStatusIds.Contains((StringName)"marked")
                    && result.TargetAtImpact.IsAlive
                    && result.TargetAtImpact.StatusVisuals?.Any(status => status.StatusId == "marked") == true;
                if (!marked || !TryGetUnitToken(result.TargetBefore.UnitId, out Node2D unitToken)) continue;
                _marks.Add(AddEffect(BattleConfusionWaveEffectKind.Mark,
                    unitToken.Position + stage.PresentationBodyCenter(unitToken) * new Vector2(1, .72f),
                    unitToken.ZIndex + 3,
                    result.TargetBefore.Anchor.X * 211 + result.TargetBefore.Anchor.Y * 337, width * .72f,
                    $"ConfusionWaveMark{result.TargetBefore.UnitId}"));
            }
        }
        _caster = AddEffect(BattleConfusionWaveEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1051, stage.PresentationTileWidth * profile.EffectScale,
            "ConfusionWaveCaster");
        BeginPlayback();
    }

    private BattleConfusionWaveEffect AddEffect(BattleConfusionWaveEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial material = null)
    {
        var effect = Resources.Add(new BattleConfusionWaveEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleConfusionWaveEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, material);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        if (AttackFrames != null)
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames,
                ResolveCasterPose(), SourcePose.Scale);
        else
        {
            float cast = Progress(0, ReleaseTime) * (1 - Progress(ContactTime, EndTime));
            SourcePose.LeanAroundFeet(new Vector2(CastDirection.X, -1).Normalized(),
                -.055f * cast, MathF.Sin((float)Elapsed * 11) * .010f * cast,
                PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float beat = MathF.Sin(Math.Min(1, recovery * 3.2f) * MathF.PI);
        pose.LeanAroundFeet(new Vector2(-CastDirection.X * .05f, 1).Normalized(),
            beat * .018f, MathF.Sin(recovery * 18) * beat * .008f,
            PresentationStage.PresentationTileWidth,
            PresentationStage.PresentationBodyCenter(token));
        BattlePresentationHitFeedback.Flash(pose, new Color(1.08f, .42f, 1.06f), beat * .32f);
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _caster.Position = CasterCastPoint();
        _caster.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleConfusionWaveEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleConfusionWaveEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleConfusionWaveEffect effect in _marks)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
    }

    protected override (string Label, string Details) DescribeTargetResult(
        BattleGroundImpactTarget hit, BattleActionUnitSnapshot impact)
    {
        bool missed = hit.HasAttackRoll && !hit.Hit;
        string label = missed ? "未命中" : hit.Damage > 0 ? $"−{hit.Damage}"
            : hit.ShieldAbsorbed > 0 ? $"护盾 −{hit.ShieldAbsorbed}" : hit.Immune ? "免疫" : "抵消";
        var details = new List<string>();
        if (!missed && hit.Critical) details.Add("暴击");
        if (!missed && hit.Damage > 0 && hit.ShieldAbsorbed > 0) details.Add($"护盾 −{hit.ShieldAbsorbed}");
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
        if (HasVisibleStatus(hit, impact, (StringName)"marked"))
            details.Add(BattleStatusSemanticTable.GetDisplayLabel((StringName)"marked"));
        return (label, string.Join(" · ", details));
    }
}
