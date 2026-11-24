using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleMovementBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleMovementRuntimePort
{
    void IBattleMovementRuntimePort.AssertRuntimeAvailable()
    {
        if (_runtime == null)
            throw new InvalidOperationException("Battle movement runtime port is not bound.");
        _runtime.AssertRuntimeAvailable();
    }

    BattleState IBattleMovementRuntimePort.GetState() => _runtime?._state;

    BattleGridService IBattleMovementRuntimePort.GetGridService() => _runtime?._grid_service;

    BattleTerrainEffectSystem IBattleMovementRuntimePort.GetTerrainEffectSystem() =>
        _runtime?._terrain_effect_system;

    BattleLayeredBarrierService IBattleMovementRuntimePort.GetLayeredBarrierService() =>
        _runtime?._layered_barrier_service;

    BattleConcealmentService IBattleMovementRuntimePort.GetConcealmentService() =>
        _runtime?.Concealment;

    BattleEffectExecutionContextService IBattleMovementRuntimePort.GetEffectExecutionContext() =>
        _runtime?.EffectExecutionContext;

    BattleImmediateWeaponAttackService IBattleMovementRuntimePort.GetImmediateWeaponAttackService() =>
        _runtime?.GetImmediateWeaponAttackService();

    BattleMovementService IBattleMovementRuntimePort.GetMovementService() =>
        _runtime?._movement_service;

    BattleSpecialSkillResolver IBattleMovementRuntimePort.GetSpecialSkillResolver() =>
        _runtime?._special_skill_resolver;

    BattleRuntimeSkillTurnResolver IBattleMovementRuntimePort.GetSkillTurnResolver() =>
        _runtime?._skill_turn_resolver;

    StringName IBattleMovementRuntimePort.GetBasicAttackSkillId() =>
        _runtime?.GetBasicAttackSkillId() ?? "";

    SkillDefinition IBattleMovementRuntimePort.GetSkillDefinitionTyped(StringName skillId) =>
        _runtime?.GetSkillDefinitionTyped(skillId);

    void IBattleMovementRuntimePort.RecordActionIssued(
        BattleUnitState unitState,
        StringName commandType,
        int apCost
    ) => _runtime?._record_action_issued(unitState, commandType, apCost);

    bool IBattleMovementRuntimePort.IsMovementBlocked(BattleUnitState unitState) =>
        _runtime != null && _runtime._is_movement_blocked(unitState);

    bool IBattleMovementRuntimePort.HasStatus(BattleUnitState unitState, StringName statusId) =>
        _runtime != null && _runtime._has_status(unitState, statusId);

    bool IBattleMovementRuntimePort.HasCounterattackLockStatus(BattleUnitState unitState) =>
        _runtime != null && _runtime._has_counterattack_lock_status(unitState);

    StringName IBattleMovementRuntimePort.AllocateContingencySourceEventId(StringName eventKind) =>
        _runtime?.AllocateContingencySourceEventId(eventKind) ?? "";

    void IBattleMovementRuntimePort.EmitContingencyPositionChanged(
        BattleUnitState unitState,
        Vector2I fromAnchor,
        Vector2I toAnchor,
        StringName sourceEventId
    ) => _runtime?.EmitContingencyPositionChanged(unitState, fromAnchor, toAnchor, sourceEventId);

    void IBattleMovementRuntimePort.ResolveEquipmentUnitEnterRadius(
        BattleUnitState enteredUnit,
        Vector2I previousAnchor,
        BattleEventBatch batch
    ) => _runtime?._equipment_ability_runtime_service?.ResolveUnitEnterRadius(
        enteredUnit,
        previousAnchor,
        batch
    );

    void IBattleMovementRuntimePort.ApplyEquipmentMovementTrails(
        BattleUnitState sourceUnit,
        IReadOnlyList<Vector2I> executedPath,
        StringName skillId,
        BattleEventBatch batch
    ) => _runtime?._equipment_ability_runtime_service?.ApplyMovementTrails(
        sourceUnit,
        executedPath,
        skillId,
        batch
    );

    IReadOnlySet<string> IBattleMovementRuntimePort.CaptureEquipmentMoveSources(
        BattleUnitState unitState
    ) => _runtime?.CaptureEquipmentMoveSources(unitState);

    void IBattleMovementRuntimePort.OnEquipmentOrdinaryMoveEnded(
        BattleUnitState unitState,
        Vector2I fromAnchor,
        Vector2I toAnchor,
        bool equipmentMoveUnlocked,
        IReadOnlySet<string> capturedSources
    ) =>
        _runtime?.OnEquipmentOrdinaryMoveEnded(
            unitState,
            fromAnchor,
            toAnchor,
            equipmentMoveUnlocked,
            capturedSources
        );

    void IBattleMovementRuntimePort.DrainBeforeMovementContinues(BattleEventBatch batch) =>
        _runtime?.DrainBeforeMovementContinues(batch);
}
