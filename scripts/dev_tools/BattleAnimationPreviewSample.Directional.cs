using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial record BattleAnimationPreviewSample
{
    internal static bool IsDirectionalTen(BattleAnimationPreviewKind kind) => kind is
        BattleAnimationPreviewKind.ArcNet or BattleAnimationPreviewKind.FaultLine
        or BattleAnimationPreviewKind.FlameSpear or BattleAnimationPreviewKind.GlacierEdge
        or BattleAnimationPreviewKind.PhaseBeam or BattleAnimationPreviewKind.SoulChain
        or BattleAnimationPreviewKind.ConfusionWave or BattleAnimationPreviewKind.PrismSpray
        or BattleAnimationPreviewKind.ScorchWave or BattleAnimationPreviewKind.Snowblind;

    internal static int DirectionalRange(BattleAnimationPreviewKind kind) => kind switch
    {
        BattleAnimationPreviewKind.PhaseBeam => 7,
        BattleAnimationPreviewKind.FaultLine or BattleAnimationPreviewKind.FlameSpear
            or BattleAnimationPreviewKind.GlacierEdge or BattleAnimationPreviewKind.SoulChain => 6,
        _ => 5,
    };

    // Detached level-seven art samples. The formal command regression separately
    // verifies the production line/cone targeting and actual outcomes.
    private static BattleAnimationPreviewSample CreateDirectionalTen(BattleAnimationPreviewSettings settings)
    {
        var spec = settings.Kind switch
        {
            BattleAnimationPreviewKind.ArcNet => (BattleGroundPresentationStyle.ArcNet, "arc_net", DamageTagKind.Lightning, "shocked", 5, "constitution"),
            BattleAnimationPreviewKind.FaultLine => (BattleGroundPresentationStyle.FaultLine, "fault_line", DamageTagKind.PhysicalBlunt, "marked", 6, "willpower"),
            BattleAnimationPreviewKind.FlameSpear => (BattleGroundPresentationStyle.FlameSpear, "flame_spear", DamageTagKind.Fire, "burning", 6, "agility"),
            BattleAnimationPreviewKind.GlacierEdge => (BattleGroundPresentationStyle.GlacierEdge, "glacier_edge", DamageTagKind.Freeze, "slow", 6, "willpower"),
            BattleAnimationPreviewKind.PhaseBeam => (BattleGroundPresentationStyle.PhaseBeam, "phase_beam", DamageTagKind.Force, "marked", 7, "willpower"),
            BattleAnimationPreviewKind.SoulChain => (BattleGroundPresentationStyle.SoulChain, "soul_chain", DamageTagKind.NegativeEnergy, "marked", 6, "willpower"),
            BattleAnimationPreviewKind.ConfusionWave => (BattleGroundPresentationStyle.ConfusionWave, "confusion_wave", DamageTagKind.Psychic, "marked", 5, "willpower"),
            BattleAnimationPreviewKind.PrismSpray => (BattleGroundPresentationStyle.PrismSpray, "prism_spray", DamageTagKind.Radiant, "marked", 5, "willpower"),
            BattleAnimationPreviewKind.ScorchWave => (BattleGroundPresentationStyle.ScorchWave, "scorch_wave", DamageTagKind.Fire, "burning", 5, "agility"),
            BattleAnimationPreviewKind.Snowblind => (BattleGroundPresentationStyle.Snowblind, "snowblind", DamageTagKind.Freeze, "slow", 5, "willpower"),
            _ => throw new ArgumentException("Unsupported directional sample."),
        };
        bool cone = settings.Kind is BattleAnimationPreviewKind.ConfusionWave or BattleAnimationPreviewKind.PrismSpray
            or BattleAnimationPreviewKind.ScorchWave or BattleAnimationPreviewKind.Snowblind;
        bool interrupted = settings.Result == BattleAnimationPreviewResult.Fizzle;
        bool blocked = settings.Result == BattleAnimationPreviewResult.Blocked;
        bool saved = settings.Result == BattleAnimationPreviewResult.Save;
        Vector2I center = new(8, 8);
        Vector2I direction = BattleFacingRules.Direction(settings.Facing);
        Vector2I across = new(-direction.Y, direction.X);
        Vector2I sourceCoord = center - direction * Math.Clamp(settings.Distance, 1, spec.Item5);
        var source = Unit("preview_caster", "施法者", "player", settings.Appearance,
            sourceCoord, settings.Facing, 0, 100, 0);
        var before = new List<BattleActionUnitSnapshot> { source };
        var after = new List<BattleActionUnitSnapshot> { source };
        var targets = new List<BattleGroundImpactTarget>();
        var coords = new List<Vector2I> { center };
        if (cone)
        {
            for (int step = 1; step <= 2; step++)
                for (int side = -step; side <= step; side++)
                    coords.Add(center + direction * step + across * side);
        }
        else
            foreach (int step in new[] { -2, -1, 1, 2 }) coords.Add(center + direction * step);
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < 17; y++)
            for (int x = 0; x < 17; x++)
            {
                Vector2I coord = new(x, y);
                cells.Add(coord, new(coord, coords.Contains(coord) ? settings.Height : 0, "land", null, null));
            }
        cells[sourceCoord] = new(sourceCoord, 0, "land", null, null);
        int targetIndex = 0;
        foreach (Vector2I coord in coords.Where(coord => coord != sourceCoord).Take(Math.Clamp(settings.Count, 1, 5)))
        {
            int index = targetIndex++;
            int hp = settings.Result == BattleAnimationPreviewResult.Kill ? 18 : 100;
            int shield = settings.Result == BattleAnimationPreviewResult.Shield ? 40 : 0;
            var unit = Unit($"preview_target_{index}", $"敌人 {index + 1}", "enemy", "battle.unit.player.shield_warrior",
                coord, (BattleFacing)(((int)settings.Facing + 2) % 4), cells[coord].Height, hp, shield);
            bool damageSaved = saved && settings.Kind != BattleAnimationPreviewKind.ConfusionWave;
            int damage = interrupted || blocked || shield > 0 ? 0 : damageSaved ? 15 : Math.Min(hp, 30);
            int absorbed = interrupted || blocked ? 0 : Math.Min(shield, 30);
            var impact = unit with { Hp = hp - damage, Shield = shield - absorbed, IsAlive = hp > damage };
            StringName[] statuses = !interrupted && !blocked && !saved && impact.IsAlive
                ? new StringName[] { spec.Item4 } : Array.Empty<StringName>();
            impact = impact with { StatusVisuals = statuses.Select(id => new BattleStatusVisualSnapshot(id, 3)).ToArray() };
            before.Add(unit); after.Add(impact);
            var saves = new List<BattleGroundImpactSave>();
            if (saved)
            {
                if (damageSaved)
                {
                    string damageAbility = settings.Kind is BattleAnimationPreviewKind.GlacierEdge
                        or BattleAnimationPreviewKind.SoulChain or BattleAnimationPreviewKind.Snowblind
                        ? "constitution" : "agility";
                    saves.Add(new(true, true, false, 20, 20, 13, damageAbility, "magic"));
                }
                saves.Add(new(true, true, false, 20, 20, 13, spec.Item6,
                    settings.Kind == BattleAnimationPreviewKind.ConfusionWave ? "illusion" : "magic"));
            }
            if (!interrupted && !blocked)
                targets.Add(new(unit, impact, damage, absorbed, damageSaved, statuses.Contains((StringName)"burning"), false,
                    saves.AsReadOnly(), impact)
                { AppliedStatusIds = statuses, DamagePresentation = new(new[] { new BattleDamageComponent(spec.Item3, damage, absorbed) }) });
        }
        var area = interrupted ? Array.Empty<BattleGroundImpactCell>()
            : coords.Select(coord => new BattleGroundImpactCell(coord, cells[coord].Height)).OrderBy(cell => cell.Coord.Y).ThenBy(cell => cell.Coord.X).ToArray();
        var contacts = blocked ? new[] { new BattleGroundBarrierContact("preview_barrier", "layer", center,
            ((Vector2)sourceCoord).Lerp(center, .8f), settings.Height) } : Array.Empty<BattleGroundBarrierContact>();
        var action = new BattleGroundImpactPresentation(spec.Item1, source, source, center, center, settings.Height,
            interrupted ? BattleGroundImpactOutcome.Interrupted : BattleGroundImpactOutcome.Released,
            area, blocked ? Array.Empty<BattleGroundImpactCell>() : area,
            blocked ? area : Array.Empty<BattleGroundImpactCell>(), contacts,
            before.AsReadOnly(), after.AsReadOnly(), targets.AsReadOnly(), 0, 0, false, after.AsReadOnly())
        { AnimationProfileId = string.IsNullOrEmpty(settings.ProfileId) ? spec.Item2 : settings.ProfileId, SkillLevel = 7 };
        var units = before.ToDictionary(unit => unit.UnitId, unit => new BattleBoardUnitSnapshot(
            unit.UnitId, unit.DisplayName, unit.FactionId, unit.IsAlive, unit.Anchor, new[] { unit.Anchor },
            unit.SpriteAssetId, unit.Hp, unit.MaxHp, unit.Facing, statusVisuals: unit.StatusVisuals));
        var edges = new List<BattleBoardEdgeSnapshot>();
        foreach (var cell in cells.Values)
            foreach (Vector2I side in new[] { Vector2I.Right, Vector2I.Down })
            {
                Vector2I neighbor = cell.Coord + side;
                int low = cells.TryGetValue(neighbor, out var next) ? next.Height : -1;
                if (cell.Height > low) edges.Add(new(cell.Coord, neighbor, side,
                    Enumerable.Range(low + 1, cell.Height - low), BattleEdgeRenderKind.None, 0, cell.Height, false));
            }
        var board = new BattleBoardRenderSnapshot("animation_preview", new(17, 17), "canyon", source.UnitId,
            cells, units, edges, Array.Empty<Vector2I>(), new[] { source.UnitId });
        return new(board, action, center - direction * (settings.Distance / 2), before.AsReadOnly(), after.AsReadOnly());
    }
}
