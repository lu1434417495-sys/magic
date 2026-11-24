public partial class BattleMapPanel
{
    private void _refresh_equipment_melee_selection() =>
        ApplyEquipmentMeleeSelection(
            _runtime_proxy?.GetSelectedEquipmentMeleeSelection()
                ?? BattleEquipmentMeleeSelectionSnapshot.Empty,
            _equipment_melee_status
        );

    internal void ApplyEquipmentMeleeSelectionForTest(
        BattleEquipmentMeleeSelectionSnapshot selection,
        BattleHudEquipmentMeleeStatusSnapshot status
    ) => ApplyEquipmentMeleeSelection(selection, status);

    private void ApplyEquipmentMeleeSelection(
        BattleEquipmentMeleeSelectionSnapshot selection,
        BattleHudEquipmentMeleeStatusSnapshot status
    ) => _castModifierStripPresenter?.ApplyMeleeSelection(selection, status);
}
