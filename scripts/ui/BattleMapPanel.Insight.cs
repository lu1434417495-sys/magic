using Godot;

public partial class BattleMapPanel
{
    private void RefreshEquipmentInsightSelection() =>
        ApplyEquipmentInsightSelection(
            _runtime_proxy?.GetEquipmentInsightSelection() ?? BattleEquipmentInsightSelection.Empty
        );

    internal void ApplyEquipmentInsightSelection(BattleEquipmentInsightSelection selection) =>
        _castModifierStripPresenter?.ApplyInsightSelection(selection);
}
