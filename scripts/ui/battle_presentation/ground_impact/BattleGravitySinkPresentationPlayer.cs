using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Gravity Sink consumes one committed ground-impact fact. It never derives
// range, saves, damage, status application, displacement, height or barriers.
internal sealed class BattleGravitySinkPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .58,
        IncludeStatusOnlyResultLabel = false,
        CasterPose = new(.25, .64, .12, .30, .48, .66),
        CasterLean = new(.055f, .02f),
        Recoil = new(3.2f, 0, 0, .12f, new Color(.83f, .61f, 1.18f), .52f, 1.45f),
        ChargeSound = new(-5, .82f),
        ReleaseSound = new(-5, .72f),
        ImpactSound = new(-3, .68f),
        BlockedSound = new(-3, .74f),
        Shake = new(.020f, new(.20, 88, 112, .18f, 1.2f, 1.3f)),
    };

    private readonly List<BattleGravitySinkEffect> _ground = new();
    private readonly List<BattleGravitySinkEffect> _barrierEffects = new();
    private readonly BattleGravitySinkEffect _casterEffect;

    internal int GroundEffectCount => _ground.Count;

    internal BattleGravitySinkPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.GravitySink,
            BattleAnimationTemplateKind.GravitySink, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.2f);
        if (fact.Released)
        {
            var allowedCells = fact.AllowedCells.ToDictionary(cell => cell.Coord);
            var patches = BuildBasinPatches(fact.AllowedCells);
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                var patch = patches[cell.Coord];
                float CornerDepth(Vector2 point)
                {
                    float weight = Math.Clamp(1 - .65f * point.DistanceTo(patch.Center) / patch.Radius, .1f, 1);
                    return stage.PresentationTileSize.Y * (.22f + .54f * weight) * patch.DepthScale;
                }
                bool HasSameSurface(Vector2I neighbor) => allowedCells.TryGetValue(neighbor, out var adjacent)
                    && adjacent.Height == cell.Height;
                Vector2 ground = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                Vector2 sinkCenter = stage.PresentationGroundPosition(patch.Center, cell.Height);
                float depthWeight = 1 - .65f * ((Vector2)cell.Coord).DistanceTo(patch.Center) / patch.Radius;
                // Shared corner coordinates keep neighboring pieces joined as one basin.
                Vector2 coord = cell.Coord;
                var cornerDepths = new Vector4(
                    CornerDepth(coord + new Vector2(.5f, .5f)),
                    CornerDepth(coord + new Vector2(.5f, -.5f)),
                    CornerDepth(coord + new Vector2(-.5f, -.5f)),
                    CornerDepth(coord + new Vector2(-.5f, .5f)));
                int boundaryEdges = (HasSameSurface(cell.Coord + Vector2I.Right) ? 0 : 1)
                    | (HasSameSurface(cell.Coord + Vector2I.Up) ? 0 : 2)
                    | (HasSameSurface(cell.Coord + Vector2I.Left) ? 0 : 4)
                    | (HasSameSurface(cell.Coord + Vector2I.Down) ? 0 : 8);
                _ground.Add(AddEffect(BattleGravitySinkEffectKind.Cell,
                    ground,
                    stage.PresentationDepth(cell.Coord) + 3,
                    cell.Coord.X * 83 + cell.Coord.Y * 149, width,
                    $"GravitySinkCell{cell.Coord.X}_{cell.Coord.Y}", sinkCenter - ground,
                    depthWeight, cornerDepths, boundaryEdges));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barrierEffects.Add(AddEffect(BattleGravitySinkEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 4,
                    contact.TargetCoord.X * 79 + contact.TargetCoord.Y * 127, width,
                    $"GravitySinkBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleGravitySinkEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1201, stage.PresentationTileWidth * profile.EffectScale,
            "GravitySinkCaster");
        BeginPlayback();
    }

    // Presentation mesh components only: do not bridge a cliff or a clipped gap.
    private static Dictionary<Vector2I, (Vector2 Center, float Radius, float DepthScale)> BuildBasinPatches(
        IReadOnlyList<BattleGroundImpactCell> cells)
    {
        var byCoord = cells.ToDictionary(cell => cell.Coord);
        var remaining = byCoord.Keys.ToHashSet();
        var patches = new Dictionary<Vector2I, (Vector2, float, float)>();
        Vector2I[] directions = { Vector2I.Right, Vector2I.Down, Vector2I.Left, Vector2I.Up };
        while (remaining.Count > 0)
        {
            Vector2I first = remaining.First();
            remaining.Remove(first);
            var component = new List<Vector2I> { first };
            for (int index = 0; index < component.Count; index++)
                foreach (Vector2I direction in directions)
                {
                    Vector2I neighbor = component[index] + direction;
                    if (remaining.Contains(neighbor) && byCoord[neighbor].Height == byCoord[first].Height)
                    {
                        remaining.Remove(neighbor);
                        component.Add(neighbor);
                    }
                }
            Vector2 center = new(component.Average(coord => (float)coord.X),
                component.Average(coord => (float)coord.Y));
            float radius = Math.Max(1, component.Max(coord => ((Vector2)coord).DistanceTo(center)));
            int narrowSpan = Math.Min(component.Max(coord => coord.X) - component.Min(coord => coord.X) + 1,
                component.Max(coord => coord.Y) - component.Min(coord => coord.Y) + 1);
            float depthScale = Math.Clamp((narrowSpan - .5f) / 2.5f, .2f, 1);
            foreach (Vector2I coord in component) patches.Add(coord, (center, radius, depthScale));
        }
        return patches;
    }

    private BattleGravitySinkEffect AddEffect(BattleGravitySinkEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, Vector2? sinkOffset = null, float depthWeight = 1,
        Vector4? cornerDepths = null, int boundaryEdges = 15)
    {
        var effect = Resources.Add(new BattleGravitySinkEffect
        {
            Name = name, Position = position, ZIndex = depth,
            Material = kind == BattleGravitySinkEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection,
            sinkOffset, depthWeight, PresentationStage.PresentationTileSize, cornerDepths, boundaryEdges,
            (PresentationStage.PresentationDepth(Vector2I.One) - PresentationStage.PresentationDepth(Vector2I.Zero)) / 2);
        return effect;
    }

    protected override void UpdateCasterPose()
    {
        if (AttackFrames != null)
            PresentationStage.SetPresentationAttackFrame(SourceToken, AttackFrames, ResolveCasterPose(),
                SourcePose.Scale);
        else
        {
            float cast = Progress(0, ReleaseTime) * (1 - Progress(ContactTime, EndTime));
            SourcePose.LeanAroundFeet(new Vector2(CastDirection.X * .28f, 1).Normalized(),
                .055f * cast, .02f * cast, PresentationStage.PresentationTileWidth,
                PresentationStage.PresentationBodyCenter(SourceToken));
        }
    }

    protected override void UpdateTargetHitFeedback(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token, BattlePresentationBodyPose pose, float recovery)
    {
        if (!IsUnitStruck(result)) return;
        float recoil = MathF.Sin(Math.Min(1, recovery * 3.2f) * MathF.PI);
        pose.LeanAroundFeet(Vector2.Down, 0, recoil * .12f,
            PresentationStage.PresentationTileWidth, PresentationStage.PresentationBodyCenter(token));
        if (GodotObject.IsInstanceValid(pose.Body))
            pose.Body.Position += Vector2.Down * (PresentationStage.PresentationTileWidth * .10f * recoil);
        BattlePresentationHitFeedback.Flash(pose, new Color(.83f, .61f, 1.18f), recoil * .52f);
    }

    protected override void OnUnitImpactApplied(BattleActionUnitSnapshot impact,
        BattleGroundImpactTarget result, Node2D token)
    {
        // Keep participants in the same temporary depth band as the basin.
        // SetPresentationPose restores canonical sorting on completion/cancel.
        if (result != null)
            token.ZIndex += PresentationStage.PresentationDepth(Vector2I.One)
                - PresentationStage.PresentationDepth(Vector2I.Zero);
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
        if (!missed && HasVisibleStatus(hit, impact, "marked")) details.Add("标记");
        return (label, string.Join(" · ", details));
    }

    protected override void SeekEffects(BattleGroundImpactFrame f)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(f.Time, f.Gather, f.Released && Fact.Released,
            f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleGravitySinkEffect effect in _ground)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
        foreach (BattleGravitySinkEffect effect in _barrierEffects)
            effect.Seek(f.Time, f.Gather, f.Released, f.Travel, f.Contact, f.Impact, f.Fade);
    }
}
