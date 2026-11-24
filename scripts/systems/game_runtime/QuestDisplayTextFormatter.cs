using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// 统一任务展示文案格式化器。
/// 任务日志、任务板、悬赏板、NPC 委托对话与任务进度摘要共享本模块，
/// 避免目标说明、奖励明细、任务分类、发布者与任务名称在多处重复拼接或泄漏原始英文 ID。
/// </summary>
internal static class QuestDisplayTextFormatter
{
    private static readonly StringName TagTutorial = "tutorial";
    private static readonly StringName TagMainStory = "main_story";
    private static readonly StringName TagSetRelicHunt = "set_relic_hunt";
    private static readonly StringName TagBounty = "bounty";
    private static readonly StringName TagSide = "side";
    private static readonly StringName TagFolk = "folk";

    internal static string DescribeObjective(
        QuestObjectiveDefinition objective,
        GameContentCatalog catalog
    ) =>
        DescribeObjective(
            objective,
            catalog?.GetEnemyTemplateDefinitions(),
            catalog?.GetItemDefsTyped(),
            catalog?.GetBattleEncounterDefinitions()
        );

    internal static string DescribeObjective(
        QuestObjectiveDefinition objective,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, BattleEncounterDefinition> battleEncounters = null,
        Func<StringName, string> itemNameFallback = null
    )
    {
        if (objective == null)
            return "";

        return objective.ObjectiveKind switch
        {
            QuestObjectiveKind.DefeatEnemy =>
                $"击败{ResolveEnemyName(objective.TargetId, enemyTemplates)}",
            QuestObjectiveKind.DefeatEnemyInSingleBattle =>
                $"在同一场战斗中击败{ResolveEnemyName(objective.TargetId, enemyTemplates)}",
            QuestObjectiveKind.EncounterSuccess =>
                DescribeEncounterObjective(objective, battleEncounters),
            QuestObjectiveKind.SubmitItem =>
                $"提交{ResolveItemName(objective.TargetId, items, itemNameFallback)}",
            QuestObjectiveKind.SettlementAction =>
                DescribeSettlementActionObjective(objective.TargetId),
            _ => "完成任务目标",
        };
    }

    internal static IReadOnlyList<string> DescribeRewards(
        QuestDefinition quest,
        PartyState party,
        GameContentCatalog catalog
    ) =>
        DescribeRewards(
            quest?.Rewards,
            party,
            catalog?.GetItemDefsTyped(),
            catalog?.GetSkillDefinitionsTyped()
        );

    internal static IReadOnlyList<string> DescribeRewards(
        IReadOnlyList<QuestRewardDefinition> rewardEntries,
        PartyState party,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        Func<StringName, string> itemNameFallback = null
    )
    {
        var rewards = new List<string>();
        if (rewardEntries == null || rewardEntries.Count == 0)
            return rewards.AsReadOnly();

        foreach (QuestRewardDefinition reward in rewardEntries)
        {
            if (reward == null)
                continue;

            switch (reward.RewardKind)
            {
                case QuestRewardKind.Gold:
                    if (reward.GoldAmount > 0)
                        rewards.Add($"{reward.GoldAmount} 金");
                    break;
                case QuestRewardKind.Item:
                    if (reward.ItemQuantity > 0)
                    {
                        rewards.Add(
                            $"{ResolveItemName(reward.ItemId, items, itemNameFallback)} × {reward.ItemQuantity}"
                        );
                    }
                    break;
                case QuestRewardKind.PendingCharacterReward:
                    AppendPendingCharacterRewardDescriptions(rewards, reward, party, skills);
                    break;
            }
        }
        return rewards.AsReadOnly();
    }

    internal static string DescribeRewardSummary(
        QuestDefinition quest,
        PartyState party,
        GameContentCatalog catalog
    ) =>
        DescribeRewardSummary(
            quest?.Rewards,
            party,
            catalog?.GetItemDefsTyped(),
            catalog?.GetSkillDefinitionsTyped()
        );

    internal static string DescribeRewardSummary(
        IReadOnlyList<QuestRewardDefinition> rewardEntries,
        PartyState party,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        Func<StringName, string> itemNameFallback = null
    )
    {
        IReadOnlyList<string> rewards = DescribeRewards(
            rewardEntries,
            party,
            items,
            skills,
            itemNameFallback
        );
        return rewards.Count > 0 ? string.Join("、", rewards) : "无";
    }

    internal static string FormatRewardLabel(
        QuestDefinition quest,
        PartyState party,
        GameContentCatalog catalog
    ) => $"奖励：{DescribeRewardSummary(quest, party, catalog)}";

    internal static string FormatRewardLabel(
        IReadOnlyList<QuestRewardDefinition> rewardEntries,
        PartyState party,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        Func<StringName, string> itemNameFallback = null
    ) =>
        $"奖励：{DescribeRewardSummary(rewardEntries, party, items, skills, itemNameFallback)}";

    internal static string ResolveCategoryLabel(QuestDefinition quest)
    {
        if (quest == null)
            return "委托";

        bool hasTutorial = false;
        bool hasMainStory = false;
        bool hasRelicHunt = false;
        bool hasBounty = false;
        bool hasSide = false;

        if (quest.Tags != null)
        {
            foreach (StringName tag in quest.Tags)
            {
                if (tag == TagTutorial)
                    hasTutorial = true;
                else if (tag == TagMainStory)
                    hasMainStory = true;
                else if (tag == TagSetRelicHunt)
                    hasRelicHunt = true;
                else if (tag == TagBounty)
                    hasBounty = true;
                else if (tag == TagSide || tag == TagFolk)
                    hasSide = true;
            }
        }

        if (hasTutorial)
            return "教学";
        if (hasMainStory)
            return "主线";
        if (hasRelicHunt)
            return "遗物狩猎";
        if (
            hasBounty
            || QuestProviderContentRules.ToProviderKind(quest)
                == QuestProviderKind.ServiceBountyRegistry
        )
            return "悬赏";
        if (hasSide)
            return "支线";
        return "委托";
    }

    internal static string ResolveProviderName(
        QuestDefinition quest,
        WorldGenerationDefinition generation
    )
    {
        if (quest == null)
            return "任务板";

        string providerInteractionId = quest.ProviderInteractionId.ToString().Trim();
        if (!string.IsNullOrEmpty(providerInteractionId) && generation?.EffectiveFacilityLibrary != null)
        {
            foreach (FacilityDefinition facility in generation.EffectiveFacilityLibrary)
            {
                if (facility?.BoundServiceNpcs == null)
                    continue;
                foreach (FacilityNpcDefinition npc in facility.BoundServiceNpcs)
                {
                    if (
                        npc != null
                        && npc.InteractionScriptId == providerInteractionId
                        && !string.IsNullOrWhiteSpace(npc.DisplayName)
                    )
                    {
                        return npc.DisplayName.Trim();
                    }
                }
            }
        }

        return QuestProviderContentRules.ToProviderKind(quest) switch
        {
            QuestProviderKind.ServiceBountyRegistry => "悬赏板",
            QuestProviderKind.Npc => "委托人",
            _ => "任务板",
        };
    }

    internal static string ResolveQuestDisplayName(
        StringName questId,
        GameContentCatalog catalog
    )
    {
        if (questId == null || questId == "")
            return "";
        QuestDefinition quest = catalog?.GetQuestDefTyped(questId);
        if (quest != null && !string.IsNullOrWhiteSpace(quest.DisplayName))
            return quest.DisplayName.Trim();
        return questId.ToString();
    }

    internal static string ResolveQuestDisplayName(
        StringName questId,
        IReadOnlyDictionary<StringName, QuestDefinition> questDefs
    )
    {
        if (questId == null || questId == "")
            return "";
        if (
            questDefs != null
            && questDefs.TryGetValue(questId, out QuestDefinition quest)
            && quest != null
            && !string.IsNullOrWhiteSpace(quest.DisplayName)
        )
        {
            return quest.DisplayName.Trim();
        }
        return questId.ToString();
    }

    private static string ResolveEnemyName(
        StringName targetId,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates
    )
    {
        if (
            targetId != null
            && targetId != ""
            && enemyTemplates != null
            && enemyTemplates.TryGetValue(targetId, out EnemyTemplateDefinition enemy)
            && enemy != null
            && !string.IsNullOrWhiteSpace(enemy.DisplayName)
        )
        {
            return enemy.DisplayName.Trim();
        }
        return "敌对目标";
    }

    private static string DescribeEncounterObjective(
        QuestObjectiveDefinition objective,
        IReadOnlyDictionary<StringName, BattleEncounterDefinition> battleEncounters
    )
    {
        if (!string.IsNullOrWhiteSpace(objective.EncounterDisplayName))
            return $"完成遭遇 {objective.EncounterDisplayName.Trim()}";

        if (
            objective.TargetId != null
            && objective.TargetId != ""
            && battleEncounters != null
            && battleEncounters.TryGetValue(
                objective.TargetId,
                out BattleEncounterDefinition encounter
            )
            && encounter != null
            && !string.IsNullOrWhiteSpace(encounter.DisplayName)
        )
        {
            return $"完成遭遇 {encounter.DisplayName.Trim()}";
        }
        return "完成任务战斗";
    }

    private static string ResolveItemName(
        StringName itemId,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        Func<StringName, string> itemNameFallback
    )
    {
        if (
            itemId != null
            && itemId != ""
            && items != null
            && items.TryGetValue(itemId, out ItemDefinition item)
            && item != null
            && !string.IsNullOrWhiteSpace(item.DisplayName)
        )
        {
            return item.DisplayName.Trim();
        }
        if (itemId != null && itemId != "" && itemNameFallback != null)
        {
            string fallbackName = (itemNameFallback(itemId) ?? "").Trim();
            if (!string.IsNullOrEmpty(fallbackName) && fallbackName != itemId.ToString())
                return fallbackName;
        }
        return "物资";
    }

    private static string DescribeSettlementActionObjective(StringName targetId)
    {
        string normalized = (targetId?.ToString() ?? "").Trim();
        return normalized switch
        {
            "service:contract_board" => "前往任务板回报",
            "service:bounty_registry" => "前往悬赏署回报",
            "service:warehouse" => "前往据点仓库交接",
            "service:rest_basic" or "service:rest_full" => "在据点休整",
            "service:training" => "在据点训练场演练",
            "service:research" => "在据点研究机构查阅",
            "service:stagecoach" => "使用据点驿站",
            "service:basic_supply" => "前往补给铺交涉",
            "service:village_rumor" => "在据点打听传闻",
            "service:intel_network" => "在据点情报网核查",
            "service:report_bounty" => "向悬赏署回报",
            "service:forge" => "前往据点工坊交涉",
            "service:recruitment" => "前往据点招募处交涉",
            _ => "完成据点事务",
        };
    }

    private static void AppendPendingCharacterRewardDescriptions(
        List<string> rewards,
        QuestRewardDefinition reward,
        PartyState party,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        string memberName = (
            party?.GetMemberState(reward.PendingRewardMemberId)?.display_name ?? ""
        ).Trim();
        if (string.IsNullOrEmpty(memberName))
            memberName = "角色";

        if (reward.PendingRewardEntries == null || reward.PendingRewardEntries.Count == 0)
        {
            rewards.Add($"{memberName} · 成长奖励");
            return;
        }

        foreach (QuestPendingRewardEntryDefinition entry in reward.PendingRewardEntries)
        {
            if (entry == null)
                continue;
            rewards.Add($"{memberName} · {DescribeCharacterReward(entry, skills)}");
        }
    }

    internal static string DescribeCharacterReward(
        QuestPendingRewardEntryDefinition entry,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        if (entry == null)
            return "成长奖励";

        string skillName =
            entry.TargetId != null
            && entry.TargetId != ""
            && skills != null
            && skills.TryGetValue(entry.TargetId, out SkillDefinition skill)
            && skill != null
            && !string.IsNullOrWhiteSpace(skill.DisplayName)
                ? skill.DisplayName.Trim()
                : "技能";

        string attributeName = (entry.TargetId?.ToString() ?? "") switch
        {
            "strength" => "力量",
            "agility" => "敏捷",
            "constitution" => "体质",
            "perception" => "感知",
            "intelligence" => "智力",
            "willpower" => "意志",
            "hp_max" => "生命上限",
            "mp_max" => "法力上限",
            "aura_max" => "斗气上限",
            _ => "属性",
        };

        return entry.EntryKind switch
        {
            PendingCharacterRewardEntryKind.SkillMastery => $"{skillName}熟练度 +{entry.Amount}",
            PendingCharacterRewardEntryKind.SkillUnlock => $"习得{skillName}",
            PendingCharacterRewardEntryKind.KnowledgeUnlock => "解锁知识",
            PendingCharacterRewardEntryKind.AttributeDelta =>
                $"{attributeName} {(entry.Amount >= 0 ? $"+{entry.Amount}" : entry.Amount.ToString())}",
            PendingCharacterRewardEntryKind.AttributeProgress =>
                $"{attributeName}成长 +{entry.Amount}",
            PendingCharacterRewardEntryKind.RacialGrowth => $"种族成长度 +{entry.Amount}",
            _ => "成长奖励",
        };
    }
}
