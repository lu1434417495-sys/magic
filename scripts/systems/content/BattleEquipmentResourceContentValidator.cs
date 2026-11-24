using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentResourceContentValidator
{
    internal static IReadOnlyList<string> Validate(
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        var errors = new List<string>();
        var pools = new HashSet<(StringName Set, StringName Pool)>();
        foreach (var binding in bindings.Values)
        foreach (var profile in binding.GetProfiles<EquipmentBattleResourceProfileDefinition>())
        {
            if (!gearSets.TryGetValue(profile.GearSetId, out var gearSet))
            {
                errors.Add($"EQA_BATTLE_RESOURCE_GEAR_SET_MISSING: {binding.BindingId} references {profile.GearSetId}");
                continue;
            }
            if (binding.AllowedSourceKinds.Count != 1 || !binding.AllowedSourceKinds.Contains("gear_set_threshold")
                || gearSet.GetThresholdByTraitId(binding.TraitId) == null)
                errors.Add($"EQA_BATTLE_RESOURCE_SOURCE_INVALID: {binding.BindingId} must belong to a threshold of {profile.GearSetId}");
            if (!pools.Add((profile.GearSetId, profile.PoolId)))
                errors.Add($"EQA_BATTLE_RESOURCE_POOL_DUPLICATE: {profile.GearSetId}/{profile.PoolId}");
        }
        return errors;
    }
}
