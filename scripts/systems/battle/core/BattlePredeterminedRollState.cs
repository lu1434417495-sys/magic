using System;
using System.Collections.Generic;
using Godot;

public enum PredeterminedCheckKind { Attack, SavingThrow }

public sealed record BattlePredeterminedRollSelection(string OptionId, PredeterminedCheckKind CheckKind);

public sealed record BattlePredeterminedRollOption(
    string OptionId, string DisplayName, int NaturalRoll, bool IsAvailable,
    string UnavailableReason, bool AllowEnemySave)
{
    public int Range { get; init; }
    public int DurationTu { get; init; }
    public int RemainingUses { get; init; }
}

public sealed record BattlePredeterminedRollPreparation(
    long GrantId, PredeterminedCheckKind CheckKind, int NaturalRoll,
    StringName SourceUnitId, StringName TargetUnitId, string OptionId,
    int ExpiresAtTu, int MpRecovery)
{
    internal Dictionary<string, object> ToPlainSnapshot() => new()
    {
        ["grant_id"] = GrantId, ["check_kind"] = (int)CheckKind,
        ["natural_roll"] = NaturalRoll, ["source_unit_id"] = SourceUnitId.ToString(),
        ["target_unit_id"] = TargetUnitId.ToString(), ["option_id"] = OptionId,
        ["expires_at_tu"] = ExpiresAtTu, ["mp_recovery"] = MpRecovery,
    };
}

public sealed class BattleUnitPredeterminedRollState : IBattleUnitStateComponent
{
    private readonly Dictionary<PredeterminedCheckKind, BattlePredeterminedRollPreparation> _preparations = new();
    string IBattleUnitStateComponent.ComponentKey => "predetermined_rolls";
    bool IBattleUnitStateComponent.ClearOnDeath => true;
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.PredeterminedRolls = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() => Clear();
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();
    public BattlePredeterminedRollPreparation Get(PredeterminedCheckKind kind) =>
        _preparations.TryGetValue(kind, out var value) ? value : null;
    internal void Set(BattlePredeterminedRollPreparation value) => _preparations[value.CheckKind] = value;
    internal bool Remove(PredeterminedCheckKind kind) => _preparations.Remove(kind);
    public void Clear() => _preparations.Clear();
    internal BattleUnitPredeterminedRollState Clone()
    {
        var copy = new BattleUnitPredeterminedRollState();
        foreach (var pair in _preparations) copy._preparations.Add(pair.Key, pair.Value);
        return copy;
    }
    internal List<object> ToPlainSnapshot()
    {
        var result = new List<object>();
        foreach (PredeterminedCheckKind kind in Enum.GetValues<PredeterminedCheckKind>())
            if (Get(kind) is { } preparation) result.Add(preparation.ToPlainSnapshot());
        return result;
    }
}

public sealed class BattlePredeterminedRollState : IBattleStateComponent
{
    string IBattleStateComponent.ComponentKey => "predetermined_rolls";
    void IBattleStateComponent.CloneForPreview(BattleState targetState) => targetState?.CopyPredeterminedRollsFrom(this);
    void IBattleStateComponent.ClearForBattleReset() => Clear();
    object IBattleStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    private sealed class Slot
    {
        internal int NaturalRoll;
        internal bool Enabled;
        internal bool Assigned;
        internal Slot Clone() => new() { NaturalRoll = NaturalRoll, Enabled = Enabled, Assigned = Assigned };
    }
    private sealed class Pool
    {
        internal bool Enabled;
        internal readonly Dictionary<StringName, Slot> Slots = new();
        internal Pool Clone()
        {
            var copy = new Pool { Enabled = Enabled };
            foreach (var pair in Slots) copy.Slots.Add(pair.Key, pair.Value.Clone());
            return copy;
        }
    }
    private readonly record struct PoolKey(StringName WearerId, StringName GearSetId, StringName PoolId);
    private readonly Dictionary<PoolKey, Pool> _pools = new();
    private readonly Dictionary<StringName, long> _activations = new();
    private readonly Dictionary<StringName, long> _preparedActivations = new();
    private readonly HashSet<long> _consumed = new();
    private readonly HashSet<long> _redeemed = new();
    private readonly HashSet<StringName> _changedUnitIds = new();
    private long _nextGrantId = 1;
    public bool InitialRosterCaptured { get; private set; }
    public void SealInitialRoster() => InitialRosterCaptured = true;

    public long BeginNormalActivation(StringName unitId)
    {
        long next = checked(GetNormalActivation(unitId) + 1);
        _activations[unitId] = next;
        return next;
    }
    public long GetNormalActivation(StringName unitId) => _activations.GetValueOrDefault(unitId);
    public bool HasPreparationAvailable(StringName unitId) =>
        GetNormalActivation(unitId) > 0 && _preparedActivations.GetValueOrDefault(unitId) != GetNormalActivation(unitId);
    public bool HasPool(StringName wearerId, StringName gearSetId, StringName poolId) =>
        _pools.ContainsKey(new(wearerId, gearSetId, poolId));
    public void DisablePools(StringName wearerId)
    {
        foreach (var pair in _pools)
            if (pair.Key.WearerId == wearerId)
            {
                pair.Value.Enabled = false;
                foreach (Slot slot in pair.Value.Slots.Values) slot.Enabled = false;
            }
    }
    public bool InitializePool(StringName wearerId, StringName gearSetId, StringName poolId,
        IReadOnlyList<EquipmentPredeterminedRollSlotDefinition> slots)
    {
        var key = new PoolKey(wearerId, gearSetId, poolId);
        if (InitialRosterCaptured || _pools.ContainsKey(key)) return false;
        _pools.Add(key, new Pool());
        SynchronizePool(wearerId, gearSetId, poolId, slots, true);
        return true;
    }
    public void SynchronizePool(StringName wearerId, StringName gearSetId, StringName poolId,
        IReadOnlyList<EquipmentPredeterminedRollSlotDefinition> slots, bool enabled)
    {
        if (!_pools.TryGetValue(new(wearerId, gearSetId, poolId), out Pool pool)) return;
        pool.Enabled = enabled;
        foreach (Slot slot in pool.Slots.Values) slot.Enabled = false;
        foreach (var definition in slots ?? Array.Empty<EquipmentPredeterminedRollSlotDefinition>())
        {
            if (!pool.Slots.TryGetValue(definition.SlotId, out Slot slot))
                pool.Slots.Add(definition.SlotId, slot = new Slot());
            slot.NaturalRoll = definition.NaturalRoll;
            slot.Enabled = enabled;
        }
    }
    public static string PoolOptionId(StringName wearerId, StringName gearSetId, StringName poolId, StringName slotId) =>
        $"pool:{wearerId}:{gearSetId}:{poolId}:{slotId}";
    public IReadOnlyList<BattlePredeterminedRollOption> GetPoolOptions(StringName wearerId,
        StringName gearSetId, StringName poolId, string displayName, bool allowEnemySave, int range, int durationTu)
    {
        var result = new List<BattlePredeterminedRollOption>();
        if (!_pools.TryGetValue(new(wearerId, gearSetId, poolId), out Pool pool)) return result;
        foreach (var pair in pool.Slots)
        {
            Slot slot = pair.Value;
            string reason = slot.Assigned ? "predetermined_slot_spent" : !pool.Enabled || !slot.Enabled ? "predetermined_source_unavailable" : "";
            result.Add(new(PoolOptionId(wearerId, gearSetId, poolId, pair.Key), displayName,
                slot.NaturalRoll, reason.Length == 0, reason, allowEnemySave)
                { Range = range, DurationTu = durationTu, RemainingUses = slot.Assigned ? 0 : 1 });
        }
        return result.AsReadOnly();
    }
    internal bool TryGetAssignableSlot(StringName wearerId, StringName gearSetId, StringName poolId,
        StringName slotId, int naturalRoll) =>
        _pools.TryGetValue(new(wearerId, gearSetId, poolId), out Pool pool) && pool.Enabled
        && pool.Slots.TryGetValue(slotId, out Slot slot) && slot.Enabled && !slot.Assigned && slot.NaturalRoll == naturalRoll;
    internal long CommitAssignment(StringName wearerId, StringName gearSetId, StringName poolId, StringName slotId, long activation)
    {
        if (poolId != "") _pools[new(wearerId, gearSetId, poolId)].Slots[slotId].Assigned = true;
        _preparedActivations[wearerId] = activation;
        return _nextGrantId++;
    }
    internal bool TryConsume(long grantId) => !_redeemed.Contains(grantId) && _consumed.Add(grantId);
    internal bool TryRedeem(long grantId) => _consumed.Contains(grantId) && _redeemed.Add(grantId);
    internal void MarkChangedUnit(StringName unitId) => _changedUnitIds.Add(unitId);
    internal IReadOnlyList<StringName> DrainChangedUnitIds()
    {
        var result = new List<StringName>(_changedUnitIds);
        result.Sort((left, right) => string.CompareOrdinal(left.ToString(), right.ToString()));
        _changedUnitIds.Clear();
        return result;
    }
    public void Clear()
    {
        _pools.Clear(); _activations.Clear(); _preparedActivations.Clear(); _consumed.Clear(); _redeemed.Clear(); _nextGrantId = 1;
        InitialRosterCaptured = false;
        _changedUnitIds.Clear();
    }
    internal BattlePredeterminedRollState Clone()
    {
        var copy = new BattlePredeterminedRollState { _nextGrantId = _nextGrantId, InitialRosterCaptured = InitialRosterCaptured };
        foreach (var pair in _pools) copy._pools.Add(pair.Key, pair.Value.Clone());
        foreach (var pair in _activations) copy._activations.Add(pair.Key, pair.Value);
        foreach (var pair in _preparedActivations) copy._preparedActivations.Add(pair.Key, pair.Value);
        copy._consumed.UnionWith(_consumed); copy._redeemed.UnionWith(_redeemed);
        copy._changedUnitIds.UnionWith(_changedUnitIds);
        return copy;
    }
    internal Dictionary<string, object> ToPlainSnapshot()
    {
        var pools = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var pair in _pools)
        {
            var slots = new SortedDictionary<string, object>(StringComparer.Ordinal);
            foreach (var entry in pair.Value.Slots)
                slots[entry.Key.ToString()] = new Dictionary<string, object>
                { ["natural_roll"] = entry.Value.NaturalRoll, ["enabled"] = entry.Value.Enabled, ["assigned"] = entry.Value.Assigned };
            pools[$"{pair.Key.WearerId}:{pair.Key.GearSetId}:{pair.Key.PoolId}"] =
                new Dictionary<string, object> { ["enabled"] = pair.Value.Enabled, ["slots"] = slots };
        }
        var activations = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var pair in _activations) activations[pair.Key.ToString()] = pair.Value;
        var prepared = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var pair in _preparedActivations) prepared[pair.Key.ToString()] = pair.Value;
        var consumed = new List<long>(_consumed); consumed.Sort();
        var redeemed = new List<long>(_redeemed); redeemed.Sort();
        var changed = new List<string>();
        foreach (StringName unitId in _changedUnitIds) changed.Add(unitId.ToString());
        changed.Sort(StringComparer.Ordinal);
        return new() { ["initial_roster_captured"] = InitialRosterCaptured, ["pools"] = pools, ["activations"] = activations, ["prepared"] = prepared,
            ["next_grant_id"] = _nextGrantId, ["consumed"] = consumed, ["redeemed"] = redeemed, ["changed_unit_ids"] = changed };
    }
}

public partial class BattleUnitState
{
    public BattleUnitPredeterminedRollState PredeterminedRolls { get; internal set; } = new();
}
