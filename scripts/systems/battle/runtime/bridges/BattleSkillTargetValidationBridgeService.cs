using Godot;

internal sealed class BattleSkillTargetValidationBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleSkillTargetValidationRuntimePort
{
    BattleState IBattleSkillTargetValidationRuntimePort.GetState() => _runtime?._state;

    BattleGridService IBattleSkillTargetValidationRuntimePort.GetGridService() =>
        _runtime?.GetGridService();

    BattleDamageResolver IBattleSkillTargetValidationRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleSkillResolutionRules IBattleSkillTargetValidationRuntimePort.GetSkillResolutionRules() =>
        _runtime?._skill_resolution_rules;

    BattleTargetCollectionService
        IBattleSkillTargetValidationRuntimePort.GetTargetCollectionService() =>
        _runtime?._target_collection_service;

    BattleMovementService IBattleSkillTargetValidationRuntimePort.GetMovementService() =>
        _runtime?._movement_service;

    BattleRuntimeSkillTurnResolver IBattleSkillTargetValidationRuntimePort.GetSkillTurnResolver() =>
        _runtime?._skill_turn_resolver;

    BattleLayeredBarrierService IBattleSkillTargetValidationRuntimePort.GetLayeredBarrierService() =>
        _runtime?._layered_barrier_service;

    int IBattleSkillTargetValidationRuntimePort.GetEffectiveSkillRange(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    ) => _runtime?._get_effective_skill_range(activeUnit, skillDefinition) ?? 0;

    int IBattleSkillTargetValidationRuntimePort.GetEffectiveSkillRange(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition
    ) => _runtime?._get_effective_skill_range(activeUnit, skillDefinition) ?? 0;

    bool IBattleSkillTargetValidationRuntimePort.IsBlackCrownSealSkill(StringName skillId) =>
        _runtime?._is_black_crown_seal_skill(skillId) == true;

    bool IBattleSkillTargetValidationRuntimePort.IsBlackCrownSealTargetEligible(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    ) => _runtime?._is_black_crown_seal_target_eligible(activeUnit, targetUnit) == true;

    bool IBattleSkillTargetValidationRuntimePort.IsDoomShiftSkill(StringName skillId) =>
        _runtime?._is_doom_shift_skill(skillId) == true;

    bool IBattleSkillTargetValidationRuntimePort.IsCrownBreakSkill(StringName skillId) =>
        _runtime?._is_crown_break_skill(skillId) == true;

    bool IBattleSkillTargetValidationRuntimePort.IsCrownBreakTargetEligible(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    ) => _runtime?._is_crown_break_target_eligible(activeUnit, targetUnit) == true;

    bool IBattleSkillTargetValidationRuntimePort.IsDoomSentenceSkill(StringName skillId) =>
        _runtime?._is_doom_sentence_skill(skillId) == true;

    bool IBattleSkillTargetValidationRuntimePort.IsDoomSentenceTargetEligible(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    ) => _runtime?._is_doom_sentence_target_eligible(activeUnit, targetUnit) == true;
}
