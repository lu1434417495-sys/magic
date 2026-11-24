using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

[GlobalClass]
public partial class QuestJournalWindow : ModalWindowShell
{
    private static readonly Color ClaimableColor = new(0.96f, 0.82f, 0.42f);
    private static readonly Color ActiveColor = new(0.92f, 0.90f, 0.84f);
    private static readonly Color FailedColor = new(0.86f, 0.45f, 0.42f);
    private static readonly Color CompletedColor = new(0.62f, 0.76f, 0.64f);
    private static readonly Color AbandonConfirmColor = new(0.94f, 0.44f, 0.40f);

    [Signal] public delegate void closedEventHandler();

    internal event Action<StringName> TrackRequested;
    internal event Action<Vector2I, string> LocateRequested;
    internal event Action<StringName> AbandonRequested;

    public ItemList quest_list;
    public TabBar filters;
    public Label title_label;
    public Label description_label;
    public Label objectives_label;
    public Label rewards_label;
    public Label next_step_label;

    private Label _state;
    private Label _categoryBadge;
    private Label _provider;
    private Label _failureReason;
    private Label _count;
    private ScrollContainer _detailScroll;
    private VBoxContainer _details;
    private HBoxContainer _detailActions;
    private Label _empty;
    private Button _closeButton;
    private Button _trackButton;
    private Button _locateButton;
    private Button _abandonButton;

    private QuestJournalWindowData _data = QuestJournalWindowData.Empty;
    private QuestJournalEntryData[] _visibleEntries = Array.Empty<QuestJournalEntryData>();
    private StringName _selectedId = "";
    private StringName _confirmingAbandonQuestId = "";
    private bool _suppressTabChanged;

    protected override bool DismissOnShade => false;

    public override void _Ready()
    {
        quest_list = GetNode<ItemList>("%QuestList");
        UiListTheme.Apply(quest_list);
        filters = GetNode<TabBar>("%Filters");
        title_label = GetNode<Label>("%QuestTitle");
        description_label = GetNode<Label>("%DescriptionLabel");
        objectives_label = GetNode<Label>("%ObjectivesLabel");
        rewards_label = GetNode<Label>("%RewardsLabel");
        next_step_label = GetNode<Label>("%NextStepLabel");
        _state = GetNode<Label>("%StateLabel");
        _categoryBadge = GetNode<Label>("%CategoryBadgeLabel");
        _provider = GetNode<Label>("%ProviderLabel");
        _failureReason = GetNodeOrNull<Label>("%FailureReasonLabel");
        _count = GetNode<Label>("%CountLabel");
        _detailScroll = GetNode<ScrollContainer>("%DetailScroll");
        _details = GetNode<VBoxContainer>("%Details");
        _detailActions = GetNode<HBoxContainer>("%DetailActions");
        _empty = GetNode<Label>("%EmptyLabel");
        _closeButton = GetNode<Button>("%CloseButton");
        _trackButton = GetNode<Button>("%TrackButton");
        _locateButton = GetNode<Button>("%LocateButton");
        _abandonButton = GetNode<Button>("%AbandonButton");

        foreach (string label in new[] { "全部", "进行中", "已完成", "已失败" })
            filters.AddTab(label);

        filters.TabChanged += OnFilterTabChanged;
        quest_list.ItemSelected += OnQuestItemSelected;
        _closeButton.Pressed += RequestClose;
        _trackButton.Pressed += OnTrackPressed;
        _locateButton.Pressed += OnLocatePressed;
        _abandonButton.Pressed += OnAbandonPressed;

        HideWindow();
        base._Ready();
    }

    public override void _ExitTree()
    {
        if (filters != null)
            filters.TabChanged -= OnFilterTabChanged;
        if (quest_list != null)
            quest_list.ItemSelected -= OnQuestItemSelected;
        if (_closeButton != null)
            _closeButton.Pressed -= RequestClose;
        if (_trackButton != null)
            _trackButton.Pressed -= OnTrackPressed;
        if (_locateButton != null)
            _locateButton.Pressed -= OnLocatePressed;
        if (_abandonButton != null)
            _abandonButton.Pressed -= OnAbandonPressed;

        TrackRequested = null;
        LocateRequested = null;
        AbandonRequested = null;

        base._ExitTree();
    }

    protected override void _on_modal_close_requested() => RequestClose();

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Visible && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.J })
        {
            GetViewport().SetInputAsHandled();
            RequestClose();
            return;
        }
        base._UnhandledInput(@event);
    }

    internal void ShowWindow(QuestJournalWindowData data)
    {
        bool opening = !Visible;
        _data = data ?? QuestJournalWindowData.Empty;
        if (opening)
        {
            _selectedId = "";
            _confirmingAbandonQuestId = "";
            _suppressTabChanged = true;
            filters.CurrentTab = 0;
            _suppressTabChanged = false;
        }
        RefreshList();
        Visible = true;
        if (opening)
            quest_list.GrabFocus();
    }

    public void HideWindow()
    {
        Visible = false;
        _data = QuestJournalWindowData.Empty;
        _visibleEntries = Array.Empty<QuestJournalEntryData>();
        _selectedId = "";
        _confirmingAbandonQuestId = "";
        quest_list?.Clear();
        if (_detailActions != null)
            _detailActions.Visible = false;
    }

    private void OnFilterTabChanged(long _)
    {
        if (_suppressTabChanged)
            return;
        _confirmingAbandonQuestId = "";
        RefreshList();
    }

    private void OnQuestItemSelected(long index) => SelectEntry((int)index);

    private void RefreshList()
    {
        int totalCount = _data.Entries.Count;
        int activeCount = 0;
        int completedCount = 0;
        int failedCount = 0;
        foreach (QuestJournalEntryData entry in _data.Entries)
        {
            switch (entry.Stage)
            {
                case QuestJournalStage.Active:
                case QuestJournalStage.Claimable:
                    activeCount++;
                    break;
                case QuestJournalStage.Completed:
                    completedCount++;
                    break;
                case QuestJournalStage.Failed:
                    failedCount++;
                    break;
            }
        }

        if (filters.TabCount >= 4)
        {
            filters.SetTabTitle(0, $"全部 ({totalCount})");
            filters.SetTabTitle(1, $"进行中 ({activeCount})");
            filters.SetTabTitle(2, $"已完成 ({completedCount})");
            filters.SetTabTitle(3, $"已失败 ({failedCount})");
        }

        _visibleEntries = _data.Entries.Where(entry => filters.CurrentTab switch
        {
            1 => entry.Stage is QuestJournalStage.Active or QuestJournalStage.Claimable,
            2 => entry.Stage == QuestJournalStage.Completed,
            3 => entry.Stage == QuestJournalStage.Failed,
            _ => true,
        }).ToArray();

        quest_list.Clear();
        foreach (QuestJournalEntryData entry in _visibleEntries)
        {
            string trackedPrefix = entry.IsTracked ? "★ " : "";
            string categoryLabel = string.IsNullOrWhiteSpace(entry.CategoryLabel)
                ? "委托"
                : entry.CategoryLabel;
            int itemIndex = quest_list.AddItem(
                $"{trackedPrefix}[{categoryLabel}] {entry.Title}　·　{entry.StateLabel}"
            );
            quest_list.SetItemCustomFgColor(itemIndex, ResolveStageColor(entry.Stage));
        }

        _count.Text = $"当前 {_visibleEntries.Length} / 共 {totalCount} 份旅途记录";
        bool hasVisible = _visibleEntries.Length > 0;
        _detailScroll.Visible = hasVisible;
        _details.Visible = hasVisible;
        _empty.Visible = !hasVisible;
        _empty.Text = totalCount == 0
            ? "旅途尚未留下委托。\n与据点中的人物交谈，接下你的第一份任务。"
            : "这里还没有任务记录。";

        if (!hasVisible)
        {
            _confirmingAbandonQuestId = "";
            _detailActions.Visible = false;
            return;
        }

        int index = ResolveSelectedIndex();
        quest_list.Select(index);
        SelectEntry(index);
    }

    private int ResolveSelectedIndex()
    {
        if (_selectedId != null && !_selectedId.IsEmpty)
        {
            int existingIndex = Array.FindIndex(_visibleEntries, entry => entry.QuestId == _selectedId);
            if (existingIndex >= 0)
                return existingIndex;
        }

        int trackedIndex = Array.FindIndex(_visibleEntries, entry => entry.IsTracked);
        if (trackedIndex >= 0)
            return trackedIndex;

        int claimableIndex = Array.FindIndex(
            _visibleEntries,
            entry => entry.Stage == QuestJournalStage.Claimable
        );
        if (claimableIndex >= 0)
            return claimableIndex;

        int activeIndex = Array.FindIndex(
            _visibleEntries,
            entry => entry.Stage == QuestJournalStage.Active
        );
        return activeIndex >= 0 ? activeIndex : 0;
    }

    private void SelectEntry(int index)
    {
        if (index < 0 || index >= _visibleEntries.Length)
            return;

        QuestJournalEntryData entry = _visibleEntries[index];
        if (_confirmingAbandonQuestId != entry.QuestId)
            _confirmingAbandonQuestId = "";
        _selectedId = entry.QuestId;

        title_label.Text = entry.Title;
        _state.Text = entry.StateLabel;
        _state.AddThemeColorOverride("font_color", ResolveStageColor(entry.Stage));

        var metaParts = new List<string>(3);
        string categoryLabel = string.IsNullOrWhiteSpace(entry.CategoryLabel)
            ? "委托"
            : entry.CategoryLabel;
        metaParts.Add($"[{categoryLabel}]");
        if (entry.IsRepeatable)
            metaParts.Add("可重复");
        if (!string.IsNullOrWhiteSpace(entry.DangerLabel))
            metaParts.Add(entry.DangerLabel);
        _categoryBadge.Text = string.Join("　·　", metaParts);

        _provider.Text = $"委托来源　{entry.Provider}";
        description_label.Text = entry.Description;

        if (_failureReason != null)
        {
            bool hasFailureReason = !string.IsNullOrWhiteSpace(entry.FailureReason);
            _failureReason.Visible = hasFailureReason;
            _failureReason.Text = hasFailureReason ? $"失败原因：{entry.FailureReason}" : "";
        }

        objectives_label.Text = string.Join("\n\n", entry.Objectives.Select(o =>
        {
            string warehouseHint = o.WarehouseOwnedCount >= 0
                ? $"（仓库持有 {o.WarehouseOwnedCount}）"
                : "";
            return $"{(o.Current >= o.Target ? "✓" : "○")}  {o.Text}　{o.Current} / {o.Target}{warehouseHint}";
        }));
        rewards_label.Text = entry.Rewards.Count > 0 ? string.Join("\n", entry.Rewards) : "无";

        if (
            entry.HasTargetCoord
            && !string.IsNullOrWhiteSpace(entry.TargetCoordLabel)
            && !entry.NextStep.Contains($"({entry.TargetCoord.X}, {entry.TargetCoord.Y})", StringComparison.Ordinal)
        )
        {
            next_step_label.Text =
                $"{entry.NextStep}\n目标位置：{entry.TargetCoordLabel} ({entry.TargetCoord.X}, {entry.TargetCoord.Y})";
        }
        else
        {
            next_step_label.Text = entry.NextStep;
        }

        UpdateActionButtons(entry);
        _detailScroll.ScrollVertical = 0;
    }

    private void UpdateActionButtons(QuestJournalEntryData entry)
    {
        bool canTrack = entry.Stage is QuestJournalStage.Active or QuestJournalStage.Claimable;
        _trackButton.Visible = canTrack;
        _trackButton.Text = entry.IsTracked ? "取消追踪" : "追踪此任务";

        _locateButton.Visible = entry.HasTargetCoord;
        _locateButton.Text = "在地图定位";

        bool canAbandon = entry.Stage == QuestJournalStage.Active && entry.CanAbandon;
        _abandonButton.Visible = canAbandon;
        bool confirmingAbandon = canAbandon && _confirmingAbandonQuestId == entry.QuestId;
        _abandonButton.Text = confirmingAbandon ? "确认放弃" : "放弃任务";
        if (confirmingAbandon)
            _abandonButton.AddThemeColorOverride("font_color", AbandonConfirmColor);
        else
            _abandonButton.RemoveThemeColorOverride("font_color");

        _detailActions.Visible = canTrack || entry.HasTargetCoord || canAbandon;
    }

    private QuestJournalEntryData GetSelectedEntry()
    {
        if (_selectedId == null || _selectedId.IsEmpty || _visibleEntries.Length == 0)
            return null;
        for (int index = 0; index < _visibleEntries.Length; index++)
        {
            if (_visibleEntries[index].QuestId == _selectedId)
                return _visibleEntries[index];
        }
        return null;
    }

    private void OnTrackPressed()
    {
        QuestJournalEntryData entry = GetSelectedEntry();
        if (entry == null || entry.Stage is not (QuestJournalStage.Active or QuestJournalStage.Claimable))
            return;
        TrackRequested?.Invoke(entry.QuestId);
    }

    private void OnLocatePressed()
    {
        QuestJournalEntryData entry = GetSelectedEntry();
        if (entry == null || !entry.HasTargetCoord)
            return;
        LocateRequested?.Invoke(entry.TargetCoord, entry.TargetCoordLabel ?? "");
    }

    private void OnAbandonPressed()
    {
        QuestJournalEntryData entry = GetSelectedEntry();
        if (entry == null || entry.Stage != QuestJournalStage.Active || !entry.CanAbandon)
            return;
        if (_confirmingAbandonQuestId != entry.QuestId)
        {
            _confirmingAbandonQuestId = entry.QuestId;
            UpdateActionButtons(entry);
            return;
        }
        _confirmingAbandonQuestId = "";
        UpdateActionButtons(entry);
        AbandonRequested?.Invoke(entry.QuestId);
    }

    private static Color ResolveStageColor(QuestJournalStage stage) => stage switch
    {
        QuestJournalStage.Claimable => ClaimableColor,
        QuestJournalStage.Active => ActiveColor,
        QuestJournalStage.Failed => FailedColor,
        QuestJournalStage.Completed => CompletedColor,
        _ => ActiveColor,
    };

    private void RequestClose() => EmitSignal(SignalName.closed);
}
