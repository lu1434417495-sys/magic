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
        ResetStatusWeaponOverlays();
        _state.InitializeTemporarySkillModes(_equipmentAbilityBindingIndex);
        BattleEquipmentResourceRules.Reconcile(_state, _equipmentAbilityBindingIndex, battleStart: true);
        _concealment = null;
        _equipmentRitualRuntime = null;
        _equipmentRitualBattleState = null;
        _attackActionCoordinator.RootCompleted = CompleteEquipmentRoot;
        _attackActionCoordinator.RootSettled = CompleteEquipmentSpells;
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
        {
            BattleEquipmentIlluminationRules.ProjectBindings(unit, GetEquipmentAbilityBindingIndexTyped());
            BattleEquipmentHuntRules.ProjectBindings(unit, GetEquipmentAbilityBindingIndexTyped());
            _equipment_ability_runtime_service?.InitializeCharges(unit);
            _equipment_ability_runtime_service?.ReconcileSpellAbsorption(unit, _state);
        }
        _equipmentTemporalRuntime?.Initialize(_state);
        BattleEquipmentRetargetRules.Reconcile(_state);
        InitializePredeterminedRollPools();
        ReconcileSpatialRuntime();
        BattleEquipmentCommandSupportRules.Reconcile(_state);
        BattlePreparedMovementRules.Reconcile(_state);
        BattleEquipmentDefenseRuntime.Reconcile(_state, _equipment_ability_runtime_service, _grid_service);
        ReconcileEquipmentStealthState();
        Concealment?.RefreshObservations();
        ReconcileStatusWeaponOverlays();
    }

    internal void OnEquipmentTemporalGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context)
    {
        BattleEquipmentDefenseRuntime.Reconcile(context.BattleState, _equipment_ability_runtime_service, _grid_service);
        BattleEquipmentDefenseRuntime.OnGrantedSkill(context, _grid_service);
        _equipmentTemporalRuntime?.OnGrantedSkill(context);
        BattleEquipmentSpatialRuntime.OnGrantedSkill(context);
        BattleEquipmentDefenseRuntime.Reconcile(context.BattleState, _equipment_ability_runtime_service, _grid_service);
    }

    internal void ReconcileEquipmentTemporalState()
    {
        if (_state == null) return;
        ReconcileTemporarySkills();
        BattleEquipmentResourceRules.Reconcile(_state, _equipmentAbilityBindingIndex);
        BattleEquipmentHuntRules.ReconcileMarks(_state);
        BattleEquipmentHuntRules.ReconcileProgress(_state);
        BattleEquipmentRetargetRules.Reconcile(_state);
        ClearInactiveEquipmentBoundStatuses();
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
        {
            _equipment_ability_runtime_service?.ReconcileChargeSources(unit);
            _equipment_ability_runtime_service?.ReconcileSpellAbsorption(unit, _state);
        }
        _equipmentTemporalRuntime?.Reconcile(_state);
        ReconcilePredeterminedRollPools();
        ReconcileSpatialRuntime();
        BattleEquipmentCommandSupportRules.Reconcile(_state);
        BattlePreparedMovementRules.Reconcile(_state);
        BattleEquipmentDefenseRuntime.Reconcile(_state, _equipment_ability_runtime_service, _grid_service);
        ReconcileEquipmentStealthState();
        GetEquipmentRitualRuntime()?.Refresh(CurrentEquipmentEventBatch);
        ReconcileStatusWeaponOverlays();
    }

    internal void ProcessTimedEquipmentEffects(BattleEventBatch batch)
    {
        ReconcileEquipmentTemporalState();
        _equipmentTemporalRuntime?.ProcessAuras(_state, batch);
        AdvanceSpatialRuntime(batch);
        Concealment?.AdvanceTime();
    }

    internal bool HasEquipmentDamageAuras() => _equipmentTemporalRuntime?.HasActiveAuras(_state) == true
        || HasSpatialTimedCheckpoints();

    internal void OnEquipmentActivationStarted(BattleUnitState unit)
    {
        unit?.EquipmentTemporalState.BeginHuntNormalAction();
        ReconcileEquipmentTemporalState();
        _equipment_ability_runtime_service?.ChargeActivationStarted(unit);
        _equipmentTemporalRuntime?.OnActivationStarted(_state, unit);
    }

    internal void OnEquipmentActivationAccepted(BattleUnitState unit)
    {
        if (unit != null) _state?.PredeterminedRolls.BeginNormalActivation(unit.unit_id);
        unit?.EquipmentDefenseState.ActivationAccepted();
        unit?.AmbushUsage.BeginAcceptedAction();
        unit?.EquipmentStealthState.BeginAcceptedAction();
        Concealment?.OnAcceptedActionStart(unit);
        BattlePreparedMovementRules.OnActivationAccepted(_state, unit);
        ReconcileEquipmentTemporalState();
    }

    internal void OnEquipmentActivationEnded(BattleUnitState unit)
    {
        if (_state != null && unit != null && _state.active_unit_id == unit.unit_id) _state.BonusStepEndRequestedByWait = false;
        if (_state?.BonusStep?.ActorId == unit?.unit_id) _state.ClearBonusStep();
        unit?.EquipmentTemporalState.EndHuntNormalAction();
        BattlePreparedMovementRules.OnActivationEnded(unit);
        unit?.EquipmentDefenseState.ActivationEnded();
        Concealment?.OnAcceptedActionEnd(unit);
        unit?.EquipmentChargeState.ClearChargeOpportunities();
        _equipmentTemporalRuntime?.OnActivationEnded(_state, unit);
    }

    private void OnEquipmentUnitDefeated(BattleUnitState unit)
    {
        if (_state?.BonusStep?.ActorId == unit?.unit_id) _state.ClearBonusStep();
        BattleEquipmentResourceRules.Reconcile(_state, _equipmentAbilityBindingIndex);
        ClearInactiveEquipmentBoundStatuses();
        BattleEquipmentInsightRuntime.OnUnitDefeated(_state, unit);
        unit?.PredeterminedRolls.Clear();
        unit?.EquipmentDefenseState.ClearSources();
        unit?.EquipmentSpatialState.ClearSources();
        if (unit != null) unit.EquipmentSpellAbsorptionState = new();
        ReconcileSpatialRuntime();
        Concealment?.OnDeath(unit);
        BattleEquipmentDefenseRules.RefreshAuraImmunities(_state, _grid_service);
        unit?.EquipmentChargeState.ClearTransient();
        BattleEquipmentCommandSupportRules.OnUnitDefeated(_state, unit);
        _equipmentTemporalRuntime?.OnUnitDefeated(_state, unit);
    }

    private void ClearInactiveEquipmentBoundStatuses()
    {
        foreach (StringName id in _equipment_ability_runtime_service
            ?.ClearSourceBoundStatusesForInactiveSources(_state) ?? Array.Empty<StringName>())
            CurrentEquipmentEventBatch?.AddChangedUnitId(id);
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
        state.ClearBonusStep();
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            unit.EquipmentChargeState = new();
            unit.EquipmentTemporalState = new();
            unit.EquipmentSpatialState = new();
            unit.EquipmentSpellAbsorptionState = new();
            unit.EquipmentDefenseState = new();
            unit.ConcealmentState = new();
            unit.EquipmentStealthState = new();
            unit.AmbushUsage = new();
            unit.EquipmentRitualState = new();
            unit.EquipmentInsightState = new();
            unit.PredeterminedRolls.Clear();
            unit.TemporarySkills.Clear();
            BattleTemporaryHitPointService.Clear(unit);
        }
        state.ClearEquipmentPeriodUses();
        state.ClearEquipmentResources();
        state.RestoreNormalWeaponHitBonuses(null);
        state.ClearTemporarySkillModes();
        state.ClearEquipmentMovingAreaState();
        state.ClearEquipmentRetaliationState();
        state.PredeterminedRolls.Clear();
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

    private void CompleteEquipmentSpells(BattleRootDamageCommandState root, BattleEventBatch batch)
    {
        _equipment_ability_runtime_service?.SettleGrantedSkillReactions(root, _state, batch);
        // Reconciliation installs absolute source-bound expiry for newly settled statuses.
        _equipmentTemporalRuntime?.Reconcile(_state);
        foreach (var pending in root.TakeSpellCompletions())
        {
            var owner = _state?.GetUnit(pending.OwnerId);
            BattleEquipmentSpellRules.SettleCompletion(_equipment_ability_runtime_service, owner,
                pending.Cast, _state?.timeline?.current_tu ?? 0);
            if (owner != null) batch?.AddChangedUnitId(owner.unit_id);
        }
        SettleEquipmentPreyDeaths(root, batch);
        BattleEquipmentHuntRules.SettleProgress(_state, root, batch);
    }

    private void CompleteEquipmentRoot(
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    )
    {
        CompleteAmbushRoot(root, batch);
        _equipment_ability_runtime_service?.ResolveAttackAttemptRetaliations(root, batch);
        BattleEquipmentCommandSupportRuntime.ResolvePursuitOnRootCompleted(
            this,
            root,
            batch
        );
    }
}
