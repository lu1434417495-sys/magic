using System;
using System.Collections.Generic;
using Godot;

public enum ItemTooltipCalloutTone
{
    Neutral = 0,
    SkillBook = 1,
    Gold = 2,
    Danger = 3,
}

public readonly record struct ItemSlotBadgeData(
    string Text,
    Color BackgroundColor,
    Color BorderColor,
    Color TextColor
)
{
    public bool HasText => !string.IsNullOrWhiteSpace(Text);
}

public sealed class ItemSlotVisualData
{
    public int EntryIndex { get; init; } = -1;
    public string DisplayName { get; init; } = "";
    public Texture2D IconTexture { get; init; }
    public int Rarity { get; init; }
    public bool IsEquipment { get; init; }
    public bool IsSkillBook { get; init; }
    public StringName ItemCategory { get; init; } = "";
    public int Quantity { get; init; }
    public bool ShowQuantity { get; init; }
    public string QuantityText { get; init; } = "";
    public bool ShowDurabilityStrip { get; init; }
    public bool IsWorldUnique { get; init; }
    public bool IsDimmed { get; init; }
    public bool IsMarkedDanger { get; init; }
    public bool IsMarkedPositive { get; init; }
    public ItemSlotBadgeData? TopLeftBadge { get; init; }
    public ItemSlotBadgeData? TopRightBadge { get; init; }
    public string BottomLeftTagText { get; init; } = "";
    public Color? BottomLeftTagColor { get; init; }
}

public enum ItemTooltipEntryTone
{
    Stat = 0,
    FixedTrait = 1,
    RandomAffix = 2,
    EffectNote = 3,
    GearSet = 4,
    GearSetThreshold = 5,
}

public readonly record struct ItemTooltipEntryData(
    string CategoryTag,
    string Title,
    string Body = "",
    ItemTooltipEntryTone Tone = ItemTooltipEntryTone.Stat
);

public readonly record struct ItemTooltipMetricData(
    string Title,
    string Value,
    Color ValueColor
);

public sealed class ItemTooltipData
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public Color AccentColor { get; init; } = new("937e58");
    public Color? TitleColorOverride { get; init; }
    public Color? SubtitleColorOverride { get; init; }
    public Texture2D IconTexture { get; init; }
    public IReadOnlyList<ItemTooltipMetricData> Metrics { get; init; } =
        Array.Empty<ItemTooltipMetricData>();
    public string MetaSummary { get; init; } = "";
    public string CalloutText { get; init; } = "";
    public ItemTooltipCalloutTone CalloutTone { get; init; } = ItemTooltipCalloutTone.Neutral;
    public IReadOnlyList<ItemTooltipEntryData> Entries { get; init; } =
        Array.Empty<ItemTooltipEntryData>();
    public string Description { get; init; } = "";
    public string FooterHint { get; init; } = "";
}
