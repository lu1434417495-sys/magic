using System;
using System.Collections.Generic;
using Godot;

// The mist consumes detached ground-impact facts. It never derives range,
// saves, damage, statuses, persistence, or barrier clipping.
internal sealed class BattleGraveMistPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_grave_mist.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .44,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.26, .69, .11, .30, .51, .72),
        CasterLean = new(-.065f, .019f),
        Recoil = new(3.0f, .07f, .021f, .008f, new Color(.36f, .96f, .76f), .35f, 1.24f),
        ChargeSound = new(-7, .82f),
        ReleaseSound = new(-7, .78f),
        ImpactSound = new(-6, .80f),
        BlockedSound = new(-6, .80f),
        Shake = new(.007f, new(.14, 142, 117, .24f, .92f, .38f)),
    };

    private readonly List<BattleGraveMistEffect> _ground = new();
    private readonly List<BattleGraveMistEffect> _targetClimbs = new();
    private readonly List<BattleGraveMistEffect> _barrierEffects = new();
    private readonly BattleGraveMistEffect _casterEffect;

    internal bool UsesMistShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleGraveMistPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.GraveMist,
            BattleAnimationTemplateKind.GraveMist, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.14f);
        if (fact.Released)
        {
            Vector2 targetCenter = TargetGround;
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 radial = targetCenter - position;
                Vector2 inward = radial.LengthSquared() > .0001f ? radial.Normalized() : CastDirection;
                Vector2 fieldOffset = (position - targetCenter) / Math.Max(width, 1);
                float centerStrength = 1 - Math.Clamp(radial.Length() / Math.Max(width * 2.4f, 1), 0, 1);
                _ground.Add(AddEffect(BattleGraveMistEffectKind.Cell,
                    position,
                    stage.PresentationDepth(cell.Coord) + 2,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"GraveMistCell{cell.Coord.X}_{cell.Coord.Y}",
                    OwnShaderMaterial(ShaderPath, $"grave mist volume {cell.Coord.X},{cell.Coord.Y}"),
                    inward, fieldOffset, centerStrength));
                TrackVisualCell(cell.Coord);
            }

            foreach (BattleGroundImpactTarget hit in fact.Targets)
            {
                bool affected = (!hit.HasAttackRoll || hit.Hit)
                    && (hit.Damage > 0 || hit.ShieldAbsorbed > 0 || hit.AppliedStatusIds.Count > 0);
                if (!affected) continue;
                Vector2 coord = UnitCenter(hit.TargetBefore);
                _targetClimbs.Add(AddEffect(BattleGraveMistEffectKind.TargetClimb,
                    stage.PresentationGroundPosition(coord, hit.TargetBefore.Height),
                    stage.PresentationDepth(coord) + 4,
                    hit.TargetBefore.Anchor.X * 113 + hit.TargetBefore.Anchor.Y * 199,
                    stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.08f),
                    $"GraveMistTargetClimb{hit.TargetBefore.UnitId}"));
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleGraveMistEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 89 + contact.TargetCoord.Y * 127, width,
                    $"GraveMistBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleGraveMistEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 977, stage.PresentationTileWidth * profile.EffectScale,
            "GraveMistCaster");
        BeginPlayback();
    }

    private BattleGraveMistEffect AddEffect(BattleGraveMistEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, ShaderMaterial mistMaterial = null,
        Vector2? inwardDirection = null, Vector2? fieldOffset = null, float centerStrength = 0)
    {
        var effect = Resources.Add(new BattleGraveMistEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleGraveMistEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, PresentationStage.PresentationTileWidth, Profile.EffectTint,
            seed, CastDirection, position, mistMaterial, inwardDirection, fieldOffset,
            centerStrength);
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
        if (HasVisibleStatus(hit, impact, "hex_of_frailty")) details.Add("衰弱咒");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleGraveMistEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleGraveMistEffect effect in _targetClimbs)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleGraveMistEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }
}
