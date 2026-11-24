using Godot;

internal interface IBattleMeteorSwarmRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleTerrainEffectSystem GetTerrainEffectSystem();
    BattleSkillResolutionRules GetSkillResolutionRules();
    IBattleSpecialProfileView GetSpecialProfileView();
    SkillDefinition GetSkillDefinitionTyped(StringName skillId);
    BattleGroundSkillValidationResult ValidateGroundSkillCommandResultTyped(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleCommand command
    );
    BattleGroundSkillValidationResult ValidateGroundSkillCommandResultTyped(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleCommand command
    );
    StringName BuildTerrainEffectInstanceId(StringName terrainEffectId);
}
