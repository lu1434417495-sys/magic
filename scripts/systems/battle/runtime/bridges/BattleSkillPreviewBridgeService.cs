using System.Collections.Generic;
using Godot;

/// 把 <see cref="IBattleSkillPreviewRuntimePort"/> 实现到 <see cref="BattleRuntimeModule"/> 上。
///
/// 作为 <see cref="BattleRuntimeModuleBorrower"/>，它经基类的 <c>_runtime</c> 访问 hub；
/// 穿透 hub 的行为被限制在本文件内，<see cref="BattleSkillPreviewService"/> 自身不再引用
/// BattleRuntimeModule。与 <see cref="BattleTimelineBridgeService"/> 同一套模式。
///
/// 全部成员为显式接口实现：本类不提供 hub 之外的额外能力面。
internal sealed partial class BattleSkillPreviewBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleSkillPreviewRuntimePort, IBattleSkillBarrierPreviewQuery, IBattleSkillResolutionPreviewQuery
{
    BattleStateReadView IBattleSkillPreviewRuntimePort.GetStateView() => _runtime?._state?.AsReadView() ?? default;
    CombatEffectDefinition IBattleSkillPreviewRuntimePort.FindRepeatAttackEffect(IEnumerable<CombatEffectDefinition> effects) =>
        _runtime?._repeat_attack_resolver?.get_repeat_attack_effect_def(effects);

    string IBattleSkillPreviewRuntimePort.GetSkillCommandBlockReason(
        BattleUnitReadView unit,
        SkillDefinition skill,
        CombatCastVariantDefinition variant
    ) => _runtime?._get_skill_command_block_reason(unit, skill, variant) ?? "";

    string IBattleSkillPreviewRuntimePort.GetTargetSlotCostBlockReason(
        BattleUnitReadView unit,
        SkillDefinition skill,
        int targetSlotCount
    ) => _runtime?._get_target_slot_cost_block_reason(unit, skill, targetSlotCount) ?? "";

    CombatSkillResourceCosts IBattleSkillPreviewRuntimePort.GetEffectiveSkillResourceCosts(
        BattleUnitReadView unit,
        SkillDefinition skill,
        int targetSlotCount,
        BattleState battleStateOverride
    ) => _runtime?._skill_turn_resolver?.GetEffectiveSkillResourceCosts(unit, skill, targetSlotCount, battleStateOverride)
        ?? CombatSkillResourceCosts.Zero;

    BattlePreparedChainDamage IBattleSkillPreviewRuntimePort.BuildPreparedChainPreviewPlan(
        BattleUnitReadView source,
        BattleUnitReadView target,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        bool backlashTriggered
    ) => source.PreparedChainPreview(
        _runtime?._state,
        target,
        skill,
        effects,
        backlashTriggered
    );

    BattleUnitReadView IBattleSkillPreviewRuntimePort.GetUnitAtCoord(Vector2I coord) =>
        new(_runtime?.GetGridService()?.GetUnitAtCoord(_runtime._state, coord));
    IBattleSkillBarrierPreviewQuery IBattleSkillPreviewRuntimePort.GetBarrierPreviewQuery() =>
        _runtime?._layered_barrier_service != null ? this : null;
    IBattleSkillResolutionPreviewQuery IBattleSkillPreviewRuntimePort.GetSkillResolutionQuery() =>
        _runtime?._skill_resolution_rules != null ? this : null;
    CombatEffectDefinition IBattleSkillPreviewRuntimePort.GetChargePathStepAoeEffectDefinition(
        CombatCastVariantDefinition variant, SkillDefinition skill, BattleUnitReadView actor) =>
        _runtime?._charge_resolver?.GetChargePathStepAoeEffectDefinition(variant, skill, actor);
    List<Vector2I> IBattleSkillPreviewRuntimePort.BuildChargeStepAoePreviewCoords(BattleUnitReadView actor,
        SkillDefinition skill, Vector2I direction, int distance, CombatEffectDefinition effect, CombatCastVariantDefinition variant) =>
        _runtime?._charge_resolver?.BuildChargeStepAoePreviewCoords(actor, skill, direction, distance, effect, variant) ?? new();
    AttackPreviewData IBattleSkillPreviewRuntimePort.BuildChargePathStepAttackPreview(BattleUnitReadView actor,
        SkillDefinition skill, CombatCastVariantDefinition variant, BattleGroundSkillValidationResult validation) =>
        _runtime?._charge_resolver?.BuildChargePathStepAttackPreview(actor, skill, variant, validation);

    BattleEquipmentAuraActivationPreview IBattleSkillPreviewRuntimePort.CaptureEquipmentAuraActivationPreview(
        BattleUnitState source, BattleCommand command, BattleAvailableSkillEntry entry) =>
        _runtime == null
            ? null
            : BattleEquipmentAuraActivationPreviewRules.Build(
                _runtime.GetState(),
                _runtime.GetDamageResolver(),
                _runtime.GetEquipmentAbilityRuntimeService(),
                _runtime.GetEquipmentAbilityBindingIndexTyped(),
                source,
                command,
                entry
            );

    BattleEquipmentSpellCast IBattleSkillPreviewRuntimePort.CaptureHealingPreviewCast(
        BattleUnitState source, SkillDefinition skill, BattleCommand command)
    {
        var cast = BattleEquipmentSpellRules.Capture(_runtime?._equipment_ability_runtime_service, source, skill);
        cast.IsEquipmentTriggered = (command?.skill_entry_id.ToString() ?? "").StartsWith("equipment_skill:", System.StringComparison.Ordinal);
        if (cast.IsEquipmentTriggered) cast.IsSpell = false;
        return cast;
    }

    SkillDefinition IBattleSkillPreviewRuntimePort.GetSkillDefinition(StringName skillId) =>
        _runtime?.GetSkillDefinitionTyped(skillId);

    BattleStatusTickAdvancePreview IBattleSkillPreviewRuntimePort.PreviewStatusTickAdvance(
        BattleDamagePreviewWorkingSet workingSet, CombatEffectDefinition effect, BattleStatusTickAdvancePreviewMode rollMode) =>
        _runtime?.GetDamageResolver()?.PreviewStatusTickAdvanceOnWorkingSetTyped(workingSet, effect, rollMode)
            ?? BattleStatusTickAdvancePreview.Empty;

    bool IBattleSkillPreviewRuntimePort.TryResolveIncomingAttackSpatialReactionPreview(
        BattleDamagePreviewWorkingSet workingSet,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        DamageResolutionContext context,
        System.Action<string> limitationSink
    ) =>
        _runtime?.GetDamageResolver()?.TryResolveIncomingAttackSpatialReactionPreview(
            workingSet,
            skillDefinition,
            effectDefinitions,
            context,
            limitationSink
        ) != false;

    bool IBattleSkillPreviewRuntimePort.HasIncomingAttackSpatialReactionBinding(
        BattleUnitReadView target
    )
    {
        BattleUnitState unit = null;
        _runtime?._state?.TryResolveUnitReadOnly(target.UnitId, out unit);
        foreach (
            BattleEquipmentSpatialSource source
            in unit?.EquipmentSpatialState?.Sources
                ?? System.Array.Empty<BattleEquipmentSpatialSource>()
        )
        {
            if (source?.Profile?.Kind == EquipmentSpatialProfileKind.ReactionBlink)
            {
                return true;
            }
        }
        return false;
    }

    bool IBattleSkillPreviewRuntimePort.HasQualifiedRangedHitPreviewState(
        BattleUnitReadView source
    )
    {
        BattleUnitState unit = null;
        _runtime?._state?.TryResolveUnitReadOnly(source.UnitId, out unit);
        return unit?.EquipmentRangedCommandState is
        {
            PreviewOnly: true,
            Qualified: true,
        };
    }

    BattleSpecialProfileGateResult IBattleSkillPreviewRuntimePort.PreviewSpecialProfileSkill(
        SkillDefinition skillDefinition,
        BattleCommand command,
        BattleUnitReadView activeUnit
    )
    {
        BattleRuntimeModule runtime = _runtime;
        return runtime?._special_profile_gate?.PreviewSkill(
            skillDefinition,
            command,
            activeUnit,
            runtime._state
        );
    }

    bool IBattleSkillPreviewRuntimePort.PopulateMeteorSwarmPreview(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        BattlePreview preview
    )
    {
        BattleMeteorSwarmResolver resolver = _runtime?._meteor_swarm_resolver;
        if (resolver == null)
        {
            return false;
        }
        resolver.PopulatePreview(activeUnit, command, skillDefinition, preview);
        return true;
    }

    BattleSourceRetreatPlan IBattleSkillPreviewRuntimePort.BuildSourceRetreatPlan(
        BattleUnitReadView sourceUnit,
        Vector2I targetCoord,
        Vector2I direction,
        int distance
    ) =>
        _runtime
            ?._movement_service
            ?.BuildSourceRetreatPlan(sourceUnit, targetCoord, direction, distance);

    BattleRearAttackPlan IBattleSkillPreviewRuntimePort.BuildRearAttackPlan(
        BattleUnitReadView sourceUnit, BattleUnitReadView targetUnit, SkillDefinition skillDefinition) =>
        _runtime?._movement_service?.BuildRearAttackPlan(sourceUnit, targetUnit, skillDefinition);

    BattleApproachAttackPlan IBattleSkillPreviewRuntimePort.BuildApproachAttackPlan(
        BattleUnitReadView sourceUnit,
        BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition
    ) =>
        _runtime
            ?._movement_service
            ?.BuildApproachAttackPlan(sourceUnit, targetUnit, skillDefinition);

    BattleTargetCollectionResult IBattleSkillPreviewRuntimePort.CollectCombatProfileTargetCoords(
        Vector2I sourceCoord,
        CombatSkillDefinition combatProfile,
        IEnumerable<Vector2I> targetCoords,
        BattleUnitReadView sourceUnit,
        IEnumerable<BattleUnitReadView> targetUnits,
        int skillLevel
    )
    {
        BattleRuntimeModule runtime = _runtime;
        return runtime?._target_collection_service?.CollectCombatProfileTargetCoords(
            runtime._state,
            runtime.GetGridService(),
            sourceCoord,
            combatProfile,
            targetCoords,
            sourceUnit,
            targetUnits,
            skillLevel
        );
    }

    BattleGroundSkillValidationResult IBattleSkillPreviewRuntimePort.ValidateGroundSkillCommandResult(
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
        ) ?? BattleGroundSkillValidationResult.Denied("地面技能目标无效。");

    IReadOnlyList<Vector2I> IBattleSkillPreviewRuntimePort.BuildGroundEffectCoords(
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
        );

    IReadOnlyList<CombatEffectDefinition> IBattleSkillPreviewRuntimePort.CollectGroundUnitEffectDefinitions(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleUnitReadView activeUnit
    ) =>
        _runtime?.CollectGroundUnitEffectDefinitionsTyped(
            skillDefinition,
            castVariantDefinition,
            activeUnit
        );

    IReadOnlyList<CombatEffectDefinition> IBattleSkillPreviewRuntimePort.CollectGroundTerrainEffectDefinitions(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition,
        BattleUnitReadView activeUnit
    ) =>
        _runtime?.CollectGroundTerrainEffectDefinitionsTyped(
            skillDefinition,
            castVariantDefinition,
            activeUnit
        );

    IReadOnlyList<StringName> IBattleSkillPreviewRuntimePort.CollectGroundPreviewUnitIds(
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
        );

}
