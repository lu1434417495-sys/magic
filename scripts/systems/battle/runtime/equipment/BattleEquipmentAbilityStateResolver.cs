using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentAbilityStateResolver
{
    private Func<IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>> _getBindingIndex;

    internal void Setup(Func<IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>> getBindingIndex) =>
        _getBindingIndex = getBindingIndex;

    internal void DisposeRuntime() => _getBindingIndex = null;

    private static readonly StringName OnceScopeTurn = "turn";

    internal void ResolveModifyAbilityStateAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        ModifyAbilityStateActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    )
    {
        BattleUnitState owner = BattleEquipmentAbilityRuntimeService.ResolveSubject(
            payload?.TargetSelector ?? "",
            sourceUnit,
            targetUnit
        );
        EquipmentAbilityBindingDefinition stateBinding = ResolveStateBinding(
            activeBinding,
            binding,
            payload?.BindingId ?? new StringName("")
        );
        StringName stateKey = ProgressionDataUtils.to_string_name(
            payload?.StateKey ?? new StringName("")
        );
        if (owner == null || stateKey == "")
            return;

        StringName operation = ProgressionDataUtils.to_string_name(payload.Operation);
        if (EquipmentAbilityStateRules.IsPersistentCounterState(stateBinding, stateKey))
        {
            EquipmentInstanceState instance = EquipmentAbilityUsageRuntime.FindEquipmentInstance(
                owner,
                activeBinding.Source?.SourceEquipmentInstanceId ?? new StringName("")
            );
            if (instance == null)
                return;
            long currentCounter = EquipmentAbilityStateRules.GetPersistentCounterValue(instance, stateBinding, stateKey, 0);
            long nextCounter = ResolveNextAbilityStateValue(
                currentCounter,
                operation,
                payload.IntDelta
            );
            SetPersistentCounterValue(instance, stateBinding, stateKey, nextCounter);
            SyncDerivedAbilityStates(
                activeBinding,
                stateBinding,
                owner,
                stateKey,
                EquipmentAbilityStateRules.GetPersistentCounterValue(instance, stateBinding, stateKey, 0)
            );
            return;
        }

        StringName chargeKey = EquipmentAbilityStateRules.BuildBindingStateChargeKey(
            activeBinding.Source,
            stateBinding,
            stateKey
        );
        if (chargeKey == "")
            return;

        int current = EquipmentAbilityStateRules.GetAbilityStateValue(owner, stateBinding, chargeKey, stateKey, 0);
        SetAbilityStateValue(
            owner,
            stateBinding,
            chargeKey,
            stateKey,
            EquipmentAbilityConditionRules.ClampFactInt(
                ResolveNextAbilityStateValue(current, operation, payload.IntDelta)
            )
        );
        SyncDerivedAbilityStates(
            activeBinding,
            stateBinding,
            owner,
            stateKey,
            EquipmentAbilityStateRules.GetAbilityStateValue(owner, stateBinding, chargeKey, stateKey, 0)
        );
    }

    private void SyncDerivedAbilityStates(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition stateBinding,
        BattleUnitState owner,
        StringName sourceStateKey,
        long sourceValue
    )
    {
        sourceStateKey = ProgressionDataUtils.to_string_name(sourceStateKey);
        if (owner == null || stateBinding == null || sourceStateKey == "")
            return;
        foreach (
            EquipmentAbilityStateSchemaDefinition schema in stateBinding.StateSchemas
                ?? Array.Empty<EquipmentAbilityStateSchemaDefinition>()
        )
        {
            SyncDerivedAbilityState(
                activeBinding,
                stateBinding,
                owner,
                sourceStateKey,
                sourceValue,
                schema
            );
        }
    }

    private void SyncDerivedAbilityState(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition stateBinding,
        BattleUnitState owner,
        StringName sourceStateKey,
        long sourceValue,
        EquipmentAbilityStateSchemaDefinition schema
    )
    {
        if (
            schema == null
            || ProgressionDataUtils.to_string_name(schema.SyncSourceStateKey) != sourceStateKey
        )
            return;

        StringName syncStateKey = ProgressionDataUtils.to_string_name(schema.StateKey);
        if (syncStateKey == "" || syncStateKey == sourceStateKey)
            return;

        long syncValue = ApplyStateSyncAggregation(
            sourceValue,
            schema.SyncAggregation,
            schema.SyncIntLiteral
        );
        if (EquipmentAbilityStateRules.IsPersistentCounterState(stateBinding, syncStateKey))
        {
            EquipmentInstanceState instance = EquipmentAbilityUsageRuntime.FindEquipmentInstance(
                owner,
                activeBinding.Source?.SourceEquipmentInstanceId ?? new StringName("")
            );
            if (instance == null)
                return;
            SetPersistentCounterValue(instance, stateBinding, syncStateKey, syncValue);
            return;
        }

        StringName syncChargeKey = EquipmentAbilityStateRules.BuildBindingStateChargeKey(
            activeBinding.Source,
            stateBinding,
            syncStateKey
        );
        if (syncChargeKey == "")
            return;
        SetAbilityStateValue(
            owner,
            stateBinding,
            syncChargeKey,
            syncStateKey,
            EquipmentAbilityConditionRules.ClampFactInt(syncValue)
        );
    }

    private static long ResolveNextAbilityStateValue(
        long current,
        StringName operation,
        int intDelta
    )
    {
        return operation == "clear"
            ? 0
            : operation == "add"
                ? current + intDelta
                : intDelta;
    }

    private static long ApplyStateSyncAggregation(
        long rawValue,
        StringName aggregation,
        int intLiteral
    )
    {
        long normalizedValue = Math.Max(rawValue, 0L);
        StringName normalizedAggregation = ProgressionDataUtils.to_string_name(aggregation);
        if (normalizedAggregation == "" || normalizedAggregation == "value")
            return normalizedValue;
        if (normalizedAggregation == "floor_div")
            return normalizedValue / Math.Max(intLiteral, 1);
        return normalizedValue;
    }

    internal static bool TryConsumeOnceScope(
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action,
        BattleUnitState owner
    )
    {
        if (reaction?.OnceScope != OnceScopeTurn)
            return true;
        if (owner == null || binding == null || action == null)
            return false;

        StringName chargeKey = BuildOnceScopeTurnChargeKey(source, binding, reaction, action);
        if (chargeKey == "")
            return false;
        if (!owner.HasPerTurnChargeLimitTyped(chargeKey))
        {
            owner.SetPerTurnChargeLimitTyped(chargeKey, 1);
        }
        if (!owner.HasPerTurnChargeTyped(chargeKey))
        {
            owner.SetPerTurnChargeTyped(chargeKey, owner.GetPerTurnChargeLimitTyped(chargeKey, 1));
        }

        int charge = owner.GetPerTurnChargeTyped(chargeKey, 0);
        if (charge <= 0)
            return false;
        owner.SetPerTurnChargeTyped(chargeKey, charge - 1);
        return true;
    }

    private static StringName BuildOnceScopeTurnChargeKey(
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action
    )
    {
        StringName ownerSourceKey = source?.EffectiveInstanceKey ?? new StringName("");
        StringName sourceInstanceId = source?.SourceEquipmentInstanceId ?? new StringName("");
        if (ownerSourceKey == "")
        {
            ownerSourceKey = source?.EquipmentDefId ?? new StringName("");
        }
        if (ownerSourceKey == "" && sourceInstanceId == "")
        {
            return "";
        }
        StringName bindingId = ProgressionDataUtils.to_string_name(binding?.BindingId ?? new StringName(""));
        StringName reactionId = ProgressionDataUtils.to_string_name(reaction?.ReactionId ?? new StringName(""));
        StringName actionId = ProgressionDataUtils.to_string_name(action?.ActionId ?? new StringName(""));
        if (bindingId == "" || actionId == "")
        {
            return "";
        }
        return new StringName(
            string.Join(
                "|",
                "equipment_ability",
                "turn",
                ownerSourceKey.ToString(),
                sourceInstanceId.ToString(),
                bindingId.ToString(),
                reactionId.ToString(),
                actionId.ToString()
            )
        );
    }

    // §6.1 reaction TU 冷却：与 once_scope 同一身份模型（unit source, binding, reaction,
    // action），值 = last_triggered_tu，挂在 source unit 的 battle-local per-battle
    // charge map 上，随 DuplicateState / AI mutation-exact 一起复制。
    internal static StringName BuildReactionCooldownChargeKey(
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action
    )
    {
        StringName ownerSourceKey = source?.EffectiveInstanceKey ?? new StringName("");
        StringName sourceInstanceId = source?.SourceEquipmentInstanceId ?? new StringName("");
        if (ownerSourceKey == "")
        {
            ownerSourceKey = source?.EquipmentDefId ?? new StringName("");
        }
        if (ownerSourceKey == "" && sourceInstanceId == "")
        {
            return "";
        }
        StringName bindingId = ProgressionDataUtils.to_string_name(binding?.BindingId ?? new StringName(""));
        StringName reactionId = ProgressionDataUtils.to_string_name(reaction?.ReactionId ?? new StringName(""));
        StringName actionId = ProgressionDataUtils.to_string_name(action?.ActionId ?? new StringName(""));
        if (bindingId == "" || actionId == "")
        {
            return "";
        }
        return new StringName(
            string.Join(
                "|",
                "equipment_ability",
                "cooldown",
                ownerSourceKey.ToString(),
                sourceInstanceId.ToString(),
                bindingId.ToString(),
                reactionId.ToString(),
                actionId.ToString()
            )
        );
    }

    internal static bool IsReactionCooldownElapsed(
        BattleUnitState owner,
        StringName chargeKey,
        int cooldownTu,
        int currentTu
    )
    {
        if (cooldownTu <= 0)
        {
            return true;
        }
        if (owner == null || chargeKey == "")
        {
            return false;
        }
        if (!owner.HasPerBattleChargeTyped(chargeKey))
        {
            return true;
        }
        return Math.Max(currentTu, 0) - owner.GetPerBattleChargeTyped(chargeKey, 0)
            >= cooldownTu;
    }

    internal static void CommitReactionCooldown(
        BattleUnitState owner,
        StringName chargeKey,
        int currentTu
    )
    {
        if (owner == null || chargeKey == "")
        {
            return;
        }
        owner.SetPerBattleChargeTyped(chargeKey, Math.Max(currentTu, 0));
    }

    internal EquipmentAbilityBindingDefinition ResolveStateBinding(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition fallbackBinding,
        StringName bindingId
    )
    {
        StringName normalizedBindingId = ProgressionDataUtils.to_string_name(bindingId);
        if (normalizedBindingId == "")
            return fallbackBinding;
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingIndex =
            _getBindingIndex?.Invoke();
        if (
            bindingIndex != null
            && bindingIndex.TryGetValue(normalizedBindingId, out EquipmentAbilityBindingDefinition binding)
            && binding != null
        )
        {
            return binding;
        }
        return fallbackBinding;
    }

    private static void SetPersistentCounterValue(
        EquipmentInstanceState instance,
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey,
        long value
    )
    {
        string counterId = EquipmentAbilityStateRules.BuildPersistentCounterId(binding, stateKey);
        if (instance == null || string.IsNullOrEmpty(counterId))
            return;
        EquipmentAbilityStateSchemaDefinition schema = EquipmentAbilityStateRules.FindStateSchema(binding, stateKey);
        long normalizedValue = Math.Max(value, 0L);
        if (schema != null && schema.MaxIntValue > 0)
            normalizedValue = Math.Min(normalizedValue, schema.MaxIntValue);
        instance.ability_persistent_counters ??= new List<EquipmentAbilityPersistentCounterState>();
        foreach (EquipmentAbilityPersistentCounterState counter in instance.ability_persistent_counters)
        {
            if (counter != null && counter.CounterId == counterId)
            {
                counter.Value = normalizedValue;
                return;
            }
        }
        instance.ability_persistent_counters.Add(
            new EquipmentAbilityPersistentCounterState
            {
                CounterId = counterId,
                Value = normalizedValue,
            }
        );
    }

    private static void SetAbilityStateValue(
        BattleUnitState owner,
        EquipmentAbilityBindingDefinition binding,
        StringName chargeKey,
        StringName stateKey,
        int value
    )
    {
        if (owner == null || chargeKey == "")
            return;
        EquipmentAbilityStateSchemaDefinition schema = EquipmentAbilityStateRules.FindStateSchema(binding, stateKey);
        int normalizedValue = Math.Max(value, 0);
        if (schema != null && schema.MaxIntValue > 0)
            normalizedValue = Math.Min(normalizedValue, schema.MaxIntValue);

        if (EquipmentAbilityStateRules.IsPerBattleState(binding, stateKey))
            owner.SetPerBattleChargeTyped(chargeKey, normalizedValue);
        else
            owner.SetPerTurnChargeTyped(chargeKey, normalizedValue);
    }
}
