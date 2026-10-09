using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial record BattleAnimationPreviewSample
{
    private const int SpectralPreviewLevel = 7;

    private static SkillDefinition SpectralSkill(BattleAnimationPreviewKind kind)
    {
        StringName skillId = kind switch
        {
            BattleAnimationPreviewKind.BoneChill => "mage_bone_chill",
            BattleAnimationPreviewKind.LifeDrain => "mage_life_drain",
            BattleAnimationPreviewKind.PhantomCage => "mage_phantom_cage",
            BattleAnimationPreviewKind.SealOfBinding => "mage_seal_of_binding",
            BattleAnimationPreviewKind.SoulCage => "mage_soul_cage",
            BattleAnimationPreviewKind.TimeDilate => "mage_time_dilate",
            BattleAnimationPreviewKind.ArcaneTurret => "mage_arcane_turret",
            BattleAnimationPreviewKind.CrystalSentinel => "mage_crystal_sentinel",
            BattleAnimationPreviewKind.EmberWisp => "mage_ember_wisp",
            BattleAnimationPreviewKind.FrostSprite => "mage_frost_sprite",
            _ => throw new ArgumentException("Unsupported spectral sample."),
        };
        if (Engine.GetMainLoop() is not SceneTree tree)
            throw new InvalidOperationException("Spectral preview requires the running production content host.");
        ContentSnapshot snapshot = tree.Root
            .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
            .ContentHost.GetSnapshot();
        if (!snapshot.Skills.TryGetValue(skillId, out SkillDefinition skill))
            throw new InvalidOperationException($"Missing production skill definition {skillId}.");
        return skill;
    }

    private static CombatEffectDefinition SpectralDamage(SkillDefinition skill) =>
        skill.CombatProfile.EffectDefinitions.Single(effect =>
            effect.IsUnlockedAtSkillLevel(SpectralPreviewLevel)
            && effect.EffectKind == BattleEffectKind.Damage);

    private static CombatEffectDefinition SpectralStatus(SkillDefinition skill) =>
        skill.CombatProfile.EffectDefinitions.Single(effect =>
            effect.IsUnlockedAtSkillLevel(SpectralPreviewLevel)
            && effect.EffectKind == BattleEffectKind.Status);

    private static int MaximumDamage(CombatEffectDefinition damage) =>
        checked(damage.DiceCount * damage.DiceSides + damage.DiceBonus);

    internal static bool IsSpectralGround(BattleAnimationPreviewKind kind) => kind is
        BattleAnimationPreviewKind.ArcaneTurret
        or BattleAnimationPreviewKind.CrystalSentinel
        or BattleAnimationPreviewKind.EmberWisp
        or BattleAnimationPreviewKind.FrostSprite;

    internal static int SpectralRange(BattleAnimationPreviewKind kind) =>
        SkillEffectiveCombatDefinition.BuildUncached(
            SpectralSkill(kind), SpectralPreviewLevel).RangeValue;

    internal static bool IsElementalTen(BattleAnimationPreviewKind kind) => kind is
        BattleAnimationPreviewKind.InfernoPillar
        or BattleAnimationPreviewKind.MudWave
        or BattleAnimationPreviewKind.PhoenixArc
        or BattleAnimationPreviewKind.PlasmaBeam
        or BattleAnimationPreviewKind.StoneSpike
        or BattleAnimationPreviewKind.ThunderLance
        or BattleAnimationPreviewKind.VoidSpike
        or BattleAnimationPreviewKind.EmberMine
        or BattleAnimationPreviewKind.RunicTrap
        or BattleAnimationPreviewKind.ManaLeech;

    internal static int ElementalRange(BattleAnimationPreviewKind kind) => kind switch
    {
        BattleAnimationPreviewKind.InfernoPillar => 6,
        BattleAnimationPreviewKind.MudWave => 5,
        BattleAnimationPreviewKind.PhoenixArc => 6,
        BattleAnimationPreviewKind.PlasmaBeam => 7,
        BattleAnimationPreviewKind.StoneSpike => 5,
        BattleAnimationPreviewKind.ThunderLance => 6,
        BattleAnimationPreviewKind.VoidSpike => 6,
        BattleAnimationPreviewKind.EmberMine => 5,
        BattleAnimationPreviewKind.RunicTrap => 5,
        BattleAnimationPreviewKind.ManaLeech => 5,
        _ => throw new ArgumentException("Unsupported elemental sample."),
    };

    // Level-seven art samples. Spectral entries read their current production
    // definition; formal command regressions still verify actual outcomes.
    private static BattleAnimationPreviewSample CreateElementalTen(BattleAnimationPreviewSettings settings)
    {
        var spec = settings.Kind switch
        {
            BattleAnimationPreviewKind.InfernoPillar => (BattleGroundPresentationStyle.InfernoPillar, "inferno_pillar", DamageTagKind.Fire, "burning", 6, "agility"),
            BattleAnimationPreviewKind.MudWave => (BattleGroundPresentationStyle.MudWave, "mud_wave", DamageTagKind.PhysicalBlunt, "marked", 5, "willpower"),
            BattleAnimationPreviewKind.PhoenixArc => (BattleGroundPresentationStyle.PhoenixArc, "phoenix_arc", DamageTagKind.Fire, "burning", 6, "agility"),
            BattleAnimationPreviewKind.PlasmaBeam => (BattleGroundPresentationStyle.PlasmaBeam, "plasma_beam", DamageTagKind.Lightning, "shocked", 7, "constitution"),
            BattleAnimationPreviewKind.StoneSpike => (BattleGroundPresentationStyle.StoneSpike, "stone_spike", DamageTagKind.PhysicalPierce, "marked", 5, "willpower"),
            BattleAnimationPreviewKind.ThunderLance => (BattleGroundPresentationStyle.ThunderLance, "thunder_lance", DamageTagKind.Lightning, "shocked", 6, "constitution"),
            BattleAnimationPreviewKind.VoidSpike => (BattleGroundPresentationStyle.VoidSpike, "void_spike", DamageTagKind.NegativeEnergy, "marked", 6, "willpower"),
            BattleAnimationPreviewKind.ArcaneTurret => (BattleGroundPresentationStyle.ArcaneTurret, "arcane_turret", DamageTagKind.Force, "marked", 5, "willpower"),
            BattleAnimationPreviewKind.CrystalSentinel => (BattleGroundPresentationStyle.CrystalSentinel, "crystal_sentinel", DamageTagKind.PhysicalBlunt, "marked", 4, "willpower"),
            BattleAnimationPreviewKind.EmberWisp => (BattleGroundPresentationStyle.EmberWisp, "ember_wisp", DamageTagKind.Fire, "burning", 5, "agility"),
            BattleAnimationPreviewKind.FrostSprite => (BattleGroundPresentationStyle.FrostSprite, "frost_sprite", DamageTagKind.Freeze, "slow", 5, "willpower"),
            BattleAnimationPreviewKind.EmberMine => (BattleGroundPresentationStyle.EmberMine, "ember_mine", DamageTagKind.Fire, "burning", 5, "agility"),
            BattleAnimationPreviewKind.RunicTrap => (BattleGroundPresentationStyle.RunicTrap, "runic_trap", DamageTagKind.Force, "marked", 5, "willpower"),
            BattleAnimationPreviewKind.ManaLeech => (BattleGroundPresentationStyle.ManaLeech, "mana_leech", DamageTagKind.Force, "marked", 5, "willpower"),
            _ => throw new ArgumentException("Unsupported elemental sample."),
        };
        SkillDefinition spectralSkill = IsSpectralGround(settings.Kind) ? SpectralSkill(settings.Kind) : null;
        SkillEffectiveCombatDefinition spectralEffective = spectralSkill == null
            ? null : SkillEffectiveCombatDefinition.BuildUncached(spectralSkill, SpectralPreviewLevel);
        CombatEffectDefinition spectralDamage = spectralSkill == null ? null : SpectralDamage(spectralSkill);
        CombatEffectDefinition spectralStatus = spectralSkill == null ? null : SpectralStatus(spectralSkill);
        bool cone = settings.Kind == BattleAnimationPreviewKind.MudWave;
        bool cross = settings.Kind is BattleAnimationPreviewKind.EmberMine
            or BattleAnimationPreviewKind.RunicTrap or BattleAnimationPreviewKind.ManaLeech;
        bool interrupted = settings.Result == BattleAnimationPreviewResult.Fizzle;
        bool blocked = settings.Result == BattleAnimationPreviewResult.Blocked;
        bool saved = settings.Result == BattleAnimationPreviewResult.Save;
        Vector2I center = new(8, 8);
        Vector2I direction = BattleFacingRules.Direction(settings.Facing);
        Vector2I across = new(-direction.Y, direction.X);
        int maximumRange = spectralEffective?.RangeValue ?? spec.Item5;
        Vector2I sourceCoord = center - direction * Math.Clamp(settings.Distance, 1, maximumRange);
        var source = Unit("preview_caster", "施法者", "player", settings.Appearance,
            sourceCoord, settings.Facing, 0, 100, 0);
        var before = new List<BattleActionUnitSnapshot> { source };
        var after = new List<BattleActionUnitSnapshot> { source };
        var targets = new List<BattleGroundImpactTarget>();
        List<Vector2I> coords;
        if (spectralEffective != null)
        {
            var previewState = new BattleState { map_size = new Vector2I(17, 17) };
            using var grid = new BattleGridService();
            coords = grid.GetAreaCoords(previewState, center,
                spectralEffective.AreaPattern, spectralEffective.AreaValue);
        }
        else
        {
            coords = new List<Vector2I> { center };
            if (cone)
            {
                for (int step = 1; step <= 2; step++)
                    for (int side = -step; side <= step; side++)
                        coords.Add(center + direction * step + across * side);
            }
            else if (cross)
                foreach (Vector2I axis in new[] { Vector2I.Right, Vector2I.Down })
                    foreach (int step in new[] { -2, -1, 1, 2 }) coords.Add(center + axis * step);
            else
                foreach (int step in new[] { -2, -1, 1, 2 }) coords.Add(center + direction * step);
        }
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
            bool damageSaved = saved;
            int fullDamage = spectralDamage == null ? 30 : MaximumDamage(spectralDamage);
            int resolvedDamage = damageSaved ? fullDamage / 2 : fullDamage;
            int absorbed = interrupted || blocked ? 0 : Math.Min(shield, resolvedDamage);
            int damage = interrupted || blocked ? 0
                : spectralDamage == null && shield > 0 ? 0
                : Math.Min(hp, Math.Max(resolvedDamage - absorbed, 0));
            var impact = unit with { Hp = hp - damage, Shield = shield - absorbed, IsAlive = hp > damage };
            StringName statusId = spectralStatus?.StatusId ?? new StringName(spec.Item4);
            int statusPower = spectralStatus?.Power ?? 3;
            StringName[] statuses = !interrupted && !blocked && !saved && impact.IsAlive
                ? new[] { statusId } : Array.Empty<StringName>();
            impact = impact with
            {
                StatusVisuals = statuses.Select(id => new BattleStatusVisualSnapshot(id, statusPower)).ToArray()
            };
            before.Add(unit); after.Add(impact);
            var saves = new List<BattleGroundImpactSave>();
            if (saved)
            {
                if (damageSaved)
                {
                    string damageAbility = spectralDamage?.SaveAbility.ToString()
                        ?? (settings.Kind == BattleAnimationPreviewKind.VoidSpike ? "constitution" : "agility");
                    saves.Add(new(true, true, false, 20, 20, 13, damageAbility, "magic"));
                }
                string statusAbility = spectralStatus?.SaveAbility.ToString() ?? spec.Item6;
                saves.Add(new(true, true, false, 20, 20, 13, statusAbility,
                    "magic"));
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
