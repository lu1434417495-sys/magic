using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private BattleEquipmentTemporalRuntimeService _equipmentTemporalRuntime;
    private readonly BattleLifecycleHookPipeline _equipmentLifecycleHooks =
        CreateDefaultLifecycleHookPipeline();

    internal BattleEventBatch CurrentEquipmentEventBatch =>
        _attackActionCoordinator?.CurrentRootBatch;

    internal IReadOnlyList<IBattleLifecycleHook> EquipmentLifecycleHooks =>
        _equipmentLifecycleHooks.Hooks;

    internal void RegisterLifecycleHook(IBattleLifecycleHook hook) =>
        _equipmentLifecycleHooks.Register(hook);

    private static BattleLifecycleHookPipeline CreateDefaultLifecycleHookPipeline() =>
        new(
            new IBattleLifecycleHook[]
            {
                new BattleTemporarySkillLifecycleHook(),
                new BattleEquipmentResourceLifecycleHook(),
                new BattleHuntLifecycleHook(),
                new BattleMovementAttackLifecycleHook(),
                new BattleEquipmentChargeAndAbsorptionLifecycleHook(),
                new BattleEquipmentDefenseLifecycleHook(),
                new BattleEquipmentTemporalAuraLifecycleHook(),
                new BattleEquipmentHealingLifecycleHook(),
                new BattlePredeterminedRollLifecycleHook(),
                new BattleSpatialEquipmentLifecycleHook(),
                new BattleCommandSupportAndPreparedMovementLifecycleHook(),
                new BattleStealthAndAmbushLifecycleHook(),
                new BattleInsightAndRitualLifecycleHook(),
                new BattlePracticeLifecycleHook(),
            }
        );

    private void InitializeEquipmentTemporalState()
    {
        if (_state == null)
        {
            return;
        }
        _attackActionCoordinator.RootCompleted = CompleteEquipmentRoot;
        _attackActionCoordinator.RootSettled = CompleteEquipmentSpells;
        _equipmentLifecycleHooks.OnBattleInitialized(this, _state);
    }

    internal void OnEquipmentTemporalGrantedSkill(
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        _equipmentLifecycleHooks.OnGrantedSkillUsed(this, context);
    }

    internal void ReconcileEquipmentTemporalState(BattleEventBatch batch = null)
    {
        if (_state == null)
        {
            return;
        }
        batch ??= CurrentEquipmentEventBatch;
        _equipmentLifecycleHooks.OnReconcile(this, _state, batch);
    }

    internal void ProcessTimedEquipmentEffects(
        BattleEventBatch batch,
        BattleConcealmentService.PositionObservationRefresh positionRefresh = null
    )
    {
        ReconcileEquipmentTemporalState(batch);
        _equipmentLifecycleHooks.OnProcessTimedEffects(this, _state, batch, positionRefresh);
    }

    internal void ExpireEquipmentDefenseEffects(BattleEventBatch batch)
    {
        _equipmentLifecycleHooks.OnExpireTimedDefenseEffects(this, _state, batch);
    }

    internal bool HasEquipmentDamageAuras() =>
        _equipmentLifecycleHooks.HasActiveTimedAuras(this, _state);

    internal void OnEquipmentActivationStarted(BattleUnitState unit)
    {
        _equipmentLifecycleHooks.OnActivationStartedBeforeReconcile(this, _state, unit);
        ReconcileEquipmentTemporalState();
        _equipmentLifecycleHooks.OnActivationStartedAfterReconcile(this, _state, unit);
    }

    internal void OnEquipmentActivationAccepted(BattleUnitState unit)
    {
        _equipmentLifecycleHooks.OnActivationAccepted(this, _state, unit);
        ReconcileEquipmentTemporalState();
    }

    internal void OnEquipmentActivationEnded(BattleUnitState unit)
    {
        _equipmentLifecycleHooks.OnActivationEnded(this, _state, unit);
    }

    internal void OnEquipmentSkillCommitted(
        BattleUnitState actor,
        SkillDefinition skill,
        BattleEventBatch batch
    )
    {
        _equipmentLifecycleHooks.OnSkillCommitted(this, _state, actor, skill, batch);
    }

    internal void OnEquipmentUnitDefeatedByRuntimeEffect(
        BattleUnitState defeatedUnit,
        BattleUnitState killerUnit
    )
    {
        _equipmentLifecycleHooks.OnUnitDefeatedByRuntimeEffect(
            this,
            _state,
            defeatedUnit,
            killerUnit
        );
    }

    internal void OnEquipmentBeforeDefeatedUnitCleanup(BattleUnitState defeatedUnit)
    {
        _equipmentLifecycleHooks.OnBeforeDefeatedUnitCleanup(
            this,
            _state,
            defeatedUnit
        );
    }

    private void OnEquipmentUnitDefeated(BattleUnitState unit, BattleEventBatch batch)
    {
        batch ??= CurrentEquipmentEventBatch;
        _equipmentLifecycleHooks.OnUnitDefeated(this, _state, unit, batch);
    }

    internal void OnEquipmentBattleEnding()
    {
        _equipmentLifecycleHooks.OnBattleEnding(this, _state);
    }

    private void ClearInactiveEquipmentBoundStatuses(BattleEventBatch batch = null)
    {
        BattleEventBatch effectiveBatch = batch ?? CurrentEquipmentEventBatch;
        foreach (
            StringName id in _equipment_ability_runtime_service
                ?.ClearSourceBoundStatusesForInactiveSources(_state)
            ?? Array.Empty<StringName>()
        )
        {
            effectiveBatch?.AddChangedUnitId(id);
        }
    }

    internal IReadOnlySet<string> CaptureEquipmentMoveSources(BattleUnitState unit) =>
        _equipment_ability_runtime_service
            ?.CollectActiveBindings(unit)
            .Select(BattleEquipmentAbilityRuntimeService.ChargeSourceKey)
            .ToHashSet(StringComparer.Ordinal)
        ?? new HashSet<string>(StringComparer.Ordinal);

    internal void OnEquipmentOrdinaryMoveEnded(
        BattleUnitState unit,
        Vector2I start,
        Vector2I end,
        bool unlocked,
        IReadOnlySet<string> startSourceKeys
    ) =>
        _equipment_ability_runtime_service?.ChargeMoveEnded(
            unit,
            start,
            end,
            unlocked,
            _state?.timeline?.current_tu ?? 0,
            startSourceKeys
        );

    private static void ClearEquipmentBattleState(BattleState state)
    {
        if (state == null)
        {
            return;
        }
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            unit?.ClearComponentsForBattleReset();
            BattleTemporaryHitPointService.Clear(unit);
        }
        state.ClearComponentsForBattleReset();
    }

    private void OnEquipmentPositionCommitted(BattleState state, BattleUnitState unit)
    {
        if (!ReferenceEquals(state, _state))
        {
            return;
        }
        var positionRefresh = CurrentEquipmentEventBatch != null && !_equipmentLifecycleHooks.HasRegisteredHooks
            ? new BattleConcealmentService.PositionObservationRefresh()
            : null;
        _equipmentLifecycleHooks.OnPositionCommitted(this, state, unit, positionRefresh);
        if (_attackActionCoordinator?.CurrentRootBatch is BattleEventBatch batch)
        {
            ProcessTimedEquipmentEffects(batch, positionRefresh);
        }
    }

    private void CompleteEquipmentSpells(
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    )
    {
        _equipmentLifecycleHooks.OnRootSettled(this, root, batch);
    }

    private void CompleteEquipmentRoot(
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    )
    {
        _equipmentLifecycleHooks.OnRootCompleted(this, root, batch);
    }

    private sealed class BattleTemporarySkillLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 100;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            runtime.ResetStatusWeaponOverlays();
            state.InitializeTemporarySkillModes(runtime._equipmentAbilityBindingIndex);
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            runtime.ReconcileTemporarySkills();
        }

        public void OnRootSettled(
            BattleRuntimeModule runtime,
            BattleRootDamageCommandState root,
            BattleEventBatch batch
        )
        {
            runtime._equipment_ability_runtime_service?.SettleGrantedSkillReactions(
                root,
                runtime._state,
                batch
            );
            runtime._equipmentTemporalRuntime?.Reconcile(runtime._state);
            foreach (var pending in root.TakeSpellCompletions())
            {
                BattleUnitState owner = runtime._state?.GetUnit(pending.OwnerId);
                BattleEquipmentSpellRules.SettleCompletion(
                    runtime._equipment_ability_runtime_service,
                    owner,
                    pending.Cast,
                    runtime._state?.timeline?.current_tu ?? 0
                );
                if (owner != null)
                {
                    batch?.AddChangedUnitId(owner.unit_id);
                }
            }
        }
    }

    private sealed class BattleEquipmentResourceLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 200;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            BattleEquipmentResourceRules.Reconcile(
                state,
                runtime._equipmentAbilityBindingIndex,
                battleStart: true
            );
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            BattleEquipmentResourceRules.Reconcile(
                state,
                runtime._equipmentAbilityBindingIndex
            );
        }

        public void OnUnitDefeated(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit,
            BattleEventBatch batch
        )
        {
            BattleEquipmentDefenseRules.RevokeSourceBoundGrants(
                state,
                unit?.unit_id ?? new StringName(""),
                batch
            );
            if (state?.BonusStep?.ActorId == unit?.unit_id)
            {
                state.ClearBonusStep();
            }
            BattleEquipmentResourceRules.Reconcile(
                state,
                runtime._equipmentAbilityBindingIndex
            );
        }
    }

    private sealed class BattleHuntLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 300;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            runtime._concealment = null;
            runtime._equipmentRitualRuntime = null;
            runtime._equipmentRitualBattleState = null;
            foreach (BattleUnitState unit in state.GetUnitsTyped())
            {
                BattleEquipmentIlluminationRules.ProjectBindings(
                    unit,
                    runtime.GetEquipmentAbilityBindingIndexTyped()
                );
                BattleEquipmentHuntRules.ProjectBindings(
                    unit,
                    runtime.GetEquipmentAbilityBindingIndexTyped()
                );
            }
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            BattleEquipmentHuntRules.ReconcileMarks(state);
            BattleEquipmentHuntRules.ReconcileProgress(state);
            BattleEquipmentRetargetRules.Reconcile(state);
        }

        public void OnActivationStartedBeforeReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            unit?.EquipmentTemporalState.BeginHuntNormalAction();
        }

        public void OnActivationEnded(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            if (state != null && unit != null && state.active_unit_id == unit.unit_id)
            {
                state.BonusStepEndRequestedByWait = false;
            }
            if (state?.BonusStep?.ActorId == unit?.unit_id)
            {
                state.ClearBonusStep();
            }
            unit?.EquipmentTemporalState.EndHuntNormalAction();
        }

        public void OnUnitDefeatedByRuntimeEffect(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState defeatedUnit,
            BattleUnitState killerUnit
        )
        {
            runtime.CaptureEquipmentPreyBounty(defeatedUnit, killerUnit);
        }

        public void OnBeforeDefeatedUnitCleanup(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState defeatedUnit
        )
        {
            runtime.CaptureEquipmentPreyDeath(defeatedUnit);
        }

        public void OnRootSettled(
            BattleRuntimeModule runtime,
            BattleRootDamageCommandState root,
            BattleEventBatch batch
        )
        {
            runtime.SettleEquipmentPreyDeaths(root, batch);
            BattleEquipmentHuntRules.SettleProgress(runtime._state, root, batch);
        }
    }

    private sealed class BattleMovementAttackLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 350;

        public void OnActivationStartedBeforeReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            if (unit != null)
            {
                unit.MovementAttackState.BeginNormalAction(
                    unit.EquipmentTemporalState.NormalActionSerial
                );
            }
        }

        public void OnActivationEnded(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            unit?.MovementAttackState.ClearPreparation();
        }

        public void OnSkillCommitted(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState actor,
            SkillDefinition skill,
            BattleEventBatch batch
        )
        {
            runtime.OnMovementAttackSkillCommitted(actor, skill);
            BattleEquipmentMovementFollowupRules.OnSkillCommitted(state, actor, skill);
        }

        public void OnRootSettled(
            BattleRuntimeModule runtime,
            BattleRootDamageCommandState root,
            BattleEventBatch batch
        )
        {
            runtime.CompleteMovementAttackRoot(root, batch);
            BattleEquipmentMovementFollowupRules.CompleteRoot(
                runtime._state,
                root,
                batch
            );
        }
    }

    private sealed class BattleEquipmentChargeAndAbsorptionLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 400;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            foreach (BattleUnitState unit in state.GetUnitsTyped())
            {
                runtime._equipment_ability_runtime_service?.InitializeCharges(unit);
                runtime._equipment_ability_runtime_service?.SpellAbsorptionResolver
                    .ReconcileSpellAbsorption(unit, state);
            }
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            runtime.ClearInactiveEquipmentBoundStatuses(batch);
            foreach (BattleUnitState unit in state.GetUnitsTyped())
            {
                runtime._equipment_ability_runtime_service?.ReconcileChargeSources(unit);
                runtime._equipment_ability_runtime_service?.SpellAbsorptionResolver
                    .ReconcileSpellAbsorption(unit, state);
            }
        }

        public void OnActivationStartedAfterReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            runtime._equipment_ability_runtime_service?.ChargeActivationStarted(unit);
        }

        public void OnUnitDefeated(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit,
            BattleEventBatch batch
        )
        {
            runtime.ClearInactiveEquipmentBoundStatuses(batch);
            BattleEquipmentInsightRuntime.OnUnitDefeated(state, unit);
            unit?.PredeterminedRolls.Clear();
            unit?.EquipmentDefenseState.ClearSources();
            unit?.EquipmentSpatialState.ClearSources();
            BattleEquipmentSpellAbsorptionResolver.Reset(unit);
            runtime.ReconcileSpatialRuntime();
            runtime.Concealment?.OnDeath(unit);
            BattleEquipmentDefenseRuntime.Reconcile(
                state,
                runtime._equipment_ability_runtime_service,
                runtime._grid_service,
                batch
            );
            unit?.EquipmentChargeState.ClearTransient();
            BattleEquipmentCommandSupportRules.OnUnitDefeated(state, unit);
            runtime._equipmentTemporalRuntime?.OnUnitDefeated(state, unit);
        }
    }

    private sealed class BattleEquipmentDefenseLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 500;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            BattleEquipmentDefenseRuntime.Reconcile(
                state,
                runtime._equipment_ability_runtime_service,
                runtime._grid_service
            );
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            BattleEquipmentDefenseRuntime.Reconcile(
                state,
                runtime._equipment_ability_runtime_service,
                runtime._grid_service,
                batch
            );
        }

        public void OnGrantedSkillUsed(
            BattleRuntimeModule runtime,
            BattleEquipmentAbilityGrantedSkillUsedContext context
        )
        {
            BattleEquipmentDefenseRuntime.Reconcile(
                context.BattleState,
                runtime._equipment_ability_runtime_service,
                runtime._grid_service,
                context.Batch
            );
            BattleEquipmentDefenseRuntime.OnGrantedSkill(context, runtime._grid_service);
        }

        public void OnExpireTimedDefenseEffects(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            BattleEquipmentDefenseRuntime.ExpireTimedGrants(state, batch);
            BattleEquipmentDefenseRules.RefreshAuraImmunities(
                state,
                runtime._grid_service,
                batch
            );
        }

        public void OnActivationAccepted(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            if (unit != null)
            {
                state?.PredeterminedRolls.BeginNormalActivation(unit.unit_id);
            }
            unit?.EquipmentDefenseState.ActivationAccepted();
        }

        public void OnRootSettled(
            BattleRuntimeModule runtime,
            BattleRootDamageCommandState root,
            BattleEventBatch batch
        )
        {
            BattleProfessionDefenseRules.CompleteRoot(runtime._state, root, batch);
        }
    }

    private sealed class BattleEquipmentTemporalAuraLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 600;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            runtime._equipmentTemporalRuntime?.Initialize(state);
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            runtime._equipmentTemporalRuntime?.Reconcile(state);
        }

        public void OnGrantedSkillUsed(
            BattleRuntimeModule runtime,
            BattleEquipmentAbilityGrantedSkillUsedContext context
        )
        {
            runtime._equipmentTemporalRuntime?.OnGrantedSkill(context);
        }

        public void OnProcessTimedEffects(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch,
            BattleConcealmentService.PositionObservationRefresh positionRefresh
        )
        {
            runtime._equipmentTemporalRuntime?.ProcessAuras(state, batch);
        }

        public bool HasActiveTimedAuras(BattleRuntimeModule runtime, BattleState state) =>
            runtime._equipmentTemporalRuntime?.HasActiveAuras(state) == true;

        public void OnActivationStartedAfterReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            runtime._equipmentTemporalRuntime?.OnActivationStarted(state, unit);
        }
    }

    private sealed class BattleEquipmentHealingLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 700;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            BattleEquipmentHealingRuntime.Reconcile(
                state,
                runtime._equipment_ability_runtime_service
            );
            BattleEquipmentRetargetRules.Reconcile(state);
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            BattleEquipmentHealingRuntime.Reconcile(
                state,
                runtime._equipment_ability_runtime_service
            );
        }

        public void OnGrantedSkillUsed(
            BattleRuntimeModule runtime,
            BattleEquipmentAbilityGrantedSkillUsedContext context
        )
        {
            BattleEquipmentHealingRuntime.OnGrantedSkill(
                context,
                runtime._equipment_ability_runtime_service,
                runtime._grid_service
            );
        }

        public void OnProcessTimedEffects(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch,
            BattleConcealmentService.PositionObservationRefresh positionRefresh
        )
        {
            BattleEquipmentHealingRuntime.Process(state, runtime._grid_service, batch);
        }

        public bool HasActiveTimedAuras(BattleRuntimeModule runtime, BattleState state) =>
            BattleEquipmentHealingRuntime.HasClocks(state);
    }

    private sealed class BattlePredeterminedRollLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 800;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            runtime.InitializePredeterminedRollPools();
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            runtime.ReconcilePredeterminedRollPools();
        }
    }

    private sealed class BattleSpatialEquipmentLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 900;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            runtime.ReconcileSpatialRuntime();
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            runtime.ReconcileSpatialRuntime();
        }

        public void OnGrantedSkillUsed(
            BattleRuntimeModule runtime,
            BattleEquipmentAbilityGrantedSkillUsedContext context
        )
        {
            BattleEquipmentSpatialRuntime.OnGrantedSkill(context);
            BattleEquipmentDefenseRuntime.Reconcile(
                context.BattleState,
                runtime._equipment_ability_runtime_service,
                runtime._grid_service,
                context.Batch
            );
            if (!context.IsPreview || context.IsDetachedPreview)
            {
                runtime._equipmentTemporalRuntime?.Reconcile(context.BattleState);
            }
        }

        public void OnProcessTimedEffects(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch,
            BattleConcealmentService.PositionObservationRefresh positionRefresh
        )
        {
            runtime.AdvanceSpatialRuntime(batch);
        }

        public bool HasActiveTimedAuras(BattleRuntimeModule runtime, BattleState state) =>
            runtime.HasSpatialTimedCheckpoints();
    }

    private sealed class BattleCommandSupportAndPreparedMovementLifecycleHook
        : IBattleLifecycleHook
    {
        public int Order => 1000;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            BattleEquipmentCommandSupportRules.Reconcile(state);
            BattlePreparedMovementRules.Reconcile(state);
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            BattleEquipmentCommandSupportRules.Reconcile(state);
            BattlePreparedMovementRules.Reconcile(state);
        }

        public void OnActivationEnded(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            BattlePreparedMovementRules.OnActivationEnded(unit);
            unit?.EquipmentDefenseState.ActivationEnded();
        }
    }

    private sealed class BattleStealthAndAmbushLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 1100;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            runtime.ReconcileEquipmentStealthState();
            runtime.ReconcileMovementAttackSources();
            runtime.Concealment?.RefreshObservations();
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            runtime.ReconcileEquipmentStealthState();
            runtime.ReconcileMovementAttackSources();
        }

        public void OnProcessTimedEffects(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch,
            BattleConcealmentService.PositionObservationRefresh positionRefresh
        )
        {
            runtime.Concealment?.AdvanceTime(positionRefresh);
        }

        public void OnActivationAccepted(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            unit?.AmbushUsage.BeginAcceptedAction();
            unit?.EquipmentStealthState.BeginAcceptedAction();
            runtime.Concealment?.OnAcceptedActionStart(unit);
            BattlePreparedMovementRules.OnActivationAccepted(state, unit);
        }

        public void OnActivationEnded(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit
        )
        {
            runtime.Concealment?.OnAcceptedActionEnd(unit);
            unit?.EquipmentChargeState.ClearChargeOpportunities();
            runtime._equipmentTemporalRuntime?.OnActivationEnded(state, unit);
        }

        public void OnSkillCommitted(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState actor,
            SkillDefinition skill,
            BattleEventBatch batch
        )
        {
            runtime.OnStealthSkillCommitted(actor, skill, batch);
        }

        public void OnPositionCommitted(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState unit,
            BattleConcealmentService.PositionObservationRefresh positionRefresh
        )
        {
            runtime.Concealment?.OnPositionChanged(unit, ordinaryFootstep: false, positionRefresh: positionRefresh);
            BattleEquipmentDefenseRules.RefreshAuraImmunities(state, runtime._grid_service);
            runtime._equipmentTemporalRuntime?.Reconcile(state);
            BattleEquipmentHealingRuntime.Reconcile(
                state,
                runtime._equipment_ability_runtime_service
            );
        }

        public void OnRootCompleted(
            BattleRuntimeModule runtime,
            BattleRootDamageCommandState root,
            BattleEventBatch batch
        )
        {
            runtime.CompleteAmbushRoot(root, batch);
            runtime._equipment_ability_runtime_service?.ResolveAttackAttemptRetaliations(
                root,
                batch
            );
            BattleEquipmentCommandSupportRuntime.ResolvePursuitOnRootCompleted(
                runtime._moduleBorrowers.EquipmentAbilityBridge,
                root,
                batch
            );
        }
    }

    private sealed class BattleInsightAndRitualLifecycleHook : IBattleLifecycleHook
    {
        public int Order => 1200;

        public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
        {
            runtime.ReconcileStatusWeaponOverlays();
        }

        public void OnReconcile(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleEventBatch batch
        )
        {
            runtime.GetEquipmentRitualRuntime()?.Refresh(batch ?? runtime.CurrentEquipmentEventBatch);
            runtime.ReconcileStatusWeaponOverlays();
        }

        public void OnBattleEnding(BattleRuntimeModule runtime, BattleState state)
        {
            runtime.SettleEquipmentRitualsForBattleEnd();
        }
    }
}
