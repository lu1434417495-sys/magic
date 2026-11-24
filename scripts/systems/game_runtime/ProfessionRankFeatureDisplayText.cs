using System.Collections.Generic;
using System.Linq;

internal static class ProfessionRankFeatureDisplayText
{
    internal static string DescribeEffect(ProfessionFeatureEffect effect) => effect switch
    {
        ProfessionAttributeBonusEffect value => $"生命上限 +{value.HpMax}，体力上限 +{value.StaminaMax}；不恢复当前资源。",
        ProfessionPhysicalReductionEffect value => $"每 {value.IntervalTu} TU 至多抵消 {value.Amount} 点剩余物理伤害，最多削减其一半。",
        ProfessionStaminaDiscountEffect value => $"本职业核心{SkillTagLabel(value.RequiredSkillTag.ToString())}武技起手体力消耗降低 {value.Percent}%，向上取整；追加费用不减。",
        ProfessionSaveBonusEffect value => $"{string.Join("、", value.SaveTags.Select(tag => SaveTagLabel(tag.ToString())))}豁免 +{value.Bonus}，与同类正加值取高。",
        ProfessionLowHealthRecoveryEffect value => $"每战一次：敌方主动攻击根结算后仍存活且生命 ≤{value.ThresholdPercent}%，恢复至多 {value.Hp} 生命及 {value.Stamina} 体力。",
        _ => "",
    };

    private static string SkillTagLabel(string tag) => tag == "melee" ? "近战" : tag;
    private static string SaveTagLabel(string tag) => tag switch
    {
        "frightened" => "恐惧", "dragon_frightful_presence" => "龙威恐惧", "charm" => "魅惑", _ => tag,
    };

    internal static void AppendEntries(List<GameRuntimeCharacterInfoEntry> entries,
        IEnumerable<ActiveProfessionFeature> features)
    {
        if (features == null) return;
        foreach (var feature in features)
            entries.Add(GameRuntimeCharacterInfoEntry.Pair(feature.DisplayName,
                $"来源：职业 {feature.SourceProfessionId} · {feature.Rank} 阶\n{DescribeEffect(feature.Effect)}"));
    }
}
