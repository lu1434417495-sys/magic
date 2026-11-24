using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Decorative lightning branches share one committed ground contact. This player never
// derives range, saves, damage, status application, or barrier clipping.
internal sealed class BattleStormCallPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .54,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.28, .72, .13, .32, .50, .68),
        CasterLean = new(-.065f, .022f),
        Recoil = new(3.4f, .18f, .032f, .014f, new Color(.72f, 1.12f, 1.24f), .48f, 1.45f),
        ChargeSound = new(-5),
        ReleaseSound = new(-5),
        ImpactSound = new(-4),
        BlockedSound = new(-4),
        Shake = new(.014f, new BattlePresentationShake.Wave(.14, 172, 139, .2f, 1.1f, .48f)),
    };

    private readonly List<BattleStormCallEffect> _ground = new();
    private readonly List<BattleStormCallRangeMarker> _rangeMarkers = new();
    private readonly List<BattleStormCallEffect> _barrierEffects = new();
    private readonly BattleStormCallEffect _casterEffect;
    private readonly BattleStormCallEffect _trunkEffect;
    private ShaderMaterial _cloudMaterial;

    internal int GroundEffectCount => _ground.Count;

    internal BattleStormCallPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options, BattleGroundPresentationStyle.StormCall,
            BattleAnimationTemplateKind.StormCall, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.15f);
        if (fact.Released)
        {
            BattleGroundImpactCell focusCell = fact.AllowedCells
                .OrderBy(cell => (cell.Coord - fact.TargetCoord).LengthSquared())
                .ThenBy(cell => cell.Coord.Y).ThenBy(cell => cell.Coord.X).FirstOrDefault();
            Vector2 focusGround = focusCell == null ? TargetGround
                : stage.PresentationGroundPosition(focusCell.Coord, focusCell.Height);
            Vector2[] groundPoints = fact.AllowedCells.Select(cell =>
                stage.PresentationGroundPosition(cell.Coord, cell.Height)).ToArray();
            float left = groundPoints.Length > 0 ? groundPoints.Min(point => point.X) : TargetGround.X;
            float right = groundPoints.Length > 0 ? groundPoints.Max(point => point.X) : TargetGround.X;
            float top = groundPoints.Length > 0 ? groundPoints.Min(point => point.Y) : TargetGround.Y;
            Vector2 cloudCenter = new((left + right) * .5f, top - width * 1.36f);
            if (groundPoints.Length > 0)
            {
                _cloudMaterial = OwnShaderMaterial("res://assets/shaders/battle_storm_cloud.gdshader",
                    "storm cloud volume");
                _cloudMaterial.SetShaderParameter("tear_direction", CastDirection);
                var cloud = Resources.Add(new BattleStormCloudEffect
                {
                    Name = "StormCallCloud", Position = cloudCenter, Material = _cloudMaterial,
                    ZIndex = fact.AllowedCells.Max(cell => stage.PresentationDepth(cell.Coord)) + 5,
                });
                cloud.Configure(new Vector2(Math.Max(width * 2.5f, right - left + width * 1.5f), width * 1.65f));

                Vector2 trunkGround = focusGround;
                Vector2 trunkCloud = new(trunkGround.X + CastDirection.X * width * .08f,
                    cloudCenter.Y + width * .14f);
                _trunkEffect = AddEffect(BattleStormCallEffectKind.Trunk,
                    trunkGround, stage.PresentationDepth(focusCell.Coord) + 4,
                    1423, width * 1.08f, "StormCallTrunk", trunkCloud - trunkGround);

                var allowedCoords = fact.AllowedCells.Select(cell => cell.Coord).ToHashSet();
                foreach (BattleGroundImpactCell cell in fact.AllowedCells)
                {
                    bool boundary = !allowedCoords.Contains(cell.Coord + Vector2I.Left)
                        || !allowedCoords.Contains(cell.Coord + Vector2I.Right)
                        || !allowedCoords.Contains(cell.Coord + Vector2I.Up)
                        || !allowedCoords.Contains(cell.Coord + Vector2I.Down);
                    if (!boundary) continue;
                    var marker = Resources.Add(new BattleStormCallRangeMarker
                    {
                        Name = $"StormCallRange{cell.Coord.X}_{cell.Coord.Y}",
                        Position = stage.PresentationGroundPosition(cell.Coord, cell.Height),
                        ZIndex = stage.PresentationDepth(cell.Coord) - 1,
                    });
                    marker.Configure(stage.PresentationTileSize);
                    _rangeMarkers.Add(marker);
                }
            }
            foreach (var cell in fact.AllowedCells)
            {
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                bool affectedTarget = fact.Targets.Any(target =>
                    target.TargetBefore.Anchor == cell.Coord);
                Vector2 branchJunction = focusGround.Lerp(
                    new Vector2(focusGround.X, cloudCenter.Y + width * .18f), .58f);
                _ground.Add(AddEffect(BattleStormCallEffectKind.Cell,
                    ground,
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 73 + cell.Coord.Y * 131, width,
                    $"StormCallCell{cell.Coord.X}_{cell.Coord.Y}", branchJunction - ground,
                    affectedTarget ? .78f : 0f));
                TrackVisualCell(cell.Coord);
            }
            foreach (var contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleStormCallEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 71 + contact.TargetCoord.Y * 113, width,
                    $"StormCallBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleStormCallEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 917, stage.PresentationTileWidth * profile.EffectScale,
            "StormCallCaster");
        BeginPlayback();
    }

    private BattleStormCallEffect AddEffect(BattleStormCallEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, Vector2? cloudOrigin = null, float intensity = 1)
    {
        var effect = Resources.Add(new BattleStormCallEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = Resources.AdditiveMaterial,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, cloudOrigin, intensity);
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
        if (hit.DamageSaveSucceeded) details.Add(hit.Damage > 0 ? "豁免成功·半伤" : "豁免成功");
        if (HasVisibleStatus(hit, impact, "shocked")) details.Add("感电");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _casterEffect.Position = CasterCastPoint();
        if (_cloudMaterial != null)
        {
            float secondsAfterContact = (float)Math.Max(0, Elapsed - ContactTime);
            float discharge = f.Contact
                ? MathF.Exp(-secondsAfterContact * 15) + .4f * MathF.Exp(-MathF.Pow((secondsAfterContact - .12f) / .032f, 2))
                : .08f * f.Travel * (.5f + .5f * MathF.Sin(f.Time * 38));
            _cloudMaterial.SetShaderParameter("elapsed", f.Time);
            _cloudMaterial.SetShaderParameter("formation", Math.Min(1, f.Gather * 1.5f));
            _cloudMaterial.SetShaderParameter("dissipation", f.Fade);
            _cloudMaterial.SetShaderParameter("discharge", Math.Min(1, discharge));
        }
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, f.Fade);
        _trunkEffect?.Seek(f.Time, f.Gather, f.Released, f.Travel,
            f.Contact, f.Impact, f.Fade);
        foreach (var marker in _rangeMarkers) marker.Seek(f.Gather, f.Contact, f.Fade);
        foreach (var effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (var effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }

    protected override void OnDisposing() => _cloudMaterial = null;
}
