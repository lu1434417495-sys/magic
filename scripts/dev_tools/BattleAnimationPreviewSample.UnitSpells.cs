using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial record BattleAnimationPreviewSample
{
    internal static bool IsUnitSpellTen(BattleAnimationPreviewKind kind) => kind is
        BattleAnimationPreviewKind.AshenMark or BattleAnimationPreviewKind.BlackFlame
        or BattleAnimationPreviewKind.BoulderThrow or BattleAnimationPreviewKind.CinderBolt
        or BattleAnimationPreviewKind.ConductiveMark or BattleAnimationPreviewKind.CryoLock
        or BattleAnimationPreviewKind.EarthenGrasp or BattleAnimationPreviewKind.EtherPull
        or BattleAnimationPreviewKind.FearWhisper or BattleAnimationPreviewKind.GlacialPrison;

    internal static bool IsDistinctSpellTen(BattleAnimationPreviewKind kind) => kind is
        BattleAnimationPreviewKind.HexOfFrailty
        or BattleAnimationPreviewKind.IceLance
        or BattleAnimationPreviewKind.ManaBurst
        or BattleAnimationPreviewKind.MemorySpike
        or BattleAnimationPreviewKind.MirrorShard
        or BattleAnimationPreviewKind.PhantasmalBlade
        or BattleAnimationPreviewKind.ShadowBolt
        or BattleAnimationPreviewKind.ShatterLance
        or BattleAnimationPreviewKind.SparkJavelin
        or BattleAnimationPreviewKind.Spellbreaker;

    internal static bool IsSpectralUnit(BattleAnimationPreviewKind kind) => kind is
        BattleAnimationPreviewKind.BoneChill
        or BattleAnimationPreviewKind.LifeDrain
        or BattleAnimationPreviewKind.PhantomCage
        or BattleAnimationPreviewKind.SealOfBinding
        or BattleAnimationPreviewKind.SoulCage
        or BattleAnimationPreviewKind.TimeDilate;

    internal static bool IsUnitSpellSample(BattleAnimationPreviewKind kind) =>
        IsUnitSpellTen(kind) || IsDistinctSpellTen(kind) || IsSpectralUnit(kind);

    // Level-seven art facts; spectral values come from the production definition.
    private static BattleAnimationPreviewSample CreateUnitSpellTen(BattleAnimationPreviewSettings settings)
    {
        var spec = settings.Kind switch
        {
            BattleAnimationPreviewKind.AshenMark => ("ashen_mark", DamageTagKind.Fire, "burning"),
            BattleAnimationPreviewKind.BlackFlame => ("black_flame", DamageTagKind.NegativeEnergy, "marked"),
            BattleAnimationPreviewKind.BoulderThrow => ("boulder_throw", DamageTagKind.PhysicalBlunt, "marked"),
            BattleAnimationPreviewKind.CinderBolt => ("cinder_bolt", DamageTagKind.Fire, "burning"),
            BattleAnimationPreviewKind.ConductiveMark => ("conductive_mark", DamageTagKind.Lightning, "shocked"),
            BattleAnimationPreviewKind.CryoLock => ("cryo_lock", DamageTagKind.Freeze, "frozen"),
            BattleAnimationPreviewKind.EarthenGrasp => ("earthen_grasp", DamageTagKind.PhysicalBlunt, "rooted"),
            BattleAnimationPreviewKind.EtherPull => ("ether_pull", DamageTagKind.Force, "marked"),
            BattleAnimationPreviewKind.FearWhisper => ("fear_whisper", DamageTagKind.Psychic, "marked"),
            BattleAnimationPreviewKind.GlacialPrison => ("glacial_prison", DamageTagKind.Freeze, "frozen"),
            BattleAnimationPreviewKind.HexOfFrailty => ("hex_of_frailty", DamageTagKind.NegativeEnergy, "hex_of_frailty"),
            BattleAnimationPreviewKind.IceLance => ("ice_lance", DamageTagKind.Freeze, "frozen"),
            BattleAnimationPreviewKind.ManaBurst => ("mana_burst", DamageTagKind.Force, "marked"),
            BattleAnimationPreviewKind.MemorySpike => ("memory_spike", DamageTagKind.Psychic, "marked"),
            BattleAnimationPreviewKind.MirrorShard => ("mirror_shard", DamageTagKind.Force, "marked"),
            BattleAnimationPreviewKind.PhantasmalBlade => ("phantasmal_blade", DamageTagKind.Psychic, "marked"),
            BattleAnimationPreviewKind.ShadowBolt => ("shadow_bolt", DamageTagKind.NegativeEnergy, "marked"),
            BattleAnimationPreviewKind.ShatterLance => ("shatter_lance", DamageTagKind.Freeze, "frozen"),
            BattleAnimationPreviewKind.SparkJavelin => ("spark_javelin", DamageTagKind.Lightning, "shocked"),
            BattleAnimationPreviewKind.BoneChill => ("bone_chill", DamageTagKind.NegativeEnergy, "bone_chill"),
            BattleAnimationPreviewKind.LifeDrain => ("life_drain", DamageTagKind.NegativeEnergy, "marked"),
            BattleAnimationPreviewKind.PhantomCage => ("phantom_cage", DamageTagKind.Psychic, "marked"),
            BattleAnimationPreviewKind.SealOfBinding => ("seal_of_binding", DamageTagKind.Force, "marked"),
            BattleAnimationPreviewKind.SoulCage => ("soul_cage", DamageTagKind.NegativeEnergy, "marked"),
            BattleAnimationPreviewKind.TimeDilate => ("time_dilate", DamageTagKind.Force, "marked"),
            BattleAnimationPreviewKind.Spellbreaker => ("spellbreaker", DamageTagKind.Force, "marked"),
            _ => throw new ArgumentException("Unsupported single-unit spell sample."),
        };
        SkillDefinition spectralSkill = IsSpectralUnit(settings.Kind) ? SpectralSkill(settings.Kind) : null;
        SkillEffectiveCombatDefinition spectralEffective = spectralSkill == null
            ? null : SkillEffectiveCombatDefinition.BuildUncached(spectralSkill, SpectralPreviewLevel);
        CombatEffectDefinition spectralDamage = spectralSkill == null ? null : SpectralDamage(spectralSkill);
        CombatEffectDefinition spectralStatus = spectralSkill == null ? null : SpectralStatus(spectralSkill);
        int boardSize = spectralSkill == null ? 17 : 21;
        Vector2I center = spectralSkill == null ? new Vector2I(8, 8) : new Vector2I(10, 10);
        Vector2I direction = BattleFacingRules.Direction(settings.Facing);
        int maximumRange = spectralEffective?.RangeValue
            ?? (settings.Kind == BattleAnimationPreviewKind.EarthenGrasp ? 6 : 7);
        int distance = Math.Clamp(settings.Distance, 1, maximumRange);
        Vector2I sourceCoord = center - direction * distance;
        var source = Unit("preview_caster", "施法者", "player", settings.Appearance, sourceCoord, settings.Facing, 0, 100, 0);
        bool released = settings.Result != BattleAnimationPreviewResult.Fizzle;
        bool blocked = settings.Result == BattleAnimationPreviewResult.Blocked;
        bool hit = released && !blocked && settings.Result != BattleAnimationPreviewResult.Miss;
        int hp = settings.Result == BattleAnimationPreviewResult.Kill ? 18 : 100;
        int shield = settings.Result == BattleAnimationPreviewResult.Shield ? 40 : 0;
        var target = Unit("preview_target", "敌人", "enemy", "battle.unit.player.shield_warrior",
            center, (BattleFacing)(((int)settings.Facing + 2) % 4), settings.Height, hp, shield);
        int normalDamage = spectralDamage == null ? 30 : MaximumDamage(spectralDamage);
        int resolvedDamage = settings.Result == BattleAnimationPreviewResult.Critical
            ? spectralDamage == null ? 48 : checked(
                normalDamage + spectralDamage.DiceCount * spectralDamage.DiceSides)
            : normalDamage;
        int absorbed = hit ? Math.Min(shield, resolvedDamage) : 0;
        int damage = !hit ? 0
            : spectralDamage == null && shield > 0 ? 0
            : Math.Min(hp, Math.Max(resolvedDamage - absorbed, 0));
        var applied = new List<BattleUnitSpellStatusPresentation>();
        if (hit && hp > damage)
        {
            StringName statusId = spectralStatus?.StatusId ?? new StringName(spec.Item3);
            int statusDuration = spectralStatus?.DurationTu
                ?? (settings.Kind is BattleAnimationPreviewKind.EarthenGrasp
                    or BattleAnimationPreviewKind.IceLance or BattleAnimationPreviewKind.SparkJavelin
                    or BattleAnimationPreviewKind.BoneChill ? 80 : 120);
            applied.Add(new(statusId, statusDuration));
            if (settings.Kind == BattleAnimationPreviewKind.EarthenGrasp) applied.Add(new("slow", 40));
        }
        int statusPower = spectralStatus?.Power ?? (settings.Kind switch
        {
            BattleAnimationPreviewKind.IceLance => 1,
            BattleAnimationPreviewKind.BoneChill => 1,
            BattleAnimationPreviewKind.SparkJavelin => 2,
            _ => 3,
        });
        var impact = target with { Hp = hp - damage, Shield = shield - absorbed, IsAlive = hp > damage,
            StatusVisuals = applied.Select(s => new BattleStatusVisualSnapshot(s.StatusId, statusPower)).ToArray() };
        var action = new BattleUnitSpellPresentation(source, target, source, impact, impact, settings.Facing,
            released, hit, settings.Result == BattleAnimationPreviewResult.Critical, damage, absorbed,
            blocked, blocked ? ((Vector2)sourceCoord).Lerp(center, .65f) : null, settings.Height,
            string.IsNullOrEmpty(settings.ProfileId) ? spec.Item1 : settings.ProfileId)
        {
            AppliedStatuses = applied.AsReadOnly(),
            DamagePresentation = new(new[] { new BattleDamageComponent(spec.Item2, damage, absorbed) }),
        };
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < boardSize; y++)
            for (int x = 0; x < boardSize; x++)
            {
                Vector2I coord = new(x, y);
                cells.Add(coord, new(coord, coord == center ? settings.Height : 0, "land", null, null));
            }
        var edges = new List<BattleBoardEdgeSnapshot>();
        foreach (var cell in cells.Values)
            foreach (Vector2I side in new[] { Vector2I.Right, Vector2I.Down })
            {
                Vector2I neighbor = cell.Coord + side;
                int low = cells.TryGetValue(neighbor, out var next) ? next.Height : -1;
                if (cell.Height > low) edges.Add(new(cell.Coord, neighbor, side,
                    Enumerable.Range(low + 1, cell.Height - low), BattleEdgeRenderKind.None, 0, cell.Height, false));
            }
        var before = new[] { source, target };
        var units = before.ToDictionary(u => u.UnitId, u => new BattleBoardUnitSnapshot(u.UnitId, u.DisplayName,
            u.FactionId, u.IsAlive, u.Anchor, new[] { u.Anchor }, u.SpriteAssetId, u.Hp, u.MaxHp, u.Facing,
            statusVisuals: u.StatusVisuals));
        var board = new BattleBoardRenderSnapshot("animation_preview", new(boardSize, boardSize), "canyon", source.UnitId,
            cells, units, edges, Array.Empty<Vector2I>(), new[] { source.UnitId });
        return new(board, action, center - direction * (distance / 2), before, new[] { source, impact });
    }
}
