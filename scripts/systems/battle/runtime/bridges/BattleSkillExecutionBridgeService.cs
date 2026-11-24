using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;

internal sealed class BattleSkillExecutionBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleSkillExecutionRuntimePort
{
    BattleState IBattleSkillExecutionRuntimePort.GetState() => _runtime?._state;

    BattleGridService IBattleSkillExecutionRuntimePort.GetGridService() =>
        _runtime?.GetGridService();

    BattleDamageResolver IBattleSkillExecutionRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleAttackCheckPolicyService IBattleSkillExecutionRuntimePort.GetAttackCheckPolicyService() =>
        _runtime?.GetAttackCheckPolicyService();

    BattleReportFormatter IBattleSkillExecutionRuntimePort.GetReportFormatter() =>
        _runtime?._report_formatter;

    BattleLayeredBarrierService IBattleSkillExecutionRuntimePort.GetLayeredBarrierService() =>
        _runtime?._layered_barrier_service;

    BattleMovementService IBattleSkillExecutionRuntimePort.GetMovementService() =>
        _runtime?._movement_service;

    BattleSkillResolutionRules IBattleSkillExecutionRuntimePort.GetSkillResolutionRules() =>
        _runtime?._skill_resolution_rules;

    BattleSkillMasteryService IBattleSkillExecutionRuntimePort.GetSkillMasteryService() =>
        _runtime?._skill_mastery_service;

    BattleRuntimeSkillTurnResolver IBattleSkillExecutionRuntimePort.GetSkillTurnResolver() =>
        _runtime?._skill_turn_resolver;

    BattleCastingTimeService IBattleSkillExecutionRuntimePort.GetCastingTimeService() =>
        _runtime?._casting_time_service;

    BattleChargeResolver IBattleSkillExecutionRuntimePort.GetChargeResolver() =>
        _runtime?._charge_resolver;

    BattleRepeatAttackResolver IBattleSkillExecutionRuntimePort.GetRepeatAttackResolver() =>
        _runtime?._repeat_attack_resolver;

    BattleMagicBacklashResolver IBattleSkillExecutionRuntimePort.GetMagicBacklashResolver() =>
        _runtime?._magic_backlash_resolver;

    BattleSpecialProfileGate IBattleSkillExecutionRuntimePort.GetSpecialProfileGate() =>
        _runtime?._special_profile_gate;

    BattleMeteorSwarmResolver IBattleSkillExecutionRuntimePort.GetMeteorSwarmResolver() =>
        _runtime?._meteor_swarm_resolver;

    BattleSkillOutcomeCommitter IBattleSkillExecutionRuntimePort.GetSkillOutcomeCommitter() =>
        _runtime?._skill_outcome_committer;

    BattleRatingSystem IBattleSkillExecutionRuntimePort.GetBattleRatingSystem() =>
        _runtime?._battle_rating_system;

    BattleSpecialSkillResolver IBattleSkillExecutionRuntimePort.GetSpecialSkillResolver() =>
        _runtime?._special_skill_resolver;

    BattleEquipmentAbilityRuntimeService
        IBattleSkillExecutionRuntimePort.GetEquipmentAbilityRuntimeService() =>
        _runtime?._equipment_ability_runtime_service;

    BattleEquipmentRangedRuntimeService
        IBattleSkillExecutionRuntimePort.GetEquipmentRangedRuntimeService() =>
        _runtime?._equipmentRangedRuntimeService;

    BattleEquipmentRitualRuntime IBattleSkillExecutionRuntimePort.GetEquipmentRitualRuntime() =>
        _runtime?.GetEquipmentRitualRuntime();

    BattleImmediateWeaponAttackService
        IBattleSkillExecutionRuntimePort.GetImmediateWeaponAttackService() =>
        _runtime?.GetImmediateWeaponAttackService();

    BattleAttackActionCoordinator IBattleSkillExecutionRuntimePort.GetAttackActionCoordinator() =>
        _runtime?._attackActionCoordinator;

    BattleEffectExecutionContextService
        IBattleSkillExecutionRuntimePort.EffectExecutionContext =>
        _runtime?.EffectExecutionContext;

    BattleEffectOrigin IBattleSkillExecutionRuntimePort.CurrentEffectOriginForContingency =>
        _runtime?.CurrentEffectOriginForContingency;

    BattleSkillAvailabilityService
        IBattleSkillExecutionRuntimePort.CreateSkillAvailabilityService() =>
        new(
            _runtime?._skillCatalog,
            _runtime?._skillDefinitionIndex,
            _runtime?._equipmentAbilityBindingIndex,
            _runtime?._itemDefIndex
        );

    int IBattleSkillExecutionRuntimePort.GetBattleWorldStep() =>
        _runtime?.GetBattleWorldStep() ?? 0;

    SkillDefinition IBattleSkillExecutionRuntimePort.GetSkillDefinitionTyped(StringName skillId) =>
        _runtime?.GetSkillDefinitionTyped(skillId);

    IReadOnlyDictionary<StringName, SkillDefinition>
        IBattleSkillExecutionRuntimePort.GetSkillDefinitionIndexTyped() =>
        _runtime?.GetSkillDefinitionIndexTyped();

    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        IBattleSkillExecutionRuntimePort.GetEquipmentAbilityBindingIndexTyped() =>
        _runtime?.GetEquipmentAbilityBindingIndexTyped();

    int IBattleSkillExecutionRuntimePort.GetUnitSkillLevel(
        BattleUnitState unitState,
        StringName skillId
    ) => _runtime?._get_unit_skill_level(unitState, skillId) ?? 0;

    bool IBattleSkillExecutionRuntimePort.HasLootedDefeatedUnit(StringName unitId) =>
        _runtime?._looted_defeated_unit_ids.Contains(unitId) == true;

    void IBattleSkillExecutionRuntimePort.AbortActiveReactionBoundary() =>
        _runtime?.AbortActiveReactionBoundary();

    BattleLogicalAttackScope IBattleSkillExecutionRuntimePort.BeginLogicalAttack(
        BattleAttackDeliveryKind deliveryKind
    )
    {
        BattleRuntimeModule runtime = _runtime
            ?? throw new InvalidOperationException("battle runtime is not bound");
        return runtime.BeginLogicalAttack(deliveryKind);
    }

    StringName IBattleSkillExecutionRuntimePort.AllocateContingencySourceEventId(
        StringName prefix
    ) => _runtime?.AllocateContingencySourceEventId(prefix) ?? "";

    void IBattleSkillExecutionRuntimePort.EmitContingencyHpAndStatusHooks(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int previousHp,
        IReadOnlyList<StringName> statusIds,
        StringName sourceEventId
    ) =>
        _runtime?.EmitContingencyHpAndStatusHooks(
            sourceUnit,
            targetUnit,
            previousHp,
            statusIds,
            sourceEventId
        );

    void IBattleSkillExecutionRuntimePort.EmitContingencySpellAffected(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> affectedUnitIds,
        StringName sourceEventId,
        IReadOnlyList<Vector2I> areaCells
    ) =>
        _runtime?.EmitContingencySpellAffected(
            sourceUnit,
            targetUnit,
            affectedUnitIds,
            sourceEventId,
            areaCells
        );

    void IBattleSkillExecutionRuntimePort.EmitContingencyPositionChanged(
        BattleUnitState unitState,
        Vector2I previousCoord,
        Vector2I currentCoord,
        StringName sourceEventId
    ) =>
        _runtime?.EmitContingencyPositionChanged(
            unitState,
            previousCoord,
            currentCoord,
            sourceEventId
        );

    void IBattleSkillExecutionRuntimePort.FaceCommittedSkill(
        BattleUnitState unit,
        BattleCommand command,
        BattleEventBatch batch,
        SkillDefinition skill,
        CombatCastVariantDefinition variant
    ) => _runtime?.FaceCommittedSkill(unit, command, batch, skill, variant);

    bool IBattleSkillExecutionRuntimePort.ApplyEquipmentStealthSkill(
        BattleUnitState actor,
        BattleCommand command,
        BattleEventBatch batch
    ) => _runtime?.ApplyEquipmentStealthSkill(actor, command, batch) == true;

    bool IBattleSkillExecutionRuntimePort.ApplyTemporarySkillPreparation(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        BattleEventBatch batch
    ) => _runtime?.ApplyTemporarySkillPreparation(unit, entry, batch) == true;

    void IBattleSkillExecutionRuntimePort.OnMovementAttackSkillCommitted(
        BattleUnitState actor,
        SkillDefinition skill
    ) => _runtime?.OnMovementAttackSkillCommitted(actor, skill);

    bool IBattleSkillExecutionRuntimePort.CanCompleteMovementFollowupAttack(
        BattleMovementFollowupPlan plan,
        BattleUnitState actor
    ) => _runtime?.CanCompleteMovementFollowupAttack(plan, actor) == true;

    void IBattleSkillExecutionRuntimePort.AppendResultReportEntry(
        BattleEventBatch batch,
        AttackEffectResolutionResult result
    ) => _runtime?.AppendResultReportEntry(batch, result);

    void IBattleSkillExecutionRuntimePort.AppendResultSourceStatusEffects(
        BattleEventBatch batch,
        BattleUnitState sourceUnit,
        AttackEffectResolutionResult result
    ) => _runtime?.AppendResultSourceStatusEffects(batch, sourceUnit, result);

    void IBattleSkillExecutionRuntimePort.AppendReportEntryToBatch(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> reportEntry
    ) => _runtime?._append_report_entry_to_batch(batch, reportEntry);

    void IBattleSkillExecutionRuntimePort.AppendSpecialProfileGateBlock(
        BattleEventBatch batch,
        BattleSpecialProfileGateResult gateResult
    ) => _runtime?._append_special_profile_gate_block(batch, gateResult);

    void IBattleSkillExecutionRuntimePort.AppendChangedCoord(
        BattleEventBatch batch,
        Vector2I coord
    ) => _runtime?._append_changed_coord(batch, coord);

    void IBattleSkillExecutionRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?._append_changed_unit_id(batch, unitId);

    void IBattleSkillExecutionRuntimePort.AppendChangedUnitCoords(
        BattleEventBatch batch,
        BattleUnitState unitState
    ) => _runtime?._append_changed_unit_coords(batch, unitState);

    void IBattleSkillExecutionRuntimePort.MarkAppliedStatusesForTurnTiming(
        BattleUnitState targetUnit,
        IReadOnlyList<StringName> statusEffectIds
    ) => _runtime?.MarkAppliedStatusesForTurnTiming(targetUnit, statusEffectIds);

    void IBattleSkillExecutionRuntimePort.RecordActionIssued(
        BattleUnitState unitState,
        StringName commandType,
        int apCost
    ) => _runtime?._record_action_issued(unitState, commandType, apCost);

    void IBattleSkillExecutionRuntimePort.RecordSkillAttempt(
        BattleUnitState unitState,
        StringName skillId
    ) => _runtime?._record_skill_attempt(unitState, skillId);

    void IBattleSkillExecutionRuntimePort.RecordEffectMetrics(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        int damage,
        int healing,
        int killCount
    ) => _runtime?._record_effect_metrics(sourceUnit, targetUnit, damage, healing, killCount);

    void IBattleSkillExecutionRuntimePort.RecordUnitDefeated(BattleUnitState unitState) =>
        _runtime?._record_unit_defeated(unitState);

    void IBattleSkillExecutionRuntimePort.HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options
    ) =>
        _runtime?.HandleUnitDefeatedByRuntimeEffect(
            unitState,
            killerUnit,
            batch,
            defeatLogMessage,
            options
        );

    void IBattleSkillExecutionRuntimePort.CollectDefeatedUnitLoot(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch
    ) => _runtime?._collect_defeated_unit_loot(unitState, killerUnit, batch);

    void IBattleSkillExecutionRuntimePort.ClearDefeatedUnit(
        BattleUnitState unitState,
        BattleEventBatch batch
    ) => _runtime?._clear_defeated_unit(unitState, batch);

    void IBattleSkillExecutionRuntimePort.ApplyOnKillGainResourcesEffects(
        BattleUnitState sourceUnit,
        BattleUnitState defeatedUnit,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch
    ) =>
        _runtime?._apply_on_kill_gain_resources_effects(
            sourceUnit,
            defeatedUnit,
            skillDefinition,
            effectDefinitions,
            batch
        );

    BattleSpecialSkillResult IBattleSkillExecutionRuntimePort.ApplyUnitSkillSpecialEffectsResult(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleEventBatch batch,
        BattleForcedMoveContext forcedMoveContext,
        bool attackSucceeded,
        bool damageSaveFailed
    ) =>
        _runtime?.ApplyUnitSkillSpecialEffectsResult(
            activeUnit,
            targetUnit,
            skillDefinition,
            castVariant,
            effectDefinitions,
            batch,
            forcedMoveContext,
            attackSucceeded,
            damageSaveFailed
        ) ?? BattleSpecialSkillResult.Empty();

    bool IBattleSkillExecutionRuntimePort.IsDoomShiftSkill(StringName skillId) =>
        _runtime?._is_doom_shift_skill(skillId) == true;

    bool IBattleSkillExecutionRuntimePort.IsBlackCrownSealSkill(StringName skillId) =>
        _runtime?._is_black_crown_seal_skill(skillId) == true;

    bool IBattleSkillExecutionRuntimePort.IsCrownBreakTargetEligible(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    ) => _runtime?._is_crown_break_target_eligible(activeUnit, targetUnit) == true;

    bool IBattleSkillExecutionRuntimePort.IsCrownBreakSkill(StringName skillId) =>
        _runtime?._is_crown_break_skill(skillId) == true;

    bool IBattleSkillExecutionRuntimePort.IsDoomSentenceTargetEligible(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    ) => _runtime?._is_doom_sentence_target_eligible(activeUnit, targetUnit) == true;

    bool IBattleSkillExecutionRuntimePort.IsBlackCrownSealTargetEligible(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    ) => _runtime?._is_black_crown_seal_target_eligible(activeUnit, targetUnit) == true;

    bool IBattleSkillExecutionRuntimePort.IsDoomSentenceSkill(StringName skillId) =>
        _runtime?._is_doom_sentence_skill(skillId) == true;

    void IBattleSkillExecutionRuntimePort.RecordVajraBodyMasteryFromIncomingDamageTyped(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        AttackEffectResolutionResult result,
        BattleEventBatch batch
    ) =>
        _runtime?.RecordVajraBodyMasteryFromIncomingDamageTyped(
            sourceUnit,
            targetUnit,
            skillDefinition,
            result,
            batch
        );

    BattleSpellControlResult
        IBattleSkillExecutionRuntimePort.ResolveGroundSpellControlAfterCostResult(
            BattleUnitState activeUnit,
            SkillDefinition skillDefinition,
            int spentMp,
            BattleEventBatch batch
        ) =>
        _runtime?._resolve_ground_spell_control_after_cost_result(
            activeUnit,
            skillDefinition,
            spentMp,
            batch
        ) ?? BattleSpellControlResult.None();

    BattleSpellControlResult
        IBattleSkillExecutionRuntimePort.ResolveUnitSpellControlAfterCostResult(
            BattleUnitState activeUnit,
            SkillDefinition skillDefinition,
            BattleEventBatch batch
        ) =>
        _runtime?._resolve_unit_spell_control_after_cost_result(
            activeUnit,
            skillDefinition,
            batch
        ) ?? BattleSpellControlResult.None();

    BattleShieldApplyResult IBattleSkillExecutionRuntimePort.ApplyUnitShieldEffectsResult(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        Dictionary<long, int> shieldRollContext
    ) =>
        _runtime?.ApplyUnitShieldEffectsResult(
            sourceUnit,
            targetUnit,
            skillDefinition,
            effectDefinitions,
            shieldRollContext
        ) ?? new BattleShieldApplyResult(false, 0, 0, -1, new StringName(""));

    void IBattleSkillExecutionRuntimePort.GrantSkillMasteryIfNeeded(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        BattleEventBatch batch
    ) => _runtime?._grant_skill_mastery_if_needed(activeUnit, skillDefinition, batch);

    void IBattleSkillExecutionRuntimePort.ApplySkillMasteryGrant(
        BattleUnitState unitState,
        GDictionary grant,
        BattleEventBatch batch
    ) => _runtime?._apply_skill_mastery_grant(unitState, grant, batch);

    void IBattleSkillExecutionRuntimePort.ApplySkillMasteryGrantTyped(
        BattleUnitState unitState,
        BattleSkillMasteryGrant grant,
        BattleEventBatch batch
    ) => _runtime?.ApplySkillMasteryGrantTyped(unitState, grant, batch);

    void IBattleSkillExecutionRuntimePort.ApplySourceBoundWeaponBonusMasteryGrants(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        AttackEffectResolutionResult result,
        BattleEventBatch batch
    ) =>
        _runtime?._apply_source_bound_weapon_bonus_mastery_grants(
            sourceUnit,
            targetUnit,
            result,
            batch
        );

    void IBattleSkillExecutionRuntimePort.FlushLastStandMasteryRecords(BattleEventBatch batch) =>
        _runtime?._flush_last_stand_mastery_records(batch);

    GVector2IArray IBattleSkillExecutionRuntimePort.SortCoords(GArray targetCoords) =>
        _runtime?._sort_coords(targetCoords) ?? new GVector2IArray();

    GVector2IArray IBattleSkillExecutionRuntimePort.SortCoords(GVector2IArray targetCoords) =>
        _runtime?._sort_coords(targetCoords) ?? new GVector2IArray();

    string IBattleSkillExecutionRuntimePort.GetSkillCommandBlockReason(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    ) => _runtime?._get_skill_command_block_reason(activeUnit, skillDefinition, castVariant) ?? "";

    string IBattleSkillExecutionRuntimePort.GetSkillCommandBlockReason(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    ) => _runtime?._get_skill_command_block_reason(activeUnit, skillDefinition, castVariant) ?? "";

    bool IBattleSkillExecutionRuntimePort.ConsumeSkillCosts(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        BattleEventBatch batch,
        int targetSlotCount
    ) =>
        _runtime?._consume_skill_costs(
            activeUnit,
            skillDefinition,
            castVariant,
            batch,
            targetSlotCount
        ) == true;

    CombatSkillResourceCosts IBattleSkillExecutionRuntimePort.GetEffectiveSkillResourceCosts(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        int targetSlotCount
    ) =>
        _runtime?._get_effective_skill_resource_costs(
            activeUnit,
            skillDefinition,
            targetSlotCount
        ) ?? CombatSkillResourceCosts.Zero;

    string IBattleSkillExecutionRuntimePort.GetTargetSlotCostBlockReason(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        int targetSlotCount
    ) =>
        _runtime?._get_target_slot_cost_block_reason(
            activeUnit,
            skillDefinition,
            targetSlotCount
        ) ?? "";

    int IBattleSkillExecutionRuntimePort.GetEffectiveSkillRange(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    ) => _runtime?._get_effective_skill_range(activeUnit, skillDefinition) ?? 0;

    bool IBattleSkillExecutionRuntimePort.ApplyGroundPrecastSpecialEffectsTyped(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        BattleEventBatch batch
    ) =>
        _runtime?.ApplyGroundPrecastSpecialEffectsTyped(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            targetCoords,
            batch
        ) == true;

    IReadOnlyList<Vector2I> IBattleSkillExecutionRuntimePort.BuildGroundEffectCoordsTyped(
        SkillDefinition skillDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        Vector2I sourceCoord,
        BattleUnitState activeUnit,
        CombatCastVariantDefinition castVariantDefinition
    ) =>
        _runtime?.BuildGroundEffectCoordsTyped(
            skillDefinition,
            targetCoords,
            sourceCoord,
            activeUnit,
            castVariantDefinition
        ) ?? Array.Empty<Vector2I>();

    IReadOnlyList<Vector2I> IBattleSkillExecutionRuntimePort.BuildGroundEffectCoordsTyped(
        SkillDefinition skillDefinition,
        IReadOnlyList<Vector2I> targetCoords,
        Vector2I sourceCoord,
        BattleUnitReadView activeUnit,
        CombatCastVariantDefinition castVariantDefinition
    ) =>
        _runtime?.BuildGroundEffectCoordsTyped(
            skillDefinition,
            targetCoords,
            sourceCoord,
            activeUnit,
            castVariantDefinition
        ) ?? Array.Empty<Vector2I>();

    IReadOnlyList<CombatEffectDefinition>
        IBattleSkillExecutionRuntimePort.CollectGroundUnitEffectDefinitionsTyped(
            SkillDefinition skillDefinition,
            CombatCastVariantDefinition castVariantDefinition,
            BattleUnitState activeUnit
        ) =>
        _runtime?.CollectGroundUnitEffectDefinitionsTyped(
            skillDefinition,
            castVariantDefinition,
            activeUnit
        ) ?? Array.Empty<CombatEffectDefinition>();

    IReadOnlyList<CombatEffectDefinition>
        IBattleSkillExecutionRuntimePort.CollectGroundUnitEffectDefinitionsTyped(
            SkillDefinition skillDefinition,
            CombatCastVariantDefinition castVariantDefinition,
            BattleUnitReadView activeUnit
        ) =>
        _runtime?.CollectGroundUnitEffectDefinitionsTyped(
            skillDefinition,
            castVariantDefinition,
            activeUnit
        ) ?? Array.Empty<CombatEffectDefinition>();

    IReadOnlyList<CombatEffectDefinition>
        IBattleSkillExecutionRuntimePort.CollectGroundTerrainEffectDefinitionsTyped(
            SkillDefinition skillDefinition,
            CombatCastVariantDefinition castVariantDefinition,
            BattleUnitState activeUnit
        ) =>
        _runtime?.CollectGroundTerrainEffectDefinitionsTyped(
            skillDefinition,
            castVariantDefinition,
            activeUnit
        ) ?? Array.Empty<CombatEffectDefinition>();

    IReadOnlyList<CombatEffectDefinition>
        IBattleSkillExecutionRuntimePort.CollectGroundTerrainEffectDefinitionsTyped(
            SkillDefinition skillDefinition,
            CombatCastVariantDefinition castVariantDefinition,
            BattleUnitReadView activeUnit
        ) =>
        _runtime?.CollectGroundTerrainEffectDefinitionsTyped(
            skillDefinition,
            castVariantDefinition,
            activeUnit
        ) ?? Array.Empty<CombatEffectDefinition>();

    IReadOnlyList<StringName> IBattleSkillExecutionRuntimePort.CollectGroundPreviewUnitIdsTyped(
        BattleUnitState sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<Vector2I> effectCoords
    ) =>
        _runtime?.CollectGroundPreviewUnitIdsTyped(
            sourceUnit,
            skillDefinition,
            effectDefinitions,
            effectCoords
        ) ?? Array.Empty<StringName>();

    IReadOnlyList<StringName> IBattleSkillExecutionRuntimePort.CollectGroundPreviewUnitIdsTyped(
        BattleUnitReadView sourceUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyList<Vector2I> effectCoords
    ) =>
        _runtime?.CollectGroundPreviewUnitIdsTyped(
            sourceUnit,
            skillDefinition,
            effectDefinitions,
            effectCoords
        ) ?? Array.Empty<StringName>();

    BattleGroundUnitEffectsResult
        IBattleSkillExecutionRuntimePort.ApplyGroundUnitEffectsResultTyped(
            BattleUnitState sourceUnit,
            SkillDefinition skillDefinition,
            CombatCastVariantDefinition castVariantDefinition,
            IReadOnlyList<CombatEffectDefinition> effectDefinitions,
            IReadOnlyList<Vector2I> effectCoords,
            BattleEventBatch batch,
            IReadOnlyList<Vector2I> targetCoords,
            IReadOnlyList<Vector2I> contingencyEffectCoords,
            IBattleGroundImpactPresentationSink presentationSink
        ) =>
        _runtime?.ApplyGroundUnitEffectsResultTyped(
            sourceUnit,
            skillDefinition,
            castVariantDefinition,
            effectDefinitions,
            effectCoords,
            batch,
            targetCoords,
            contingencyEffectCoords,
            presentationSink
        ) ?? default;

    BattleGroundTerrainEffectsResult
        IBattleSkillExecutionRuntimePort.ApplyGroundTerrainEffectsResultTyped(
            BattleUnitState sourceUnit,
            SkillDefinition skillDefinition,
            IReadOnlyList<CombatEffectDefinition> effectDefinitions,
            IReadOnlyList<Vector2I> effectCoords,
            BattleEventBatch batch
        ) =>
        _runtime?.ApplyGroundTerrainEffectsResultTyped(
            sourceUnit,
            skillDefinition,
            effectDefinitions,
            effectCoords,
            batch
        ) ?? default;

    BattleGroundSkillValidationResult
        IBattleSkillExecutionRuntimePort.ValidateGroundSkillCommandResultTyped(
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
        IBattleSkillExecutionRuntimePort.ValidateGroundSkillCommandResultTyped(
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

    string IBattleSkillExecutionRuntimePort.GetGroundSpecialEffectValidationMessageTyped(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords
    ) =>
        _runtime?.GetGroundSpecialEffectValidationMessageTyped(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            targetCoords
        ) ?? "";

    string IBattleSkillExecutionRuntimePort.GetGroundSpecialEffectValidationMessageTyped(
        BattleUnitReadView activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        IReadOnlyList<Vector2I> targetCoords
    ) =>
        _runtime?.GetGroundSpecialEffectValidationMessageTyped(
            activeUnit,
            skillDefinition,
            castVariantDefinition,
            targetCoords
        ) ?? "";
}
