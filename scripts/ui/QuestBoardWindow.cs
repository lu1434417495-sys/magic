using System;
using Godot;

/// <summary>
/// 统一强类型任务板弹窗，同时承接据点契约板（ContractBoard）与悬赏板（BountyBoard）。
/// 消费 <see cref="QuestBoardWindowData"/>，通过 <see cref="ActionRequested"/> 向上发出强类型动作请求。
/// </summary>
[GlobalClass]
public partial class QuestBoardWindow : ModalWindowShell
{
    private static readonly Vector2 MinPanelSize = new(960f, 600f);
    private static readonly Vector2 MaxPanelSize = new(1260f, 780f);

    private static readonly Color ClaimableColor = new(0.96f, 0.82f, 0.42f, 1f);
    private static readonly Color ActiveColor = new(0.92f, 0.90f, 0.84f, 1f);
    private static readonly Color FailedColor = new(0.86f, 0.45f, 0.42f, 1f);
    private static readonly Color CompletedColor = new(0.62f, 0.76f, 0.64f, 1f);
    private static readonly Color AvailableColor = new(0.91f, 0.88f, 0.81f, 1f);
    private static readonly Color DisabledEntryColor = new(0.64f, 0.62f, 0.56f, 1f);
    private static readonly Color ConfirmationTextColor = new(0.96f, 0.82f, 0.42f, 1f);
    private static readonly Color AbandonNormalColor = new(0.88f, 0.58f, 0.50f, 1f);
    private static readonly Color AbandonConfirmColor = new(0.98f, 0.44f, 0.40f, 1f);

    internal event Action<SettlementQuestBoardActionRequest> ActionRequested;

    [Signal]
    public delegate void closedEventHandler();

    public PanelContainer panel;
    public Label title_label;
    public Label meta_label;
    public ItemList entry_list;
    public Label quest_title_label;
    public Label category_danger_label;
    public Label state_label;
    public Label objective_label;
    public Label reward_label;
    public ScrollContainer details_scroll;
    public Label details_label;
    public Label disabled_reason_label;
    public Label feedback_label;
    public Button confirm_button;
    public Button cancel_button;
    public Button abandon_button;
    public Button close_button;

    private QuestBoardWindowData _windowData;
    private string _selectedQuestId = "";
    private string _pendingAbandonQuestId = "";

    protected override bool AnimateEntrance => false;

    public override void _Ready()
    {
        panel = GetNodeOrNull<PanelContainer>("%Panel")
            ?? GetNodeOrNull<PanelContainer>("CenterContainer/Panel");
        title_label = GetNodeOrNull<Label>("%TitleLabel");
        meta_label = GetNodeOrNull<Label>("%MetaLabel");
        entry_list = GetNodeOrNull<ItemList>("%EntryList");
        quest_title_label = GetNodeOrNull<Label>("%QuestTitleLabel");
        category_danger_label = GetNodeOrNull<Label>("%CategoryDangerLabel");
        state_label = GetNodeOrNull<Label>("%StateLabel");
        objective_label = GetNodeOrNull<Label>("%ObjectiveLabel");
        reward_label = GetNodeOrNull<Label>("%RewardLabel");
        details_scroll = GetNodeOrNull<ScrollContainer>("%DetailsScroll");
        details_label = GetNodeOrNull<Label>("%DetailsLabel");
        disabled_reason_label = GetNodeOrNull<Label>("%DisabledReasonLabel");
        feedback_label = GetNodeOrNull<Label>("%FeedbackLabel");
        confirm_button = GetNodeOrNull<Button>("%ConfirmButton");
        cancel_button = GetNodeOrNull<Button>("%CancelButton");
        abandon_button = GetNodeOrNull<Button>("%AbandonButton");
        close_button = GetNodeOrNull<Button>("%CloseButton");

        UiListTheme.Apply(entry_list);

        Resized += _update_responsive_layout;
        if (entry_list != null)
            entry_list.ItemSelected += _on_entry_selected;
        if (confirm_button != null)
            confirm_button.Pressed += _on_confirm_pressed;
        if (cancel_button != null)
            cancel_button.Pressed += _on_cancel_pressed;
        if (abandon_button != null)
            abandon_button.Pressed += _on_abandon_pressed;
        if (close_button != null)
            close_button.Pressed += _on_close_pressed;

        HideWindow();
        base._Ready();
        _update_responsive_layout();
    }

    public override void _ExitTree()
    {
        Resized -= _update_responsive_layout;
        if (entry_list != null)
            entry_list.ItemSelected -= _on_entry_selected;
        if (confirm_button != null)
            confirm_button.Pressed -= _on_confirm_pressed;
        if (cancel_button != null)
            cancel_button.Pressed -= _on_cancel_pressed;
        if (abandon_button != null)
            abandon_button.Pressed -= _on_abandon_pressed;
        if (close_button != null)
            close_button.Pressed -= _on_close_pressed;
        base._ExitTree();
    }

    protected override void _on_modal_close_requested() => _on_cancel_pressed();

    internal void ShowBoard(QuestBoardWindowData windowData)
    {
        if (windowData == null || !windowData.IsValid)
        {
            HideWindow();
            return;
        }

        bool isSameBoardRefresh =
            Visible
            && _windowData != null
            && _windowData.BoardKind == windowData.BoardKind
            && _windowData.SettlementId == windowData.SettlementId
            && _windowData.ActionId == windowData.ActionId;

        string previousSelectedQuestId = isSameBoardRefresh ? _selectedQuestId : "";
        _windowData = windowData;
        _selectedQuestId = _resolve_target_selection(windowData, previousSelectedQuestId);
        if (_pendingAbandonQuestId != _selectedQuestId)
            _pendingAbandonQuestId = "";

        if (title_label != null)
        {
            title_label.Text = !string.IsNullOrEmpty(windowData.Title)
                ? windowData.Title
                : windowData.BoardKind == QuestBoardKind.BountyBoard
                    ? "悬赏板"
                    : "任务板";
        }
        if (meta_label != null)
            meta_label.Text = windowData.Meta ?? "";

        _update_responsive_layout();
        _rebuild_entry_list();
        _render_selected_entry();
        Visible = true;
    }

    public void HideWindow()
    {
        Visible = false;
        _windowData = null;
        _selectedQuestId = "";
        _pendingAbandonQuestId = "";

        entry_list?.Clear();
        if (title_label != null)
            title_label.Text = "";
        if (meta_label != null)
            meta_label.Text = "";
        if (quest_title_label != null)
            quest_title_label.Text = "";
        if (category_danger_label != null)
            category_danger_label.Text = "";
        if (state_label != null)
            state_label.Text = "";
        if (objective_label != null)
            objective_label.Text = "";
        if (reward_label != null)
            reward_label.Text = "";
        if (details_label != null)
            details_label.Text = "";
        if (details_scroll != null)
            details_scroll.ScrollVertical = 0;
        if (disabled_reason_label != null)
        {
            disabled_reason_label.Text = "";
            disabled_reason_label.Visible = false;
        }
        if (feedback_label != null)
        {
            feedback_label.Text = "";
            feedback_label.Visible = false;
        }
        if (abandon_button != null)
        {
            abandon_button.Text = "放弃任务";
            abandon_button.Visible = false;
        }
        if (cancel_button != null)
            cancel_button.Text = "返回";
        if (confirm_button != null)
        {
            confirm_button.Text = "接取委托";
            confirm_button.Disabled = true;
            confirm_button.TooltipText = "";
        }
    }

    private void _update_responsive_layout()
    {
        if (panel == null)
            return;
        Vector2 viewportSize = Size.X > 0f && Size.Y > 0f ? Size : GetViewportRect().Size;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            return;
        panel.CustomMinimumSize = ItemUiStyleFactory.ComputeResponsivePanelSize(
            viewportSize,
            MinPanelSize,
            MaxPanelSize,
            viewportRatio: 0.84f
        );
    }

    private static string _resolve_target_selection(
        QuestBoardWindowData windowData,
        string previousSelectedQuestId
    )
    {
        if (windowData == null || windowData.Entries.Count == 0)
            return "";

        string confirmQuestId =
            windowData.Confirmation != null
            && !SettlementActionRequest.IsEmpty(windowData.Confirmation.QuestId)
                ? windowData.Confirmation.QuestId.ToString()
                : "";
        if (!string.IsNullOrEmpty(confirmQuestId) && _has_entry(windowData, confirmQuestId))
            return confirmQuestId;

        if (
            !string.IsNullOrEmpty(previousSelectedQuestId)
            && _has_entry(windowData, previousSelectedQuestId)
        )
            return previousSelectedQuestId;

        if (
            !string.IsNullOrEmpty(windowData.SelectedQuestId)
            && _has_entry(windowData, windowData.SelectedQuestId)
        )
            return windowData.SelectedQuestId;

        return windowData.Entries[0].QuestId;
    }

    private static bool _has_entry(QuestBoardWindowData windowData, string questId)
    {
        foreach (QuestBoardEntryData entry in windowData.Entries)
        {
            if (entry.QuestId == questId)
                return true;
        }
        return false;
    }

    private void _rebuild_entry_list()
    {
        if (entry_list == null || _windowData == null)
            return;

        entry_list.Clear();
        int selectedIndex = -1;
        for (int index = 0; index < _windowData.Entries.Count; index++)
        {
            QuestBoardEntryData entry = _windowData.Entries[index];
            entry_list.AddItem(_format_list_entry_text(entry));
            entry_list.SetItemCustomFgColor(index, _resolve_entry_color(entry));
            if (entry.QuestId == _selectedQuestId)
                selectedIndex = index;
        }

        if (selectedIndex < 0 && _windowData.Entries.Count > 0)
        {
            selectedIndex = 0;
            _selectedQuestId = _windowData.Entries[0].QuestId;
        }
        if (selectedIndex >= 0)
            entry_list.Select(selectedIndex);
    }

    private static string _format_list_entry_text(QuestBoardEntryData entry)
    {
        if (entry.DangerStars > 0)
            return $"{entry.DisplayName}  [{new string('★', entry.DangerStars)}]  {entry.StateLabel}";
        string category = string.IsNullOrEmpty(entry.CategoryLabel) ? "委托" : entry.CategoryLabel;
        return $"{entry.DisplayName}  [{category}]  {entry.StateLabel}";
    }

    private static Color _resolve_entry_color(QuestBoardEntryData entry) =>
        entry.StateId switch
        {
            "claimable" => ClaimableColor,
            "active" => ActiveColor,
            "failed" => FailedColor,
            "completed" => CompletedColor,
            _ => entry.IsEnabled ? AvailableColor : DisabledEntryColor,
        };

    private QuestBoardEntryData _resolve_selected_entry()
    {
        if (_windowData == null || _windowData.Entries.Count == 0)
            return null;
        foreach (QuestBoardEntryData entry in _windowData.Entries)
        {
            if (entry.QuestId == _selectedQuestId)
                return entry;
        }
        return _windowData.Entries[0];
    }

    private bool _has_active_confirmation() =>
        _windowData?.Confirmation != null
        && !SettlementActionRequest.IsEmpty(_windowData.Confirmation.QuestId);

    private bool _is_confirming_selected_entry() =>
        _has_active_confirmation()
        && _windowData.Confirmation.QuestId.ToString() == _selectedQuestId;

    private void _render_selected_entry()
    {
        QuestBoardEntryData entry = _resolve_selected_entry();
        bool hasEntry = entry != null;
        bool confirming = hasEntry && _is_confirming_selected_entry();
        if (!hasEntry || entry.StateId != "active" || !entry.CanAbandon || confirming)
            _pendingAbandonQuestId = "";

        bool isBountyBoard = _windowData?.BoardKind == QuestBoardKind.BountyBoard;

        if (quest_title_label != null)
        {
            quest_title_label.Text = hasEntry
                ? entry.DisplayName
                : isBountyBoard
                    ? "暂无可查看的悬赏"
                    : "暂无可查看的委托";
        }

        if (category_danger_label != null)
            category_danger_label.Text = hasEntry ? _build_category_danger_text(entry, isBountyBoard) : "";

        if (state_label != null)
        {
            state_label.Text = hasEntry
                ? entry.StateLabel
                : isBountyBoard
                    ? "状态：暂无悬赏"
                    : "状态：暂无委托";
            state_label.AddThemeColorOverride(
                "font_color",
                hasEntry ? _resolve_entry_color(entry) : DisabledEntryColor
            );
        }

        if (objective_label != null)
        {
            objective_label.Text = hasEntry
                ? (string.IsNullOrEmpty(entry.ObjectiveSummary) ? "暂无目标说明。" : entry.ObjectiveSummary)
                : isBountyBoard
                    ? "当前据点暂无可查看的悬赏。"
                    : "当前据点暂无可查看的委托。";
        }

        if (reward_label != null)
        {
            reward_label.Text = hasEntry && !string.IsNullOrEmpty(entry.RewardSummary)
                ? entry.RewardSummary
                : "无";
        }

        if (details_label != null)
        {
            if (confirming)
            {
                details_label.Text = _windowData.Confirmation.Text ?? "";
                details_label.AddThemeColorOverride("font_color", ConfirmationTextColor);
            }
            else
            {
                details_label.Text = hasEntry ? _build_narrative_text(entry) : "";
                details_label.AddThemeColorOverride("font_color", AvailableColor);
            }
        }
        if (details_scroll != null)
            details_scroll.ScrollVertical = 0;

        if (disabled_reason_label != null)
        {
            bool showDisabledReason =
                hasEntry
                && !confirming
                && !entry.IsEnabled
                && !string.IsNullOrEmpty(entry.DisabledReason);
            disabled_reason_label.Visible = showDisabledReason;
            disabled_reason_label.Text = showDisabledReason ? entry.DisabledReason : "";
        }

        if (feedback_label != null)
        {
            string feedback = _windowData?.FeedbackText ?? "";
            feedback_label.Visible = !string.IsNullOrEmpty(feedback);
            feedback_label.Text = feedback;
        }

        _refresh_footer_buttons(entry, confirming, isBountyBoard);
    }

    private void _refresh_footer_buttons(
        QuestBoardEntryData entry,
        bool confirming,
        bool isBountyBoard
    )
    {
        bool hasEntry = entry != null;

        if (abandon_button != null)
        {
            bool canShowAbandon =
                hasEntry && !confirming && entry.StateId == "active" && entry.CanAbandon;
            abandon_button.Visible = canShowAbandon;
            if (canShowAbandon)
            {
                bool isPendingConfirm = _pendingAbandonQuestId == entry.QuestId;
                abandon_button.Text = isPendingConfirm ? "确认放弃" : "放弃任务";
                abandon_button.AddThemeColorOverride(
                    "font_color",
                    isPendingConfirm ? AbandonConfirmColor : AbandonNormalColor
                );
            }
            else
            {
                abandon_button.Text = "放弃任务";
            }
        }

        if (cancel_button != null)
            cancel_button.Text = confirming ? "再想想" : "返回";

        if (confirm_button != null)
        {
            if (confirming)
            {
                confirm_button.Text = "确认";
                confirm_button.Disabled = false;
                confirm_button.TooltipText = "";
            }
            else
            {
                confirm_button.Text =
                    hasEntry && !string.IsNullOrEmpty(entry.ActionLabel)
                        ? entry.ActionLabel
                        : isBountyBoard
                            ? "接取悬赏"
                            : "接取委托";
                confirm_button.Disabled = !hasEntry || !entry.IsEnabled;
                confirm_button.TooltipText =
                    hasEntry && !entry.IsEnabled ? entry.DisabledReason : "";
            }
        }
    }

    private static string _build_category_danger_text(
        QuestBoardEntryData entry,
        bool isBountyBoard
    )
    {
        string category = string.IsNullOrEmpty(entry.CategoryLabel) ? "委托" : entry.CategoryLabel;
        string text = category;
        if (entry.DangerStars > 0)
        {
            string dangerText = !string.IsNullOrEmpty(entry.DangerLabel)
                ? entry.DangerLabel
                : $"危险度：{new string('★', entry.DangerStars)}";
            text = $"{text}  ·  {dangerText}";
        }
        else if (isBountyBoard && !string.IsNullOrEmpty(entry.DangerLabel))
        {
            text = $"{text}  ·  {entry.DangerLabel}";
        }
        if (entry.IsRepeatable)
            text = $"{text}  ·  可重复";
        return text;
    }

    private static string _build_narrative_text(QuestBoardEntryData entry)
    {
        if (entry == null)
            return "";
        string description = (entry.Description ?? "").Trim();
        string acceptDialogue = (entry.AcceptDialogueText ?? "").Trim();
        if (
            !string.IsNullOrEmpty(description)
            && !string.IsNullOrEmpty(acceptDialogue)
            && !string.Equals(description, acceptDialogue, StringComparison.Ordinal)
        )
        {
            return $"{description}\n\n「{acceptDialogue}」";
        }
        if (!string.IsNullOrEmpty(description))
            return description;
        return acceptDialogue;
    }

    private SettlementActionRequest _build_action_request() =>
        new(
            new StringName(_windowData.SettlementId),
            new StringName(_windowData.ActionId),
            new StringName(_windowData.ActionId),
            new StringName(""),
            0,
            QuestBoardKinds.ToSubmissionSource(_windowData.BoardKind)
        );

    private void _on_entry_selected(long index)
    {
        if (_windowData == null || index < 0 || index >= _windowData.Entries.Count)
            return;
        string nextQuestId = _windowData.Entries[(int)index].QuestId;
        if (nextQuestId != _selectedQuestId)
            _pendingAbandonQuestId = "";
        _selectedQuestId = nextQuestId;
        _render_selected_entry();
    }

    private void _on_confirm_pressed()
    {
        if (_windowData == null || confirm_button == null || confirm_button.Disabled)
            return;

        if (_is_confirming_selected_entry())
        {
            _pendingAbandonQuestId = "";
            ActionRequested?.Invoke(
                new SettlementQuestBoardActionRequest(
                    _build_action_request(),
                    _windowData.BoardKind,
                    QuestBoardActionKind.PrimaryAction,
                    _windowData.Confirmation.QuestId,
                    ConfirmAccept: true
                )
            );
            return;
        }

        QuestBoardEntryData entry = _resolve_selected_entry();
        if (entry == null || !entry.IsEnabled)
            return;

        _pendingAbandonQuestId = "";
        ActionRequested?.Invoke(
            new SettlementQuestBoardActionRequest(
                _build_action_request(),
                _windowData.BoardKind,
                QuestBoardActionKind.PrimaryAction,
                new StringName(entry.QuestId),
                ConfirmAccept: false
            )
        );
    }

    private void _on_abandon_pressed()
    {
        if (_windowData == null || _is_confirming_selected_entry())
            return;
        QuestBoardEntryData entry = _resolve_selected_entry();
        if (entry == null || entry.StateId != "active" || !entry.CanAbandon)
            return;

        if (_pendingAbandonQuestId != entry.QuestId)
        {
            _pendingAbandonQuestId = entry.QuestId;
            _refresh_footer_buttons(
                entry,
                confirming: false,
                isBountyBoard: _windowData.BoardKind == QuestBoardKind.BountyBoard
            );
            return;
        }

        _pendingAbandonQuestId = "";
        _refresh_footer_buttons(
            entry,
            confirming: false,
            isBountyBoard: _windowData.BoardKind == QuestBoardKind.BountyBoard
        );
        ActionRequested?.Invoke(
            new SettlementQuestBoardActionRequest(
                _build_action_request(),
                _windowData.BoardKind,
                QuestBoardActionKind.Abandon,
                new StringName(entry.QuestId),
                ConfirmAccept: false
            )
        );
    }

    private void _on_cancel_pressed()
    {
        if (!Visible)
            return;

        if (_is_confirming_selected_entry())
        {
            ActionRequested?.Invoke(
                new SettlementQuestBoardActionRequest(
                    _build_action_request(),
                    _windowData.BoardKind,
                    QuestBoardActionKind.CancelConfirmation,
                    _windowData.Confirmation.QuestId,
                    ConfirmAccept: false
                )
            );
            return;
        }

        _close_board();
    }

    private void _on_close_pressed()
    {
        if (!Visible)
            return;
        _close_board();
    }

    private void _close_board()
    {
        HideWindow();
        EmitSignal(SignalName.closed);
    }
}
