using System.Collections.Generic;
using Godot;

internal sealed class QuestAcceptContext
{
    public PartyState PartyState { get; init; }
    public PartyWarehouseService WarehouseService { get; init; }
    public int PartyGold { get; init; }
    public int WorldStep { get; init; }
    public string SettlementId { get; init; } = "";
    public int SettlementTier { get; init; }
    public IReadOnlyDictionary<StringName, QuestDefinition> QuestDefs { get; init; }
}

internal sealed class QuestAcceptAvailabilityResult
{
    public bool CanAccept { get; init; }
    public StringName LockReasonId { get; init; } = "";
    public string DisabledReason { get; init; } = "";

    public static QuestAcceptAvailabilityResult Accept() =>
        new() { CanAccept = true };

    public static QuestAcceptAvailabilityResult Reject(StringName lockReasonId, string disabledReason) =>
        new() { CanAccept = false, LockReasonId = lockReasonId, DisabledReason = disabledReason };
}

internal sealed class QuestAcceptRequirementEvaluator
{
    public static readonly QuestAcceptRequirementEvaluator Shared = new();

    internal QuestAcceptAvailabilityResult Evaluate(
        QuestDefinition questDef,
        QuestAcceptContext context
    )
    {
        if (questDef == null)
        {
            return QuestAcceptAvailabilityResult.Reject(
                "missing_quest_def",
                "QuestDefinition 不存在，无法评估任务接取条件。"
            );
        }

        if (questDef.AcceptRequirements == null || questDef.AcceptRequirements.Count == 0)
            return QuestAcceptAvailabilityResult.Accept();

        foreach (QuestAcceptRequirementDefinition requirement in questDef.AcceptRequirements)
        {
            if (requirement == null)
            {
                return QuestAcceptAvailabilityResult.Reject(
                    "unknown_requirement",
                    "任务接取需求条目为空。"
                );
            }

            QuestAcceptAvailabilityResult result = requirement.RequirementKind switch
            {
                QuestAcceptRequirementKind.QuestCompleted =>
                    EvaluateQuestCompleted(requirement, context),
                QuestAcceptRequirementKind.QuestActive =>
                    EvaluateQuestActive(requirement, context),
                QuestAcceptRequirementKind.QuestNotCompleted =>
                    EvaluateQuestNotCompleted(requirement, context),
                QuestAcceptRequirementKind.ActivePartyMembersMin =>
                    EvaluateActivePartyMembersMin(requirement, context),
                _ => QuestAcceptAvailabilityResult.Reject(
                    "unknown_requirement",
                    $"未知需求类型：{requirement.RequirementType}"
                ),
            };

            if (!result.CanAccept)
                return result;
        }

        return QuestAcceptAvailabilityResult.Accept();
    }

    private static QuestAcceptAvailabilityResult EvaluateQuestCompleted(
        QuestAcceptRequirementDefinition requirement,
        QuestAcceptContext context
    )
    {
        PartyState partyState = context?.PartyState;
        if (partyState == null)
            return QuestAcceptAvailabilityResult.Reject("missing_party_state", "PartyState 不存在，无法评估任务接取条件。");

        StringName questId = requirement?.QuestId ?? "";
        if (questId == "")
            return QuestAcceptAvailabilityResult.Reject("missing_quest_id", "quest_completed 需求缺少 quest_id。");

        if (partyState.HasCompletedQuest(questId))
            return QuestAcceptAvailabilityResult.Accept();

        return QuestAcceptAvailabilityResult.Reject(
            "quest_not_completed",
            $"需先完成任务：{GetQuestDisplayName(questId, context)}"
        );
    }

    private static QuestAcceptAvailabilityResult EvaluateQuestActive(
        QuestAcceptRequirementDefinition requirement,
        QuestAcceptContext context
    )
    {
        PartyState partyState = context?.PartyState;
        if (partyState == null)
            return QuestAcceptAvailabilityResult.Reject("missing_party_state", "PartyState 不存在，无法评估任务接取条件。");

        StringName questId = requirement?.QuestId ?? "";
        if (questId == "")
            return QuestAcceptAvailabilityResult.Reject("missing_quest_id", "quest_active 需求缺少 quest_id。");

        if (partyState.HasActiveQuest(questId))
            return QuestAcceptAvailabilityResult.Accept();

        return QuestAcceptAvailabilityResult.Reject(
            "quest_not_active",
            $"需先接取任务：{GetQuestDisplayName(questId, context)}"
        );
    }

    private static QuestAcceptAvailabilityResult EvaluateQuestNotCompleted(
        QuestAcceptRequirementDefinition requirement,
        QuestAcceptContext context
    )
    {
        PartyState partyState = context?.PartyState;
        if (partyState == null)
            return QuestAcceptAvailabilityResult.Reject("missing_party_state", "PartyState 不存在，无法评估任务接取条件。");

        StringName questId = requirement?.QuestId ?? "";
        if (questId == "")
            return QuestAcceptAvailabilityResult.Reject("missing_quest_id", "quest_not_completed 需求缺少 quest_id。");

        if (!partyState.HasCompletedQuest(questId))
            return QuestAcceptAvailabilityResult.Accept();

        return QuestAcceptAvailabilityResult.Reject(
            "quest_already_completed",
            $"不能重复完成该任务线：{GetQuestDisplayName(questId, context)}"
        );
    }

    private static QuestAcceptAvailabilityResult EvaluateActivePartyMembersMin(
        QuestAcceptRequirementDefinition requirement,
        QuestAcceptContext context
    )
    {
        PartyState partyState = context?.PartyState;
        if (partyState == null)
            return QuestAcceptAvailabilityResult.Reject(
                "missing_party_state",
                "PartyState 不存在，无法评估任务接取条件。"
            );
        if (requirement == null || requirement.Count <= 0)
            return QuestAcceptAvailabilityResult.Reject(
                "invalid_active_party_members_min",
                "active_party_members_min 需要正数 count。"
            );

        int activeAliveCount = 0;
        if (partyState.active_member_ids != null)
        {
            foreach (StringName memberId in partyState.active_member_ids)
            {
                if (IsReserveMember(partyState, memberId))
                    continue;
                PartyMemberState memberState = partyState.GetMemberState(memberId);
                if (memberState != null && !memberState.IsDead())
                    activeAliveCount++;
            }
        }
        if (activeAliveCount >= requirement.Count)
            return QuestAcceptAvailabilityResult.Accept();
        return QuestAcceptAvailabilityResult.Reject(
            "active_party_members_below_minimum",
            $"至少需要 {requirement.Count} 名可战斗的出战成员（当前 {activeAliveCount} 名）。"
        );
    }

    private static bool IsReserveMember(PartyState partyState, StringName memberId)
    {
        if (partyState?.reserve_member_ids == null)
            return false;
        foreach (StringName reserveMemberId in partyState.reserve_member_ids)
        {
            if (reserveMemberId == memberId)
                return true;
        }
        return false;
    }

    private static string GetQuestDisplayName(StringName questId, QuestAcceptContext context)
    {
        if (
            questId != null
            && context?.QuestDefs != null
            && context.QuestDefs.TryGetValue(questId, out QuestDefinition questDef)
            && questDef != null
            && !string.IsNullOrEmpty(questDef.DisplayName)
        )
            return questDef.DisplayName;
        return questId?.ToString() ?? "";
    }
}
