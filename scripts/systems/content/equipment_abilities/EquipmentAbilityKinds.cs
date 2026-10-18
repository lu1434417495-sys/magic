#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

/// <summary>Closed set of equipment-ability action kinds; <c>None</c> is never published.</summary>
public enum EquipmentAbilityActionKind
{
    None = 0,
    AddDamageDice,
    ImmediateWeaponAttack,
    DealDamage,
    Heal,
    HealFromFact,
    AttackRollBonus,
    AttackRollAdvantage,
    CriticalHitOverride,
    AttackDefenseModifier,
    DamageRollModeOverride,
    DamageReduction,
    GrantMitigationTier,
    LootQuantityMultiplier,
    ApplyStatus,
    ModifyActionPoints,
    ScheduleAreaEffect,
    ApplyBattleTerrainEffectAfterCheck,
    ApplyEdgeFeature,
    ModifyAbilityState,
    MarkTarget,
    ClearStatus,
    TriggerSkill,
    SummonUnits,
    CommandSummonedUnits,
    ConsumeSummonedUnits,
    ConsumeStatusStacks,
    SummonedUnitAttackRollModifier,
    EquipmentDurabilityDamage,
}

/// <summary>Closed set of condition leaf kinds; <c>None</c> is never published.</summary>
public enum EquipmentAbilityConditionKind
{
    None = 0,
    HasStatus,
    CompareFact,
    HasEquipmentTag,
}

/// <summary>
/// Closed set of condition facts. <c>None</c> is the fact id of a literal query. The last
/// two members are runtime-only: the reaction evaluator reads them from event context but
/// content may not author them (<see cref="EquipmentAbilityKindWire.IsWireAuthorable"/>).
/// </summary>
public enum EquipmentAbilityFactKind
{
    None = 0,
    CreatureTypeTags,
    BattleEnvironmentTag,
    HpPercentBp,
    HpBefore,
    HpBeforePercentBp,
    CriticalHit,
    HpDamage,
    OriginalTypeHpDamage,
    RawDamage,
    DamageTag,
    IsEquipmentGenerated,
    IsSelfDamage,
    IsOpposingFaction,
    SkillDamagedTargetCount,
    SkillKilledTargetCount,
    SkillHpDamageDealt,
    SkillMovedTargetCount,
    SkillUnmovedTargetCount,
    BodySize,
    AttributeValue,
    CurrentTu,
    CurrentActionPoints,
    EquipmentAbilityState,
    KillSourceIsAttack,
    KillSourceEquipmentInstanceMatches,
    KillSourceBindingMatches,
    EquipmentTargetMarkMatches,
    EquipmentTargetMarkStacks,
    ExpiredTargetMarkMatches,
    StatusStacks,
    NearbyEnemyCount,
    NearbyUnitCount,
    NearbyAllyCount,
    SummonedUnitCount,
    SourceStatusTotalStacks,
    UnitDistance,
    WeaponRangeType,
    SaveTag,
    WeaponProfileKind,
    WeaponItemTags,
    SkillId,
    EnteredUnitId,
    EffectCategories,
    DamageOriginKind,
}

/// <summary>
/// The only mapping between the typed kinds and their JSON wire ids. Content parses wire
/// ids at the projection boundary; previews and reports write wire ids back through
/// <c>ToWireId</c>. Unknown ids never become a kind.
/// </summary>
internal static class EquipmentAbilityKindWire
{
    private static readonly (EquipmentAbilityActionKind Kind, string WireId)[] ActionWire =
    {
        (EquipmentAbilityActionKind.AddDamageDice, "add_damage_dice"),
        (EquipmentAbilityActionKind.ImmediateWeaponAttack, "immediate_weapon_attack"),
        (EquipmentAbilityActionKind.DealDamage, "deal_damage"),
        (EquipmentAbilityActionKind.Heal, "heal"),
        (EquipmentAbilityActionKind.HealFromFact, "heal_from_fact"),
        (EquipmentAbilityActionKind.AttackRollBonus, "attack_roll_bonus"),
        (EquipmentAbilityActionKind.AttackRollAdvantage, "attack_roll_advantage"),
        (EquipmentAbilityActionKind.CriticalHitOverride, "critical_hit_override"),
        (EquipmentAbilityActionKind.AttackDefenseModifier, "attack_defense_modifier"),
        (EquipmentAbilityActionKind.DamageRollModeOverride, "damage_roll_mode_override"),
        (EquipmentAbilityActionKind.DamageReduction, "damage_reduction"),
        (EquipmentAbilityActionKind.GrantMitigationTier, "grant_mitigation_tier"),
        (EquipmentAbilityActionKind.LootQuantityMultiplier, "loot_quantity_multiplier"),
        (EquipmentAbilityActionKind.ApplyStatus, "apply_status"),
        (EquipmentAbilityActionKind.ModifyActionPoints, "modify_action_points"),
        (EquipmentAbilityActionKind.ScheduleAreaEffect, "schedule_area_effect"),
        (EquipmentAbilityActionKind.ApplyBattleTerrainEffectAfterCheck, "apply_battle_terrain_effect_after_check"),
        (EquipmentAbilityActionKind.ApplyEdgeFeature, "apply_edge_feature"),
        (EquipmentAbilityActionKind.ModifyAbilityState, "modify_ability_state"),
        (EquipmentAbilityActionKind.MarkTarget, "mark_target"),
        (EquipmentAbilityActionKind.ClearStatus, "clear_status"),
        (EquipmentAbilityActionKind.TriggerSkill, "trigger_skill"),
        (EquipmentAbilityActionKind.SummonUnits, "summon_units"),
        (EquipmentAbilityActionKind.CommandSummonedUnits, "command_summoned_units"),
        (EquipmentAbilityActionKind.ConsumeSummonedUnits, "consume_summoned_units"),
        (EquipmentAbilityActionKind.ConsumeStatusStacks, "consume_status_stacks"),
        (EquipmentAbilityActionKind.SummonedUnitAttackRollModifier, "summoned_unit_attack_roll_modifier"),
        (EquipmentAbilityActionKind.EquipmentDurabilityDamage, "equipment_durability_damage"),
    };

    private static readonly (EquipmentAbilityConditionKind Kind, string WireId)[] ConditionWire =
    {
        (EquipmentAbilityConditionKind.HasStatus, "has_status"),
        (EquipmentAbilityConditionKind.CompareFact, "compare_fact"),
        (EquipmentAbilityConditionKind.HasEquipmentTag, "has_equipment_tag"),
    };

    private static readonly (EquipmentAbilityFactKind Kind, string WireId)[] FactWire =
    {
        (EquipmentAbilityFactKind.CreatureTypeTags, "creature_type_tags"),
        (EquipmentAbilityFactKind.BattleEnvironmentTag, "battle_environment_tag"),
        (EquipmentAbilityFactKind.HpPercentBp, "hp_percent_bp"),
        (EquipmentAbilityFactKind.HpBefore, "hp_before"),
        (EquipmentAbilityFactKind.HpBeforePercentBp, "hp_before_percent_bp"),
        (EquipmentAbilityFactKind.CriticalHit, "critical_hit"),
        (EquipmentAbilityFactKind.HpDamage, "hp_damage"),
        (EquipmentAbilityFactKind.OriginalTypeHpDamage, "original_type_hp_damage"),
        (EquipmentAbilityFactKind.RawDamage, "raw_damage"),
        (EquipmentAbilityFactKind.DamageTag, "damage_tag"),
        (EquipmentAbilityFactKind.IsEquipmentGenerated, "is_equipment_generated"),
        (EquipmentAbilityFactKind.IsSelfDamage, "is_self_damage"),
        (EquipmentAbilityFactKind.IsOpposingFaction, "is_opposing_faction"),
        (EquipmentAbilityFactKind.SkillDamagedTargetCount, "skill_damaged_target_count"),
        (EquipmentAbilityFactKind.SkillKilledTargetCount, "skill_killed_target_count"),
        (EquipmentAbilityFactKind.SkillHpDamageDealt, "skill_hp_damage_dealt"),
        (EquipmentAbilityFactKind.SkillMovedTargetCount, "skill_moved_target_count"),
        (EquipmentAbilityFactKind.SkillUnmovedTargetCount, "skill_unmoved_target_count"),
        (EquipmentAbilityFactKind.BodySize, "body_size"),
        (EquipmentAbilityFactKind.AttributeValue, "attribute_value"),
        (EquipmentAbilityFactKind.CurrentTu, "current_tu"),
        (EquipmentAbilityFactKind.CurrentActionPoints, "current_action_points"),
        (EquipmentAbilityFactKind.EquipmentAbilityState, "equipment_ability_state"),
        (EquipmentAbilityFactKind.KillSourceIsAttack, "kill_source_is_attack"),
        (EquipmentAbilityFactKind.KillSourceEquipmentInstanceMatches, "kill_source_equipment_instance_matches"),
        (EquipmentAbilityFactKind.KillSourceBindingMatches, "kill_source_binding_matches"),
        (EquipmentAbilityFactKind.EquipmentTargetMarkMatches, "equipment_target_mark_matches"),
        (EquipmentAbilityFactKind.EquipmentTargetMarkStacks, "equipment_target_mark_stacks"),
        (EquipmentAbilityFactKind.ExpiredTargetMarkMatches, "expired_target_mark_matches"),
        (EquipmentAbilityFactKind.StatusStacks, "status_stacks"),
        (EquipmentAbilityFactKind.NearbyEnemyCount, "nearby_enemy_count"),
        (EquipmentAbilityFactKind.NearbyUnitCount, "nearby_unit_count"),
        (EquipmentAbilityFactKind.NearbyAllyCount, "nearby_ally_count"),
        (EquipmentAbilityFactKind.SummonedUnitCount, "summoned_unit_count"),
        (EquipmentAbilityFactKind.SourceStatusTotalStacks, "source_status_total_stacks"),
        (EquipmentAbilityFactKind.UnitDistance, "unit_distance"),
        (EquipmentAbilityFactKind.WeaponRangeType, "weapon_range_type"),
        (EquipmentAbilityFactKind.SaveTag, "save_tag"),
        (EquipmentAbilityFactKind.WeaponProfileKind, "weapon_profile_kind"),
        (EquipmentAbilityFactKind.WeaponItemTags, "weapon_item_tags"),
        (EquipmentAbilityFactKind.SkillId, "skill_id"),
        (EquipmentAbilityFactKind.EnteredUnitId, "entered_unit_id"),
        (EquipmentAbilityFactKind.EffectCategories, "effect_categories"),
        (EquipmentAbilityFactKind.DamageOriginKind, "damage_origin_kind"),
    };

    private static readonly IReadOnlyDictionary<string, EquipmentAbilityActionKind> ActionByWire = Index(ActionWire);
    private static readonly IReadOnlyDictionary<string, EquipmentAbilityConditionKind> ConditionByWire = Index(ConditionWire);
    private static readonly IReadOnlyDictionary<string, EquipmentAbilityFactKind> FactByWire = Index(FactWire);

    /// <summary>Wire ids of every action kind, in declaration order.</summary>
    internal static IReadOnlyList<string> ActionWireIds { get; } = WireIds(ActionWire);

    /// <summary>Wire ids of every condition kind, in declaration order.</summary>
    internal static IReadOnlyList<string> ConditionWireIds { get; } = WireIds(ConditionWire);

    /// <summary>Wire ids content may author, in declaration order (runtime-only facts excluded).</summary>
    internal static IReadOnlyList<string> AuthorableFactWireIds { get; } = AuthorableFacts();

    internal static string ToWireId(EquipmentAbilityActionKind kind) => Find(ActionWire, kind);

    internal static string ToWireId(EquipmentAbilityConditionKind kind) => Find(ConditionWire, kind);

    internal static string ToWireId(EquipmentAbilityFactKind kind) => Find(FactWire, kind);

    internal static bool TryParseAction(string? wireId, out EquipmentAbilityActionKind kind) =>
        ActionByWire.TryGetValue(wireId ?? "", out kind);

    internal static bool TryParseCondition(string? wireId, out EquipmentAbilityConditionKind kind) =>
        ConditionByWire.TryGetValue(wireId ?? "", out kind);

    internal static bool TryParseFact(string? wireId, out EquipmentAbilityFactKind kind) =>
        FactByWire.TryGetValue(wireId ?? "", out kind);

    internal static bool IsWireAuthorable(EquipmentAbilityFactKind kind) =>
        kind != EquipmentAbilityFactKind.None
        && kind != EquipmentAbilityFactKind.EffectCategories
        && kind != EquipmentAbilityFactKind.DamageOriginKind;

    private static string Find<TKind>((TKind Kind, string WireId)[] table, TKind kind)
        where TKind : struct, Enum
    {
        foreach ((TKind candidate, string wireId) in table)
        {
            if (EqualityComparer<TKind>.Default.Equals(candidate, kind))
                return wireId;
        }
        return "";
    }

    private static IReadOnlyDictionary<string, TKind> Index<TKind>((TKind Kind, string WireId)[] table)
        where TKind : struct, Enum
    {
        var values = new Dictionary<string, TKind>(StringComparer.Ordinal);
        foreach ((TKind kind, string wireId) in table)
            values.Add(wireId, kind);
        return new ReadOnlyDictionary<string, TKind>(values);
    }

    private static IReadOnlyList<string> WireIds<TKind>((TKind Kind, string WireId)[] table)
    {
        var values = new List<string>(table.Length);
        foreach ((TKind _, string wireId) in table)
            values.Add(wireId);
        return values.AsReadOnly();
    }

    private static IReadOnlyList<string> AuthorableFacts()
    {
        var values = new List<string>(FactWire.Length);
        foreach ((EquipmentAbilityFactKind kind, string wireId) in FactWire)
        {
            if (IsWireAuthorable(kind))
                values.Add(wireId);
        }
        return values.AsReadOnly();
    }
}
