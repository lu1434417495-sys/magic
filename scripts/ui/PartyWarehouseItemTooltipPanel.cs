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
        Vector2 viewportSize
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

        string subtitle;
        Color subtitleColor;
        ItemTooltipMetricData[] metrics;
        string metaSummary;

        if (entry.HasEquipmentInstance)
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
                Description = entry.Description ?? "",
                FooterHint = footerHint,
            },
            anchorGlobalRect,
            viewportSize
        );
    }

    public override void HideTooltip()
    {
        DisplayedEntry = null;
        base.HideTooltip();
    }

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
