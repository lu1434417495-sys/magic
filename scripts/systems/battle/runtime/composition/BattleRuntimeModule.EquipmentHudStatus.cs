public sealed partial class BattleRuntimeModule
{
    internal BattleEquipmentRuntimeStatusSnapshot QueryEquipmentRuntimeStatus(
        BattleUnitState unit
    ) =>
        _equipment_ability_runtime_service?.QueryHudStatus(unit)
        ?? BattleEquipmentRuntimeStatusSnapshot.Empty;
}
