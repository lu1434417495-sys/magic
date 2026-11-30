using System.Collections.Generic;
using Godot;

internal interface IBattleEquipmentAbilityRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleAttackCheckPolicyService GetAttackCheckPolicyService();
    BattleLayeredBarrierService GetLayeredBarrierService();
    BattleTerrainEffectSystem GetTerrainEffectSystem();
    BattleDelayedAreaEffectSystem GetDelayedAreaEffectSystem();
    BattleUnitFactory GetUnitFactory();
    BattleTargetCollectionService GetTargetCollectionService();
    BattleReportFormatter GetReportFormatter();
    BattleSkillResolutionRules GetSkillResolutionRules();
    BattleAttackActionCoordinator GetAttackActionCoordinator();
    BattleEffectExecutionContextService EffectExecutionContext { get; }
    BattleImmediateWeaponAttackService GetImmediateWeaponAttackService();
    BattleEquipmentRitualRuntime GetEquipmentRitualRuntime();
    BattleEventBatch CurrentEquipmentEventBatch { get; }
    StringName GetBasicAttackSkillId();
    int GetBattleWorldStep();
    SkillDefinition GetSkillDefinitionTyped(StringName skillId);
    IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefIndexTyped();
    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        GetEquipmentAbilityBindingIndexTyped();
    BattleEquipmentAbilityRuntimeService.ActiveBindingIndex GetActiveEquipmentBindingIndexTyped();
    void AppendDamageResultLogLines(
        BattleEventBatch batch,
        string subjectLabel,
        string targetDisplayName,
        AttackEffectResolutionResult result
    );
    void BindGrantedEquipmentStatusLifetimes(
        BattleEquipmentAbilityGrantedSkillUsedContext context
    );
    void HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options = default
    );
    int IncrementTerrainEffectNonce();
    void MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    );
    void OnEquipmentTemporalGrantedSkill(BattleEquipmentAbilityGrantedSkillUsedContext context);
    void RemoveSummonedUnitFromBattle(
        BattleUnitState unitState,
        BattleEventBatch batch,
        string logLine = ""
    );
}
