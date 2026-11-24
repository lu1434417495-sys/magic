using Godot;

internal sealed class BattleMeteorSwarmBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleMeteorSwarmRuntimePort
{
    BattleState IBattleMeteorSwarmRuntimePort.GetState() => _runtime?._state;

    BattleGridService IBattleMeteorSwarmRuntimePort.GetGridService() => _runtime?.GetGridService();

    BattleDamageResolver IBattleMeteorSwarmRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleTerrainEffectSystem IBattleMeteorSwarmRuntimePort.GetTerrainEffectSystem() =>
        _runtime?._terrain_effect_system;

    BattleSkillResolutionRules IBattleMeteorSwarmRuntimePort.GetSkillResolutionRules() =>
        _runtime?._skill_resolution_rules;

    IBattleSpecialProfileView IBattleMeteorSwarmRuntimePort.GetSpecialProfileView() =>
        _runtime?.GetSpecialProfileView();

    SkillDefinition IBattleMeteorSwarmRuntimePort.GetSkillDefinitionTyped(StringName skillId) =>
        _runtime?.GetSkillDefinitionTyped(skillId);

    BattleGroundSkillValidationResult
        IBattleMeteorSwarmRuntimePort.ValidateGroundSkillCommandResultTyped(
            BattleUnitState activeUnit,
            SkillDefinition skillDefinition,
            CombatCastVariantDefinition castVariantDefinition,
            BattleCommand command
        ) =>
        _runtime?.ValidateGroundSkillCommandResultTyped(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            command
        ) ?? BattleGroundSkillValidationResult.Denied("技能或目标无效。");

    BattleGroundSkillValidationResult
        IBattleMeteorSwarmRuntimePort.ValidateGroundSkillCommandResultTyped(
            BattleUnitReadView activeUnit,
            SkillDefinition skillDefinition,
            CombatCastVariantDefinition castVariantDefinition,
            BattleCommand command
        ) =>
        _runtime?.ValidateGroundSkillCommandResultTyped(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            command
        ) ?? BattleGroundSkillValidationResult.Denied("技能或目标无效。");

    StringName IBattleMeteorSwarmRuntimePort.BuildTerrainEffectInstanceId(
        StringName terrainEffectId
    ) => _runtime?._build_terrain_effect_instance_id(terrainEffectId) ?? "";
}
