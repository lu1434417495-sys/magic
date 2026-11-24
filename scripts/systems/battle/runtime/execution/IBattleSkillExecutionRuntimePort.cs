using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;

internal interface IBattleSkillExecutionRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleAttackCheckPolicyService GetAttackCheckPolicyService();
    BattleReportFormatter GetReportFormatter();
    BattleLayeredBarrierService GetLayeredBarrierService();
    BattleMovementService GetMovementService();
    BattleSkillResolutionRules GetSkillResolutionRules();
    BattleSkillMasteryService GetSkillMasteryService();
    BattleRuntimeSkillTurnResolver GetSkillTurnResolver();
    BattleCastingTimeService GetCastingTimeService();
    BattleChargeResolver GetChargeResolver();
    BattleRepeatAttackResolver GetRepeatAttackResolver();
    BattleMagicBacklashResolver GetMagicBacklashResolver();
    BattleSpecialProfileGate GetSpecialProfileGate();
    BattleMeteorSwarmResolver GetMeteorSwarmResolver();
    BattleSkillOutcomeCommitter GetSkillOutcomeCommitter();
    BattleRatingSystem GetBattleRatingSystem();
    BattleSpecialSkillResolver GetSpecialSkillResolver();
    BattleEquipmentAbilityRuntimeService GetEquipmentAbilityRuntimeService();
    BattleEquipmentRangedRuntimeService GetEquipmentRangedRuntimeService();
    BattleEquipmentRitualRuntime GetEquipmentRitualRuntime();
    BattleImmediateWeaponAttackService GetImmediateWeaponAttackService();
    BattleAttackActionCoordinator GetAttackActionCoordinator();
    BattleEffectExecutionContextService EffectExecutionContext { get; }
    BattleEffectOrigin CurrentEffectOriginForContingency { get; }

    BattleSkillAvailabilityService CreateSkillAvailabilityService();
    int GetBattleWorldStep();
    SkillDefinition GetSkillDefinitionTyped(StringName skillId);
    IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionIndexTyped();
    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        GetEquipmentAbilityBindingIndexTyped();
    int GetUnitSkillLevel(BattleUnitState unitState, StringName skillId);
    bool HasLootedDefeatedUnit(StringName unitId);

    void AbortActiveReactionBoundary();
    BattleLogicalAttackScope BeginLogicalAttack(BattleAttackDeliveryKind deliveryKind);
    StringName AllocateContingencySourceEventId(StringName prefix);
    void EmitContingencyHpAndStatusHooks(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int previousHp,
        IReadOnlyList<StringName> statusIds,
        StringName sourceEventId
    );
    void EmitContingencySpellAffected(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> affectedUnitIds,
        StringName sourceEventId,
        IReadOnlyList<Vector2I> areaCells = null
    );
    void EmitContingencyPositionChanged(
        BattleUnitState unitState,
        Vector2I previousCoord,
        Vector2I currentCoord,
        StringName sourceEventId
    );

    void FaceCommittedSkill(
        BattleUnitState unit,
        BattleCommand command,
        BattleEventBatch batch,
        SkillDefinition skill = null,
        CombatCastVariantDefinition variant = null
    );
    bool ApplyEquipmentStealthSkill(
        BattleUnitState actor,
        BattleCommand command,
        BattleEventBatch batch
    );
    bool ApplyTemporarySkillPreparation(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        BattleEventBatch batch
    );
    void OnMovementAttackSkillCommitted(BattleUnitState actor, SkillDefinition skill);
    bool CanCompleteMovementFollowupAttack(
        BattleMovementFollowupPlan plan,
        BattleUnitState actor
    );

    void AppendResultReportEntry(BattleEventBatch batch, AttackEffectResolutionResult result);
    void AppendResultSourceStatusEffects(
        BattleEventBatch batch,
        BattleUnitState sourceUnit,
        AttackEffectResolutionResult result
    );
    void AppendReportEntryToBatch(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> reportEntry
    );
    void AppendSpecialProfileGateBlock(
        BattleEventBatch batch,
        BattleSpecialProfileGateResult gateResult
    );
    void AppendChangedCoord(BattleEventBatch batch, Vector2I coord);
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void AppendChangedUnitCoords(BattleEventBatch batch, BattleUnitState unitState);
    void MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    );
    void RecordActionIssued(BattleUnitState unitState, StringName commandType, int apCost = 0);
    void RecordSkillAttempt(BattleUnitState unitState, StringName skillId);
    void RecordEffectMetrics(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int damage,
        int healing,
        int killCount
    );
    void RecordUnitDefeated(BattleUnitState unitState);
    void HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options = default
    );
    void CollectDefeatedUnitLoot(
        BattleUnitState unitState,
        BattleUnitState killerUnit = null,
        BattleEventBatch batch = null
    );
    void ClearDefeatedUnit(BattleUnitState unitState, BattleEventBatch batch = null);

    void ApplyOnKillGainResourcesEffects(
        BattleUnitState sourceUnit,
        BattleUnitState defeatedUnit,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch
    );
    BattleSpecialSkillResult ApplyUnitSkillSpecialEffectsResult(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        BattleForcedMoveContext forcedMoveContext = default,
        bool attackSucceeded = false,
        bool damageSaveFailed = false
    );
    bool IsDoomShiftSkill(StringName skillId);
    bool IsBlackCrownSealSkill(StringName skillId);
    bool IsCrownBreakTargetEligible(BattleUnitState activeUnit, BattleUnitState targetUnit);
    bool IsCrownBreakSkill(StringName skillId);
    bool IsDoomSentenceTargetEligible(BattleUnitState activeUnit, BattleUnitState targetUnit);
    bool IsBlackCrownSealTargetEligible(BattleUnitState activeUnit, BattleUnitState targetUnit);
    bool IsDoomSentenceSkill(StringName skillId);
    void RecordVajraBodyMasteryFromIncomingDamageTyped(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        AttackEffectResolutionResult result,
        BattleEventBatch batch = null
    );
    BattleSpellControlResult ResolveGroundSpellControlAfterCostResult(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        int spentMp,
        BattleEventBatch batch
    );
    BattleSpellControlResult ResolveUnitSpellControlAfterCostResult(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    );
    BattleShieldApplyResult ApplyUnitShieldEffectsResult(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        Dictionary<long, int> shieldRollContext = null
    );
    void GrantSkillMasteryIfNeeded(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    );
    void ApplySkillMasteryGrant(
        BattleUnitState unitState,
        GDictionary grant,
        BattleEventBatch batch
    );
    void ApplySkillMasteryGrantTyped(
        BattleUnitState unitState,
        BattleSkillMasteryGrant grant,
        BattleEventBatch batch
    );
    void ApplySourceBoundWeaponBonusMasteryGrants(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        AttackEffectResolutionResult result,
        BattleEventBatch batch
    );
    void FlushLastStandMasteryRecords(BattleEventBatch batch);

    GVector2IArray SortCoords(GArray targetCoords);
    GVector2IArray SortCoords(GVector2IArray targetCoords);

    string GetSkillCommandBlockReason(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    );
    string GetSkillCommandBlockReason(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    );
    bool ConsumeSkillCosts(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant = null,
        BattleEventBatch batch = null,
        int targetSlotCount = 1
    );
    CombatSkillResourceCosts GetEffectiveSkillResourceCosts(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        int targetSlotCount = 1
    );
    string GetTargetSlotCostBlockReason(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        int targetSlotCount
    );
    int GetEffectiveSkillRange(BattleUnitState activeUnit, SkillDefinition skillDefinition);

    bool ApplyGroundPrecastSpecialEffectsTyped(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        BattleEventBatch batch
    );
    IReadOnlyList<Vector2I> BuildGroundEffectCoordsTyped(
        SkillDefinition skillDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        Vector2I sourceCoord = default,
        BattleUnitState activeUnit = null,
        CombatCastVariantDefinition castVariantDefinition = null
    );
    IReadOnlyList<Vector2I> BuildGroundEffectCoordsTyped(
        SkillDefinition skillDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        Vector2I sourceCoord,
        BattleUnitReadView activeUnit,
        CombatCastVariantDefinition castVariantDefinition = null
    );
    IReadOnlyList<CombatEffectDefinition> CollectGroundUnitEffectDefinitionsTyped(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleUnitState activeUnit = null
    );
    IReadOnlyList<CombatEffectDefinition> CollectGroundUnitEffectDefinitionsTyped(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleUnitReadView activeUnit
    );
    IReadOnlyList<CombatEffectDefinition> CollectGroundTerrainEffectDefinitionsTyped(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleUnitState activeUnit = null
    );
    IReadOnlyList<CombatEffectDefinition> CollectGroundTerrainEffectDefinitionsTyped(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleUnitReadView activeUnit
    );
    IReadOnlyList<StringName> CollectGroundPreviewUnitIdsTyped(
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<Vector2I> effectCoords
    );
    IReadOnlyList<StringName> CollectGroundPreviewUnitIdsTyped(
        BattleUnitReadView sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<Vector2I> effectCoords
    );
    BattleGroundUnitEffectsResult ApplyGroundUnitEffectsResultTyped(
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<Vector2I> effectCoords,
        BattleEventBatch batch,
        IReadOnlyList<Vector2I> targetCoords = null,
        IReadOnlyList<Vector2I> contingencyEffectCoords = null,
        IBattleGroundImpactPresentationSink presentationSink = null
    );
    BattleGroundTerrainEffectsResult ApplyGroundTerrainEffectsResultTyped(
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<Vector2I> effectCoords,
        BattleEventBatch batch
    );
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
    string GetGroundSpecialEffectValidationMessageTyped(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords
    );
    string GetGroundSpecialEffectValidationMessageTyped(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords
    );
}
