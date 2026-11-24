using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

public sealed class GearSetDerivedTraitInstance
{
    internal GearSetDerivedTraitInstance(
        StringName gearSetId,
        StringName thresholdId,
        StringName traitId,
        StringName sourceItemId,
        StringName sourceEquipmentInstanceId,
        StringName effectiveInstanceKey
    )
    {
        GearSetId = gearSetId;
        ThresholdId = thresholdId;
        TraitId = traitId;
        SourceItemId = sourceItemId;
        SourceEquipmentInstanceId = sourceEquipmentInstanceId;
        EffectiveInstanceKey = effectiveInstanceKey;
    }

    public StringName GearSetId { get; }
    public StringName ThresholdId { get; }
    public StringName TraitId { get; }
    public StringName SourceItemId { get; }
    public StringName SourceEquipmentInstanceId { get; }
    public StringName EffectiveInstanceKey { get; }
}

public sealed class GearSetThresholdStatus
{
    internal GearSetThresholdStatus(
        StringName thresholdId,
        int requiredPieceCount,
        string displayName,
        string description,
        bool isActive,
        IReadOnlyList<StringName> mandatoryMemberItemIds = null,
        IReadOnlyList<StringName> missingMandatoryMemberItemIds = null,
        IReadOnlyList<string> mandatoryMemberDisplayNames = null,
        IReadOnlyList<string> missingMandatoryMemberDisplayNames = null
    )
    {
        ThresholdId = thresholdId;
        RequiredPieceCount = requiredPieceCount;
        DisplayName = displayName ?? "";
        Description = description ?? "";
        IsActive = isActive;
        MandatoryMemberItemIds = Freeze(mandatoryMemberItemIds);
        MissingMandatoryMemberItemIds = Freeze(missingMandatoryMemberItemIds);
        MandatoryMemberDisplayNames = Freeze(mandatoryMemberDisplayNames);
        MissingMandatoryMemberDisplayNames = Freeze(missingMandatoryMemberDisplayNames);
    }

    public StringName ThresholdId { get; }
    public int RequiredPieceCount { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public bool IsActive { get; }
    public IReadOnlyList<StringName> MandatoryMemberItemIds { get; }
    public IReadOnlyList<StringName> MissingMandatoryMemberItemIds { get; }
    public IReadOnlyList<string> MandatoryMemberDisplayNames { get; }
    public IReadOnlyList<string> MissingMandatoryMemberDisplayNames { get; }

    private static IReadOnlyList<T> Freeze<T>(IReadOnlyList<T> values)
    {
        var copy = new List<T>();
        if (values != null)
        {
            foreach (T value in values)
                copy.Add(value);
        }
        return new ReadOnlyCollection<T>(copy);
    }
}

public sealed class GearSetActivationSummary
{
    internal GearSetActivationSummary(
        StringName gearSetId,
        string displayName,
        int equippedPieceCount,
        int totalPieceCount,
        IReadOnlyList<StringName> contributingItemIds,
        IReadOnlyList<StringName> contributingItemInstanceIds,
        IReadOnlyList<GearSetThresholdStatus> thresholds
    )
    {
        GearSetId = gearSetId;
        DisplayName = displayName ?? "";
        EquippedPieceCount = equippedPieceCount;
        TotalPieceCount = totalPieceCount;
        ContributingItemIds = Freeze(contributingItemIds);
        ContributingItemInstanceIds = Freeze(contributingItemInstanceIds);
        Thresholds = Freeze(thresholds);
    }

    public StringName GearSetId { get; }
    public string DisplayName { get; }
    public int EquippedPieceCount { get; }
    public int TotalPieceCount { get; }
    public IReadOnlyList<StringName> ContributingItemIds { get; }
    public IReadOnlyList<StringName> ContributingItemInstanceIds { get; }
    public IReadOnlyList<GearSetThresholdStatus> Thresholds { get; }

    private static IReadOnlyList<T> Freeze<T>(IReadOnlyList<T> values)
    {
        var copy = new List<T>();
        if (values != null)
        {
            foreach (T value in values)
                copy.Add(value);
        }
        return new ReadOnlyCollection<T>(copy);
    }
}

public sealed class GearSetEvaluationSnapshot
{
    public static GearSetEvaluationSnapshot Empty { get; } = new(
        Array.Empty<GearSetActivationSummary>(),
        Array.Empty<AttributeModifierDefinition>(),
        Array.Empty<GearSetDerivedTraitInstance>()
    );

    internal GearSetEvaluationSnapshot(
        IReadOnlyList<GearSetActivationSummary> activeSets,
        IReadOnlyList<AttributeModifierDefinition> attributeModifiers,
        IReadOnlyList<GearSetDerivedTraitInstance> derivedTraitInstances
    )
    {
        ActiveSets = Freeze(activeSets);
        AttributeModifiers = Freeze(attributeModifiers);
        DerivedTraitInstances = Freeze(derivedTraitInstances);
    }

    public IReadOnlyList<GearSetActivationSummary> ActiveSets { get; }
    public IReadOnlyList<AttributeModifierDefinition> AttributeModifiers { get; }
    public IReadOnlyList<GearSetDerivedTraitInstance> DerivedTraitInstances { get; }

    private static IReadOnlyList<T> Freeze<T>(IReadOnlyList<T> values)
    {
        var copy = new List<T>();
        if (values != null)
        {
            foreach (T value in values)
                copy.Add(value);
        }
        return new ReadOnlyCollection<T>(copy);
    }
}

public static class GearSetEvaluationService
{
    public static GearSetEvaluationSnapshot Evaluate(
        EquipmentState equipment,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions
    )
    {
        if (
            equipment == null
            || itemDefinitions == null
            || gearSetDefinitions == null
            || gearSetDefinitions.Count == 0
        )
        {
            return GearSetEvaluationSnapshot.Empty;
        }

        Dictionary<StringName, EquipmentEntryState> equippedByItemId =
            BuildValidEquippedItemIndex(equipment, itemDefinitions);
        if (equippedByItemId.Count == 0)
            return GearSetEvaluationSnapshot.Empty;

        var activeSets = new List<GearSetActivationSummary>();
        var attributeModifiers = new List<AttributeModifierDefinition>();
        var derivedTraits = new List<GearSetDerivedTraitInstance>();
        foreach (GearSetDefinition definition in SortedDefinitions(gearSetDefinitions))
        {
            if (definition == null)
                continue;

            var contributingItems = new List<StringName>();
            var contributingInstances = new List<StringName>();
            EquipmentEntryState firstContributingEntry = null;
            foreach (StringName memberItemId in definition.MemberItemIds)
            {
                if (
                    memberItemId == ""
                    || !equippedByItemId.TryGetValue(
                        memberItemId,
                        out EquipmentEntryState entry
                    )
                    || entry == null
                )
                {
                    continue;
                }
                firstContributingEntry ??= entry;
                contributingItems.Add(memberItemId);
                contributingInstances.Add(entry.instance_id);
            }
            if (contributingItems.Count == 0)
                continue;

            EquipmentEntryState sourceEntry = equippedByItemId.TryGetValue(
                definition.UsageAnchorItemId,
                out EquipmentEntryState configuredAnchor
            )
                ? configuredAnchor
                : firstContributingEntry;

            var contributingSet = new HashSet<StringName>(contributingItems);
            var thresholdStatuses = new List<GearSetThresholdStatus>();
            foreach (GearSetThresholdDefinition threshold in definition.Thresholds)
            {
                if (threshold == null)
                    continue;
                var mandatoryIds = new List<StringName>();
                var missingMandatoryIds = new List<StringName>();
                var mandatoryDisplayNames = new List<string>();
                var missingMandatoryDisplayNames = new List<string>();
                foreach (StringName requiredItemId in threshold.MandatoryMemberItemIds)
                {
                    if (requiredItemId == "")
                        continue;
                    string itemDisplayName = ResolveItemDisplayName(
                        requiredItemId,
                        itemDefinitions
                    );
                    mandatoryIds.Add(requiredItemId);
                    mandatoryDisplayNames.Add(itemDisplayName);
                    if (!contributingSet.Contains(requiredItemId))
                    {
                        missingMandatoryIds.Add(requiredItemId);
                        missingMandatoryDisplayNames.Add(itemDisplayName);
                    }
                }
                bool active = contributingItems.Count >= threshold.RequiredPieceCount
                    && ContainsAll(contributingItems, threshold.MandatoryMemberItemIds);
                thresholdStatuses.Add(
                    new GearSetThresholdStatus(
                        threshold.ThresholdId,
                        threshold.RequiredPieceCount,
                        threshold.DisplayName,
                        threshold.Description,
                        active,
                        mandatoryIds,
                        missingMandatoryIds,
                        mandatoryDisplayNames,
                        missingMandatoryDisplayNames
                    )
                );
                if (!active)
                    continue;

                attributeModifiers.AddRange(threshold.AttributeModifiers);
                foreach (StringName traitId in threshold.GrantedTraitIds)
                {
                    if (traitId == "" || sourceEntry == null || sourceEntry.instance_id == "")
                        continue;
                    derivedTraits.Add(
                        new GearSetDerivedTraitInstance(
                            definition.GearSetId,
                            threshold.ThresholdId,
                            traitId,
                            sourceEntry.item_id,
                            sourceEntry.instance_id,
                            new StringName(
                                $"gear_set::{definition.GearSetId}::{threshold.ThresholdId}::{traitId}"
                            )
                        )
                    );
                }
            }

            activeSets.Add(
                new GearSetActivationSummary(
                    definition.GearSetId,
                    definition.DisplayName,
                    contributingItems.Count,
                    definition.MemberItemIds.Count,
                    contributingItems,
                    contributingInstances,
                    thresholdStatuses
                )
            );
        }

        return new GearSetEvaluationSnapshot(activeSets, attributeModifiers, derivedTraits);
    }

    private static Dictionary<StringName, EquipmentEntryState> BuildValidEquippedItemIndex(
        EquipmentState equipment,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        var result = new Dictionary<StringName, EquipmentEntryState>();
        foreach (StringName entrySlotId in equipment.GetEntrySlotIdsTyped())
        {
            EquipmentEntryState entry = equipment.GetEntry(entrySlotId);
            if (
                entry == null
                || entry.IsEmpty()
                || result.ContainsKey(entry.item_id)
                || !itemDefinitions.TryGetValue(entry.item_id, out ItemDefinition itemDefinition)
                || !EquipmentRules.IsActiveEquipmentEntry(
                    entrySlotId,
                    equipment,
                    entry,
                    itemDefinition
                )
            )
            {
                continue;
            }
            result.Add(entry.item_id, entry);
        }
        return result;
    }

    private static bool ContainsAll(
        IReadOnlyList<StringName> equippedItemIds,
        IReadOnlyList<StringName> requiredItemIds
    )
    {
        if (requiredItemIds == null || requiredItemIds.Count == 0)
            return true;
        var equipped = new HashSet<StringName>(equippedItemIds);
        foreach (StringName requiredItemId in requiredItemIds)
        {
            if (!equipped.Contains(requiredItemId))
                return false;
        }
        return true;
    }

    private static string ResolveItemDisplayName(
        StringName itemId,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (
            itemId != ""
            && itemDefinitions != null
            && itemDefinitions.TryGetValue(itemId, out ItemDefinition definition)
            && definition != null
            && !string.IsNullOrEmpty(definition.DisplayName)
        )
        {
            return definition.DisplayName;
        }
        return itemId.ToString();
    }

    private static List<GearSetDefinition> SortedDefinitions(
        IReadOnlyDictionary<StringName, GearSetDefinition> definitions
    )
    {
        var result = new List<GearSetDefinition>(definitions.Values);
        result.Sort(
            (left, right) =>
                string.CompareOrdinal(
                    left?.GearSetId.ToString() ?? "",
                    right?.GearSetId.ToString() ?? ""
                )
        );
        return result;
    }
}
