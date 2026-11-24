using System;
using System.Linq;

public sealed partial class BattleRuntimeModule
{
    private BattleEquipmentRitualRuntime _equipmentRitualRuntime;
    private BattleState _equipmentRitualBattleState;

    internal BattleEquipmentRitualRuntime GetEquipmentRitualRuntime()
    {
        if (_state == null) return null;
        if (_equipmentRitualRuntime == null || !ReferenceEquals(_equipmentRitualBattleState, _state))
        {
            _equipmentRitualBattleState = _state;
            _equipmentRitualRuntime = new BattleEquipmentRitualRuntime(_state, Concealment,
                RemoveSummonedUnitFromBattle,
                (owner, instanceId, bindingId) =>
                    _equipment_ability_runtime_service?.CollectActiveBindings(owner)
                        .Any(active => active.Source.SourceEquipmentInstanceId == instanceId
                            && active.Binding.BindingId == bindingId) == true);
        }
        return _equipmentRitualRuntime;
    }

    internal void SettleEquipmentRitualsForBattleEnd()
    {
        using var batch = new BattleEventBatch();
        GetEquipmentRitualRuntime()?.Refresh(batch, battleEnding: true);
    }
}
