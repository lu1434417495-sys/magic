using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private BattleEquipmentTemporalRuntimeService _equipmentTemporalRuntime;

    private void InitializeEquipmentTemporalState()
    {
        if (_state == null) return;
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
            _equipment_ability_runtime_service?.InitializeCharges(unit);
        _equipmentTemporalRuntime?.Initialize(_state);
    }

    internal void OnEquipmentTemporalGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context) =>
        _equipmentTemporalRuntime?.OnGrantedSkill(context);

    internal void ReconcileEquipmentTemporalState()
    {
        if (_state == null) return;
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
            _equipment_ability_runtime_service?.ReconcileChargeSources(unit);
        _equipmentTemporalRuntime?.Reconcile(_state);
    }

    internal void ProcessTimedEquipmentEffects(BattleEventBatch batch)
    {
        ReconcileEquipmentTemporalState();
        _equipmentTemporalRuntime?.ProcessAuras(_state, batch);
    }

    internal bool HasEquipmentDamageAuras() => _equipmentTemporalRuntime?.HasActiveAuras(_state) == true;

    internal void OnEquipmentActivationStarted(BattleUnitState unit)
    {
        ReconcileEquipmentTemporalState();
        _equipment_ability_runtime_service?.ChargeActivationStarted(unit);
        _equipmentTemporalRuntime?.OnActivationStarted(_state, unit);
    }

    internal void OnEquipmentActivationEnded(BattleUnitState unit) =>
        _equipmentTemporalRuntime?.OnActivationEnded(_state, unit);

    private void OnEquipmentUnitDefeated(BattleUnitState unit)
    {
        unit?.EquipmentChargeState.ClearTransient();
        _equipmentTemporalRuntime?.OnUnitDefeated(_state, unit);
    }

    internal IReadOnlySet<string> CaptureEquipmentMoveSources(BattleUnitState unit) =>
        _equipment_ability_runtime_service?.CollectActiveBindings(unit)
            .Select(BattleEquipmentAbilityRuntimeService.ChargeSourceKey).ToHashSet(StringComparer.Ordinal)
        ?? new HashSet<string>(StringComparer.Ordinal);

    internal void OnEquipmentOrdinaryMoveEnded(BattleUnitState unit, Vector2I start, Vector2I end,
        bool unlocked, IReadOnlySet<string> startSourceKeys) =>
        _equipment_ability_runtime_service?.ChargeMoveEnded(unit, start, end, unlocked,
            _state?.timeline?.current_tu ?? 0, startSourceKeys);

    private static void ClearEquipmentBattleState(BattleState state)
    {
        if (state == null) return;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            unit.EquipmentChargeState = new();
            unit.EquipmentTemporalState = new();
        }
    }

    private void OnEquipmentPositionCommitted(BattleState state, BattleUnitState unit)
    {
        if (ReferenceEquals(state, _state) && _attackActionCoordinator?.CurrentRootBatch is BattleEventBatch batch)
            ProcessTimedEquipmentEffects(batch);
    }
}
