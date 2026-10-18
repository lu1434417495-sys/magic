using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private BattleEquipmentTemporalRuntimeService _equipmentTemporalRuntime;
    internal BattleEventBatch CurrentEquipmentEventBatch => _attackActionCoordinator?.CurrentRootBatch;

    private void InitializeEquipmentTemporalState()
    {
        if (_state == null) return;
        _concealment = null;
        _attackActionCoordinator.RootCompleted = CompleteAmbushRoot;
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
            _equipment_ability_runtime_service?.InitializeCharges(unit);
        _equipmentTemporalRuntime?.Initialize(_state);
        BattleEquipmentDefenseRuntime.Reconcile(_state, _equipment_ability_runtime_service, _grid_service);
        ReconcileEquipmentStealthState();
        Concealment?.RefreshObservations();
    }

    internal void OnEquipmentTemporalGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        BattleEquipmentDefenseRuntime.Reconcile(context.BattleState, _equipment_ability_runtime_service, _grid_service);
        BattleEquipmentDefenseRuntime.OnGrantedSkill(context, _grid_service);
        _equipmentTemporalRuntime?.OnGrantedSkill(context);
        BattleEquipmentDefenseRuntime.Reconcile(context.BattleState, _equipment_ability_runtime_service, _grid_service);
    }

    internal void ReconcileEquipmentTemporalState()
    {
        if (_state == null) return;
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
            _equipment_ability_runtime_service?.ReconcileChargeSources(unit);
        _equipmentTemporalRuntime?.Reconcile(_state);
        BattleEquipmentDefenseRuntime.Reconcile(_state, _equipment_ability_runtime_service, _grid_service);
        ReconcileEquipmentStealthState();
    }

    internal void ProcessTimedEquipmentEffects(BattleEventBatch batch)
    {
        ReconcileEquipmentTemporalState();
        _equipmentTemporalRuntime?.ProcessAuras(_state, batch);
        Concealment?.AdvanceTime();
    }

    internal bool HasEquipmentDamageAuras() => _equipmentTemporalRuntime?.HasActiveAuras(_state) == true;

    internal void OnEquipmentActivationStarted(BattleUnitState unit)
    {
        ReconcileEquipmentTemporalState();
        _equipment_ability_runtime_service?.ChargeActivationStarted(unit);
        _equipmentTemporalRuntime?.OnActivationStarted(_state, unit);
    }

    internal void OnEquipmentActivationAccepted(BattleUnitState unit)
    {
        unit?.EquipmentDefenseState.ActivationAccepted();
        unit?.AmbushUsage.BeginAcceptedAction();
        unit?.EquipmentStealthState.BeginAcceptedAction();
        Concealment?.OnAcceptedActionStart(unit);
        ReconcileEquipmentTemporalState();
    }

    internal void OnEquipmentActivationEnded(BattleUnitState unit)
    {
        unit?.EquipmentDefenseState.ActivationEnded();
        Concealment?.OnAcceptedActionEnd(unit);
        unit?.EquipmentChargeState.ClearChargeOpportunities();
        _equipmentTemporalRuntime?.OnActivationEnded(_state, unit);
    }

    private void OnEquipmentUnitDefeated(BattleUnitState unit)
    {
        unit?.EquipmentDefenseState.ClearSources();
        Concealment?.OnDeath(unit);
        BattleEquipmentDefenseRules.RefreshAuraImmunities(_state, _grid_service);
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
            unit.EquipmentDefenseState = new();
            unit.ConcealmentState = new();
            unit.EquipmentStealthState = new();
            unit.AmbushUsage = new();
            BattleTemporaryHitPointService.Clear(unit);
        }
        state.ClearEquipmentPeriodUses();
        state.ClearEquipmentMovingAreaState();
        state.ClearEquipmentRetaliationState();
    }

    private void OnEquipmentPositionCommitted(BattleState state, BattleUnitState unit)
    {
        if (!ReferenceEquals(state, _state)) return;
        Concealment?.OnPositionChanged(unit, ordinaryFootstep: false);
        // Position-dependent immunity is committed state, even when this movement
        // owner is called without a reaction root. Only active aura effects need a batch.
        BattleEquipmentDefenseRules.RefreshAuraImmunities(state, _grid_service);
        _equipmentTemporalRuntime?.Reconcile(state);
        if (_attackActionCoordinator?.CurrentRootBatch is BattleEventBatch batch)
            ProcessTimedEquipmentEffects(batch);
    }
}
