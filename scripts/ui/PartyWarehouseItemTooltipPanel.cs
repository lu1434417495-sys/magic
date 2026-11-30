using System;
using System.Collections.Generic;
using Godot;

public partial class PartyWarehouseItemTooltipPanel : ItemTooltipPanel
{
    internal WarehouseInventoryEntrySnapshot DisplayedEntry { get; private set; }

    public override void _ExitTree()
    {
        if (IsQueuedForDeletion())
            DisplayedEntry = null;
        base._ExitTree();
    }

    internal void ShowEntry(
        WarehouseInventoryEntrySnapshot entry,
        Texture2D iconTexture,
        string selectedTargetMemberName,
        Rect2 anchorGlobalRect,
        Vector2 viewportSize,
        Control anchorControl
    )
    {
        if (entry == null)
        {
            HideTooltip();
            return;
        }

        Color accent = PartyWarehouseSlotTile.GetEntryAccentColor(entry);
        string title = string.IsNullOrWhiteSpace(entry.DisplayName)
            ? entry.ItemId.ToString()
            : entry.DisplayName;
        Color titleColor = ResolveTitleColor(entry, accent);

        string categoryName = PartyWarehouseSlotTile.GetCategoryDisplayName(entry);
        string rarityName = PartyWarehouseSlotTile.GetRarityDisplayName(entry.Rarity);
        string storageModeName = ResolveStorageModeName(entry);

        WarehouseEquipmentDetailsSnapshot equipmentDetails = entry.EquipmentDetails;
        IReadOnlyList<WarehouseGearSetSnapshot> gearSets = entry.GearSets;
        bool hasStructuredEquipmentData =
            equipmentDetails != null || (gearSets != null && gearSets.Count > 0);

        string subtitle;
        Color subtitleColor;
        ItemTooltipMetricData[] metrics;
        string metaSummary;
        IReadOnlyList<ItemTooltipEntryData> tooltipEntries = Array.Empty<ItemTooltipEntryData>();
        string description = entry.Description ?? "";

        if (entry.HasEquipmentInstance || hasStructuredEquipmentData)
        {
            if (!hasStructuredEquipmentData)
            {
                subtitle = entry.IsWorldUnique
                    ? $"世界唯一 · {rarityName} · {categoryName} · {storageModeName}"
                    : $"{rarityName} · {categoryName} · {storageModeName}";
                subtitleColor = accent.Lerp(InkColor, 0.25f);
                metrics = new[]
                {
                    new ItemTooltipMetricData(
                        "品质",
                        $"{rarityName} ({entry.Rarity})",
                        accent.Lerp(InkColor, 0.2f)
                    ),
                    new ItemTooltipMetricData("耐久", entry.CurrentDurability.ToString(), InkColor),
                    new ItemTooltipMetricData("同类总数", entry.TotalQuantity.ToString(), InkColor),
                };
                metaSummary = entry.IsWorldUnique
                    ? $"世界唯一 · {storageModeName} · 品质：{rarityName} ({entry.Rarity}) · 耐久：{entry.CurrentDurability} · 同类总数：{entry.TotalQuantity}"
                    : $"{storageModeName} · 品质：{rarityName} ({entry.Rarity}) · 耐久：{entry.CurrentDurability} · 同类总数：{entry.TotalQuantity}";
            }
            else
            {
                string equipmentTypeLabel = !string.IsNullOrWhiteSpace(
                    equipmentDetails?.EquipmentTypeLabel
                )
                    ? equipmentDetails.EquipmentTypeLabel.Trim()
                    : categoryName;
                List<string> allowedSlotLabels = CollectNonEmptyStrings(
                    equipmentDetails?.AllowedSlotLabels
                );
                string allowedSlotsText = string.Join("、", allowedSlotLabels);

                var subtitleParts = new List<string>(5);
                if (entry.IsWorldUnique)
                    subtitleParts.Add("世界唯一");
                subtitleParts.Add(rarityName);
                subtitleParts.Add(equipmentTypeLabel);
                if (!string.IsNullOrEmpty(allowedSlotsText))
                    subtitleParts.Add(allowedSlotsText);
                subtitleParts.Add(storageModeName);
                subtitle = string.Join(" · ", subtitleParts);
                subtitleColor = accent.Lerp(InkColor, 0.25f);

                int maxDurability = equipmentDetails?.MaxDurability ?? 0;
                string durabilityText;
                Color durabilityColor;
                if (maxDurability > 0)
                {
                    float ratio = Mathf.Clamp(
                        (float)entry.CurrentDurability / maxDurability,
                        0f,
                        1f
                    );
                    durabilityText = $"{entry.CurrentDurability} / {maxDurability}";
                    durabilityColor = ResolveDurabilityColor(ratio);
                }
                else
                {
                    durabilityText = entry.CurrentDurability.ToString();
                    durabilityColor = InkColor;
                }

                metrics = new[]
                {
                    new ItemTooltipMetricData(
                        "品质",
                        $"{rarityName} ({entry.Rarity})",
                        accent.Lerp(InkColor, 0.2f)
                    ),
                    new ItemTooltipMetricData("耐久", durabilityText, durabilityColor),
                    new ItemTooltipMetricData("同类总数", entry.TotalQuantity.ToString(), InkColor),
                };

                var metaParts = new List<string>(6);
                if (entry.IsWorldUnique)
                    metaParts.Add("世界唯一");
                metaParts.Add(storageModeName);
                metaParts.Add($"品质：{rarityName} ({entry.Rarity})");
                metaParts.Add($"耐久：{durabilityText}");
                metaParts.Add($"同类总数：{entry.TotalQuantity}");
                if (!string.IsNullOrEmpty(allowedSlotsText))
                    metaParts.Add($"可装备槽位：{allowedSlotsText}");
                metaSummary = string.Join(" · ", metaParts);

                List<ItemTooltipEntryData> structuredEntries = BuildStructuredEquipmentEntries(
                    equipmentDetails,
                    gearSets
                );
                tooltipEntries = structuredEntries;
                description = structuredEntries.Count > 0 ? "" : (entry.Description ?? "");
            }
        }
        else if (entry.IsStackable)
        {
            subtitle = entry.IsWorldUnique
                ? $"世界唯一 · {categoryName} · {storageModeName}"
                : $"{categoryName} · {storageModeName}";
            subtitleColor = entry.IsWorldUnique
                ? accent.Lerp(InkColor, 0.25f)
                : accent.Lerp(MutedColor, 0.35f);
            metrics = new[]
            {
                new ItemTooltipMetricData("当前堆叠", $"{entry.Quantity}/{entry.StackLimit}", InkColor),
                new ItemTooltipMetricData("同类总数", entry.TotalQuantity.ToString(), InkColor),
                new ItemTooltipMetricData("堆叠上限", entry.StackLimit.ToString(), GoldColor),
            };
            metaSummary =
                $"{storageModeName} · 当前堆叠：{entry.Quantity}/{entry.StackLimit} · 同类总数：{entry.TotalQuantity} · 规则：每堆上限 {entry.StackLimit}";
        }
        else
        {
            subtitle = entry.IsWorldUnique
                ? $"世界唯一 · {categoryName} · {storageModeName}"
                : $"{categoryName} · {storageModeName}";
            subtitleColor = entry.IsWorldUnique
                ? accent.Lerp(InkColor, 0.25f)
                : accent.Lerp(MutedColor, 0.35f);
            metrics = new[]
            {
                new ItemTooltipMetricData("数量", entry.Quantity.ToString(), InkColor),
                new ItemTooltipMetricData("同类总数", entry.TotalQuantity.ToString(), InkColor),
                new ItemTooltipMetricData("规则", "独立占格", GoldColor),
            };
            metaSummary =
                $"{storageModeName} · 数量：{entry.Quantity} · 同类总数：{entry.TotalQuantity} · 规则：不可堆叠，按实例独立占格";
        }

        string calloutText = "";
        ItemTooltipCalloutTone calloutTone = ItemTooltipCalloutTone.Neutral;
        string skillBookCallout = "";
        if (entry.IsSkillBook)
        {
            string skillName = string.IsNullOrWhiteSpace(entry.GrantedSkillName)
                ? entry.GrantedSkillId.ToString()
                : entry.GrantedSkillName;
            skillBookCallout = $"技能书效果：使目标角色学会 {skillName}。";
            if (!string.IsNullOrWhiteSpace(selectedTargetMemberName))
                skillBookCallout += $"\n当前目标：{selectedTargetMemberName}";
        }

        if (entry.IsWorldUnique)
        {
            calloutText = string.IsNullOrEmpty(skillBookCallout)
                ? "世界唯一装备"
                : $"世界唯一装备\n{skillBookCallout}";
            calloutTone = ItemTooltipCalloutTone.Gold;
        }
        else if (!string.IsNullOrEmpty(skillBookCallout))
        {
            calloutText = skillBookCallout;
            calloutTone = ItemTooltipCalloutTone.SkillBook;
        }

        string storageRuleSummary = entry.IsStackable
            ? $"每堆上限 {entry.StackLimit}"
            : "按实例独立占格";
        string actionHint = entry.HasEquipmentInstance
            ? "点击选中以执行装备或丢弃操作"
            : "点击选中以执行使用或丢弃操作";
        string footerHint = $"{actionHint} · {storageRuleSummary}";

        DisplayedEntry = entry;
        ShowTooltip(
            new ItemTooltipData
            {
                Title = title,
                Subtitle = subtitle,
                AccentColor = accent,
                TitleColorOverride = titleColor,
                SubtitleColorOverride = subtitleColor,
                IconTexture = iconTexture,
                Metrics = metrics,
                MetaSummary = metaSummary,
                CalloutText = calloutText,
                CalloutTone = calloutTone,
                Entries = tooltipEntries,
                Description = description,
                FooterHint = footerHint,
            },
            anchorGlobalRect,
            viewportSize,
            anchorControl
        );
    }

    public override void HideTooltip()
    {
        DisplayedEntry = null;
        base.HideTooltip();
    }

    private static List<ItemTooltipEntryData> BuildStructuredEquipmentEntries(
        WarehouseEquipmentDetailsSnapshot details,
        IReadOnlyList<WarehouseGearSetSnapshot> gearSets
    )
    {
        var entries = new List<ItemTooltipEntryData>();
        var emittedTraitDescriptions = new HashSet<string>(StringComparer.Ordinal);
        var emittedNormalizedTexts = new HashSet<string>(StringComparer.Ordinal);

        if (details != null)
        {
            string damageLabel = (details.WeaponDamageLabel ?? "").Trim();
            if (!string.IsNullOrEmpty(damageLabel))
            {
                entries.Add(
                    new ItemTooltipEntryData("武器伤害", damageLabel, "", ItemTooltipEntryTone.Stat)
                );
                emittedNormalizedTexts.Add(NormalizeTooltipEntryText(damageLabel));
            }

            if (details.WeaponPropertyLabels != null)
            {
                foreach (string rawProp in details.WeaponPropertyLabels)
                {
                    string prop = (rawProp ?? "").Trim();
                    if (string.IsNullOrEmpty(prop))
                        continue;
                    entries.Add(
                        new ItemTooltipEntryData("武器特性", prop, "", ItemTooltipEntryTone.Stat)
                    );
                    emittedNormalizedTexts.Add(NormalizeTooltipEntryText(prop));
                }
            }

            if (details.IsArmor)
            {
                string maxDexText =
                    details.MaxDexBonus < 0 ? "不限" : details.MaxDexBonus.ToString();
                string armorText = $"护甲敏捷上限：{maxDexText}";
                entries.Add(
                    new ItemTooltipEntryData("防具", armorText, "", ItemTooltipEntryTone.Stat)
                );
                emittedNormalizedTexts.Add(NormalizeTooltipEntryText(armorText));
            }

            if (details.AttributeModifierLabels != null)
            {
                foreach (string rawMod in details.AttributeModifierLabels)
                {
                    string mod = (rawMod ?? "").Trim();
                    if (string.IsNullOrEmpty(mod))
                        continue;
                    entries.Add(
                        new ItemTooltipEntryData("属性", mod, "", ItemTooltipEntryTone.Stat)
                    );
                    emittedNormalizedTexts.Add(NormalizeTooltipEntryText(mod));
                }
            }

            if (details.FixedTraits != null)
            {
                foreach (WarehouseEquipmentTraitSnapshot trait in details.FixedTraits)
                {
                    if (trait == null)
                        continue;
                    string traitName = !string.IsNullOrWhiteSpace(trait.DisplayName)
                        ? trait.DisplayName.Trim()
                        : trait.TraitId.ToString().Trim();
                    if (string.IsNullOrEmpty(traitName))
                        continue;
                    string traitDesc = (trait.Description ?? "").Trim();
                    if (!string.IsNullOrEmpty(traitDesc))
                    {
                        emittedTraitDescriptions.Add(traitDesc);
                        emittedNormalizedTexts.Add(NormalizeTooltipEntryText(traitDesc));
                    }
                    entries.Add(
                        new ItemTooltipEntryData(
                            "固有特性",
                            traitName,
                            traitDesc,
                            ItemTooltipEntryTone.FixedTrait
                        )
                    );
                }
            }

            if (details.RandomAffixes != null)
            {
                foreach (WarehouseEquipmentAffixSnapshot affix in details.RandomAffixes)
                {
                    if (affix == null)
                        continue;
                    string affixName = !string.IsNullOrWhiteSpace(affix.DisplayName)
                        ? affix.DisplayName.Trim()
                        : affix.TraitId.ToString().Trim();
                    if (string.IsNullOrEmpty(affixName))
                        continue;
                    string affixTitle = $"{affixName}（等级 {affix.Rank} · 层数 {affix.Stacks}）";
                    string affixDesc = (affix.Description ?? "").Trim();
                    string rollSummary = (affix.RollSummary ?? "").Trim();
                    string affixBody;
                    if (!string.IsNullOrEmpty(affixDesc) && !string.IsNullOrEmpty(rollSummary))
                        affixBody = $"{affixDesc}\n{rollSummary}";
                    else if (!string.IsNullOrEmpty(affixDesc))
                        affixBody = affixDesc;
                    else
                        affixBody = rollSummary;

                    entries.Add(
                        new ItemTooltipEntryData(
                            "随机词条",
                            affixTitle,
                            affixBody,
                            ItemTooltipEntryTone.RandomAffix
                        )
                    );
                }
            }

            string fullDescription = (details.BaseDescription ?? "").Trim();
            if (
                !string.IsNullOrEmpty(fullDescription)
                && !emittedTraitDescriptions.Contains(fullDescription)
                && !emittedNormalizedTexts.Contains(NormalizeTooltipEntryText(fullDescription))
            )
            {
                foreach (
                    string rawClause in fullDescription.Split(
                        new[] { '；', ';', '\n' },
                        StringSplitOptions.RemoveEmptyEntries
                    )
                )
                {
                    string clause = rawClause.Trim();
                    if (string.IsNullOrEmpty(clause))
                        continue;
                    string normalizedClause = NormalizeTooltipEntryText(clause);
                    if (
                        emittedTraitDescriptions.Contains(clause)
                        || emittedNormalizedTexts.Contains(normalizedClause)
                    )
                    {
                        continue;
                    }
                    emittedNormalizedTexts.Add(normalizedClause);
                    entries.Add(
                        new ItemTooltipEntryData(
                            "装备效果",
                            clause,
                            "",
                            ItemTooltipEntryTone.EffectNote
                        )
                    );
                }
            }
        }

        if (gearSets != null)
        {
            foreach (WarehouseGearSetSnapshot gearSet in gearSets)
            {
                if (gearSet == null)
                    continue;

                string setName = !string.IsNullOrWhiteSpace(gearSet.DisplayName)
                    ? gearSet.DisplayName.Trim()
                    : gearSet.GearSetId.ToString().Trim();
                int totalPieces = gearSet.TotalPieceCount > 0
                    ? gearSet.TotalPieceCount
                    : (gearSet.Members?.Count ?? 0);
                string setTitle = gearSet.OwnedInWarehousePieceCount > 0
                    ? $"{setName}（共 {totalPieces} 件 · 仓库 {gearSet.OwnedInWarehousePieceCount}/{totalPieces}）"
                    : $"{setName}（共 {totalPieces} 件）";

                var memberLabels = new List<string>();
                if (gearSet.Members != null)
                {
                    foreach (WarehouseGearSetMemberSnapshot member in gearSet.Members)
                    {
                        if (member == null)
                            continue;
                        string memberName = !string.IsNullOrWhiteSpace(member.DisplayName)
                            ? member.DisplayName.Trim()
                            : member.ItemId.ToString().Trim();
                        if (string.IsNullOrEmpty(memberName))
                            continue;
                        if (member.IsCurrentItem)
                            memberLabels.Add($"{memberName}（当前）");
                        else if (member.IsOwnedInWarehouse)
                            memberLabels.Add($"{memberName}（在库）");
                        else
                            memberLabels.Add(memberName);
                    }
                }

                var setBodyLines = new List<string>(2);
                string setDescription = (gearSet.Description ?? "").Trim();
                if (!string.IsNullOrEmpty(setDescription))
                    setBodyLines.Add(setDescription);
                if (memberLabels.Count > 0)
                    setBodyLines.Add($"套装部件：{string.Join("、", memberLabels)}");

                entries.Add(
                    new ItemTooltipEntryData(
                        "套装",
                        setTitle,
                        string.Join("\n", setBodyLines),
                        ItemTooltipEntryTone.GearSet
                    )
                );

                if (gearSet.Thresholds == null)
                    continue;

                foreach (WarehouseGearSetThresholdSnapshot threshold in gearSet.Thresholds)
                {
                    if (threshold == null)
                        continue;

                    string thresholdName = !string.IsNullOrWhiteSpace(threshold.DisplayName)
                        ? threshold.DisplayName.Trim()
                        : threshold.ThresholdId.ToString().Trim();
                    List<string> mandatoryMembers = CollectNonEmptyStrings(
                        threshold.MandatoryMemberDisplayNames
                    );
                    string thresholdTitle = mandatoryMembers.Count > 0
                        ? $"{thresholdName}（必需：{string.Join("、", mandatoryMembers)}）"
                        : thresholdName;
                    string thresholdBody = BuildGearSetThresholdBody(threshold);

                    entries.Add(
                        new ItemTooltipEntryData(
                            $"{threshold.RequiredPieceCount}件套",
                            thresholdTitle,
                            thresholdBody,
                            ItemTooltipEntryTone.GearSetThreshold
                        )
                    );
                }
            }
        }

        return entries;
    }

    private static string BuildGearSetThresholdBody(WarehouseGearSetThresholdSnapshot threshold)
    {
        string description = (threshold.Description ?? "").Trim();
        if (!string.IsNullOrEmpty(description))
            return description;

        var fallbackLines = new List<string>();
        List<string> modifiers = CollectNonEmptyStrings(threshold.AttributeModifierLabels);
        if (modifiers.Count > 0)
            fallbackLines.Add(string.Join("；", modifiers));
        List<string> traitDescriptions = CollectNonEmptyStrings(threshold.GrantedTraitDescriptions);
        foreach (string traitDescription in traitDescriptions)
            fallbackLines.Add(traitDescription);
        return string.Join("\n", fallbackLines);
    }

    private static List<string> CollectNonEmptyStrings(IReadOnlyList<string> values)
    {
        var result = new List<string>();
        if (values == null)
            return result;
        foreach (string rawValue in values)
        {
            string trimmed = (rawValue ?? "").Trim();
            if (!string.IsNullOrEmpty(trimmed))
                result.Add(trimmed);
        }
        return result;
    }

    private static string NormalizeTooltipEntryText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        return text.Trim().TrimEnd('。', '.').Replace(" ", "", StringComparison.Ordinal);
    }

    private static Color ResolveDurabilityColor(float ratio) =>
        ratio >= 0.5f
            ? PartyUiStyleFactory.AccentEmerald
            : ratio >= 0.25f
                ? PartyUiStyleFactory.AccentAmber
                : PartyUiStyleFactory.AccentCrimson;

    private static Color ResolveTitleColor(WarehouseInventoryEntrySnapshot entry, Color accent)
    {
        if ((entry.HasEquipmentInstance && entry.Rarity >= 1) || entry.IsWorldUnique)
            return accent.Lerp(Colors.White, 0.22f);
        if (entry.IsSkillBook)
            return accent.Lerp(Colors.White, 0.35f);
        return InkColor;
    }

    private static string ResolveStorageModeName(WarehouseInventoryEntrySnapshot entry)
    {
        if (entry.StorageMode == (StringName)"stack" || entry.IsStackable)
            return "堆叠条目";
        if (entry.HasEquipmentInstance || entry.StorageMode == (StringName)"instance")
            return "装备实例条目";
        return "独立条目";
    }
}
