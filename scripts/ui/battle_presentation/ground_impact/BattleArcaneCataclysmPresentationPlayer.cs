using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A violet arcane collapse consumes one committed ground-impact fact. Every
// rendered cell, height, barrier contact, target result and status comes from
// BattleGroundImpactPresentation; the player never re-runs combat rules.
internal sealed class BattleArcaneCataclysmPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_arcane_cataclysm.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .36,
        CasterPose = new(.24, .68, .10, .27, .46, .66),
        CasterLean = new(-.065f, .022f),
        Recoil = new(3.7f, .14f, .031f, .010f, new Color(1.02f, .84f, 1.18f), .48f, 1.48f),
        ChargeSound = new(-6, .78f),
        ReleaseSound = new(-6, .72f),
        ImpactSound = new(-3, .68f),
        BlockedSound = new(-3, .82f),
        Shake = new(.017f, new BattlePresentationShake.Wave(.17, 179, 143, .27f, 1.12f, .49f)),
    };

    private readonly List<BattleArcaneCataclysmEffect> _ground = new();
    private readonly List<BattleArcaneCataclysmEffect> _barrierEffects = new();
    private readonly BattleArcaneCataclysmEffect _casterEffect;
    private readonly BattleArcaneCataclysmEffect _focalEffect;

    internal bool UsesArcaneVolumeShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;
    internal int BarrierEffectCount => _barrierEffects.Count;

    internal BattleArcaneCataclysmPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.ArcaneCataclysm,
            BattleAnimationTemplateKind.ArcaneCataclysm, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);

            BattleGroundImpactCell focusCell = fact.AllowedCells
                .OrderBy(cell => (cell.Coord - fact.TargetCoord).LengthSquared())
                .ThenBy(cell => cell.Coord.Y).ThenBy(cell => cell.Coord.X).FirstOrDefault();
            Vector2 targetCenter = focusCell == null ? TargetGround
                : stage.PresentationGroundPosition(focusCell.Coord, focusCell.Height);
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 radial = position - targetCenter;
                float radialDelay = Math.Clamp(radial.Length() / Math.Max(width * 4.4f, 1), 0, 1) * .17f;
                Vector2 inward = radial.LengthSquared() > .0001f ? -radial.Normalized() : Vector2.Zero;
                Vector2 fieldOffset = radial / Math.Max(width, 1);
                float centerStrength = 1 - Math.Clamp(radial.Length() / Math.Max(width * 3.4f, 1), 0, 1);
                int seed = cell.Coord.X * 103 + cell.Coord.Y * 181;
                _ground.Add(AddEffect(BattleArcaneCataclysmEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 2, seed, width,
                    $"ArcaneCataclysmCell{cell.Coord.X}_{cell.Coord.Y}", radialDelay,
                    OwnShaderMaterial(ShaderPath, $"arcane cataclysm volume {cell.Coord.X},{cell.Coord.Y}"),
                    inward, fieldOffset, centerStrength, cell.Coord == fact.TargetCoord));
                TrackVisualCell(cell.Coord);
            }

            if (fact.AllowedCells.Count > 0)
            {
                float farthest = fact.AllowedCells.Max(cell =>
                    stage.PresentationGroundPosition(cell.Coord, cell.Height).DistanceTo(targetCenter));
                _focalEffect = AddEffect(BattleArcaneCataclysmEffectKind.FocalCore,
                    targetCenter, stage.PresentationDepth(focusCell.Coord) + 5, 1879,
                    Math.Max(stage.PresentationTileWidth * Math.Max(3.1f, profile.EffectScale * 3.4f),
                        farthest * 1.72f),
                    "ArcaneCataclysmFocalCore", 0,
                    OwnShaderMaterial(ShaderPath,
                        $"arcane cataclysm volume {focusCell.Coord.X},{focusCell.Coord.Y}"),
                    null, null, 1, true);
            }

            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleArcaneCataclysmEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 109 + contact.TargetCoord.Y * 151, width,
                    $"ArcaneCataclysmBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }

        _casterEffect = AddEffect(BattleArcaneCataclysmEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1601, stage.PresentationTileWidth * profile.EffectScale,
            "ArcaneCataclysmCaster");
        BeginPlayback();
    }

    private BattleArcaneCataclysmEffect AddEffect(BattleArcaneCataclysmEffectKind kind,
        Vector2 position, int depth, int seed, float width, string name, float collapseDelay = 0,
        ShaderMaterial arcaneMaterial = null, Vector2? inwardDirection = null,
        Vector2? fieldOffset = null, float centerStrength = 0, bool isCenter = false)
    {
        var effect = Resources.Add(new BattleArcaneCataclysmEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleArcaneCataclysmEffectKind.Caster
                ? Resources.AdditiveMaterial : arcaneMaterial,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection,
            collapseDelay, arcaneMaterial, inwardDirection, fieldOffset, centerStrength, isCenter);
        return effect;
    }

    protected override void OnReleaseReached() =>
        Resources.Play(Fact.Released ? BattleAnimationSound.Flight : BattleAnimationSound.Fizzle,
            -6, Fact.Released ? .72f : .9f);

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        _focalEffect?.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
            frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleArcaneCataclysmEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleArcaneCataclysmEffect effect in _barrierEffects)
            effect.Seek(frame.Time, frame.Gather, frame.Released, frame.Travel,
                frame.Contact, frame.Impact, frame.Fade);
    }

    protected override (string Label, string Details) DescribeTargetResult(
        BattleGroundImpactTarget hit, BattleActionUnitSnapshot impact)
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
        if (HasVisibleStatus(hit, impact, (StringName)"marked"))
            details.Add("奥术脆弱");
        return (label, string.Join(" · ", details));
    }
}
