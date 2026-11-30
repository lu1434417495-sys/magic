using System;
using System.Collections.Generic;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

// 战后战利品结算窗口（BG3 风格双栏方格网格 + 悬停提示卡 + 底部操作栏）：
// 左栏展示本场战利品（含阵亡队员遗物，双击或点击按钮切换拿取/放弃），
// 右栏展示共享仓库（含空容量槽位，双击或点击按钮标记丢弃腾位），
// 顶部容量预览条与确认按钮状态只由 runtime 预览判定；窗口只保存本次勾选状态。
// 必须确认后才能关闭，遮罩与 Esc 不会关闭窗口。
[GlobalClass]
public partial class BattleLootSettlementWindow : ModalWindowShell
{
    private const int DefaultPaneColumns = 5;
    private const int MinPaneColumns = 3;
    private const int GridCellSeparation = 10;
    private const int MaxWarehouseRenderedSlots = 120;
    private static readonly Vector2 MinPanelSize = new(1040f, 636f);
    private static readonly Vector2 MaxPanelSize = new(1680f, 940f);
    private static readonly Vector2 ZeroLootCompactPanelSize = new(540f, 0f);

    private enum PaneKind
    {
        None = 0,
        Loot = 1,
        Warehouse = 2,
    }

    [Signal]
    public delegate void selection_changedEventHandler(
        GStringNameArray take_entry_ids,
        GStringNameArray discard_item_ids,
        GStringNameArray discard_instance_ids
    );

    [Signal]
    public delegate void confirm_requestedEventHandler(
        GStringNameArray take_entry_ids,
        GStringNameArray discard_item_ids,
        GStringNameArray discard_instance_ids
    );

    public ColorRect shade;
    public PanelContainer panel;
    public Label title_label;
    public Label meta_label;
    public Label summary_counts_label;
    public Label capacity_label;
    public ProgressBar capacity_bar;
    public ScrollContainer loot_scroll;
    public GridContainer loot_grid;
    public Label loot_empty_label;
    public ScrollContainer warehouse_scroll;
    public GridContainer warehouse_grid;
    public Label warehouse_empty_label;
    public TextureRect item_icon;
    public Label selected_name_label;
    public Label selected_status_label;
    public Button toggle_loot_button;
    public Button toggle_discard_button;
    public Button take_all_button;
    public Button drop_all_button;
    public Button fill_default_button;
    public Button confirm_button;
    public PanelContainer zero_loot_card;
    public Label zero_loot_summary_label;
    public Label zero_loot_report_label;
    public Label zero_loot_capacity_label;
    public ItemTooltipPanel hover_tooltip;

    public int LootSlotCount => _lootTiles.Count;
    public int WarehouseOccupiedSlotCount { get; private set; }
    public int WarehouseTotalSlotCount => _warehouseTiles.Count;
    public int SelectedLootIndex => _selectedKind == PaneKind.Loot ? _selectedIndex : -1;
    public int SelectedWarehouseRow => _selectedKind == PaneKind.Warehouse ? _selectedIndex : -1;
    public bool PreviewFits => _previewFits;
    public bool IsZeroLootCompactMode => _isZeroLootCompactMode;

    private readonly List<ItemSlotTile> _lootTiles = new();
    private readonly Dictionary<int, ItemSlotTile> _lootTilesByIndex = new();
    private readonly List<ItemSlotTile> _warehouseTiles = new();
    private readonly Dictionary<int, ItemSlotTile> _warehouseTilesByRow = new();

    private Control _toolbar;
    private Control _body;
    private PanelContainer _lootGridFrame;
    private PanelContainer _warehouseGridFrame;
    private PanelContainer _actionDock;
    private HBoxContainer _actionBar;
    private Control _selectedSummary;
    private PanelContainer _selectedIconFrame;
    private StyleBoxFlat _gridFrameStyle;
    private StyleBoxFlat _actionDockStyle;
    private StyleBoxFlat _selectedIconFrameStyle;
    private StyleBoxFlat _capacityFillNormalStyle;
    private StyleBoxFlat _capacityFillOverStyle;

    private BattleLootSettlementWindowData _windowData = BattleLootSettlementWindowData.Empty;
    private BattleReportSummary _lastBattleReport = BattleReportSummary.Empty;
    private readonly HashSet<StringName> _takeEntryIds = new();
    private readonly HashSet<int> _discardRows = new();
    private PaneKind _selectedKind = PaneKind.None;
    private int _selectedIndex = -1;
    private PaneKind _hoveredKind = PaneKind.None;
    private int _hoveredIndex = -1;
    private ItemSlotTile _hoveredTile;
    private bool _previewFits;
    private bool _isZeroLootCompactMode;

    protected override bool DismissOnShade => false;

    protected override bool DismissOnEscape => false;

    public override void _Ready()
    {
        const string root = "CenterContainer/Panel/MarginContainer/Content";
        shade = GetNode<ColorRect>("%Shade");
        panel = GetNode<PanelContainer>("CenterContainer/Panel");
        title_label = GetNode<Label>("%TitleLabel");
        meta_label = GetNode<Label>("%MetaLabel");
        _toolbar = GetNodeOrNull<Control>($"{root}/Toolbar");
        summary_counts_label = GetNode<Label>("%SummaryCountsLabel");
        capacity_label = GetNode<Label>("%CapacityLabel");
        capacity_bar = GetNode<ProgressBar>("%CapacityBar");
        _body = GetNodeOrNull<Control>($"{root}/Body");
        _lootGridFrame = GetNode<PanelContainer>($"{root}/Body/LootPane/LootGridFrame");
        loot_scroll = GetNode<ScrollContainer>("%LootScroll");
        loot_grid = GetNode<GridContainer>("%LootGrid");
        loot_empty_label = GetNode<Label>("%LootEmptyLabel");
        _warehouseGridFrame = GetNode<PanelContainer>(
            $"{root}/Body/WarehousePane/WarehouseGridFrame"
        );
        warehouse_scroll = GetNode<ScrollContainer>("%WarehouseScroll");
        warehouse_grid = GetNode<GridContainer>("%WarehouseGrid");
        warehouse_empty_label = GetNode<Label>("%WarehouseEmptyLabel");
        zero_loot_card = GetNodeOrNull<PanelContainer>("%ZeroLootCard");
        zero_loot_summary_label = GetNodeOrNull<Label>("%ZeroLootSummaryLabel");
        zero_loot_report_label = GetNodeOrNull<Label>("%ZeroLootReportLabel");
        zero_loot_capacity_label = GetNodeOrNull<Label>("%ZeroLootCapacityLabel");
        _actionDock = GetNode<PanelContainer>($"{root}/ActionDock");
        _actionBar = GetNodeOrNull<HBoxContainer>($"{root}/ActionDock/ActionBar");
        _selectedSummary = GetNodeOrNull<Control>($"{root}/ActionDock/ActionBar/SelectedSummary");
        item_icon = GetNode<TextureRect>("%ItemIcon");
        _selectedIconFrame = item_icon.GetParent<PanelContainer>();
        selected_name_label = GetNode<Label>("%SelectedNameLabel");
        selected_status_label = GetNode<Label>("%SelectedStatusLabel");
        take_all_button = GetNodeOrNull<Button>("%TakeAllButton");
        drop_all_button = GetNodeOrNull<Button>("%DropAllButton");
        toggle_loot_button = GetNode<Button>("%ToggleLootButton");
        toggle_discard_button = GetNode<Button>("%ToggleDiscardButton");
        fill_default_button = GetNode<Button>("%FillDefaultButton");
        confirm_button = GetNode<Button>("%ConfirmButton");

        _configure_styles();

        hover_tooltip = new ItemTooltipPanel
        {
            Name = "HoverTooltip",
            ZIndex = 50,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(hover_tooltip);

        Resized += _update_responsive_layout;
        loot_scroll.Resized += _on_loot_scroll_resized;
        warehouse_scroll.Resized += _on_warehouse_scroll_resized;
        if (take_all_button != null)
            take_all_button.Pressed += TakeAllLoot;
        if (drop_all_button != null)
            drop_all_button.Pressed += DropAllLoot;
        toggle_loot_button.Pressed += _on_toggle_loot_button_pressed;
        toggle_discard_button.Pressed += _on_toggle_discard_button_pressed;
        fill_default_button.Pressed += _on_fill_default_pressed;
        confirm_button.Pressed += _on_confirm_pressed;

        HideWindow();
        _update_responsive_layout();
        base._Ready();
    }

    public override void _ExitTree()
    {
        ClearHover();
        _clear_loot_grid();
        _clear_warehouse_grid();
        Resized -= _update_responsive_layout;
        if (loot_scroll != null)
            loot_scroll.Resized -= _on_loot_scroll_resized;
        if (warehouse_scroll != null)
            warehouse_scroll.Resized -= _on_warehouse_scroll_resized;
        if (take_all_button != null)
            take_all_button.Pressed -= TakeAllLoot;
        if (drop_all_button != null)
            drop_all_button.Pressed -= DropAllLoot;
        if (toggle_loot_button != null)
            toggle_loot_button.Pressed -= _on_toggle_loot_button_pressed;
        if (toggle_discard_button != null)
            toggle_discard_button.Pressed -= _on_toggle_discard_button_pressed;
        if (fill_default_button != null)
            fill_default_button.Pressed -= _on_fill_default_pressed;
        if (confirm_button != null)
            confirm_button.Pressed -= _on_confirm_pressed;
        if (_lootGridFrame != null && GodotObject.IsInstanceValid(_lootGridFrame))
            _lootGridFrame.RemoveThemeStyleboxOverride("panel");
        if (_warehouseGridFrame != null && GodotObject.IsInstanceValid(_warehouseGridFrame))
            _warehouseGridFrame.RemoveThemeStyleboxOverride("panel");
        if (_actionDock != null && GodotObject.IsInstanceValid(_actionDock))
            _actionDock.RemoveThemeStyleboxOverride("panel");
        if (_selectedIconFrame != null && GodotObject.IsInstanceValid(_selectedIconFrame))
            _selectedIconFrame.RemoveThemeStyleboxOverride("panel");
        if (capacity_bar != null && GodotObject.IsInstanceValid(capacity_bar))
        {
            capacity_bar.RemoveThemeStyleboxOverride("background");
            capacity_bar.RemoveThemeStyleboxOverride("fill");
        }
        _gridFrameStyle = null;
        _actionDockStyle = null;
        _selectedIconFrameStyle = null;
        _capacityFillNormalStyle = null;
        _capacityFillOverStyle = null;
        if (item_icon != null)
            item_icon.Texture = null;
        base._ExitTree();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        base._UnhandledInput(@event);
        if (!Visible || @event is not InputEventKey { Pressed: true, Echo: false } keyEvent)
            return;
        if (keyEvent.CtrlPressed || keyEvent.AltPressed || keyEvent.MetaPressed)
            return;

        Control focusOwner = GetViewport()?.GuiGetFocusOwner();
        if (keyEvent.Keycode == Key.Enter || keyEvent.Keycode == Key.KpEnter)
        {
            if (focusOwner is BaseButton focusedBtn && focusedBtn != confirm_button)
                return;
            if (_previewFits && confirm_button != null && !confirm_button.Disabled)
            {
                GetViewport()?.SetInputAsHandled();
                _on_confirm_pressed();
            }
            return;
        }

        if (_isZeroLootCompactMode || _windowData.PendingEntries.Count == 0)
            return;

        switch (keyEvent.Keycode)
        {
            case Key.A:
                if (take_all_button != null && !take_all_button.Disabled)
                {
                    GetViewport()?.SetInputAsHandled();
                    TakeAllLoot();
                }
                break;
            case Key.X:
                if (drop_all_button != null && !drop_all_button.Disabled)
                {
                    GetViewport()?.SetInputAsHandled();
                    DropAllLoot();
                }
                break;
            case Key.R:
                GetViewport()?.SetInputAsHandled();
                _on_fill_default_pressed();
                break;
            case Key.Space:
                if (focusOwner is BaseButton)
                    return;
                if (_selectedKind == PaneKind.Loot && _selectedIndex >= 0)
                {
                    GetViewport()?.SetInputAsHandled();
                    ToggleLootEntry(_selectedIndex);
                }
                else if (_selectedKind == PaneKind.Warehouse && _selectedIndex >= 0)
                {
                    GetViewport()?.SetInputAsHandled();
                    ToggleWarehouseEntry(_selectedIndex);
                }
                break;
        }
    }

    internal void ShowSettlement(
        BattleLootSettlementWindowData windowData,
        BattleReportSummary battleReport = null
    )
    {
        if (windowData == null || !windowData.Available)
        {
            HideWindow();
            return;
        }

        bool sameBatch = Visible && _windowData.Available && _same_entries(_windowData, windowData);
        _windowData = windowData;
        _lastBattleReport = battleReport ?? BattleReportSummary.Empty;
        if (!sameBatch)
        {
            _takeEntryIds.Clear();
            foreach (StringName entryId in windowData.DefaultTakeEntryIds)
                _takeEntryIds.Add(entryId);
            _discardRows.Clear();
            _selectedKind = PaneKind.None;
            _selectedIndex = -1;
        }
        else
        {
            _discardRows.RemoveWhere(row => row < 0 || row >= windowData.WarehouseEntries.Count);
        }

        Visible = true;
        bool initialOverCapacity =
            windowData.Capacity > 0 && windowData.UsedSlots > windowData.Capacity;
        _apply_layout_mode(_should_use_zero_loot_compact_mode(initialOverCapacity));

        _rebuild_grids();
        _ensure_valid_selection(!sameBatch);
        _refresh_selected_summary();
        _refresh_controls();
        _refresh_summary_counts();
        _emit_selection_changed();
    }

    internal void ApplyPreview(BattleLootSettlementPreviewSnapshot preview)
    {
        _previewFits = preview != null && preview.Fits;
        capacity_label.Text = preview?.Message ?? "";
        capacity_label.AddThemeColorOverride(
            "font_color",
            _previewFits
                ? ItemUiStyleFactory.SummaryNormalColor
                : ItemUiStyleFactory.SummaryDangerColor
        );

        int capacity = Math.Max(
            1,
            preview != null && preview.Capacity > 0 ? preview.Capacity : _windowData.Capacity
        );
        int usedAfter = Math.Max(
            0,
            preview != null ? preview.UsedSlotsAfter : _windowData.UsedSlots
        );
        capacity_bar.MaxValue = capacity;
        capacity_bar.Value = Math.Clamp(usedAfter, 0, capacity);
        capacity_bar.AddThemeStyleboxOverride(
            "fill",
            _previewFits ? _capacityFillNormalStyle : _capacityFillOverStyle
        );
        confirm_button.Disabled = !_previewFits;

        bool overCapacity =
            (preview != null && !preview.Fits)
            || (_windowData.Capacity > 0 && usedAfter > capacity);
        bool wantCompact = _should_use_zero_loot_compact_mode(overCapacity);
        if (wantCompact != _isZeroLootCompactMode)
        {
            _apply_layout_mode(wantCompact);
            _refresh_controls();
        }
        else if (_isZeroLootCompactMode)
        {
            _refresh_zero_loot_card_text(usedAfter, capacity);
        }
    }

    public void HideWindow()
    {
        ClearHover();
        Visible = false;
        _windowData = BattleLootSettlementWindowData.Empty;
        _lastBattleReport = BattleReportSummary.Empty;
        _takeEntryIds.Clear();
        _discardRows.Clear();
        _selectedKind = PaneKind.None;
        _selectedIndex = -1;
        _previewFits = false;
        _isZeroLootCompactMode = false;
        if (_toolbar != null)
            _toolbar.Visible = true;
        if (_body != null)
            _body.Visible = true;
        if (_selectedSummary != null)
            _selectedSummary.Visible = true;
        if (zero_loot_card != null)
            zero_loot_card.Visible = false;
        if (_actionBar != null)
            _actionBar.Alignment = BoxContainer.AlignmentMode.Begin;
        if (_actionDock != null)
            _actionDock.CustomMinimumSize = new Vector2(0f, 82f);
        if (fill_default_button != null)
            fill_default_button.Visible = true;
        _clear_loot_grid();
        _clear_warehouse_grid();
        if (summary_counts_label != null)
            summary_counts_label.Text = "";
        if (capacity_label != null)
            capacity_label.Text = "";
        if (capacity_bar != null)
        {
            capacity_bar.MaxValue = 1;
            capacity_bar.Value = 0;
        }
        if (item_icon != null)
            item_icon.Texture = null;
        if (_selectedIconFrame != null)
            _selectedIconFrame.Visible = false;
        if (selected_name_label != null)
            selected_name_label.Text = "";
        if (selected_status_label != null)
            selected_status_label.Text = "";
        if (loot_empty_label != null)
            loot_empty_label.Visible = false;
        if (warehouse_empty_label != null)
            warehouse_empty_label.Visible = false;
        if (take_all_button != null)
            take_all_button.Disabled = true;
        if (drop_all_button != null)
            drop_all_button.Disabled = true;
        if (toggle_loot_button != null)
            toggle_loot_button.Disabled = true;
        if (toggle_discard_button != null)
            toggle_discard_button.Disabled = true;
        if (confirm_button != null)
            confirm_button.Disabled = true;
    }

    public ItemSlotTile GetLootSlotTile(int index)
    {
        if (
            _lootTilesByIndex.TryGetValue(index, out ItemSlotTile tile)
            && tile != null
            && GodotObject.IsInstanceValid(tile)
        )
            return tile;
        return null;
    }

    public ItemSlotTile GetWarehouseSlotTile(int row)
    {
        if (
            _warehouseTilesByRow.TryGetValue(row, out ItemSlotTile tile)
            && tile != null
            && GodotObject.IsInstanceValid(tile)
        )
            return tile;
        return null;
    }

    public bool SelectLootEntry(int index)
    {
        if (index < 0 || index >= _windowData.PendingEntries.Count)
            return false;
        ItemSlotTile nextTile = GetLootSlotTile(index);
        if (nextTile == null)
            return false;

        _deselect_current_tile();
        _selectedKind = PaneKind.Loot;
        _selectedIndex = index;
        nextTile.SetSelected(true);
        _refresh_selected_summary();
        _refresh_controls();
        if (_hoveredKind == PaneKind.Loot && _hoveredIndex == index && _hoveredTile != null)
            _show_hover_for_loot(_hoveredTile, index);
        return true;
    }

    public bool SelectWarehouseEntry(int row)
    {
        if (row < 0 || row >= _windowData.WarehouseEntries.Count)
            return false;
        ItemSlotTile nextTile = GetWarehouseSlotTile(row);
        if (nextTile == null)
            return false;

        _deselect_current_tile();
        _selectedKind = PaneKind.Warehouse;
        _selectedIndex = row;
        nextTile.SetSelected(true);
        _refresh_selected_summary();
        _refresh_controls();
        if (_hoveredKind == PaneKind.Warehouse && _hoveredIndex == row && _hoveredTile != null)
            _show_hover_for_warehouse(_hoveredTile, row);
        return true;
    }

    public bool ToggleLootEntry(int index)
    {
        if (index < 0 || index >= _windowData.PendingEntries.Count)
            return false;
        if (_selectedKind != PaneKind.Loot || _selectedIndex != index)
            _deselect_current_tile();
        StringName entryId = _windowData.PendingEntries[index].EntryId;
        if (!_takeEntryIds.Remove(entryId))
            _takeEntryIds.Add(entryId);
        _selectedKind = PaneKind.Loot;
        _selectedIndex = index;
        _update_loot_tile_in_place(index);
        _refresh_selected_summary();
        _refresh_controls();
        _refresh_summary_counts();
        _emit_selection_changed();
        return true;
    }

    public bool ToggleWarehouseEntry(int row)
    {
        if (row < 0 || row >= _windowData.WarehouseEntries.Count)
            return false;
        if (_selectedKind != PaneKind.Warehouse || _selectedIndex != row)
            _deselect_current_tile();
        if (!_discardRows.Remove(row))
            _discardRows.Add(row);
        _selectedKind = PaneKind.Warehouse;
        _selectedIndex = row;
        _update_warehouse_tile_in_place(row);
        _refresh_selected_summary();
        _refresh_controls();
        _refresh_summary_counts();
        _emit_selection_changed();
        return true;
    }

    public void TakeAllLoot()
    {
        if (_windowData.PendingEntries.Count == 0)
            return;
        bool anyChanged = false;
        for (int index = 0; index < _windowData.PendingEntries.Count; index++)
        {
            StringName entryId = _windowData.PendingEntries[index].EntryId;
            if (_takeEntryIds.Add(entryId))
            {
                anyChanged = true;
                _update_loot_tile_in_place(index);
            }
        }
        if (!anyChanged)
            return;
        _refresh_selected_summary();
        _refresh_controls();
        _refresh_summary_counts();
        _emit_selection_changed();
    }

    public void DropAllLoot()
    {
        if (_windowData.PendingEntries.Count == 0)
            return;
        bool anyChanged = false;
        for (int index = 0; index < _windowData.PendingEntries.Count; index++)
        {
            StringName entryId = _windowData.PendingEntries[index].EntryId;
            if (_takeEntryIds.Remove(entryId))
            {
                anyChanged = true;
                _update_loot_tile_in_place(index);
            }
        }
        if (!anyChanged)
            return;
        _refresh_selected_summary();
        _refresh_controls();
        _refresh_summary_counts();
        _emit_selection_changed();
    }

    public bool HoverLootEntry(int index)
    {
        ItemSlotTile tile = GetLootSlotTile(index);
        if (tile == null || tile.IsEmpty)
            return false;

        _unhover_previous_tile(tile);
        if (!tile.IsHovered)
            tile.TriggerHoverForTest();
        if (
            _hoveredTile != tile
            || _hoveredKind != PaneKind.Loot
            || _hoveredIndex != index
            || hover_tooltip == null
            || !hover_tooltip.Visible
        )
            _show_hover_for_loot(tile, index);
        return true;
    }

    public bool HoverWarehouseEntry(int row)
    {
        ItemSlotTile tile = GetWarehouseSlotTile(row);
        if (tile == null || tile.IsEmpty)
            return false;

        _unhover_previous_tile(tile);
        if (!tile.IsHovered)
            tile.TriggerHoverForTest();
        if (
            _hoveredTile != tile
            || _hoveredKind != PaneKind.Warehouse
            || _hoveredIndex != row
            || hover_tooltip == null
            || !hover_tooltip.Visible
        )
            _show_hover_for_warehouse(tile, row);
        return true;
    }

    public void ClearHover()
    {
        ItemSlotTile previousTile = _hoveredTile;
        _hoveredTile = null;
        _hoveredKind = PaneKind.None;
        _hoveredIndex = -1;
        if (
            previousTile != null
            && GodotObject.IsInstanceValid(previousTile)
            && previousTile.IsHovered
        )
            previousTile.TriggerUnhoverForTest();
        hover_tooltip?.HideTooltip();
    }

    private void _configure_styles()
    {
        _gridFrameStyle = ItemUiStyleFactory.CreateGridFrameStyle();
        _actionDockStyle = ItemUiStyleFactory.CreateActionDockStyle();
        _lootGridFrame?.AddThemeStyleboxOverride("panel", _gridFrameStyle);
        _warehouseGridFrame?.AddThemeStyleboxOverride("panel", _gridFrameStyle);
        _actionDock?.AddThemeStyleboxOverride("panel", _actionDockStyle);

        if (_selectedIconFrame != null)
        {
            _selectedIconFrameStyle = ItemUiStyleFactory.CreateSelectedIconFrameStyle(
                _selectedIconFrame.GetThemeStylebox("panel")
            );
            _selectedIconFrame.AddThemeStyleboxOverride("panel", _selectedIconFrameStyle);
        }

        ItemUiStyleFactory.ApplyCapacityBarStyles(
            capacity_bar,
            out _capacityFillNormalStyle,
            out _capacityFillOverStyle
        );
    }

    private void _clear_loot_grid()
    {
        foreach (ItemSlotTile tile in _lootTiles)
        {
            if (tile == null || !GodotObject.IsInstanceValid(tile))
                continue;
            tile.SlotClicked -= _on_loot_tile_clicked;
            tile.SlotActivated -= _on_loot_tile_activated;
            tile.SlotHovered -= _on_loot_tile_hovered;
            tile.SlotUnhovered -= _on_loot_tile_unhovered;
            tile.QueueFree();
            if (tile.GetParent() == loot_grid)
                loot_grid.RemoveChild(tile);
        }
        _lootTiles.Clear();
        _lootTilesByIndex.Clear();
    }

    private void _clear_warehouse_grid()
    {
        foreach (ItemSlotTile tile in _warehouseTiles)
        {
            if (tile == null || !GodotObject.IsInstanceValid(tile))
                continue;
            tile.SlotClicked -= _on_warehouse_tile_clicked;
            tile.SlotActivated -= _on_warehouse_tile_activated;
            tile.SlotHovered -= _on_warehouse_tile_hovered;
            tile.SlotUnhovered -= _on_warehouse_tile_unhovered;
            tile.QueueFree();
            if (tile.GetParent() == warehouse_grid)
                warehouse_grid.RemoveChild(tile);
        }
        _warehouseTiles.Clear();
        _warehouseTilesByRow.Clear();
        WarehouseOccupiedSlotCount = 0;
    }

    private void _rebuild_grids()
    {
        ClearHover();
        _rebuild_loot_grid();
        _rebuild_warehouse_grid();
    }

    private ItemSlotVisualData _build_loot_tile_visual(int index, Texture2D cachedIcon = null)
    {
        BattleLootSettlementEntrySnapshot entry = _windowData.PendingEntries[index];
        bool take = _takeEntryIds.Contains(entry.EntryId);
        Texture2D iconTexture = cachedIcon ?? ItemUiStyleFactory.LoadItemIconTexture(this, entry.Icon);
        ItemSlotBadgeData? topLeftBadge = entry.IsWorldUnique
            ? ItemSlotTile.CreateGoldBadge("唯")
            : entry.IsDeathSalvage
                ? ItemSlotTile.CreateGoldBadge("遗")
                : entry.IsSkillBook
                    ? ItemSlotTile.CreateSkillBookBadge()
                    : null;
        ItemSlotBadgeData topRightBadge = take
            ? ItemSlotTile.CreatePositiveBadge("拿")
            : ItemSlotTile.CreateMutedBadge("弃");
        bool showQuantity = !entry.IsEquipment && (entry.IsStackable || entry.Quantity > 1);
        return new ItemSlotVisualData
        {
            EntryIndex = index,
            DisplayName = entry.DisplayName,
            IconTexture = iconTexture,
            Rarity = entry.Rarity,
            IsEquipment = entry.IsEquipment,
            IsSkillBook = entry.IsSkillBook,
            ItemCategory = entry.ItemCategory,
            Quantity = entry.Quantity,
            ShowQuantity = showQuantity,
            ShowDurabilityStrip = entry.IsEquipment,
            IsWorldUnique = entry.IsWorldUnique,
            IsDimmed = !take,
            IsMarkedPositive = take,
            IsMarkedDanger = false,
            TopLeftBadge = topLeftBadge,
            TopRightBadge = topRightBadge,
        };
    }

    private ItemSlotVisualData _build_warehouse_tile_visual(int row, Texture2D cachedIcon = null)
    {
        BattleLootWarehouseEntrySnapshot entry = _windowData.WarehouseEntries[row];
        bool discard = _discardRows.Contains(row);
        Texture2D iconTexture = cachedIcon ?? ItemUiStyleFactory.LoadItemIconTexture(this, entry.Icon);
        ItemSlotBadgeData? topLeftBadge = entry.IsSkillBook
            ? ItemSlotTile.CreateSkillBookBadge()
            : null;
        ItemSlotBadgeData? topRightBadge = discard
            ? ItemSlotTile.CreateDangerBadge("弃")
            : null;
        bool showQuantity = !entry.IsEquipment && (entry.IsStackable || entry.Quantity > 1);
        return new ItemSlotVisualData
        {
            EntryIndex = row,
            DisplayName = entry.DisplayName,
            IconTexture = iconTexture,
            Rarity = entry.Rarity,
            IsEquipment = entry.IsEquipment,
            IsSkillBook = entry.IsSkillBook,
            ItemCategory = entry.ItemCategory,
            Quantity = entry.Quantity,
            ShowQuantity = showQuantity,
            ShowDurabilityStrip = entry.IsEquipment,
            IsWorldUnique = false,
            IsDimmed = discard,
            IsMarkedDanger = discard,
            IsMarkedPositive = false,
            TopLeftBadge = topLeftBadge,
            TopRightBadge = topRightBadge,
        };
    }

    private void _update_loot_tile_in_place(int index)
    {
        if (loot_grid == null || index < 0 || index >= _windowData.PendingEntries.Count)
            return;
        ItemSlotTile oldTile = GetLootSlotTile(index);
        if (oldTile == null)
            return;

        bool wasHovered =
            (_hoveredKind == PaneKind.Loot && _hoveredIndex == index)
            || oldTile.IsHovered;
        Vector2 oldPos = oldTile.Position;
        Vector2 oldSize = oldTile.Size;
        Texture2D cachedIcon = oldTile.IconTexture;
        int childIndex = oldTile.GetIndex();
        int listIndex = _lootTiles.IndexOf(oldTile);

        bool isSelected = _selectedKind == PaneKind.Loot && _selectedIndex == index;
        ItemSlotTile newTile = ItemSlotTile.CreateOccupiedTile(
            _build_loot_tile_visual(index, cachedIcon),
            isSelected
        );
        newTile.Position = oldPos;
        newTile.Size = oldSize;
        newTile.SlotClicked += _on_loot_tile_clicked;
        newTile.SlotActivated += _on_loot_tile_activated;
        newTile.SlotHovered += _on_loot_tile_hovered;
        newTile.SlotUnhovered += _on_loot_tile_unhovered;

        oldTile.SlotClicked -= _on_loot_tile_clicked;
        oldTile.SlotActivated -= _on_loot_tile_activated;
        oldTile.SlotHovered -= _on_loot_tile_hovered;
        oldTile.SlotUnhovered -= _on_loot_tile_unhovered;
        if (oldTile.GetParent() == loot_grid)
            loot_grid.RemoveChild(oldTile);
        oldTile.QueueFree();

        loot_grid.AddChild(newTile);
        if (childIndex >= 0 && childIndex < loot_grid.GetChildCount())
            loot_grid.MoveChild(newTile, childIndex);

        if (listIndex >= 0)
            _lootTiles[listIndex] = newTile;
        else
            _lootTiles.Add(newTile);
        _lootTilesByIndex[index] = newTile;

        if (wasHovered)
        {
            _hoveredTile = newTile;
            _hoveredKind = PaneKind.Loot;
            _hoveredIndex = index;
            newTile.TriggerHoverForTest();
        }
    }

    private void _update_warehouse_tile_in_place(int row)
    {
        if (warehouse_grid == null || row < 0 || row >= _windowData.WarehouseEntries.Count)
            return;
        ItemSlotTile oldTile = GetWarehouseSlotTile(row);
        if (oldTile == null)
            return;

        bool wasHovered =
            (_hoveredKind == PaneKind.Warehouse && _hoveredIndex == row)
            || oldTile.IsHovered;
        Vector2 oldPos = oldTile.Position;
        Vector2 oldSize = oldTile.Size;
        Texture2D cachedIcon = oldTile.IconTexture;
        int childIndex = oldTile.GetIndex();
        int listIndex = _warehouseTiles.IndexOf(oldTile);

        bool isSelected = _selectedKind == PaneKind.Warehouse && _selectedIndex == row;
        ItemSlotTile newTile = ItemSlotTile.CreateOccupiedTile(
            _build_warehouse_tile_visual(row, cachedIcon),
            isSelected
        );
        newTile.Position = oldPos;
        newTile.Size = oldSize;
        newTile.SlotClicked += _on_warehouse_tile_clicked;
        newTile.SlotActivated += _on_warehouse_tile_activated;
        newTile.SlotHovered += _on_warehouse_tile_hovered;
        newTile.SlotUnhovered += _on_warehouse_tile_unhovered;

        oldTile.SlotClicked -= _on_warehouse_tile_clicked;
        oldTile.SlotActivated -= _on_warehouse_tile_activated;
        oldTile.SlotHovered -= _on_warehouse_tile_hovered;
        oldTile.SlotUnhovered -= _on_warehouse_tile_unhovered;
        if (oldTile.GetParent() == warehouse_grid)
            warehouse_grid.RemoveChild(oldTile);
        oldTile.QueueFree();

        warehouse_grid.AddChild(newTile);
        if (childIndex >= 0 && childIndex < warehouse_grid.GetChildCount())
            warehouse_grid.MoveChild(newTile, childIndex);

        if (listIndex >= 0)
            _warehouseTiles[listIndex] = newTile;
        else
            _warehouseTiles.Add(newTile);
        _warehouseTilesByRow[row] = newTile;

        if (wasHovered)
        {
            _hoveredTile = newTile;
            _hoveredKind = PaneKind.Warehouse;
            _hoveredIndex = row;
            newTile.TriggerHoverForTest();
        }
    }

    private void _rebuild_loot_grid()
    {
        _clear_loot_grid();
        if (loot_grid == null)
            return;

        loot_grid.Columns = _compute_pane_columns(loot_scroll);

        for (int index = 0; index < _windowData.PendingEntries.Count; index++)
        {
            ItemSlotVisualData visual = _build_loot_tile_visual(index);
            bool isSelected = _selectedKind == PaneKind.Loot && _selectedIndex == index;
            ItemSlotTile tile = ItemSlotTile.CreateOccupiedTile(visual, isSelected);
            tile.SlotClicked += _on_loot_tile_clicked;
            tile.SlotActivated += _on_loot_tile_activated;
            tile.SlotHovered += _on_loot_tile_hovered;
            tile.SlotUnhovered += _on_loot_tile_unhovered;
            loot_grid.AddChild(tile);
            _lootTiles.Add(tile);
            _lootTilesByIndex[index] = tile;
        }

        if (loot_empty_label != null)
            loot_empty_label.Visible = _windowData.PendingEntries.Count == 0;
    }

    private void _rebuild_warehouse_grid()
    {
        _clear_warehouse_grid();
        if (warehouse_grid == null)
            return;

        warehouse_grid.Columns = _compute_pane_columns(warehouse_scroll);

        for (int row = 0; row < _windowData.WarehouseEntries.Count; row++)
        {
            ItemSlotVisualData visual = _build_warehouse_tile_visual(row);
            bool isSelected = _selectedKind == PaneKind.Warehouse && _selectedIndex == row;
            ItemSlotTile tile = ItemSlotTile.CreateOccupiedTile(visual, isSelected);
            tile.SlotClicked += _on_warehouse_tile_clicked;
            tile.SlotActivated += _on_warehouse_tile_activated;
            tile.SlotHovered += _on_warehouse_tile_hovered;
            tile.SlotUnhovered += _on_warehouse_tile_unhovered;
            warehouse_grid.AddChild(tile);
            _warehouseTiles.Add(tile);
            _warehouseTilesByRow[row] = tile;
        }

        WarehouseOccupiedSlotCount = _windowData.WarehouseEntries.Count;
        int capacityTarget = _windowData.Capacity > 0
            ? Math.Min(_windowData.Capacity, MaxWarehouseRenderedSlots)
            : 0;
        int totalSlots = Math.Max(WarehouseOccupiedSlotCount, capacityTarget);
        int emptyCount = totalSlots - WarehouseOccupiedSlotCount;
        for (int i = 0; i < emptyCount; i++)
        {
            ItemSlotTile emptyTile = ItemSlotTile.CreateEmptyTile();
            warehouse_grid.AddChild(emptyTile);
            _warehouseTiles.Add(emptyTile);
        }

        if (warehouse_empty_label != null)
            warehouse_empty_label.Visible = _windowData.WarehouseEntries.Count == 0;
    }

    private void _ensure_valid_selection(bool preferFirstLoot)
    {
        bool selectionValid =
            !preferFirstLoot
            && (
                (
                    _selectedKind == PaneKind.Loot
                    && _selectedIndex >= 0
                    && _selectedIndex < _windowData.PendingEntries.Count
                )
                || (
                    _selectedKind == PaneKind.Warehouse
                    && _selectedIndex >= 0
                    && _selectedIndex < _windowData.WarehouseEntries.Count
                )
            );
        if (selectionValid)
        {
            ItemSlotTile current = _selectedKind == PaneKind.Loot
                ? GetLootSlotTile(_selectedIndex)
                : GetWarehouseSlotTile(_selectedIndex);
            current?.SetSelected(true);
            return;
        }

        _deselect_current_tile();
        if (_windowData.PendingEntries.Count > 0)
        {
            _selectedKind = PaneKind.Loot;
            _selectedIndex = 0;
            GetLootSlotTile(0)?.SetSelected(true);
        }
        else if (_windowData.WarehouseEntries.Count > 0)
        {
            _selectedKind = PaneKind.Warehouse;
            _selectedIndex = 0;
            GetWarehouseSlotTile(0)?.SetSelected(true);
        }
        else
        {
            _selectedKind = PaneKind.None;
            _selectedIndex = -1;
        }
    }

    private void _deselect_current_tile()
    {
        if (_selectedKind == PaneKind.Loot)
            GetLootSlotTile(_selectedIndex)?.SetSelected(false);
        else if (_selectedKind == PaneKind.Warehouse)
            GetWarehouseSlotTile(_selectedIndex)?.SetSelected(false);
    }

    private void _refresh_selected_summary()
    {
        if (
            _selectedKind == PaneKind.Loot
            && _selectedIndex >= 0
            && _selectedIndex < _windowData.PendingEntries.Count
        )
        {
            BattleLootSettlementEntrySnapshot entry = _windowData.PendingEntries[_selectedIndex];
            bool take = _takeEntryIds.Contains(entry.EntryId);
            ItemSlotTile tile = GetLootSlotTile(_selectedIndex);
            Texture2D iconTexture = tile != null
                ? tile.IconTexture
                : ItemUiStyleFactory.LoadItemIconTexture(this, entry.Icon);
            Color accent = ItemSlotTile.GetRarityAccentColor(
                entry.Rarity,
                entry.IsEquipment,
                entry.IsSkillBook,
                entry.IsWorldUnique
            );
            _apply_selected_icon(iconTexture, accent);

            string tag = _format_item_tag(
                entry.IsEquipment,
                entry.IsSkillBook,
                entry.ItemCategory,
                entry.Rarity,
                entry.Quantity,
                entry.IsStackable
            );
            selected_name_label.Text = string.IsNullOrEmpty(tag)
                ? entry.DisplayName
                : $"{entry.DisplayName}  ·  {tag}";
            selected_name_label.AddThemeColorOverride(
                "font_color",
                ItemUiStyleFactory.SelectedNameIvoryColor.Lerp(accent, 0.28f)
            );

            string origin = string.IsNullOrWhiteSpace(entry.OriginLabel)
                ? "战斗掉落"
                : entry.OriginLabel;
            string decision = take ? "拿取" : "放弃";
            string uniqueNote = entry.IsWorldUnique ? " · 世界唯一" : "";
            string comparisonSnippet = "";
            if (entry.IsEquipment && !string.IsNullOrWhiteSpace(entry.EquipmentComparisonSummary))
            {
                int newlineIndex = entry.EquipmentComparisonSummary.IndexOf('\n');
                string firstLine = newlineIndex >= 0
                    ? entry.EquipmentComparisonSummary.Substring(0, newlineIndex)
                    : entry.EquipmentComparisonSummary;
                comparisonSnippet = $"\n{firstLine}";
            }
            selected_status_label.Text = $"本场战利品 · {decision} · {origin}{uniqueNote}{comparisonSnippet}";
            return;
        }

        if (
            _selectedKind == PaneKind.Warehouse
            && _selectedIndex >= 0
            && _selectedIndex < _windowData.WarehouseEntries.Count
        )
        {
            BattleLootWarehouseEntrySnapshot entry = _windowData.WarehouseEntries[_selectedIndex];
            bool discard = _discardRows.Contains(_selectedIndex);
            ItemSlotTile tile = GetWarehouseSlotTile(_selectedIndex);
            Texture2D iconTexture = tile != null
                ? tile.IconTexture
                : ItemUiStyleFactory.LoadItemIconTexture(this, entry.Icon);
            Color accent = ItemSlotTile.GetRarityAccentColor(
                entry.Rarity,
                entry.IsEquipment,
                entry.IsSkillBook
            );
            _apply_selected_icon(iconTexture, discard ? ItemUiStyleFactory.SummaryDangerColor : accent);

            string tag = _format_item_tag(
                entry.IsEquipment,
                entry.IsSkillBook,
                entry.ItemCategory,
                entry.Rarity,
                entry.Quantity,
                entry.IsStackable
            );
            selected_name_label.Text = string.IsNullOrEmpty(tag)
                ? entry.DisplayName
                : $"{entry.DisplayName}  ·  {tag}";
            selected_name_label.AddThemeColorOverride(
                "font_color",
                discard
                    ? ItemUiStyleFactory.SummaryDangerColor
                    : ItemUiStyleFactory.SelectedNameIvoryColor.Lerp(accent, 0.28f)
            );

            string note = entry.IsEquipment
                ? "装备丢弃后不可恢复"
                : "堆叠物品丢弃会移除全部数量";
            selected_status_label.Text =
                $"共享仓库 · {(discard ? "已标记丢弃" : "保留")} · {note}";
            return;
        }

        item_icon.Texture = null;
        if (_selectedIconFrame != null)
            _selectedIconFrame.Visible = false;
        if (_selectedIconFrameStyle != null)
            _selectedIconFrameStyle.BorderColor = ItemUiStyleFactory.DefaultIconBorderColor;
        selected_name_label.Text = _windowData.PendingEntries.Count == 0
            ? "本场战斗没有战利品"
            : "未选择物品";
        selected_name_label.AddThemeColorOverride(
            "font_color",
            ItemUiStyleFactory.SelectedNameMutedColor
        );
        selected_status_label.Text = _windowData.PendingEntries.Count == 0
            ? "确认结算即可继续。"
            : "单击任意槽位查看详情，双击快速切换拿取或丢弃。";
    }

    private void _apply_selected_icon(Texture2D iconTexture, Color borderColor)
    {
        item_icon.Texture = iconTexture;
        if (_selectedIconFrame != null)
            _selectedIconFrame.Visible = iconTexture != null;
        if (_selectedIconFrameStyle != null)
            _selectedIconFrameStyle.BorderColor = borderColor;
    }

    private void _refresh_controls()
    {
        int totalLoot = _windowData.PendingEntries.Count;
        int takenLoot = 0;
        foreach (BattleLootSettlementEntrySnapshot entry in _windowData.PendingEntries)
        {
            if (_takeEntryIds.Contains(entry.EntryId))
                takenLoot++;
        }
        if (take_all_button != null)
            take_all_button.Disabled = totalLoot == 0 || takenLoot >= totalLoot;
        if (drop_all_button != null)
            drop_all_button.Disabled = totalLoot == 0 || takenLoot == 0;

        if (_isZeroLootCompactMode)
        {
            toggle_loot_button.Visible = false;
            toggle_loot_button.Disabled = true;
            toggle_discard_button.Visible = false;
            toggle_discard_button.Disabled = true;
            if (fill_default_button != null)
                fill_default_button.Visible = false;
            return;
        }

        if (fill_default_button != null)
            fill_default_button.Visible = true;

        if (
            _selectedKind == PaneKind.Loot
            && _selectedIndex >= 0
            && _selectedIndex < _windowData.PendingEntries.Count
        )
        {
            bool take = _takeEntryIds.Contains(_windowData.PendingEntries[_selectedIndex].EntryId);
            toggle_loot_button.Visible = true;
            toggle_loot_button.Disabled = false;
            toggle_loot_button.Text = take ? "改为放弃" : "改为拿取";
            toggle_discard_button.Visible = false;
            toggle_discard_button.Disabled = true;
        }
        else if (
            _selectedKind == PaneKind.Warehouse
            && _selectedIndex >= 0
            && _selectedIndex < _windowData.WarehouseEntries.Count
        )
        {
            bool discard = _discardRows.Contains(_selectedIndex);
            toggle_loot_button.Visible = false;
            toggle_loot_button.Disabled = true;
            toggle_discard_button.Visible = true;
            toggle_discard_button.Disabled = false;
            toggle_discard_button.Text = discard ? "改为保留" : "丢弃此项";
        }
        else
        {
            toggle_loot_button.Visible = true;
            toggle_loot_button.Disabled = true;
            toggle_loot_button.Text = "改为放弃";
            toggle_discard_button.Visible = false;
            toggle_discard_button.Disabled = true;
        }
    }

    private void _refresh_summary_counts()
    {
        int takeCount = 0;
        foreach (BattleLootSettlementEntrySnapshot entry in _windowData.PendingEntries)
        {
            if (_takeEntryIds.Contains(entry.EntryId))
                takeCount++;
        }
        summary_counts_label.Text =
            $"拿取 {takeCount}/{_windowData.PendingEntries.Count} 项  ·  丢弃仓库 {_discardRows.Count} 项";
    }

    private void _show_hover_for_loot(ItemSlotTile tile, int index)
    {
        if (
            tile == null
            || !GodotObject.IsInstanceValid(tile)
            || tile.IsEmpty
            || hover_tooltip == null
            || index < 0
            || index >= _windowData.PendingEntries.Count
        )
            return;

        _hoveredTile = tile;
        _hoveredKind = PaneKind.Loot;
        _hoveredIndex = index;

        BattleLootSettlementEntrySnapshot entry = _windowData.PendingEntries[index];
        bool take = _takeEntryIds.Contains(entry.EntryId);
        Color accent = ItemSlotTile.GetRarityAccentColor(
            entry.Rarity,
            entry.IsEquipment,
            entry.IsSkillBook,
            entry.IsWorldUnique
        );
        string categoryName = ItemSlotTile.GetCategoryDisplayName(
            entry.IsEquipment,
            entry.IsSkillBook,
            entry.ItemCategory
        );
        string rarityName = ItemSlotTile.GetRarityDisplayName(entry.Rarity);
        string decisionText = take ? "拿取" : "放弃";
        Color decisionColor = take
            ? ItemTooltipPanel.PositiveColor
            : ItemTooltipPanel.MutedColor;

        ItemTooltipMetricData[] metrics;
        string subtitle;
        string metaSummary;
        if (entry.IsEquipment)
        {
            string slotPart = string.IsNullOrWhiteSpace(entry.EquipmentSlotLabel)
                ? categoryName
                : $"{categoryName}（{entry.EquipmentSlotLabel}）";
            subtitle = $"本场战利品 · {rarityName} · {slotPart}";
            metrics = new[]
            {
                new ItemTooltipMetricData(
                    "品质",
                    $"{rarityName} ({entry.Rarity})",
                    accent.Lerp(ItemTooltipPanel.InkColor, 0.2f)
                ),
                new ItemTooltipMetricData(
                    "耐久",
                    entry.CurrentDurability.ToString(),
                    ItemTooltipPanel.InkColor
                ),
                new ItemTooltipMetricData("当前选择", decisionText, decisionColor),
            };
            metaSummary =
                $"本场战利品 · 品质：{rarityName} ({entry.Rarity}) · 耐久：{entry.CurrentDurability} · 当前选择：{decisionText}";
        }
        else
        {
            subtitle = $"本场战利品 · {categoryName}";
            metrics = new[]
            {
                new ItemTooltipMetricData(
                    "数量",
                    entry.Quantity.ToString(),
                    ItemTooltipPanel.InkColor
                ),
                new ItemTooltipMetricData("类型", categoryName, ItemTooltipPanel.GoldColor),
                new ItemTooltipMetricData("当前选择", decisionText, decisionColor),
            };
            metaSummary =
                $"本场战利品 · 数量：{entry.Quantity} · 类型：{categoryName} · 当前选择：{decisionText}";
        }

        string originText = $"来源：{(string.IsNullOrWhiteSpace(entry.OriginLabel) ? "战斗掉落" : entry.OriginLabel)}";
        if (entry.IsWorldUnique)
            originText += "（世界唯一，放弃后回到世界中）";

        var calloutLines = new List<string>();
        ItemTooltipCalloutTone calloutTone;
        if (entry.IsWorldUnique || entry.IsDeathSalvage)
        {
            calloutTone = ItemTooltipCalloutTone.Gold;
            calloutLines.Add(originText);
            if (entry.IsSkillBook)
                calloutLines.Add(_format_skill_book_line(entry.GrantedSkillId, entry.GrantedSkillName));
        }
        else if (entry.IsSkillBook)
        {
            calloutTone = ItemTooltipCalloutTone.SkillBook;
            calloutLines.Add(_format_skill_book_line(entry.GrantedSkillId, entry.GrantedSkillName));
            calloutLines.Add(originText);
        }
        else
        {
            calloutTone = ItemTooltipCalloutTone.Neutral;
            calloutLines.Add(originText);
        }
        if (entry.IsEquipment)
        {
            if (!string.IsNullOrWhiteSpace(entry.EquipmentStatsSummary))
                calloutLines.Add($"属性：{entry.EquipmentStatsSummary}");
            if (!string.IsNullOrWhiteSpace(entry.EquipmentComparisonSummary))
                calloutLines.Add(entry.EquipmentComparisonSummary);
        }
        string calloutText = string.Join("\n", calloutLines);

        Color? titleColor =
            (entry.IsEquipment && entry.Rarity >= 1) || entry.IsWorldUnique
                ? accent.Lerp(Colors.White, 0.22f)
                : entry.IsSkillBook
                    ? accent.Lerp(Colors.White, 0.35f)
                    : null;

        var tooltipData = new ItemTooltipData
        {
            Title = string.IsNullOrWhiteSpace(entry.DisplayName)
                ? entry.ItemId.ToString()
                : entry.DisplayName,
            Subtitle = subtitle,
            AccentColor = accent,
            TitleColorOverride = titleColor,
            SubtitleColorOverride = entry.IsEquipment
                ? accent.Lerp(ItemTooltipPanel.InkColor, 0.25f)
                : accent.Lerp(ItemTooltipPanel.MutedColor, 0.35f),
            IconTexture = tile.IconTexture,
            Metrics = metrics,
            MetaSummary = metaSummary,
            CalloutText = calloutText,
            CalloutTone = calloutTone,
            Description = string.IsNullOrWhiteSpace(entry.Description)
                ? "暂无说明。"
                : entry.Description,
            FooterHint = "单击选中 · 双击/Space 切换拿取/放弃 · A 全拿 · X 全弃",
        };
        hover_tooltip.ShowTooltip(
            tooltipData,
            tile.GetGlobalRect(),
            GetViewportRect().Size,
            tile
        );
    }

    private void _show_hover_for_warehouse(ItemSlotTile tile, int row)
    {
        if (
            tile == null
            || !GodotObject.IsInstanceValid(tile)
            || tile.IsEmpty
            || hover_tooltip == null
            || row < 0
            || row >= _windowData.WarehouseEntries.Count
        )
            return;

        _hoveredTile = tile;
        _hoveredKind = PaneKind.Warehouse;
        _hoveredIndex = row;

        BattleLootWarehouseEntrySnapshot entry = _windowData.WarehouseEntries[row];
        bool discard = _discardRows.Contains(row);
        Color accent = ItemSlotTile.GetRarityAccentColor(
            entry.Rarity,
            entry.IsEquipment,
            entry.IsSkillBook
        );
        string categoryName = ItemSlotTile.GetCategoryDisplayName(
            entry.IsEquipment,
            entry.IsSkillBook,
            entry.ItemCategory
        );
        string rarityName = ItemSlotTile.GetRarityDisplayName(entry.Rarity);
        string decisionText = discard ? "丢弃" : "保留";
        Color decisionColor = discard
            ? ItemTooltipPanel.DangerColor
            : ItemTooltipPanel.PositiveColor;

        ItemTooltipMetricData[] metrics;
        string subtitle;
        string metaSummary;
        if (entry.IsEquipment)
        {
            string slotPart = string.IsNullOrWhiteSpace(entry.EquipmentSlotLabel)
                ? categoryName
                : $"{categoryName}（{entry.EquipmentSlotLabel}）";
            subtitle = $"共享仓库 · {rarityName} · {slotPart}";
            metrics = new[]
            {
                new ItemTooltipMetricData(
                    "品质",
                    $"{rarityName} ({entry.Rarity})",
                    accent.Lerp(ItemTooltipPanel.InkColor, 0.2f)
                ),
                new ItemTooltipMetricData(
                    "耐久",
                    entry.CurrentDurability.ToString(),
                    ItemTooltipPanel.InkColor
                ),
                new ItemTooltipMetricData("当前选择", decisionText, decisionColor),
            };
            metaSummary =
                $"共享仓库 · 品质：{rarityName} ({entry.Rarity}) · 耐久：{entry.CurrentDurability} · 当前选择：{decisionText}";
        }
        else
        {
            subtitle = $"共享仓库 · {categoryName}";
            metrics = new[]
            {
                new ItemTooltipMetricData(
                    "持有数量",
                    entry.Quantity.ToString(),
                    ItemTooltipPanel.InkColor
                ),
                new ItemTooltipMetricData("类型", categoryName, ItemTooltipPanel.GoldColor),
                new ItemTooltipMetricData("当前选择", decisionText, decisionColor),
            };
            metaSummary =
                $"共享仓库 · 持有数量：{entry.Quantity} · 类型：{categoryName} · 当前选择：{decisionText}";
        }

        string warningLine = entry.IsEquipment
            ? "共享仓库中的装备，丢弃后不可恢复。"
            : "共享仓库中的堆叠物品，丢弃会移除全部数量。";

        var calloutLines = new List<string>();
        ItemTooltipCalloutTone calloutTone;
        if (discard)
        {
            calloutTone = ItemTooltipCalloutTone.Danger;
            calloutLines.Add("已标记丢弃以腾出空间。");
            calloutLines.Add(warningLine);
        }
        else if (entry.IsSkillBook)
        {
            calloutTone = ItemTooltipCalloutTone.SkillBook;
            calloutLines.Add(_format_skill_book_line(entry.GrantedSkillId, entry.GrantedSkillName));
            calloutLines.Add(warningLine);
        }
        else
        {
            calloutTone = ItemTooltipCalloutTone.Neutral;
            calloutLines.Add(warningLine);
        }
        if (entry.IsEquipment && !string.IsNullOrWhiteSpace(entry.EquipmentStatsSummary))
            calloutLines.Add($"属性：{entry.EquipmentStatsSummary}");
        string calloutText = string.Join("\n", calloutLines);

        Color? titleColor =
            entry.IsEquipment && entry.Rarity >= 1
                ? accent.Lerp(Colors.White, 0.22f)
                : entry.IsSkillBook
                    ? accent.Lerp(Colors.White, 0.35f)
                    : null;

        var tooltipData = new ItemTooltipData
        {
            Title = string.IsNullOrWhiteSpace(entry.DisplayName)
                ? entry.ItemId.ToString()
                : entry.DisplayName,
            Subtitle = subtitle,
            AccentColor = discard ? ItemTooltipPanel.DangerColor : accent,
            TitleColorOverride = titleColor,
            SubtitleColorOverride = entry.IsEquipment
                ? accent.Lerp(ItemTooltipPanel.InkColor, 0.25f)
                : accent.Lerp(ItemTooltipPanel.MutedColor, 0.35f),
            IconTexture = tile.IconTexture,
            Metrics = metrics,
            MetaSummary = metaSummary,
            CalloutText = calloutText,
            CalloutTone = calloutTone,
            Description = string.IsNullOrWhiteSpace(entry.Description)
                ? "暂无说明。"
                : entry.Description,
            FooterHint = "单击选中 · 双击或点击按钮切换保留/丢弃",
        };
        hover_tooltip.ShowTooltip(
            tooltipData,
            tile.GetGlobalRect(),
            GetViewportRect().Size,
            tile
        );
    }

    private void _unhover_previous_tile(ItemSlotTile nextTile)
    {
        if (
            _hoveredTile != null
            && _hoveredTile != nextTile
            && GodotObject.IsInstanceValid(_hoveredTile)
        )
        {
            ItemSlotTile previousTile = _hoveredTile;
            _hoveredTile = null;
            _hoveredKind = PaneKind.None;
            _hoveredIndex = -1;
            if (previousTile.IsHovered)
                previousTile.TriggerUnhoverForTest();
        }
    }

    private bool _should_use_zero_loot_compact_mode(bool warehouseOverCapacity) =>
        _windowData.Available
        && _windowData.PendingEntries.Count == 0
        && !warehouseOverCapacity;

    private void _apply_layout_mode(bool compactZeroLoot)
    {
        _isZeroLootCompactMode = compactZeroLoot;
        if (compactZeroLoot)
            ClearHover();

        if (_toolbar != null)
            _toolbar.Visible = !compactZeroLoot;
        if (_body != null)
            _body.Visible = !compactZeroLoot;
        if (_selectedSummary != null)
            _selectedSummary.Visible = !compactZeroLoot;
        if (zero_loot_card != null)
            zero_loot_card.Visible = compactZeroLoot;
        if (_actionBar != null)
        {
            _actionBar.Alignment = compactZeroLoot
                ? BoxContainer.AlignmentMode.Center
                : BoxContainer.AlignmentMode.Begin;
        }
        if (_actionDock != null)
            _actionDock.CustomMinimumSize = new Vector2(0f, compactZeroLoot ? 64f : 82f);

        bool hasReport = _lastBattleReport != null && !_lastBattleReport.IsEmpty;
        if (compactZeroLoot)
        {
            title_label.Text = hasReport && !string.IsNullOrWhiteSpace(_lastBattleReport.OutcomeTitle)
                ? _lastBattleReport.OutcomeTitle
                : "战斗结算";
            meta_label.Text = string.IsNullOrWhiteSpace(_windowData.BattleLabel)
                ? "本场战斗已结束 · 按 Enter 或点击按钮确认返回"
                : $"{_windowData.BattleLabel}  ·  按 Enter 或点击按钮确认返回";
            meta_label.TooltipText = hasReport ? _lastBattleReport.SummaryText : "";
            _refresh_zero_loot_card_text(
                Math.Max(0, _windowData.UsedSlots),
                Math.Max(1, _windowData.Capacity)
            );
        }
        else
        {
            title_label.Text = "战利品结算";
            string reportBrief = hasReport
                ? $"  ·  {_lastBattleReport.OutcomeTitle}（耗时 {_lastBattleReport.ElapsedTu} TU · 击破 {_lastBattleReport.EnemiesDefeated}/{_lastBattleReport.TotalEnemies} · 造成伤害 {_lastBattleReport.TotalDamageDealt} · 承受伤害 {_lastBattleReport.TotalDamageTaken}）"
                : "";
            meta_label.Text =
                $"{_windowData.BattleLabel}{reportBrief}  ·  双击槽位或按 A 全拿 / X 全弃 / Enter 确认；未带走的战利品将被放弃。";
            meta_label.TooltipText = hasReport ? _lastBattleReport.SummaryText : "";
        }

        _update_responsive_layout();
    }

    private void _refresh_zero_loot_card_text(int usedSlots, int capacity)
    {
        if (zero_loot_summary_label != null)
            zero_loot_summary_label.Text = "本场战斗未获得战利品，无需整理共享仓库。";
        bool hasReport = _lastBattleReport != null && !_lastBattleReport.IsEmpty;
        if (zero_loot_report_label != null)
        {
            zero_loot_report_label.Visible = hasReport;
            zero_loot_report_label.Text = hasReport
                ? $"耗时 {_lastBattleReport.ElapsedTu} TU  ·  击破敌军 {_lastBattleReport.EnemiesDefeated}/{_lastBattleReport.TotalEnemies}  ·  己方存活 {_lastBattleReport.AllySurvivors}/{_lastBattleReport.TotalAllies}\n己方总输出 {_lastBattleReport.TotalDamageDealt}  ·  承受伤害 {_lastBattleReport.TotalDamageTaken}"
                : "";
        }
        if (zero_loot_capacity_label != null)
        {
            zero_loot_capacity_label.Text = usedSlots == 0
                ? $"共享仓库当前为空（0/{capacity} 格）"
                : $"共享仓库当前占用 {usedSlots}/{capacity} 格";
        }
    }

    private void _update_responsive_layout()
    {
        if (panel == null)
            return;

        Vector2 viewportSize = Size.X > 0f && Size.Y > 0f ? Size : GetViewportRect().Size;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            return;

        if (_isZeroLootCompactMode)
        {
            float compactWidth = Mathf.Clamp(
                ZeroLootCompactPanelSize.X,
                320f,
                Mathf.Max(viewportSize.X - 80f, 320f)
            );
            panel.CustomMinimumSize = new Vector2(Mathf.Round(compactWidth), 0f);
            panel.ResetSize();
            return;
        }

        panel.CustomMinimumSize = ItemUiStyleFactory.ComputeResponsivePanelSize(
            viewportSize,
            MinPanelSize,
            MaxPanelSize
        );
        _on_loot_scroll_resized();
        _on_warehouse_scroll_resized();

        if (
            _hoveredTile != null
            && GodotObject.IsInstanceValid(_hoveredTile)
            && hover_tooltip != null
            && hover_tooltip.Visible
            && _hoveredIndex >= 0
        )
        {
            if (_hoveredKind == PaneKind.Loot)
                _show_hover_for_loot(_hoveredTile, _hoveredIndex);
            else if (_hoveredKind == PaneKind.Warehouse)
                _show_hover_for_warehouse(_hoveredTile, _hoveredIndex);
        }
    }

    private void _on_loot_scroll_resized()
    {
        if (loot_grid == null)
            return;
        int columns = _compute_pane_columns(loot_scroll);
        if (loot_grid.Columns != columns)
            loot_grid.Columns = columns;
    }

    private void _on_warehouse_scroll_resized()
    {
        if (warehouse_grid == null)
            return;
        int columns = _compute_pane_columns(warehouse_scroll);
        if (warehouse_grid.Columns != columns)
            warehouse_grid.Columns = columns;
    }

    private static int _compute_pane_columns(ScrollContainer scroll) =>
        ItemUiStyleFactory.ComputeGridColumns(
            scroll != null ? scroll.Size.X : 0f,
            ItemSlotTile.TileSize,
            GridCellSeparation,
            MinPaneColumns,
            DefaultPaneColumns
        );

    private void _on_loot_tile_clicked(int index) => SelectLootEntry(index);

    private void _on_loot_tile_activated(int index) => ToggleLootEntry(index);

    private void _on_loot_tile_hovered(ItemSlotTile tile, int index)
    {
        _unhover_previous_tile(tile);
        _show_hover_for_loot(tile, index);
    }

    private void _on_loot_tile_unhovered(ItemSlotTile tile, int index)
    {
        if (_hoveredTile != tile && (_hoveredKind != PaneKind.Loot || _hoveredIndex != index))
            return;
        _hoveredTile = null;
        _hoveredKind = PaneKind.None;
        _hoveredIndex = -1;
        hover_tooltip?.RequestHideTooltip();
    }

    private void _on_warehouse_tile_clicked(int row) => SelectWarehouseEntry(row);

    private void _on_warehouse_tile_activated(int row) => ToggleWarehouseEntry(row);

    private void _on_warehouse_tile_hovered(ItemSlotTile tile, int row)
    {
        _unhover_previous_tile(tile);
        _show_hover_for_warehouse(tile, row);
    }

    private void _on_warehouse_tile_unhovered(ItemSlotTile tile, int row)
    {
        if (_hoveredTile != tile && (_hoveredKind != PaneKind.Warehouse || _hoveredIndex != row))
            return;
        _hoveredTile = null;
        _hoveredKind = PaneKind.None;
        _hoveredIndex = -1;
        hover_tooltip?.RequestHideTooltip();
    }

    private void _on_toggle_loot_button_pressed()
    {
        if (_selectedKind == PaneKind.Loot)
            ToggleLootEntry(_selectedIndex);
    }

    private void _on_toggle_discard_button_pressed()
    {
        if (_selectedKind == PaneKind.Warehouse)
            ToggleWarehouseEntry(_selectedIndex);
    }

    private void _on_fill_default_pressed()
    {
        var defaultSet = new HashSet<StringName>(_windowData.DefaultTakeEntryIds);
        var changedLootIndices = new List<int>();
        for (int index = 0; index < _windowData.PendingEntries.Count; index++)
        {
            StringName entryId = _windowData.PendingEntries[index].EntryId;
            bool wasTaken = _takeEntryIds.Contains(entryId);
            bool shouldTake = defaultSet.Contains(entryId);
            if (wasTaken != shouldTake)
                changedLootIndices.Add(index);
        }
        var changedWarehouseRows = new List<int>(_discardRows);

        _takeEntryIds.Clear();
        foreach (StringName entryId in _windowData.DefaultTakeEntryIds)
            _takeEntryIds.Add(entryId);
        _discardRows.Clear();

        foreach (int index in changedLootIndices)
            _update_loot_tile_in_place(index);
        foreach (int row in changedWarehouseRows)
            _update_warehouse_tile_in_place(row);

        _ensure_valid_selection(false);
        _refresh_selected_summary();
        _refresh_controls();
        _refresh_summary_counts();
        _emit_selection_changed();
    }

    private void _on_confirm_pressed()
    {
        if (!Visible || !_previewFits)
            return;
        (GStringNameArray take, GStringNameArray itemIds, GStringNameArray instanceIds) =
            _build_selection();
        EmitSignal(SignalName.confirm_requested, take, itemIds, instanceIds);
    }

    private void _emit_selection_changed()
    {
        (GStringNameArray take, GStringNameArray itemIds, GStringNameArray instanceIds) =
            _build_selection();
        EmitSignal(SignalName.selection_changed, take, itemIds, instanceIds);
    }

    private (GStringNameArray, GStringNameArray, GStringNameArray) _build_selection()
    {
        var take = new GStringNameArray();
        foreach (BattleLootSettlementEntrySnapshot entry in _windowData.PendingEntries)
        {
            if (_takeEntryIds.Contains(entry.EntryId))
                take.Add(entry.EntryId);
        }
        var itemIds = new GStringNameArray();
        var instanceIds = new GStringNameArray();
        for (int row = 0; row < _windowData.WarehouseEntries.Count; row++)
        {
            if (!_discardRows.Contains(row))
                continue;
            itemIds.Add(_windowData.WarehouseEntries[row].ItemId);
            instanceIds.Add(_windowData.WarehouseEntries[row].InstanceId);
        }
        return (take, itemIds, instanceIds);
    }

    private static string _format_item_tag(
        bool isEquipment,
        bool isSkillBook,
        StringName itemCategory,
        int rarity,
        int quantity,
        bool isStackable
    )
    {
        string categoryName = ItemSlotTile.GetCategoryDisplayName(
            isEquipment,
            isSkillBook,
            itemCategory
        );
        if (isEquipment)
            return $"{ItemSlotTile.GetRarityDisplayName(rarity)}{categoryName}";
        if (isSkillBook)
            return quantity > 1 ? $"技能书 x{quantity}" : "技能书";
        return isStackable || quantity > 1 ? $"{categoryName} x{quantity}" : categoryName;
    }

    private static string _format_skill_book_line(StringName skillId, string skillName)
    {
        string resolved = string.IsNullOrWhiteSpace(skillName) ? skillId.ToString() : skillName;
        return string.IsNullOrWhiteSpace(resolved)
            ? "技能书：可供符合条件的队员研习。"
            : $"技能书效果：使目标角色学会 {resolved}。";
    }

    private static bool _same_entries(
        BattleLootSettlementWindowData left,
        BattleLootSettlementWindowData right
    )
    {
        if (left.PendingEntries.Count != right.PendingEntries.Count)
            return false;
        for (int index = 0; index < left.PendingEntries.Count; index++)
        {
            if (left.PendingEntries[index].EntryId != right.PendingEntries[index].EntryId)
                return false;
        }
        return left.WarehouseEntries.Count == right.WarehouseEntries.Count;
    }
}
