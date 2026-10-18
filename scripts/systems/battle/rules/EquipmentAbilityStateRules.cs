using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Storage rules of equipment ability state, shared by the runtime state resolver (which
/// writes it) and every condition domain (which reads it): the state schema lookup, the
/// per-battle/per-turn/persistent-counter storage choice, the charge and counter keys and
/// the read of the current value with the schema's initial value.
/// </summary>
internal static class EquipmentAbilityStateRules
{
    private static readonly StringName ResetTimingPerBattle = "per_battle";
    private static readonly StringName ResetTimingBattle = "battle";
    private static readonly StringName ResetTimingPersistentCounter = "persistent_counter";

    internal static EquipmentAbilityStateSchemaDefinition FindStateSchema(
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

    internal static bool IsPerBattleState(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        StringName resetTiming = ProgressionDataUtils.to_string_name(
            FindStateSchema(binding, stateKey)?.ResetTiming ?? new StringName("")
        );
        return resetTiming == ResetTimingPerBattle || resetTiming == ResetTimingBattle;
    }

    internal static bool IsPersistentCounterState(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        StringName resetTiming = ProgressionDataUtils.to_string_name(
            FindStateSchema(binding, stateKey)?.ResetTiming ?? new StringName("")
        );
        return resetTiming == ResetTimingPersistentCounter;
    }

    internal static string BuildPersistentCounterId(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        StringName bindingId = ProgressionDataUtils.to_string_name(
            binding?.BindingId ?? new StringName("")
        );
        StringName normalizedStateKey = ProgressionDataUtils.to_string_name(stateKey);
        if (bindingId == "" || normalizedStateKey == "")
            return "";
        return $"{bindingId}:{normalizedStateKey}";
    }

    /// <summary>
    /// The stored persistent counter, else the schema's initial value, else
    /// <paramref name="fallback"/>; never negative.
    /// </summary>
    internal static long GetPersistentCounterValue(
        EquipmentInstanceState instance,
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey,
        long fallback
    )
    {
        string counterId = BuildPersistentCounterId(binding, stateKey);
        if (instance == null || string.IsNullOrEmpty(counterId))
            return Math.Max(fallback, 0L);
        foreach (
            EquipmentAbilityPersistentCounterState counter in instance.ability_persistent_counters
                ?? new List<EquipmentAbilityPersistentCounterState>()
        )
        {
            if (counter != null && counter.CounterId == counterId)
                return Math.Max(counter.Value, 0L);
        }
        EquipmentAbilityStateSchemaDefinition schema = FindStateSchema(binding, stateKey);
        return Math.Max(schema?.InitialIntValue ?? fallback, 0L);
    }

    /// <summary>
    /// Charge key of a binding state: the source equipment instance, else its definition,
    /// else its effective key, plus the state key. Empty when no source key exists.
    /// </summary>
    internal static StringName BuildBindingStateChargeKey(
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

    /// <summary>
    /// Current per-battle or per-turn state value; the schema's initial value (else
    /// <paramref name="fallback"/>) when nothing is stored yet.
    /// </summary>
    internal static int GetAbilityStateValue(
        BattleUnitState owner,
        EquipmentAbilityBindingDefinition binding,
        StringName chargeKey,
        StringName stateKey,
        int fallback
    )
    {
        if (owner == null || chargeKey == "")
            return fallback;
        EquipmentAbilityStateSchemaDefinition schema = FindStateSchema(binding, stateKey);
        int initial = schema != null ? Math.Max(schema.InitialIntValue, 0) : Math.Max(fallback, 0);
        return IsPerBattleState(binding, stateKey)
            ? owner.GetPerBattleChargeTyped(chargeKey, initial)
            : owner.GetPerTurnChargeTyped(chargeKey, initial);
    }
}
