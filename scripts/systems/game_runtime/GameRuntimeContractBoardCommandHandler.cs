using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal sealed class ContractBoardQuestData
{
    public QuestDefinition QuestDefinition { get; }
    public StringName QuestId { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public string ProviderInteractionId { get; }
    public IReadOnlyList<QuestObjectiveDefinition> ObjectiveEntries { get; }
    public IReadOnlyList<QuestRewardDefinition> RewardEntries { get; }
    public bool IsRepeatable { get; }
    public string AcceptDialogueText { get; }
    public string AcceptFeedbackSuccess { get; }
    public string AcceptFeedbackFailure { get; }
    public string AcceptConfirmationText { get; }

    internal ContractBoardQuestData(
        QuestDefinition questDefinition,
        string displayName,
        string description,
        string providerInteractionId,
        IReadOnlyList<QuestObjectiveDefinition> objectiveEntries,
        IReadOnlyList<QuestRewardDefinition> rewardEntries
    )
    {
        QuestDefinition = questDefinition;
        QuestId = questDefinition?.QuestId ?? "";
        DisplayName = displayName ?? "";
        Description = description ?? "";
        ProviderInteractionId = providerInteractionId ?? "";
        ObjectiveEntries =
            objectiveEntries ?? System.Array.Empty<QuestObjectiveDefinition>();
        RewardEntries = rewardEntries ?? System.Array.Empty<QuestRewardDefinition>();
        IsRepeatable = questDefinition?.IsRepeatable ?? false;
        AcceptDialogueText = questDefinition?.AcceptDialogueText ?? "";
        AcceptFeedbackSuccess = questDefinition?.AcceptFeedbackSuccess ?? "";
        AcceptFeedbackFailure = questDefinition?.AcceptFeedbackFailure ?? "";
        AcceptConfirmationText = questDefinition?.AcceptConfirmationText ?? "";
    }
}

internal sealed class GameRuntimeContractBoardCommandHandler
{
    private GameRuntimeSettlementCommandHandler _owner;
    private GameRuntimeNpcQuestOfferCommandHandler _npcQuestOfferHandler;
    private GameRuntimeSettlementWindowDataBuilder _windowDataBuilder;
    private QuestBoardWindowData _activeQuestBoardContext = QuestBoardWindowData.Empty;

    internal void Setup(
        GameRuntimeSettlementCommandHandler owner,
        GameRuntimeNpcQuestOfferCommandHandler npcQuestOfferHandler,
        GameRuntimeSettlementWindowDataBuilder windowDataBuilder
    )
    {
        _owner = owner;
        _npcQuestOfferHandler = npcQuestOfferHandler;
        _windowDataBuilder = windowDataBuilder;
    }

    internal IReadOnlyDictionary<string, object> GetContractBoardWindowDataSnapshotPlain() =>
        GetActiveContractBoardContextTyped().BuildSnapshotPlain();

    internal SettlementServiceWindowData GetActiveContractBoardContextTyped() =>
        _owner.GetActiveContractBoardContextTyped();

    internal QuestBoardWindowData GetActiveQuestBoardContextTyped()
    {
        RuntimeModalKind activeModal = _owner?.GetActiveModalKind() ?? RuntimeModalKind.None;
        if (
            activeModal == RuntimeModalKind.ContractBoard
            && _activeQuestBoardContext.IsValid
            && _activeQuestBoardContext.BoardKind == QuestBoardKind.ContractBoard
        )
        {
            return _activeQuestBoardContext;
        }
        if (
            activeModal == RuntimeModalKind.BountyBoard
            && _activeQuestBoardContext.IsValid
            && _activeQuestBoardContext.BoardKind == QuestBoardKind.BountyBoard
        )
        {
            return _activeQuestBoardContext;
        }
        return QuestBoardWindowData.Empty;
    }

    internal QuestBoardWindowData GetStoredQuestBoardContextTyped() =>
        _activeQuestBoardContext ?? QuestBoardWindowData.Empty;

    internal void SetActiveQuestBoardContext(QuestBoardWindowData data)
    {
        _activeQuestBoardContext = data ?? QuestBoardWindowData.Empty;
    }

    internal void ClearActiveQuestBoardContext()
    {
        _activeQuestBoardContext = QuestBoardWindowData.Empty;
    }

    internal IReadOnlyDictionary<string, object> GetQuestBoardWindowDataSnapshotPlain() =>
        GetActiveQuestBoardContextTyped().BuildSnapshotPlain();

    internal void _open_contract_board_modal(string settlement_id, GDictionary payload)
    {
        (SettlementServiceWindowData legacyData, QuestBoardWindowData unifiedData) =
            _build_contract_board_contexts(
                settlement_id,
                GameRuntimeSettlementCommandHandler.ReadString(payload, "action_id"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "interaction_script_id").Trim(),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "facility_id"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "facility_name"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "npc_id"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "npc_name"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "service_type"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "feedback_text"),
                preferredSelectedQuestId: "",
                confirmation: null
            );
        _owner.SetActiveContractBoardContext(legacyData);
        SetActiveQuestBoardContext(unifiedData);
        _owner.SetActiveModalKind(RuntimeModalKind.ContractBoard);
        _owner.UpdateStatus(
            $"已打开 {GameRuntimeSettlementCommandHandler.ReadString(payload, "facility_name", "据点任务板")} 的任务板。"
        );
    }

    internal bool _is_bounty_board_modal_submission(GDictionary payload) =>
        GameRuntimeSettlementCommandHandler.ReadSubmissionSource(payload)
        == SettlementSubmissionSource.BountyBoard;

    internal void _open_bounty_board_modal(string settlement_id, GDictionary payload)
    {
        (BountyBoardWindowData legacyData, QuestBoardWindowData unifiedData) =
            _build_bounty_board_contexts(
                settlement_id,
                GameRuntimeSettlementCommandHandler.ReadString(payload, "action_id"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "interaction_script_id").Trim(),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "facility_name", "悬赏板"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "npc_name", "登记员"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "service_type", "悬赏"),
                GameRuntimeSettlementCommandHandler.ReadString(payload, "feedback_text"),
                preferredSelectedQuestId: "",
                confirmation: null
            );
        SetActiveBountyBoardContext(legacyData);
        SetActiveQuestBoardContext(unifiedData);
        _owner.SetActiveModalKind(RuntimeModalKind.BountyBoard);
        _owner.UpdateStatus(
            $"已打开 {GameRuntimeSettlementCommandHandler.ReadString(payload, "facility_name", "悬赏板")} 的悬赏板。"
        );
    }

    internal RuntimeCommandResult CancelActiveConfirmation()
    {
        RuntimeModalKind activeModal = _owner?.GetActiveModalKind() ?? RuntimeModalKind.None;
        if (activeModal == RuntimeModalKind.ContractBoard)
        {
            _clear_contract_board_confirmation_context();
            _refresh_active_contract_board_context("");
            const string message = "已取消契约接取确认。";
            _owner.UpdateStatus(message);
            return _owner.RuntimeCommandOk(message);
        }
        if (activeModal == RuntimeModalKind.BountyBoard)
        {
            _clear_bounty_board_confirmation_context();
            _refresh_active_bounty_board_context("");
            const string message = "已取消悬赏接取确认。";
            _owner.UpdateStatus(message);
            return _owner.RuntimeCommandOk(message);
        }
        return _owner.RuntimeCommandError("当前没有打开任务板或悬赏板。");
    }

    // Reached only through the settlement action pipeline, which has already matched the
    // open bounty board modal (non-null context) to settlement_id and action_id.
    internal GDictionary _submit_bounty_board_quest_action(
        string settlement_id,
        string action_id,
        GDictionary payload
    )
    {
        BountyBoardWindowData bountyContext = GetActiveBountyBoardContextTyped();
        StringName questId = GameRuntimeSettlementCommandHandler.ReadStringName(payload, "quest_id");
        if (questId == "")
            return _reject_bounty_board_submission("当前悬赏条目缺少 quest_id，无法接取。");

        string providerInteractionId = GameRuntimeSettlementCommandHandler
            .ReadString(payload, "provider_interaction_id")
            .Trim();
        if (string.IsNullOrEmpty(providerInteractionId))
            providerInteractionId = bountyContext.ProviderInteractionId.Trim();

        IReadOnlyDictionary<StringName, QuestDefinition> questDefs = _owner.GetQuestDefsTyped();
        if (
            !questDefs.TryGetValue(questId, out QuestDefinition questDefinition)
            || questDefinition == null
            || !QuestBoardOfferService.MatchesOfferChannel(
                questDefinition,
                QuestOfferChannelKind.BountyBoard,
                providerInteractionId,
                _owner.GetWorldGenerationId(),
                new StringName(bountyContext.SettlementTemplateId)
            )
        )
        {
            return _reject_bounty_board_submission($"当前悬赏板未找到悬赏 {questId}。");
        }
        if (!QuestBoardOfferService.TryBuildQuestData(questDefinition, out ContractBoardQuestData questData))
        {
            return _reject_bounty_board_submission($"悬赏 {questId} 配置无效，无法处理。");
        }

        SettlementServiceConfirmationData pendingConfirmation =
            GetActiveBountyBoardConfirmation();
        if (pendingConfirmation != null && pendingConfirmation.QuestId != questId)
        {
            _clear_bounty_board_confirmation_context();
            pendingConfirmation = null;
        }

        PartyState partyState = _owner.GetPartyState();
        string stateId = QuestBoardOfferService.ResolveQuestStateId(
            partyState,
            questData.QuestId,
            questData.IsRepeatable,
            questDefinition.CanRestartAfterFailure
        );
        if (QuestBoardOfferService.IsAcceptState(stateId))
        {
            QuestAcceptAvailabilityResult availability = _owner._quest_accept_evaluator.Evaluate(
                questDefinition,
                _owner._build_quest_accept_context()
            );
            if (!availability.CanAccept)
            {
                return _reject_bounty_board_submission(
                    !string.IsNullOrEmpty(questData.AcceptFeedbackFailure)
                        ? questData.AcceptFeedbackFailure
                        : $"不满足接取条件：{availability.DisabledReason}"
                );
            }
        }

        bool confirmAccept = GameRuntimeSettlementCommandHandler.ReadBool(
            payload,
            "confirm_accept",
            false
        );
        bool hasPendingConfirmation =
            pendingConfirmation != null && pendingConfirmation.QuestId == questId;
        QuestConfirmationGateResult confirmationGate =
            QuestBoardOfferService.EvaluateConfirmationGate(
                QuestOfferChannelKind.BountyBoard,
                stateId,
                questData.AcceptConfirmationText,
                confirmAccept,
                hasPendingConfirmation
            );
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RequestConfirmation)
        {
            _set_bounty_board_confirmation_context(questId, questData.AcceptConfirmationText);
            _owner.UpdateStatus(confirmationGate.Message);
            return _owner.CommandOk(confirmationGate.Message);
        }
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RejectBypass)
        {
            return _reject_bounty_board_submission(confirmationGate.Message);
        }
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RemindConfirmation)
        {
            _refresh_active_bounty_board_context(confirmationGate.Message, questId.ToString());
            _owner.SetSettlementFeedbackText(confirmationGate.Message);
            _owner.UpdateStatus(confirmationGate.Message);
            return _owner.CommandOk(confirmationGate.Message);
        }
        if (hasPendingConfirmation)
            _clear_bounty_board_confirmation_context();

        QuestOfferActionExecutionResult execution =
            QuestBoardOfferService.ExecutePrimaryQuestAction(
                questId,
                questDefinition,
                questData.ObjectiveEntries,
                partyState,
                stateId,
                _owner.CommandAcceptQuestTyped,
                _owner.CommandClaimQuestTyped,
                _owner.CommandSubmitQuestItemTyped
            );
        RuntimeCommandResult commandResult = execution.CommandResult;
        string message;
        if (commandResult.Ok && execution.IsAcceptAction)
        {
            message = !string.IsNullOrEmpty(questData.AcceptFeedbackSuccess)
                ? questData.AcceptFeedbackSuccess
                : $"已接取悬赏 {questData.DisplayName}。";
        }
        else
        {
            message = string.IsNullOrEmpty(commandResult.Message)
                ? "悬赏处理失败。"
                : commandResult.Message;
        }
        _owner.SetActiveSettlementId(settlement_id);
        _owner.SetActiveModalKind(RuntimeModalKind.BountyBoard);
        _owner.SetSettlementFeedbackText(message);
        _refresh_active_bounty_board_context(message, questId.ToString());
        return commandResult.Ok ? _owner.CommandOk(message) : _owner.CommandError(message);
    }

    internal IReadOnlyDictionary<string, object> GetBountyBoardWindowDataSnapshotPlain()
    {
        BountyBoardWindowData data = GetActiveBountyBoardContextTyped();
        return (data ?? BountyBoardWindowData.Empty).BuildSnapshotPlain();
    }

    internal BountyBoardWindowData GetActiveBountyBoardContextTyped() =>
        _owner.GetActiveBountyBoardData();

    internal void SetActiveBountyBoardContext(BountyBoardWindowData data) =>
        _owner.SetActiveBountyBoardRuntimeContext(data);

    internal void ClearActiveBountyBoardContext()
    {
        _owner.ClearActiveBountyBoardRuntimeContext();
        if (_activeQuestBoardContext.BoardKind == QuestBoardKind.BountyBoard)
            ClearActiveQuestBoardContext();
    }

    internal bool _is_contract_board_modal_submission(GDictionary payload) =>
        GameRuntimeSettlementCommandHandler.ReadSubmissionSource(payload)
        == SettlementSubmissionSource.ContractBoard;

    // Reached only through the settlement action pipeline, which has already matched the
    // open contract board modal to settlement_id and action_id.
    internal GDictionary _submit_contract_board_quest_action(
        string settlement_id,
        string action_id,
        GDictionary payload
    )
    {
        StringName questId = GameRuntimeSettlementCommandHandler.ReadStringName(payload, "quest_id");
        if (questId == "")
            return _reject_contract_board_submission("当前契约条目缺少 quest_id，无法接取。");

        ContractBoardQuestData questData = _resolve_contract_board_submission_quest_data(questId);
        if (questData == null)
            return _reject_contract_board_submission($"当前任务板未找到契约 {questId}。");

        string providerInteractionId = GameRuntimeSettlementCommandHandler
            .ReadString(payload, "provider_interaction_id")
            .Trim();
        if (string.IsNullOrEmpty(providerInteractionId))
        {
            return _reject_contract_board_submission(
                "当前契约条目缺少 provider_interaction_id，无法匹配任务板。"
            );
        }

        string questProviderInteractionId = questData.ProviderInteractionId.Trim();
        if (
            questProviderInteractionId != providerInteractionId
            || QuestProviderContentRules.ToProviderKind(questData.QuestDefinition)
                != QuestProviderKind.ServiceContractBoard
            || !QuestProviderContentRules
                .ToListingChannels(questData.QuestDefinition)
                .Contains(QuestListingChannel.ContractBoard)
        )
        {
            return _reject_contract_board_submission(
                $"契约 {questData.DisplayName} 不属于当前任务板。"
            );
        }

        using (
            GodotProjectionLease<GDictionary> settlementLease =
                _owner.GetSettlementRecordLease(settlement_id)
        )
        {
            StringName settlementTemplateId = new(
                GameRuntimeSettlementCommandHandler
                    .ReadString(settlementLease.Value, "template_id")
                    .Trim()
            );
            if (
                !QuestListingScopeRules.IsListed(
                    questData.QuestDefinition,
                    _owner.GetWorldGenerationId(),
                    settlementTemplateId
                )
            )
            {
                return _reject_contract_board_submission("该契约不在当前地域提供。");
            }
        }

        SettlementServiceConfirmationData pendingConfirmation =
            GetActiveContractBoardContextTyped().Confirmation;
        if (pendingConfirmation != null && pendingConfirmation.QuestId != questId)
        {
            _clear_contract_board_confirmation_context();
            pendingConfirmation = null;
        }

        PartyState partyState = _owner.GetPartyState();
        string stateId = QuestBoardOfferService.ResolveQuestStateId(
            partyState,
            questData.QuestId,
            questData.IsRepeatable,
            questData.QuestDefinition.CanRestartAfterFailure
        );
        if (QuestBoardOfferService.IsAcceptState(stateId))
        {
            QuestAcceptAvailabilityResult availability = _owner._quest_accept_evaluator.Evaluate(
                questData.QuestDefinition,
                _owner._build_quest_accept_context()
            );
            if (!availability.CanAccept)
            {
                return _reject_contract_board_submission(
                    !string.IsNullOrEmpty(questData.AcceptFeedbackFailure)
                        ? questData.AcceptFeedbackFailure
                        : $"不满足接取条件：{availability.DisabledReason}"
                );
            }
        }

        bool isConfirmationSubmission = GameRuntimeSettlementCommandHandler.ReadBool(
            payload,
            "confirm_accept",
            false
        );
        bool hasPendingConfirmation =
            pendingConfirmation != null && pendingConfirmation.QuestId == questId;
        QuestConfirmationGateResult confirmationGate =
            QuestBoardOfferService.EvaluateConfirmationGate(
                QuestOfferChannelKind.ContractBoard,
                stateId,
                questData.AcceptConfirmationText,
                isConfirmationSubmission,
                hasPendingConfirmation
            );
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RequestConfirmation)
        {
            _set_contract_board_confirmation_context(questId, questData.AcceptConfirmationText);
            return _owner.CommandOk(confirmationGate.Message);
        }
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RejectBypass)
        {
            return _reject_contract_board_submission(confirmationGate.Message);
        }
        if (confirmationGate.Outcome == QuestConfirmationGateOutcome.RemindConfirmation)
        {
            _refresh_active_contract_board_context(confirmationGate.Message, questId.ToString());
            _owner.SetSettlementFeedbackText(confirmationGate.Message);
            _owner.UpdateStatus(confirmationGate.Message);
            return _owner.CommandOk(confirmationGate.Message);
        }
        if (hasPendingConfirmation)
            _clear_contract_board_confirmation_context();

        QuestOfferActionExecutionResult execution =
            QuestBoardOfferService.ExecutePrimaryQuestAction(
                questId,
                questData.QuestDefinition,
                questData.ObjectiveEntries,
                partyState,
                stateId,
                _owner.CommandAcceptQuestTyped,
                _owner.CommandClaimQuestTyped,
                _owner.CommandSubmitQuestItemTyped
            );
        RuntimeCommandResult commandResult = execution.CommandResult;
        string message;
        if (commandResult.Ok && execution.IsAcceptAction)
        {
            message = !string.IsNullOrEmpty(questData.AcceptFeedbackSuccess)
                ? questData.AcceptFeedbackSuccess
                : $"已接取契约 {questData.DisplayName}。";
        }
        else
        {
            message = string.IsNullOrEmpty(commandResult.Message)
                ? "任务处理失败。"
                : commandResult.Message;
        }
        _owner.SetActiveSettlementId(settlement_id);
        _owner.SetActiveModalKind(RuntimeModalKind.ContractBoard);
        _owner.SetSettlementFeedbackText(message);
        _refresh_active_contract_board_context(message, questId.ToString());
        return commandResult.Ok ? _owner.CommandOk(message) : _owner.CommandError(message);
    }

    private (SettlementServiceWindowData LegacyData, QuestBoardWindowData UnifiedData)
        _build_contract_board_contexts(
            string settlement_id,
            string action_id,
            string provider_interaction_id,
            string facility_id,
            string facility_name,
            string npc_id,
            string npc_name,
            string service_type,
            string feedback_text,
            string preferredSelectedQuestId,
            SettlementServiceConfirmationData confirmation
        )
    {
        using GodotProjectionLease<GDictionary> settlementLease =
            _owner.GetSettlementRecordLease(settlement_id);
        GDictionary settlement = settlementLease.Value;
        string providerInteractionId = (provider_interaction_id ?? "").Trim();
        string settlementTemplateIdText = GameRuntimeSettlementCommandHandler
            .ReadString(settlement, "template_id")
            .Trim();
        StringName settlementTemplateId = new(settlementTemplateIdText);

        List<QuestBoardEntryData> unifiedEntries = _build_board_entries(
            QuestBoardKind.ContractBoard,
            providerInteractionId,
            _owner.GetWorldGenerationId(),
            settlementTemplateId
        );
        List<SettlementServiceWindowEntryData> legacyEntries = _project_legacy_contract_entries(
            unifiedEntries,
            providerInteractionId
        );

        string title =
            $"{GameRuntimeSettlementCommandHandler.ReadString(settlement, "display_name", settlement_id)} · 任务板";
        string meta =
            $"{FallbackText(facility_name, "任务板")} · {FallbackText(npc_name, "值守人员")} · {FallbackText(service_type, "契约")}";
        string feedbackText = feedback_text ?? "";
        string summaryText = feedbackText.Trim();
        if (string.IsNullOrEmpty(summaryText))
        {
            summaryText =
                "选择契约后会按当前状态执行接取或领奖；重复接取、待领奖励和可重复任务都会返回明确反馈。";
        }
        string stateSummaryText = !string.IsNullOrEmpty(feedbackText)
            ? feedbackText
            : _build_contract_board_state_summary(legacyEntries);

        var legacyWindowData = new SettlementServiceWindowData(
            settlement_id,
            action_id ?? "",
            SettlementPanelKind.ContractBoard,
            title,
            meta,
            summaryText,
            stateSummaryText,
            new SettlementServiceWindowLabelsData(
                "确认操作",
                "返回据点",
                "可选契约",
                "任务板概况",
                "契约状态",
                "契约奖励",
                "契约说明",
                "执行成员",
                "状态：暂无契约",
                "奖励：无",
                "当前没有可查看契约。"
            ),
            false,
            providerInteractionId,
            facility_id ?? "",
            facility_name ?? "",
            npc_id ?? "",
            npc_name ?? "",
            service_type ?? "",
            legacyEntries,
            null,
            "",
            "",
            confirmation
        );
        var unifiedWindowData = new QuestBoardWindowData(
            QuestBoardKind.ContractBoard,
            settlement_id,
            settlementTemplateIdText,
            action_id ?? "",
            providerInteractionId,
            title,
            meta,
            feedbackText,
            QuestBoardOfferService.ResolveDefaultSelectedQuestId(
                unifiedEntries,
                preferredSelectedQuestId
            ),
            confirmation,
            unifiedEntries
        );
        return (legacyWindowData, unifiedWindowData);
    }

    private (BountyBoardWindowData LegacyData, QuestBoardWindowData UnifiedData)
        _build_bounty_board_contexts(
            string settlement_id,
            string action_id,
            string provider_interaction_id,
            string facility_name,
            string npc_name,
            string service_type,
            string feedback_text,
            string preferredSelectedQuestId,
            SettlementServiceConfirmationData confirmation
        )
    {
        using GodotProjectionLease<GDictionary> settlementLease =
            _owner.GetSettlementRecordLease(settlement_id);
        GDictionary settlement = settlementLease.Value;
        string providerInteractionId = (provider_interaction_id ?? "").Trim();
        string settlementTemplateIdText = GameRuntimeSettlementCommandHandler
            .ReadString(settlement, "template_id")
            .Trim();
        StringName settlementTemplateId = new(settlementTemplateIdText);

        List<QuestBoardEntryData> unifiedEntries = _build_board_entries(
            QuestBoardKind.BountyBoard,
            providerInteractionId,
            _owner.GetWorldGenerationId(),
            settlementTemplateId
        );
        string selectedQuestId = QuestBoardOfferService.ResolveDefaultSelectedQuestId(
            unifiedEntries,
            preferredSelectedQuestId
        );
        string title =
            $"{GameRuntimeSettlementCommandHandler.ReadString(settlement, "display_name", settlement_id)} · 悬赏板";
        string meta =
            $"{FallbackText(facility_name, "悬赏板")} · {FallbackText(npc_name, "登记员")} · {FallbackText(service_type, "悬赏")}";
        string feedbackText = feedback_text ?? "";

        var legacyBountyEntries = new List<BountyBoardEntryData>(unifiedEntries.Count);
        foreach (QuestBoardEntryData entry in unifiedEntries)
        {
            legacyBountyEntries.Add(
                new BountyBoardEntryData
                {
                    QuestId = entry.QuestId,
                    DisplayName = entry.DisplayName,
                    ObjectiveSummary = entry.ObjectiveSummary,
                    RewardLabel = $"奖励：{entry.RewardSummary}",
                    DetailsText = entry.DetailsText,
                    DangerStars = entry.DangerStars,
                    DangerSource = entry.DangerSource,
                    DangerLabel = entry.DangerLabel,
                    StateId = entry.StateId,
                    StateLabel = entry.StateLabel,
                    ActionLabel = entry.ActionLabel,
                    IsEnabled = entry.IsEnabled,
                    DisabledReason = entry.DisabledReason,
                    LockReasonId = entry.LockReasonId,
                }
            );
        }

        var legacyWindowData = new BountyBoardWindowData
        {
            SettlementId = settlement_id,
            SettlementTemplateId = settlementTemplateIdText,
            ActionId = action_id ?? "",
            ProviderInteractionId = providerInteractionId,
            Title = title,
            Meta = meta,
            FeedbackText = feedbackText,
            SelectedQuestId = selectedQuestId,
            Entries = legacyBountyEntries,
        };
        var unifiedWindowData = new QuestBoardWindowData(
            QuestBoardKind.BountyBoard,
            settlement_id,
            settlementTemplateIdText,
            action_id ?? "",
            providerInteractionId,
            title,
            meta,
            feedbackText,
            selectedQuestId,
            confirmation,
            unifiedEntries
        );
        return (legacyWindowData, unifiedWindowData);
    }

    private List<QuestBoardEntryData> _build_board_entries(
        QuestBoardKind boardKind,
        string provider_interaction_id,
        StringName world_generation_id,
        StringName settlement_template_id
    )
    {
        var entries = new List<QuestBoardEntryData>();
        List<QuestDefinition> quests = QuestBoardOfferService.CollectOrderedQuests(
            _owner.GetQuestDefsTyped(),
            QuestBoardOfferService.ToOfferChannel(boardKind),
            provider_interaction_id,
            world_generation_id,
            settlement_template_id
        );
        if (quests.Count == 0)
            return entries;

        PartyState partyState = _owner.GetPartyState();
        QuestAcceptContext acceptContext = _owner._build_quest_accept_context();
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates =
            _owner.GetEnemyTemplateDefinitionsTyped();
        IReadOnlyDictionary<StringName, ItemDefinition> items = _owner._GetItemDefsTyped();
        IReadOnlyDictionary<StringName, SkillDefinition> skills = _owner.GetSkillDefinitionsTyped();

        foreach (QuestDefinition questDefinition in quests)
        {
            if (!QuestBoardOfferService.TryBuildQuestData(questDefinition, out ContractBoardQuestData questData))
                continue;
            QuestBoardEntryData entry = QuestBoardOfferService.BuildBoardEntry(
                questDefinition,
                questData,
                boardKind,
                partyState,
                _owner._quest_accept_evaluator,
                acceptContext,
                enemyTemplates,
                items,
                skills,
                _owner.GetItemDisplayName
            );
            if (entry != null)
                entries.Add(entry);
        }
        return entries;
    }

    private List<SettlementServiceWindowEntryData> _project_legacy_contract_entries(
        IReadOnlyList<QuestBoardEntryData> unifiedEntries,
        string normalizedInteractionId
    )
    {
        var entries = new List<SettlementServiceWindowEntryData>();
        IReadOnlyDictionary<StringName, QuestDefinition> questDefs = _owner.GetQuestDefsTyped();
        foreach (QuestBoardEntryData entry in unifiedEntries)
        {
            StringName questId = new(entry.QuestId);
            questDefs.TryGetValue(questId, out QuestDefinition questDef);
            entries.Add(
                new SettlementServiceWindowEntryData(
                    questId,
                    entry.DisplayName,
                    entry.ObjectiveSummary,
                    entry.DetailsText,
                    entry.StateLabel,
                    $"奖励：{entry.RewardSummary}",
                    entry.IsEnabled,
                    entry.DisabledReason,
                    new SettlementContractSelectionData(questId),
                    new SettlementContractEntryFactsData(
                        entry.StateId,
                        questDef?.ProviderKind.ToString() ?? "",
                        questDef != null
                            ? new List<string>(
                                questDef.ListingChannels.Select(channel => channel.ToString())
                            )
                            : System.Array.Empty<string>(),
                        entry.AcceptDialogueText,
                        questDef?.ProviderInteractionId ?? new StringName(normalizedInteractionId),
                        new StringName(entry.LockReasonId),
                        entry.IsRepeatable
                    )
                )
            );
        }

        if (entries.Count == 0)
        {
            string missingProviderText = string.IsNullOrEmpty(normalizedInteractionId)
                ? "当前任务板缺少 interaction_script_id，无法匹配 provider_interaction_id。"
                : $"当前没有 provider_interaction_id 绑定到 {normalizedInteractionId} 的任务定义。";
            entries.Add(
                new SettlementServiceWindowEntryData(
                    "placeholder",
                    "当前暂无可展示契约",
                    "任务定义尚未挂到这块任务板上。",
                    missingProviderText,
                    "状态：空",
                    "奖励：无",
                    false,
                    "暂无可查看任务。",
                    null,
                    new SettlementContractEntryFactsData(
                        "empty",
                        "",
                        System.Array.Empty<string>(),
                        "",
                        "",
                        "",
                        false
                    )
                )
            );
        }
        return entries;
    }

    private string _build_contract_board_state_summary(
        IReadOnlyList<SettlementServiceWindowEntryData> entries
    )
    {
        int activeCount = 0;
        int availableCount = 0;
        int claimableCount = 0;
        int repeatableCount = 0;
        int restartableFailedCount = 0;
        int failedCount = 0;
        int completedCount = 0;
        foreach (SettlementServiceWindowEntryData entry in entries)
        {
            switch (entry.ContractFacts?.StateId ?? "")
            {
                case "active":
                    activeCount += 1;
                    break;
                case "claimable":
                    claimableCount += 1;
                    break;
                case "repeatable":
                    repeatableCount += 1;
                    break;
                case "restartable_failed":
                    restartableFailedCount += 1;
                    break;
                case "failed":
                    failedCount += 1;
                    break;
                case "completed":
                    completedCount += 1;
                    break;
                case "empty":
                    break;
                default:
                    availableCount += 1;
                    break;
            }
        }
        var parts = new List<string> { $"进行中 {activeCount}", $"待接取 {availableCount}" };
        if (claimableCount > 0)
            parts.Add($"待领奖励 {claimableCount}");
        if (repeatableCount > 0)
            parts.Add($"可重复 {repeatableCount}");
        if (restartableFailedCount > 0)
            parts.Add($"失败可重试 {restartableFailedCount}");
        if (failedCount > 0)
            parts.Add($"已失败 {failedCount}");
        parts.Add($"已完成 {completedCount}");
        return string.Join("  |  ", parts);
    }

    private void _refresh_active_contract_board_context(
        string feedback_text = "",
        string preferredSelectedQuestId = ""
    )
    {
        SettlementServiceWindowData context = GetActiveContractBoardContextTyped();
        if (!context.IsValid)
            return;

        string selectedQuestId = !string.IsNullOrEmpty(preferredSelectedQuestId)
            ? preferredSelectedQuestId
            : _activeQuestBoardContext.BoardKind == QuestBoardKind.ContractBoard
                ? _activeQuestBoardContext.SelectedQuestId
                : "";
        (SettlementServiceWindowData nextLegacy, QuestBoardWindowData nextUnified) =
            _build_contract_board_contexts(
                context.SettlementId.ToString(),
                context.ActionId.ToString(),
                context.InteractionScriptId.ToString(),
                context.FacilityId.ToString(),
                context.FacilityName,
                context.NpcId.ToString(),
                context.NpcName,
                context.ServiceType,
                feedback_text ?? "",
                selectedQuestId,
                context.Confirmation
            );
        _owner.SetActiveContractBoardContext(nextLegacy);
        SetActiveQuestBoardContext(nextUnified);
    }

    private void _refresh_active_bounty_board_context(
        string feedbackText,
        string preferredSelectedQuestId = ""
    )
    {
        BountyBoardWindowData context = GetActiveBountyBoardContextTyped();
        if (context == null)
            return;

        string selectedQuestId = !string.IsNullOrEmpty(preferredSelectedQuestId)
            ? preferredSelectedQuestId
            : context.SelectedQuestId;
        SettlementServiceConfirmationData confirmation = GetActiveBountyBoardConfirmation();

        List<QuestBoardEntryData> unifiedEntries = _build_board_entries(
            QuestBoardKind.BountyBoard,
            context.ProviderInteractionId,
            _owner.GetWorldGenerationId(),
            new StringName(context.SettlementTemplateId)
        );
        string resolvedSelectedQuestId = QuestBoardOfferService.ResolveDefaultSelectedQuestId(
            unifiedEntries,
            selectedQuestId
        );

        var legacyEntries = new List<BountyBoardEntryData>(unifiedEntries.Count);
        foreach (QuestBoardEntryData entry in unifiedEntries)
        {
            legacyEntries.Add(
                new BountyBoardEntryData
                {
                    QuestId = entry.QuestId,
                    DisplayName = entry.DisplayName,
                    ObjectiveSummary = entry.ObjectiveSummary,
                    RewardLabel = $"奖励：{entry.RewardSummary}",
                    DetailsText = entry.DetailsText,
                    DangerStars = entry.DangerStars,
                    DangerSource = entry.DangerSource,
                    DangerLabel = entry.DangerLabel,
                    StateId = entry.StateId,
                    StateLabel = entry.StateLabel,
                    ActionLabel = entry.ActionLabel,
                    IsEnabled = entry.IsEnabled,
                    DisabledReason = entry.DisabledReason,
                    LockReasonId = entry.LockReasonId,
                }
            );
        }
        context.Entries = legacyEntries;
        context.FeedbackText = feedbackText ?? "";
        context.SelectedQuestId = resolvedSelectedQuestId;
        SetActiveBountyBoardContext(context);

        var nextUnified = new QuestBoardWindowData(
            QuestBoardKind.BountyBoard,
            context.SettlementId,
            context.SettlementTemplateId,
            context.ActionId,
            context.ProviderInteractionId,
            context.Title,
            context.Meta,
            context.FeedbackText,
            resolvedSelectedQuestId,
            confirmation,
            unifiedEntries
        );
        SetActiveQuestBoardContext(nextUnified);
    }

    private GDictionary _reject_contract_board_submission(string message)
    {
        _owner.SetSettlementFeedbackText(message);
        _refresh_active_contract_board_context(message);
        _owner.UpdateStatus(message);
        return _owner.CommandError(message);
    }

    private GDictionary _reject_bounty_board_submission(string message)
    {
        _owner.SetSettlementFeedbackText(message);
        _refresh_active_bounty_board_context(message);
        _owner.UpdateStatus(message);
        return _owner.CommandError(message);
    }

    private void _set_contract_board_confirmation_context(
        StringName quest_id,
        string confirmation_text
    )
    {
        SettlementServiceWindowData context = GetActiveContractBoardContextTyped();
        if (!context.IsValid)
            return;

        var confirmation = new SettlementServiceConfirmationData(
            quest_id,
            confirmation_text,
            SettlementSubmissionSource.ContractBoard
        );
        _owner.SetActiveContractBoardContext(context.WithConfirmation(confirmation));
        if (_activeQuestBoardContext.BoardKind == QuestBoardKind.ContractBoard && _activeQuestBoardContext.IsValid)
        {
            SetActiveQuestBoardContext(
                _activeQuestBoardContext.WithSelectionAndFeedback(
                    quest_id.ToString(),
                    _activeQuestBoardContext.FeedbackText,
                    confirmation,
                    _activeQuestBoardContext.Entries
                )
            );
        }
    }

    private void _clear_contract_board_confirmation_context()
    {
        SettlementServiceWindowData context = GetActiveContractBoardContextTyped();
        if (context.IsValid)
            _owner.SetActiveContractBoardContext(context.WithConfirmation(null));
        if (_activeQuestBoardContext.BoardKind == QuestBoardKind.ContractBoard && _activeQuestBoardContext.IsValid)
            SetActiveQuestBoardContext(_activeQuestBoardContext.WithConfirmation(null));
    }

    private SettlementServiceConfirmationData GetActiveBountyBoardConfirmation() =>
        _activeQuestBoardContext.BoardKind == QuestBoardKind.BountyBoard
            ? _activeQuestBoardContext.Confirmation
            : null;

    private void _set_bounty_board_confirmation_context(
        StringName quest_id,
        string confirmation_text
    )
    {
        BountyBoardWindowData bountyContext = GetActiveBountyBoardContextTyped();
        if (bountyContext != null)
        {
            bountyContext.SelectedQuestId = quest_id.ToString();
            SetActiveBountyBoardContext(bountyContext);
        }
        if (
            _activeQuestBoardContext.BoardKind != QuestBoardKind.BountyBoard
            || !_activeQuestBoardContext.IsValid
        )
        {
            return;
        }
        var confirmation = new SettlementServiceConfirmationData(
            quest_id,
            confirmation_text,
            SettlementSubmissionSource.BountyBoard
        );
        SetActiveQuestBoardContext(
            _activeQuestBoardContext.WithSelectionAndFeedback(
                quest_id.ToString(),
                _activeQuestBoardContext.FeedbackText,
                confirmation,
                _activeQuestBoardContext.Entries
            )
        );
    }

    private void _clear_bounty_board_confirmation_context()
    {
        if (
            _activeQuestBoardContext.BoardKind == QuestBoardKind.BountyBoard
            && _activeQuestBoardContext.IsValid
        )
        {
            SetActiveQuestBoardContext(_activeQuestBoardContext.WithConfirmation(null));
        }
    }

    private ContractBoardQuestData _resolve_contract_board_submission_quest_data(StringName quest_id)
    {
        if (quest_id == "")
            return null;
        IReadOnlyDictionary<StringName, QuestDefinition> questDefs = _owner.GetQuestDefsTyped();
        if (
            !questDefs.TryGetValue(quest_id, out QuestDefinition questDefinition)
            || questDefinition == null
        )
        {
            return null;
        }
        return QuestBoardOfferService.TryBuildQuestData(questDefinition, out ContractBoardQuestData questData)
            ? questData
            : null;
    }

    private static string FallbackText(string value, string fallback) =>
        string.IsNullOrEmpty(value) ? fallback : value;
}
