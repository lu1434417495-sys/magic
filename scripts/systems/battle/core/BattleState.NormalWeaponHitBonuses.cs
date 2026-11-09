using System.Collections.Generic;
using Godot;

internal readonly record struct BattleNormalWeaponHitBonusKey(StringName WearerUnitId, StringName ProfileId);

public partial class BattleState
{
    private readonly Dictionary<BattleNormalWeaponHitBonusKey, int> _normalWeaponHitBonuses = new();

    internal bool TryConsumeNormalWeaponHitBonus(BattleNormalWeaponHitBonusKey key, int activation)
    {
        if (activation <= 0 || (_normalWeaponHitBonuses.TryGetValue(key, out int used) && used == activation)) return false;
        _normalWeaponHitBonuses[key] = activation;
        return true;
    }

    internal Dictionary<BattleNormalWeaponHitBonusKey, int> CaptureNormalWeaponHitBonuses() => new(_normalWeaponHitBonuses);
    internal void RestoreNormalWeaponHitBonuses(IReadOnlyDictionary<BattleNormalWeaponHitBonusKey, int> values)
    {
        _normalWeaponHitBonuses.Clear();
        if (values == null) return;
        foreach (var pair in values) _normalWeaponHitBonuses.Add(pair.Key, pair.Value);
    }
}
