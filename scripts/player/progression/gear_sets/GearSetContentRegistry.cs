using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Godot;

internal sealed class GearSetContentRegistry : IDisposable
{
    private const string GearSetJsonDirectoryPath = GearSetContentJsonAuthoringDomain.ProductionDirectory;

    private readonly IContentJsonSourceReader _sourceReader;
    private readonly string _configDirectoryPath;
    private readonly Dictionary<StringName, GearSetDefinition> _definitions = new();
    private readonly List<string> _loadValidationErrors = new();
    private readonly List<string> _definitionValidationErrors = new();
    private bool _disposed;

    internal GearSetContentRegistry(
        string configDirectoryPath = GearSetJsonDirectoryPath,
        IContentJsonSourceReader sourceReader = null
    )
    {
        if (string.IsNullOrWhiteSpace(configDirectoryPath))
            throw new ArgumentException("Gear-set config directory must be non-empty.", nameof(configDirectoryPath));
        _configDirectoryPath = configDirectoryPath.TrimEnd('/');
        _sourceReader = sourceReader ?? new GodotContentJsonSourceReader();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _definitions.Clear();
        _loadValidationErrors.Clear();
        _definitionValidationErrors.Clear();
        GC.SuppressFinalize(this);
    }

    internal void Rebuild()
    {
        ThrowIfDisposed();
        _definitions.Clear();
        _loadValidationErrors.Clear();
        _definitionValidationErrors.Clear();
        LoadJsonDirectory();
    }

    internal IReadOnlyDictionary<StringName, GearSetDefinition> GetDefinitionsTyped()
    {
        ThrowIfDisposed();
        return new ReadOnlyDictionary<StringName, GearSetDefinition>(
            new Dictionary<StringName, GearSetDefinition>(_definitions)
        );
    }

    internal IReadOnlyList<string> ValidateTyped(
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        ThrowIfDisposed();
        _definitionValidationErrors.Clear();
        foreach (GearSetDefinition definition in SortedDefinitions())
        {
            AppendDefinitionErrors(
                definition,
                itemDefinitions,
                traitDefinitions,
                bindingDefinitions
            );
        }
        AppendCrossSetMembershipErrors();
        AppendWorldUniqueItemErrors(itemDefinitions);

        var result = new List<string>(_loadValidationErrors.Count + _definitionValidationErrors.Count);
        result.AddRange(_loadValidationErrors);
        result.AddRange(_definitionValidationErrors);
        return new ReadOnlyCollection<string>(result);
    }

    internal static IReadOnlyList<string> ValidateDefinitionsTyped(
        IReadOnlyDictionary<StringName, GearSetDefinition> definitions,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        ArgumentNullException.ThrowIfNull(definitions);
        using var registry = new GearSetContentRegistry();
        foreach ((StringName gearSetId, GearSetDefinition definition) in definitions)
            registry._definitions.Add(gearSetId, definition);
        return registry.ValidateTyped(
            itemDefinitions,
            traitDefinitions,
            bindingDefinitions
        );
    }

    // These references cross the progression/gear-set load boundary, so validate
    // them only after both catalogs are complete rather than widening EQA's context.
    internal static IReadOnlyList<string> ValidateTemporarySkillModeReferences(
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        ArgumentNullException.ThrowIfNull(gearSets);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(bindings);
        var errors = new List<string>();
        foreach (var binding in bindings.Values.OrderBy(value => value.BindingId.ToString(), StringComparer.Ordinal))
        foreach (var profile in binding.GetProfiles<EquipmentTemporarySkillProfileDefinition>())
        {
            if (profile.ModeGearSetId == "") continue;
            string path = $"bindings[{binding.BindingId}].temporary_skill_profiles[{profile.ProfileId}]";
            if (!gearSets.TryGetValue(profile.ModeGearSetId, out var set))
            {
                errors.Add($"EQA_TEMPORARY_SKILL_MODE_REFERENCE_INVALID {path}.mode_gear_set_id references missing gear set {profile.ModeGearSetId}.");
                continue;
            }
            bool fullSetTrait = set.Thresholds.Any(threshold => threshold.RequiredPieceCount == set.MemberItemIds.Count
                && threshold.GrantedTraitIds.Contains(profile.ModeRequiredTraitId));
            if (!fullSetTrait)
                errors.Add($"EQA_TEMPORARY_SKILL_MODE_REFERENCE_INVALID {path}.mode_required_trait_id {profile.ModeRequiredTraitId} must belong to the full-piece threshold of gear set {set.GearSetId}.");
            bool memberSource = binding.AllowedSourceKinds.Contains("equipment_fixed")
                && set.MemberItemIds.Any(id => items.TryGetValue(id, out var item) && item.TraitIds.Contains(binding.TraitId));
            if (!memberSource)
                errors.Add($"EQA_TEMPORARY_SKILL_MODE_REFERENCE_INVALID {path} must be provided by a fixed trait on a member item of gear set {set.GearSetId}.");
        }
        return errors.AsReadOnly();
    }

    private void LoadJsonDirectory()
    {
        ContentImportBatch<GearSetImportModel> batch =
            GearSetContentJsonAuthoringDomain.CreateImportDescriptor(
                _configDirectoryPath,
                _sourceReader
            ).Import();
        foreach (ContentJsonDiagnostic diagnostic in batch.Diagnostics)
        {
            _loadValidationErrors.Add(
                $"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}"
            );
        }
        if (batch.HasErrors)
            return;

        foreach (ContentImportEntry<GearSetImportModel> entry in batch.Entries)
        {
            GearSetDefinition definition = GearSetDefinitionProjector.Project(entry.Import);
            if (_definitions.ContainsKey(definition.GearSetId))
            {
                _loadValidationErrors.Add(
                    $"Duplicate gear_set_id {definition.GearSetId} at {entry.Context.SourceLabel}."
                );
                continue;
            }
            _definitions.Add(definition.GearSetId, definition);
        }
    }

    private void AppendCrossSetMembershipErrors()
    {
        var firstOwnerByItemId = new Dictionary<StringName, StringName>();
        foreach (GearSetDefinition definition in SortedDefinitions())
        {
            if (definition == null)
                continue;
            var seenInSet = new HashSet<StringName>();
            for (int index = 0; index < definition.MemberItemIds.Count; index++)
            {
                StringName memberItemId = definition.MemberItemIds[index];
                if (memberItemId == "" || !seenInSet.Add(memberItemId))
                    continue;
                if (
                    firstOwnerByItemId.TryGetValue(memberItemId, out StringName firstOwner)
                    && firstOwner != definition.GearSetId
                )
                {
                    _definitionValidationErrors.Add(
                        $"Gear set {definition.GearSetId}.member_item_ids[{index}] {memberItemId} is already a member of gear set {firstOwner}."
                    );
                    continue;
                }
                firstOwnerByItemId[memberItemId] = definition.GearSetId;
            }
        }
    }

    private void AppendDefinitionErrors(
        GearSetDefinition definition,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        if (definition == null)
            return;
        string owner = $"Gear set {definition.GearSetId}";
        if (definition.DisplayName.Length == 0)
            _definitionValidationErrors.Add($"{owner}.display_name must be non-empty.");

        var memberIds = new HashSet<StringName>();
        for (int index = 0; index < definition.MemberItemIds.Count; index++)
        {
            StringName memberItemId = definition.MemberItemIds[index];
            string path = $"{owner}.member_item_ids[{index}]";
            if (memberItemId == "")
            {
                _definitionValidationErrors.Add($"{path} must be non-empty.");
                continue;
            }
            if (!memberIds.Add(memberItemId))
            {
                _definitionValidationErrors.Add($"{path} duplicates member {memberItemId}.");
                continue;
            }
            if (
                itemDefinitions == null
                || !itemDefinitions.TryGetValue(memberItemId, out ItemDefinition itemDefinition)
                || itemDefinition == null
            )
            {
                _definitionValidationErrors.Add($"{path} references missing item {memberItemId}.");
                continue;
            }
            if (!itemDefinition.IsEquipment() || itemDefinition.IsStackable)
                _definitionValidationErrors.Add(
                    $"{path} must reference a non-stackable equipment item."
                );
        }
        if (memberIds.Count == 0)
            _definitionValidationErrors.Add($"{owner}.member_item_ids must not be empty.");

        if (definition.UsageAnchorItemId == "")
            _definitionValidationErrors.Add($"{owner}.usage_anchor_item_id must be non-empty.");
        else if (!memberIds.Contains(definition.UsageAnchorItemId))
            _definitionValidationErrors.Add(
                $"{owner}.usage_anchor_item_id {definition.UsageAnchorItemId} must be a member item."
            );

        var thresholdIds = new HashSet<StringName>();
        int previousRequiredCount = 0;
        for (int index = 0; index < definition.Thresholds.Count; index++)
        {
            GearSetThresholdDefinition threshold = definition.Thresholds[index];
            string thresholdPath = $"{owner}.thresholds[{index}]";
            if (threshold == null)
            {
                _definitionValidationErrors.Add($"{thresholdPath} must not be null.");
                continue;
            }
            if (threshold.ThresholdId == "")
                _definitionValidationErrors.Add($"{thresholdPath}.threshold_id must be non-empty.");
            else if (!thresholdIds.Add(threshold.ThresholdId))
                _definitionValidationErrors.Add(
                    $"{thresholdPath}.threshold_id duplicates {threshold.ThresholdId}."
                );
            if (threshold.RequiredPieceCount <= 0)
                _definitionValidationErrors.Add(
                    $"{thresholdPath}.required_piece_count must be positive."
                );
            if (threshold.RequiredPieceCount <= previousRequiredCount)
                _definitionValidationErrors.Add(
                    $"{thresholdPath}.required_piece_count must be strictly increasing."
                );
            if (threshold.RequiredPieceCount > memberIds.Count)
                _definitionValidationErrors.Add(
                    $"{thresholdPath}.required_piece_count exceeds the member count {memberIds.Count}."
                );
            previousRequiredCount = Math.Max(previousRequiredCount, threshold.RequiredPieceCount);

            var mandatoryIds = new HashSet<StringName>();
            for (int mandatoryIndex = 0; mandatoryIndex < threshold.MandatoryMemberItemIds.Count; mandatoryIndex++)
            {
                StringName mandatoryItemId = threshold.MandatoryMemberItemIds[mandatoryIndex];
                string mandatoryPath =
                    $"{thresholdPath}.mandatory_member_item_ids[{mandatoryIndex}]";
                if (mandatoryItemId == "" || !memberIds.Contains(mandatoryItemId))
                    _definitionValidationErrors.Add(
                        $"{mandatoryPath} must reference a member item."
                    );
                else if (!mandatoryIds.Add(mandatoryItemId))
                    _definitionValidationErrors.Add(
                        $"{mandatoryPath} duplicates {mandatoryItemId}."
                    );
            }
            if (mandatoryIds.Count > threshold.RequiredPieceCount)
                _definitionValidationErrors.Add(
                    $"{thresholdPath}.mandatory_member_item_ids cannot exceed required_piece_count."
                );

            AppendModifierErrors(threshold, thresholdPath);
            AppendTraitErrors(
                definition,
                threshold,
                thresholdPath,
                mandatoryIds,
                itemDefinitions,
                traitDefinitions,
                bindingDefinitions
            );
        }
        if (definition.Thresholds.Count == 0)
            _definitionValidationErrors.Add($"{owner}.thresholds must not be empty.");

        AppendUsageAnchorUniquenessErrors(
            definition,
            itemDefinitions,
            bindingDefinitions
        );
        AppendWorldUniqueAcquisitionConsistencyErrors(definition, itemDefinitions);
    }

    private void AppendWorldUniqueItemErrors(
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (itemDefinitions == null)
            return;
        var sortedItems = new List<(StringName ItemId, ItemDefinition Definition)>(
            itemDefinitions.Count
        );
        foreach ((StringName itemId, ItemDefinition itemDefinition) in itemDefinitions)
            sortedItems.Add((itemId, itemDefinition));
        sortedItems.Sort(
            (left, right) =>
                string.CompareOrdinal(left.ItemId.ToString(), right.ItemId.ToString())
        );

        foreach ((StringName itemId, ItemDefinition itemDefinition) in sortedItems)
        {
            if (
                itemDefinition == null
                || !WorldUniqueEquipmentContentRules.HasWorldUniqueEquipmentTag(itemDefinition)
            )
            {
                continue;
            }
            if (!itemDefinition.IsEquipment() || itemDefinition.IsStackable)
            {
                _definitionValidationErrors.Add(
                    $"Item {itemId} tagged {WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag} must be a non-stackable equipment item."
                );
            }
        }
    }

    private void AppendWorldUniqueAcquisitionConsistencyErrors(
        GearSetDefinition definition,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        bool declaresWorldUniqueAcquisitionPolicy =
            !definition.AllowRandomAcquisition
            || definition.MinimumMainCharacterHighestProfessionRank > 0
            || definition.MemberAcquisitionGates.Count > 0;
        if (!declaresWorldUniqueAcquisitionPolicy)
            return;

        string owner = $"Gear set {definition.GearSetId}";
        bool hasWorldUniqueMember = false;
        if (itemDefinitions != null)
        {
            foreach (StringName memberItemId in definition.MemberItemIds)
            {
                if (
                    memberItemId != ""
                    && itemDefinitions.TryGetValue(memberItemId, out ItemDefinition memberItem)
                    && WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(memberItem)
                )
                {
                    hasWorldUniqueMember = true;
                    break;
                }
            }
        }
        if (!hasWorldUniqueMember)
        {
            _definitionValidationErrors.Add(
                $"{owner} declares world-unique acquisition settings but has no member item tagged {WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag}."
            );
        }

        for (int index = 0; index < definition.MemberAcquisitionGates.Count; index++)
        {
            GearSetMemberAcquisitionGateDefinition gate =
                definition.MemberAcquisitionGates[index];
            string gatePath = $"{owner}.member_acquisition_gates[{index}]";
            if (gate == null || gate.ItemId == "")
            {
                _definitionValidationErrors.Add($"{gatePath}.item_id must be non-empty.");
                continue;
            }
            if (
                itemDefinitions == null
                || !itemDefinitions.TryGetValue(gate.ItemId, out ItemDefinition gateItem)
                || !WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(gateItem)
            )
            {
                _definitionValidationErrors.Add(
                    $"{gatePath}.item_id {gate.ItemId} must reference an item tagged {WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag}."
                );
            }
        }
    }

    private void AppendUsageAnchorUniquenessErrors(
        GearSetDefinition definition,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        // §9.1 锚点账本边界：次数跟装备实例走；同一 item_id 的第二件实例会拿到空账本，
        // 相当于同日多用一次。只要套装经 threshold trait 授予持久世界周期动作，锚点物品
        // 就必须声明 world_unique_equipment 唯一获取约束。
        string owner = $"Gear set {definition.GearSetId}";
        if (definition.UsageAnchorItemId == "")
            return;
        if (!GrantsPersistentWorldPeriodAction(definition, bindingDefinitions))
            return;
        if (
            itemDefinitions == null
            || !itemDefinitions.TryGetValue(
                definition.UsageAnchorItemId,
                out ItemDefinition anchorItem
            )
            || anchorItem == null
        )
        {
            return;
        }
        if (!WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(anchorItem))
        {
            _definitionValidationErrors.Add(
                $"{owner}.usage_anchor_item_id {definition.UsageAnchorItemId} must be tagged "
                    + $"{WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag} because a threshold grants a persistent world-period action."
            );
        }
    }

    private static bool GrantsPersistentWorldPeriodAction(
        GearSetDefinition definition,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        if (definition == null || bindingDefinitions == null)
            return false;
        foreach (GearSetThresholdDefinition threshold in definition.Thresholds)
        {
            if (threshold == null)
                continue;
            foreach (StringName traitId in threshold.GrantedTraitIds)
            {
                if (
                    traitId != ""
                    && GrantsPersistentWorldPeriodAbility(traitId, bindingDefinitions)
                )
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool GrantsPersistentWorldPeriodAbility(
        StringName traitId,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        if (traitId == "" || bindingDefinitions == null)
            return false;
        StringName sourceKind = TraitContentRules.ToStringName(TraitSourceKind.GearSetThreshold);
        foreach (EquipmentAbilityBindingDefinition binding in bindingDefinitions.Values)
        {
            if (
                binding == null
                || binding.TraitId != traitId
                || !binding.AllowedSourceKinds.Contains(sourceKind)
            )
            {
                continue;
            }
            if (BindingUsesPersistentWorldPeriod(binding, bindingDefinitions))
                return true;
        }
        return false;
    }

    private static bool GrantsInstanceAnchoredPerBattleAbility(
        StringName traitId,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        if (traitId == "" || bindingDefinitions == null)
            return false;
        StringName sourceKind = TraitContentRules.ToStringName(TraitSourceKind.GearSetThreshold);
        foreach (EquipmentAbilityBindingDefinition binding in bindingDefinitions.Values)
        {
            if (
                binding == null
                || binding.TraitId != traitId
                || !binding.AllowedSourceKinds.Contains(sourceKind)
            )
            {
                continue;
            }
            foreach (EquipmentGrantedActionDefinition action in binding.GrantedActions)
            {
                if (
                    action != null
                    && action.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
                    && action.UsageOwnerKind != EquipmentAbilityUsageOwnerKind.GearSetBattle
                )
                {
                    return true;
                }
            }
            foreach (EquipmentFatalInterceptDefinition intercept in binding.FatalIntercepts)
            {
                if (
                    intercept != null
                    && intercept.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
                )
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool BindingUsesPersistentWorldPeriod(
        EquipmentAbilityBindingDefinition binding,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        if (binding == null)
            return false;
        foreach (EquipmentGrantedActionDefinition action in binding.GrantedActions)
        {
            if (
                action != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(action.UsagePeriodKind)
            )
            {
                return true;
            }
        }
        foreach (EquipmentFatalInterceptDefinition intercept in binding.FatalIntercepts)
        {
            if (
                intercept != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(
                    intercept.UsagePeriodKind
                )
            )
            {
                return true;
            }
        }
        foreach (EquipmentAbilityStateSchemaDefinition schema in binding.StateSchemas)
        {
            if (schema == null)
                continue;
            if (
                IsPersistentWorldPeriodText(schema.ResetTiming)
                || (
                    schema.OwnerScope == new StringName("equipment_instance")
                    && schema.ResetTiming == new StringName("never")
                )
            )
            {
                return true;
            }
        }
        foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
        {
            if (reaction == null)
                continue;
            if (IsPersistentWorldPeriodText(reaction.OnceScope))
                return true;
            if (ReactionActionsUsePersistentState(binding, reaction.Actions, bindingDefinitions))
                return true;
            if (reaction.OutcomeTable != null)
            {
                foreach (EquipmentOutcomeEntryDefinition entry in reaction.OutcomeTable.Entries)
                {
                    if (
                        entry != null
                        && ReactionActionsUsePersistentState(
                            binding,
                            entry.Actions,
                            bindingDefinitions
                        )
                    )
                    {
                        return true;
                    }
                }
            }
        }
        foreach (EquipmentDefenseProfileDefinition profile in binding.GetProfiles<EquipmentDefenseProfileDefinition>())
            if (
                profile is EquipmentLowHpRecoveryDefenseDefinition lowHp
                && IsPersistentWorldPeriodText(lowHp.UsagePeriodKind)
            )
                return true;
        foreach (EquipmentIncomingDamageConversionDefinition profile in binding.GetProfiles<EquipmentIncomingDamageConversionDefinition>())
            if (
                profile != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(profile.UsagePeriodKind)
            )
                return true;
        foreach (EquipmentPredeterminedRollProfileDefinition profile in binding.GetProfiles<EquipmentPredeterminedRollProfileDefinition>())
            if (
                profile != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(profile.UsagePeriodKind)
            )
                return true;
        foreach (EquipmentRescueRelocationDefinition profile in binding.GetProfiles<EquipmentRescueRelocationDefinition>())
            if (
                profile != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(profile.UsagePeriodKind)
            )
                return true;
        foreach (EquipmentRetaliationDefinition profile in binding.GetProfiles<EquipmentRetaliationDefinition>())
            if (
                profile != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(profile.UsagePeriodKind)
            )
                return true;
        foreach (EquipmentTemporaryHitPointDefinition profile in binding.GetProfiles<EquipmentTemporaryHitPointDefinition>())
            if (
                profile != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(profile.UsagePeriod)
            )
                return true;
        foreach (EquipmentMeleeBurstDefinition profile in binding.GetProfiles<EquipmentMeleeBurstDefinition>())
            if (
                profile != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(profile.UsagePeriod)
            )
                return true;
        foreach (EquipmentSaveModifierDefinition profile in binding.GetProfiles<EquipmentSaveModifierDefinition>())
            if (
                profile != null
                && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(profile.UsagePeriod)
            )
                return true;
        foreach (EquipmentSpellAbsorptionProfileDefinition profile in binding.GetProfiles<EquipmentSpellAbsorptionProfileDefinition>())
            if (profile != null && IsPersistentWorldPeriodText(profile.UsagePeriod))
                return true;
        return false;
    }

    private static bool ReactionActionsUsePersistentState(
        EquipmentAbilityBindingDefinition owningBinding,
        IReadOnlyList<EquipmentAbilityActionDefinition> actions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        if (actions == null)
            return false;
        foreach (EquipmentAbilityActionDefinition action in actions)
        {
            if (action?.PayloadDefinition is not ModifyAbilityStateActionPayloadDefinition modify)
                continue;
            EquipmentAbilityBindingDefinition targetBinding =
                modify.BindingId != ""
                && bindingDefinitions != null
                && bindingDefinitions.TryGetValue(
                    modify.BindingId,
                    out EquipmentAbilityBindingDefinition resolved
                )
                    ? resolved
                    : owningBinding;
            if (targetBinding == null)
                continue;
            foreach (EquipmentAbilityStateSchemaDefinition schema in targetBinding.StateSchemas)
            {
                if (schema == null || schema.StateKey != modify.StateKey)
                    continue;
                if (
                    IsPersistentWorldPeriodText(schema.ResetTiming)
                    || (
                        schema.OwnerScope == new StringName("equipment_instance")
                        && schema.ResetTiming == new StringName("never")
                    )
                )
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool IsPersistentWorldPeriodText(StringName rawPeriod) =>
        rawPeriod != ""
        && EquipmentAbilityUsagePeriodKinds.TryParse(
            rawPeriod,
            out EquipmentAbilityUsagePeriodKind period
        )
        && EquipmentAbilityUsagePeriodKinds.IsPersistentWorldPeriod(period);

    private void AppendModifierErrors(
        GearSetThresholdDefinition threshold,
        string thresholdPath
    )
    {
        var seenAttributeIds = new HashSet<StringName>();
        for (int index = 0; index < threshold.AttributeModifiers.Count; index++)
        {
            AttributeModifierDefinition modifier = threshold.AttributeModifiers[index];
            string path = $"{thresholdPath}.attribute_modifiers[{index}]";
            if (modifier == null)
            {
                _definitionValidationErrors.Add($"{path} must not be null.");
                continue;
            }
            if (modifier.AttributeId == "")
                _definitionValidationErrors.Add($"{path}.attribute_id must be non-empty.");
            else if (!seenAttributeIds.Add(modifier.AttributeId))
                _definitionValidationErrors.Add(
                    $"{path}.attribute_id duplicates direct threshold attribute {modifier.AttributeId}."
                );
            else if (!AttributeContentRules.IsRecognizedAttributeId(modifier.AttributeId))
                _definitionValidationErrors.Add(
                    $"{path}.attribute_id {modifier.AttributeId} is not a recognized base/resource/combat/derived attribute id."
                );
            if (!AttributeModifier.IsValidMode(modifier.Mode))
                _definitionValidationErrors.Add($"{path}.mode {modifier.Mode} is unsupported.");
        }
    }

    private void AppendTraitErrors(
        GearSetDefinition definition,
        GearSetThresholdDefinition threshold,
        string thresholdPath,
        IReadOnlySet<StringName> mandatoryIds,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        ItemDefinition anchorItem = null;
        if (itemDefinitions != null && definition.UsageAnchorItemId != "")
            itemDefinitions.TryGetValue(definition.UsageAnchorItemId, out anchorItem);
        var seenTraitIds = new HashSet<StringName>();
        for (int index = 0; index < threshold.GrantedTraitIds.Count; index++)
        {
            StringName traitId = threshold.GrantedTraitIds[index];
            string path = $"{thresholdPath}.granted_trait_ids[{index}]";
            if (traitId == "")
            {
                _definitionValidationErrors.Add($"{path} must be non-empty.");
                continue;
            }
            if (!seenTraitIds.Add(traitId))
                _definitionValidationErrors.Add($"{path} duplicates {traitId}.");
            if (
                traitDefinitions == null
                || !traitDefinitions.TryGetValue(traitId, out TraitDefinition traitDefinition)
                || traitDefinition == null
            )
            {
                _definitionValidationErrors.Add($"{path} references missing trait {traitId}.");
                continue;
            }
            if (!TraitContentRules.IsSourceKindAllowed(traitDefinition, TraitSourceKind.GearSetThreshold))
                _definitionValidationErrors.Add(
                    $"{path} trait {traitId} must allow gear_set_threshold."
                );
            AppendTraitBindingSourceKindErrors(path, traitId, bindingDefinitions);
            foreach (AttributeModifierDefinition traitModifier in traitDefinition.AttributeModifiers)
            {
                if (
                    traitModifier == null
                    || traitModifier.AttributeId == ""
                    || !HasDirectThresholdAttribute(threshold, traitModifier.AttributeId)
                )
                {
                    continue;
                }
                _definitionValidationErrors.Add(
                    $"{path} trait {traitId} duplicates direct threshold attribute {traitModifier.AttributeId}."
                );
            }

            if (
                GrantsPersistentWorldPeriodAbility(traitId, bindingDefinitions)
                && threshold.RequiredPieceCount < definition.MemberItemIds.Count
                && !mandatoryIds.Contains(definition.UsageAnchorItemId)
            )
            {
                _definitionValidationErrors.Add(
                    $"{path} grants a persistent world-period ability before the full-set threshold; usage_anchor_item_id {definition.UsageAnchorItemId} must be mandatory."
                );
            }

            if (GrantsInstanceAnchoredPerBattleAbility(traitId, bindingDefinitions))
            {
                if (
                    threshold.RequiredPieceCount < definition.MemberItemIds.Count
                    && !mandatoryIds.Contains(definition.UsageAnchorItemId)
                )
                {
                    _definitionValidationErrors.Add(
                        $"{path} grants an instance-anchored per_battle ability before the full-set threshold; declare usage_owner_kind=gear_set_battle or make usage_anchor_item_id {definition.UsageAnchorItemId} mandatory."
                    );
                }
                if (
                    anchorItem != null
                    && !WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(anchorItem)
                )
                {
                    _definitionValidationErrors.Add(
                        $"{path} grants an instance-anchored per_battle ability on non-unique anchor {definition.UsageAnchorItemId}; declare usage_owner_kind=gear_set_battle to prevent mid-battle duplicate swap resets."
                    );
                }
            }
        }
    }

    private void AppendTraitBindingSourceKindErrors(
        string path,
        StringName traitId,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindingDefinitions
    )
    {
        // 引用 threshold trait 的 binding 必须显式允许 gear_set_threshold source；
        // 否则投影会静默跳过该 binding，阈值能力永远不会出现。trait 存在但没有任何
        // binding 引用是合法的（纯抗性/豁免 trait），不在此拒绝。binding 侧的 trait/skill
        // 引用存在性由 EquipmentAbilityBindingValidator 负责，这里不重复校验。
        if (bindingDefinitions == null)
            return;
        StringName sourceKind = TraitContentRules.ToStringName(TraitSourceKind.GearSetThreshold);
        foreach (EquipmentAbilityBindingDefinition binding in bindingDefinitions.Values)
        {
            if (binding == null || binding.TraitId != traitId)
                continue;
            if (binding.AllowedSourceKinds.Contains(sourceKind))
                continue;
            _definitionValidationErrors.Add(
                $"{path} trait {traitId} is referenced by binding {binding.BindingId} that does not allow gear_set_threshold."
            );
        }
    }

    private static bool HasDirectThresholdAttribute(
        GearSetThresholdDefinition threshold,
        StringName attributeId
    )
    {
        foreach (AttributeModifierDefinition modifier in threshold.AttributeModifiers)
        {
            if (modifier?.AttributeId == attributeId)
                return true;
        }
        return false;
    }

    private List<GearSetDefinition> SortedDefinitions()
    {
        var result = new List<GearSetDefinition>(_definitions.Values);
        result.Sort(
            (left, right) =>
                string.CompareOrdinal(
                    left?.GearSetId.ToString() ?? "",
                    right?.GearSetId.ToString() ?? ""
                )
        );
        return result;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
