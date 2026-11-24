using System;
using System.Collections.Generic;

/// <summary>Detached player-facing capture choices; quotes are exactly the prices displayed.</summary>
public sealed record BattleHuntCaptureSelectionSnapshot(bool Visible, string Summary,
    EquipmentHuntCaptureMode SelectedMode, IReadOnlyList<BattleHuntCaptureQuote> Options)
{
    public string NoneOptionLabel { get; init; } = "";
    public string StaleOptionLabel { get; init; } = "";
    public string TooltipText { get; init; } = "";

    public static BattleHuntCaptureSelectionSnapshot Empty { get; } = new(false, "",
        EquipmentHuntCaptureMode.None, Array.Empty<BattleHuntCaptureQuote>());

    public static string Describe(BattleHuntCaptureQuote quote) => quote == null ? "不发动"
        : $"{(quote.Mode == EquipmentHuntCaptureMode.Complete ? "完整收网" : "简式收网")} · 耗 {quote.PointCost} 点"
            + $" · +{quote.DiceCount}D{quote.DiceSides} · 支付后 P={quote.PointsBefore - quote.PointCost} / 条件 AC +0";
}
