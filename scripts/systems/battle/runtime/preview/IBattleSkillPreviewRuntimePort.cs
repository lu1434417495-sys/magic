using System.Collections.Generic;
using Godot;

/// Runtime queries consumed by preview. Execution orchestration is not a preview dependency.
internal interface IBattleSkillPreviewRuntimePort
{
    BattleStateReadView GetStateView();
    CombatEffectDefinition FindRepeatAttackEffect(IEnumerable<CombatEffectDefinition> effects);
    string GetSkillCommandBlockReason(
        BattleUnitReadView unit,
        SkillDefinition skill,
        CombatCastVariantDefinition variant
    );
    string GetTargetSlotCostBlockReason(
        BattleUnitReadView unit,
        SkillDefinition skill,
        int targetSlotCount
    );
    CombatSkillResourceCosts GetEffectiveSkillResourceCosts(
        BattleUnitReadView unit,
        SkillDefinition skill,
        int targetSlotCount = 1,
        BattleState battleStateOverride = null
    );
    BattlePreparedChainDamage BuildPreparedChainPreviewPlan(
        BattleUnitReadView source,
        BattleUnitReadView target,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        bool backlashTriggered
    );

    BattleUnitReadView GetUnitAtCoord(Vector2I coord);

    IBattleSkillBarrierPreviewQuery GetBarrierPreviewQuery();

    IBattleSkillResolutionPreviewQuery GetSkillResolutionQuery();

    CombatEffectDefinition GetChargePathStepAoeEffectDefinition(CombatCastVariantDefinition variant,
        SkillDefinition skill, BattleUnitReadView actor);
    List<Vector2I> BuildChargeStepAoePreviewCoords(BattleUnitReadView actor, SkillDefinition skill,
        Vector2I direction, int distance, CombatEffectDefinition effect, CombatCastVariantDefinition variant);
    AttackPreviewData BuildChargePathStepAttackPreview(BattleUnitReadView actor, SkillDefinition skill,
        CombatCastVariantDefinition variant, BattleGroundSkillValidationResult validation);


    SkillDefinition GetSkillDefinition(StringName skillId);
    BattleEquipmentAuraActivationPreview CaptureEquipmentAuraActivationPreview(BattleUnitState source, BattleCommand command, BattleAvailableSkillEntry entry) => null;
    BattleEquipmentSpellCast CaptureHealingPreviewCast(BattleUnitState source, SkillDefinition skill, BattleCommand command);

    BattleStatusTickAdvancePreview PreviewStatusTickAdvance(
        BattleDamagePreviewWorkingSet workingSet, CombatEffectDefinition effect, BattleStatusTickAdvancePreviewMode rollMode);

    bool TryResolveIncomingAttackSpatialReactionPreview(
        BattleDamagePreviewWorkingSet workingSet,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        DamageResolutionContext context,
        System.Action<string> limitationSink
    );

    BattleSpecialProfileGateResult PreviewSpecialProfileSkill(
        SkillDefinition skillDefinition,
        BattleCommand command,
        BattleUnitReadView activeUnit
    );

    /// 返回 false 表示禁咒结算器尚未接入（原先是 `_meteor_swarm_resolver == null` 分支）。
    bool PopulateMeteorSwarmPreview(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        BattlePreview preview
    );

    BattleSourceRetreatPlan BuildSourceRetreatPlan(
        BattleUnitReadView sourceUnit,
        Vector2I targetCoord,
        Vector2I direction,
        int distance
    );

    BattleRearAttackPlan BuildRearAttackPlan(
        BattleUnitReadView sourceUnit, BattleUnitReadView targetUnit, SkillDefinition skillDefinition);

    BattleApproachAttackPlan BuildApproachAttackPlan(
        BattleUnitReadView sourceUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition
    );

    BattleTargetCollectionResult CollectCombatProfileTargetCoords(
        Vector2I sourceCoord,
        CombatSkillDefinition combatProfile,
        IEnumerable<Vector2I> targetCoords,
        BattleUnitReadView sourceUnit,
        IEnumerable<BattleUnitReadView> targetUnits,
        int skillLevel
    );

    BattleGroundSkillValidationResult ValidateGroundSkillCommandResult(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleCommand command
    );

    IReadOnlyList<Vector2I> BuildGroundEffectCoords(
        SkillDefinition skillDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        Vector2I sourceCoord,
        BattleUnitReadView activeUnit,
        CombatCastVariantDefinition castVariantDefinition
    );

    IReadOnlyList<CombatEffectDefinition> CollectGroundUnitEffectDefinitions(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleUnitReadView activeUnit
    );

    IReadOnlyList<CombatEffectDefinition> CollectGroundTerrainEffectDefinitions(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleUnitReadView activeUnit
    );

    IReadOnlyList<StringName> CollectGroundPreviewUnitIds(
        BattleUnitReadView sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<Vector2I> effectCoords
    );

    BattleSequentialLineHitPreviewPlan BuildSequentialLineHitPlan(StringName sourceId, StringName targetId, SkillDefinition skill);
    BattleLineThroughAttackPreviewPlan BuildLineThroughAttackPlan(StringName sourceId, StringName targetId, SkillDefinition skill);
    BattleDirectionalPiercingPreviewPlan BuildDirectionalPiercingPlan(StringName sourceId, SkillDefinition skill, Vector2I target, int range);
    AttackPreviewData BuildAttackPreview(BattleUnitReadView source, BattleUnitReadView target, SkillDefinition skill,
        StringName rollKind, bool forceHit, IReadOnlyList<CombatEffectDefinition> effects, int flatBonus = 0,
        BattleState detachedState = null, BattleDetachedUnitPreviewScope actorScope = null);
    AttackPreviewData BuildRepeatAttackPreview(BattleUnitReadView source, BattleUnitReadView target, SkillDefinition skill,
        IReadOnlyList<BattleRepeatAttackStageSpec> stages, BattleState detachedState = null, BattleDetachedUnitPreviewScope actorScope = null);
    BattleHuntDesignationPreview BuildHuntDesignationPreview(BattleUnitReadView source, BattleCommand command);
    BattleDetachedPreviewState CreateDetachedAttackPreview(BattleUnitReadView source, BattleUnitReadView target);
    BattleDamagePreviewWorkingSet CreateDetachedDamagePreview(StringName sourceId, StringName targetId);
    BattlePositionSwapPlan BuildPositionSwapPlan(BattleUnitReadView source, BattleUnitReadView target);
    BattleAirbornePullPlan BuildAirbornePullPlan(BattleUnitReadView source, BattleUnitReadView target, CombatEffectDefinition effect, Vector2I destination);
    bool CanObserveTarget(BattleUnitReadView source, BattleUnitReadView target);
    bool CanRevive(BattleUnitReadView target);
    BattleForcedMovePreviewData BuildPullTowardSourcePreview(BattleUnitReadView source, BattleUnitReadView target,
        IReadOnlyList<CombatEffectDefinition> effects, BattleSaveContext saveContext);
    BattleForcedMovePreviewData BuildPullTowardCoordPreview(BattleUnitReadView source, IReadOnlyList<StringName> targets,
        Vector2I center, IReadOnlyList<CombatEffectDefinition> effects, BattleSaveContext saveContext);
    BattleForcedMovePreviewData BuildWindPushPreview(BattleUnitReadView source, CombatEffectDefinition effect,
        IReadOnlyList<StringName> targets, Vector2I direction, StringName skillId, BattleSaveContext saveContext);
    BattleSaveProbabilityResult EstimateSave(BattleUnitReadView source, BattleUnitReadView target,
        CombatEffectDefinition effect, BattleSaveContext context);
    BattleGradedSaveGradeDistribution EstimateGradedSave(BattleUnitReadView source, BattleUnitReadView target,
        CombatEffectDefinition effect, BattleSaveContext context);
    BattleEquipmentDurabilityPreviewData BuildDurabilityPreview(BattleUnitReadView source, BattleUnitReadView target,
        CombatEffectDefinition effect, StringName skillId);

}
