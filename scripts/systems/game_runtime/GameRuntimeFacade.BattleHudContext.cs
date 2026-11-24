using System.Collections.Generic;
using Godot;

public sealed partial class GameRuntimeFacade : IBattleHudContext
{
    BattleState IBattleHudContext.GetBattleState() => _battle_runtime?.GetState();

    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        IBattleHudContext.GetEquipmentAbilityBindings() =>
        _battle_runtime?.GetEquipmentAbilityBindingIndexTyped();

    int IBattleHudContext.GetBattleWorldStep() =>
        _battle_runtime?.GetBattleWorldStep() ?? GetWorldStep();

    BattlePreview IBattleHudContext.PreviewBattleCommand(BattleCommand command) =>
        PreviewBattleCommand(command);

    IReadOnlyDictionary<StringName, ItemDefinition> IBattleHudContext.GetItemDefinitions() =>
        GetItemDefsTyped();

    IReadOnlyDictionary<StringName, SkillDefinition> IBattleHudContext.GetSkillDefinitions() =>
        GetSkillDefinitionsTyped();

    ISkillCatalog IBattleHudContext.GetSkillCatalog() => GetSkillCatalogTyped();

    PartyMemberState IBattleHudContext.GetPartyMemberState(StringName memberId) =>
        _party_state?.GetMemberState(memberId);

    AttributeSnapshot IBattleHudContext.GetMemberAttributeSnapshotForEquipmentView(
        StringName memberId,
        EquipmentState equipmentView
    ) =>
        _character_management?.GetMemberAttributeSnapshotForEquipmentView(
            memberId,
            equipmentView
        );

    string IBattleHudContext.GetBattleSkillCastBlockMessage(
        BattleUnitState activeUnit,
        StringName skillId
    ) => GetBattleSkillCastBlockMessage(activeUnit, skillId);

    string IBattleHudContext.GetBattleSkillEntryCastBlockMessage(BattleUnitState activeUnit, BattleAvailableSkillEntry entry) =>
        _battle_runtime?.GetBattleSkillEntryCastBlockMessage(activeUnit, entry) ?? "";

    BattleEquipmentSpellCast IBattleHudContext.CaptureHudEquipmentSpellCast(BattleUnitState unit,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, BattleAvailableSkillEntry entry)
    {
        var cast = _battle_runtime?.CaptureHudEquipmentSpellCast(unit, skill, effects, entry);
        if (cast != null && entry != null && !cast.IsEquipmentTriggered
            && entry.EntryRef.SkillEntryId == _battle_selection_state.selected_skill_entry_id)
            cast.PreparedModifierId = _battle_selection_state.selected_equipment_prepared_spell_modifier_id;
        return cast;
    }

    bool IBattleHudContext.CanDiscardTemporarySkill(StringName unitId, StringName grantId) =>
        _battle_runtime?.CanDiscardTemporarySkill(unitId, grantId) == true;

    bool IBattleHudContext.TryDiscardTemporarySkill(StringName unitId, StringName grantId)
    {
        if (_battle_runtime?.TryDiscardTemporarySkill(unitId, grantId) != true) return false;
        RefreshBattleSelectionState();
        return true;
    }

    int IBattleHudContext.GetEquipmentSpellCastingReductionTu(
        BattleUnitState unit,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects
    ) => BattleEquipmentSpellOptionRules.QueryCastingReductionTu(
        _battle_runtime?._equipment_ability_runtime_service,
        unit,
        skill,
        effects,
        _battle_runtime?.GetState()?.timeline?.current_tu ?? 0
    );

    IReadOnlyList<BattleEquipmentRangedMarkView>
        IBattleHudContext.CollectEquipmentRangedMarksForTarget(BattleUnitState target) =>
        _battle_runtime?.CollectEquipmentRangedMarksForTarget(target)
        ?? System.Array.Empty<BattleEquipmentRangedMarkView>();

    IReadOnlyList<BattlePredeterminedRollAssignmentView>
        IBattleHudContext.GetPredeterminedRollAssignments(StringName targetUnitId) =>
            _battle_runtime?.GetPredeterminedRollAssignments(targetUnitId)
            ?? System.Array.Empty<BattlePredeterminedRollAssignmentView>();

    IReadOnlyList<BattleEquipmentMeleeOptionSnapshot>
        IBattleHudContext.QueryEquipmentMeleeOptions(BattleUnitState unit) =>
        BattleEquipmentMeleeOptionRules.Query(
            unit,
            _battle_runtime?.GetState(),
            _battle_runtime?.GetEquipmentAbilityBindingIndexTyped()
                ?? new Dictionary<StringName, EquipmentAbilityBindingDefinition>()
        );

    BattleEquipmentRuntimeStatusSnapshot IBattleHudContext.QueryEquipmentRuntimeStatus(
        BattleUnitState unit
    ) =>
        _battle_runtime?.QueryEquipmentRuntimeStatus(unit)
        ?? BattleEquipmentRuntimeStatusSnapshot.Empty;

    GearSetEvaluationSnapshot IBattleHudContext.EvaluateUnitGearSets(BattleUnitState unit) =>
        unit == null || unit.source_member_id == ""
            ? GearSetEvaluationSnapshot.Empty
            : _character_management?.EvaluateGearSets(
                unit.source_member_id,
                unit.GetEquipmentView()
            ) ?? GearSetEvaluationSnapshot.Empty;

    IReadOnlyDictionary<StringName, TraitDefinition> IBattleHudContext.GetTraitDefinitions() =>
        GetContentCatalogTyped()?.GetTraitDefsTyped()
        ?? new Dictionary<StringName, TraitDefinition>();

    IBattleSelectionReadView IBattleHudContext.GetBattleSelectionReadView() => _battle_selection;

    IReadOnlyList<BattlePredeterminedRollOption> IBattleHudContext.GetPredeterminedRollOptions() =>
        GetPredeterminedRollOptions();
}
