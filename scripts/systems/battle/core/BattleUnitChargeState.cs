using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleUnitChargeState
{
    private HashSet<StringName> _atWillIdentitySkillIds = new();
    private BattleStringNameIntMap _perBattleCharges = new();
    private BattleStringNameIntMap _perTurnCharges = new();
    private BattleStringNameIntMap _perTurnChargeLimits = new();
    private BattleStringNameIntMap _fumbleProtectionUsed = new();

    internal void AddAtWillIdentitySkill(StringName skillId)
    {
        if (IsEmpty(skillId))
            return;
        _atWillIdentitySkillIds ??= new HashSet<StringName>();
        _atWillIdentitySkillIds.Add(skillId);
    }

    internal bool HasAtWillIdentitySkill(StringName skillId) =>
        !IsEmpty(skillId)
        && _atWillIdentitySkillIds != null
        && _atWillIdentitySkillIds.Contains(skillId);

    internal void ClearAtWillIdentitySkills()
    {
        _atWillIdentitySkillIds ??= new HashSet<StringName>();
        _atWillIdentitySkillIds.Clear();
    }

    internal List<StringName> SnapshotAtWillIdentitySkillIds()
    {
        var result = new List<StringName>();
        if (_atWillIdentitySkillIds == null)
            return result;

        result.AddRange(_atWillIdentitySkillIds);
        result.Sort(CompareStringNames);
        return result;
    }

    internal int GetPerBattle(StringName chargeKey, int fallback = 0) =>
        Get(_perBattleCharges, chargeKey, fallback);

    internal bool HasPerBattle(StringName chargeKey) =>
        Contains(_perBattleCharges, chargeKey);

    internal void SetPerBattle(StringName chargeKey, int value) =>
        Put(ref _perBattleCharges, chargeKey, value);

    internal bool RemovePerBattle(StringName chargeKey) =>
        Remove(_perBattleCharges, chargeKey);

    internal int GetPerTurn(StringName chargeKey, int fallback = 0) =>
        Get(_perTurnCharges, chargeKey, fallback);

    internal bool HasPerTurn(StringName chargeKey) =>
        Contains(_perTurnCharges, chargeKey);

    internal void SetPerTurn(StringName chargeKey, int value) =>
        Put(ref _perTurnCharges, chargeKey, value);

    internal int GetPerTurnLimit(StringName chargeKey, int fallback = 0) =>
        Get(_perTurnChargeLimits, chargeKey, fallback);

    internal bool HasPerTurnLimit(StringName chargeKey) =>
        Contains(_perTurnChargeLimits, chargeKey);

    internal void SetPerTurnLimit(StringName chargeKey, int value) =>
        Put(ref _perTurnChargeLimits, chargeKey, value);

    internal bool RemovePerTurnAndLimit(StringName chargeKey)
    {
        bool changed = Remove(_perTurnCharges, chargeKey);
        changed |= Remove(_perTurnChargeLimits, chargeKey);
        return changed;
    }

    internal int GetFumbleProtectionUsed(StringName skillId, int fallback = 0) =>
        Get(_fumbleProtectionUsed, skillId, fallback);

    internal void SetFumbleProtectionUsed(StringName skillId, int value) =>
        Put(ref _fumbleProtectionUsed, skillId, value);

    internal Dictionary<StringName, int> SnapshotPerBattle() =>
        Snapshot(_perBattleCharges);

    internal void AppendPerBattleCharges(BattlePreviewSignatureWriter writer)
    {
        if (_perBattleCharges == null)
        {
            writer.BeginMap();
            writer.EndMap();
            return;
        }
        writer.AppendNameMap(_perBattleCharges.GetStructEnumerator(), static (w, value) => w.Append(value));
    }

    internal Dictionary<StringName, int> SnapshotPerTurn() =>
        Snapshot(_perTurnCharges);

    internal Dictionary<StringName, int> SnapshotPerTurnLimits() =>
        Snapshot(_perTurnChargeLimits);

    internal Dictionary<StringName, int> SnapshotFumbleProtectionUsed() =>
        Snapshot(_fumbleProtectionUsed);

    internal void ResetPerTurn()
    {
        _perTurnCharges ??= new BattleStringNameIntMap();
        _perTurnCharges.Clear();
        foreach (KeyValuePair<StringName, int> entry in SnapshotPerTurnLimits())
        {
            if (IsEmpty(entry.Key) || entry.Value <= 0)
                continue;
            _perTurnCharges.Put(entry.Key, entry.Value);
        }
    }

    internal BattleUnitChargeState DuplicateState() =>
        new()
        {
            _atWillIdentitySkillIds =
                _atWillIdentitySkillIds == null
                    ? new HashSet<StringName>()
                    : new HashSet<StringName>(_atWillIdentitySkillIds),
            _perBattleCharges = _perBattleCharges?.Clone() ?? new BattleStringNameIntMap(),
            _perTurnCharges = _perTurnCharges?.Clone() ?? new BattleStringNameIntMap(),
            _perTurnChargeLimits =
                _perTurnChargeLimits?.Clone() ?? new BattleStringNameIntMap(),
            _fumbleProtectionUsed =
                _fumbleProtectionUsed?.Clone() ?? new BattleStringNameIntMap(),
        };

    internal HashSet<StringName> CaptureAtWillIdentitySkillsForMutationSnapshotExact() =>
        _atWillIdentitySkillIds == null
            ? null
            : new HashSet<StringName>(_atWillIdentitySkillIds);

    internal BattleStringNameIntMap CapturePerBattleForMutationSnapshotExact() =>
        _perBattleCharges?.Clone();

    internal BattleStringNameIntMap CapturePerTurnForMutationSnapshotExact() =>
        _perTurnCharges?.Clone();

    internal BattleStringNameIntMap CapturePerTurnLimitsForMutationSnapshotExact() =>
        _perTurnChargeLimits?.Clone();

    internal BattleStringNameIntMap CaptureFumbleProtectionForMutationSnapshotExact() =>
        _fumbleProtectionUsed?.Clone();

    internal void RestoreAtWillIdentitySkillsForMutationSnapshotExact(
        IReadOnlyCollection<StringName> values
    ) =>
        _atWillIdentitySkillIds = values == null
            ? null
            : new HashSet<StringName>(values);

    internal void RestorePerBattleForMutationSnapshotExact(BattleStringNameIntMap values) =>
        _perBattleCharges = values?.Clone();

    internal void RestorePerTurnForMutationSnapshotExact(BattleStringNameIntMap values) =>
        _perTurnCharges = values?.Clone();

    internal void RestorePerTurnLimitsForMutationSnapshotExact(
        BattleStringNameIntMap values
    ) => _perTurnChargeLimits = values?.Clone();

    internal void RestoreFumbleProtectionForMutationSnapshotExact(
        BattleStringNameIntMap values
    ) => _fumbleProtectionUsed = values?.Clone();

    private static int Get(
        BattleStringNameIntMap source,
        StringName key,
        int fallback
    ) =>
        !IsEmpty(key) && source != null && source.ContainsKey(key)
            ? source.Get(key, fallback)
            : fallback;

    private static bool Contains(BattleStringNameIntMap source, StringName key) =>
        !IsEmpty(key) && source != null && source.ContainsKey(key);

    private static void Put(
        ref BattleStringNameIntMap source,
        StringName key,
        int value
    )
    {
        if (IsEmpty(key))
            return;
        source ??= new BattleStringNameIntMap();
        source.Put(key, Math.Max(value, 0));
    }

    private static bool Remove(BattleStringNameIntMap source, StringName key) =>
        !IsEmpty(key) && source != null && source.Remove(key);

    private static Dictionary<StringName, int> Snapshot(BattleStringNameIntMap source) =>
        source?.ToTypedDictionary() ?? new Dictionary<StringName, int>();

    private static bool IsEmpty(StringName value) =>
        value == default || value == (StringName)"";

    private static int CompareStringNames(StringName left, StringName right) =>
        StringComparer.Ordinal.Compare(left.ToString(), right.ToString());
}
