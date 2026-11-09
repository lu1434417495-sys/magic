using System;
using System.Collections.Generic;
using Godot;

public partial class BattleMapPanel
{
    private OptionButton _equipmentInsightTarget;
    private IReadOnlyList<BattleEquipmentInsightTargetOption> _equipmentInsightTargets = Array.Empty<BattleEquipmentInsightTargetOption>();
    private void InitializeEquipmentInsightSelection()
    {
        _equipmentInsightTarget = GetNode<OptionButton>("%EquipmentInsightTarget");
        _equipmentInsightTarget.ItemSelected += index =>
        {
            if (_runtime_proxy == null || _runtime_proxy.IsModalWindowOpen()) return;
            StringName target = index > 0 && index <= _equipmentInsightTargets.Count
                ? _equipmentInsightTargets[(int)index - 1].UnitId : new StringName("");
            _runtime_proxy.CommandBattleSetInsightTarget(target);
        };
    }
    private void RefreshEquipmentInsightSelection()
    {
        if (_equipmentInsightTarget == null) return;
        ApplyEquipmentInsightSelection(_runtime_proxy?.GetEquipmentInsightSelection() ?? BattleEquipmentInsightSelection.Empty);
    }
    internal void ApplyEquipmentInsightSelection(BattleEquipmentInsightSelection selection)
    {
        _equipmentInsightTargets = selection.Targets;
        _equipmentInsightTarget.Clear();
        _equipmentInsightTarget.AddItem("洞见：自动选择本次目标");
        int selected = 0;
        for (int index = 0; index < selection.Targets.Count; index++)
        {
            var target = selection.Targets[index];
            _equipmentInsightTarget.AddItem($"洞见：{target.Label} · 剩余 {target.RemainingTu} TU");
            if (target.UnitId == selection.SelectedTargetId) selected = index + 1;
        }
        _equipmentInsightTarget.Select(selected);
        _equipmentInsightTarget.Visible = selection.Targets.Count > 0;
    }
}
