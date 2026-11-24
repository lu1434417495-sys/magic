using System;
using System.Linq;
using Godot;

public sealed partial class GameRuntimeBattleSelection
{
    private BattleHuntCaptureSelectionSnapshot _displayedHuntCapture = BattleHuntCaptureSelectionSnapshot.Empty;

    internal BattleHuntCaptureSelectionSnapshot GetHuntCaptureSelection()
    {
        var owner = GetManualActiveUnit();
        var state = GetBattleState();
        if (owner == null || state == null) { ClearHuntCaptureSelection(); return _displayedHuntCapture; }
        if ((Port?.GetHuntCaptureOwnerId() ?? new StringName("")) != owner.unit_id
            || (Port?.GetHuntCaptureSkillEntryId() ?? new StringName("")) != GetSelectedSkillEntryId()
            || (Port?.GetHuntCaptureVariantId() ?? new StringName("")) != GetSelectedSkillVariantId())
            ClearHuntCaptureSelection();
        var profile = BattleEquipmentHuntRules.GetActiveProfiles(state, owner)
            .Select(p => p.Profile).FirstOrDefault(p => p.CaptureBattleLimit > 0);
        string group = profile?.LogicalGroupId;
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
        var command = GetSelectedSkillId() == ""
            ? _targetHandler.BuildSkillCommand(owner, target)
            : _targetHandler.BuildSelectedSkillCommand(owner, target);
        SkillDefinition skill = command == null ? null : GetSkillDefinition(command.skill_id);
        var effects = GetSelectedBattleSkillVariant(owner)?.EffectDefinitions ?? skill?.CombatProfile?.EffectDefinitions;
        if (!BattleEquipmentHuntRules.IsCaptureCommand(command, skill, effects))
        {
            ClearHuntCaptureSelection();
            return _displayedHuntCapture;
        }
        var view = BattleEquipmentHuntRules.GetProgress(state, owner, group);
        var options = BattleEquipmentHuntRules.GetCaptureOptions(state, grid, owner, target).ToArray();
        BattleHuntCaptureQuote selectedQuote = Port?.GetSelectedHuntCaptureQuote();
        if (selectedQuote != null && selectedQuote.TargetUnitId != target.unit_id)
        {
            ClearHuntCaptureSelection();
            selectedQuote = null;
        }
        Port?.SetHuntCaptureOwnerId(owner.unit_id);
        Port?.SetHuntCaptureSkillEntryId(GetSelectedSkillEntryId());
        Port?.SetHuntCaptureVariantId(GetSelectedSkillVariantId());
        string summary = $"收网 · {target.display_name} · 缉捕 {view.Points}/{view.Capacity}"
            + $" · 剩余 {Math.Max(view.CaptureLimit - view.CapturesUsed, 0)}/{view.CaptureLimit} 战"
            + $" · 本目标 {(view.CaptureUsedForTarget ? "已用" : "剩余 1 次")}";
        if (selectedQuote != null && !options.Contains(selectedQuote))
            summary += " · 已选报价已过期，请重选（直接执行将拒绝）";
        string noneOptionLabel = profile.ConditionalArmorClassBonus > 0
            ? $"不发动收网 · 保留进度与条件 AC +{profile.ConditionalArmorClassBonus}"
            : "不发动收网 · 保留当前进度";
        string staleOptionLabel = "已选收网报价过期 · 请重选";
        string stageRule = profile.CaptureFirstWeaponStageOnly
            ? "随普通攻击或单目标武器技能声明，无额外 AP。只作用首阶段，落空不后移；收网根不生产进度。"
            : "随武器攻击声明，无额外 AP；收网根不生产进度。";
        string costRule = $"完整消耗 {profile.CaptureCompleteCost} 点；简式消耗 {profile.CaptureQuickCost} 点且目标 HP≤{profile.CaptureQuickMaxHpPercent}%。"
            + $"每战共享 {profile.CaptureBattleLimit} 次，每目标 1 次。"
            + (profile.ConditionalArmorClassBonus > 0
                ? $"支付后失去条件 AC +{profile.ConditionalArmorClassBonus}。"
                : "");
        string quoteLines = string.Join("\n", options.Select(BattleHuntCaptureSelectionSnapshot.Describe));
        string tooltipText = string.IsNullOrEmpty(quoteLines)
            ? $"{stageRule}\n{costRule}"
            : $"{stageRule}\n{costRule}\n{quoteLines}";
        _displayedHuntCapture = new(true, summary, selectedQuote?.Mode ?? EquipmentHuntCaptureMode.None, options)
        {
            NoneOptionLabel = noneOptionLabel,
            StaleOptionLabel = staleOptionLabel,
            TooltipText = tooltipText,
        };
        return _displayedHuntCapture;
    }

    internal void SetHuntCaptureMode(EquipmentHuntCaptureMode mode)
    {
        // Consume the immutable quote last rendered by the HUD. Do not silently reprice here.
        BattleHuntCaptureQuote quote = mode == EquipmentHuntCaptureMode.None
            ? null
            : _displayedHuntCapture.Options.FirstOrDefault(q => q.Mode == mode);
        Port?.SetSelectedHuntCaptureQuote(quote);
        RefreshBattleSelectionState();
    }

    private void ApplySelectedHuntCapture(BattleCommand command, bool committing = false)
    {
        BattleHuntCaptureQuote selectedQuote = Port?.GetSelectedHuntCaptureQuote();
        if (command == null || selectedQuote == null) return;
        if (command.unit_id != (Port?.GetHuntCaptureOwnerId() ?? new StringName(""))
            || command.target_unit_id != selectedQuote.TargetUnitId
            || GetSelectedSkillEntryId() != (Port?.GetHuntCaptureSkillEntryId() ?? new StringName(""))
            || GetSelectedSkillVariantId() != (Port?.GetHuntCaptureVariantId() ?? new StringName("")))
        {
            if (committing) ClearHuntCaptureSelection();
            return;
        }
        command.SetHuntCaptureAugment(selectedQuote.Mode, selectedQuote);
    }

    internal void ClearHuntCaptureSelection()
    {
        Port?.ClearHuntCaptureSelection();
        _displayedHuntCapture = BattleHuntCaptureSelectionSnapshot.Empty;
    }

    BattleHuntCaptureSelectionSnapshot IBattleSelectionSessionSurface.GetHuntCaptureSelection() => GetHuntCaptureSelection();
    void IBattleSelectionSessionSurface.SetHuntCaptureMode(EquipmentHuntCaptureMode mode) => SetHuntCaptureMode(mode);
}
