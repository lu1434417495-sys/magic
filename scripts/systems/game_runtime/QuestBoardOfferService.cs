using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum QuestOfferChannelKind
{
    ContractBoard = 0,
    BountyBoard = 1,
    NpcOffer = 2,
}

internal readonly record struct QuestOfferEntryAvailability(
    bool IsEnabled,
    string DisabledReason,
    StringName LockReasonId
);

internal enum QuestConfirmationGateOutcome
{
    Proceed = 0,
    RequestConfirmation = 1,
    RemindConfirmation = 2,
    RejectBypass = 3,
}

internal readonly record struct QuestConfirmationGateResult(
    QuestConfirmationGateOutcome Outcome,
    string Message
);

internal readonly record struct QuestOfferActionExecutionResult(
    RuntimeCommandResult CommandResult,
    bool IsAcceptAction
);

/// <summary>
/// 统一任务发布编排服务：供契约板（ContractBoard）、悬赏板（BountyBoard）与 NPC 对话委托（NpcOffer）共享。
/// 统一收口任务资格过滤、确定性排序、状态机、前置隐藏策略、确认态门禁、SubmitItem 派发与文案投影。
/// </summary>
internal static class QuestBoardOfferService
{
    internal static QuestOfferChannelKind ToOfferChannel(QuestBoardKind boardKind) =>
        boardKind == QuestBoardKind.BountyBoard
            ? QuestOfferChannelKind.BountyBoard
            : QuestOfferChannelKind.ContractBoard;

    internal static bool TryBuildQuestData(
        QuestDefinition questDefinition,
        out ContractBoardQuestData questData
    )
    {
        questData = null;
        if (questDefinition == null || questDefinition.QuestId == "")
            return false;

        string displayName = (questDefinition.DisplayName ?? "").StripEdges();
        string description = (questDefinition.Description ?? "").StripEdges();
        string providerInteractionId = questDefinition.ProviderInteractionId.ToString().Trim();
        if (
            string.IsNullOrEmpty(displayName)
            || string.IsNullOrEmpty(description)
            || string.IsNullOrEmpty(providerInteractionId)
        )
        {
            return false;
        }

        IReadOnlyList<QuestObjectiveDefinition> objectiveEntries = questDefinition.Objectives;
        if (!AreObjectivesValid(objectiveEntries))
            return false;

        IReadOnlyList<QuestRewardDefinition> rewardEntries = questDefinition.Rewards;
        if (!AreRewardsValid(rewardEntries))
            return false;

        questData = new ContractBoardQuestData(
            questDefinition,
            displayName,
            description,
            providerInteractionId,
            objectiveEntries,
            rewardEntries
        );
        return true;
    }

    internal static bool MatchesOfferChannel(
        QuestDefinition questDefinition,
        QuestOfferChannelKind channel,
        string providerInteractionId,
        StringName worldGenerationId,
        StringName settlementTemplateId
    )
    {
        if (questDefinition == null)
            return false;

        string normalizedInteractionId = (providerInteractionId ?? "").Trim();
        if (string.IsNullOrEmpty(normalizedInteractionId))
            return false;
        if (questDefinition.ProviderInteractionId.ToString().Trim() != normalizedInteractionId)
            return false;

        QuestProviderKind expectedProviderKind = channel switch
        {
            QuestOfferChannelKind.ContractBoard => QuestProviderKind.ServiceContractBoard,
            QuestOfferChannelKind.BountyBoard => QuestProviderKind.ServiceBountyRegistry,
            QuestOfferChannelKind.NpcOffer => QuestProviderKind.Npc,
            _ => QuestProviderKind.Unknown,
        };
        if (QuestProviderContentRules.ToProviderKind(questDefinition) != expectedProviderKind)
            return false;

        QuestListingChannel expectedListingChannel = channel switch
        {
            QuestOfferChannelKind.ContractBoard => QuestListingChannel.ContractBoard,
            QuestOfferChannelKind.BountyBoard => QuestListingChannel.BountyRegistry,
            QuestOfferChannelKind.NpcOffer => QuestListingChannel.NpcOffer,
            _ => QuestListingChannel.Unknown,
        };
        if (
            !QuestProviderContentRules
                .ToListingChannels(questDefinition)
                .Contains(expectedListingChannel)
        )
            return false;

        return QuestListingScopeRules.IsListed(
            questDefinition,
            worldGenerationId,
            settlementTemplateId
        );
    }

    internal static List<QuestDefinition> CollectOrderedQuests(
        IReadOnlyDictionary<StringName, QuestDefinition> questDefs,
        QuestOfferChannelKind channel,
        string providerInteractionId,
        StringName worldGenerationId,
        StringName settlementTemplateId
    )
    {
        var matched = new List<QuestDefinition>();
        string normalizedInteractionId = (providerInteractionId ?? "").Trim();
        if (questDefs == null || questDefs.Count == 0 || string.IsNullOrEmpty(normalizedInteractionId))
            return matched;

        foreach (QuestDefinition questDefinition in questDefs.Values)
        {
            if (
                MatchesOfferChannel(
                    questDefinition,
                    channel,
                    normalizedInteractionId,
                    worldGenerationId,
                    settlementTemplateId
                )
            )
            {
                matched.Add(questDefinition);
            }
        }
        matched.Sort(
            (left, right) =>
                string.CompareOrdinal(
                    left?.QuestId.ToString() ?? "",
                    right?.QuestId.ToString() ?? ""
                )
        );
        return matched;
    }

    internal static string ResolveQuestStateId(
        PartyState partyState,
        StringName questId,
        bool isRepeatable = false,
        bool canRestartAfterFailure = false
    )
    {
        if (partyState == null || questId == null || questId == "")
            return "available";
        if (partyState.GetActiveQuestState(questId) != null)
            return "active";
        if (partyState.HasClaimableQuest(questId))
            return "claimable";
        if (partyState.HasFailedQuest(questId))
            return canRestartAfterFailure ? "restartable_failed" : "failed";
        if (partyState.HasCompletedQuest(questId))
            return isRepeatable ? "repeatable" : "completed";
        return "available";
    }

    internal static bool IsAcceptState(string stateId) =>
        stateId is "available" or "repeatable" or "restartable_failed";

    internal static bool IsCompletedProgressState(string stateId) =>
        stateId is "claimable" or "completed" or "repeatable";

    /// <summary>
    /// 任务板列表隐藏策略：若任务尚未接取且存在未满足的 quest_completed 前置条件，
    /// 直接从任务板列表中隐藏（不展示未解锁后续阶位，也不提示前置条件）。
    /// 提交校验仍独立评估 AcceptRequirements，拒绝绕过提交。
    /// </summary>
    internal static bool ShouldHideFromBoardListing(
        QuestDefinition questDefinition,
        PartyState partyState,
        string stateId
    )
    {
        if (questDefinition == null || !IsAcceptState(stateId))
            return false;
        if (questDefinition.AcceptRequirements == null || questDefinition.AcceptRequirements.Count == 0)
            return false;

        foreach (QuestAcceptRequirementDefinition requirement in questDefinition.AcceptRequirements)
        {
            if (
                requirement != null
                && requirement.RequirementKind == QuestAcceptRequirementKind.QuestCompleted
                && requirement.QuestId != ""
                && (partyState == null || !partyState.HasCompletedQuest(requirement.QuestId))
            )
            {
                return true;
            }
        }
        return false;
    }

    internal static QuestOfferEntryAvailability EvaluateEntryAvailability(
        QuestDefinition questDefinition,
        QuestOfferChannelKind channel,
        string stateId,
        bool hasSubmitItemObjective,
        QuestAcceptRequirementEvaluator evaluator,
        QuestAcceptContext acceptContext
    )
    {
        if (IsAcceptState(stateId))
        {
            QuestAcceptRequirementEvaluator activeEvaluator =
                evaluator ?? QuestAcceptRequirementEvaluator.Shared;
            QuestAcceptAvailabilityResult availability = activeEvaluator.Evaluate(
                questDefinition,
                acceptContext
            );
            return new QuestOfferEntryAvailability(
                availability.CanAccept,
                availability.DisabledReason ?? "",
                availability.LockReasonId ?? ""
            );
        }

        if (stateId == "claimable")
            return new QuestOfferEntryAvailability(true, "", "");

        if (stateId == "active")
        {
            if (hasSubmitItemObjective)
                return new QuestOfferEntryAvailability(true, "", "");
            string activeReason =
                channel == QuestOfferChannelKind.BountyBoard
                    ? "悬赏仍在进行中。"
                    : "任务目标尚未完成。";
            return new QuestOfferEntryAvailability(false, activeReason, "");
        }

        if (stateId == "failed")
        {
            string failedReason =
                channel == QuestOfferChannelKind.BountyBoard
                    ? "该悬赏已经失败，不能重新接取。"
                    : "该任务已经失败，不能重新接取。";
            return new QuestOfferEntryAvailability(false, failedReason, "");
        }

        string completedReason =
            channel == QuestOfferChannelKind.BountyBoard ? "该悬赏已完成。" : "该任务已完成。";
        return new QuestOfferEntryAvailability(false, completedReason, "");
    }

    internal static string BuildStateLabel(string stateId) =>
        stateId switch
        {
            "active" => "状态：进行中",
            "claimable" => "状态：待领奖励",
            "repeatable" => "状态：可重复接取",
            "restartable_failed" => "状态：失败，可重新接取",
            "failed" => "状态：已失败",
            "completed" => "状态：已完成",
            "empty" => "状态：空",
            _ => "状态：待接取",
        };

    internal static string BuildActionLabel(
        QuestOfferChannelKind channel,
        string stateId,
        bool hasSubmitItemObjective
    ) =>
        stateId switch
        {
            "active" => hasSubmitItemObjective ? "提交物品" : "进行中",
            "claimable" => "领取奖励",
            "completed" => "已完成",
            "failed" => "已失败",
            "restartable_failed" => "重新接取",
            _ => channel switch
            {
                QuestOfferChannelKind.BountyBoard => "接取悬赏",
                QuestOfferChannelKind.NpcOffer => "接受委托",
                _ => "接取契约",
            },
        };

    internal static bool HasSubmitItemObjective(
        IReadOnlyList<QuestObjectiveDefinition> objectiveDefs
    )
    {
        if (objectiveDefs == null)
            return false;
        foreach (QuestObjectiveDefinition objective in objectiveDefs)
        {
            if (objective != null && objective.ObjectiveKind == QuestObjectiveKind.SubmitItem)
                return true;
        }
        return false;
    }

    internal static StringName ResolveActiveSubmitItemObjectiveId(
        PartyState partyState,
        StringName questId,
        IReadOnlyList<QuestObjectiveDefinition> objectiveDefs
    )
    {
        if (partyState == null || questId == null || questId == "" || objectiveDefs == null)
            return "";
        QuestState questState = partyState.GetActiveQuestState(questId);
        if (questState == null)
            return "";

        foreach (QuestObjectiveDefinition objective in objectiveDefs)
        {
            if (objective == null || objective.ObjectiveKind != QuestObjectiveKind.SubmitItem)
                continue;
            if (questState.IsObjectiveComplete(objective.ObjectiveId, objective.TargetValue))
                continue;
            return objective.ObjectiveId;
        }
        return "";
    }

    internal static string BuildObjectiveSummary(
        ContractBoardQuestData questData,
        PartyState partyState,
        string stateId,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        Func<StringName, string> itemNameFallback = null
    )
    {
        if (questData == null)
            return "目标：";

        QuestState activeState = partyState?.GetActiveQuestState(questData.QuestId);
        bool isCompleted = IsCompletedProgressState(stateId);
        var objectiveLines = new List<string>(questData.ObjectiveEntries.Count);
        foreach (QuestObjectiveDefinition objective in questData.ObjectiveEntries)
        {
            int targetValue = objective.TargetValue;
            int currentValue = isCompleted
                ? targetValue
                : activeState?.GetObjectiveProgress(objective.ObjectiveId) ?? 0;
            string description = QuestDisplayTextFormatter.DescribeObjective(
                objective,
                enemyTemplates,
                items,
                battleEncounters: null,
                itemNameFallback: itemNameFallback
            );
            objectiveLines.Add($"{description} {currentValue}/{targetValue}");
        }
        return "目标：" + string.Join(" / ", objectiveLines);
    }

    internal static string BuildRewardSummary(
        IReadOnlyList<QuestRewardDefinition> rewardEntries,
        PartyState partyState,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        Func<StringName, string> itemNameFallback = null
    ) =>
        QuestDisplayTextFormatter.DescribeRewardSummary(
            rewardEntries,
            partyState,
            items,
            skills,
            itemNameFallback
        );

    internal static string BuildRewardLabel(
        IReadOnlyList<QuestRewardDefinition> rewardEntries,
        PartyState partyState,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        Func<StringName, string> itemNameFallback = null
    ) =>
        QuestDisplayTextFormatter.FormatRewardLabel(
            rewardEntries,
            partyState,
            items,
            skills,
            itemNameFallback
        );

    internal static string BuildEntryDetails(
        ContractBoardQuestData questData,
        QuestOfferChannelKind channel,
        string objectiveSummary,
        string rewardLabel
    )
    {
        if (questData == null)
            return "";

        var lines = new List<string>
        {
            questData.Description,
            objectiveSummary,
            rewardLabel,
        };
        if (!string.IsNullOrEmpty(questData.AcceptDialogueText))
            lines.Add($"接取对话：{questData.AcceptDialogueText}");
        if (questData.IsRepeatable)
        {
            lines.Add(
                channel == QuestOfferChannelKind.BountyBoard
                    ? "说明：该悬赏完成后可再次接取。"
                    : "说明：该契约完成后可再次接取。"
            );
        }
        return string.Join("\n", lines);
    }

    internal static QuestBoardEntryData BuildBoardEntry(
        QuestDefinition questDefinition,
        ContractBoardQuestData questData,
        QuestBoardKind boardKind,
        PartyState partyState,
        QuestAcceptRequirementEvaluator evaluator,
        QuestAcceptContext acceptContext,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        Func<StringName, string> itemNameFallback = null
    )
    {
        QuestOfferChannelKind channel = ToOfferChannel(boardKind);
        string stateId = ResolveQuestStateId(
            partyState,
            questData.QuestId,
            questData.IsRepeatable,
            questDefinition.CanRestartAfterFailure
        );
        if (ShouldHideFromBoardListing(questDefinition, partyState, stateId))
            return null;

        bool hasSubmitItemObjective = HasSubmitItemObjective(questData.ObjectiveEntries);
        QuestOfferEntryAvailability availability = EvaluateEntryAvailability(
            questDefinition,
            channel,
            stateId,
            hasSubmitItemObjective,
            evaluator,
            acceptContext
        );

        string objectiveSummary = BuildObjectiveSummary(
            questData,
            partyState,
            stateId,
            enemyTemplates,
            items,
            itemNameFallback
        );
        string rewardSummary = BuildRewardSummary(
            questData.RewardEntries,
            partyState,
            items,
            skills,
            itemNameFallback
        );
        string rewardLabel = $"奖励：{rewardSummary}";
        string baseDetails = BuildEntryDetails(
            questData,
            channel,
            objectiveSummary,
            rewardLabel
        );

        QuestDangerRatingResult danger = QuestDangerRatingResolver.Resolve(
            questDefinition,
            enemyTemplates
        );
        string dangerLabel = QuestDangerRatingResolver.BuildStarsLabel(danger);
        string detailsText =
            boardKind == QuestBoardKind.BountyBoard
                ? $"{dangerLabel}\n{baseDetails}"
                : baseDetails;

        return new QuestBoardEntryData(
            questData.QuestId.ToString(),
            questData.DisplayName,
            QuestDisplayTextFormatter.ResolveCategoryLabel(questDefinition),
            questData.Description,
            objectiveSummary,
            rewardSummary,
            detailsText,
            questData.AcceptDialogueText,
            questData.IsRepeatable,
            danger.IsRated ? danger.Stars : 0,
            dangerLabel,
            danger.Source.ToString(),
            stateId,
            BuildStateLabel(stateId),
            BuildActionLabel(channel, stateId, hasSubmitItemObjective),
            availability.IsEnabled,
            availability.DisabledReason,
            availability.LockReasonId.ToString(),
            stateId == "active" && questDefinition.CanAbandon,
            questData.AcceptConfirmationText
        );
    }

    internal static string ResolveDefaultSelectedQuestId(
        IReadOnlyList<QuestBoardEntryData> entries,
        string preferredQuestId = ""
    )
    {
        if (entries == null || entries.Count == 0)
            return "";
        if (!string.IsNullOrEmpty(preferredQuestId))
        {
            foreach (QuestBoardEntryData entry in entries)
            {
                if (entry.QuestId == preferredQuestId)
                    return preferredQuestId;
            }
        }
        QuestBoardEntryData preferred =
            entries.FirstOrDefault(entry => entry.StateId == "claimable")
            ?? entries.FirstOrDefault(entry => entry.IsEnabled)
            ?? entries.FirstOrDefault(entry => entry.StateId == "active")
            ?? entries[0];
        return preferred?.QuestId ?? "";
    }

    internal static string ResolveDefaultSelectedNpcQuestId(
        IReadOnlyList<NpcQuestOfferEntryData> entries,
        string preferredQuestId = ""
    )
    {
        if (entries == null || entries.Count == 0)
            return "";
        if (!string.IsNullOrEmpty(preferredQuestId))
        {
            foreach (NpcQuestOfferEntryData entry in entries)
            {
                if (entry.QuestId == preferredQuestId)
                    return preferredQuestId;
            }
        }
        NpcQuestOfferEntryData preferred =
            entries.FirstOrDefault(entry => entry.StateId == "claimable")
            ?? entries.FirstOrDefault(entry => entry.IsEnabled)
            ?? entries.FirstOrDefault(entry => entry.StateId == "active")
            ?? entries[0];
        return preferred?.QuestId ?? "";
    }

    internal static QuestConfirmationGateResult EvaluateConfirmationGate(
        QuestOfferChannelKind channel,
        string stateId,
        string acceptConfirmationText,
        bool confirmAccept,
        bool hasPendingConfirmationForQuest
    )
    {
        if (!IsAcceptState(stateId) || string.IsNullOrEmpty(acceptConfirmationText))
            return new QuestConfirmationGateResult(QuestConfirmationGateOutcome.Proceed, "");

        string promptMessage = channel switch
        {
            QuestOfferChannelKind.BountyBoard => "请确认是否接取该悬赏。",
            QuestOfferChannelKind.NpcOffer => "请确认是否接受该委托。",
            _ => "请确认是否接取该契约。",
        };
        string bypassMessage = channel switch
        {
            QuestOfferChannelKind.BountyBoard => "该悬赏需要先在面板中确认。",
            QuestOfferChannelKind.NpcOffer => "该委托需要先在面板中确认。",
            _ => "该契约需要先在面板中确认。",
        };

        if (!confirmAccept && !hasPendingConfirmationForQuest)
            return new QuestConfirmationGateResult(
                QuestConfirmationGateOutcome.RequestConfirmation,
                promptMessage
            );
        if (confirmAccept && !hasPendingConfirmationForQuest)
            return new QuestConfirmationGateResult(
                QuestConfirmationGateOutcome.RejectBypass,
                bypassMessage
            );
        if (!confirmAccept && hasPendingConfirmationForQuest)
            return new QuestConfirmationGateResult(
                QuestConfirmationGateOutcome.RemindConfirmation,
                promptMessage
            );
        return new QuestConfirmationGateResult(QuestConfirmationGateOutcome.Proceed, "");
    }

    internal static QuestOfferActionExecutionResult ExecutePrimaryQuestAction(
        StringName questId,
        QuestDefinition questDefinition,
        IReadOnlyList<QuestObjectiveDefinition> objectiveEntries,
        PartyState partyState,
        string stateId,
        Func<StringName, bool, RuntimeCommandResult> acceptQuest,
        Func<StringName, RuntimeCommandResult> claimQuest,
        Func<StringName, StringName, RuntimeCommandResult> submitQuestItem
    )
    {
        bool isRepeatable = questDefinition?.IsRepeatable ?? false;
        if (stateId == "claimable")
        {
            return new QuestOfferActionExecutionResult(claimQuest(questId), IsAcceptAction: false);
        }

        if (stateId == "active")
        {
            StringName submitItemObjectiveId = ResolveActiveSubmitItemObjectiveId(
                partyState,
                questId,
                objectiveEntries
            );
            if (submitItemObjectiveId != "" || HasSubmitItemObjective(objectiveEntries))
            {
                return new QuestOfferActionExecutionResult(
                    submitQuestItem(questId, submitItemObjectiveId),
                    IsAcceptAction: false
                );
            }
            // Active quest without a submit-item objective routes through accept so
            // GameRuntimeQuestCommandHandler supplies the canonical rejection message.
            return new QuestOfferActionExecutionResult(
                acceptQuest(questId, isRepeatable),
                IsAcceptAction: true
            );
        }

        return new QuestOfferActionExecutionResult(
            acceptQuest(questId, isRepeatable),
            IsAcceptAction: true
        );
    }

    private static bool AreObjectivesValid(
        IReadOnlyList<QuestObjectiveDefinition> objectiveEntries
    )
    {
        if (objectiveEntries == null || objectiveEntries.Count == 0)
            return false;

        var seenObjectiveIds = new HashSet<StringName>();
        foreach (QuestObjectiveDefinition objectiveData in objectiveEntries)
        {
            if (objectiveData == null)
                return false;
            if (objectiveData.ObjectiveId == "" || !seenObjectiveIds.Add(objectiveData.ObjectiveId))
                return false;
            if (objectiveData.TargetValue <= 0)
                return false;

            if (objectiveData.ObjectiveKind == QuestObjectiveKind.SettlementAction)
            {
                if (objectiveData.TargetId == "")
                    return false;
            }
            else if (objectiveData.ObjectiveKind == QuestObjectiveKind.SubmitItem)
            {
                if (objectiveData.TargetId == "")
                    return false;
            }
            else if (
                objectiveData.ObjectiveKind
                is not (
                    QuestObjectiveKind.DefeatEnemy
                    or QuestObjectiveKind.DefeatEnemyInSingleBattle
                    or QuestObjectiveKind.EncounterSuccess
                )
            )
            {
                return false;
            }
            else if (
                objectiveData.ObjectiveKind
                    is QuestObjectiveKind.DefeatEnemyInSingleBattle
                        or QuestObjectiveKind.EncounterSuccess
                && objectiveData.TargetId == ""
            )
            {
                return false;
            }
        }
        return true;
    }

    private static bool AreRewardsValid(IReadOnlyList<QuestRewardDefinition> rewardEntries)
    {
        if (rewardEntries == null || rewardEntries.Count == 0)
            return false;

        foreach (QuestRewardDefinition rewardData in rewardEntries)
        {
            if (rewardData == null)
                return false;
            if (rewardData.RewardKind == QuestRewardKind.Gold)
            {
                if (rewardData.GoldAmount <= 0)
                    return false;
            }
            else if (rewardData.RewardKind == QuestRewardKind.Item)
            {
                if (rewardData.ItemId == "" || rewardData.ItemQuantity <= 0)
                    return false;
            }
            else if (rewardData.RewardKind == QuestRewardKind.PendingCharacterReward)
            {
                if (!IsPendingCharacterRewardValid(rewardData))
                    return false;
            }
            else
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsPendingCharacterRewardValid(QuestRewardDefinition rewardData)
    {
        if (rewardData.PendingRewardMemberId == "")
            return false;
        if (rewardData.PendingRewardEntries == null || rewardData.PendingRewardEntries.Count == 0)
            return false;

        foreach (QuestPendingRewardEntryDefinition entryData in rewardData.PendingRewardEntries)
        {
            if (
                entryData == null
                || entryData.EntryType == ""
                || !PendingCharacterRewardContentRules.IsSupportedEntryType(entryData.EntryType)
                || entryData.TargetId == ""
                || entryData.Amount == 0
            )
            {
                return false;
            }
        }
        return true;
    }
}
