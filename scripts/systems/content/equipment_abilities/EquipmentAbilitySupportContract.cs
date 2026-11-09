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
/// docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md (stage 3a). The
/// tables are generated from tools/equipment_ability_contract_codegen/equipment_ability_contract.json.
/// </summary>
internal static partial class EquipmentAbilitySupportContract
{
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

    private static IReadOnlyList<string> Values(params string[] values) =>
        new ReadOnlyCollection<string>(values);
}
