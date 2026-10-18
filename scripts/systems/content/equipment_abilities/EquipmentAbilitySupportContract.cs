#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

/// <summary>Value type a fact resolves to at runtime, independent of the authored value_kind.</summary>
internal enum EquipmentAbilityFactValueType
{
    /// <summary>Integer fact; compared with the integer operators.</summary>
    Int,
    /// <summary>Flag fact resolved as 0/1; authored with value_kind int or bool.</summary>
    Bool,
    StringName,
    StringNameSet,
}

/// <summary>How a fact uses the query subject.</summary>
internal enum EquipmentAbilityFactSubjectPolicy
{
    /// <summary>The subject is not read (event, battle or role-pair facts).</summary>
    Ignored,
    /// <summary>An empty subject reads the unrestricted value.</summary>
    Optional,
    /// <summary>The fact reads one unit; an empty subject never resolves.</summary>
    Required,
}

/// <summary>Condition evaluation domain; each has its own leaf and fact support.</summary>
internal enum EquipmentAbilityConditionDomain
{
    Reaction,
    GrantedAvailability,
    WeaponProfileOverlay,
}

/// <summary>Where a fact query is read.</summary>
internal enum EquipmentAbilityFactUseSite
{
    CompareOperand,
    HealAmount,
    DiceCountBonus,
}

/// <summary>Declared support of one wire fact.</summary>
internal sealed record EquipmentAbilityFactContract(
    string FactId,
    EquipmentAbilityFactValueType ValueType,
    EquipmentAbilityFactSubjectPolicy SubjectPolicy,
    bool IsEventFact,
    bool AvailableInGrantedAvailability
);

/// <summary>
/// One runtime execution lane: the reaction trigger/timing it serves, the action kinds it
/// dispatches and which reaction fields it honours. A lane that does not read a field
/// ignores it silently at runtime, so content may only set fields every lane of the
/// reaction or action reads.
/// </summary>
internal sealed record EquipmentAbilityLaneContract(
    string LaneId,
    string Trigger,
    string Timing,
    IReadOnlyList<string> ActionKinds,
    bool ReactionRollGate,
    bool ActionRollGate,
    bool OutcomeActions,
    bool OnceScope,
    bool Cooldown,
    IReadOnlyList<string> CapturedEventFacts
)
{
    /// <summary>
    /// The lane reads modify_ability_state only when its operation is <c>set</c> and the
    /// reaction also carries add_damage_dice (bonus-damage linked state).
    /// </summary>
    internal bool RequiresLinkedBonusDamageState { get; init; }
}

/// <summary>
/// Declarative support contract for equipment-ability content: execution lanes per
/// trigger/timing and action kind, fatal success actions, condition domains and fact
/// types, subjects, use-sites and parameters. Pure CLR so the offline validator links it.
/// The runtime owners named in each entry decide the facts; see
/// docs/proposals/battle/equipment_ability/dispatch_fact_consolidation.md (stage 3a).
/// </summary>
internal static class EquipmentAbilitySupportContract
{
    internal static IReadOnlyList<string> CompareOperators { get; } =
        Values("eq", "lt", "lte", "gt", "gte", "contains");
    internal static IReadOnlyList<string> RollGateCompareOperators { get; } =
        Values("eq", "lt", "lte", "gt", "gte");
    internal static IReadOnlyList<string> FatalSuccessActionKinds { get; } =
        Values("apply_status", "trigger_skill");

    /// <summary>Unit subjects the reaction domain resolves to the ability owner or the event target.</summary>
    internal static IReadOnlyList<string> ReactionUnitSubjects { get; } = Values(
        "source", "attacker", "owner", "target", "attack_target", "defender",
        "defeated", "victim", "skill_target", "selected_target"
    );

    /// <summary>Subjects granted availability and weapon-profile overlays resolve (the holder).</summary>
    internal static IReadOnlyList<string> HolderSubjects { get; } = Values("", "source");

    /// <summary>Summon-radius anchors (authored in value_kind) the holder-only domains resolve.</summary>
    internal static IReadOnlyList<string> HolderAnchorSubjects { get; } = Values("source");

    private static readonly string[] HitKinds =
    {
        "equipment_durability_damage", "deal_damage", "heal", "heal_from_fact",
        "mark_target", "apply_status", "trigger_skill",
        "apply_battle_terrain_effect_after_check", "apply_edge_feature",
        "modify_ability_state", "modify_action_points", "clear_status",
        "consume_status_stacks",
    };

    private static readonly string[] FinalizedDamageKinds =
    {
        "trigger_skill", "apply_status", "heal_from_fact", "heal",
        "consume_status_stacks", "clear_status", "modify_ability_state",
    };

    private static readonly string[] FinalizedDamageFacts =
    {
        "raw_damage", "hp_damage", "hp_before", "hp_before_percent_bp", "damage_tag",
        "is_equipment_generated", "is_self_damage",
    };

    internal static IReadOnlyList<EquipmentAbilityLaneContract> Lanes { get; } =
        new ReadOnlyCollection<EquipmentAbilityLaneContract>(new[]
        {
            // BattleEquipmentAttackModifierResolver: attack-roll bonus, critical override and
            // defense modifiers. Reaction RollGate is never read.
            Lane("attack_roll_query.gated", "on_hit", "before_hit",
                Values("attack_roll_bonus", "critical_hit_override", "attack_defense_modifier"),
                reactionRollGate: false, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: false, facts: Values("skill_id")),
            // Attack-roll advantage and BattleEquipmentSummonResolver read no RollGate.
            Lane("attack_roll_query.ungated", "on_hit", "before_hit",
                Values("attack_roll_advantage", "summoned_unit_attack_roll_modifier"),
                reactionRollGate: false, actionRollGate: false, outcome: false,
                onceScope: false, cooldown: false, facts: Values("skill_id")),
            // CollectBonusDamageDiceOnHit: only reaction.actions, consumes once_scope and cooldown.
            Lane("hit_bonus_damage_query", "on_hit", "after_hit",
                Values("add_damage_dice"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: true, cooldown: true, facts: Values("critical_hit")),
            // ResolveBonusDamageLinkedSetStateActions after a bonus-dice result.
            Lane("hit_bonus_damage_linked_state", "on_hit", "after_hit",
                Values("modify_ability_state"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: false, facts: Values("critical_hit"))
                with { RequiresLinkedBonusDamageState = true },
            // CollectBonusDamageDiceForEffect: pure query, no once_scope or cooldown.
            Lane("damage_roll_query.bonus_dice", "on_damage_roll", "before_damage",
                Values("add_damage_dice"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: false,
                facts: Values("critical_hit", "skill_id", "save_tag", "effect_categories", "damage_origin_kind")),
            Lane("damage_roll_query.roll_mode", "on_damage_roll", "before_damage",
                Values("damage_roll_mode_override"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: false, facts: Values("critical_hit")),
            Lane("damage_roll_query.reduction", "on_damage_roll", "before_damage",
                Values("damage_reduction"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: false, facts: Values("critical_hit")),
            Lane("damage_roll_query.mitigation_tier", "on_damage_roll", "before_damage",
                Values("grant_mitigation_tier"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: false,
                facts: Values("skill_id", "save_tag", "effect_categories", "damage_origin_kind")),
            // Shared runner, Hit policy. ApplyDamageDiceActions is false for the three
            // attack callers, so add_damage_dice runs here only on unit entry.
            Lane("hit.on_hit", "on_hit", "after_hit", Values(HitKinds),
                reactionRollGate: true, actionRollGate: true, outcome: true,
                onceScope: true, cooldown: true, facts: Values("critical_hit", "hp_damage")),
            Lane("hit.on_attack_hit", "on_attack_hit", "after_hit", Values(HitKinds),
                reactionRollGate: true, actionRollGate: true, outcome: true,
                onceScope: true, cooldown: true,
                facts: Values("critical_hit", "hp_damage", "skill_id", "damage_origin_kind")),
            Lane("hit.on_hit_received", "on_hit_received", "after_hit_received", Values(HitKinds),
                reactionRollGate: true, actionRollGate: true, outcome: true,
                onceScope: true, cooldown: true, facts: Values("critical_hit", "hp_damage")),
            Lane("hit.unit_enter_radius", "on_unit_enter_radius", "after_unit_enter",
                Values(Concat(HitKinds, "add_damage_dice")),
                reactionRollGate: true, actionRollGate: true, outcome: true,
                onceScope: true, cooldown: true, facts: Values("entered_unit_id")),
            // Checked policy.
            Lane("attack_check", "on_attack_check", "after_attack_check",
                Values("modify_ability_state", "consume_status_stacks"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: true, facts: Values("critical_hit", "skill_id")),
            Lane("turn_end", "on_turn_end", "after_turn",
                Values("modify_ability_state", "consume_status_stacks"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: true, facts: Values()),
            Lane("kill", "on_kill", "after_kill",
                Values(
                    "loot_quantity_multiplier", "apply_status", "schedule_area_effect",
                    "summon_units", "immediate_weapon_attack", "trigger_skill",
                    "modify_action_points", "modify_ability_state", "consume_status_stacks"
                ),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: true,
                facts: Values("kill_source_is_attack", "kill_source_equipment_instance_matches", "kill_source_binding_matches")),
            // FinalizedDamage policy.
            Lane("finalized_damage.applied", "on_damage_applied", "after_damage",
                Values(FinalizedDamageKinds),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: true, facts: Values(FinalizedDamageFacts)),
            // The finalized-damage runner consumes the root allowance after conditions,
            // once the producer has completed every component of the main package.
            Lane("finalized_damage.qualified_command", "on_qualified_command_damage", "after_damage",
                Values(FinalizedDamageKinds),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: true, cooldown: true,
                facts: Values(Concat(FinalizedDamageFacts, "original_type_hp_damage"))),
            Lane("finalized_damage.taken", "on_damage_taken_finalized", "after_damage",
                Values(FinalizedDamageKinds),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: true, facts: Values(FinalizedDamageFacts)),
            // GrantedSkill policy: condition only, no RollGate or outcome.
            Lane("granted_skill", "on_granted_skill_used", "after_skill",
                Values(
                    "modify_ability_state", "mark_target", "summon_units",
                    "command_summoned_units",
                    "consume_summoned_units", "deal_damage", "heal", "heal_from_fact",
                    "modify_action_points", "clear_status", "apply_status",
                    "consume_status_stacks"
                ),
                reactionRollGate: false, actionRollGate: false, outcome: false,
                onceScope: false, cooldown: true,
                facts: Values(
                    "skill_damaged_target_count", "skill_killed_target_count",
                    "skill_hp_damage_dealt", "skill_moved_target_count",
                    "skill_unmoved_target_count", "skill_id"
                )),
            // BattleEquipmentTargetMarkResolver mark expiry.
            Lane("target_mark_expired", "on_target_mark_expired", "after_status_expired",
                Values("trigger_skill"),
                reactionRollGate: true, actionRollGate: true, outcome: false,
                onceScope: false, cooldown: true, facts: Values("expired_target_mark_matches")),
        });

    internal static IReadOnlyDictionary<string, EquipmentAbilityFactContract> Facts { get; } =
        BuildFacts(new[]
        {
            Fact("creature_type_tags", EquipmentAbilityFactValueType.StringNameSet, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("battle_environment_tag", EquipmentAbilityFactValueType.StringNameSet, EquipmentAbilityFactSubjectPolicy.Ignored, availability: true),
            Fact("hp_percent_bp", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required, availability: true),
            Fact("hp_before", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("hp_before_percent_bp", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required, eventFact: true),
            Fact("critical_hit", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("hp_damage", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("original_type_hp_damage", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("raw_damage", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("damage_tag", EquipmentAbilityFactValueType.StringName, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("is_equipment_generated", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("is_self_damage", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("is_opposing_faction", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Ignored),
            Fact("skill_damaged_target_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("skill_killed_target_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("skill_hp_damage_dealt", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("skill_moved_target_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("skill_unmoved_target_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("body_size", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("attribute_value", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("current_tu", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored, availability: true),
            Fact("current_action_points", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("equipment_ability_state", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required, availability: true),
            Fact("kill_source_is_attack", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("kill_source_equipment_instance_matches", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("kill_source_binding_matches", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("equipment_target_mark_matches", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("equipment_target_mark_stacks", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Optional),
            Fact("expired_target_mark_matches", EquipmentAbilityFactValueType.Bool, EquipmentAbilityFactSubjectPolicy.Optional, eventFact: true),
            Fact("status_stacks", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required, availability: true),
            Fact("nearby_enemy_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("nearby_unit_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("nearby_ally_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("summoned_unit_count", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required, availability: true),
            Fact("source_status_total_stacks", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Required, availability: true),
            Fact("unit_distance", EquipmentAbilityFactValueType.Int, EquipmentAbilityFactSubjectPolicy.Ignored),
            Fact("weapon_range_type", EquipmentAbilityFactValueType.StringName, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("save_tag", EquipmentAbilityFactValueType.StringName, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("weapon_profile_kind", EquipmentAbilityFactValueType.StringName, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("weapon_item_tags", EquipmentAbilityFactValueType.StringNameSet, EquipmentAbilityFactSubjectPolicy.Required),
            Fact("skill_id", EquipmentAbilityFactValueType.StringName, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
            Fact("entered_unit_id", EquipmentAbilityFactValueType.StringName, EquipmentAbilityFactSubjectPolicy.Ignored, eventFact: true),
        });

    /// <summary>
    /// Facts the reaction evaluator resolves from event context but which wire content may
    /// not author; they stay internal and are absent from <see cref="Facts"/>.
    /// </summary>
    internal static IReadOnlyList<string> RuntimeOnlyFacts { get; } =
        Values("effect_categories", "damage_origin_kind");

    /// <summary>Facts whose value an aggregation transforms; others must leave it empty.</summary>
    internal static IReadOnlyList<string> AggregatedFacts { get; } =
        Values("equipment_ability_state");

    internal static bool TryGetFact(string? factId, out EquipmentAbilityFactContract contract) =>
        Facts.TryGetValue(factId ?? "", out contract!);

    /// <summary>Lanes that serve the trigger/timing pair, in declaration order.</summary>
    internal static IReadOnlyList<EquipmentAbilityLaneContract> LanesFor(string? trigger, string? timing)
    {
        var lanes = new List<EquipmentAbilityLaneContract>();
        foreach (EquipmentAbilityLaneContract lane in Lanes)
        {
            if (lane.Trigger == (trigger ?? "") && lane.Timing == (timing ?? ""))
                lanes.Add(lane);
        }
        return lanes;
    }

    internal static bool IsSupportedTriggerTiming(string? trigger, string? timing) =>
        LanesFor(trigger, timing).Count > 0;

    /// <summary>Value types a fact query may declare for a fact of <paramref name="type"/>.</summary>
    internal static bool FactValueKindMatches(EquipmentAbilityFactValueType type, string? valueKind) =>
        type switch
        {
            EquipmentAbilityFactValueType.Int => valueKind == "int",
            EquipmentAbilityFactValueType.Bool => valueKind == "int" || valueKind == "bool",
            EquipmentAbilityFactValueType.StringName => valueKind == "string_name",
            EquipmentAbilityFactValueType.StringNameSet => valueKind == "string_name_set",
            _ => false,
        };

    /// <summary>Value type of a literal query, by the field its value_kind reads.</summary>
    internal static bool TryGetLiteralValueType(string? valueKind, out EquipmentAbilityFactValueType type)
    {
        switch (valueKind)
        {
            case "int":
                type = EquipmentAbilityFactValueType.Int;
                return true;
            case "bool":
                type = EquipmentAbilityFactValueType.Bool;
                return true;
            case "string_name":
                type = EquipmentAbilityFactValueType.StringName;
                return true;
            default:
                type = EquipmentAbilityFactValueType.Int;
                return false;
        }
    }

    internal static bool IsIntegerResolvable(EquipmentAbilityFactValueType type) =>
        type == EquipmentAbilityFactValueType.Int || type == EquipmentAbilityFactValueType.Bool;

    private static EquipmentAbilityLaneContract Lane(
        string laneId,
        string trigger,
        string timing,
        IReadOnlyList<string> kinds,
        bool reactionRollGate,
        bool actionRollGate,
        bool outcome,
        bool onceScope,
        bool cooldown,
        IReadOnlyList<string> facts
    ) => new(laneId, trigger, timing, kinds, reactionRollGate, actionRollGate, outcome, onceScope, cooldown, facts);

    private static EquipmentAbilityFactContract Fact(
        string factId,
        EquipmentAbilityFactValueType type,
        EquipmentAbilityFactSubjectPolicy subjectPolicy,
        bool eventFact = false,
        bool availability = false
    ) => new(factId, type, subjectPolicy, eventFact, availability);

    private static IReadOnlyDictionary<string, EquipmentAbilityFactContract> BuildFacts(
        IEnumerable<EquipmentAbilityFactContract> facts
    )
    {
        var map = new Dictionary<string, EquipmentAbilityFactContract>(StringComparer.Ordinal);
        foreach (EquipmentAbilityFactContract fact in facts)
            map.Add(fact.FactId, fact);
        return new ReadOnlyDictionary<string, EquipmentAbilityFactContract>(map);
    }

    private static string[] Concat(string[] values, string extra)
    {
        var result = new string[values.Length + 1];
        values.CopyTo(result, 0);
        result[values.Length] = extra;
        return result;
    }

    private static IReadOnlyList<string> Values(params string[] values) =>
        new ReadOnlyCollection<string>(values);
}
