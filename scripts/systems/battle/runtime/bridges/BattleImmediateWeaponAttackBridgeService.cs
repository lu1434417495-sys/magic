using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleImmediateWeaponAttackBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleImmediateWeaponAttackRuntimePort
{
    private BattleRuntimeModule RequireRuntime() =>
        _runtime ?? throw new InvalidOperationException("immediate attack service is not bound");

    BattleState IBattleImmediateWeaponAttackRuntimePort.GetState() => _runtime?.GetState();

    BattleGridService IBattleImmediateWeaponAttackRuntimePort.GetGridService() =>
        _runtime?.GetGridService();

    BattleDamageResolver IBattleImmediateWeaponAttackRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleAttackCheckPolicyService
        IBattleImmediateWeaponAttackRuntimePort.GetAttackCheckPolicyService() =>
        _runtime?.GetAttackCheckPolicyService();

    BattleSkillMasteryService IBattleImmediateWeaponAttackRuntimePort.GetSkillMasteryService() =>
        _runtime?._skill_mastery_service;

    BattleLayeredBarrierService
        IBattleImmediateWeaponAttackRuntimePort.GetLayeredBarrierService() =>
        _runtime?._layered_barrier_service;

    BattleEffectExecutionContextService
        IBattleImmediateWeaponAttackRuntimePort.GetEffectExecutionContext() =>
        _runtime?.EffectExecutionContext;

    StringName IBattleImmediateWeaponAttackRuntimePort.GetBasicAttackSkillId() =>
        _runtime?.GetBasicAttackSkillId() ?? "";

    SkillDefinition IBattleImmediateWeaponAttackRuntimePort.GetSkillDefinitionTyped(
        StringName skillId
    ) => _runtime?.GetSkillDefinitionTyped(skillId);

    IReadOnlyDictionary<StringName, SkillDefinition>
        IBattleImmediateWeaponAttackRuntimePort.GetSkillDefinitionIndexTyped() =>
        _runtime?.GetSkillDefinitionIndexTyped();

    IReadOnlyDictionary<StringName, ItemDefinition>
        IBattleImmediateWeaponAttackRuntimePort.GetItemDefIndexTyped() =>
        _runtime?.GetItemDefIndexTyped();

    void IBattleImmediateWeaponAttackRuntimePort.RequireActiveReactionBatch(
        BattleEventBatch batch
    ) => RequireRuntime().RequireActiveReactionBatch(batch);

    BattleReactionBoundaryScope IBattleImmediateWeaponAttackRuntimePort.BeginReactionBoundary(
        BattleEventBatch batch
    ) => RequireRuntime().BeginReactionBoundary(batch);

    BattleLogicalAttackScope IBattleImmediateWeaponAttackRuntimePort.BeginLogicalAttack(
        BattleAttackDeliveryKind deliveryKind
    ) => RequireRuntime().BeginLogicalAttack(deliveryKind);

    void IBattleImmediateWeaponAttackRuntimePort.AbortActiveReactionBoundary() =>
        _runtime?.AbortActiveReactionBoundary();

    StringName IBattleImmediateWeaponAttackRuntimePort.AllocateContingencySourceEventId(
        StringName eventKind
    ) => RequireRuntime().AllocateContingencySourceEventId(eventKind);

    void IBattleImmediateWeaponAttackRuntimePort.ApplySkillMasteryGrantTyped(
        BattleUnitState unitState,
        BattleSkillMasteryGrant grant,
        BattleEventBatch batch
    ) => _runtime?.ApplySkillMasteryGrantTyped(unitState, grant, batch);
}
