using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleHudEquipmentPanelProjector
{
    internal const int ChangeEquipmentApCost = 2;
    internal const string DefaultFailureMessage = "该实例当前不能装备。";

    private sealed class EquipmentPreviewRule
    {
        public bool allowed;
        public StringName slot_id = "";
        public string message = "";
        public IReadOnlyList<BattleHudBackpackSlotLegalitySnapshot> slot_legalities =
            Array.Empty<BattleHudBackpackSlotLegalitySnapshot>();
    }

    private string _equipmentPreviewCacheSignature = "";
    private readonly Dictionary<string, EquipmentPreviewRule> _equipmentPreviewCache = new();

    internal void Clear()
    {
        _equipmentPreviewCacheSignature = "";
        _equipmentPreviewCache.Clear();
    }

    internal BattleHudEquipmentPanelSnapshot BuildEquipmentPanelSnapshot(
        IBattleHudContext context,
        BattleState battleState,
        BattleUnitState activeUnit,
        string resourceSummary
    )
    {
        const string title = "队伍随身背包";
        const string meta = "可为当前行动成员更换随身装备；仓库物品需在据点取出。";
        if (battleState == null)
        {
            return new BattleHudEquipmentPanelSnapshot(
                title,
                meta,
                "",
                "无当前行动单位",
                ChangeEquipmentApCost,
                false,
                "当前没有可换装单位。",
                Array.Empty<BattleHudEquipmentSlotSnapshot>(),
                Array.Empty<BattleHudBackpackEntrySnapshot>(),
                "正在读取背包装备。"
            );
        }

        string activeUnitId = activeUnit?.unit_id.ToString() ?? "";
        string activeUnitName = BattleHudFormatting.FormatUnitName(activeUnit, "无当前行动单位");
        string disabledReason = GetChangeEquipmentDisabledReason(battleState, activeUnit);
        IReadOnlyList<BattleHudEquipmentSlotSnapshot> slots = BuildEquipmentSlotEntries(
            context,
            activeUnit
        );
        IReadOnlyList<BattleHudBackpackEntrySnapshot> backpackEntries =
            BuildBackpackEquipmentEntries(context, battleState, activeUnit, disabledReason);
        string defenseSummary = BattleEquipmentDefensePresentation.BuildSummary(
            battleState,
            activeUnit
        );
        return new BattleHudEquipmentPanelSnapshot(
            title,
            meta,
            activeUnitId,
            activeUnitName,
            ChangeEquipmentApCost,
            string.IsNullOrEmpty(disabledReason),
            disabledReason,
            slots,
            backpackEntries,
            $"当前行动单位：{activeUnitName}  |  换装消耗 {ChangeEquipmentApCost} AP  |  背包装备 {backpackEntries.Count} 件"
                + (defenseSummary.Length > 0 ? "\n" + defenseSummary : "")
                + (!string.IsNullOrEmpty(resourceSummary) ? "\n" + resourceSummary : "")
        );
    }

    private static string GetChangeEquipmentDisabledReason(
        BattleState battleState,
        BattleUnitState activeUnit
    )
    {
        if (battleState == null)
            return "战斗状态不可用。";
        if (activeUnit == null)
            return "当前没有可换装单位。";
        if (battleState.active_unit_id != activeUnit.unit_id)
            return "只能为当前行动单位自己换装。";
        if (battleState.PhaseKind != BattlePhaseKind.UnitActing)
            return "当前阶段不能换装。";
        if (!BattleHudFormatting.IsEmpty(battleState.modal_state))
            return "当前有待处理的战斗流程，暂时无法换装。";
        if (activeUnit.ControlModeKind != BattleUnitControlMode.Manual)
            return "当前行动单位不是手动控制，不能换装。";
        if (activeUnit.GetCurrentAp() < ChangeEquipmentApCost)
            return $"AP不足，换装需要 {ChangeEquipmentApCost} 点 AP。";
        return "";
    }

    private static IReadOnlyList<BattleHudEquipmentSlotSnapshot> BuildEquipmentSlotEntries(
        IBattleHudContext context,
        BattleUnitState activeUnit
    )
    {
        var entries = new List<BattleHudEquipmentSlotSnapshot>();
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
            BattleHudFormatting.GetItemDefinitions(context);
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions =
            context?.GetTraitDefinitions();
        EquipmentState equipmentView = activeUnit?.GetEquipmentView() as EquipmentState;
        foreach (StringName slotId in EquipmentRules.GetAllSlotIdsTyped())
        {
            StringName itemId = equipmentView != null
                ? ProgressionDataUtils.to_string_name(equipmentView.GetEquippedItemId(slotId))
                : new StringName("");
            StringName entrySlotId = equipmentView != null
                ? ProgressionDataUtils.to_string_name(equipmentView.GetEntrySlotForSlot(slotId))
                : new StringName("");
            bool isFilled =
                !BattleHudFormatting.IsEmpty(itemId) && !BattleHudFormatting.IsEmpty(entrySlotId);
            IReadOnlyList<StringName> occupiedSlotIds = isFilled
                ? equipmentView.GetOccupiedSlotIdsForEntryTyped(entrySlotId)
                : Array.Empty<StringName>();
            bool isEntrySlot = isFilled && entrySlotId == slotId;
            ItemDefinition itemDefinition = isFilled
                ? BattleHudFormatting.GetItemDefinition(itemDefinitions, itemId)
                : null;
            entries.Add(
                new BattleHudEquipmentSlotSnapshot(
                    slotId.ToString(),
                    EquipmentRules.GetSlotLabel(slotId),
                    isFilled,
                    isEntrySlot,
                    isFilled ? entrySlotId.ToString() : "",
                    isFilled ? itemId.ToString() : "",
                    isFilled ? GetItemDisplayName(itemDefinitions, itemId) : "空",
                    isFilled
                        ? ProgressionDataUtils
                            .to_string_name(equipmentView.GetEquippedInstanceId(slotId))
                            .ToString()
                        : "",
                    StringifyStringNameArray(occupiedSlotIds),
                    BuildSlotLabels(occupiedSlotIds),
                    isEntrySlot,
                    isFilled && !isEntrySlot
                        ? $"该槽位由 {EquipmentRules.GetSlotLabel(entrySlotId)} 占用，请从入口槽卸下。"
                        : "",
                    isFilled ? GetItemIcon(itemDefinition) : "",
                    isFilled ? BuildItemComparisonSummary(itemDefinition, traitDefinitions) : ""
                )
            );
        }
        return entries;
    }

    private IReadOnlyList<BattleHudBackpackEntrySnapshot> BuildBackpackEquipmentEntries(
        IBattleHudContext context,
        BattleState battleState,
        BattleUnitState activeUnit,
        string disabledReason
    )
    {
        var entries = new List<BattleHudBackpackEntrySnapshot>();
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
            BattleHudFormatting.GetItemDefinitions(context);
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions =
            context?.GetTraitDefinitions();
        WarehouseState backpackView = battleState?.GetPartyBackpackView();
        if (backpackView == null)
            return entries;

        string previewCacheSignature = "";
        if (context != null)
        {
            previewCacheSignature = BuildEquipmentPreviewCacheSignature(
                context,
                battleState,
                activeUnit,
                backpackView
            );
            SyncEquipmentPreviewCacheSignature(previewCacheSignature);
        }
        else
        {
            Clear();
        }

        foreach (
            EquipmentInstanceState instance in backpackView.GetNonEmptyEquipmentInstancesTyped()
        )
        {
            if (instance == null)
                continue;
            StringName itemId = ProgressionDataUtils.to_string_name(instance.item_id);
            StringName instanceId = ProgressionDataUtils.to_string_name(instance.instance_id);
            ItemDefinition itemDefinition = BattleHudFormatting.GetItemDefinition(
                itemDefinitions,
                itemId
            );
            var allowedSlotIds = new List<StringName>();
            string entryDisabledReason = disabledReason;
            if (itemDefinition == null)
            {
                if (string.IsNullOrEmpty(entryDisabledReason))
                    entryDisabledReason = "装备数据不可用。";
            }
            else if (!itemDefinition.IsEquipment())
            {
                if (string.IsNullOrEmpty(entryDisabledReason))
                    entryDisabledReason =
                        $"{GetItemDisplayName(itemDefinitions, itemId)} 不是可装备物品。";
            }
            else
            {
                allowedSlotIds = ToStringNameArray(itemDefinition.GetEquipmentSlotIdsTyped());
                if (allowedSlotIds.Count == 0 && string.IsNullOrEmpty(entryDisabledReason))
                    entryDisabledReason =
                        $"{GetItemDisplayName(itemDefinitions, itemId)} 当前没有可用装备槽。";
            }

            StringName defaultSlot =
                allowedSlotIds.Count > 0 ? allowedSlotIds[0] : new StringName("");
            IReadOnlyList<BattleHudBackpackSlotLegalitySnapshot> slotLegalities =
                Array.Empty<BattleHudBackpackSlotLegalitySnapshot>();
            if (string.IsNullOrEmpty(entryDisabledReason) && context != null)
            {
                EquipmentPreviewRule previewRule = PreviewBackpackEquipmentEntryChange(
                    context,
                    activeUnit,
                    itemDefinition,
                    itemId,
                    instanceId,
                    allowedSlotIds,
                    previewCacheSignature
                );
                if (previewRule != null)
                {
                    slotLegalities = previewRule.slot_legalities;
                    if (previewRule.allowed)
                        defaultSlot = previewRule.slot_id;
                    else
                        entryDisabledReason = ResolveEquipmentPreviewFailureMessage(
                            previewRule.message
                        );
                }
            }
            if (slotLegalities.Count == 0 && allowedSlotIds.Count > 0)
            {
                slotLegalities = BuildUniformSlotLegalities(
                    itemDefinition,
                    allowedSlotIds,
                    string.IsNullOrEmpty(entryDisabledReason),
                    entryDisabledReason
                );
            }

            entries.Add(
                new BattleHudBackpackEntrySnapshot(
                    instanceId.ToString(),
                    itemId.ToString(),
                    GetItemDisplayName(itemDefinitions, itemId),
                    GetItemDescription(itemDefinition),
                    GetItemIcon(itemDefinition),
                    StringifyStringNameArray(allowedSlotIds),
                    BuildSlotLabels(allowedSlotIds),
                    defaultSlot.ToString(),
                    StringifyStringNameArray(GetFinalOccupiedSlotIds(itemDefinition, defaultSlot)),
                    string.IsNullOrEmpty(entryDisabledReason),
                    entryDisabledReason,
                    slotLegalities,
                    BuildItemComparisonSummary(itemDefinition, traitDefinitions)
                )
            );
        }
        return entries;
    }

    private EquipmentPreviewRule PreviewBackpackEquipmentEntryChange(
        IBattleHudContext context,
        BattleUnitState activeUnit,
        ItemDefinition itemDefinition,
        StringName itemId,
        StringName instanceId,
        IReadOnlyList<StringName> allowedSlotIds,
        string previewCacheSignature = ""
    )
    {
        if (
            activeUnit == null
            || BattleHudFormatting.IsEmpty(activeUnit.unit_id)
            || context == null
            || allowedSlotIds.Count == 0
        )
            return null;

        string cacheKey = BuildEquipmentPreviewCacheKey(
            activeUnit,
            itemId,
            instanceId,
            allowedSlotIds
        );
        if (
            !string.IsNullOrEmpty(previewCacheSignature)
            && _equipmentPreviewCache.TryGetValue(cacheKey, out EquipmentPreviewRule cachedRule)
        )
            return cachedRule;

        var slotLegalities = new List<BattleHudBackpackSlotLegalitySnapshot>(allowedSlotIds.Count);
        bool hasAllowedSlot = false;
        StringName firstAllowedSlot = allowedSlotIds[0];
        string firstFailureMessage = "";
        foreach (StringName slotId in allowedSlotIds)
        {
            BattleCommand command = BuildChangeEquipmentPreviewCommand(
                activeUnit,
                itemId,
                instanceId,
                slotId
            );
            BattlePreview preview = context.PreviewBattleCommand(command);
            bool slotAllowed = IsBattlePreviewAllowed(preview);
            string previewMessage = GetBattlePreviewMessage(preview);
            string slotDisabledReason = slotAllowed
                ? ""
                : ResolveEquipmentPreviewFailureMessage(previewMessage);
            slotLegalities.Add(
                new BattleHudBackpackSlotLegalitySnapshot(
                    slotId.ToString(),
                    slotAllowed,
                    slotDisabledReason,
                    StringifyStringNameArray(GetFinalOccupiedSlotIds(itemDefinition, slotId))
                )
            );
            if (slotAllowed)
            {
                if (!hasAllowedSlot)
                {
                    hasAllowedSlot = true;
                    firstAllowedSlot = slotId;
                }
            }
            else if (
                !string.IsNullOrEmpty(previewMessage)
                && string.IsNullOrEmpty(firstFailureMessage)
            )
            {
                firstFailureMessage = previewMessage;
            }
        }
        var rule = new EquipmentPreviewRule
        {
            allowed = hasAllowedSlot,
            slot_id = hasAllowedSlot ? firstAllowedSlot : allowedSlotIds[0],
            message = hasAllowedSlot
                ? ""
                : ResolveEquipmentPreviewFailureMessage(firstFailureMessage),
            slot_legalities = slotLegalities.AsReadOnly(),
        };
        StoreEquipmentPreviewRule(previewCacheSignature, cacheKey, rule);
        return rule;
    }

    private static IReadOnlyList<BattleHudBackpackSlotLegalitySnapshot> BuildUniformSlotLegalities(
        ItemDefinition itemDefinition,
        IReadOnlyList<StringName> allowedSlotIds,
        bool canEquip,
        string disabledReason
    )
    {
        var result = new List<BattleHudBackpackSlotLegalitySnapshot>(allowedSlotIds.Count);
        string effectiveReason = canEquip
            ? ""
            : ResolveEquipmentPreviewFailureMessage(disabledReason);
        foreach (StringName slotId in allowedSlotIds)
        {
            result.Add(
                new BattleHudBackpackSlotLegalitySnapshot(
                    slotId.ToString(),
                    canEquip,
                    effectiveReason,
                    StringifyStringNameArray(GetFinalOccupiedSlotIds(itemDefinition, slotId))
                )
            );
        }
        return result.AsReadOnly();
    }

    private static string ResolveEquipmentPreviewFailureMessage(string message) =>
        !string.IsNullOrEmpty(message) ? message : DefaultFailureMessage;

    private void SyncEquipmentPreviewCacheSignature(string signature)
    {
        if (signature == _equipmentPreviewCacheSignature)
            return;
        _equipmentPreviewCacheSignature = signature;
        _equipmentPreviewCache.Clear();
    }

    private void StoreEquipmentPreviewRule(
        string cacheSignature,
        string cacheKey,
        EquipmentPreviewRule rule
    )
    {
        if (string.IsNullOrEmpty(cacheSignature) || string.IsNullOrEmpty(cacheKey) || rule == null)
            return;
        _equipmentPreviewCache[cacheKey] = rule;
    }

    private static string BuildEquipmentPreviewCacheKey(
        BattleUnitState activeUnit,
        StringName itemId,
        StringName instanceId,
        IEnumerable<StringName> allowedSlotIds
    )
    {
        var slotParts = new List<string>();
        foreach (StringName slotId in allowedSlotIds)
            slotParts.Add(slotId.ToString());
        return $"{(activeUnit != null ? activeUnit.unit_id.ToString() : "")}:{itemId}:{instanceId}:{string.Join(",", slotParts)}";
    }

    private static string BuildEquipmentPreviewCacheSignature(
        IBattleHudContext context,
        BattleState battleState,
        BattleUnitState activeUnit,
        WarehouseState backpackView
    )
    {
        var parts = new List<string>
        {
            battleState != null ? battleState.battle_id.ToString() : "",
            battleState != null ? battleState.phase.ToString() : "",
            battleState != null ? battleState.modal_state.ToString() : "",
            battleState != null ? battleState.active_unit_id.ToString() : "",
            activeUnit != null ? activeUnit.unit_id.ToString() : "",
            activeUnit != null ? activeUnit.source_member_id.ToString() : "",
            activeUnit != null ? activeUnit.control_mode.ToString() : "",
            (activeUnit?.GetBodySize() ?? 0).ToString(),
            (activeUnit?.GetCurrentAp() ?? 0).ToString(),
            BuildPartyMemberRequirementSignature(
                context,
                activeUnit != null ? activeUnit.source_member_id : new StringName("")
            ),
            BuildStableAttributeRequirementSignature(
                context,
                activeUnit != null ? activeUnit.source_member_id : new StringName(""),
                activeUnit?.GetEquipmentView()
            ),
            BuildEquipmentViewSignature(activeUnit?.GetEquipmentView() as EquipmentState),
            BuildBackpackViewSignature(backpackView),
            context != null
                ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(context).ToString()
                : "",
        };
        return string.Join("|", parts);
    }

    private static string BuildPartyMemberRequirementSignature(
        IBattleHudContext context,
        StringName memberId
    )
    {
        if (BattleHudFormatting.IsEmpty(memberId))
            return "-";
        PartyMemberState memberState = BattleHudFormatting.GetPartyMemberState(context, memberId);
        if (memberState == null)
            return $"{memberId}:-";
        var professionParts = new List<string>();
        UnitProgress progression = memberState.progression as UnitProgress;
        if (progression != null)
        {
            foreach (StringName professionId in progression.GetSortedProfessionIdsTyped())
            {
                UnitProfessionProgress profession = progression.GetProfessionProgress(professionId);
                if (profession == null)
                    continue;
                professionParts.Add(
                    $"{ProgressionDataUtils.to_string_name(profession.profession_id)}:{profession.rank}:{(profession.is_active ? 1 : 0)}:{(profession.is_hidden ? 1 : 0)}"
                );
            }
        }
        return $"{memberId}:{memberState.body_size}:{string.Join(";", professionParts)}";
    }

    private static string BuildStableAttributeRequirementSignature(
        IBattleHudContext context,
        StringName memberId,
        EquipmentState equipmentView
    )
    {
        if (BattleHudFormatting.IsEmpty(memberId) || equipmentView == null)
            return "-";
        AttributeSnapshot snapshot =
            context?.GetMemberAttributeSnapshotForEquipmentView(memberId, equipmentView);
        if (snapshot == null)
            return $"{memberId}:-";
        var parts = new List<string>();
        foreach ((StringName attributeId, int value) in snapshot.GetAllValuesTyped())
            parts.Add($"{attributeId}:{value}");
        parts.Sort(StringComparer.Ordinal);
        return $"{memberId}:{string.Join(";", parts)}";
    }

    private static string BuildEquipmentViewSignature(EquipmentState equipmentView)
    {
        if (equipmentView == null)
            return "-";
        var parts = new List<string>();
        foreach (StringName slotId in EquipmentRules.GetAllSlotIdsTyped())
        {
            IReadOnlyList<StringName> occupiedSlotIds = Array.Empty<StringName>();
            StringName entrySlotId = ProgressionDataUtils.to_string_name(
                equipmentView.GetEntrySlotForSlot(slotId)
            );
            if (!BattleHudFormatting.IsEmpty(entrySlotId))
                occupiedSlotIds = equipmentView.GetOccupiedSlotIdsForEntryTyped(entrySlotId);
            parts.Add(
                $"{slotId}:{ProgressionDataUtils.to_string_name(equipmentView.GetEquippedItemId(slotId))}:{ProgressionDataUtils.to_string_name(equipmentView.GetEquippedInstanceId(slotId))}:{JoinStringNameArray(occupiedSlotIds)}"
            );
        }
        return string.Join(";", parts);
    }

    private static string BuildBackpackViewSignature(WarehouseState backpackView)
    {
        if (backpackView == null)
            return "-";
        var parts = new List<string>();
        foreach (
            EquipmentInstanceState instance in backpackView.GetNonEmptyEquipmentInstancesTyped()
        )
        {
            if (instance == null)
                continue;
            parts.Add(
                $"{ProgressionDataUtils.to_string_name(instance.instance_id)}:{ProgressionDataUtils.to_string_name(instance.item_id)}:{instance.rarity}:{instance.current_durability}"
            );
        }
        return string.Join(";", parts);
    }

    private static string JoinStringNameArray(IEnumerable<StringName> values)
    {
        var parts = new List<string>();
        if (values != null)
        {
            foreach (StringName value in values)
                parts.Add(value.ToString());
        }
        return string.Join(",", parts);
    }

    private static BattleCommand BuildChangeEquipmentPreviewCommand(
        BattleUnitState activeUnit,
        StringName itemId,
        StringName instanceId,
        StringName slotId
    ) =>
        new()
        {
            CommandKind = BattleCommandKind.ChangeEquipment,
            unit_id = activeUnit.unit_id,
            target_unit_id = activeUnit.unit_id,
            EquipmentOperationKind = BattleEquipmentOperationKind.Equip,
            equipment_slot_id = slotId,
            equipment_item_id = itemId,
            equipment_instance_id = instanceId,
        };

    private static bool IsBattlePreviewAllowed(BattlePreview preview) =>
        preview != null && preview.allowed;

    private static string GetBattlePreviewMessage(BattlePreview preview) =>
        preview != null && preview.LogLinesTyped.Count > 0 ? preview.LogLinesTyped[^1] : "";

    private static IReadOnlyList<StringName> GetFinalOccupiedSlotIds(
        ItemDefinition itemDefinition,
        StringName entrySlotId
    ) =>
        itemDefinition == null || BattleHudFormatting.IsEmpty(entrySlotId)
            ? Array.Empty<StringName>()
            : ToStringNameArray(itemDefinition.GetFinalOccupiedSlotIdsTyped(entrySlotId));

    private static List<StringName> ToStringNameArray(IEnumerable<StringName> values)
    {
        var result = new List<StringName>();
        if (values != null)
        {
            foreach (StringName value in values)
                result.Add(value);
        }
        return result;
    }

    private static string GetItemDisplayName(
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        StringName itemId
    )
    {
        ItemDefinition itemDefinition = BattleHudFormatting.GetItemDefinition(
            itemDefinitions,
            itemId
        );
        return itemDefinition != null && !string.IsNullOrEmpty(itemDefinition.DisplayName)
            ? itemDefinition.DisplayName
            : itemId.ToString();
    }

    private static string GetItemDescription(ItemDefinition itemDefinition) =>
        itemDefinition != null && !string.IsNullOrEmpty(itemDefinition.Description)
            ? itemDefinition.Description
            : "暂无说明。";

    private static string GetItemIcon(ItemDefinition itemDefinition) =>
        itemDefinition != null ? itemDefinition.IconAssetId : "";

    private static string BuildItemComparisonSummary(
        ItemDefinition itemDefinition,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions
    )
    {
        if (itemDefinition == null)
            return "";
        var parts = new List<string>();
        string typeLabel = GetEquipmentTypeLabel(itemDefinition.EquipmentTypeKind);
        if (!string.IsNullOrEmpty(typeLabel))
            parts.Add(typeLabel);

        WeaponProfileDefinition profile = itemDefinition.WeaponProfile;
        if (profile != null)
        {
            var damageParts = new List<string>();
            if (profile.OneHandedDice != null)
                damageParts.Add(profile.OneHandedDice.ToRollLabel());
            if (profile.TwoHandedDice != null)
            {
                string twoHanded = profile.TwoHandedDice.ToRollLabel();
                if (damageParts.Count == 0 || damageParts[0] != twoHanded)
                    damageParts.Add(twoHanded);
            }
            if (damageParts.Count > 0)
                parts.Add($"伤害 {string.Join(" / ", damageParts)}");
            int range = itemDefinition.GetWeaponAttackRange();
            if (range > 0)
                parts.Add($"射程 {range}");
            var propertyLabels = new List<string>();
            foreach (StringName property in profile.GetPropertiesTyped())
            {
                string label = GetWeaponPropertyLabel(property);
                if (!string.IsNullOrEmpty(label))
                    propertyLabels.Add(label);
            }
            if (propertyLabels.Count > 0)
                parts.Add(string.Join("、", propertyLabels));
        }

        if (itemDefinition.IsArmor() && itemDefinition.MaxDexBonus >= 0)
            parts.Add($"敏捷上限 {itemDefinition.MaxDexBonus}");

        var modifierParts = new List<string>();
        foreach (AttributeModifierDefinition modifier in itemDefinition.AttributeModifiers)
        {
            if (modifier == null)
                continue;
            StringName attributeId = modifier.AttributeId;
            int value = modifier.GetValueForRank(1);
            if (BattleHudFormatting.IsEmpty(attributeId) || value == 0)
                continue;
            modifierParts.Add($"{CharacterAttributeDisplayText.GetLabel(attributeId)} {value:+0;-0;0}");
        }
        if (modifierParts.Count > 0)
            parts.Add(string.Join("、", modifierParts));

        var traitParts = new List<string>();
        if (traitDefinitions != null)
        {
            foreach (StringName traitId in itemDefinition.GetTraitIdsTyped())
            {
                if (
                    traitDefinitions.TryGetValue(traitId, out TraitDefinition traitDef)
                    && traitDef != null
                    && !string.IsNullOrEmpty(traitDef.DisplayName)
                )
                    traitParts.Add(traitDef.DisplayName);
            }
        }
        if (traitParts.Count > 0)
            parts.Add($"词条：{string.Join("、", traitParts)}");

        if (parts.Count > 0)
            return string.Join(" · ", parts);
        return !string.IsNullOrEmpty(itemDefinition.Description) ? itemDefinition.Description : "";
    }

    private static string GetEquipmentTypeLabel(ItemEquipmentTypeKind equipmentTypeKind) =>
        equipmentTypeKind switch
        {
            ItemEquipmentTypeKind.Weapon => "武器",
            ItemEquipmentTypeKind.Armor => "防具",
            ItemEquipmentTypeKind.Accessory => "饰品",
            _ => "",
        };

    private static string GetWeaponPropertyLabel(StringName property)
    {
        if (property == (StringName)"finesse")
            return "灵巧";
        if (property == (StringName)"light")
            return "轻型";
        if (property == (StringName)"reach")
            return "触及";
        if (property == (StringName)"thrown")
            return "投掷";
        if (property == (StringName)"two_handed")
            return "双手";
        if (property == (StringName)"versatile")
            return "多用";
        return "";
    }

    private static IReadOnlyList<string> BuildSlotLabels(IEnumerable<StringName> slotIds)
    {
        var labels = new List<string>();
        if (slotIds != null)
        {
            foreach (StringName slotId in slotIds)
                labels.Add(EquipmentRules.GetSlotLabel(slotId));
        }
        return labels;
    }

    private static IReadOnlyList<string> StringifyStringNameArray(IEnumerable<StringName> values)
    {
        var result = new List<string>();
        if (values != null)
        {
            foreach (StringName value in values)
                result.Add(value.ToString());
        }
        return result;
    }
}
