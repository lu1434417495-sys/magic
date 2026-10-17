using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_human_starting_boon_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionDefinitions();
            TestStrictImportRejections();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected starting-boon content exception: {exception}");
        }
        RequestTestExit(_test.Finish("Human starting-boon content regression"));
    }

    private void TestProductionDefinitions()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        _test.Eq(snapshot.StartingBoons.Count, 15, "生产内容应发布十五项人类开局奇遇。");

        var tierCases = new (int Luck, string TierId)[]
        {
            (2, "legendary"),
            (1, "extraordinary"),
            (0, "fortunate"),
            (-1, "turning_point"),
            (-2, "ordinary"),
            (-6, "ordinary"),
        };
        foreach ((int luck, string expectedTierId) in tierCases)
        {
            _test.Eq(
                StartingBoonRules.ResolveTierId(luck),
                new StringName(expectedTierId),
                $"出生幸运 {luck} 应映射到唯一奇遇档。"
            );
            IReadOnlyList<StartingBoonDefinition> candidates =
                StartingBoonRules.GetCandidates(snapshot.StartingBoons, "human", luck);
            _test.Eq(candidates.Count, 3, $"{expectedTierId} 应有三个候选。");
            _test.True(
                candidates.Select(value => value.Id.ToString()).SequenceEqual(
                    candidates.Select(value => value.Id.ToString()).OrderBy(value => value, StringComparer.Ordinal)
                ),
                $"{expectedTierId} 候选应按稳定ID排序。"
            );
        }
        _test.Eq(StartingBoonRules.ResolveTierId(3), new StringName(""), "高于合法上限的出生幸运不应映射奇遇档。");
        _test.Eq(StartingBoonRules.ResolveTierId(-7), new StringName(""), "低于合法下限的出生幸运不应映射普通档。");

        StartingBoonDefinition vajra = snapshot.StartingBoons["human_unnamed_transmission"];
        _test.True(vajra.BypassInitialLearningRequirements, "仅金刚传承应显式豁免初始学习门槛。");
        AssertAuraSkill(snapshot, "human_star_blade_legacy", 65);
        AssertAuraSkill(snapshot, "human_hundred_shadow_legacy", 75);
        string[] summarizedRewardIds =
        {
            "human_relic_discovery",
            "human_ash_ring_legacy",
            "human_phoenix_mantle",
            "human_unnamed_transmission",
            "human_star_blade_legacy",
            "human_hundred_shadow_legacy",
            "human_desperate_footwork",
            "human_field_self_aid",
            "human_artisans_thanks",
            "human_scouts_token",
        };
        foreach (string boonId in summarizedRewardIds)
        {
            _test.True(
                !string.IsNullOrWhiteSpace(snapshot.StartingBoons[boonId].EffectSummary),
                $"{boonId} 应发布奇遇专用的玩家效果摘要。"
            );
        }
        _test.Eq(
            snapshot.StartingBoons.Values.Count(value => !string.IsNullOrWhiteSpace(value.EffectSummary)),
            summarizedRewardIds.Length,
            "首批仅五项装备与五项技能奖励应配置独立效果摘要。"
        );
        _test.True(
            snapshot.StartingBoons["human_star_blade_legacy"].EffectSummary.Contains(
                "武器伤害+2D8+8",
                StringComparison.Ordinal
            )
            && snapshot.StartingBoons["human_star_blade_legacy"].EffectSummary.Contains(
                "DC 12意志与体质豁免",
                StringComparison.Ordinal
            ),
            "星刃遗授应描述0级实际伤害与两项控制豁免。"
        );
        _test.False(
            snapshot.StartingBoons["human_relic_discovery"].EffectSummary.Contains(
                "当前状态系统",
                StringComparison.Ordinal
            ),
            "玩家效果摘要不得泄露状态系统实现备注。"
        );

        StartingBoonDefinition gold = snapshot.StartingBoons["human_roadside_payment"];
        _test.Eq(gold.RewardKind, StartingBoonRewardKind.Gold, "旅途酬金应为金币奖励。");
        _test.Eq(gold.Amount, 80, "旅途酬金应一次增加80金币。");
    }

    private void AssertAuraSkill(ContentSnapshot snapshot, StringName boonId, int aura)
    {
        StartingBoonDefinition definition = snapshot.StartingBoons[boonId];
        _test.Eq(definition.RewardKind, StartingBoonRewardKind.Skill, $"{boonId} 应为技能奖励。");
        _test.Eq(definition.SkillLevel, 0, $"{boonId} 应从0级开始。");
        _test.Eq(definition.InitialAura, aura, $"{boonId} 应保证一次施放所需斗气。");
        _test.Eq(definition.DailyAuraRecovery, aura, $"{boonId} 应每日恢复一次施放所需斗气。");
        _test.Eq(definition.SupportWeaponId, new StringName("iron_dagger"), $"{boonId} 应配发基础近战备用武器。");
        _test.False(definition.BypassInitialLearningRequirements, $"{boonId} 不应豁免普通学习门槛。");
    }

    private void TestStrictImportRejections()
    {
        const string OmittedAmount = """
            {"schema":1,"domain":"starting_boons","family":"test","templates":{},"entries":[{"boon_id":"test_boon","tier_id":"ordinary","race_id":"human","display_name":"Test","description":"Test","reward_kind":"equipment","reward_id":"leather_cap"}]}
            """;
        ContentImportBatch<StartingBoonJsonDto> omittedAmount = Import(OmittedAmount);
        _test.Eq(omittedAmount.Diagnostics.Count, 0, "省略amount应采用内容合同默认值。");
        _test.Eq(omittedAmount.Entries.Count, 1, "省略amount的合法奖励应成功导入。");
        if (omittedAmount.Entries.Count == 1)
        {
            _test.Eq(omittedAmount.Entries[0].Import.EffectiveAmount, 1, "省略amount应规范化为1。");
            _test.Eq(omittedAmount.Entries[0].Import.NormalizedEffectSummary, "", "效果摘要应可省略并规范化为空文本。");
        }

        const string BlankEffectSummary = """
            {"schema":1,"domain":"starting_boons","family":"test","templates":{},"entries":[{"boon_id":"test_boon","tier_id":"ordinary","race_id":"human","display_name":"Test","description":"Test","effect_summary":"   ","reward_kind":"equipment","reward_id":"leather_cap"}]}
            """;
        ContentImportBatch<StartingBoonJsonDto> blankEffectSummary = Import(BlankEffectSummary);
        _test.True(
            blankEffectSummary.Diagnostics.Any(value => value.RuleId == StartingBoonJsonRules.InvalidText),
            "显式提供的效果摘要不得仅含空白。"
        );

        const string NegativeAura = """
            {"schema":1,"domain":"starting_boons","family":"test","templates":{},"entries":[{"boon_id":"test_boon","tier_id":"extraordinary","race_id":"human","display_name":"Test","description":"Test","reward_kind":"skill","reward_id":"vajra_body","initial_aura":-1}]}
            """;
        ContentImportBatch<StartingBoonJsonDto> negative = Import(NegativeAura);
        _test.True(
            negative.Diagnostics.Any(value => value.RuleId == StartingBoonJsonRules.InvalidRewardCombination),
            "负数资源支持必须由内容边界拒绝。"
        );

        const string UnknownField = """
            {"schema":1,"domain":"starting_boons","family":"test","templates":{},"entries":[{"boon_id":"test_boon","tier_id":"fortunate","race_id":"human","display_name":"Test","description":"Test","reward_kind":"gold","reward_id":"","amount":1,"reroll":true}]}
            """;
        ContentImportBatch<StartingBoonJsonDto> unknown = Import(UnknownField);
        _test.True(
            unknown.Diagnostics.Any(value => value.RuleId == StartingBoonJsonRules.InvalidDto),
            "未知字段必须由strict DTO拒绝。"
        );

        const string UnsupportedLevel = """
            {"schema":1,"domain":"starting_boons","family":"test","templates":{},"entries":[{"boon_id":"test_boon","tier_id":"extraordinary","race_id":"human","display_name":"Test","description":"Test","reward_kind":"skill","reward_id":"vajra_body","skill_level":1}]}
            """;
        ContentImportBatch<StartingBoonJsonDto> unsupportedLevel = Import(UnsupportedLevel);
        _test.True(
            unsupportedLevel.Diagnostics.Any(value => value.RuleId == StartingBoonJsonRules.InvalidRewardCombination),
            "运行时固定授予0级时，内容边界必须拒绝非0级技能奖励。"
        );
    }

    private static ContentImportBatch<StartingBoonJsonDto> Import(string json) =>
        StartingBoonJsonDomain.CreateDescriptor(
            "memory://starting-boons",
            new SingleSourceReader(new ContentJsonSourceText("starting_boons.json", json))
        ).Import();

    private sealed class SingleSourceReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _documents;

        internal SingleSourceReader(ContentJsonSourceText document) =>
            _documents = new[] { document };

        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            _documents;
    }
}
