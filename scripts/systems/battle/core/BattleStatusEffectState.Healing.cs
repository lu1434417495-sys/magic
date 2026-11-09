using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal readonly record struct BattlePeriodicHealingState(
    BattleHealingOriginKind OriginKind, int Amount, int AppliedAtTu, int ExpiresAtTu)
{
    internal Dictionary<string, object> BuildSnapshotPlain() => new(StringComparer.Ordinal)
    {
        ["origin_kind"] = (int)OriginKind, ["amount"] = Amount,
        ["applied_at_tu"] = AppliedAtTu, ["expires_at_tu"] = ExpiresAtTu,
    };
}

internal readonly record struct BattlePeriodicHealingSuppressionContribution(
    string SourceUnitId, string AbilitySourceKey, int MultiplierPercent, int AppliedAtTu, int ExpiresAtTu)
{
    internal bool IsActive(int currentTu) => AppliedAtTu <= currentTu && currentTu < ExpiresAtTu;
    internal Dictionary<string, object> BuildSnapshotPlain() => new(StringComparer.Ordinal)
    {
        ["source_unit_id"] = SourceUnitId, ["ability_source_key"] = AbilitySourceKey,
        ["multiplier_percent"] = MultiplierPercent,
        ["applied_at_tu"] = AppliedAtTu, ["expires_at_tu"] = ExpiresAtTu,
    };
}

public partial class BattleStatusEffectState
{
    internal BattlePeriodicHealingState? PeriodicHealing { get; set; }
    private readonly List<BattlePeriodicHealingSuppressionContribution> _periodicHealingSuppressions = new();
    internal IReadOnlyList<BattlePeriodicHealingSuppressionContribution> PeriodicHealingSuppressions =>
        _periodicHealingSuppressions.AsReadOnly();

    internal void SetPeriodicHealingSuppression(BattlePeriodicHealingSuppressionContribution value)
    {
        _periodicHealingSuppressions.RemoveAll(existing => existing.SourceUnitId == value.SourceUnitId
            && existing.AbilitySourceKey == value.AbilitySourceKey);
        _periodicHealingSuppressions.Add(value);
        _periodicHealingSuppressions.Sort((left, right) =>
        {
            int comparison = StringComparer.Ordinal.Compare(left.SourceUnitId, right.SourceUnitId);
            return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(left.AbilitySourceKey, right.AbilitySourceKey);
        });
    }

    internal bool RemoveExpiredPeriodicHealingSuppressions(int currentTu) =>
        _periodicHealingSuppressions.RemoveAll(value => value.ExpiresAtTu <= currentTu) > 0;

    internal Dictionary<string, object> BuildHealingSnapshotPlain()
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (PeriodicHealing.HasValue)
            result["periodic_healing"] = PeriodicHealing.Value.BuildSnapshotPlain();
        if (_periodicHealingSuppressions.Count > 0)
        {
            var entries = new List<Dictionary<string, object>>();
            foreach (var contribution in _periodicHealingSuppressions)
                entries.Add(contribution.BuildSnapshotPlain());
            result["periodic_healing_suppressions"] = entries;
        }
        return result;
    }

    private void CopyHealingStateTo(BattleStatusEffectState target)
    {
        target.PeriodicHealing = PeriodicHealing;
        target._periodicHealingSuppressions.AddRange(_periodicHealingSuppressions);
    }

    private static bool TryReadHealingState(GDictionary payload, BattleStatusEffectState target)
    {
        if (payload.ContainsKey("periodic_healing"))
        {
            if (payload["periodic_healing"].VariantType != Variant.Type.Dictionary) return false;
            GDictionary data = payload["periodic_healing"].AsGodotDictionary();
            if (!HasExactHealingFields(data, "origin_kind", "amount", "applied_at_tu", "expires_at_tu")
                || !TryGetStrictInt(data, "origin_kind", out int kind)
                || !BattlePeriodicHealingRules.IsPeriodicOrigin((BattleHealingOriginKind)kind)
                || !TryGetStrictInt(data, "amount", out int amount) || amount <= 0
                || !TryGetStrictInt(data, "applied_at_tu", out int start) || start < 0
                || !TryGetStrictInt(data, "expires_at_tu", out int end) || (end != -1 && end <= start)
                || target.tick_interval_tu <= 0 || target.next_tick_at_tu <= start
                || target.HasSourceContributionsTyped()) return false;
            target.PeriodicHealing = new((BattleHealingOriginKind)kind, amount, start, end);
        }
        if (payload.ContainsKey("periodic_healing_suppressions"))
        {
            if (payload["periodic_healing_suppressions"].VariantType != Variant.Type.Array) return false;
            var entries = payload["periodic_healing_suppressions"].AsGodotArray();
            if (entries.Count == 0 || target.PeriodicHealing.HasValue || target.heal_multiplier_percent.HasValue)
                return false;
            var seen = new HashSet<(string, string)>();
            foreach (Variant raw in entries)
            {
                if (raw.VariantType != Variant.Type.Dictionary) return false;
                GDictionary data = raw.AsGodotDictionary();
                if (!HasExactHealingFields(data, "source_unit_id", "ability_source_key", "multiplier_percent", "applied_at_tu", "expires_at_tu")
                    || !TryGetStringLike(data, "source_unit_id", out string source) || string.IsNullOrWhiteSpace(source)
                    || !TryGetStringLike(data, "ability_source_key", out string key) || string.IsNullOrWhiteSpace(key)
                    || !TryGetStrictInt(data, "multiplier_percent", out int percent) || percent < 0 || percent > 100
                    || !TryReadHealingWindow(data, out int start, out int end)
                    || !seen.Add((source, key))) return false;
                target.SetPeriodicHealingSuppression(new(source, key, percent, start, end));
            }
        }
        return true;
    }

    private static bool TryReadHealingWindow(GDictionary data, out int start, out int end)
    {
        end = 0;
        return TryGetStrictInt(data, "applied_at_tu", out start) && start >= 0
            && TryGetStrictInt(data, "expires_at_tu", out end) && end > start;
    }

    private static bool HasExactHealingFields(GDictionary data, params string[] fields)
    {
        if (data.Count != fields.Length) return false;
        var expected = new HashSet<string>(fields, StringComparer.Ordinal);
        foreach (Variant key in data.Keys)
            if (key.VariantType is not Variant.Type.String and not Variant.Type.StringName || !expected.Contains(key.ToString()))
                return false;
        return true;
    }
}
