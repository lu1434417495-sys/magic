using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal sealed class NpcQuestOfferActionRequest
{
    internal StringName QuestId { get; init; } = "";
    internal bool ConfirmAccept { get; init; }

    internal static bool TryParse(GDictionary payload, out NpcQuestOfferActionRequest request)
    {
        request = null;
        if (payload == null)
            return false;
        StringName questId = GameRuntimeSettlementCommandHandler.ReadStringName(payload, "quest_id");
        if (questId == "")
            return false;
        request = new NpcQuestOfferActionRequest
        {
            QuestId = questId,
            ConfirmAccept = GameRuntimeSettlementCommandHandler.ReadBool(
                payload,
                "confirm_accept",
                false
            ),
        };
        return true;
    }
}

internal sealed class GameRuntimeNpcQuestOfferCommandHandler
{
    private GameRuntimeSettlementCommandHandler _owner;
    private GameRuntimeContractBoardCommandHandler _contractBoardHandler;

    internal void Setup(
        GameRuntimeSettlementCommandHandler owner,
        GameRuntimeContractBoardCommandHandler contractBoardHandler
    )
    {
        _owner = owner;
        _contractBoardHandler = contractBoardHandler;
    }

    internal IReadOnlyDictionary<string, object> GetNpcQuestOfferWindowDataSnapshotPlain()
    {
        NpcQuestOfferWindowData data = GetActiveNpcQuestOfferContextTyped();
        return data?.BuildSnapshotPlain()
            ?? GameRuntimeSettlementCommandHandler.EmptyPlainDictionary();
    }

    internal NpcQuestOfferWindowData GetActiveNpcQuestOfferContextTyped() =>
        _owner.GetActiveNpcQuestOfferData();

    internal RuntimeCommandResult CancelActiveConfirmation()
    {
        NpcQuestOfferWindowData context = GetActiveNpcQuestOfferContextTyped();
        if (context == null || _owner.GetActiveModalKind() != RuntimeModalKind.NpcQuestOffer)
            return _owner.RuntimeCommandError("当前没有打开 NPC 委托面板。");

        _clear_npc_quest_offer_confirmation_context();
        _refresh_active_npc_quest_offer_context("");
        const string message = "已取消委托接受确认。";
        _owner.UpdateStatus(message);
        return _owner.RuntimeCommandOk(message);
    }

    internal bool _try_open_npc_quest_offer(
        string settlement_id,
        string action_id,
        GDictionary payload,
        out GDictionary result
    )
    {
        result = new GDictionary();
        if (_is_npc_quest_offer_modal_submission(payload))
            return false;
        string interactionScriptId = GameRuntimeSettlementCommandHandler.ReadString(
            payload,
            "interaction_script_id"
        );
        if (interactionScriptId == "")
            return false;

        List<QuestDefinition> npcQuests = QuestBoardOfferService.CollectOrderedQuests(
            _owner.GetQuestDefsTyped(),
            QuestOfferChannelKind.NpcOffer,
            interactionScriptId,
            _owner.GetWorldGenerationId(),
            _resolve_settlement_template_id(settlement_id)
        );
        if (npcQuests.Count == 0)
            return false;

        NpcQuestOfferWindowData windowData = _build_npc_quest_offer_window_data(
            settlement_id,
            action_id,
            interactionScriptId,
            npcQuests
        );
        string npcName = GameRuntimeSettlementCommandHandler.ReadString(payload, "npc_name");
        if (!string.IsNullOrEmpty(npcName))
            windowData.NpcName = npcName;
        _owner.SetActiveNpcQuestOfferContext(windowData);
        _owner.SetActiveModalKind(RuntimeModalKind.NpcQuestOffer);
        _owner.UpdateStatus($"正在与{windowData.NpcName}交谈。");
        result = _owner.CommandOk($"已打开 {interactionScriptId} 的委托。");
        return true;
    }

    private NpcQuestOfferWindowData _build_npc_quest_offer_window_data(
        string settlement_id,
        string actionId,
        string npcInteractionId,
        List<QuestDefinition> npcQuests
    )
    {
        var windowData = new NpcQuestOfferWindowData
        {
            SettlementId = settlement_id,
            ActionId = actionId,
            NpcInteractionId = npcInteractionId,
            NpcName = _resolve_npc_display_name(npcInteractionId),
        };

        PartyState partyState = _owner.GetPartyState();
        QuestAcceptContext acceptContext = _owner._build_quest_accept_context();
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates =
            _owner.GetEnemyTemplateDefinitionsTyped();
        IReadOnlyDictionary<StringName, ItemDefinition> items = _owner._GetItemDefsTyped();
        IReadOnlyDictionary<StringName, SkillDefinition> skills = _owner.GetSkillDefinitionsTyped();

        foreach (QuestDefinition questDefinition in npcQuests)
        {
            QuestBoardOfferService.TryBuildQuestData(
                questDefinition,
                out ContractBoardQuestData questData
            );
            string stateId = QuestBoardOfferService.ResolveQuestStateId(
                partyState,
                questDefinition.QuestId,
                questDefinition.IsRepeatable,
                questDefinition.CanRestartAfterFailure
            );
            bool hasSubmitItemObjective =
                questData != null
                && QuestBoardOfferService.HasSubmitItemObjective(questData.ObjectiveEntries);
            QuestOfferEntryAvailability availability =
                QuestBoardOfferService.EvaluateEntryAvailability(
                    questDefinition,
                    QuestOfferChannelKind.NpcOffer,
                    stateId,
                    hasSubmitItemObjective,
                    _owner._quest_accept_evaluator,
                    acceptContext
                );

            string summaryText =
                questData != null
                    ? QuestBoardOfferService.BuildObjectiveSummary(
                        questData,
                        partyState,
                        stateId,
                        enemyTemplates,
                        items,
                        _owner.GetItemDisplayName
                    )
                    : "";
            string costLabel =
                questData != null
                    ? QuestBoardOfferService.BuildRewardLabel(
                        questData.RewardEntries,
                        partyState,
                        items,
                        skills,
                        _owner.GetItemDisplayName
                    )
                    : "奖励：无";
            string stateLabel =
                !availability.IsEnabled && QuestBoardOfferService.IsAcceptState(stateId)
                    ? "未解锁"
                    : QuestBoardOfferService.BuildStateLabel(stateId);

            windowData.Entries.Add(
                new NpcQuestOfferEntryData
                {
                    QuestId = questDefinition.QuestId.ToString(),
                    DisplayName = questDefinition.DisplayName,
                    Description = questDefinition.Description,
                    AcceptDialogueText = questDefinition.AcceptDialogueText,
                    SummaryText = summaryText,
                    CostLabel = costLabel,
                    StateId = stateId,
                    StateLabel = stateLabel,
                    ActionLabel = QuestBoardOfferService.BuildActionLabel(
                        QuestOfferChannelKind.NpcOffer,
                        stateId,
                        hasSubmitItemObjective
                    ),
                    IsEnabled = availability.IsEnabled,
                    DisabledReason = availability.DisabledReason,
                    LockReasonId = availability.LockReasonId.ToString(),
                    AcceptFeedbackSuccess = questDefinition.AcceptFeedbackSuccess,
                    AcceptFeedbackFailure = questDefinition.AcceptFeedbackFailure,
                    AcceptConfirmationText = questDefinition.AcceptConfirmationText,
                }
            );
        }

        windowData.SelectedQuestId = QuestBoardOfferService.ResolveDefaultSelectedNpcQuestId(
            windowData.Entries
        );
        return windowData;
    }

    private static string _resolve_npc_display_name(string npcInteractionId)
    {
        if (npcInteractionId.StartsWith("npc_"))
            npcInteractionId = npcInteractionId.Substring(4);
        return npcInteractionId.Replace("_", " ");
    }

    internal bool _is_npc_quest_offer_modal_submission(GDictionary payload) =>
        GameRuntimeSettlementCommandHandler.ReadString(payload, "submission_source")
        == "npc_quest_offer";

    // Reached only through the settlement action pipeline, which has already matched the
    // open NPC offer modal (non-null context) to settlement_id and action_id.
    internal GDictionary _submit_npc_quest_offer_action(
        string settlement_id,
        string action_id,
        GDictionary payload
    )
    {
        if (!NpcQuestOfferActionRequest.TryParse(payload, out NpcQuestOfferActionRequest request))
            return _reject_npc_quest_offer_submission("NPC 委托提交缺少 quest_id。");

        NpcQuestOfferWindowData npcContext = GetActiveNpcQuestOfferContextTyped();
        StringName questId = request.QuestId;
        QuestDefinition questDefinition = _owner.GetQuestDefinition(questId);
        if (questDefinition == null || questDefinition.ProviderKind != "npc")
            return _reject_npc_quest_offer_submission("该任务不是 NPC 委托。");

        if (questDefinition.ProviderInteractionId != npcContext.NpcInteractionId)
            return _reject_npc_quest_offer_submission("该任务不属于当前 NPC。");

        if (
            !questDefinition.ListingChannels.Contains(
                new StringName(GameRuntimeSettlementCommandHandler.NPC_OFFER_LISTING_CHANNEL)
            )
        )
        {
            return _reject_npc_quest_offer_submission("该任务未配置为 NPC 委托。");
        }
        if (
            !QuestListingScopeRules.IsListed(
                questDefinition,
                _owner.GetWorldGenerationId(),
                _resolve_settlement_template_id(settlement_id)
            )
        )
        {
            return _reject_npc_quest_offer_submission("该任务不在当前地域提供。");
        }

        // The dialog browses entries locally and submits the selected quest ID.
        // Keep refresh and confirmation tied to that validated entry, not the opening default.
        npcContext.SelectedQuestId = questId.ToString();
        _owner.SetActiveNpcQuestOfferContext(npcContext);
        if (
            !string.IsNullOrEmpty(npcContext.PendingConfirmationQuestId)
            && npcContext.PendingConfirmationQuestId != questId.ToString()
        )
        {
            _clear_npc_quest_offer_confirmation_context();
        }

        PartyState partyState = _owner.GetPartyState();
        string stateId = QuestBoardOfferService.ResolveQuestStateId(
            partyState,
            questDefinition.QuestId,
            questDefinition.IsRepeatable,
            questDefinition.CanRestartAfterFailure
        );
        bool isAcceptState = QuestBoardOfferService.IsAcceptState(stateId);
        bool hasPendingConfirmation = npcContext.PendingConfirmationQuestId == questId.ToString();

        if (isAcceptState)
        {
            QuestAcceptAvailabilityResult availability = _owner._quest_accept_evaluator.Evaluate(
                questDefinition,
                _owner._build_quest_accept_context()
            );
            if (!availability.CanAccept)
            {
                return _reject_npc_quest_offer_entry(
                    !string.IsNullOrEmpty(questDefinition.AcceptFeedbackFailure)
                        ? questDefinition.AcceptFeedbackFailure
                        : $"不满足接取条件：{availability.DisabledReason}"
                );
            }
        }

        QuestConfirmationGateResult confirmationGate =
            QuestBoardOfferService.EvaluateConfirmationGate(
                QuestOfferChannelKind.NpcOffer,
                stateId,
                questDefinition.AcceptConfirmationText,
                request.ConfirmAccept,
                hasPendingConfirmation
            );
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RequestConfirmation)
        {
            _set_npc_quest_offer_confirmation_context(
                questId,
                questDefinition.AcceptConfirmationText
            );
            return _owner.CommandOk(confirmationGate.Message);
        }
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RejectBypass)
        {
            return _reject_npc_quest_offer_entry(confirmationGate.Message);
        }
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RemindConfirmation)
        {
            _refresh_active_npc_quest_offer_context(confirmationGate.Message);
            _owner.UpdateStatus(confirmationGate.Message);
            return _owner.CommandOk(confirmationGate.Message);
        }
        if (hasPendingConfirmation)
            _clear_npc_quest_offer_confirmation_context();

        QuestBoardOfferService.TryBuildQuestData(
            questDefinition,
            out ContractBoardQuestData questData
        );
        QuestOfferActionExecutionResult execution =
            QuestBoardOfferService.ExecutePrimaryQuestAction(
                questId,
                questDefinition,
                questData?.ObjectiveEntries ?? questDefinition.Objectives,
                partyState,
                stateId,
                _owner.CommandAcceptQuestTyped,
                _owner.CommandClaimQuestTyped,
                _owner.CommandSubmitQuestItemTyped
            );
        RuntimeCommandResult commandResult = execution.CommandResult;
        if (!commandResult.Ok)
            return _reject_npc_quest_offer_entry(commandResult.Message);

        string successFeedback = isAcceptState
            ? !string.IsNullOrEmpty(questDefinition.AcceptFeedbackSuccess)
                ? questDefinition.AcceptFeedbackSuccess
                : $"已接受委托 {questDefinition.DisplayName}。"
            : string.IsNullOrEmpty(commandResult.Message)
                ? stateId == "claimable"
                    ? $"已领取 {questDefinition.DisplayName} 的奖励。"
                    : $"已提交 {questDefinition.DisplayName} 的任务物品。"
                : commandResult.Message;
        _refresh_active_npc_quest_offer_context(successFeedback);
        _owner.UpdateStatus(successFeedback);
        return _owner.CommandOk(successFeedback);
    }

    // Rejects a submission before its entry is validated; the panel keeps its feedback.
    private GDictionary _reject_npc_quest_offer_submission(string message)
    {
        _owner.UpdateStatus(message);
        return _owner.CommandError(message);
    }

    // Rejects a validated entry and shows the reason in the panel feedback.
    private GDictionary _reject_npc_quest_offer_entry(string message)
    {
        _refresh_active_npc_quest_offer_context(message);
        return _reject_npc_quest_offer_submission(message);
    }

    private void _refresh_active_npc_quest_offer_context(string feedback_text)
    {
        NpcQuestOfferWindowData context = GetActiveNpcQuestOfferContextTyped();
        if (context == null)
            return;

        string settlementId = context.SettlementId;
        string npcInteractionId = context.NpcInteractionId;
        List<QuestDefinition> npcQuests = QuestBoardOfferService.CollectOrderedQuests(
            _owner.GetQuestDefsTyped(),
            QuestOfferChannelKind.NpcOffer,
            npcInteractionId,
            _owner.GetWorldGenerationId(),
            _resolve_settlement_template_id(settlementId)
        );
        if (npcQuests.Count == 0)
            return;

        NpcQuestOfferWindowData refreshed = _build_npc_quest_offer_window_data(
            settlementId,
            context.ActionId,
            npcInteractionId,
            npcQuests
        );
        refreshed.FeedbackText = feedback_text;
        refreshed.NpcName = context.NpcName;
        refreshed.SelectedQuestId = QuestBoardOfferService.ResolveDefaultSelectedNpcQuestId(
            refreshed.Entries,
            context.SelectedQuestId
        );
        refreshed.PendingConfirmationQuestId = context.PendingConfirmationQuestId;
        refreshed.PendingConfirmationText = context.PendingConfirmationText;
        refreshed.PendingConfirmationSource = context.PendingConfirmationSource;
        _owner.SetActiveNpcQuestOfferContext(refreshed);
    }

    private void _set_npc_quest_offer_confirmation_context(
        StringName questId,
        string confirmationText
    )
    {
        NpcQuestOfferWindowData context = GetActiveNpcQuestOfferContextTyped();
        if (context == null)
            return;
        context.PendingConfirmationQuestId = questId.ToString();
        context.PendingConfirmationText = confirmationText;
        context.PendingConfirmationSource = "npc_quest_offer";
        _owner.SetActiveNpcQuestOfferContext(context);
    }

    private StringName _resolve_settlement_template_id(string settlementId)
    {
        using GodotProjectionLease<GDictionary> settlementLease =
            _owner.GetSettlementRecordLease(settlementId);
        return new StringName(
            GameRuntimeSettlementCommandHandler
                .ReadString(settlementLease.Value, "template_id")
                .Trim()
        );
    }

    private void _clear_npc_quest_offer_confirmation_context()
    {
        NpcQuestOfferWindowData context = GetActiveNpcQuestOfferContextTyped();
        if (context == null)
            return;
        context.PendingConfirmationQuestId = "";
        context.PendingConfirmationText = "";
        context.PendingConfirmationSource = "";
        _owner.SetActiveNpcQuestOfferContext(context);
    }
}
