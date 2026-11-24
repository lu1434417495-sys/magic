using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentAbilityProjectionResult
{
    internal BattleEquipmentAbilityProjectionResult(
        IReadOnlyList<BattleEquipmentAbilitySourceState> sources,
        IReadOnlyList<BattleTemporalProgressModifierState>
            temporalProgressModifiers,
        IReadOnlyList<BattleCognitionCeilingModifierState>
            cognitionCeilingModifiers
    )
    {
        Sources =
            sources
            ?? Array.Empty<
                BattleEquipmentAbilitySourceState
            >();
        TemporalProgressModifiers =
            temporalProgressModifiers
            ?? Array.Empty<
                BattleTemporalProgressModifierState
            >();
        CognitionCeilingModifiers =
            cognitionCeilingModifiers
            ?? Array.Empty<
                BattleCognitionCeilingModifierState
            >();
    }

    internal IReadOnlyList<BattleEquipmentAbilitySourceState>
        Sources { get; }

    internal IReadOnlyList<BattleTemporalProgressModifierState>
        TemporalProgressModifiers { get; }
    internal IReadOnlyList<BattleCognitionCeilingModifierState>
        CognitionCeilingModifiers { get; }
}

internal static class BattleEquipmentAbilityProjectionService
{
    internal static BattleEquipmentAbilityProjectionResult
        ProjectPlayerPersistent(
        BattleUnitState unit,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions = null
    )
    {
        List<BattleEquipmentAbilitySourceState> sources =
            new();
        List<BattleTemporalProgressModifierState>
            temporalProgressModifiers = new();
        List<BattleCognitionCeilingModifierState>
            cognitionCeilingModifiers = new();
        BattleUnitEffectiveTraitReadView effectiveTraits =
            unit?.GetEffectiveTraitsReadViewTyped()
            ?? BattleUnitEffectiveTraitReadView.MissingOwner;
        if (
            unit == null
            || !effectiveTraits.OwnerPresent
            || !effectiveTraits.Instances.IsPresent
            || bindings == null
            || bindings.Count == 0
        )
        {
            return new BattleEquipmentAbilityProjectionResult(
                sources,
                temporalProgressModifiers,
                cognitionCeilingModifiers
            );
        }

        EquipmentState equipmentView = unit.GetEquipmentView();
        HashSet<StringName> effectiveTraitIds = CollectEffectiveTraitIds(
            effectiveTraits.TraitIds
        );
        foreach (
            BattleEffectiveTraitInstanceReadView traitInstance
            in effectiveTraits.Instances
        )
        {
            if (!traitInstance.IsPresent || traitInstance.TraitId == "")
                continue;

            TraitSourceKind traitSourceKind =
                TraitContentRules.ToSourceKind(traitInstance.SourceType);
            if (
                traitSourceKind != TraitSourceKind.EquipmentFixed
                && traitSourceKind != TraitSourceKind.EquipmentRoll
                && traitSourceKind != TraitSourceKind.GearSetThreshold
            )
            {
                continue;
            }

            if (
                !TryFindEquipmentEntryByInstanceId(
                    equipmentView,
                    traitInstance.SourceId,
                    out StringName entrySlotId,
                    out EquipmentEntryState equipmentEntry
                )
            )
            {
                continue;
            }

            ItemDefinition sourceItem = ResolveItemDefinition(
                equipmentEntry.item_id,
                itemDefinitions
            );
            if (
                !EquipmentRules.IsActiveEquipmentEntry(
                    entrySlotId,
                    equipmentView,
                    equipmentEntry,
                    sourceItem
                )
            )
            {
                continue;
            }
            IReadOnlyList<EquipmentAbilityBindingDefinition> matchedBindings =
                FilterByRequiredEffectiveTraits(
                    EquipmentAbilityBindingMatcher.FindBindings(
                        bindings.Values,
                        traitInstance.TraitId,
                        traitSourceKind,
                        GetTraitCategories(traitInstance.TraitId, traitDefs),
                        sourceItem
                    ),
                    effectiveTraitIds
                );
            if (matchedBindings.Count == 0)
                continue;

            sources.Add(
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = traitInstance.EffectiveInstanceKey,
                    EquipmentDefId = equipmentEntry.item_id,
                    SourceEquipmentInstanceId = equipmentEntry.instance_id,
                    GearSetId = traitSourceKind == TraitSourceKind.GearSetThreshold
                        ? ResolveGearSetId(
                            traitInstance.TraitId,
                            sourceItem?.ItemId ?? new StringName(""),
                            gearSetDefinitions
                        )
                        : new StringName(""),
                    SourceKind = traitSourceKind == TraitSourceKind.GearSetThreshold
                        ? EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold
                        : EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = SortedBindingIds(matchedBindings),
                }
            );
            AddTemporalProgressModifiers(
                temporalProgressModifiers,
                matchedBindings,
                equipmentEntry.instance_id
            );
            AddCognitionCeilingModifiers(
                cognitionCeilingModifiers,
                matchedBindings,
                equipmentEntry.instance_id
            );
        }

        return new BattleEquipmentAbilityProjectionResult(
            sources,
            temporalProgressModifiers,
            cognitionCeilingModifiers
        );
    }

    internal static BattleEquipmentAbilityProjectionResult
        ProjectEnemyBattleOnly(
        BattleUnitState unit,
        EnemyTemplateDefinition template,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        List<BattleEquipmentAbilitySourceState> sources =
            new();
        List<BattleTemporalProgressModifierState>
            temporalProgressModifiers = new();
        List<BattleCognitionCeilingModifierState>
            cognitionCeilingModifiers = new();
        if (unit == null || template == null || bindings == null || bindings.Count == 0)
        {
            return new BattleEquipmentAbilityProjectionResult(
                sources,
                temporalProgressModifiers,
                cognitionCeilingModifiers
            );
        }

        var equipmentSources = new List<(ItemDefinition Item, StringName InstanceId)>();
        var equippedItemIds = new HashSet<StringName>();
        EquipmentState equipmentView = unit.GetEquipmentView();
        foreach (StringName entrySlotId in equipmentView?.GetEntrySlotIdsTyped() ?? Array.Empty<StringName>())
        {
            EquipmentEntryState entry = equipmentView.GetEntry(entrySlotId);
            if (entry == null || entry.IsEmpty())
                continue;
            equippedItemIds.Add(entry.item_id);
            ItemDefinition itemDefinition = ResolveItemDefinition(entry.item_id, itemDefinitions);
            if (
                EquipmentRules.IsActiveEquipmentEntry(
                    entrySlotId,
                    equipmentView,
                    entry,
                    itemDefinition
                )
            )
            {
                equipmentSources.Add((itemDefinition, entry.instance_id));
            }
        }
        StringName attackEquipmentItemId = ProgressionDataUtils.to_string_name(template.AttackEquipmentItemId);
        ItemDefinition attackEquipmentItem = ResolveItemDefinition(
            attackEquipmentItemId,
            itemDefinitions
        );
        if (
            attackEquipmentItem != null
            && !equippedItemIds.Contains(attackEquipmentItem.ItemId)
            && !equipmentSources.Exists(source => source.Item.ItemId == attackEquipmentItem.ItemId)
        )
            equipmentSources.Add((attackEquipmentItem, ""));

        var effectiveTraitIds = new HashSet<StringName>();
        foreach ((ItemDefinition sourceItem, StringName _) in equipmentSources)
        {
            foreach (StringName traitId in sourceItem.GetTraitIdsTyped())
            {
                StringName normalizedTraitId = ProgressionDataUtils.to_string_name(traitId);
                if (normalizedTraitId != "")
                    effectiveTraitIds.Add(normalizedTraitId);
            }
        }

        foreach ((ItemDefinition sourceItem, StringName sourceInstanceId) in equipmentSources)
        {
            foreach (StringName traitId in sourceItem.GetTraitIdsTyped())
            {
                StringName normalizedTraitId = ProgressionDataUtils.to_string_name(traitId);
                if (normalizedTraitId == "")
                    continue;
                IReadOnlyList<EquipmentAbilityBindingDefinition> matchedBindings =
                    FilterByRequiredEffectiveTraits(
                        EquipmentAbilityBindingMatcher.FindBindings(
                            bindings.Values,
                            normalizedTraitId,
                            TraitSourceKind.EquipmentFixed,
                            GetTraitCategories(normalizedTraitId, traitDefs),
                            sourceItem
                        ),
                        effectiveTraitIds
                    );
                if (matchedBindings.Count == 0)
                    continue;

                sources.Add(
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = new StringName(
                            $"enemy_battle_only_equipment::{unit.unit_id}::{sourceItem.ItemId}::{normalizedTraitId}"
                        ),
                        EquipmentDefId = sourceItem.ItemId,
                        SourceEquipmentInstanceId = sourceInstanceId,
                        GearSetId = "",
                        SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
                        AbilityIds = SortedBindingIds(matchedBindings),
                    }
                );
                AddTemporalProgressModifiers(
                    temporalProgressModifiers,
                    matchedBindings,
                    sourceInstanceId
                );
                AddCognitionCeilingModifiers(
                    cognitionCeilingModifiers,
                    matchedBindings,
                    sourceInstanceId
                );
            }
        }

        return new BattleEquipmentAbilityProjectionResult(
            sources,
            temporalProgressModifiers,
            cognitionCeilingModifiers
        );
    }

    internal static StringNameList ProjectCreatureTypeTags(EnemyTemplateDefinition template)
    {
        StringNameList result = new();
        HashSet<StringName> seen = new();
        if (template?.Tags == null)
            return result;
        foreach (StringName tag in template.Tags)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(tag);
            if (normalized != "" && seen.Add(normalized))
                result.Add(normalized);
        }
        return result;
    }

    private static HashSet<StringName> CollectEffectiveTraitIds(
        BattleEffectiveTraitIdReadView traitIds
    )
    {
        var result = new HashSet<StringName>();
        foreach (StringName traitId in traitIds)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(traitId);
            if (normalized != "")
                result.Add(normalized);
        }
        return result;
    }

    private static IReadOnlyList<EquipmentAbilityBindingDefinition>
        FilterByRequiredEffectiveTraits(
            IReadOnlyList<EquipmentAbilityBindingDefinition> bindings,
            IReadOnlySet<StringName> effectiveTraitIds
        )
    {
        if (bindings == null || bindings.Count == 0)
            return Array.Empty<EquipmentAbilityBindingDefinition>();

        var result = new List<EquipmentAbilityBindingDefinition>(bindings.Count);
        foreach (EquipmentAbilityBindingDefinition binding in bindings)
        {
            if (binding == null)
                continue;
            bool requirementsMet = true;
            foreach (StringName requiredTraitId in binding.RequiredEffectiveTraitIds)
            {
                if (effectiveTraitIds == null || !effectiveTraitIds.Contains(requiredTraitId))
                {
                    requirementsMet = false;
                    break;
                }
            }
            if (requirementsMet)
                foreach (StringName excludedTraitId in binding.ExcludedEffectiveTraitIds)
                    if (effectiveTraitIds?.Contains(excludedTraitId) == true)
                    {
                        requirementsMet = false;
                        break;
                    }
            if (requirementsMet)
                result.Add(binding);
        }
        return result.Count > 0
            ? result
            : Array.Empty<EquipmentAbilityBindingDefinition>();
    }

    internal static bool UnitHasCreatureTypeTag(BattleUnitState unit, StringName tag)
    {
        StringName normalized = ProgressionDataUtils.to_string_name(tag);
        return unit != null
            && normalized != ""
            && unit.HasCreatureTypeTag(normalized);
    }

    private static bool TryFindEquipmentEntryByInstanceId(
        EquipmentState equipmentView,
        StringName instanceId,
        out StringName entrySlotId,
        out EquipmentEntryState entry
    )
    {
        entrySlotId = "";
        entry = null;
        StringName normalizedInstanceId = ProgressionDataUtils.to_string_name(instanceId);
        if (equipmentView == null || normalizedInstanceId == "")
            return false;

        foreach (StringName slotId in equipmentView.GetEntrySlotIdsTyped())
        {
            EquipmentEntryState candidate = equipmentView.GetEntry(slotId);
            if (candidate != null && !candidate.IsEmpty() && candidate.instance_id == normalizedInstanceId)
            {
                entrySlotId = slotId;
                entry = candidate;
                return true;
            }
        }
        return false;
    }

    private static ItemDefinition ResolveItemDefinition(
        StringName itemId,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        StringName normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        if (normalizedItemId == "" || itemDefinitions == null)
            return null;
        return itemDefinitions.TryGetValue(
            normalizedItemId,
            out ItemDefinition itemDefinition
        )
            ? itemDefinition
            : null;
    }

    private static StringName ResolveGearSetId(
        StringName traitId,
        StringName sourceItemId,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions
    )
    {
        StringName resolved = "";
        foreach (
            GearSetDefinition gearSet in gearSetDefinitions?.Values
                ?? Array.Empty<GearSetDefinition>()
        )
        {
            if (
                gearSet == null
                || gearSet.GearSetId == ""
                || !ContainsItemId(gearSet.MemberItemIds, sourceItemId)
                || gearSet.GetThresholdByTraitId(traitId) == null
            )
            {
                continue;
            }
            if (resolved != "" && resolved != gearSet.GearSetId)
            {
                throw new InvalidOperationException(
                    $"gear set trait {traitId} has ambiguous usage owner for anchor {sourceItemId}"
                );
            }
            resolved = gearSet.GearSetId;
        }
        if (resolved == "")
        {
            throw new InvalidOperationException(
                $"gear set trait {traitId} has no usage owner for anchor {sourceItemId}"
            );
        }
        return resolved;
    }

    private static bool ContainsItemId(
        IReadOnlyList<StringName> itemIds,
        StringName itemId
    )
    {
        foreach (StringName candidate in itemIds ?? Array.Empty<StringName>())
        {
            if (candidate == itemId)
                return true;
        }
        return false;
    }

    private static IReadOnlySet<StringName> GetTraitCategories(
        StringName traitId,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs
    )
    {
        StringName normalizedTraitId = ProgressionDataUtils.to_string_name(traitId);
        if (
            normalizedTraitId == ""
            || traitDefs == null
            || !traitDefs.TryGetValue(normalizedTraitId, out TraitDefinition traitDef)
            || traitDef == null
        )
        {
            return EquipmentAbilityReadOnlySet<StringName>.Empty;
        }

        HashSet<StringName> result = new();
        foreach (StringName category in traitDef.Categories)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(category);
            if (normalized != "")
                result.Add(normalized);
        }
        return result;
    }

    private static List<StringName> SortedBindingIds(
        IReadOnlyList<EquipmentAbilityBindingDefinition> bindings
    )
    {
        List<StringName> result = new();
        if (bindings != null)
        {
            foreach (EquipmentAbilityBindingDefinition binding in bindings)
            {
                if (binding != null && binding.BindingId != "")
                    result.Add(binding.BindingId);
            }
        }
        result.Sort((left, right) => string.CompareOrdinal(left.ToString(), right.ToString()));
        return result;
    }

    private static void AddTemporalProgressModifiers(
        List<BattleTemporalProgressModifierState>
            destination,
        IReadOnlyList<EquipmentAbilityBindingDefinition> bindings,
        StringName sourceEquipmentInstanceId
    )
    {
        if (destination == null || bindings == null)
            return;
        foreach (EquipmentAbilityBindingDefinition binding in bindings)
        {
            foreach (EquipmentTemporalProgressModifierDefinition modifier in binding?.GetProfiles<EquipmentTemporalProgressModifierDefinition>() ?? Array.Empty<EquipmentTemporalProgressModifierDefinition>())
            {
                if (modifier == null || modifier.ModifierId == "")
                    continue;
                destination.Add(
                    new BattleTemporalProgressModifierState
                    {
                        ModifierId = modifier.ModifierId,
                        BindingId = binding.BindingId,
                        SourceEquipmentInstanceId = sourceEquipmentInstanceId,
                        AppliesToActionProgress = modifier.AppliesToActionProgress,
                        AppliesToCastProgress = modifier.AppliesToCastProgress,
                        SaveDc = modifier.SaveDc,
                        AttributeModifierId = modifier.AttributeModifierId,
                        SuccessRatePercent = modifier.SuccessRatePercent,
                        FailureRatePercent = modifier.FailureRatePercent,
                        Label = modifier.Label,
                    }
                );
            }
        }
    }

    private static void AddCognitionCeilingModifiers(
        List<BattleCognitionCeilingModifierState> destination,
        IReadOnlyList<EquipmentAbilityBindingDefinition> bindings,
        StringName sourceEquipmentInstanceId
    )
    {
        if (destination == null || bindings == null)
            return;
        foreach (EquipmentAbilityBindingDefinition binding in bindings)
        {
            foreach (
                EquipmentCognitionCeilingModifierDefinition modifier
                in binding?.GetProfiles<EquipmentCognitionCeilingModifierDefinition>()
                    ?? Array.Empty<
                        EquipmentCognitionCeilingModifierDefinition
                    >()
            )
            {
                if (
                    modifier == null
                    || modifier.ModifierId == ""
                    || !BattleCognitionContentRules.IsKnown(
                        modifier.CognitionCeiling
                    )
                )
                {
                    continue;
                }
                destination.Add(
                    new BattleCognitionCeilingModifierState
                    {
                        ModifierId = modifier.ModifierId,
                        BindingId = binding.BindingId,
                        SourceEquipmentInstanceId =
                            sourceEquipmentInstanceId,
                        Ceiling = modifier.CognitionCeiling,
                    }
                );
            }
        }
    }
}
