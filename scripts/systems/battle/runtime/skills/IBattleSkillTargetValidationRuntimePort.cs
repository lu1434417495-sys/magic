using Godot;

internal interface IBattleSkillTargetValidationRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleSkillResolutionRules GetSkillResolutionRules();
    BattleTargetCollectionService GetTargetCollectionService();
    BattleMovementService GetMovementService();
    BattleRuntimeSkillTurnResolver GetSkillTurnResolver();
    BattleLayeredBarrierService GetLayeredBarrierService();
    int GetEffectiveSkillRange(BattleUnitState activeUnit, SkillDefinition skillDefinition);
    int GetEffectiveSkillRange(BattleUnitReadView activeUnit, SkillDefinition skillDefinition);
    bool IsBlackCrownSealSkill(StringName skillId);
    bool IsBlackCrownSealTargetEligible(BattleUnitState activeUnit, BattleUnitState targetUnit);
    bool IsDoomShiftSkill(StringName skillId);
    bool IsCrownBreakSkill(StringName skillId);
    bool IsCrownBreakTargetEligible(BattleUnitState activeUnit, BattleUnitState targetUnit);
    bool IsDoomSentenceSkill(StringName skillId);
    bool IsDoomSentenceTargetEligible(BattleUnitState activeUnit, BattleUnitState targetUnit);
}
