using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly record struct BattleEquipmentActiveChargeBinding(BattleEquipmentAbilitySourceReadView Source, EquipmentAbilityBindingDefinition Binding);
internal static class BattleEquipmentMeleeCommandRules
{
    internal static string ChargeSourceKey(BattleEquipmentActiveChargeBinding active) => $"{active.Source.EffectiveInstanceKey}::{active.Binding.BindingId}";
    internal static long BeginProjectedMeleeCommand(BattleUnitState unit, BattleCommand command, BattleState state,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings, out StringName disabledReason,
        IReadOnlyList<CombatEffectDefinition> effects = null)
        => BeginMeleeCommandCore(unit,command,state,CollectProjectedMeleeBindings(unit,bindings),effects,out disabledReason);
    internal static List<BattleEquipmentActiveChargeBinding> CollectProjectedMeleeBindings(BattleUnitState unit,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        var result = new List<BattleEquipmentActiveChargeBinding>();
        if (unit == null || bindings == null) return result;
        foreach (var source in unit.GetEquipmentAbilitySourcesReadViewTyped())
            foreach (var id in source.AbilityIds)
                if (bindings.TryGetValue(id,out var binding) && binding.ActivationStatusId == "")
                    result.Add(new(source,binding));
        result.Sort((a,b) => StringComparer.Ordinal.Compare(ChargeSourceKey(a),ChargeSourceKey(b)));
        return result;
    }
    internal static long BeginMeleeCommandCore(BattleUnitState unit, BattleCommand command,BattleState state,
        List<BattleEquipmentActiveChargeBinding> active,IReadOnlyList<CombatEffectDefinition> effects,out StringName disabledReason)
    {
        disabledReason = "";
        if (unit == null || command == null) { disabledReason = "equipment_melee_invalid_command"; return 0; }
        StringName dischargePoolId = command.GetEquipmentDischargePoolId();
        StringName burstModifierId = command.GetEquipmentMeleeBurstModifierId();
        int burstSegments = command.GetEquipmentMeleeBurstSegments();
        if (burstSegments < 0
            || (burstModifierId == "") != (burstSegments == 0))
        { disabledReason = "equipment_melee_invalid_options"; return 0; }
        bool hasOptions = dischargePoolId != "" || burstSegments > 0;
        if (hasOptions && (!command.IsSkill() || !unit.IsAlive()
            || unit.GetWeaponProjectionReadViewTyped().Values.RangeType == "ranged"
            || effects?.Any(e => e?.EffectKind == BattleEffectKind.Damage && e.AddWeaponDice) != true))
        { disabledReason = "equipment_melee_requires_melee_attack"; return 0; }
        var local = new BattleEquipmentMeleeCommandState();
        if (dischargePoolId != "")
        {
            foreach (var source in active)
                foreach (var profile in source.Binding.GetProfiles<EquipmentChargeProfileDefinition>())
                    if (profile.AllowsDischarge && profile.PoolId == dischargePoolId
                        && unit.EquipmentChargeState.Available(profile.PoolId) > 0)
                    {
                        local.PoolId = profile.PoolId; local.DischargeSourceKey = ChargeSourceKey(source);
                        local.CandidateSequences = unit.EquipmentChargeState.Pools[profile.PoolId].Tokens
                            .Where(t => t.ReadyActivation <= unit.EquipmentChargeState.Activation).Select(t => t.Sequence).ToHashSet();
                        break;
                    }
            if (local.PoolId == "") { disabledReason = "equipment_charge_unavailable"; return 0; }
        }
        if (burstSegments > 0)
        {
            foreach (var source in active)
                foreach (var burst in source.Binding.GetProfiles<EquipmentMeleeBurstDefinition>())
                    if (burst.ModifierId == burstModifierId)
                    {
                        string key = ChargeSourceKey(source);
                        int reserved = unit.EquipmentChargeState.Commands.Where(c => c.BurstSourceKey == key
                            && c.BurstModifierId == burst.ModifierId).Sum(c => c.BurstRemaining);
                        int available = GetMeleeBurstRemaining(unit,source.Source,burst,state) - reserved;
                        if (burstSegments <= available)
                        {
                            local.BurstSourceKey = key; local.BurstModifierId = burst.ModifierId;
                            local.BurstRemaining = burstSegments;
                        }
                    }
            if (local.BurstRemaining <= 0) { disabledReason = "equipment_melee_burst_unavailable"; return 0; }
        }
        return unit.EquipmentChargeState.Push(local);
    }
    internal static int GetMeleeBurstRemaining(BattleUnitState unit, BattleEquipmentAbilitySourceReadView source,
        EquipmentMeleeBurstDefinition burst, BattleState state)
    {
        if (!EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(unit,source.SourceEquipmentInstanceId,
            burst.UsageKey,burst.UsagePeriod,burst.MaxUses,state?.GetEnvironmentSnapshot()?.WorldStep ?? -1)) return 0;
        if (burst.UsagePeriod == EquipmentAbilityUsagePeriodKind.PerBattle)
            return unit.GetPerBattleChargeTyped($"equipment_period::{source.SourceEquipmentInstanceId}::{burst.UsageKey}",burst.MaxUses);
        var instance = EquipmentAbilityUsageRuntime.FindEquipmentInstance(unit,source.SourceEquipmentInstanceId);
        int period = EquipmentAbilityUsageRuntime.ResolvePeriodIndex(burst.UsagePeriod,state?.GetEnvironmentSnapshot()?.WorldStep ?? -1);
        return Math.Max(burst.MaxUses-EquipmentAbilityUsageRuntime.GetUsedCount(instance,burst.UsageKey,burst.UsagePeriod,period),0);
    }
}
