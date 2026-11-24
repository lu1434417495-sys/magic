using System;
using System.Collections.Generic;
using Godot;

public sealed partial class GameRuntimeFacade : IGameRuntimeBattleSelectionPort
{
    Vector2I IGameRuntimeBattleSelectionPort.GetBattleSelectedCoord() =>
        _battle_selected_coord;

    BattleUnitState IGameRuntimeBattleSelectionPort.GetManualBattleUnit() =>
        GetManualBattleUnit();

    BattleUnitState IGameRuntimeBattleSelectionPort.GetRuntimeBattleActiveUnit() =>
        GetRuntimeBattleActiveUnit();

    BattleUnitState IGameRuntimeBattleSelectionPort.GetRuntimeBattleUnitAtCoord(Vector2I coord) =>
        GetRuntimeBattleUnitAtCoord(coord);

    BattleUnitState IGameRuntimeBattleSelectionPort.GetRuntimeBattleUnitById(StringName unitId) =>
        GetRuntimeBattleUnitById(unitId);

    BattleState IGameRuntimeBattleSelectionPort.GetBattleState() => _battle_state;

    BattleGridService IGameRuntimeBattleSelectionPort.GetBattleGridService() =>
        _battle_grid_service;

    ISkillCatalog IGameRuntimeBattleSelectionPort.GetSkillCatalog() =>
        GetSkillCatalogTyped();

    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        IGameRuntimeBattleSelectionPort.GetEquipmentAbilityBindings() =>
        _battle_runtime?.GetEquipmentAbilityBindingIndexTyped()
        ?? new Dictionary<StringName, EquipmentAbilityBindingDefinition>();

    IReadOnlyDictionary<StringName, ItemDefinition>
        IGameRuntimeBattleSelectionPort.GetItemDefinitions() =>
        _battle_runtime?.GetItemDefIndexTyped() ?? GetItemDefsTyped();

    int IGameRuntimeBattleSelectionPort.GetBattleWorldStep() =>
        _battle_runtime?.GetBattleWorldStep() ?? GetWorldStep();

    BattleEquipmentSpellOptionSnapshot IGameRuntimeBattleSelectionPort.QueryEquipmentSpellOption(
        BattleUnitState unit,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects
    )
    => BattleEquipmentSpellOptionRules.Query(
            _battle_runtime?._equipment_ability_runtime_service,
            unit,
            skill,
            effects,
            _battle_runtime?.GetBattleWorldStep() ?? GetWorldStep(),
            _battle_runtime?.GetState()?.timeline?.current_tu ?? 0
        );

    IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
        IGameRuntimeBattleSelectionPort.QueryEquipmentRangedAugmentOptions(
            BattleUnitState unit,
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects,
            BattleUnitState anchor
        ) => _battle_runtime?.CollectEquipmentRangedAugmentOptions(
            unit,
            skill,
            effects,
            anchor
        ) ?? Array.Empty<BattleEquipmentRangedAugmentOptionSnapshot>();

    IReadOnlyList<BattleEquipmentMeleeOptionSnapshot>
        IGameRuntimeBattleSelectionPort.QueryEquipmentMeleeOptions(
            BattleUnitState unit
        ) => BattleEquipmentMeleeOptionRules.Query(
            unit,
            _battle_runtime?.GetState(),
            _battle_runtime?.GetEquipmentAbilityBindingIndexTyped()
                ?? new Dictionary<StringName, EquipmentAbilityBindingDefinition>()
        );

    bool IGameRuntimeBattleSelectionPort.CanSelectEquipmentRangedScatterAdditionalTarget(
        BattleUnitState source,
        BattleUnitState anchor,
        BattleUnitState candidate,
        IReadOnlyCollection<StringName> selectedIds,
        int radius
    ) => _battle_runtime?.CanSelectEquipmentRangedScatterAdditionalTarget(
        source,
        anchor,
        candidate,
        selectedIds,
        radius
    ) == true;

    BattlePreview IGameRuntimeBattleSelectionPort.PreviewBattleCommand(BattleCommand command) =>
        PreviewBattleCommand(command);

    string IGameRuntimeBattleSelectionPort.GetBattleSkillCastBlockMessage(
        BattleUnitState activeUnit,
        StringName skillId
    ) => GetBattleSkillCastBlockMessage(activeUnit, skillId);
    string IGameRuntimeBattleSelectionPort.GetBattleSkillSelectionBlockMessage(BattleUnitState activeUnit, StringName skillId) =>
        GetBattleSkillCastBlockMessage(activeUnit, skillId, allowPreparationSelection: true);

    BattleRefreshMode IGameRuntimeBattleSelectionPort.IssueBattleCommand(BattleCommand command) =>
        IssueBattleCommand(command);

    void IGameRuntimeBattleSelectionPort.RefreshBattleSelectionState() =>
        RefreshBattleSelectionState();

    void IGameRuntimeBattleSelectionPort.UpdateStatus(string message) => UpdateStatus(message);

    string IGameRuntimeBattleSelectionPort.FormatCoord(Vector2I coord) => FormatCoord(coord);

    bool IGameRuntimeBattleSelectionPort.IsBattleActive() => IsBattleActive();

    StringName IGameRuntimeBattleSelectionPort.GetSelectedSkillId() =>
        _selected_battle_skill_id;

    StringName IGameRuntimeBattleSelectionPort.GetSelectedSkillEntryId() =>
        _selected_battle_skill_entry_id;

    void IGameRuntimeBattleSelectionPort.SetSelectedSkillEntryId(StringName skillEntryId)
    {
        if (_selected_battle_skill_entry_id != skillEntryId)
            _battle_selection_state.ClearEquipmentMeleeSelection();
        _selected_battle_skill_entry_id = skillEntryId;
    }

    void IGameRuntimeBattleSelectionPort.SetSelectedSkillId(StringName skillId)
    {
        if (_selected_battle_skill_id != skillId)
            _battle_selection_state.ClearEquipmentMeleeSelection();
        _selected_battle_skill_id = skillId;
    }

    StringName IGameRuntimeBattleSelectionPort.GetSelectedSkillVariantId() =>
        _selected_battle_skill_variant_id;

    void IGameRuntimeBattleSelectionPort.SetSelectedSkillVariantId(StringName variantId)
    {
        if (_selected_battle_skill_variant_id != variantId)
            _battle_selection_state.ClearEquipmentMeleeSelection();
        _selected_battle_skill_variant_id = variantId;
    }

    StringName IGameRuntimeBattleSelectionPort.GetSelectedEquipmentSpellModifierId() =>
        _battle_selection_state.selected_equipment_spell_modifier_id;
    StringName IGameRuntimeBattleSelectionPort.GetSelectedPreparedSpellModifierId() =>
        _battle_selection_state.selected_equipment_prepared_spell_modifier_id;
    void IGameRuntimeBattleSelectionPort.SetSelectedPreparedSpellModifierId(StringName modifierId) =>
        _battle_selection_state.selected_equipment_prepared_spell_modifier_id = modifierId;
    StringName IGameRuntimeBattleSelectionPort.GetSelectedEquipmentInsightTargetId() =>
        _battle_selection_state.selected_equipment_insight_target_id;
    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentInsightTargetId(StringName targetId) =>
        _battle_selection_state.selected_equipment_insight_target_id = targetId;
    IReadOnlyList<BattleEquipmentInsightTargetOption> IGameRuntimeBattleSelectionPort.QueryEquipmentInsightTargets(
        BattleUnitState unit, SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects) =>
        BattleEquipmentInsightOptions.Query(_battle_runtime?.GetEquipmentAbilityRuntimeService(), unit, skill, effects);

    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentSpellModifierId(StringName modifierId) =>
        _battle_selection_state.selected_equipment_spell_modifier_id = modifierId;

    StringName IGameRuntimeBattleSelectionPort.GetSelectedEquipmentDischargePoolId() =>
        _battle_selection_state.selected_equipment_discharge_pool_id;

    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentDischargePoolId(StringName poolId) =>
        _battle_selection_state.selected_equipment_discharge_pool_id = poolId;

    StringName IGameRuntimeBattleSelectionPort.GetSelectedEquipmentMeleeBurstModifierId() =>
        _battle_selection_state.selected_equipment_melee_burst_modifier_id;

    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentMeleeBurstModifierId(
        StringName modifierId
    ) => _battle_selection_state.selected_equipment_melee_burst_modifier_id = modifierId;

    int IGameRuntimeBattleSelectionPort.GetSelectedEquipmentMeleeBurstSegments() =>
        _battle_selection_state.selected_equipment_melee_burst_segments;

    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentMeleeBurstSegments(int segments) =>
        _battle_selection_state.selected_equipment_melee_burst_segments = Math.Max(segments, 0);

    StringName IGameRuntimeBattleSelectionPort.GetSelectedEquipmentRangedAugmentModifierId() =>
        _battle_selection_state.selected_equipment_ranged_augment_modifier_id;

    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentRangedAugmentModifierId(
        StringName modifierId
    ) => _battle_selection_state.selected_equipment_ranged_augment_modifier_id = modifierId;

    BattleEquipmentRangedAugmentMode IGameRuntimeBattleSelectionPort.GetSelectedEquipmentRangedAugmentMode() =>
        _battle_selection_state.selected_equipment_ranged_augment_mode;

    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentRangedAugmentMode(
        BattleEquipmentRangedAugmentMode mode
    ) => _battle_selection_state.selected_equipment_ranged_augment_mode = mode;

    StringName IGameRuntimeBattleSelectionPort.GetSelectedEquipmentRangedAugmentAnchorUnitId() =>
        _battle_selection_state.selected_equipment_ranged_augment_anchor_unit_id;

    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentRangedAugmentAnchorUnitId(
        StringName unitId
    ) => _battle_selection_state.selected_equipment_ranged_augment_anchor_unit_id = unitId;

    IReadOnlyList<StringName> IGameRuntimeBattleSelectionPort.GetSelectedEquipmentRangedAugmentTargetUnitIds() =>
        _battle_selection_state.selected_equipment_ranged_augment_target_unit_ids;

    void IGameRuntimeBattleSelectionPort.SetSelectedEquipmentRangedAugmentTargetUnitIds(
        IEnumerable<StringName> targetUnitIds
    ) => _battle_selection_state.SetEquipmentRangedAugmentTargetUnitIds(
        targetUnitIds ?? Array.Empty<StringName>()
    );

    Vector2I IGameRuntimeBattleSelectionPort.GetQueuedSourceRetreatDirection() =>
        _battle_selection_state.queued_source_retreat_direction;

    void IGameRuntimeBattleSelectionPort.SetQueuedSourceRetreatDirection(Vector2I direction) =>
        _battle_selection_state.queued_source_retreat_direction = direction;

    Vector2I IGameRuntimeBattleSelectionPort.GetQueuedForcedMoveDestinationCoord() =>
        _battle_selection_state.queued_forced_move_destination_coord;

    void IGameRuntimeBattleSelectionPort.SetQueuedForcedMoveDestinationCoord(Vector2I coord) =>
        _battle_selection_state.queued_forced_move_destination_coord = coord;

    int IGameRuntimeBattleSelectionPort.GetSelectedWindupTier() =>
        _battle_selection_state.selected_windup_tier;

    void IGameRuntimeBattleSelectionPort.SetSelectedWindupTier(int tier) =>
        _battle_selection_state.selected_windup_tier = Math.Max(tier, 1);

    GameRuntimeBattleSelectionStage IGameRuntimeBattleSelectionPort.GetSelectionStage() =>
        _battle_selection_state.selection_stage;

    void IGameRuntimeBattleSelectionPort.SetSelectionStage(
        GameRuntimeBattleSelectionStage stage
    ) => _battle_selection_state.selection_stage = stage;

    StringName IGameRuntimeBattleSelectionPort.GetLastManualUnitId() =>
        _last_manual_battle_unit_id;

    void IGameRuntimeBattleSelectionPort.SetLastManualUnitId(StringName unitId) =>
        _last_manual_battle_unit_id = unitId;

    IReadOnlyList<Vector2I> IGameRuntimeBattleSelectionPort.GetTargetCoords() =>
        _battle_selection_state.queued_target_coords;

    void IGameRuntimeBattleSelectionPort.SetTargetCoords(IEnumerable<Vector2I> targetCoords) =>
        _battle_selection_state.SetTargetCoords(targetCoords ?? Array.Empty<Vector2I>());

    IReadOnlyList<StringName> IGameRuntimeBattleSelectionPort.GetTargetUnitIds() =>
        _battle_selection_state.queued_target_unit_ids;

    void IGameRuntimeBattleSelectionPort.SetTargetUnitIds(IEnumerable<StringName> targetUnitIds) =>
        _battle_selection_state.SetTargetUnitIds(targetUnitIds ?? Array.Empty<StringName>());

    void IGameRuntimeBattleSelectionPort.SetBattleSelectedCoord(Vector2I coord) =>
        _battle_selected_coord = coord;

    BattleHuntCaptureQuote IGameRuntimeBattleSelectionPort.GetSelectedHuntCaptureQuote() =>
        _battle_selection_state.selected_hunt_capture_quote;

    void IGameRuntimeBattleSelectionPort.SetSelectedHuntCaptureQuote(BattleHuntCaptureQuote quote) =>
        _battle_selection_state.selected_hunt_capture_quote = quote;

    StringName IGameRuntimeBattleSelectionPort.GetHuntCaptureOwnerId() =>
        _battle_selection_state.hunt_capture_owner_id;

    void IGameRuntimeBattleSelectionPort.SetHuntCaptureOwnerId(StringName ownerId) =>
        _battle_selection_state.hunt_capture_owner_id = ownerId;

    StringName IGameRuntimeBattleSelectionPort.GetHuntCaptureSkillEntryId() =>
        _battle_selection_state.hunt_capture_skill_entry_id;

    void IGameRuntimeBattleSelectionPort.SetHuntCaptureSkillEntryId(StringName skillEntryId) =>
        _battle_selection_state.hunt_capture_skill_entry_id = skillEntryId;

    StringName IGameRuntimeBattleSelectionPort.GetHuntCaptureVariantId() =>
        _battle_selection_state.hunt_capture_variant_id;

    void IGameRuntimeBattleSelectionPort.SetHuntCaptureVariantId(StringName variantId) =>
        _battle_selection_state.hunt_capture_variant_id = variantId;

    void IGameRuntimeBattleSelectionPort.ClearHuntCaptureSelection() =>
        _battle_selection_state.ClearHuntCaptureSelection();
}
