using System;
using System.Collections.Generic;
using Godot;

internal enum QuestBoardKind
{
    ContractBoard = 0,
    BountyBoard = 1,
}

internal static class QuestBoardKinds
{
    internal static string ToPayloadValue(QuestBoardKind kind) =>
        kind switch
        {
            QuestBoardKind.BountyBoard => "bounty_board",
            _ => "contract_board",
        };

    internal static SettlementPanelKind ToPanelKind(QuestBoardKind kind) =>
        kind switch
        {
            QuestBoardKind.BountyBoard => SettlementPanelKind.BountyBoard,
            _ => SettlementPanelKind.ContractBoard,
        };

    internal static SettlementSubmissionSource ToSubmissionSource(QuestBoardKind kind) =>
        kind switch
        {
            QuestBoardKind.BountyBoard => SettlementSubmissionSource.BountyBoard,
            _ => SettlementSubmissionSource.ContractBoard,
        };
}

/// <summary>
/// 统一任务板（契约板 / 悬赏板）中的单个任务条目 DTO。
/// 内部为不可变 plain C# DTO；由 QuestBoardOfferService 统一构建。
/// </summary>
internal sealed class QuestBoardEntryData
{
    internal QuestBoardEntryData(
        string questId,
        string displayName,
        string categoryLabel,
        string description,
        string objectiveSummary,
        string rewardSummary,
        string detailsText,
        string acceptDialogueText,
        bool isRepeatable,
        int dangerStars,
        string dangerLabel,
        string dangerSource,
        string stateId,
        string stateLabel,
        string actionLabel,
        bool isEnabled,
        string disabledReason,
        string lockReasonId,
        bool canAbandon,
        string acceptConfirmationText
    )
    {
        QuestId = questId ?? "";
        DisplayName = displayName ?? "";
        CategoryLabel = categoryLabel ?? "";
        Description = description ?? "";
        ObjectiveSummary = objectiveSummary ?? "";
        RewardSummary = rewardSummary ?? "";
        DetailsText = detailsText ?? "";
        AcceptDialogueText = acceptDialogueText ?? "";
        IsRepeatable = isRepeatable;
        DangerStars = dangerStars;
        DangerLabel = dangerLabel ?? "";
        DangerSource = dangerSource ?? "";
        StateId = stateId ?? "";
        StateLabel = stateLabel ?? "";
        ActionLabel = actionLabel ?? "";
        IsEnabled = isEnabled;
        DisabledReason = disabledReason ?? "";
        LockReasonId = lockReasonId ?? "";
        CanAbandon = canAbandon;
        AcceptConfirmationText = acceptConfirmationText ?? "";
    }

    public string QuestId { get; }
    public string DisplayName { get; }
    public string CategoryLabel { get; }
    public string Description { get; }
    public string ObjectiveSummary { get; }
    public string RewardSummary { get; }
    public string DetailsText { get; }
    public string AcceptDialogueText { get; }
    public bool IsRepeatable { get; }
    public int DangerStars { get; }
    public string DangerLabel { get; }
    public string DangerSource { get; }
    public string StateId { get; }
    public string StateLabel { get; }
    public string ActionLabel { get; }
    public bool IsEnabled { get; }
    public string DisabledReason { get; }
    public string LockReasonId { get; }
    public bool CanAbandon { get; }
    public string AcceptConfirmationText { get; }

    internal IReadOnlyDictionary<string, object> BuildSnapshotPlain()
    {
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["quest_id"] = QuestId,
            ["display_name"] = DisplayName,
            ["category_label"] = CategoryLabel,
            ["description"] = Description,
            ["objective_summary"] = ObjectiveSummary,
            ["reward_summary"] = RewardSummary,
            ["details_text"] = DetailsText,
            ["accept_dialogue_text"] = AcceptDialogueText,
            ["is_repeatable"] = IsRepeatable,
            ["danger_stars"] = DangerStars,
            ["danger_label"] = DangerLabel,
            ["danger_source"] = DangerSource,
            ["state_id"] = StateId,
            ["state_label"] = StateLabel,
            ["action_label"] = ActionLabel,
            ["is_enabled"] = IsEnabled,
            ["disabled_reason"] = DisabledReason,
            ["lock_reason_id"] = LockReasonId,
            ["can_abandon"] = CanAbandon,
            ["accept_confirmation_text"] = AcceptConfirmationText,
        };
    }
}

/// <summary>
/// 统一任务板窗口（契约板与悬赏板）的完整不可变运行时投影。
/// 取代契约板（ShopWindow 复用）与悬赏板（BountyBoardWindowData）两套割裂投影，
/// 在 M2 中与旧 DTO 并行维护，供 M3 统一 QuestBoardWindow 零破坏切换。
/// </summary>
internal sealed class QuestBoardWindowData
{
    internal static QuestBoardWindowData Empty { get; } =
        new(
            QuestBoardKind.ContractBoard,
            "",
            "",
            "",
            "",
            "",
            "",
            "",
            "",
            null,
            Array.Empty<QuestBoardEntryData>()
        );

    internal QuestBoardWindowData(
        QuestBoardKind boardKind,
        string settlementId,
        string settlementTemplateId,
        string actionId,
        string providerInteractionId,
        string title,
        string meta,
        string feedbackText,
        string selectedQuestId,
        SettlementServiceConfirmationData confirmation,
        IEnumerable<QuestBoardEntryData> entries
    )
    {
        BoardKind = boardKind;
        SettlementId = settlementId ?? "";
        SettlementTemplateId = settlementTemplateId ?? "";
        ActionId = actionId ?? "";
        ProviderInteractionId = providerInteractionId ?? "";
        Title = title ?? "";
        Meta = meta ?? "";
        FeedbackText = feedbackText ?? "";
        SelectedQuestId = selectedQuestId ?? "";
        Confirmation = confirmation;
        Entries = CopyEntries(entries);
    }

    public QuestBoardKind BoardKind { get; }
    public string SettlementId { get; }
    public string SettlementTemplateId { get; }
    public string ActionId { get; }
    public string ProviderInteractionId { get; }
    public string Title { get; }
    public string Meta { get; }
    public string FeedbackText { get; }
    public string SelectedQuestId { get; }
    public SettlementServiceConfirmationData Confirmation { get; }
    public IReadOnlyList<QuestBoardEntryData> Entries { get; }

    internal bool IsValid =>
        !string.IsNullOrEmpty(SettlementId)
        && !string.IsNullOrEmpty(ActionId)
        && !string.IsNullOrEmpty(Title);

    internal bool IsEmpty => !IsValid && Entries.Count == 0;

    internal QuestBoardWindowData WithConfirmation(
        SettlementServiceConfirmationData confirmation
    ) =>
        new(
            BoardKind,
            SettlementId,
            SettlementTemplateId,
            ActionId,
            ProviderInteractionId,
            Title,
            Meta,
            FeedbackText,
            SelectedQuestId,
            confirmation,
            Entries
        );

    internal QuestBoardWindowData WithSelectionAndFeedback(
        string selectedQuestId,
        string feedbackText,
        SettlementServiceConfirmationData confirmation,
        IEnumerable<QuestBoardEntryData> entries
    ) =>
        new(
            BoardKind,
            SettlementId,
            SettlementTemplateId,
            ActionId,
            ProviderInteractionId,
            Title,
            Meta,
            feedbackText,
            selectedQuestId,
            confirmation,
            entries
        );

    internal IReadOnlyDictionary<string, object> BuildSnapshotPlain()
    {
        if (IsEmpty)
            return new Dictionary<string, object>(StringComparer.Ordinal);

        var entries = new List<object>(Entries.Count);
        foreach (QuestBoardEntryData entry in Entries)
            entries.Add(entry.BuildSnapshotPlain());

        var snapshot = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["board_kind"] = QuestBoardKinds.ToPayloadValue(BoardKind),
            ["panel_kind"] = SettlementPanelKinds.ToPayloadValue(
                QuestBoardKinds.ToPanelKind(BoardKind)
            ),
            ["settlement_id"] = SettlementId,
            ["settlement_template_id"] = SettlementTemplateId,
            ["action_id"] = ActionId,
            ["provider_interaction_id"] = ProviderInteractionId,
            ["title"] = Title,
            ["meta"] = Meta,
            ["feedback_text"] = FeedbackText,
            ["selected_quest_id"] = SelectedQuestId,
            ["entries"] = entries,
        };
        if (Confirmation != null)
        {
            snapshot["pending_confirmation_quest_id"] = Confirmation.QuestId?.ToString() ?? "";
            snapshot["pending_confirmation_text"] = Confirmation.Text ?? "";
            snapshot["pending_confirmation_source"] = SettlementSubmissionSources.ToPayloadValue(
                Confirmation.Source
            );
        }
        return snapshot;
    }

    private static IReadOnlyList<QuestBoardEntryData> CopyEntries(
        IEnumerable<QuestBoardEntryData> entries
    )
    {
        var list = new List<QuestBoardEntryData>();
        if (entries != null)
        {
            foreach (QuestBoardEntryData entry in entries)
            {
                if (entry != null)
                    list.Add(entry);
            }
        }
        return list.AsReadOnly();
    }
}
