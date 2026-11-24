using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal enum BattleLogCategory
{
    System = 0,
    Damage,
    Status,
    Action,
}

internal readonly record struct BattleObservedLogEntry(
    BattleLogCategory Category,
    string TuPrefix,
    string Text,
    string RawLine
);

/// <summary>Player log projection; canonical records remain available to diagnostics.</summary>
internal static class BattleObservedLogProjection
{
    private const string AiDiagnosticPrefix = "AI[";

    private static readonly Regex TuPrefixRegex = new(
        @"^(?<prefix>\[(?:TU|tu)\s*\d+\]|\[\d+\s*(?:TU|tu)\]|(?:TU|tu)\s*\d+(?:\s*[:：|])?)\s*(?<body>.+)$",
        RegexOptions.Compiled | RegexOptions.Singleline
    );

    private static readonly string[] SystemKeywords =
    {
        "战斗开始",
        "战斗结束",
        "战斗胜利",
        "战斗失败",
        "战斗败北",
        "撤退成功",
        "回合开始",
        "职业晋升",
        "目标完成",
        "胜利条件",
    };

    private static readonly string[] DamageKeywords =
    {
        "造成",
        "伤害",
        "暴击",
        "重击",
        "致命",
        "击碎",
        "击倒",
        "倒下",
        "击败",
        "阵亡",
        "死亡律令",
        "损失",
        "流失",
        "命中",
        "未命中",
        "闪避",
        "格挡",
        "招架",
        "反噬",
        "反击",
        "借机",
    };

    private static readonly string[] StatusKeywords =
    {
        "恢复",
        "治疗",
        "回复",
        "临时生命",
        "护盾",
        "状态",
        "豁免",
        "抵抗",
        "免疫",
        "持续",
        "增益",
        "减益",
        "效果",
        "隐匿",
        "隐形",
        "藏锋",
        "察觉",
        "撕裂",
        "驱散",
        "净化",
        "解除",
        "消失",
        "无法行动",
        "中毒",
        "流血",
        "灼烧",
        "眩晕",
        "冻结",
        "束缚",
        "沉默",
        "恐惧",
        "混乱",
        "嘲讽",
    };

    private static readonly string[] ActionKeywords =
    {
        "轮到",
        "移动",
        "撤步",
        "侧步",
        "冲锋",
        "传送",
        "位移",
        "施放",
        "使用",
        "发动",
        "准备",
        "蓄力",
        "读条",
        "攻击",
        "追击",
        "普攻",
        "射击",
        "结束行动",
        "面向",
        "等待",
        "搜索",
        "装备",
        "卸下",
        "切换",
        "解救",
        "操作",
        "捕获",
        "交互",
        "确认",
    };

    internal static IReadOnlyList<string> Build(BattleState state)
    {
        if (state == null)
            return Array.Empty<string>();
        string[] hiddenLabels = CollectHiddenUnitLabels(state);
        var result = new List<string>();
        foreach (string entry in state.log_entries)
        {
            if (!IsVisiblePlayerLogEntry(entry, hiddenLabels))
                continue;
            result.Add(entry);
        }
        return result.AsReadOnly();
    }

    internal static IReadOnlyList<BattleObservedLogEntry> BuildCategorizedEntries(BattleState state)
    {
        if (state == null)
            return Array.Empty<BattleObservedLogEntry>();
        string[] hiddenLabels = CollectHiddenUnitLabels(state);
        var result = new List<BattleObservedLogEntry>();
        foreach (string entry in state.log_entries)
        {
            if (!IsVisiblePlayerLogEntry(entry, hiddenLabels))
                continue;
            SplitTuPrefix(entry, out string tuPrefix, out string bodyText);
            BattleLogCategory category = ClassifyCategory(bodyText);
            result.Add(new BattleObservedLogEntry(category, tuPrefix, bodyText, entry));
        }
        return result.AsReadOnly();
    }

    internal static bool IsAiDiagnosticLine(string entry)
    {
        return !string.IsNullOrEmpty(entry)
            && entry.TrimStart().StartsWith(AiDiagnosticPrefix, StringComparison.Ordinal);
    }

    private static string[] CollectHiddenUnitLabels(BattleState state)
    {
        // Existing log entries are formatted text. Suppress the complete entry if it
        // identifies an unobserved unit, so damage values or action text cannot leak
        // the same unit after merely replacing its name.
        return state.GetUnitsTyped()
            .Where(unit => !BattleObservationRules.IsKnownToPlayer(state, unit))
            .SelectMany(unit => new[] { unit.display_name, unit.unit_id.ToString() })
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool IsVisiblePlayerLogEntry(string entry, string[] hiddenLabels)
    {
        if (string.IsNullOrWhiteSpace(entry))
            return false;
        if (IsAiDiagnosticLine(entry))
            return false;
        if (hiddenLabels.Length > 0
            && hiddenLabels.Any(label => entry.Contains(label, StringComparison.Ordinal)))
            return false;
        return true;
    }

    private static void SplitTuPrefix(string entry, out string tuPrefix, out string bodyText)
    {
        Match match = TuPrefixRegex.Match(entry);
        if (match.Success)
        {
            tuPrefix = match.Groups["prefix"].Value;
            bodyText = match.Groups["body"].Value;
            return;
        }
        tuPrefix = "";
        bodyText = entry;
    }

    private static BattleLogCategory ClassifyCategory(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return BattleLogCategory.System;
        if (ContainsAny(text, SystemKeywords))
            return BattleLogCategory.System;
        if (ContainsAny(text, DamageKeywords))
            return BattleLogCategory.Damage;
        if (ContainsAny(text, StatusKeywords))
            return BattleLogCategory.Status;
        if (ContainsAny(text, ActionKeywords))
            return BattleLogCategory.Action;
        return BattleLogCategory.System;
    }

    private static bool ContainsAny(string text, string[] keywords)
    {
        for (int index = 0; index < keywords.Length; index++)
        {
            if (text.Contains(keywords[index], StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
