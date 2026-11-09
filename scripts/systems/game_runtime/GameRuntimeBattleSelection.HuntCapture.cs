using System;
using System.Linq;
using Godot;

public sealed partial class GameRuntimeBattleSelection
{
    private BattleHuntCaptureQuote _selectedHuntCaptureQuote;
    private BattleHuntCaptureSelectionSnapshot _displayedHuntCapture = BattleHuntCaptureSelectionSnapshot.Empty;
    private StringName _huntCaptureOwnerId = "";
    private StringName _huntCaptureSkillEntryId = "";
    private StringName _huntCaptureVariantId = "";

    internal BattleHuntCaptureSelectionSnapshot GetHuntCaptureSelection()
    {
        var owner = GetManualActiveUnit();
        var state = GetBattleState();
        if (owner == null || state == null) { ClearHuntCaptureSelection(); return _displayedHuntCapture; }
        if (_huntCaptureOwnerId != owner.unit_id || _huntCaptureSkillEntryId != GetSelectedSkillEntryId()
            || _huntCaptureVariantId != GetSelectedSkillVariantId()) ClearHuntCaptureSelection();
        var group = BattleEquipmentHuntRules.GetActiveProfiles(state, owner)
            .Select(p => p.Profile).FirstOrDefault(p => p.CaptureBattleLimit > 0)?.LogicalGroupId;
        if (group == null) { ClearHuntCaptureSelection(); return _displayedHuntCapture; }
        var mark = BattleEquipmentHuntRules.GetActiveMark(state, owner, group);
        var target = mark == null ? null : state.GetUnit(mark.TargetUnitId);
        var grid = GetBattleGridService();
        // A hidden prey must not reveal its HP through the Quick option or target coordinates.
        if (target == null || !BattleObservationRules.CanPersonallyObserve(state, grid, owner, target))
        {
            ClearHuntCaptureSelection();
            return _displayedHuntCapture;
        }
        var command = GetSelectedSkillId() == "" ? BuildSkillCommand(owner, target) : BuildSelectedSkillCommand(owner, target);
        SkillDefinition skill = command == null ? null : GetSkillDefinition(command.skill_id);
        var effects = GetSelectedBattleSkillVariant(owner)?.EffectDefinitions ?? skill?.CombatProfile?.EffectDefinitions;
        if (!BattleEquipmentHuntRules.IsCaptureCommand(command, skill, effects))
        {
            ClearHuntCaptureSelection();
            return _displayedHuntCapture;
        }
        var view = BattleEquipmentHuntRules.GetProgress(state, owner, group);
        var options = BattleEquipmentHuntRules.GetCaptureOptions(state, grid, owner, target).ToArray();
        if (_selectedHuntCaptureQuote != null && _selectedHuntCaptureQuote.TargetUnitId != target.unit_id)
            ClearHuntCaptureSelection();
        _huntCaptureOwnerId = owner.unit_id;
        _huntCaptureSkillEntryId = GetSelectedSkillEntryId();
        _huntCaptureVariantId = GetSelectedSkillVariantId();
        string summary = $"收网 · {target.display_name} · 缉捕 {view.Points}/{view.Capacity}"
            + $" · 剩余 {Math.Max(view.CaptureLimit - view.CapturesUsed, 0)}/{view.CaptureLimit} 战"
            + $" · 本目标 {(view.CaptureUsedForTarget ? "已用" : "剩余 1 次")}";
        if (_selectedHuntCaptureQuote != null && !options.Contains(_selectedHuntCaptureQuote))
            summary += " · 已选报价已过期，请重选（直接执行将拒绝）";
        _displayedHuntCapture = new(true, summary, _selectedHuntCaptureQuote?.Mode ?? EquipmentHuntCaptureMode.None, options);
        return _displayedHuntCapture;
    }

    internal void SetHuntCaptureMode(EquipmentHuntCaptureMode mode)
    {
        // Consume the immutable quote last rendered by the HUD. Do not silently reprice here.
        _selectedHuntCaptureQuote = mode == EquipmentHuntCaptureMode.None ? null
            : _displayedHuntCapture.Options.FirstOrDefault(q => q.Mode == mode);
        RefreshBattleSelectionState();
    }

    private void ApplySelectedHuntCapture(BattleCommand command, bool committing = false)
    {
        if (command == null || _selectedHuntCaptureQuote == null) return;
        if (command.unit_id != _huntCaptureOwnerId || command.target_unit_id != _selectedHuntCaptureQuote.TargetUnitId
            || GetSelectedSkillEntryId() != _huntCaptureSkillEntryId || GetSelectedSkillVariantId() != _huntCaptureVariantId)
        {
            if (committing) ClearHuntCaptureSelection();
            return;
        }
        command.HuntCaptureMode = _selectedHuntCaptureQuote.Mode;
        command.HuntCaptureQuote = _selectedHuntCaptureQuote;
    }

    private void ClearHuntCaptureSelection()
    {
        _selectedHuntCaptureQuote = null;
        _displayedHuntCapture = BattleHuntCaptureSelectionSnapshot.Empty;
        _huntCaptureOwnerId = "";
        _huntCaptureSkillEntryId = "";
        _huntCaptureVariantId = "";
    }

    BattleHuntCaptureSelectionSnapshot IBattleSelectionSessionSurface.GetHuntCaptureSelection() => GetHuntCaptureSelection();
    void IBattleSelectionSessionSurface.SetHuntCaptureMode(EquipmentHuntCaptureMode mode) => SetHuntCaptureMode(mode);
}
