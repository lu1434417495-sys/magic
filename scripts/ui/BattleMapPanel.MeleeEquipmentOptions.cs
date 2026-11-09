using System;

public partial class BattleMapPanel
{
    private void _refresh_equipment_melee_selection()
    {
        if (_equipment_melee_option_row == null)
            return;
        ApplyEquipmentMeleeSelection(
            _runtime_proxy?.GetSelectedEquipmentMeleeSelection()
                ?? BattleEquipmentMeleeSelectionSnapshot.Empty,
            _equipment_melee_status
        );
    }

    internal void ApplyEquipmentMeleeSelectionForTest(
        BattleEquipmentMeleeSelectionSnapshot selection,
        BattleHudEquipmentMeleeStatusSnapshot status
    ) => ApplyEquipmentMeleeSelection(selection, status);

    private void ApplyEquipmentMeleeSelection(
        BattleEquipmentMeleeSelectionSnapshot selection,
        BattleHudEquipmentMeleeStatusSnapshot status
    )
    {
        if (_equipment_melee_option_row == null)
            return;
        selection ??= BattleEquipmentMeleeSelectionSnapshot.Empty;
        status ??= BattleHudEquipmentMeleeStatusSnapshot.Hidden;
        _equipment_melee_option_row.Visible = selection.IsVisible || status.Visible;
        if (!_equipment_melee_option_row.Visible)
            return;

        _equipment_melee_status_label.Text = status.Visible
            ? status.SummaryText
            : $"蓄电 {selection.AvailableCharges} 可用 · {selection.PendingCharges} 待成熟";
        string chargeTooltip =
            $"当前可放电 {Math.Max(selection.AvailableCharges, status.AvailableCharges)} 次；"
            + $"{Math.Max(selection.PendingCharges, status.PendingCharges)} 层将在下一次自身行动开始时成熟。"
            + (status.PreparedMoveBonus > 0
                ? $" 装备移动加成 +{status.PreparedMoveBonus} 将在下一次自身行动开始时生效。"
                : "")
            + (status.ActiveMoveBonus > 0
                ? $" 当前装备移动加成 +{status.ActiveMoveBonus} 已生效。"
                : "");
        _equipment_melee_status_label.TooltipText = status.Visible && !string.IsNullOrEmpty(status.SummaryText)
            ? status.SummaryText + (selection.HasDischarge || status.AvailableCharges > 0 || status.PendingCharges > 0
                ? "\n" + chargeTooltip : "")
            : chargeTooltip;

        _equipment_discharge_toggle.Visible = selection.HasDischarge;
        _equipment_discharge_toggle.SetPressedNoSignal(selection.DischargeSelected);
        _equipment_discharge_toggle.Disabled = selection.AvailableCharges <= 0;
        _equipment_discharge_toggle.Text = selection.DischargeSelected
            ? "[已选] 本次攻击放电"
            : "本次攻击放电";
        _equipment_discharge_toggle.TooltipText = selection.AvailableCharges > 0
            ? $"仅当首个实际主段造成 HP 伤害且目标在结算后仍存活时消耗 1 次蓄电。当前 {selection.AvailableCharges}，待成熟 {selection.PendingCharges}。"
            : $"当前没有已成熟蓄电；待成熟 {selection.PendingCharges}。";

        _equipment_melee_burst_label.Visible = selection.HasBurst;
        _equipment_melee_burst_selector.Visible = selection.HasBurst;
        if (selection.HasBurst)
        {
            int limit = Math.Min(3, Math.Max(selection.BurstRemaining, 0));
            _equipment_melee_burst_selector.Disabled = limit <= 0;
            _equipment_melee_burst_selector.TooltipText =
                $"选择本次近战武器攻击追加的附伤段数；剩余 {selection.BurstRemaining} 段。";
            for (int itemIndex = 0; itemIndex < _equipment_melee_burst_selector.ItemCount; itemIndex++)
            {
                int value = _equipment_melee_burst_selector.GetItemId(itemIndex);
                _equipment_melee_burst_selector.SetItemDisabled(
                    itemIndex,
                    value > limit
                );
            }
            _applying_equipment_melee_selection = true;
            _equipment_melee_burst_selector.Select(
                Math.Clamp(selection.BurstSegments, 0, limit)
            );
            _applying_equipment_melee_selection = false;
        }
        _update_hud_layout();
    }
}
