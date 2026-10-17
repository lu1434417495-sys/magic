using System;
using System.Collections.Generic;
using Godot;

public partial class run_quest_listing_scope_rules_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestEmptyScopesAllowEveryRegion();
        TestWorldScopeUsesExactGenerationId();
        TestSettlementScopeUsesExactTemplateId();
        TestBothScopesMustMatch();
        TestCrossDomainScopeValidation();

        RequestTestExit(_test.Finish("Quest listing scope rules regression"));
    }

    private void TestCrossDomainScopeValidation()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        IReadOnlyList<string> officialErrors = QuestContentValidator.ValidateListingScopes(
            snapshot.Quests,
            snapshot.WorldGenerations
        );
        _test.Eq(
            officialErrors.Count,
            0,
            $"正式 quest listing scope 应通过 cross-domain 发布校验: {Format(officialErrors)}"
        );

        QuestDefinition valid = BuildQuest(
            listingWorldIds: [new StringName("test")],
            listingSettlementIds: [new StringName("template_village")]
        );
        IReadOnlyList<string> validErrors = QuestContentValidator.ValidateListingScopes(
            new Dictionary<StringName, QuestDefinition> { [valid.QuestId] = valid },
            snapshot.WorldGenerations
        );
        _test.Eq(
            validErrors.Count,
            0,
            $"存在于允许 generation 的 settlement template 应通过发布校验: {Format(validErrors)}"
        );

        QuestDefinition unknownWorld = BuildQuest(
            listingWorldIds: [new StringName("missing_world")]
        );
        IReadOnlyList<string> unknownWorldErrors = QuestContentValidator.ValidateListingScopes(
            new Dictionary<StringName, QuestDefinition>
            {
                [unknownWorld.QuestId] = unknownWorld,
            },
            snapshot.WorldGenerations
        );
        _test.True(
            Contains(unknownWorldErrors, "missing world generation"),
            $"未知 listing_world_ids 应在发布期被拒绝: {Format(unknownWorldErrors)}"
        );

        QuestDefinition unknownSettlement = BuildQuest(
            listingSettlementIds: [new StringName("missing_settlement")]
        );
        IReadOnlyList<string> unknownSettlementErrors = QuestContentValidator.ValidateListingScopes(
            new Dictionary<StringName, QuestDefinition>
            {
                [unknownSettlement.QuestId] = unknownSettlement,
            },
            snapshot.WorldGenerations
        );
        _test.True(
            Contains(unknownSettlementErrors, "missing settlement template"),
            $"未知 listing_settlement_ids 应在发布期被拒绝: {Format(unknownSettlementErrors)}"
        );

        QuestDefinition wrongWorldSettlement = BuildQuest(
            listingWorldIds: [new StringName("ashen_intersection")],
            listingSettlementIds: [new StringName("template_village")]
        );
        IReadOnlyList<string> wrongWorldErrors = QuestContentValidator.ValidateListingScopes(
            new Dictionary<StringName, QuestDefinition>
            {
                [wrongWorldSettlement.QuestId] = wrongWorldSettlement,
            },
            snapshot.WorldGenerations
        );
        _test.True(
            Contains(wrongWorldErrors, "not available in any allowed"),
            $"据点模板必须至少存在于一个允许的 generation: {Format(wrongWorldErrors)}"
        );
    }

    private void TestEmptyScopesAllowEveryRegion()
    {
        QuestDefinition quest = BuildQuest();
        _test.True(
            QuestListingScopeRules.IsListed(quest, "test", "start_village"),
            "空 world/settlement 白名单应表示全域可列出。"
        );
        _test.True(
            QuestListingScopeRules.IsListed(quest, "ashen_intersection", "ashen_refuge"),
            "空白名单不应隐式映射或隔离某个 generation。"
        );
    }

    private void TestWorldScopeUsesExactGenerationId()
    {
        QuestDefinition quest = BuildQuest(
            listingWorldIds: [new StringName("test"), new StringName("small")]
        );
        _test.True(
            QuestListingScopeRules.IsListed(quest, "small", "any_settlement"),
            "world generation id 命中白名单时应列出。"
        );
        _test.False(
            QuestListingScopeRules.IsListed(
                quest,
                "ashen_intersection",
                "any_settlement"
            ),
            "灰烬交界不应命中主世界 generation 白名单。"
        );
    }

    private void TestSettlementScopeUsesExactTemplateId()
    {
        QuestDefinition quest = BuildQuest(
            listingSettlementIds: [new StringName("start_village")]
        );
        _test.True(
            QuestListingScopeRules.IsListed(quest, "test", "start_village"),
            "settlement template id 命中白名单时应列出。"
        );
        _test.False(
            QuestListingScopeRules.IsListed(quest, "test", "remote_outpost"),
            "运行时 settlement instance/id 不匹配 template 白名单时不得列出。"
        );
    }

    private void TestBothScopesMustMatch()
    {
        QuestDefinition quest = BuildQuest(
            listingWorldIds: [new StringName("ashen_intersection")],
            listingSettlementIds: [new StringName("ashen_refuge")]
        );
        _test.True(
            QuestListingScopeRules.IsListed(
                quest,
                "ashen_intersection",
                "ashen_refuge"
            ),
            "world 与 settlement 都命中时应列出。"
        );
        _test.False(
            QuestListingScopeRules.IsListed(quest, "test", "ashen_refuge"),
            "仅据点命中时不得跨 world 列出。"
        );
        _test.False(
            QuestListingScopeRules.IsListed(
                quest,
                "ashen_intersection",
                "start_village"
            ),
            "仅 world 命中时不得跨据点列出。"
        );
    }

    private static QuestDefinition BuildQuest(
        IReadOnlyList<StringName> listingWorldIds = null,
        IReadOnlyList<StringName> listingSettlementIds = null
    ) =>
        new(
            "scope_test_quest",
            "Scope Test",
            "Quest listing scope fixture.",
            "service_contract_board",
            Array.Empty<StringName>(),
            Array.Empty<QuestAcceptRequirementDefinition>(),
            [new QuestObjectiveDefinition("complete", "settlement_action", "service:test", 1)],
            Array.Empty<QuestRewardDefinition>(),
            false,
            "service_contract_board",
            [new StringName("contract_board")],
            "",
            "",
            "",
            "",
            listingSettlementIds: listingSettlementIds,
            listingWorldIds: listingWorldIds
        );

    private static bool Contains(IReadOnlyList<string> errors, string fragment)
    {
        foreach (string error in errors)
        {
            if (error != null && error.Contains(fragment))
                return true;
        }
        return false;
    }

    private static string Format(IReadOnlyList<string> errors) =>
        errors == null || errors.Count == 0 ? "[]" : $"[{string.Join(" | ", errors)}]";
}
