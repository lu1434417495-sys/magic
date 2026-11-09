using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class BattleState
{
    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> EquipmentResourceBindings { get; set; }
    internal IReadOnlyDictionary<string, object> CaptureEquipmentResourcePlainSnapshot()
    {
        var resources = new List<object>();
        foreach (var pair in CaptureEquipmentResources().OrderBy(p => p.Key.WearerUnitId.ToString(), StringComparer.Ordinal)
            .ThenBy(p => p.Key.GearSetId.ToString(), StringComparer.Ordinal).ThenBy(p => p.Key.PoolId.ToString(), StringComparer.Ordinal))
        {
            var value = pair.Value;
            var cooldowns = value.ActionCooldowns.OrderBy(p => p.Key.ToString(), StringComparer.Ordinal)
                .Select(p => (object)new Dictionary<string, object> { ["action"] = p.Key.ToString(), ["until"] = p.Value }).ToList();
            resources.Add(new Dictionary<string, object>
            {
                ["wearer"] = pair.Key.WearerUnitId.ToString(), ["set"] = pair.Key.GearSetId.ToString(), ["pool"] = pair.Key.PoolId.ToString(),
                ["amount"] = value.Amount, ["initialized"] = value.Initialized, ["next_gain"] = value.NextGainTu,
                ["form_ends"] = value.FormEndsAtTu, ["cooling_ends"] = value.CoolingEndsAtTu, ["cooldowns"] = cooldowns,
            });
        }
        var bonuses = CaptureNormalWeaponHitBonuses().OrderBy(p => p.Key.WearerUnitId.ToString(), StringComparer.Ordinal)
            .ThenBy(p => p.Key.ProfileId.ToString(), StringComparer.Ordinal)
            .Select(p => (object)new Dictionary<string, object>
            { ["wearer"] = p.Key.WearerUnitId.ToString(), ["profile"] = p.Key.ProfileId.ToString(), ["activation"] = p.Value }).ToList();
        return new Dictionary<string, object> { ["resources"] = resources, ["normal_weapon_hit_bonuses"] = bonuses };
    }
}
