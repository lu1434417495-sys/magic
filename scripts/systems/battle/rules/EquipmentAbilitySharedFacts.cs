using System;
using System.Collections.Generic;
using Godot;

/// <summary>A fact value, or the reason it could not be read.</summary>
internal readonly struct EquipmentFactRead<T>
{
    internal readonly bool Available;
    internal readonly T Value;
    internal readonly string Reason;

    private EquipmentFactRead(bool available, T value, string reason)
    {
        Available = available;
        Value = value;
        Reason = reason ?? "";
    }

    internal static EquipmentFactRead<T> Of(T value) => new(true, value, "");

    internal static EquipmentFactRead<T> Unavailable(string reason) => new(false, default, reason);
}

/// <summary>
/// Typed parameters of a <c>summoned_unit_count</c> query, derived from the existing JSON
/// fields: <c>IntLiteral &gt; 0</c> is a radius and <c>ValueKind</c> then names the anchor
/// subject; otherwise the whole battle is counted. Holds no unit references; the anchor
/// is resolved by the condition domain on every read.
/// </summary>
internal readonly struct EquipmentSummonCountQuery
{
    internal readonly StringName BindingId;
    internal readonly StringName StateKey;
    internal readonly int Radius;
    internal readonly StringName AnchorSubject;

    private EquipmentSummonCountQuery(StringName bindingId, StringName stateKey, int radius, StringName anchorSubject)
    {
        BindingId = bindingId;
        StateKey = stateKey;
        Radius = radius;
        AnchorSubject = anchorSubject;
    }

    internal bool HasRadius => Radius > 0;

    internal static EquipmentSummonCountQuery From(EquipmentAbilityFactQueryDefinition query) =>
        new(
            ProgressionDataUtils.to_string_name(query?.BindingId ?? new StringName("")),
            ProgressionDataUtils.to_string_name(query?.StateKey ?? new StringName("")),
            Math.Max(query?.IntLiteral ?? 0, 0),
            query?.IntLiteral > 0
                ? ProgressionDataUtils.to_string_name(query.ValueKind)
                : new StringName("")
        );
}

/// <summary>
/// The one computation owner for the facts every condition domain shares
/// (<c>battle_environment_tag</c>, <c>current_tu</c>, <c>hp_percent_bp</c>,
/// <c>equipment_ability_state</c>, <c>status_stacks</c>, <c>source_status_total_stacks</c>,
/// <c>summoned_unit_count</c>) and for <c>has_equipment_tag</c>. Domain adapters resolve
/// subjects, bindings and catalogs and pass them in explicitly; nothing here reaches a live
/// runtime. A missing required input reads as Unavailable, never as a successful 0 or
/// empty set; a successfully read 0, empty set or empty slot is a normal value.
/// </summary>
internal static class EquipmentAbilitySharedFacts
{
    internal const string ReasonBattleStateMissing = "battle_state_missing";
    internal const string ReasonCurrentTuMissing = "current_tu_missing";
    internal const string ReasonSubjectMissing = "subject_missing";
    internal const string ReasonSubjectUnsupported = "subject_unsupported";
    internal const string ReasonAttributeSnapshotMissing = "attribute_snapshot_missing";
    internal const string ReasonParameterMissing = "parameter_missing";
    internal const string ReasonStateBindingMissing = "state_binding_missing";
    internal const string ReasonStateSourceMissing = "state_source_missing";
    internal const string ReasonEquipmentInstanceMissing = "equipment_instance_missing";
    internal const string ReasonSourceUnitMissing = "source_unit_missing";
    internal const string ReasonSummonAnchorMissing = "summon_anchor_missing";
    internal const string ReasonItemCatalogMissing = "item_catalog_missing";
    internal const string ReasonItemDefinitionMissing = "item_definition_missing";

    /// <summary>Global environment tags of the injected battle; no battle is Unavailable.</summary>
    internal static EquipmentFactRead<IReadOnlyList<StringName>> BattleEnvironmentTags(BattleState state) =>
        state == null
            ? EquipmentFactRead<IReadOnlyList<StringName>>.Unavailable(ReasonBattleStateMissing)
            : EquipmentFactRead<IReadOnlyList<StringName>>.Of(
                state.GetEnvironmentSnapshot()?.GlobalEnvironmentTags ?? Array.Empty<StringName>()
            );

    /// <summary>
    /// The event's own TU when it carries one (<paramref name="eventTu"/> &gt;= 0), otherwise
    /// the injected battle's TU. There is no fallback to any other runtime.
    /// </summary>
    internal static EquipmentFactRead<int> CurrentTu(int eventTu, BattleState state)
    {
        if (eventTu >= 0)
            return EquipmentFactRead<int>.Of(eventTu);
        int stateTu = state?.timeline?.current_tu ?? -1;
        return stateTu >= 0
            ? EquipmentFactRead<int>.Of(stateTu)
            : EquipmentFactRead<int>.Unavailable(ReasonCurrentTuMissing);
    }

    /// <summary>
    /// Current HP in basis points of max HP (<see cref="EquipmentAbilityConditionRules.HpPercentBp"/>).
    /// A unit without an attribute snapshot is Unavailable.
    /// </summary>
    internal static EquipmentFactRead<int> HpPercentBp(BattleUnitState subject)
    {
        if (subject == null)
            return EquipmentFactRead<int>.Unavailable(ReasonSubjectMissing);
        if (subject.attribute_snapshot == null)
            return EquipmentFactRead<int>.Unavailable(ReasonAttributeSnapshotMissing);
        return EquipmentFactRead<int>.Of(
            EquipmentAbilityConditionRules.HpPercentBp(
                subject.GetCurrentHp(),
                subject.attribute_snapshot.GetValue(AttributeService.HP_MAX)
            )
        );
    }

    /// <summary>
    /// Equipment ability state of <paramref name="owner"/>: a persistent counter on the
    /// source equipment instance, or the per-battle/per-turn charge keyed by the source and
    /// state key, then the query's aggregation. The declared initial value is a normal read.
    /// </summary>
    internal static EquipmentFactRead<int> AbilityState(
        BattleUnitState owner,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition stateBinding,
        EquipmentAbilityFactQueryDefinition query
    )
    {
        StringName stateKey = ProgressionDataUtils.to_string_name(query?.StateKey ?? new StringName(""));
        if (owner == null)
            return EquipmentFactRead<int>.Unavailable(ReasonSubjectMissing);
        if (stateKey == "")
            return EquipmentFactRead<int>.Unavailable(ReasonParameterMissing);
        if (stateBinding == null)
            return EquipmentFactRead<int>.Unavailable(ReasonStateBindingMissing);
        if (EquipmentAbilityStateRules.IsPersistentCounterState(stateBinding, stateKey))
        {
            EquipmentInstanceState instance = EquipmentAbilityUsageRuntime.FindEquipmentInstance(
                owner,
                source?.SourceEquipmentInstanceId ?? new StringName("")
            );
            if (instance == null)
                return EquipmentFactRead<int>.Unavailable(ReasonEquipmentInstanceMissing);
            return EquipmentFactRead<int>.Of(
                EquipmentAbilityConditionRules.ApplyFactIntAggregation(
                    query,
                    EquipmentAbilityStateRules.GetPersistentCounterValue(instance, stateBinding, stateKey, 0)
                )
            );
        }
        StringName chargeKey = EquipmentAbilityStateRules.BuildBindingStateChargeKey(source, stateBinding, stateKey);
        if (chargeKey == "")
            return EquipmentFactRead<int>.Unavailable(ReasonStateSourceMissing);
        return EquipmentFactRead<int>.Of(
            EquipmentAbilityConditionRules.ApplyFactIntAggregation(
                query,
                EquipmentAbilityStateRules.GetAbilityStateValue(owner, stateBinding, chargeKey, stateKey, 0)
            )
        );
    }

    /// <summary>
    /// Stacks of <paramref name="statusId"/> on <paramref name="subject"/>; no such status is
    /// 0. With <paramref name="requireSourceUnitMatch"/>, only stacks contributed by
    /// <paramref name="sourceUnit"/> count: its contribution entry when the status records
    /// contributions, otherwise all stacks when the status's source is that unit.
    /// </summary>
    internal static EquipmentFactRead<int> StatusStacks(
        BattleUnitState subject,
        StringName statusId,
        bool requireSourceUnitMatch,
        BattleUnitState sourceUnit
    )
    {
        StringName normalizedStatusId = ProgressionDataUtils.to_string_name(statusId);
        if (subject == null)
            return EquipmentFactRead<int>.Unavailable(ReasonSubjectMissing);
        if (normalizedStatusId == "")
            return EquipmentFactRead<int>.Unavailable(ReasonParameterMissing);
        if (requireSourceUnitMatch && sourceUnit == null)
            return EquipmentFactRead<int>.Unavailable(ReasonSourceUnitMissing);
        BattleStatusEffectState status = subject.GetStatusEffect(normalizedStatusId);
        if (requireSourceUnitMatch && status?.HasSourceContributionsTyped() == true)
            return EquipmentFactRead<int>.Of(status.GetSourceContributionStacksForUnitTyped(sourceUnit.unit_id));
        if (requireSourceUnitMatch && status?.source_unit_id != sourceUnit.unit_id)
            return EquipmentFactRead<int>.Of(0);
        return EquipmentFactRead<int>.Of(Math.Max(status?.stacks ?? 0, 0));
    }

    /// <summary>
    /// Stacks of <paramref name="statusId"/> that <paramref name="owner"/> contributed across
    /// every unit of the battle. A status with contribution entries counts only the owner's
    /// entry; a status without entries counts its stacks when its source is the owner. The
    /// two are never added for the same status.
    /// </summary>
    internal static EquipmentFactRead<int> SourceStatusTotalStacks(
        BattleState state,
        BattleUnitState owner,
        StringName statusId
    )
    {
        StringName normalizedStatusId = ProgressionDataUtils.to_string_name(statusId);
        if (owner == null)
            return EquipmentFactRead<int>.Unavailable(ReasonSubjectMissing);
        if (normalizedStatusId == "")
            return EquipmentFactRead<int>.Unavailable(ReasonParameterMissing);
        if (state == null)
            return EquipmentFactRead<int>.Unavailable(ReasonBattleStateMissing);
        long total = 0;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            BattleStatusEffectState status = unit?.GetStatusEffect(normalizedStatusId);
            if (status == null || status.stacks <= 0)
                continue;
            if (status.HasSourceContributionsTyped())
            {
                total += status.GetSourceContributionStacksForUnitTyped(owner.unit_id);
                continue;
            }
            if (ProgressionDataUtils.to_string_name(status.source_unit_id) == owner.unit_id)
                total += status.stacks;
        }
        return EquipmentFactRead<int>.Of(EquipmentAbilityConditionRules.ClampFactInt(total));
    }

    /// <summary>
    /// Living summons of <paramref name="owner"/> that match the source equipment instance,
    /// binding and state key (<see cref="SummonedUnitMatches"/>). With a radius, only summons
    /// within that distance of <paramref name="anchor"/> count, and a missing anchor is
    /// Unavailable rather than a whole-battle count.
    /// </summary>
    internal static EquipmentFactRead<int> SummonedUnitCount(
        BattleState state,
        BattleUnitState owner,
        StringName sourceEquipmentInstanceId,
        StringName bindingId,
        EquipmentSummonCountQuery query,
        BattleUnitState anchor
    )
    {
        if (owner == null)
            return EquipmentFactRead<int>.Unavailable(ReasonSubjectMissing);
        if (state == null)
            return EquipmentFactRead<int>.Unavailable(ReasonBattleStateMissing);
        if (query.HasRadius && anchor == null)
            return EquipmentFactRead<int>.Unavailable(ReasonSummonAnchorMissing);
        int count = 0;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            if (!SummonedUnitMatches(unit, owner.unit_id, sourceEquipmentInstanceId, bindingId, query.StateKey))
                continue;
            if (
                query.HasRadius
                && BattleGridDistanceService.GetDistanceBetweenUnits(unit, anchor) > query.Radius
            )
            {
                continue;
            }
            count++;
        }
        return EquipmentFactRead<int>.Of(count);
    }

    /// <summary>
    /// The shared summon filter: alive, summoned, from the owner and, when given, from the
    /// same equipment instance, binding and state key.
    /// </summary>
    internal static bool SummonedUnitMatches(
        BattleUnitState unit,
        StringName ownerUnitId,
        StringName sourceEquipmentInstanceId,
        StringName bindingId,
        StringName stateKey
    )
    {
        BattleAiBlackboard blackboard = unit?.ai_blackboard;
        if (unit == null || !unit.IsAlive() || blackboard?.summoned != true)
            return false;
        if (ownerUnitId != "" && blackboard.summon_source_unit_id != ownerUnitId)
            return false;
        if (
            sourceEquipmentInstanceId != ""
            && blackboard.summon_source_equipment_instance_id != sourceEquipmentInstanceId
        )
        {
            return false;
        }
        if (bindingId != "" && blackboard.summon_binding_id != bindingId)
            return false;
        if (stateKey != "" && blackboard.summon_state_key != stateKey)
            return false;
        return true;
    }

    /// <summary>
    /// <c>has_equipment_tag</c> on an already resolved subject: an empty slot Fails (it is
    /// read without the catalog); an occupied slot whose item the catalog lacks, a missing
    /// catalog or subject is Unavailable. With no required tags the condition tests that the
    /// slot is occupied.
    /// </summary>
    internal static EquipmentConditionResult EquipmentTag(
        BattleUnitState subject,
        HasEquipmentTagConditionPayloadDefinition payload,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (subject == null)
            return EquipmentConditionResult.Unavailable(ReasonSubjectMissing, "subject");
        StringName selector = ProgressionDataUtils.to_string_name(payload?.EquipmentSelector ?? new StringName(""));
        if (selector == "")
            return EquipmentConditionResult.Unavailable(ReasonParameterMissing, "equipment_selector");
        StringName itemId = ProgressionDataUtils.to_string_name(
            subject.GetEquipmentView()?.GetEquippedItemId(selector) ?? new StringName("")
        );
        if (itemId == "")
            return EquipmentConditionResult.Fail;
        if (itemDefinitions == null || itemDefinitions.Count == 0)
            return EquipmentConditionResult.Unavailable(ReasonItemCatalogMissing, "equipment_selector");
        if (!itemDefinitions.TryGetValue(itemId, out ItemDefinition itemDefinition) || itemDefinition == null)
            return EquipmentConditionResult.Unavailable(ReasonItemDefinitionMissing, "equipment_selector");
        return EquipmentConditionResult.Of(
            TagsPresent(itemDefinition, payload.AllTags, requireAll: true)
                && TagsPresent(itemDefinition, payload.AnyTags, requireAll: false)
        );
    }

    private static bool TagsPresent(
        ItemDefinition itemDefinition,
        IReadOnlyList<StringName> tags,
        bool requireAll
    )
    {
        if (tags == null || tags.Count == 0)
            return true;
        foreach (StringName tag in tags)
        {
            bool present = BattleEquipmentRequirementRules.ItemHasTag(itemDefinition, tag);
            if (requireAll && !present)
                return false;
            if (!requireAll && present)
                return true;
        }
        return requireAll;
    }
}
