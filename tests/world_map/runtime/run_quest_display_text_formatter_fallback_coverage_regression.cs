using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Covers player-facing fallback and precedence behavior shared by quest UI surfaces.
/// </summary>
public partial class run_quest_display_text_formatter_fallback_coverage_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestCategoryPrecedenceAndQuestNameFallbacks();
            TestObjectiveFallbacks();
            TestRewardFallbacksAndPendingDescriptions();
        }
        finally
        {
            RequestTestExit(_test.Finish("Quest display text formatter fallback coverage regression"));
        }
    }

    private void TestCategoryPrecedenceAndQuestNameFallbacks()
    {
        _test.Eq(QuestDisplayTextFormatter.ResolveCategoryLabel(null), "委托", "Null quest uses default category.");
        AssertCategory(new[] { "tutorial", "main_story", "bounty", "side" }, "教学");
        AssertCategory(new[] { "main_story", "bounty", "side" }, "主线");
        AssertCategory(new[] { "set_relic_hunt", "bounty", "folk" }, "遗物狩猎");
        AssertCategory(new[] { "bounty", "side" }, "悬赏");
        AssertCategory(new[] { "folk" }, "支线");
        AssertCategory(Array.Empty<string>(), "委托");

        var defs = new Dictionary<StringName, QuestDefinition>
        {
            ["named"] = BuildQuest("named", "  已命名任务  ", Array.Empty<string>()),
            ["blank"] = BuildQuest("blank", " ", Array.Empty<string>()),
        };
        _test.Eq(QuestDisplayTextFormatter.ResolveQuestDisplayName("", defs), "", "Empty quest id stays empty.");
        _test.Eq(QuestDisplayTextFormatter.ResolveQuestDisplayName("missing", defs), "missing", "Unknown quest falls back to id.");
        _test.Eq(QuestDisplayTextFormatter.ResolveQuestDisplayName("blank", defs), "blank", "Blank authored display name falls back to id.");
        _test.Eq(QuestDisplayTextFormatter.ResolveQuestDisplayName("named", defs), "已命名任务", "Display name is trimmed.");
    }

    private void TestObjectiveFallbacks()
    {
        _test.Eq(QuestDisplayTextFormatter.DescribeObjective(null, null, null), "", "Null objective has no text.");
        _test.Eq(Describe("unknown", "anything"), "完成任务目标", "Unknown objective kind uses readable fallback.");
        _test.Eq(Describe("defeat_enemy", "missing_enemy"), "击败敌对目标", "Unknown enemy id must not leak into text.");
        _test.Eq(Describe("defeat_enemy_in_single_battle", ""), "在同一场战斗中击败敌对目标", "Single battle objective retains its rule without target.");
        _test.Eq(Describe("encounter_success", "missing"), "完成任务战斗", "Unknown encounter has readable fallback.");
        _test.Eq(Describe("submit_item", "missing"), "提交物资", "Unknown item has readable fallback.");
        _test.Eq(QuestDisplayTextFormatter.DescribeObjective(new QuestObjectiveDefinition("o", "submit_item", "ration", 1), null, null, itemNameFallback: _ => " 行军口粮 "), "提交行军口粮", "Item name fallback is trimmed.");
        _test.Eq(Describe("settlement_action", "service:forge"), "前往据点工坊交涉", "Known settlement action maps to action text.");
        _test.Eq(Describe("settlement_action", "service:unknown"), "完成据点事务", "Unknown settlement action has readable fallback.");
    }

    private void TestRewardFallbacksAndPendingDescriptions()
    {
        _test.Eq(QuestDisplayTextFormatter.DescribeRewardSummary((IReadOnlyList<QuestRewardDefinition>)null, null, null, null), "无", "Null rewards summarize as none.");
        _test.Eq(QuestDisplayTextFormatter.FormatRewardLabel((IReadOnlyList<QuestRewardDefinition>)null, null, null, null), "奖励：无", "Empty rewards retain label.");

        PartyState party = new();
        party.SetMemberState(new PartyMemberState { member_id = "hero", display_name = " Hero " });
        var rewards = new QuestRewardDefinition[]
        {
            new("gold", 0, "", 0, "", Array.Empty<QuestPendingRewardEntryDefinition>()),
            new("gold", 50, "", 0, "", Array.Empty<QuestPendingRewardEntryDefinition>()),
            new("item", 0, "ration", 0, "", Array.Empty<QuestPendingRewardEntryDefinition>()),
            new("item", 0, "ration", 2, "", Array.Empty<QuestPendingRewardEntryDefinition>()),
            new("pending_character_reward", 0, "", 0, "hero", Array.Empty<QuestPendingRewardEntryDefinition>()),
            new("pending_character_reward", 0, "", 0, "missing", new[]
            {
                new QuestPendingRewardEntryDefinition("attribute_delta", "strength", -2),
                new QuestPendingRewardEntryDefinition("attribute_progress", "mp_max", 3),
                new QuestPendingRewardEntryDefinition("racial_growth", "", 1),
                new QuestPendingRewardEntryDefinition("unknown", "", 1),
            }),
        };
        IReadOnlyList<string> descriptions = QuestDisplayTextFormatter.DescribeRewards(
            rewards, party, null, null, _ => " 行军口粮 "
        );
        _test.Eq(descriptions.Count, 7, "Only zero-value rewards should be omitted.");
        _test.Eq(descriptions[0], "50 金", "Gold reward renders amount.");
        _test.Eq(descriptions[1], "行军口粮 × 2", "Item fallback renders quantity.");
        _test.Eq(descriptions[2], "Hero · 成长奖励", "Empty pending reward names recipient.");
        _test.Eq(descriptions[3], "角色 · 力量 -2", "Negative attribute delta keeps sign.");
        _test.Eq(descriptions[4], "角色 · 法力上限成长 +3", "Attribute progress uses growth label.");
        _test.Eq(descriptions[5], "角色 · 种族成长度 +1", "Racial growth has readable text.");
        _test.Eq(descriptions[6], "角色 · 成长奖励", "Unknown reward entry keeps a generic readable fallback.");
        _test.Eq(QuestDisplayTextFormatter.DescribeRewardSummary(rewards, party, null, null, _ => "行军口粮"), string.Join("、", descriptions), "Summary joins detailed rewards.");
    }

    private void AssertCategory(string[] tags, string expected) =>
        _test.Eq(QuestDisplayTextFormatter.ResolveCategoryLabel(BuildQuest("category", "Category", tags)), expected, $"Tags should resolve to {expected}.");

    private static string Describe(string kind, StringName target) =>
        QuestDisplayTextFormatter.DescribeObjective(new QuestObjectiveDefinition("o", kind, target, 1), null, null);

    private static QuestDefinition BuildQuest(StringName id, string name, IReadOnlyList<string> tags)
    {
        var typedTags = new List<StringName>();
        foreach (string tag in tags)
            typedTags.Add(tag);
        return new QuestDefinition(id, name, "", "provider", typedTags,
            Array.Empty<QuestAcceptRequirementDefinition>(), Array.Empty<QuestObjectiveDefinition>(),
            Array.Empty<QuestRewardDefinition>(), false, "service_contract_board",
            new[] { new StringName("contract_board") }, "", "", "", "");
    }
}
