using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum BattleEquipmentUsageOwnerKind
{
    EquipmentInstance = 0,
    GearSetBattle,
}

internal readonly record struct BattleEquipmentUsageOwnerKey(
    BattleEquipmentUsageOwnerKind Kind,
    StringName PrimaryId,
    StringName SecondaryId
)
{
    internal static BattleEquipmentUsageOwnerKey EquipmentInstance(StringName instanceId) =>
        new(BattleEquipmentUsageOwnerKind.EquipmentInstance, instanceId, "");

    internal static BattleEquipmentUsageOwnerKey GearSetBattle(
        StringName wearerUnitId,
        StringName gearSetId
    ) => new(BattleEquipmentUsageOwnerKind.GearSetBattle, wearerUnitId, gearSetId);

    internal bool IsValid =>
        PrimaryId != ""
        && (
            Kind == BattleEquipmentUsageOwnerKind.EquipmentInstance
                ? SecondaryId == ""
                : Kind == BattleEquipmentUsageOwnerKind.GearSetBattle
                    && SecondaryId != ""
        );

    internal string StableKey => Kind switch
    {
        BattleEquipmentUsageOwnerKind.EquipmentInstance =>
            $"equipment_instance:{PrimaryId}",
        BattleEquipmentUsageOwnerKind.GearSetBattle =>
            $"gear_set_battle:{PrimaryId}:{SecondaryId}",
        _ => "",
    };
}

internal readonly record struct BattleEquipmentPeriodUsageKey(
    BattleEquipmentUsageOwnerKey Owner,
    StringName UsageId
);

internal readonly record struct BattleEquipmentPeriodUsageSnapshot(
    BattleEquipmentPeriodUsageKey Key,
    int UsedCount,
    int CooldownUntilTu
);

internal sealed class BattleEquipmentPeriodUsageState
{
    internal int UsedCount;
    internal int CooldownUntilTu;
}

public partial class BattleState
{
    // Battle allowances use an explicit owner contract. Instance-owned entries preserve
    // legacy transfer semantics; opted-in set entries follow the wearer/set identity.
    // The lifetime is exactly this battle; detached preview states own independent copies.
    private readonly Dictionary<BattleEquipmentPeriodUsageKey, BattleEquipmentPeriodUsageState>
        _equipmentPeriodUses = new();

    private sealed class EquipmentPeriodUsageStateComponent : IBattleStateComponent
    {
        private readonly BattleState _owner;
        public EquipmentPeriodUsageStateComponent(BattleState owner) => _owner = owner;
        public string ComponentKey => "equipment_period_uses";
        public void CloneForPreview(BattleState targetState) => targetState?.CopyEquipmentPeriodUsesFrom(_owner);
        public void ClearForBattleReset() => _owner.ClearEquipmentPeriodUses();
        public object CaptureMutationStableValue() => _owner.CaptureEquipmentPeriodUses();
    }

    internal int GetEquipmentPeriodUses(StringName instanceId, StringName usageId) =>
        GetEquipmentPeriodUses(
            BattleEquipmentUsageOwnerKey.EquipmentInstance(instanceId),
            usageId
        );

    internal int GetEquipmentPeriodUses(
        BattleEquipmentUsageOwnerKey owner,
        StringName usageId
    ) =>
        _equipmentPeriodUses.TryGetValue(new(owner, usageId), out var state)
            ? state.UsedCount
            : 0;

    internal int GetEquipmentPeriodCooldownUntilTu(
        BattleEquipmentUsageOwnerKey owner,
        StringName usageId
    ) =>
        _equipmentPeriodUses.TryGetValue(new(owner, usageId), out var state)
            ? state.CooldownUntilTu
            : 0;

    internal int GetEquipmentPeriodCooldownRemainingTu(
        BattleEquipmentUsageOwnerKey owner,
        StringName usageId,
        int currentTu
    ) => Math.Max(GetEquipmentPeriodCooldownUntilTu(owner, usageId) - currentTu, 0);

    internal bool TryCommitEquipmentPeriodUse(
        StringName instanceId,
        StringName usageId,
        int maximum
    )
        => TryCommitEquipmentPeriodUse(
            BattleEquipmentUsageOwnerKey.EquipmentInstance(instanceId),
            usageId,
            maximum,
            0,
            0
        );

    internal bool TryCommitEquipmentPeriodUse(
        BattleEquipmentUsageOwnerKey owner,
        StringName usageId,
        int maximum,
        int currentTu,
        int cooldownTu
    )
    {
        if (
            !owner.IsValid
            || usageId == ""
            || maximum <= 0
            || currentTu < 0
            || cooldownTu < 0
        )
            return false;
        var key = new BattleEquipmentPeriodUsageKey(owner, usageId);
        _equipmentPeriodUses.TryGetValue(key, out BattleEquipmentPeriodUsageState state);
        state ??= new BattleEquipmentPeriodUsageState();
        if (state.UsedCount >= maximum || state.CooldownUntilTu > currentTu)
            return false;
        state.UsedCount += 1;
        state.CooldownUntilTu = cooldownTu == 0
            ? state.CooldownUntilTu
            : checked(currentTu + cooldownTu);
        _equipmentPeriodUses[key] = state;
        return true;
    }

    internal IReadOnlyList<BattleEquipmentPeriodUsageSnapshot> CaptureEquipmentPeriodUses()
    {
        var result = new List<BattleEquipmentPeriodUsageSnapshot>();
        foreach (var entry in _equipmentPeriodUses)
            result.Add(new(entry.Key, entry.Value.UsedCount, entry.Value.CooldownUntilTu));
        result.Sort((a, b) =>
        {
            int order = string.CompareOrdinal(a.Key.Owner.StableKey, b.Key.Owner.StableKey);
            return order != 0
                ? order
                : string.CompareOrdinal(
                    a.Key.UsageId.ToString(),
                    b.Key.UsageId.ToString()
                );
        });
        return result.AsReadOnly();
    }

    internal void CopyEquipmentPeriodUsesFrom(BattleState source)
    {
        _equipmentPeriodUses.Clear();
        if (source == null)
            return;
        foreach (var entry in source._equipmentPeriodUses)
            _equipmentPeriodUses.Add(
                entry.Key,
                new BattleEquipmentPeriodUsageState
                {
                    UsedCount = entry.Value.UsedCount,
                    CooldownUntilTu = entry.Value.CooldownUntilTu,
                }
            );
    }

    internal void ClearEquipmentPeriodUses() => _equipmentPeriodUses.Clear();

    internal void RestoreEquipmentUsageForTemporarySkillTransaction(
        Func<BattleEquipmentUsageOwnerKey, bool> owns,
        IReadOnlyList<BattleEquipmentPeriodUsageSnapshot> snapshot)
    {
        foreach (var key in _equipmentPeriodUses.Keys.Where(key => owns(key.Owner)).ToArray())
            _equipmentPeriodUses.Remove(key);
        foreach (var item in snapshot)
            _equipmentPeriodUses.Add(item.Key, new BattleEquipmentPeriodUsageState
            { UsedCount = item.UsedCount, CooldownUntilTu = item.CooldownUntilTu });
    }
}
