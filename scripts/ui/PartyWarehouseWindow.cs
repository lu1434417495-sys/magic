using System;
using System.Collections.Generic;
using Godot;

[GlobalClass]
public partial class PartyWarehouseWindow : ModalWindowShell
{
    public const string FilterAll = "all";
    public const string FilterEquipment = "equipment";
    public const string FilterSkillBook = "skill_book";
    public const string FilterOther = "other";

    private const int DefaultGridColumns = 11;
    private const int MinGridColumns = 4;
    private const int GridCellSeparation = 10;
    private const int ScrollbarReserveWidth = 14;
    private const int MaxRenderedSlots = 360;
    private const float PanelViewportRatio = 0.86f;
    private static readonly Vector2 MinPanelSize = new(1040f, 636f);
    private static readonly Vector2 MaxPanelSize = new(1680f, 940f);
    private static readonly Vector2 ViewportSafeMargin = new(40f, 28f);

    [Signal]
    public delegate void discard_one_requestedEventHandler(
        StringName item_id,
        StringName instance_id
    );

    [Signal]
    public delegate void discard_all_requestedEventHandler(StringName item_id);

    [Signal]
    public delegate void use_requestedEventHandler(StringName item_id, StringName member_id);

    [Signal]
    public delegate void equip_requestedEventHandler(
        StringName item_id,
        StringName instance_id,
        StringName member_id
    );

    [Signal]
    public delegate void closedEventHandler();

    public ColorRect shade;
    public PanelContainer panel;
    public Label title_label;
    public Label meta_label;
    public Label summary_label;
    public TextureRect item_icon;
    public Label status_label;
    public Button discard_one_button;
    public Button discard_all_button;
    public Label target_member_label;
    public OptionButton target_member_selector;
    public Button use_button;
    public Button equip_button;
    public Button close_button;

    public GridContainer slot_grid;
    public ScrollContainer slot_scroll;
    public ProgressBar capacity_bar;
    public Label selected_name_label;
    public Label empty_state_label;
    public PartyWarehouseItemTooltipPanel hover_tooltip;
    public Button filter_all_button;
    public Button filter_equipment_button;
    public Button filter_skill_book_button;
    public Button filter_other_button;

    public int OccupiedSlotCount { get; private set; }
    public int TotalSlotCount { get; private set; }
    public int SelectedEntryIndex => _selectedEntryIndex;
    public int HoveredEntryIndex => _hoveredEntryIndex;
    public string ActiveFilterKey => _activeFilterKey;

    private readonly List<PartyWarehouseSlotTile> _slotTiles = new();
    private readonly Dictionary<int, PartyWarehouseSlotTile> _slotTilesByEntryIndex = new();

    private PanelContainer _selectedIconFrame;
    private StyleBoxFlat _selectedIconFrameStyle;
    private StyleBoxFlat _capacityFillNormalStyle;
    private StyleBoxFlat _capacityFillOverStyle;

    private WarehouseWindowData _windowData = WarehouseWindowData.Empty;
    private StringName _selectedItemId = "";
    private StringName _selectedInstanceId = "";
    private int _selectedEntryIndex = -1;
    private int _hoveredEntryIndex = -1;
    private PartyWarehouseSlotTile _hoveredTile;
    private StringName _selectedTargetMemberId = "";
    private string _activeFilterKey = FilterAll;

    public override void _Ready()
    {
        shade = GetNode<ColorRect>("%Shade");
        panel = GetNode<PanelContainer>("CenterContainer/Panel");
        title_label = GetNode<Label>("%TitleLabel");
        meta_label = GetNode<Label>("%MetaLabel");
        summary_label = GetNode<Label>("%SummaryLabel");
        capacity_bar = GetNode<ProgressBar>("%CapacityBar");
        slot_scroll = GetNode<ScrollContainer>("%SlotScroll");
        slot_grid = GetNode<GridContainer>("%SlotGrid");
        empty_state_label = GetNode<Label>("%EmptyStateLabel");
        item_icon = GetNode<TextureRect>("%ItemIcon");
        _selectedIconFrame = item_icon.GetParent<PanelContainer>();
        selected_name_label = GetNode<Label>("%SelectedNameLabel");
        status_label = GetNode<Label>("%StatusLabel");
        discard_one_button = GetNode<Button>("%DiscardOneButton");
        discard_all_button = GetNode<Button>("%DiscardAllButton");
        target_member_label = GetNode<Label>("%TargetMemberLabel");
        target_member_selector = GetNode<OptionButton>("%TargetMemberSelector");
        use_button = GetNode<Button>("%UseButton");
        equip_button = new Button
        {
            Name = "EquipButton",
            Text = "装备",
            CustomMinimumSize = new Vector2(92f, 38f),
            ThemeTypeVariation = "ChroniclePrimary",
            Visible = false,
            Disabled = true,
        };
        Node controlsContainer = use_button.GetParent();
        if (controlsContainer != null)
        {
            controlsContainer.AddChild(equip_button);
            controlsContainer.MoveChild(equip_button, use_button.GetIndex() + 1);
        }
        close_button = GetNode<Button>("%CloseButton");
        filter_all_button = GetNode<Button>("%FilterAllButton");
        filter_equipment_button = GetNode<Button>("%FilterEquipmentButton");
        filter_skill_book_button = GetNode<Button>("%FilterSkillBookButton");
        filter_other_button = GetNode<Button>("%FilterOtherButton");

        _configure_styles();

        hover_tooltip = new PartyWarehouseItemTooltipPanel
        {
            Name = "HoverTooltip",
            ZIndex = 50,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(hover_tooltip);

        Resized += _update_responsive_layout;
        slot_scroll.Resized += _on_slot_scroll_resized;
        filter_all_button.Pressed += _on_filter_all_pressed;
        filter_equipment_button.Pressed += _on_filter_equipment_pressed;
        filter_skill_book_button.Pressed += _on_filter_skill_book_pressed;
        filter_other_button.Pressed += _on_filter_other_pressed;
        discard_one_button.Pressed += _on_discard_one_button_pressed;
        discard_all_button.Pressed += _on_discard_all_button_pressed;
        target_member_selector.ItemSelected += _on_target_member_selected_long;
        use_button.Pressed += _on_use_button_pressed;
        equip_button.Pressed += _on_equip_button_pressed;
        close_button.Pressed += _close_window;

        HideWindow();
        _update_responsive_layout();
        base._Ready();
    }

    public override void _ExitTree()
    {
        ClearHover();
        _clear_slot_grid();
        Resized -= _update_responsive_layout;
        if (slot_scroll != null)
            slot_scroll.Resized -= _on_slot_scroll_resized;
        if (filter_all_button != null)
            filter_all_button.Pressed -= _on_filter_all_pressed;
        if (filter_equipment_button != null)
            filter_equipment_button.Pressed -= _on_filter_equipment_pressed;
        if (filter_skill_book_button != null)
            filter_skill_book_button.Pressed -= _on_filter_skill_book_pressed;
        if (filter_other_button != null)
            filter_other_button.Pressed -= _on_filter_other_pressed;
        if (discard_one_button != null)
            discard_one_button.Pressed -= _on_discard_one_button_pressed;
        if (discard_all_button != null)
            discard_all_button.Pressed -= _on_discard_all_button_pressed;
        if (target_member_selector != null)
            target_member_selector.ItemSelected -= _on_target_member_selected_long;
        if (use_button != null)
            use_button.Pressed -= _on_use_button_pressed;
        if (equip_button != null)
            equip_button.Pressed -= _on_equip_button_pressed;
        if (close_button != null)
            close_button.Pressed -= _close_window;
        if (item_icon != null)
            item_icon.Texture = null;
        base._ExitTree();
    }

    protected override void _on_modal_close_requested() => _close_window();

    internal void ShowWarehouse(WarehouseWindowData window_data)
    {
        if (window_data?.Snapshot == null || !window_data.Snapshot.Available)
        {
            HideWindow();
            return;
        }
        _windowData = window_data;
        Visible = true;
        _update_responsive_layout();
        RefreshView();
    }

    public void RefreshView()
    {
        ClearHover();
        title_label.Text = _windowData.Title;
        meta_label.Text = _windowData.Meta;
        summary_label.Text = _windowData.SummaryText;
        status_label.Text = _windowData.StatusText;
        _update_capacity_bar();
        _sync_filter_button_states();
        _rebuild_target_member_selector();
        _rebuild_slot_grid();
        _refresh_selected_summary();
        _refresh_controls();
    }

    public void HideWindow()
    {
        ClearHover();
        Visible = false;
        _windowData = WarehouseWindowData.Empty;
        _selectedItemId = "";
        _selectedInstanceId = "";
        _selectedEntryIndex = -1;
        _selectedTargetMemberId = "";
        _activeFilterKey = FilterAll;
        _clear_slot_grid();
        target_member_selector?.Clear();
        _sync_filter_button_states();
        if (summary_label != null)
            summary_label.Text = "";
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
        if (status_label != null)
            status_label.Text = "";
        if (empty_state_label != null)
            empty_state_label.Visible = false;
        if (equip_button != null)
        {
            equip_button.Visible = false;
            equip_button.Disabled = true;
        }
    }

    public PartyWarehouseSlotTile GetSlotTileForEntry(int entryIndex)
    {
        if (
            _slotTilesByEntryIndex.TryGetValue(entryIndex, out PartyWarehouseSlotTile tile)
            && tile != null
            && GodotObject.IsInstanceValid(tile)
        )
            return tile;
        return null;
    }

    public bool SelectEntry(int entryIndex)
    {
        if (entryIndex < 0 || entryIndex >= _entries.Count)
            return false;
        PartyWarehouseSlotTile nextTile = GetSlotTileForEntry(entryIndex);
        if (nextTile == null)
            return false;

        if (_selectedEntryIndex != entryIndex)
        {
            PartyWarehouseSlotTile previousTile = GetSlotTileForEntry(_selectedEntryIndex);
            previousTile?.SetSelected(false);
        }

        _selectedEntryIndex = entryIndex;
        WarehouseInventoryEntrySnapshot entry = _entries[entryIndex];
        _selectedItemId = _entry_item_id(entry);
        _selectedInstanceId = _entry_instance_id(entry);
        nextTile.SetSelected(true);
        _refresh_selected_summary();
        _refresh_controls();
        if (_hoveredTile != null && _hoveredEntryIndex == entryIndex)
            _show_hover_for_tile(_hoveredTile, _hoveredEntryIndex);
        return true;
    }

    public bool HoverEntry(int entryIndex)
    {
        PartyWarehouseSlotTile tile = GetSlotTileForEntry(entryIndex);
        if (tile == null || tile.IsEmpty || tile.Entry == null)
            return false;

        if (
            _hoveredTile != null
            && _hoveredTile != tile
            && GodotObject.IsInstanceValid(_hoveredTile)
        )
        {
            PartyWarehouseSlotTile previousTile = _hoveredTile;
            _hoveredTile = null;
            _hoveredEntryIndex = -1;
            if (previousTile.IsHovered)
                previousTile.TriggerUnhoverForTest();
        }

        if (!tile.IsHovered)
            tile.TriggerHoverForTest();
        if (
            _hoveredTile != tile
            || _hoveredEntryIndex != entryIndex
            || hover_tooltip == null
            || !hover_tooltip.Visible
        )
            _show_hover_for_tile(tile, entryIndex);
        return true;
    }

    public void ClearHover()
    {
        PartyWarehouseSlotTile previousTile = _hoveredTile;
        _hoveredTile = null;
        _hoveredEntryIndex = -1;
        if (
            previousTile != null
            && GodotObject.IsInstanceValid(previousTile)
            && previousTile.IsHovered
        )
            previousTile.TriggerUnhoverForTest();
        hover_tooltip?.HideTooltip();
    }

    public void SetCategoryFilter(string filterKey)
    {
        string normalized = _normalize_filter_key(filterKey);
        if (_activeFilterKey == normalized)
        {
            _sync_filter_button_states();
            return;
        }
        _activeFilterKey = normalized;
        ClearHover();
        _sync_filter_button_states();
        _rebuild_slot_grid();
        _refresh_selected_summary();
        _refresh_controls();
    }

    private IReadOnlyList<WarehouseInventoryEntrySnapshot> _entries => _windowData.Snapshot.Entries;

    private IReadOnlyList<WarehouseTargetMemberSnapshot> _target_members =>
        _windowData.Snapshot.TargetMembers;

    // Only equipment entries carry an instance identity; stack entries submit an empty
    // instance id so the runtime keeps resolving them by item id alone.
    private static StringName _entry_instance_id(WarehouseInventoryEntrySnapshot entry) =>
        entry != null && entry.HasEquipmentInstance ? entry.InstanceId ?? "" : "";

    private static StringName _entry_item_id(WarehouseInventoryEntrySnapshot entry) =>
        entry?.ItemId ?? "";

    private static string _normalize_filter_key(string filterKey) =>
        filterKey switch
        {
            FilterEquipment => FilterEquipment,
            FilterSkillBook => FilterSkillBook,
            FilterOther => FilterOther,
            _ => FilterAll,
        };

    private static bool _is_equipment_entry(WarehouseInventoryEntrySnapshot entry) =>
        entry != null
        && (
            entry.HasEquipmentInstance
            || entry.StorageMode == (StringName)"instance"
            || entry.ItemCategory == (StringName)"equipment"
        );

    private static bool _matches_filter(WarehouseInventoryEntrySnapshot entry, string filterKey)
    {
        if (entry == null)
            return false;
        return filterKey switch
        {
            FilterEquipment => _is_equipment_entry(entry),
            FilterSkillBook => entry.IsSkillBook,
            FilterOther => !_is_equipment_entry(entry) && !entry.IsSkillBook,
            _ => true,
        };
    }

    private void _configure_styles()
    {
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
        ItemUiStyleFactory.ApplyFilterPillButtonStyles(_filter_buttons());
    }

    private IEnumerable<Button> _filter_buttons()
    {
        if (filter_all_button != null)
            yield return filter_all_button;
        if (filter_equipment_button != null)
            yield return filter_equipment_button;
        if (filter_skill_book_button != null)
            yield return filter_skill_book_button;
        if (filter_other_button != null)
            yield return filter_other_button;
    }

    private void _sync_filter_button_states()
    {
        filter_all_button?.SetPressedNoSignal(_activeFilterKey == FilterAll);
        filter_equipment_button?.SetPressedNoSignal(_activeFilterKey == FilterEquipment);
        filter_skill_book_button?.SetPressedNoSignal(_activeFilterKey == FilterSkillBook);
        filter_other_button?.SetPressedNoSignal(_activeFilterKey == FilterOther);
    }

    private void _update_capacity_bar()
    {
        WarehouseWindowSnapshot snapshot = _windowData.Snapshot;
        int totalCapacity = Math.Max(1, snapshot.TotalCapacity);
        capacity_bar.MaxValue = totalCapacity;
        capacity_bar.Value = Math.Clamp(snapshot.UsedSlots, 0, totalCapacity);
        bool isOverCapacity = snapshot.IsOverCapacity || snapshot.UsedSlots > snapshot.TotalCapacity;
        capacity_bar.AddThemeStyleboxOverride(
            "fill",
            isOverCapacity ? _capacityFillOverStyle : _capacityFillNormalStyle
        );
        summary_label.AddThemeColorOverride(
            "font_color",
            isOverCapacity
                ? ItemUiStyleFactory.SummaryDangerColor
                : ItemUiStyleFactory.SummaryNormalColor
        );
    }

    private int _compute_grid_columns() =>
        ItemUiStyleFactory.ComputeGridColumns(
            slot_scroll?.Size.X ?? 0f,
            PartyWarehouseSlotTile.TileSize,
            GridCellSeparation,
            MinGridColumns,
            DefaultGridColumns,
            ScrollbarReserveWidth
        );

    private void _clear_slot_grid()
    {
        foreach (PartyWarehouseSlotTile tile in _slotTiles)
        {
            if (tile == null || !GodotObject.IsInstanceValid(tile))
                continue;
            tile.SlotClicked -= _on_slot_clicked;
            tile.SlotHovered -= _on_slot_hovered;
            tile.SlotUnhovered -= _on_slot_unhovered;
            tile.QueueFree();
            if (tile.GetParent() == slot_grid)
                slot_grid.RemoveChild(tile);
        }
        _slotTiles.Clear();
        _slotTilesByEntryIndex.Clear();
        OccupiedSlotCount = 0;
        TotalSlotCount = 0;
    }

    private void _rebuild_slot_grid()
    {
        _clear_slot_grid();
        if (slot_grid == null)
            return;

        slot_grid.Columns = _compute_grid_columns();

        var filteredIndices = new List<int>(_entries.Count);
        for (int index = 0; index < _entries.Count; index++)
        {
            if (_matches_filter(_entries[index], _activeFilterKey))
                filteredIndices.Add(index);
        }

        _resolve_selection_for_filtered_entries(filteredIndices);

        foreach (int entryIndex in filteredIndices)
        {
            WarehouseInventoryEntrySnapshot entry = _entries[entryIndex];
            Texture2D iconTexture = _load_icon_texture(entry.Icon);
            bool isSelected = entryIndex == _selectedEntryIndex;
            PartyWarehouseSlotTile tile = PartyWarehouseSlotTile.CreateOccupied(
                entryIndex,
                entry,
                iconTexture,
                isSelected
            );
            tile.SlotClicked += _on_slot_clicked;
            tile.SlotHovered += _on_slot_hovered;
            tile.SlotUnhovered += _on_slot_unhovered;
            slot_grid.AddChild(tile);
            _slotTiles.Add(tile);
            _slotTilesByEntryIndex[entryIndex] = tile;
        }

        OccupiedSlotCount = filteredIndices.Count;
        int totalSlots = OccupiedSlotCount;
        if (_activeFilterKey == FilterAll)
        {
            int capacityTarget = _windowData.Snapshot.TotalCapacity > 0
                ? Math.Min(_windowData.Snapshot.TotalCapacity, MaxRenderedSlots)
                : 0;
            totalSlots = Math.Max(OccupiedSlotCount, capacityTarget);
            int emptyCount = totalSlots - OccupiedSlotCount;
            for (int i = 0; i < emptyCount; i++)
            {
                PartyWarehouseSlotTile emptyTile = PartyWarehouseSlotTile.CreateEmpty();
                slot_grid.AddChild(emptyTile);
                _slotTiles.Add(emptyTile);
            }
        }
        TotalSlotCount = totalSlots;

        if (empty_state_label != null)
        {
            if (OccupiedSlotCount == 0)
            {
                empty_state_label.Text = _entries.Count == 0
                    ? "仓库当前为空。"
                    : "当前分类暂无物品。";
                empty_state_label.Visible = true;
            }
            else
            {
                empty_state_label.Visible = false;
            }
        }
    }

    private void _resolve_selection_for_filtered_entries(IReadOnlyList<int> filteredIndices)
    {
        if (filteredIndices.Count == 0)
        {
            _selectedItemId = "";
            _selectedInstanceId = "";
            _selectedEntryIndex = -1;
            return;
        }

        int targetIndex = -1;
        if (_selectedItemId != (StringName)"")
        {
            foreach (int index in filteredIndices)
            {
                WarehouseInventoryEntrySnapshot entry = _entries[index];
                if (
                    _entry_item_id(entry) == _selectedItemId
                    && (
                        _selectedInstanceId == (StringName)""
                        || _entry_instance_id(entry) == _selectedInstanceId
                    )
                )
                {
                    targetIndex = index;
                    break;
                }
            }
        }
        if (targetIndex < 0 && _selectedEntryIndex >= 0)
        {
            foreach (int index in filteredIndices)
            {
                if (index == _selectedEntryIndex)
                {
                    targetIndex = index;
                    break;
                }
            }
        }
        if (targetIndex < 0)
            targetIndex = filteredIndices[0];

        _selectedEntryIndex = targetIndex;
        WarehouseInventoryEntrySnapshot selectedEntry = _entries[targetIndex];
        _selectedItemId = _entry_item_id(selectedEntry);
        _selectedInstanceId = _entry_instance_id(selectedEntry);
    }

    private void _rebuild_target_member_selector()
    {
        if (_target_members.Count == 0)
        {
            target_member_selector.Clear();
            _selectedTargetMemberId = "";
            return;
        }

        if (
            _selectedTargetMemberId == (StringName)""
            || !_has_target_member(_selectedTargetMemberId)
        )
            _selectedTargetMemberId = _resolve_default_target_member_id();

        var options = new List<(StringName Id, string Label)>();
        foreach (WarehouseTargetMemberSnapshot member in _target_members)
            options.Add((member.MemberId, member.DisplayName));
        UiOptionButtonUtils.Populate(target_member_selector, options, _selectedTargetMemberId);
    }

    private void _refresh_selected_summary()
    {
        WarehouseInventoryEntrySnapshot entry = _get_selected_entry_data();
        if (entry == null)
        {
            item_icon.Texture = null;
            if (_selectedIconFrame != null)
                _selectedIconFrame.Visible = false;
            selected_name_label.Text = _entries.Count == 0
                ? "仓库当前为空"
                : "当前分类暂无可选物品";
            selected_name_label.AddThemeColorOverride(
                "font_color",
                ItemUiStyleFactory.SelectedNameMutedColor
            );
            return;
        }

        PartyWarehouseSlotTile selectedTile = GetSlotTileForEntry(_selectedEntryIndex);
        Texture2D iconTexture = selectedTile != null
            ? selectedTile.IconTexture
            : _load_icon_texture(entry.Icon);
        item_icon.Texture = iconTexture;
        if (_selectedIconFrame != null)
            _selectedIconFrame.Visible = iconTexture != null;

        Color accent = PartyWarehouseSlotTile.GetEntryAccentColor(entry);
        if (_selectedIconFrameStyle != null)
            _selectedIconFrameStyle.BorderColor = accent;

        string categoryTag = _format_selected_tag(entry);
        selected_name_label.Text = string.IsNullOrEmpty(categoryTag)
            ? entry.DisplayName
            : $"{entry.DisplayName}  ·  {categoryTag}";
        selected_name_label.AddThemeColorOverride(
            "font_color",
            ItemUiStyleFactory.SelectedNameIvoryColor.Lerp(accent, 0.28f)
        );
    }

    private static string _format_selected_tag(WarehouseInventoryEntrySnapshot entry)
    {
        string categoryName = PartyWarehouseSlotTile.GetCategoryDisplayName(entry);
        string baseTag;
        if (entry.HasEquipmentInstance || entry.StorageMode == (StringName)"instance")
        {
            string rarityName = PartyWarehouseSlotTile.GetRarityDisplayName(entry.Rarity);
            baseTag = $"{rarityName}{categoryName}";
        }
        else if (entry.IsSkillBook)
        {
            baseTag = entry.Quantity > 1 ? $"技能书 x{entry.Quantity}" : "技能书";
        }
        else
        {
            baseTag = entry.IsStackable || entry.Quantity > 1
                ? $"{categoryName} x{entry.Quantity}"
                : categoryName;
        }
        return entry.IsWorldUnique ? $"世界唯一 · {baseTag}" : baseTag;
    }

    private void _refresh_controls()
    {
        WarehouseInventoryEntrySnapshot selectedEntry = _get_selected_entry_data();
        bool hasSelection = selectedEntry != null;
        bool isStackEntry = hasSelection && selectedEntry.StorageMode == (StringName)"stack";
        bool isEquipmentEntry =
            hasSelection
            && (
                selectedEntry.HasEquipmentInstance
                || selectedEntry.StorageMode == (StringName)"instance"
            );
        bool isUsableItem = _selected_entry_is_usable_item();
        bool showTargetMember = isUsableItem || isEquipmentEntry;
        bool canUseSelectedItem = _can_use_selected_item();
        bool canEquipSelectedItem = _can_equip_selected_item();
        discard_one_button.Text = isEquipmentEntry ? "丢弃此装备" : "丢弃 1 件";
        discard_one_button.Disabled = !hasSelection;
        discard_all_button.Visible = isStackEntry;
        discard_all_button.Disabled = !isStackEntry;
        target_member_label.Visible = showTargetMember;
        target_member_selector.Visible = showTargetMember;
        target_member_selector.Disabled = !showTargetMember || _target_members.Count == 0;
        use_button.Visible = isUsableItem;
        use_button.Disabled = !canUseSelectedItem;
        if (equip_button != null)
        {
            equip_button.Visible = isEquipmentEntry;
            equip_button.Disabled = !canEquipSelectedItem;
        }
    }

    private void _show_hover_for_tile(PartyWarehouseSlotTile tile, int entryIndex)
    {
        if (
            tile == null
            || !GodotObject.IsInstanceValid(tile)
            || tile.IsEmpty
            || tile.Entry == null
            || hover_tooltip == null
        )
            return;

        _hoveredTile = tile;
        _hoveredEntryIndex = entryIndex;
        string targetMemberName = _get_target_member_display_name(_selectedTargetMemberId);
        hover_tooltip.ShowEntry(
            tile.Entry,
            tile.IconTexture,
            targetMemberName,
            tile.GetGlobalRect(),
            GetViewportRect().Size
        );
    }

    private WarehouseInventoryEntrySnapshot _get_selected_entry_data()
    {
        if (_selectedEntryIndex < 0 || _selectedEntryIndex >= _entries.Count)
            return null;
        return _entries[_selectedEntryIndex];
    }

    private StringName _resolve_default_target_member_id()
    {
        StringName defaultTargetMemberId = _windowData.Snapshot.DefaultTargetMemberId ?? "";
        if (
            defaultTargetMemberId != (StringName)""
            && _has_target_member(defaultTargetMemberId)
        )
            return defaultTargetMemberId;
        if (_target_members.Count == 0)
            return "";
        return _target_members[0].MemberId;
    }

    private bool _has_target_member(StringName member_id)
    {
        foreach (WarehouseTargetMemberSnapshot member in _target_members)
        {
            if (member.MemberId == member_id)
                return true;
        }
        return false;
    }

    private string _get_target_member_display_name(StringName member_id)
    {
        foreach (WarehouseTargetMemberSnapshot member in _target_members)
        {
            if (member.MemberId == member_id)
                return member.DisplayName;
        }
        return "";
    }

    private bool _selected_entry_is_usable_item()
    {
        WarehouseInventoryEntrySnapshot entry = _get_selected_entry_data();
        return entry != null && (entry.IsSkillBook || entry.IsPracticeAffixScroll);
    }

    private bool _can_use_selected_item() =>
        _selected_entry_is_usable_item()
        && _selectedTargetMemberId != (StringName)""
        && _has_target_member(_selectedTargetMemberId);

    private bool _selected_entry_is_equipment_instance()
    {
        WarehouseInventoryEntrySnapshot selectedEntry = _get_selected_entry_data();
        return selectedEntry != null
            && (
                selectedEntry.HasEquipmentInstance
                || selectedEntry.StorageMode == (StringName)"instance"
            );
    }

    private bool _can_equip_selected_item() =>
        _selected_entry_is_equipment_instance()
        && _selectedItemId != (StringName)""
        && _selectedInstanceId != (StringName)""
        && _selectedTargetMemberId != (StringName)""
        && _has_target_member(_selectedTargetMemberId);

    private Texture2D _load_icon_texture(string icon_asset_id) =>
        ItemUiStyleFactory.LoadItemIconTexture(this, icon_asset_id);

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
            PanelViewportRatio,
            ViewportSafeMargin
        );

        _on_slot_scroll_resized();
        if (
            _hoveredTile != null
            && GodotObject.IsInstanceValid(_hoveredTile)
            && hover_tooltip != null
            && hover_tooltip.Visible
            && _hoveredEntryIndex >= 0
        )
            _show_hover_for_tile(_hoveredTile, _hoveredEntryIndex);
    }

    private void _on_slot_scroll_resized()
    {
        if (slot_grid == null)
            return;
        int columns = _compute_grid_columns();
        if (slot_grid.Columns != columns)
            slot_grid.Columns = columns;
    }

    private void _on_slot_clicked(int entryIndex) => SelectEntry(entryIndex);

    private void _on_slot_hovered(PartyWarehouseSlotTile tile, int entryIndex)
    {
        if (
            _hoveredTile != null
            && _hoveredTile != tile
            && GodotObject.IsInstanceValid(_hoveredTile)
        )
        {
            PartyWarehouseSlotTile previousTile = _hoveredTile;
            _hoveredTile = null;
            _hoveredEntryIndex = -1;
            if (previousTile.IsHovered)
                previousTile.TriggerUnhoverForTest();
        }
        _show_hover_for_tile(tile, entryIndex);
    }

    private void _on_slot_unhovered(PartyWarehouseSlotTile tile, int entryIndex)
    {
        if (_hoveredTile != tile && _hoveredEntryIndex != entryIndex)
            return;
        _hoveredTile = null;
        _hoveredEntryIndex = -1;
        hover_tooltip?.HideTooltip();
    }

    private void _on_filter_all_pressed() => SetCategoryFilter(FilterAll);

    private void _on_filter_equipment_pressed() => SetCategoryFilter(FilterEquipment);

    private void _on_filter_skill_book_pressed() => SetCategoryFilter(FilterSkillBook);

    private void _on_filter_other_pressed() => SetCategoryFilter(FilterOther);

    private void _on_target_member_selected_long(long index) =>
        _on_target_member_selected((int)index);

    private void _on_target_member_selected(int index)
    {
        _selectedTargetMemberId = UiOptionButtonUtils.GetIdAt(target_member_selector, index);
        _refresh_selected_summary();
        _refresh_controls();
        if (
            _hoveredTile != null
            && GodotObject.IsInstanceValid(_hoveredTile)
            && _hoveredEntryIndex >= 0
        )
            _show_hover_for_tile(_hoveredTile, _hoveredEntryIndex);
    }

    private void _on_discard_one_button_pressed()
    {
        if (_selectedItemId == (StringName)"")
            return;
        EmitSignal(SignalName.discard_one_requested, _selectedItemId, _selectedInstanceId);
    }

    private void _on_discard_all_button_pressed()
    {
        WarehouseInventoryEntrySnapshot selectedEntry = _get_selected_entry_data();
        if (
            _selectedItemId == (StringName)""
            || selectedEntry == null
            || selectedEntry.StorageMode != (StringName)"stack"
        )
            return;
        EmitSignal(SignalName.discard_all_requested, _selectedItemId);
    }

    private void _on_use_button_pressed()
    {
        if (!_can_use_selected_item())
            return;
        EmitSignal(SignalName.use_requested, _selectedItemId, _selectedTargetMemberId);
    }

    private void _on_equip_button_pressed()
    {
        if (!_can_equip_selected_item())
            return;
        EmitSignal(
            SignalName.equip_requested,
            _selectedItemId,
            _selectedInstanceId,
            _selectedTargetMemberId
        );
    }

    private void _close_window()
    {
        if (!Visible)
            return;
        HideWindow();
        EmitSignal(SignalName.closed);
    }
}
