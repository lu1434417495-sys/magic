using System;
using System.Collections.Generic;
using Godot;

public sealed class EquipmentExplorationModifierSnapshot
{
    public static readonly EquipmentExplorationModifierSnapshot Empty = new();

    public bool HasWeatherForecast { get; init; }
    public IReadOnlyList<AbilityCheckEquipmentBonus> AbilityCheckBonuses { get; init; } =
        Array.Empty<AbilityCheckEquipmentBonus>();
}

internal static class EquipmentExplorationModifierResolver
{
    private static readonly StringName KindAbilityCheckBonus = "ability_check_bonus";
    private static readonly StringName KindWeatherForecast = "weather_forecast";

    internal static EquipmentExplorationModifierSnapshot Resolve(
        BattleEffectiveTraitProjection effectiveTraitProjection,
        EquipmentState equipment,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        IReadOnlyList<BattleEffectiveTraitInstanceReadView> effectiveTraits =
            effectiveTraitProjection?.GetInstancesReadView()
            ?? Array.Empty<BattleEffectiveTraitInstanceReadView>();
        if (
            effectiveTraits.Count == 0
            || equipment == null
            || bindings == null
            || bindings.Count == 0
        )
        {
            return EquipmentExplorationModifierSnapshot.Empty;
        }

        HashSet<StringName> effectiveTraitIds = CollectEffectiveTraitIds(effectiveTraits);
        var bonuses = new List<AbilityCheckEquipmentBonus>();
        var seenModifiers = new HashSet<string>(StringComparer.Ordinal);
        bool hasForecast = false;

        foreach (BattleEffectiveTraitInstanceReadView trait in effectiveTraits)
        {
            if (!trait.IsPresent || trait.TraitId == "")
                continue;
            TraitSourceKind sourceKind = TraitContentRules.ToSourceKind(trait.SourceType);
            if (
                sourceKind != TraitSourceKind.EquipmentFixed
                && sourceKind != TraitSourceKind.EquipmentRoll
                && sourceKind != TraitSourceKind.GearSetThreshold
            )
            {
                continue;
            }

            if (
                !TryFindEquipmentEntry(
                    equipment,
                    trait.SourceId,
                    out StringName entrySlotId,
                    out EquipmentEntryState entry
                )
            )
            {
                continue;
            }
            ItemDefinition item = ResolveItem(entry.item_id, itemDefinitions);
            if (
                !EquipmentRules.IsActiveEquipmentEntry(
                    entrySlotId,
                    equipment,
                    entry,
                    item
                )
            )
            {
                continue;
            }
            IReadOnlyList<EquipmentAbilityBindingDefinition> matched =
                EquipmentAbilityBindingMatcher.FindBindings(
                    bindings.Values,
                    trait.TraitId,
                    sourceKind,
                    GetTraitCategories(trait.TraitId, traitDefinitions),
                    item
                );
            foreach (EquipmentAbilityBindingDefinition binding in matched)
            {
                if (binding == null || !HasRequiredEffectiveTraits(binding, effectiveTraitIds))
                    continue;
                foreach (
                    EquipmentExplorationModifierDefinition modifier in
                    binding.GetProfiles<EquipmentExplorationModifierDefinition>()
                    ?? Array.Empty<EquipmentExplorationModifierDefinition>()
                )
                {
                    if (modifier == null || modifier.ModifierId == "")
                        continue;
                    string uniqueKey = string.Concat(
                        entry.instance_id.ToString(),
                        "\u001f",
                        binding.BindingId.ToString(),
                        "\u001f",
                        modifier.ModifierId.ToString()
                    );
                    if (!seenModifiers.Add(uniqueKey))
                        continue;
                    if (modifier.Kind == KindWeatherForecast)
                    {
                        hasForecast = true;
                        continue;
                    }
                    if (modifier.Kind != KindAbilityCheckBonus)
                        continue;
                    AbilityCheckKind checkKind = AbilityCheckService.Parse(modifier.CheckKind);
                    if (checkKind == AbilityCheckKind.Unknown || modifier.Bonus == 0)
                        continue;
                    bonuses.Add(
                        new AbilityCheckEquipmentBonus
                        {
                            ModifierId = modifier.ModifierId,
                            BindingId = binding.BindingId,
                            SourceEquipmentInstanceId = entry.instance_id,
                            CheckKind = checkKind,
                            Bonus = modifier.Bonus,
                            EnvironmentTag = modifier.EnvironmentTag,
                            ReplacementGroupId = modifier.ReplacementGroupId,
                            RequiredTargetCreatureTag = modifier.RequiredTargetCreatureTag,
                        }
                    );
                }
            }
        }

        bonuses.Sort(
            (left, right) =>
            {
                int kind = left.CheckKind.CompareTo(right.CheckKind);
                if (kind != 0)
                    return kind;
                int binding = string.CompareOrdinal(
                    left.BindingId.ToString(),
                    right.BindingId.ToString()
                );
                return binding != 0
                    ? binding
                    : string.CompareOrdinal(
                        left.ModifierId.ToString(),
                        right.ModifierId.ToString()
                    );
            }
        );
        return new EquipmentExplorationModifierSnapshot
        {
            HasWeatherForecast = hasForecast,
            AbilityCheckBonuses = bonuses.Count == 0
                ? Array.Empty<AbilityCheckEquipmentBonus>()
                : bonuses.AsReadOnly(),
        };
    }

    private static HashSet<StringName> CollectEffectiveTraitIds(
        IReadOnlyList<BattleEffectiveTraitInstanceReadView> traits
    )
    {
        var result = new HashSet<StringName>();
        foreach (BattleEffectiveTraitInstanceReadView trait in traits)
            if (trait.IsPresent && trait.TraitId != "")
                result.Add(trait.TraitId);
        return result;
    }

    private static bool HasRequiredEffectiveTraits(
        EquipmentAbilityBindingDefinition binding,
        IReadOnlySet<StringName> effectiveTraitIds
    )
    {
        foreach (StringName required in binding.RequiredEffectiveTraitIds)
            if (!effectiveTraitIds.Contains(required))
                return false;
        foreach (StringName excluded in binding.ExcludedEffectiveTraitIds)
            if (effectiveTraitIds.Contains(excluded))
                return false;
        return true;
    }

    private static bool TryFindEquipmentEntry(
        EquipmentState equipment,
        StringName instanceId,
        out StringName entrySlotId,
        out EquipmentEntryState entry
    )
    {
        entrySlotId = "";
        entry = null;
        StringName normalized = ProgressionDataUtils.to_string_name(instanceId);
        if (equipment == null || normalized == "")
            return false;
        foreach (StringName slotId in equipment.GetEntrySlotIdsTyped())
        {
            EquipmentEntryState candidate = equipment.GetEntry(slotId);
            if (candidate != null && !candidate.IsEmpty() && candidate.instance_id == normalized)
            {
                entrySlotId = slotId;
                entry = candidate;
                return true;
            }
        }
        return false;
    }

    private static ItemDefinition ResolveItem(
        StringName itemId,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    ) =>
        itemDefinitions != null
        && itemDefinitions.TryGetValue(
            ProgressionDataUtils.to_string_name(itemId),
            out ItemDefinition item
        )
            ? item
            : null;

    private static IReadOnlySet<StringName> GetTraitCategories(
        StringName traitId,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions
    )
    {
        if (
            traitDefinitions == null
            || !traitDefinitions.TryGetValue(
                ProgressionDataUtils.to_string_name(traitId),
                out TraitDefinition definition
            )
            || definition == null
        )
        {
            return EquipmentAbilityReadOnlySet<StringName>.Empty;
        }
        return new HashSet<StringName>(definition.Categories);
    }
}
