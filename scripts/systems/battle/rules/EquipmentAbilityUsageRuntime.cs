using Godot;
using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityUsageRuntime
{
    internal static readonly StringName PerActionTurnUseExhaustedReason =
        "equipment_skill_turn_use_exhausted";

    internal static bool IsAvailableForGrant(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentGrantedActionDefinition grant,
        int worldStep,
        BattleState battleState,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        out StringName disabledReason
    )
    {
        disabledReason = "";
        if (
            !AvailabilityConditionsPass(
                grant?.AvailabilityConditions,
                unit,
                source,
                binding,
                battleState,
                bindingIndex,
                itemDefinitions
            )
        )
        {
            disabledReason = "equipment_skill_availability_blocked";
            return false;
        }
        if (unit?.EquipmentTemporalState.HasMovePreparation(grant.SkillId) == true)
        {
            disabledReason = "equipment_move_preparation_pending";
            return false;
        }
        if (HasPerActionTurnUse(unit, source, grant))
        {
            disabledReason = PerActionTurnUseExhaustedReason;
            return false;
        }
        if (grant.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            StringName chargeKey = BuildPerBattleChargeKey(source, grant);
            if (chargeKey == "")
            {
                disabledReason = "equipment_skill_usage_unavailable";
                return false;
            }
            bool available =
                !unit.HasPerBattleChargeTyped(chargeKey)
                || unit.GetPerBattleChargeTyped(chargeKey, Math.Max(grant.MaxUsesPerPeriod, 1)) > 0;
            if (!available)
                disabledReason = "equipment_skill_usage_exhausted";
            if (!available)
                return false;
        }
        else if (IsLimited(grant))
        {
            int periodIndex = ResolvePeriodIndex(grant.UsagePeriodKind, worldStep);
            if (periodIndex < 0)
            {
                disabledReason = "equipment_skill_usage_unavailable";
                return false;
            }

            EquipmentInstanceState instance = FindEquipmentInstance(
                unit,
                source?.SourceEquipmentInstanceId ?? new StringName("")
            );
            if (instance == null)
            {
                disabledReason = "equipment_skill_usage_unavailable";
                return false;
            }

            int usedCount = GetUsedCount(
                instance,
                grant.GrantedActionId,
                grant.UsagePeriodKind,
                periodIndex
            );
            if (usedCount >= Math.Max(grant.MaxUsesPerPeriod, 1))
            {
                disabledReason = "equipment_skill_usage_exhausted";
                return false;
            }
        }
        return true;
    }

    private static bool AvailabilityConditionsPass(
        EquipmentConditionGroupDefinition group,
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        BattleState battleState,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (group == null)
            return true;
        bool anyMode = group.Mode == "any";
        bool sawAny = false;
        bool passed = anyMode ? false : true;

        foreach (EquipmentAbilityConditionDefinition condition in group.Conditions ?? Array.Empty<EquipmentAbilityConditionDefinition>())
        {
            sawAny = true;
            bool conditionPassed = AvailabilityConditionPasses(
                condition,
                unit,
                source,
                binding,
                battleState,
                bindingIndex,
                itemDefinitions
            );
            passed = anyMode ? passed || conditionPassed : passed && conditionPassed;
        }
        foreach (EquipmentConditionGroupDefinition child in group.Groups ?? Array.Empty<EquipmentConditionGroupDefinition>())
        {
            sawAny = true;
            bool childPassed = AvailabilityConditionsPass(
                child,
                unit,
                source,
                binding,
                battleState,
                bindingIndex,
                itemDefinitions
            );
            passed = anyMode ? passed || childPassed : passed && childPassed;
        }
        if (!sawAny)
            passed = true;
        return group.Negate ? !passed : passed;
    }

    private static bool AvailabilityConditionPasses(
        EquipmentAbilityConditionDefinition condition,
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        BattleState battleState,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (
            condition?.Kind == "has_equipment_tag"
            && condition.PayloadDefinition is HasEquipmentTagConditionPayloadDefinition equipmentPayload
        )
        {
            return HasEquipmentTagAvailabilityConditionPasses(
                equipmentPayload,
                unit,
                itemDefinitions
            );
        }
        if (
            condition?.Kind == "has_status"
            && condition.PayloadDefinition is HasStatusConditionPayloadDefinition statusPayload
        )
        {
            StringName statusId = NormalizeStringName(statusPayload.StatusId);
            StringName subject = NormalizeStringName(statusPayload.Subject);
            if (subject != "" && subject != "source" && subject != "self" && subject != "holder")
                return false;
            return unit != null
                && statusId != ""
                && unit.HasStatusEffect(statusId);
        }
        if (condition?.Kind == "compare_fact"
            && condition.PayloadDefinition is CompareFactConditionPayloadDefinition setPayload
            && setPayload.Compare == "contains")
        {
            EquipmentAbilityFactQueryDefinition leftSet = setPayload.Left;
            EquipmentAbilityFactQueryDefinition rightValue = setPayload.Right;
            return leftSet?.QueryKind == "fact" && leftSet.FactId == "battle_environment_tag"
                && rightValue?.QueryKind == "literal" && rightValue.ValueKind == "string_name"
                && NormalizeStringName(rightValue.StringNameLiteral) != ""
                && battleState?.GetEnvironmentSnapshot().HasGlobalTag(rightValue.StringNameLiteral) == true;
        }
        if (
            condition?.Kind == "compare_fact"
            && condition.PayloadDefinition is CompareFactConditionPayloadDefinition payload
            && TryResolveAvailabilityFactInt(
                payload.Left,
                unit,
                source,
                binding,
                battleState,
                bindingIndex,
                out int left
            )
            && TryResolveAvailabilityFactInt(
                payload.Right,
                unit,
                source,
                binding,
                battleState,
                bindingIndex,
                out int right
            )
        )
        {
            return CompareInt(left, payload.Compare, right);
        }
        return false;
    }

    private static bool HasEquipmentTagAvailabilityConditionPasses(
        HasEquipmentTagConditionPayloadDefinition payload,
        BattleUnitState unit,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (payload == null || unit == null || itemDefinitions == null || itemDefinitions.Count == 0)
            return false;
        StringName subject = NormalizeStringName(payload.Subject);
        if (subject != "" && subject != "source" && subject != "self" && subject != "holder")
            return false;
        StringName selector = NormalizeStringName(payload.EquipmentSelector);
        if (selector == "")
            return false;
        StringName itemId = NormalizeStringName(
            unit.GetEquipmentView()?.GetEquippedItemId(selector) ?? new StringName("")
        );
        if (
            itemId == ""
            || !itemDefinitions.TryGetValue(itemId, out ItemDefinition itemDefinition)
            || itemDefinition == null
        )
        {
            return false;
        }
        return AllTagsPresent(itemDefinition, payload.AllTags)
            && (
                payload.AnyTags == null
                || payload.AnyTags.Count == 0
                || AnyTagPresent(itemDefinition, payload.AnyTags)
            );
    }

    private static bool TryResolveAvailabilityFactInt(
        EquipmentAbilityFactQueryDefinition query,
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        BattleState battleState,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex,
        out int value
    )
    {
        value = 0;
        if (query == null)
            return false;
        if (query.QueryKind == "literal")
        {
            value = query.IntLiteral;
            return true;
        }
        if (query.QueryKind == "fact" && query.FactId == "current_tu")
        {
            value = Math.Max(battleState?.timeline?.current_tu ?? -1, -1);
            return value >= 0;
        }
        if (query.QueryKind == "fact" && query.FactId == "hp_percent_bp")
        {
            StringName subject = NormalizeStringName(query.Subject);
            if (subject != "" && subject != "source" && subject != "self" && subject != "holder")
                return false;
            if (unit?.attribute_snapshot == null)
                return false;
            int maxHp = Math.Max(unit.attribute_snapshot.GetValue(AttributeService.HP_MAX), 1);
            value = Mathf.Clamp(unit.GetCurrentHp() * 10000 / maxHp, 0, 10000);
            return true;
        }
        if (query.QueryKind == "fact" && query.FactId == "equipment_ability_state")
        {
            EquipmentAbilityBindingDefinition stateBinding = ResolveStateBinding(
                query.BindingId,
                binding,
                bindingIndex
            );
            StringName stateKey = NormalizeStringName(query.StateKey);
            if (unit == null || stateBinding == null || stateKey == "")
                return false;
            if (IsPersistentCounterState(stateBinding, stateKey))
            {
                EquipmentInstanceState instance = FindEquipmentInstance(
                    unit,
                    source?.SourceEquipmentInstanceId ?? new StringName("")
                );
                if (instance == null)
                    return false;
                value = ApplyFactIntAggregation(
                    query,
                    GetPersistentCounterValue(instance, stateBinding, stateKey)
                );
                return true;
            }
            StringName chargeKey = BuildBindingStateChargeKey(source, stateBinding, stateKey);
            if (chargeKey == "")
                return false;
            value = ApplyFactIntAggregation(
                query,
                IsPerBattleState(stateBinding, stateKey)
                    ? unit.GetPerBattleChargeTyped(chargeKey, InitialStateValue(stateBinding, stateKey))
                    : unit.GetPerTurnChargeTyped(chargeKey, InitialStateValue(stateBinding, stateKey))
            );
            return true;
        }
        if (query.QueryKind == "fact" && query.FactId == "status_stacks")
        {
            StringName subject = NormalizeStringName(query.Subject);
            StringName statusId = NormalizeStringName(query.StatusId);
            if (subject != "" && subject != "source" && subject != "self" && subject != "holder")
                return false;
            if (unit == null || statusId == "")
                return false;
            BattleStatusEffectState status = unit.GetStatusEffect(statusId);
            if (query.RequireSourceUnitMatch && status?.HasSourceContributionsTyped() == true)
            {
                value = status.GetSourceContributionStacksForUnitTyped(unit.unit_id);
                return true;
            }
            if (query.RequireSourceUnitMatch && status?.source_unit_id != unit.unit_id)
            {
                value = 0;
                return true;
            }
            value = Math.Max(status?.stacks ?? 0, 0);
            return true;
        }
        if (query.QueryKind == "fact" && query.FactId == "source_status_total_stacks")
        {
            value = CountSourceStatusTotalStacks(battleState, unit, query.StatusId);
            return true;
        }
        if (query.QueryKind == "fact" && query.FactId == "summoned_unit_count")
        {
            EquipmentAbilityBindingDefinition summonBinding = ResolveStateBinding(
                query.BindingId,
                binding,
                bindingIndex
            );
            value = CountLivingSummonedUnits(
                battleState,
                unit,
                source,
                summonBinding?.BindingId ?? query.BindingId,
                query.StateKey
            );
            return true;
        }
        return false;
    }

    private static int CountSourceStatusTotalStacks(
        BattleState battleState,
        BattleUnitState sourceUnit,
        StringName statusId
    )
    {
        StringName normalizedStatusId = ProgressionDataUtils.to_string_name(statusId);
        if (battleState == null || sourceUnit == null || normalizedStatusId == "")
            return 0;
        int total = 0;
        foreach (BattleUnitState unit in battleState.GetUnitsTyped())
        {
            BattleStatusEffectState status = unit?.GetStatusEffect(normalizedStatusId);
            if (status == null || status.stacks <= 0)
                continue;
            if (ProgressionDataUtils.to_string_name(status.source_unit_id) != sourceUnit.unit_id)
                continue;
            total += status.stacks;
        }
        return total;
    }

    private static int CountLivingSummonedUnits(
        BattleState battleState,
        BattleUnitState sourceUnit,
        BattleEquipmentAbilitySourceReadView source,
        StringName bindingId,
        StringName stateKey
    )
    {
        if (battleState == null || sourceUnit == null)
            return 0;
        int count = 0;
        StringName sourceEquipmentInstanceId = source?.SourceEquipmentInstanceId ?? "";
        foreach (BattleUnitState unit in battleState.GetUnitsTyped())
        {
            BattleAiBlackboard blackboard = unit?.ai_blackboard;
            if (unit == null || !unit.IsAlive() || blackboard?.summoned != true)
                continue;
            if (blackboard.summon_source_unit_id != sourceUnit.unit_id)
                continue;
            if (
                sourceEquipmentInstanceId != ""
                && blackboard.summon_source_equipment_instance_id != sourceEquipmentInstanceId
            )
            {
                continue;
            }
            if (bindingId != "" && blackboard.summon_binding_id != bindingId)
                continue;
            if (stateKey != "" && blackboard.summon_state_key != stateKey)
                continue;
            count++;
        }
        return count;
    }

    private static EquipmentAbilityBindingDefinition ResolveStateBinding(
        StringName bindingId,
        EquipmentAbilityBindingDefinition fallbackBinding,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex
    )
    {
        StringName normalizedBindingId = ProgressionDataUtils.to_string_name(bindingId);
        if (
            normalizedBindingId != ""
            && bindingIndex != null
            && bindingIndex.TryGetValue(normalizedBindingId, out EquipmentAbilityBindingDefinition binding)
            && binding != null
        )
        {
            return binding;
        }
        return fallbackBinding;
    }

    private static StringName BuildBindingStateChargeKey(
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        StringName normalizedStateKey = ProgressionDataUtils.to_string_name(stateKey);
        StringName ownerSourceKey = source?.SourceEquipmentInstanceId ?? new StringName("");
        if (ownerSourceKey == "")
            ownerSourceKey = source?.EquipmentDefId ?? new StringName("");
        if (ownerSourceKey == "")
            ownerSourceKey = source?.EffectiveInstanceKey ?? new StringName("");
        if (ownerSourceKey == "" || normalizedStateKey == "")
            return "";
        return new StringName(
            string.Join(
                "|",
                "equipment_ability",
                "state",
                ownerSourceKey.ToString(),
                normalizedStateKey.ToString()
            )
        );
    }

    private static int InitialStateValue(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    ) => Math.Max(FindStateSchema(binding, stateKey)?.InitialIntValue ?? 0, 0);

    private static bool IsPerBattleState(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        StringName resetTiming = ProgressionDataUtils.to_string_name(
            FindStateSchema(binding, stateKey)?.ResetTiming ?? new StringName("")
        );
        return resetTiming == "per_battle" || resetTiming == "battle";
    }

    private static bool IsPersistentCounterState(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        StringName resetTiming = ProgressionDataUtils.to_string_name(
            FindStateSchema(binding, stateKey)?.ResetTiming ?? new StringName("")
        );
        return resetTiming == "persistent_counter";
    }

    private static string BuildPersistentCounterId(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        StringName bindingId = NormalizeStringName(binding?.BindingId ?? new StringName(""));
        StringName normalizedStateKey = NormalizeStringName(stateKey);
        if (bindingId == "" || normalizedStateKey == "")
            return "";
        return $"{bindingId}:{normalizedStateKey}";
    }

    private static long GetPersistentCounterValue(
        EquipmentInstanceState instance,
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        string counterId = BuildPersistentCounterId(binding, stateKey);
        if (instance == null || string.IsNullOrEmpty(counterId))
            return 0;
        foreach (
            EquipmentAbilityPersistentCounterState counter in instance.ability_persistent_counters
                ?? new List<EquipmentAbilityPersistentCounterState>()
        )
        {
            if (counter != null && counter.CounterId == counterId)
                return Math.Max(counter.Value, 0L);
        }
        return Math.Max(FindStateSchema(binding, stateKey)?.InitialIntValue ?? 0, 0);
    }

    private static int ApplyFactIntAggregation(
        EquipmentAbilityFactQueryDefinition query,
        long rawValue
    )
    {
        long normalizedValue = Math.Max(rawValue, 0L);
        StringName aggregation = NormalizeStringName(query?.Aggregation ?? new StringName(""));
        if (aggregation == "" || aggregation == "value")
            return ClampFactInt(normalizedValue);
        if (aggregation == "floor_div")
        {
            int divisor = Math.Max(query?.IntLiteral ?? 0, 1);
            return ClampFactInt(normalizedValue / divisor);
        }
        return ClampFactInt(normalizedValue);
    }

    private static int ClampFactInt(long value) =>
        value > int.MaxValue ? int.MaxValue : (int)Math.Max(value, 0L);

    private static EquipmentAbilityStateSchemaDefinition FindStateSchema(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        StringName normalizedStateKey = ProgressionDataUtils.to_string_name(stateKey);
        if (binding == null || normalizedStateKey == "")
            return null;
        foreach (EquipmentAbilityStateSchemaDefinition schema in binding.StateSchemas ?? Array.Empty<EquipmentAbilityStateSchemaDefinition>())
        {
            if (schema?.StateKey == normalizedStateKey)
                return schema;
        }
        return null;
    }

    private static bool CompareInt(int value, StringName compare, int threshold) =>
        ProgressionDataUtils.to_string_name(compare).ToString() switch
        {
            "lte" => value <= threshold,
            "lt" => value < threshold,
            "gte" => value >= threshold,
            "gt" => value > threshold,
            "eq" => value == threshold,
            _ => false,
        };

    internal static bool IsFatalInterceptAttemptAvailable(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept,
        int worldStep
    )
    {
        if (
            unit == null
            || source == null
            || binding == null
            || intercept == null
            || binding.BindingId == ""
            || intercept.InterceptId == ""
            || intercept.MaxAttemptsPerPeriod <= 0
        )
        {
            return false;
        }

        if (intercept.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            StringName chargeKey = BuildFatalInterceptPerBattleChargeKey(
                source,
                binding,
                intercept
            );
            return chargeKey != ""
                && (
                    !unit.HasPerBattleChargeTyped(chargeKey)
                    || unit.GetPerBattleChargeTyped(
                        chargeKey,
                        intercept.MaxAttemptsPerPeriod
                    ) > 0
                );
        }

        if (!EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(intercept.UsagePeriodKind))
            return false;
        int periodIndex = ResolvePeriodIndex(intercept.UsagePeriodKind, worldStep);
        EquipmentInstanceState instance = FindEquipmentInstance(
            unit,
            source.SourceEquipmentInstanceId
        );
        StringName abilityId = BuildFatalInterceptUsageAbilityId(binding, intercept);
        return periodIndex >= 0
            && instance != null
            && abilityId != ""
            && GetUsedCount(
                instance,
                abilityId,
                intercept.UsagePeriodKind,
                periodIndex
            ) < intercept.MaxAttemptsPerPeriod;
    }

    internal static bool TryCommitFatalInterceptAttempt(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept,
        int worldStep
    )
    {
        if (!IsFatalInterceptAttemptAvailable(unit, source, binding, intercept, worldStep))
            return false;

        if (intercept.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            StringName chargeKey = BuildFatalInterceptPerBattleChargeKey(
                source,
                binding,
                intercept
            );
            if (!unit.HasPerBattleChargeTyped(chargeKey))
            {
                unit.SetPerBattleChargeTyped(
                    chargeKey,
                    intercept.MaxAttemptsPerPeriod
                );
            }
            int remaining = unit.GetPerBattleChargeTyped(chargeKey, 0);
            if (remaining <= 0)
                return false;
            unit.SetPerBattleChargeTyped(chargeKey, remaining - 1);
            return true;
        }

        int periodIndex = ResolvePeriodIndex(intercept.UsagePeriodKind, worldStep);
        EquipmentInstanceState instance = FindEquipmentInstance(
            unit,
            source.SourceEquipmentInstanceId
        );
        StringName abilityId = BuildFatalInterceptUsageAbilityId(binding, intercept);
        if (periodIndex < 0 || instance == null || abilityId == "")
            return false;
        instance.ability_usage_periods ??= new List<EquipmentAbilityUsagePeriodState>();
        EquipmentAbilityUsagePeriodState usage = FindUsagePeriod(
            instance,
            abilityId,
            intercept.UsagePeriodKind,
            periodIndex
        );
        if (usage == null)
        {
            instance.ability_usage_periods.Add(
                new EquipmentAbilityUsagePeriodState
                {
                    AbilityId = ToText(abilityId),
                    PeriodKind = ToPeriodKindText(intercept.UsagePeriodKind),
                    PeriodIndex = periodIndex,
                    UsedCount = 1,
                }
            );
            return true;
        }
        if (usage.UsedCount >= intercept.MaxAttemptsPerPeriod)
            return false;
        usage.UsedCount = Math.Min(usage.UsedCount + 1, intercept.MaxAttemptsPerPeriod);
        return true;
    }

    internal static int GetFatalInterceptAttemptUsedCount(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept,
        int worldStep
    )
    {
        if (unit == null || source == null || binding == null || intercept == null)
            return 0;
        if (intercept.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            StringName chargeKey = BuildFatalInterceptPerBattleChargeKey(
                source,
                binding,
                intercept
            );
            if (chargeKey == "" || !unit.HasPerBattleChargeTyped(chargeKey))
                return 0;
            int remaining = unit.GetPerBattleChargeTyped(chargeKey, 0);
            return Math.Max(intercept.MaxAttemptsPerPeriod - remaining, 0);
        }

        int periodIndex = ResolvePeriodIndex(intercept.UsagePeriodKind, worldStep);
        EquipmentInstanceState instance = FindEquipmentInstance(
            unit,
            source.SourceEquipmentInstanceId
        );
        StringName abilityId = BuildFatalInterceptUsageAbilityId(binding, intercept);
        return periodIndex < 0 || instance == null || abilityId == ""
            ? 0
            : GetUsedCount(instance, abilityId, intercept.UsagePeriodKind, periodIndex);
    }

    internal static bool TryCommitUsage(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        int worldStep
    )
    {
        if (
            unit == null
            || entry == null
            || entry.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill
        )
        {
            return false;
        }

        if (HasPerActionTurnUse(unit, entry))
            return false;

        bool committedPeriodUsage = false;
        if (
            EquipmentAbilityUsagePeriodKinds.IsLimited(entry.EquipmentUsagePeriodKind)
            && entry.EquipmentMaxUsesPerPeriod > 0
        )
        {
            if (!TryCommitLimitedUsage(unit, entry, worldStep))
                return false;
            committedPeriodUsage = true;
        }

        bool committedTurnUsage = TryCommitPerActionTurnUse(unit, entry);
        return committedPeriodUsage || committedTurnUsage;
    }

    private static bool TryCommitLimitedUsage(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        int worldStep
    )
    {
        if (entry.EquipmentUsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            StringName chargeKey = BuildPerBattleChargeKey(entry);
            if (chargeKey == "")
                return false;
            int maxUses = Math.Max(entry.EquipmentMaxUsesPerPeriod, 1);
            if (!unit.HasPerBattleChargeTyped(chargeKey))
                unit.SetPerBattleChargeTyped(chargeKey, maxUses);
            int remaining = unit.GetPerBattleChargeTyped(chargeKey, 0);
            if (remaining <= 0)
                return false;
            unit.SetPerBattleChargeTyped(chargeKey, remaining - 1);
            return true;
        }

        int periodIndex = ResolvePeriodIndex(entry.EquipmentUsagePeriodKind, worldStep);
        if (periodIndex < 0)
            return false;

        EquipmentInstanceState instance = FindEquipmentInstance(
            unit,
            entry.EntryRef.SourceEquipmentInstanceId
        );
        if (instance == null)
            return false;

        EquipmentAbilityUsagePeriodState usage = FindUsagePeriod(
            instance,
            entry.EquipmentGrantedActionId,
            entry.EquipmentUsagePeriodKind,
            periodIndex
        );
        if (usage == null)
        {
            instance.ability_usage_periods.Add(
                new EquipmentAbilityUsagePeriodState
                {
                    AbilityId = ToText(entry.EquipmentGrantedActionId),
                    PeriodKind = ToPeriodKindText(entry.EquipmentUsagePeriodKind),
                    PeriodIndex = periodIndex,
                    UsedCount = 1,
                }
            );
            return true;
        }

        if (usage.UsedCount >= entry.EquipmentMaxUsesPerPeriod)
            return false;
        usage.UsedCount = Math.Min(usage.UsedCount + 1, entry.EquipmentMaxUsesPerPeriod);
        return true;
    }

    internal static int ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind kind, int worldStep) =>
        kind switch
        {
            EquipmentAbilityUsagePeriodKind.PerBattle => 0,
            EquipmentAbilityUsagePeriodKind.PerWorldDay => WorldTimeSystem.StepToDay(worldStep),
            EquipmentAbilityUsagePeriodKind.PerWorldMonth => WorldTimeSystem.StepToMonth(worldStep),
            _ => -1,
        };

    internal static EquipmentInstanceState FindEquipmentInstance(
        BattleUnitState unit,
        StringName instanceId
    )
    {
        StringName normalizedInstanceId = ProgressionDataUtils.to_string_name(instanceId);
        EquipmentState equipment = unit?.GetEquipmentView();
        if (equipment == null || normalizedInstanceId == "")
            return null;

        foreach (StringName entrySlotId in equipment.GetEntrySlotIdsTyped())
        {
            EquipmentEntryState entry = equipment.GetEntry(entrySlotId);
            if (entry != null && entry.instance_id == normalizedInstanceId)
                return entry.GetEquipmentInstance();
        }
        return null;
    }

    internal static int GetUsedCount(
        EquipmentInstanceState instance,
        StringName abilityId,
        EquipmentAbilityUsagePeriodKind periodKind,
        int periodIndex
    )
    {
        EquipmentAbilityUsagePeriodState usage = FindUsagePeriod(
            instance,
            abilityId,
            periodKind,
            periodIndex
        );
        return Math.Max(usage?.UsedCount ?? 0, 0);
    }

    private static bool IsLimited(EquipmentGrantedActionDefinition grant) =>
        grant != null
        && EquipmentAbilityUsagePeriodKinds.IsLimited(grant.UsagePeriodKind)
        && grant.MaxUsesPerPeriod > 0;

    private static bool HasPerActionTurnUse(
        BattleUnitState unit,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentGrantedActionDefinition grant
    )
    {
        StringName chargeKey = BuildPerActionTurnUseKey(source, grant);
        return unit != null && chargeKey != "" && unit.HasPerTurnChargeTyped(chargeKey);
    }

    private static bool HasPerActionTurnUse(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    )
    {
        StringName chargeKey = BuildPerActionTurnUseKey(entry);
        return unit != null && chargeKey != "" && unit.HasPerTurnChargeTyped(chargeKey);
    }

    private static bool TryCommitPerActionTurnUse(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    )
    {
        StringName chargeKey = BuildPerActionTurnUseKey(entry);
        if (unit == null || chargeKey == "" || unit.HasPerTurnChargeTyped(chargeKey))
            return false;
        unit.SetPerTurnChargeTyped(chargeKey, 1);
        return true;
    }

    private static StringName BuildPerBattleChargeKey(
        BattleEquipmentAbilitySourceReadView source,
        EquipmentGrantedActionDefinition grant
    )
    {
        if (source == null || grant == null || grant.GrantedActionId == "")
            return "";
        StringName ownerSourceKey = ResolveOwnerSourceKey(source);
        if (ownerSourceKey == "")
            return "";
        return new StringName(
            $"equipment_skill:{ownerSourceKey}:{grant.GrantedActionId}"
        );
    }

    private static StringName BuildFatalInterceptPerBattleChargeKey(
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept
    )
    {
        StringName ownerSourceKey = ResolveOwnerSourceKey(source);
        if (
            ownerSourceKey == ""
            || binding?.BindingId == ""
            || intercept?.InterceptId == ""
        )
        {
            return "";
        }
        return new StringName(
            $"equipment_fatal_intercept:{ownerSourceKey}:{binding.BindingId}:{intercept.InterceptId}"
        );
    }

    private static StringName BuildFatalInterceptUsageAbilityId(
        EquipmentAbilityBindingDefinition binding,
        EquipmentFatalInterceptDefinition intercept
    )
    {
        if (binding?.BindingId == "" || intercept?.InterceptId == "")
            return "";
        return new StringName(
            $"fatal_intercept:{binding.BindingId}:{intercept.InterceptId}"
        );
    }

    private static StringName BuildPerBattleChargeKey(BattleAvailableSkillEntry entry)
    {
        if (entry?.EntryRef == null || entry.EquipmentGrantedActionId == "")
            return "";
        StringName ownerSourceKey = ResolveOwnerSourceKey(entry);
        if (ownerSourceKey == "")
            return "";
        return new StringName(
            $"equipment_skill:{ownerSourceKey}:{entry.EquipmentGrantedActionId}"
        );
    }

    private static StringName BuildPerActionTurnUseKey(
        BattleEquipmentAbilitySourceReadView source,
        EquipmentGrantedActionDefinition grant
    )
    {
        if (source == null || grant == null || grant.GrantedActionId == "")
            return "";
        StringName ownerSourceKey = ResolveOwnerSourceKey(source);
        if (ownerSourceKey == "")
            return "";
        return new StringName(
            $"equipment_skill_turn_use:{ownerSourceKey}:{grant.GrantedActionId}"
        );
    }

    private static StringName BuildPerActionTurnUseKey(BattleAvailableSkillEntry entry)
    {
        if (entry?.EntryRef == null || entry.EquipmentGrantedActionId == "")
            return "";
        StringName ownerSourceKey = ResolveOwnerSourceKey(entry);
        if (ownerSourceKey == "")
            return "";
        return new StringName(
            $"equipment_skill_turn_use:{ownerSourceKey}:{entry.EquipmentGrantedActionId}"
        );
    }

    private static StringName ResolveOwnerSourceKey(
        BattleEquipmentAbilitySourceReadView source
    )
    {
        if (source == null)
            return "";
        StringName ownerSourceKey = source.SourceEquipmentInstanceId;
        if (ownerSourceKey == "")
            ownerSourceKey = source.EffectiveInstanceKey;
        if (ownerSourceKey == "")
            ownerSourceKey = source.EquipmentDefId;
        return ownerSourceKey;
    }

    private static StringName ResolveOwnerSourceKey(BattleAvailableSkillEntry entry)
    {
        if (entry?.EntryRef == null)
            return "";
        StringName ownerSourceKey = entry.EntryRef.SourceEquipmentInstanceId;
        if (ownerSourceKey == "")
            ownerSourceKey = entry.EntryRef.SourceEquipmentEffectiveInstanceKey;
        return ownerSourceKey;
    }

    private static EquipmentAbilityUsagePeriodState FindUsagePeriod(
        EquipmentInstanceState instance,
        StringName abilityId,
        EquipmentAbilityUsagePeriodKind periodKind,
        int periodIndex
    )
    {
        if (
            instance?.ability_usage_periods == null
            || abilityId == ""
            || periodIndex < 0
            || !EquipmentAbilityUsagePeriodKinds.IsLimited(periodKind)
        )
        {
            return null;
        }

        string abilityText = ToText(abilityId);
        string periodKindText = ToPeriodKindText(periodKind);
        foreach (EquipmentAbilityUsagePeriodState usage in instance.ability_usage_periods)
        {
            if (
                usage != null
                && string.Equals(usage.AbilityId ?? "", abilityText, StringComparison.Ordinal)
                && string.Equals(usage.PeriodKind ?? "", periodKindText, StringComparison.Ordinal)
                && usage.PeriodIndex == periodIndex
            )
            {
                return usage;
            }
        }
        return null;
    }

    private static bool AllTagsPresent(
        ItemDefinition itemDefinition,
        IReadOnlyList<StringName> requiredTags
    )
    {
        if (requiredTags == null || requiredTags.Count == 0)
            return true;
        foreach (StringName requiredTag in requiredTags)
            if (!BattleEquipmentRequirementRules.ItemHasTag(itemDefinition, requiredTag))
                return false;
        return true;
    }

    private static bool AnyTagPresent(
        ItemDefinition itemDefinition,
        IReadOnlyList<StringName> requiredTags
    )
    {
        if (requiredTags == null || requiredTags.Count == 0)
            return true;
        foreach (StringName requiredTag in requiredTags)
            if (BattleEquipmentRequirementRules.ItemHasTag(itemDefinition, requiredTag))
                return true;
        return false;
    }

    private static StringName NormalizeStringName(StringName value) =>
        ProgressionDataUtils.to_string_name(value);

    private static string ToPeriodKindText(EquipmentAbilityUsagePeriodKind kind) =>
        EquipmentAbilityUsagePeriodKinds.ToStringName(kind).ToString();

    private static string ToText(StringName value) =>
        ProgressionDataUtils.to_string_name(value).ToString();
}
