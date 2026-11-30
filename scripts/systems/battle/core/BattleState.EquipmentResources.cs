using System.Collections.Generic;
using Godot;

internal readonly record struct BattleEquipmentResourceKey(StringName WearerUnitId, StringName GearSetId, StringName PoolId);

public partial class BattleState
{
    private readonly Dictionary<BattleEquipmentResourceKey, BattleEquipmentResourceState> _equipmentResources = new();

    private sealed class EquipmentResourceStateComponent : IBattleStateComponent
    {
        private readonly BattleState _owner;
        public EquipmentResourceStateComponent(BattleState owner) => _owner = owner;
        public string ComponentKey => "equipment_resources";
        public void CloneForPreview(BattleState targetState) => targetState?.CopyEquipmentResourceComponentFrom(_owner);
        public void ClearForBattleReset()
        {
            _owner.ClearEquipmentResources();
            _owner.RestoreNormalWeaponHitBonuses(null);
        }
        public object CaptureMutationStableValue() => _owner.CaptureEquipmentResourcePlainSnapshot();
    }

    private void CopyEquipmentResourceComponentFrom(BattleState source)
    {
        RestoreEquipmentResources(source.CaptureEquipmentResources());
        EquipmentResourceBindings = source.EquipmentResourceBindings;
        RestoreNormalWeaponHitBonuses(source.CaptureNormalWeaponHitBonuses());
    }

    internal BattleEquipmentResourceState GetOrCreateEquipmentResource(BattleEquipmentResourceKey key)
    {
        if (!_equipmentResources.TryGetValue(key, out var state))
            _equipmentResources.Add(key, state = new BattleEquipmentResourceState());
        return state;
    }

    internal bool TryGetEquipmentResource(BattleEquipmentResourceKey key, out BattleEquipmentResourceState state) =>
        _equipmentResources.TryGetValue(key, out state);

    internal Dictionary<BattleEquipmentResourceKey, BattleEquipmentResourceState> CaptureEquipmentResources()
    {
        var snapshot = new Dictionary<BattleEquipmentResourceKey, BattleEquipmentResourceState>();
        foreach (var pair in _equipmentResources) snapshot.Add(pair.Key, pair.Value.Clone());
        return snapshot;
    }

    internal void RestoreEquipmentResources(IReadOnlyDictionary<BattleEquipmentResourceKey, BattleEquipmentResourceState> snapshot)
    {
        _equipmentResources.Clear();
        if (snapshot == null) return;
        foreach (var pair in snapshot) _equipmentResources.Add(pair.Key, pair.Value.Clone());
    }

    internal void ClearEquipmentResources() => _equipmentResources.Clear();
}
