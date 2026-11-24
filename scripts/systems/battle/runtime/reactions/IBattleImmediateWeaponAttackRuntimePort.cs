using System;
using System.Collections.Generic;
using Godot;

internal interface IBattleImmediateWeaponAttackRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleAttackCheckPolicyService GetAttackCheckPolicyService();
    BattleSkillMasteryService GetSkillMasteryService();
    BattleLayeredBarrierService GetLayeredBarrierService();
    BattleEffectExecutionContextService GetEffectExecutionContext();
    StringName GetBasicAttackSkillId();
    SkillDefinition GetSkillDefinitionTyped(StringName skillId);
    IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionIndexTyped();
    IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefIndexTyped();
    void RequireActiveReactionBatch(BattleEventBatch batch);
    BattleReactionBoundaryScope BeginReactionBoundary(BattleEventBatch batch);
    BattleLogicalAttackScope BeginLogicalAttack(BattleAttackDeliveryKind deliveryKind);
    void AbortActiveReactionBoundary();
    StringName AllocateContingencySourceEventId(StringName eventKind);
    void ApplySkillMasteryGrantTyped(
        BattleUnitState unitState,
        BattleSkillMasteryGrant grant,
        BattleEventBatch batch
    );
}
