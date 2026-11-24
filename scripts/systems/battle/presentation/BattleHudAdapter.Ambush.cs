using System;
using System.Collections.Generic;

public sealed partial class BattleHudAdapter
{
    private static string AppendAmbushStatusTooltip(string text, BattlePreview preview)
    {
        var lines = new List<string>();
        if (!string.IsNullOrEmpty(text)) lines.Add(text);
        foreach (var status in preview?.AmbushStatusPreviews ?? Array.Empty<BattleAmbushStatusPreview>())
        {
            string primary = BattleStatusSemanticTable.GetDisplayLabel(status.StatusId);
            string additional = status.AdditionalStatusId == "" ? "" :
                $"；{BattleStatusSemanticTable.GetDisplayLabel(status.AdditionalStatusId)} {status.AdditionalApplicationProbabilityBasisPoints / 100.0:0.##}% / {status.AdditionalDurationTu} TU";
            string saveAbilityLabel = BattleHudFormatting.FormatSaveAbility(status.SaveAbility);
            lines.Add($"伏击后置：{primary} {status.ApplicationProbabilityBasisPoints / 100.0:0.##}% / {status.DurationTu} TU{additional}；同一次 {saveAbilityLabel} DC {status.SaveDc} 豁免（须本包毒伤入血）。");
        }
        if (preview?.AmbushPreparationBenefit.IsUseful == true)
            lines.Add($"准备收益：当前可达伏击预计增加 {preview.AmbushPreparationBenefit.ExpectedAdditionalDamage} 点伤害。");
        return string.Join("\n", lines);
    }
}
