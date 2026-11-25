using System;
using System.Linq;
using Godot;

public partial class run_quest_display_text_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            GameContentCatalog catalog = Root.GetNode<GameSession>("GameSession").GetContentCatalogTyped();
            TestObjectiveNames(catalog);
            TestSettlementInstructions(catalog);
            TestCharacterRewards(catalog);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected quest text failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Quest display text regression"));
        }
    }

    private void TestObjectiveNames(GameContentCatalog catalog)
    {
        var enemy = catalog.GetEnemyTemplateDefinitions().First(pair =>
            !string.IsNullOrWhiteSpace(pair.Value.DisplayName));
        var encounter = catalog.GetBattleEncounterDefinitions().First(pair =>
            !string.IsNullOrWhiteSpace(pair.Value.DisplayName));
        var item = catalog.GetItemDefsTyped().First(pair =>
            !string.IsNullOrWhiteSpace(pair.Value.DisplayName));

        _test.Eq(
            Describe("defeat_enemy", enemy.Key, catalog),
            $"击败{enemy.Value.DisplayName.Trim()}",
            "Enemy objectives show the catalog name."
        );
        _test.Eq(
            Describe("defeat_enemy_in_single_battle", enemy.Key, catalog),
            $"在同一场战斗中击败{enemy.Value.DisplayName.Trim()}",
            "A single-battle objective explains that its kills cannot span battles."
        );
        _test.Eq(
            Describe("encounter_success", encounter.Key, catalog),
            $"完成遭遇 {encounter.Value.DisplayName.Trim()}",
            "Encounter objectives show the encounter name."
        );
        _test.Eq(
            QuestDisplayTextFormatter.DescribeObjective(
                new QuestObjectiveDefinition("clear_pass", "encounter_success", encounter.Key, 1,
                    encounterDisplayName: " 山口决战 "), catalog),
            "完成遭遇 山口决战",
            "Authored encounter names take precedence over catalog names."
        );
        _test.Eq(
            Describe("encounter_success", "unavailable_encounter", catalog),
            "完成任务战斗",
            "An unavailable encounter should display a readable objective."
        );
        _test.Eq(
            Describe("defeat_enemy", "", catalog),
            "击败敌对目标",
            "An any-enemy objective has no named target."
        );
        _test.Eq(
            Describe("submit_item", item.Key, catalog),
            $"提交{item.Value.DisplayName.Trim()}",
            "Item objectives resolve the same item name as the rest of the UI."
        );
        var itemObjective = new QuestObjectiveDefinition("delivery", "submit_item", "local_supplies", 3);
        _test.Eq(
            QuestDisplayTextFormatter.DescribeObjective(itemObjective, null, null,
                itemNameFallback: _ => " 行军口粮 "),
            "提交行军口粮",
            "Quest offers can resolve names from the local item lookup."
        );
        _test.Eq(
            QuestDisplayTextFormatter.DescribeObjective(itemObjective, null, null,
                itemNameFallback: id => id.ToString()),
            "提交物资",
            "An unresolved item ID should not appear in the player-facing instruction."
        );
    }

    private void TestSettlementInstructions(GameContentCatalog catalog)
    {
        var cases = new (string Service, string Instruction)[]
        {
            ("contract_board", "前往任务板回报"),
            ("bounty_registry", "前往悬赏署回报"),
            ("warehouse", "前往据点仓库交接"),
            ("rest_basic", "在据点休整"),
            ("rest_full", "在据点休整"),
            ("training", "在据点训练场演练"),
            ("research", "在据点研究机构查阅"),
            ("stagecoach", "使用据点驿站"),
            ("basic_supply", "前往补给铺交涉"),
            ("village_rumor", "在据点打听传闻"),
            ("intel_network", "在据点情报网核查"),
            ("report_bounty", "向悬赏署回报"),
            ("forge", "前往据点工坊交涉"),
            ("recruitment", "前往据点招募处交涉"),
            ("unknown_service", "完成据点事务"),
        };
        foreach (var (service, instruction) in cases)
        {
            _test.Eq(
                Describe("settlement_action", $"service:{service}", catalog),
                instruction,
                $"Settlement objective '{service}' should identify what the player needs to do."
            );
        }
    }

    private void TestCharacterRewards(GameContentCatalog catalog)
    {
        var skills = catalog.GetSkillDefinitionsTyped();
        var skill = skills.First(pair => !string.IsNullOrWhiteSpace(pair.Value.DisplayName));
        string skillName = skill.Value.DisplayName.Trim();
        var cases = new (QuestPendingRewardEntryDefinition Entry, string Description)[]
        {
            (new("skill_unlock", skill.Key, 1), $"习得{skillName}"),
            (new("skill_mastery", skill.Key, 4), $"{skillName}熟练度 +4"),
            (new("knowledge_unlock", "field_medicine", 1), "解锁知识"),
            (new("attribute_delta", "strength", -2), "力量 -2"),
            (new("attribute_delta", "hp_max", 2), "生命上限 +2"),
            (new("attribute_progress", "agility", 4), "敏捷成长 +4"),
            (new("attribute_progress", "constitution", 4), "体质成长 +4"),
            (new("attribute_progress", "perception", 4), "感知成长 +4"),
            (new("attribute_progress", "intelligence", 4), "智力成长 +4"),
            (new("attribute_progress", "willpower", 4), "意志成长 +4"),
            (new("racial_growth", "", 2), "种族成长度 +2"),
        };
        foreach (var (entry, description) in cases)
        {
            _test.Eq(
                QuestDisplayTextFormatter.DescribeCharacterReward(entry, skills),
                description,
                $"Reward text should describe the effect of '{entry.EntryType}' on '{entry.TargetId}'."
            );
        }

        var party = new PartyState();
        party.SetMemberState(new PartyMemberState { member_id = "scout", display_name = "斥候" });
        var rewards = new QuestRewardDefinition[]
        {
            new("gold", 0, "", 0, "", Array.Empty<QuestPendingRewardEntryDefinition>()),
            new("item", 0, "supplies", 0, "", Array.Empty<QuestPendingRewardEntryDefinition>()),
            new("pending_character_reward", 0, "", 0, "scout", new[] { cases[0].Entry, cases[4].Entry }),
            new("pending_character_reward", 0, "", 0, "absent_member",
                Array.Empty<QuestPendingRewardEntryDefinition>()),
        };
        var descriptions = QuestDisplayTextFormatter.DescribeRewards(rewards, party, null, skills);
        _test.True(
            descriptions.SequenceEqual(new[] { $"斥候 · 习得{skillName}", "斥候 · 生命上限 +2", "角色 · 成长奖励" }),
            $"Character rewards should identify the recipient and effect, omitting zero-value rewards: {string.Join(", ", descriptions)}"
        );
    }

    private static string Describe(string kind, StringName target, GameContentCatalog catalog) =>
        QuestDisplayTextFormatter.DescribeObjective(
            new QuestObjectiveDefinition("quest_objective", kind, target, 1), catalog);
}
