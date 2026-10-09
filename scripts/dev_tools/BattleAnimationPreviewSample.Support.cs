using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial record BattleAnimationPreviewSample
{
    internal static bool IsSupportControl(BattleAnimationPreviewKind kind) => kind is
        BattleAnimationPreviewKind.ColdSnap or BattleAnimationPreviewKind.DispelWave
        or BattleAnimationPreviewKind.PermafrostField or BattleAnimationPreviewKind.ArcaneAegis
        or BattleAnimationPreviewKind.ManaFont or BattleAnimationPreviewKind.MassHypnosis
        or BattleAnimationPreviewKind.NullZone or BattleAnimationPreviewKind.SleepDust
        or BattleAnimationPreviewKind.SpellTotem or BattleAnimationPreviewKind.Spellward;

    internal static bool IsBeneficialSupport(BattleAnimationPreviewKind kind) => kind is
        BattleAnimationPreviewKind.ArcaneAegis or BattleAnimationPreviewKind.ManaFont
        or BattleAnimationPreviewKind.SpellTotem or BattleAnimationPreviewKind.Spellward;

    internal static bool IsPureStatus(BattleAnimationPreviewKind kind) => IsSupportControl(kind)
        && kind is not (BattleAnimationPreviewKind.ColdSnap or BattleAnimationPreviewKind.DispelWave
            or BattleAnimationPreviewKind.PermafrostField);

    internal static int SupportRange(BattleAnimationPreviewKind kind) => kind switch
    {
        BattleAnimationPreviewKind.ColdSnap or BattleAnimationPreviewKind.DispelWave
            or BattleAnimationPreviewKind.PermafrostField => 5,
        BattleAnimationPreviewKind.MassHypnosis => 7,
        _ => 6,
    };

    // Explicit level-seven art samples. They neither settle combat nor approximate
    // production targeting, saves, damage or status application.
    private static BattleAnimationPreviewSample CreateSupportControl(BattleAnimationPreviewSettings settings)
    {
        var spec = settings.Kind switch
        {
            BattleAnimationPreviewKind.ColdSnap =>
                (BattleGroundPresentationStyle.ColdSnap, "cold_snap", 2, DamageTagKind.Freeze, "freeze_vulnerability", 1),
            BattleAnimationPreviewKind.DispelWave =>
                (BattleGroundPresentationStyle.DispelWave, "dispel_wave", 2, DamageTagKind.Force, "marked", 3),
            BattleAnimationPreviewKind.PermafrostField =>
                (BattleGroundPresentationStyle.PermafrostField, "permafrost_field", 3, DamageTagKind.Freeze, "slow", 3),
            BattleAnimationPreviewKind.ArcaneAegis =>
                (BattleGroundPresentationStyle.ArcaneAegis, "arcane_aegis", 1, DamageTagKind.Unknown, "magic_shield", 3),
            BattleAnimationPreviewKind.ManaFont =>
                (BattleGroundPresentationStyle.ManaFont, "mana_font", 1, DamageTagKind.Unknown, "willpower_save_bonus_up", 3),
            BattleAnimationPreviewKind.MassHypnosis =>
                (BattleGroundPresentationStyle.MassHypnosis, "mass_hypnosis", 2, DamageTagKind.Unknown, "rooted", 3),
            BattleAnimationPreviewKind.NullZone =>
                (BattleGroundPresentationStyle.NullZone, "null_zone", 1, DamageTagKind.Unknown, "rooted", 3),
            BattleAnimationPreviewKind.SleepDust =>
                (BattleGroundPresentationStyle.SleepDust, "sleep_dust", 1, DamageTagKind.Unknown, "sleeping", 1),
            BattleAnimationPreviewKind.SpellTotem =>
                (BattleGroundPresentationStyle.SpellTotem, "spell_totem", 1, DamageTagKind.Unknown, "willpower_save_bonus_up", 3),
            BattleAnimationPreviewKind.Spellward =>
                (BattleGroundPresentationStyle.Spellward, "spellward", 1, DamageTagKind.Unknown, "spellward", 3),
            _ => throw new ArgumentException("Unsupported support/control art sample."),
        };
        bool pureStatus = IsPureStatus(settings.Kind);
        bool friendly = IsBeneficialSupport(settings.Kind);
        bool interrupted = settings.Result == BattleAnimationPreviewResult.Fizzle;
        bool blocked = settings.Result == BattleAnimationPreviewResult.Blocked;
        bool saved = !friendly && settings.Result == BattleAnimationPreviewResult.Save;
        Vector2I center = new(7, 7);
        Vector2I direction = BattleFacingRules.Direction(settings.Facing);
        Vector2I sourceCoord = center - direction * Math.Clamp(settings.Distance, 1, SupportRange(settings.Kind));
        var source = Unit("preview_caster", "施法者", "player", settings.Appearance,
            sourceCoord, settings.Facing, 0, 100, 0);
        var before = new List<BattleActionUnitSnapshot> { source };
        var after = new List<BattleActionUnitSnapshot> { source };
        var targets = new List<BattleGroundImpactTarget>();
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < 15; y++)
            for (int x = 0; x < 15; x++)
            {
                Vector2I coord = new(x, y);
                bool inside = Math.Abs(x - center.X) <= spec.Item3 && Math.Abs(y - center.Y) <= spec.Item3;
                cells.Add(coord, new(coord, inside ? settings.Height : 0, "land", null, null));
            }
        cells[sourceCoord] = new(sourceCoord, 0, "land", null, null);
        Vector2I[] offsets = { Vector2I.Zero, Vector2I.Right, Vector2I.Down, Vector2I.Left, Vector2I.Up };
        for (int i = 0; i < Math.Clamp(settings.Count, 1, offsets.Length); i++)
        {
            Vector2I coord = center + offsets[i];
            if (coord == sourceCoord) continue;
            int hp = !pureStatus && settings.Result == BattleAnimationPreviewResult.Kill ? 18 : 100;
            int shield = !pureStatus && settings.Result == BattleAnimationPreviewResult.Shield ? 40 : 0;
            var unit = Unit($"preview_target_{i}", $"{(friendly ? "友军" : "敌人")} {i + 1}",
                friendly ? "player" : "enemy", "battle.unit.player.shield_warrior", coord,
                (BattleFacing)(((int)settings.Facing + 2) % 4), cells[coord].Height, hp, shield);
            if (settings.Kind == BattleAnimationPreviewKind.ColdSnap)
                unit = unit with { StatusVisuals = Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("bone_chill", 2) }) };
            int damage = pureStatus || interrupted || blocked || shield > 0 ? 0 : saved ? 15 : Math.Min(hp, 30);
            int absorbed = interrupted || blocked ? 0 : Math.Min(shield, 30);
            var impact = unit with { Hp = hp - damage, Shield = shield - absorbed, IsAlive = hp > damage };
            var applied = new List<StringName>();
            if (!interrupted && !blocked && impact.IsAlive && (!saved || settings.Kind == BattleAnimationPreviewKind.ColdSnap))
            {
                applied.Add(spec.Item5);
                if (settings.Kind == BattleAnimationPreviewKind.Spellward) applied.Add("death_ward");
                var statuses = applied.Select(id => new BattleStatusVisualSnapshot(id, spec.Item6)).ToList();
                if (settings.Kind == BattleAnimationPreviewKind.ColdSnap) statuses.Insert(0, new("bone_chill", 2));
                impact = impact with { StatusVisuals = statuses.AsReadOnly() };
            }
            before.Add(unit);
            after.Add(impact);
            if (!interrupted && !blocked)
            {
                var saves = new List<BattleGroundImpactSave>();
                if (saved)
                {
                    (string ability, string tag) = settings.Kind switch
                    {
                        BattleAnimationPreviewKind.ColdSnap or BattleAnimationPreviewKind.PermafrostField
                            => ("constitution", "magic"),
                        BattleAnimationPreviewKind.DispelWave => ("agility", "magic"),
                        BattleAnimationPreviewKind.MassHypnosis => ("willpower", "charm"),
                        BattleAnimationPreviewKind.NullZone => ("strength", "magic"),
                        BattleAnimationPreviewKind.SleepDust => ("willpower", "sleep"),
                        _ => throw new InvalidOperationException("Friendly support samples have no save."),
                    };
                    saves.Add(new(true, true, false, 20, 20, 13, ability, tag));
                    if (settings.Kind is BattleAnimationPreviewKind.DispelWave or BattleAnimationPreviewKind.PermafrostField)
                        saves.Add(new(true, true, false, 20, 20, 13, "willpower", "magic"));
                }
                targets.Add(new(unit, impact, damage, absorbed, saved && !pureStatus, false, false, saves.AsReadOnly(), impact)
                {
                    AppliedStatusIds = applied.AsReadOnly(),
                    DamagePresentation = damage > 0 || absorbed > 0
                        ? new(new[] { new BattleDamageComponent(spec.Item4, damage, absorbed) })
                        : BattleDamagePresentation.Empty,
                });
            }
        }
        var area = new List<BattleGroundImpactCell>();
        if (!interrupted)
            for (int y = -spec.Item3; y <= spec.Item3; y++)
                for (int x = -spec.Item3; x <= spec.Item3; x++)
                {
                    Vector2I coord = center + new Vector2I(x, y);
                    area.Add(new(coord, cells[coord].Height));
                }
        var contacts = blocked
            ? new[] { new BattleGroundBarrierContact("preview_barrier", "layer", center,
                ((Vector2)sourceCoord).Lerp(center, .8f), settings.Height) }
            : Array.Empty<BattleGroundBarrierContact>();
        var action = new BattleGroundImpactPresentation(spec.Item1, source, source, center, center, settings.Height,
            interrupted ? BattleGroundImpactOutcome.Interrupted : BattleGroundImpactOutcome.Released,
            area.AsReadOnly(), blocked ? Array.Empty<BattleGroundImpactCell>() : area.AsReadOnly(),
            blocked ? area.AsReadOnly() : Array.Empty<BattleGroundImpactCell>(), contacts,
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
                if (cell.Height <= low) continue;
                edges.Add(new(cell.Coord, neighbor, side, Enumerable.Range(low + 1, cell.Height - low),
                    BattleEdgeRenderKind.None, 0, cell.Height, false));
            }
        var board = new BattleBoardRenderSnapshot("animation_preview", new(15, 15), "canyon", source.UnitId,
            cells, units, edges, Array.Empty<Vector2I>(), new[] { source.UnitId });
        return new(board, action, center - direction * (settings.Distance / 2), before.AsReadOnly(), after.AsReadOnly());
    }
}
