using Godot;

public sealed partial class BattleRuntimeModule
{
    internal bool IsTemporarySkillPreparationCommand(BattleCommand command)
    {
        if (command?.CommandKind is not (BattleCommandKind.Skill or BattleCommandKind.PrepareTemporarySkill)
            || _state == null || command.skill_entry_id == "") return false;
        return ResolveTemporaryPreparation(command)?.IsTemporaryPreparation == true;
    }

    private BattleAvailableSkillEntry ResolveTemporaryPreparation(BattleCommand command)
    {
        var unit = _state?.GetUnit(command.unit_id);
        if (unit == null) return null;
        var view = new BattleSkillAvailabilityService(_skillCatalog, _skillDefinitionIndex,
            _equipmentAbilityBindingIndex, _itemDefIndex).BuildView(new BattleSkillAvailabilityQuery
            {
                User = unit, BattleState = _state, WorldStep = GetBattleWorldStep(),
                IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.PreviewExecution,
            });
        return view.TryResolveSkillEntry(command.skill_entry_id, out var entry) && entry.EntryRef.SkillId == command.skill_id
            ? entry : null;
    }

    internal void PreviewTemporarySkillPreparation(BattleCommand command, BattlePreview preview)
    {
        var entry = ResolveTemporaryPreparation(command);
        var unit = _state?.GetUnit(command.unit_id);
        preview.allowed = _state?.PhaseKind == BattlePhaseKind.UnitActing && _state.ModalStateKind == BattleModalStateKind.None
            && _state.active_unit_id == command.unit_id && unit?.IsAlive() == true && !unit.HasPendingCast()
            && !unit.IsTurnCastingExhaustedTyped() && !BattleStatusSemanticTable.HasSkipTurnControl(unit)
            && entry?.IsTemporaryPreparation == true && entry.IsSelectable;
        if (!preview.allowed)
            preview.AddLogLine(entry != null && !entry.IsSelectable
                ? BattleSkillAvailabilityService.GetSkillEntryDisabledMessage(entry.DisabledReason, entry) : "当前不能确认研习页。");
        else preview.AddLogLine("确认消耗一页额度，获得一发临时访问，300 TU 有效；弃置不返还。签页免费。 ");
    }

    private void ExecuteTemporarySkillPreparation(BattleCommand command, BattleEventBatch batch)
    {
        ReconcileTemporarySkills();
        var preview = new BattlePreview();
        PreviewTemporarySkillPreparation(command, preview);
        if (!preview.allowed)
        {
            foreach (var line in preview.LogLinesTyped) batch.AddLogLine(line);
            return;
        }
        var unit = _state.GetUnit(command.unit_id);
        var entry = ResolveTemporaryPreparation(command);
        if (!BattleTemporarySkillRules.TryPrepare(unit, entry, _equipmentAbilityBindingIndex,
            _state.timeline?.current_tu ?? 0, out var grant, _state, GetBattleWorldStep(), true)) return;
        batch.AddChangedUnitId(unit.unit_id);
        batch.AddLogLine($"{unit.display_name} 确认了一页{grant.OriginLabel}：{GetSkillDefinitionTyped(grant.SkillId)?.DisplayName}（{grant.SkillLevel}级，一发）。");
    }
}
