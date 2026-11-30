using System;
using System.Collections.Generic;
using Godot;

[GlobalClass]
public partial class ShopWindow : ModalWindowShell
{
    public const string FilterAll = "all";
    public const string FilterEquipment = "equipment";
    public const string FilterSkillBook = "skill_book";
    public const string FilterOther = "other";

    private const int ShopMinGridColumns = 3;
    private const int ShopDefaultGridColumns = 5;
    private const int ShopGridCellSeparation = 10;

    private static readonly Vector2 DefaultNonShopPanelSize = new(900f, 620f);
    private static readonly Vector2 ShopMinPanelSize = new(1040f, 636f);
    private static readonly Vector2 ShopMaxPanelSize = new(1680f, 940f);

    private static readonly Color BuyPriceAffordableColor = new("e8cc86");
    private static readonly Color BuyPriceDisabledColor = new("d97668");
    private static readonly Color SellPriceGainColor = new("a8d9a0");
    private static readonly Color ShopStatusMutedColor = new(0.69f, 0.68f, 0.62f, 1f);

    [Export]
    public Texture2D EmptyItemIcon { get; set; }

    // Panel-specific typed submissions. The window never assembles a property bag for the
    // runtime to re-parse: it only reports which stable id the player picked.
    internal event Action<SettlementShopActionRequest> ShopActionRequested;
    internal event Action<ForgeActionRequest> ForgeActionRequested;
    internal event Action<SettlementStagecoachActionRequest> StagecoachActionRequested;
    internal event Action<SettlementRecruitmentActionRequest> RecruitmentActionRequested;

    [Signal]
    public delegate void closedEventHandler();

    public ColorRect shade;
    public PanelContainer panel;
    public Label title_label;
    public Label meta_label;
    public Label entry_title_label;
    public Label summary_label;
    public Label summary_title_label;
    public ItemList entry_list;
    public RichTextLabel details_label;
    public Label state_label;
    public Label state_title_label;
    public Label cost_label;
    public Label cost_title_label;
    public Label details_title_label;
    public OptionButton member_selector;
    public Label member_title_label;
    public Label member_state_label;
    public Button confirm_button;
    public Button cancel_button;
    public Button close_button;

    // BG3-style Settlement Shop mode controls (only active for SettlementPanelKind.Shop).
    public Control legacy_body;
    public Control shop_mode_body;
    public Button shop_filter_all_button;
    public Button shop_filter_equipment_button;
    public Button shop_filter_skill_book_button;
    public Button shop_filter_other_button;
    public Label shop_gold_label;
    public Control shop_member_box;
    public Label shop_member_title_label;
    public OptionButton shop_member_selector;
    public Label shop_buy_section_label;
    public PanelContainer shop_buy_frame;
    public ScrollContainer shop_buy_scroll;
    public GridContainer shop_buy_grid;
    public Label shop_buy_empty_label;
    public Label shop_sell_section_label;
    public PanelContainer shop_sell_frame;
    public ScrollContainer shop_sell_scroll;
    public GridContainer shop_sell_grid;
    public Label shop_sell_empty_label;
    public PanelContainer shop_action_dock;
    public PanelContainer shop_selected_icon_frame;
    public TextureRect shop_selected_icon;
    public Label shop_selected_name_label;
    public Label shop_selected_status_label;
    public ItemTooltipPanel hover_tooltip;

    public bool IsShopGridMode => _isShopGridMode;
    public int ShopBuyTileCount => _shopBuyTileCount;
    public int ShopSellTileCount => _shopSellTileCount;
    public int SelectedEntryIndex => _selectedEntryIndex;
    public int HoveredShopEntryIndex => _hoveredShopEntryIndex;
    public string ActiveShopFilterKey => _activeShopFilterKey;

    private readonly List<ItemSlotTile> _shopTiles = new();
    private readonly Dictionary<int, ItemSlotTile> _shopTilesByEntryIndex = new();

    private SettlementServiceWindowData _windowData = SettlementServiceWindowData.Empty;
    private int _selectedEntryIndex = -1;
    private StringName _selectedMemberId = "";
    private bool _isShowingConfirmation = false;
    private bool _isShopGridMode = false;
    private string _activeShopFilterKey = FilterAll;
    private int _shopBuyTileCount = 0;
    private int _shopSellTileCount = 0;
    private ItemSlotTile _hoveredShopTile;
    private int _hoveredShopEntryIndex = -1;
    private StyleBoxFlat _shopSelectedIconFrameStyle;

    private readonly record struct ResolvedShopFacts(
        bool IsSell,
        int Quantity,
        StringName ItemCategory,
        bool IsEquipment,
        bool IsSkillBook,
        StringName GrantedSkillId,
        string GrantedSkillName,
        bool IsStackable,
        int StackLimit,
        int UnitPrice,
        int Rarity,
        int CurrentDurability,
        bool HasEquipmentInstance,
        bool IsWorldUnique
    );

    public override void _Ready()
    {
        shade = GetNode<ColorRect>("Shade");
        panel = GetNode<PanelContainer>("CenterContainer/Panel");
        title_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Header/HeaderText/TitleLabel"
        );
        meta_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Header/HeaderText/MetaLabel"
        );
        legacy_body = GetNode<Control>("CenterContainer/Panel/MarginContainer/Content/Body");
        entry_title_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/EntryColumn/EntryTitle"
        );
        summary_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/SummaryLabel"
        );
        summary_title_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/SummaryTitle"
        );
        entry_list = GetNode<ItemList>(
            "CenterContainer/Panel/MarginContainer/Content/Body/EntryColumn/EntryList"
        );
        UiListTheme.Apply(entry_list);
        details_label = GetNode<RichTextLabel>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/DetailsLabel"
        );
        state_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/StateLabel"
        );
        state_title_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/StateTitle"
        );
        cost_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/CostLabel"
        );
        cost_title_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/CostTitle"
        );
        details_title_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/DetailsTitle"
        );
        member_selector = GetNode<OptionButton>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/MemberSelector"
        );
        member_title_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/MemberTitle"
        );
        member_state_label = GetNode<Label>(
            "CenterContainer/Panel/MarginContainer/Content/Body/DetailsColumn/MemberStateLabel"
        );
        confirm_button = GetNode<Button>(
            "CenterContainer/Panel/MarginContainer/Content/Footer/ConfirmButton"
        );
        cancel_button = GetNode<Button>(
            "CenterContainer/Panel/MarginContainer/Content/Footer/CancelButton"
        );
        close_button = GetNode<Button>(
            "CenterContainer/Panel/MarginContainer/Content/Header/CloseButton"
        );

        shop_mode_body = GetNode<Control>("%ShopModeBody");
        shop_filter_all_button = GetNode<Button>("%ShopFilterAllButton");
        shop_filter_equipment_button = GetNode<Button>("%ShopFilterEquipmentButton");
        shop_filter_skill_book_button = GetNode<Button>("%ShopFilterSkillBookButton");
        shop_filter_other_button = GetNode<Button>("%ShopFilterOtherButton");
        shop_gold_label = GetNode<Label>("%ShopGoldLabel");
        shop_member_box = GetNode<Control>("%ShopMemberBox");
        shop_member_title_label = GetNode<Label>("%ShopMemberTitle");
        shop_member_selector = GetNode<OptionButton>("%ShopMemberSelector");
        shop_buy_section_label = GetNode<Label>("%ShopBuySectionLabel");
        shop_buy_frame = GetNode<PanelContainer>("%ShopBuyFrame");
        shop_buy_scroll = GetNode<ScrollContainer>("%ShopBuyScroll");
        shop_buy_grid = GetNode<GridContainer>("%ShopBuyGrid");
        shop_buy_empty_label = GetNode<Label>("%ShopBuyEmptyLabel");
        shop_sell_section_label = GetNode<Label>("%ShopSellSectionLabel");
        shop_sell_frame = GetNode<PanelContainer>("%ShopSellFrame");
        shop_sell_scroll = GetNode<ScrollContainer>("%ShopSellScroll");
        shop_sell_grid = GetNode<GridContainer>("%ShopSellGrid");
        shop_sell_empty_label = GetNode<Label>("%ShopSellEmptyLabel");
        shop_action_dock = GetNode<PanelContainer>("%ShopActionDock");
        shop_selected_icon_frame = GetNode<PanelContainer>("%ShopSelectedIconFrame");
        shop_selected_icon = GetNode<TextureRect>("%ShopSelectedIcon");
        shop_selected_name_label = GetNode<Label>("%ShopSelectedNameLabel");
        shop_selected_status_label = GetNode<Label>("%ShopSelectedStatusLabel");

        _configure_shop_styles();

        hover_tooltip = new ItemTooltipPanel
        {
            Name = "HoverTooltip",
            ZIndex = 50,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(hover_tooltip);

        Resized += _update_responsive_layout;
        shop_buy_scroll.Resized += _on_shop_scroll_resized;
        shop_sell_scroll.Resized += _on_shop_scroll_resized;
        shop_filter_all_button.Pressed += _on_shop_filter_all_pressed;
        shop_filter_equipment_button.Pressed += _on_shop_filter_equipment_pressed;
        shop_filter_skill_book_button.Pressed += _on_shop_filter_skill_book_pressed;
        shop_filter_other_button.Pressed += _on_shop_filter_other_pressed;
        shop_member_selector.ItemSelected += _on_shop_member_selected_long;
        entry_list.ItemSelected += _on_entry_selected_long;
        member_selector.ItemSelected += _on_member_selected_long;
        confirm_button.Pressed += _on_confirm_button_pressed;
        cancel_button.Pressed += _on_cancel_button_pressed;
        close_button.Pressed += _close_window;

        HideWindow();
        base._Ready();
    }

    public override void _ExitTree()
    {
        ClearShopHover();
        _clear_shop_grids();
        Resized -= _update_responsive_layout;
        if (shop_buy_scroll != null)
            shop_buy_scroll.Resized -= _on_shop_scroll_resized;
        if (shop_sell_scroll != null)
            shop_sell_scroll.Resized -= _on_shop_scroll_resized;
        if (shop_filter_all_button != null)
            shop_filter_all_button.Pressed -= _on_shop_filter_all_pressed;
        if (shop_filter_equipment_button != null)
            shop_filter_equipment_button.Pressed -= _on_shop_filter_equipment_pressed;
        if (shop_filter_skill_book_button != null)
            shop_filter_skill_book_button.Pressed -= _on_shop_filter_skill_book_pressed;
        if (shop_filter_other_button != null)
            shop_filter_other_button.Pressed -= _on_shop_filter_other_pressed;
        if (shop_member_selector != null)
            shop_member_selector.ItemSelected -= _on_shop_member_selected_long;
        if (entry_list != null)
            entry_list.ItemSelected -= _on_entry_selected_long;
        if (member_selector != null)
            member_selector.ItemSelected -= _on_member_selected_long;
        if (confirm_button != null)
            confirm_button.Pressed -= _on_confirm_button_pressed;
        if (cancel_button != null)
            cancel_button.Pressed -= _on_cancel_button_pressed;
        if (close_button != null)
            close_button.Pressed -= _close_window;
        if (shop_selected_icon != null)
            shop_selected_icon.Texture = null;
        base._ExitTree();
    }

    protected override void _on_modal_close_requested() => _on_cancel_button_pressed();

    internal void ShowShop(SettlementServiceWindowData window_data)
    {
        if (window_data == null || !window_data.IsValid)
        {
            HideWindow();
            return;
        }

        ClearShopHover();
        _windowData = window_data;
        _isShopGridMode = _windowData.PanelKind == SettlementPanelKind.Shop;
        _activeShopFilterKey = FilterAll;
        _selectedEntryIndex = -1;
        _selectedMemberId = _resolve_default_member_id();
        Visible = true;
        _apply_panel_mode_visibility();
        _update_responsive_layout();
        RefreshView();
    }

    internal void ShowStagecoach(SettlementServiceWindowData window_data)
    {
        if (window_data == null || window_data.PanelKind != SettlementPanelKind.Stagecoach)
        {
            HideWindow();
            return;
        }
        ShowShop(window_data);
    }

    public void HideWindow()
    {
        ClearShopHover();
        _clear_shop_grids();
        Visible = false;
        _isShowingConfirmation = false;
        _isShopGridMode = false;
        _activeShopFilterKey = FilterAll;
        _windowData = SettlementServiceWindowData.Empty;
        _selectedEntryIndex = -1;
        _selectedMemberId = "";

        _apply_panel_mode_visibility();
        if (panel != null)
        {
            panel.CustomMinimumSize = DefaultNonShopPanelSize;
            panel.ResetSize();
        }

        if (title_label != null)
            title_label.Text = "";
        if (meta_label != null)
            meta_label.Text = "";
        if (entry_title_label != null)
            entry_title_label.Text = "";
        if (summary_title_label != null)
            summary_title_label.Text = "";
        if (state_title_label != null)
            state_title_label.Text = "";
        if (cost_title_label != null)
            cost_title_label.Text = "";
        if (details_title_label != null)
            details_title_label.Text = "";
        if (member_title_label != null)
            member_title_label.Text = "";
        entry_list?.Clear();
        member_selector?.Clear();
        shop_member_selector?.Clear();
        if (shop_member_box != null)
            shop_member_box.Visible = false;
        if (summary_label != null)
            summary_label.Text = "";
        if (details_label != null)
            details_label.Text = "";
        if (state_label != null)
            state_label.Text = "";
        if (cost_label != null)
            cost_label.Text = "";
        if (member_state_label != null)
            member_state_label.Text = "";
        if (shop_gold_label != null)
            shop_gold_label.Text = "";
        if (shop_selected_icon != null)
            shop_selected_icon.Texture = null;
        if (shop_selected_icon_frame != null)
            shop_selected_icon_frame.Visible = false;
        if (shop_selected_name_label != null)
            shop_selected_name_label.Text = "";
        if (shop_selected_status_label != null)
            shop_selected_status_label.Text = "";
        if (shop_buy_empty_label != null)
            shop_buy_empty_label.Visible = false;
        if (shop_sell_empty_label != null)
            shop_sell_empty_label.Visible = false;
        _sync_shop_filter_button_states();
        if (confirm_button != null)
        {
            confirm_button.Text = "";
            confirm_button.Disabled = true;
        }
        if (cancel_button != null)
            cancel_button.Text = "";
    }

    public void RefreshView()
    {
        ClearShopHover();
        title_label.Text = _windowData.Title;
        meta_label.Text = _build_meta_text();
        summary_label.Text = _windowData.SummaryText;
        _apply_section_titles();
        _apply_panel_mode_visibility();
        _build_member_selector();

        if (_isShopGridMode)
        {
            entry_list.Clear();
            if (shop_gold_label != null)
                shop_gold_label.Text = _windowData.SummaryText;
            _sync_shop_filter_button_states();
            _rebuild_shop_grids();
            _refresh_member_state();
            _refresh_details();
            _refresh_shop_selected_summary();
            _refresh_controls();
        }
        else
        {
            _clear_shop_grids();
            if (shop_selected_icon != null)
                shop_selected_icon.Texture = null;
            if (shop_selected_icon_frame != null)
                shop_selected_icon_frame.Visible = false;
            _rebuild_entry_list();
            _select_entry(_selectedEntryIndex >= 0 ? _selectedEntryIndex : 0);
            _refresh_member_state();
            _refresh_details();
            _refresh_controls();
        }

        if (_windowData.Confirmation != null)
            _show_confirmation_panel();
        else
            _hide_confirmation_panel();
    }

    public ItemSlotTile GetShopSlotTileForEntry(int entryIndex)
    {
        if (
            _shopTilesByEntryIndex.TryGetValue(entryIndex, out ItemSlotTile tile)
            && tile != null
            && GodotObject.IsInstanceValid(tile)
        )
            return tile;
        return null;
    }

    public bool SelectShopEntry(int entryIndex)
    {
        if (!_isShopGridMode || entryIndex < 0 || entryIndex >= _windowData.Entries.Count)
            return false;
        ItemSlotTile nextTile = GetShopSlotTileForEntry(entryIndex);
        if (nextTile == null)
            return false;

        if (_selectedEntryIndex != entryIndex)
        {
            ItemSlotTile previousTile = GetShopSlotTileForEntry(_selectedEntryIndex);
            previousTile?.SetSelected(false);
        }

        _selectedEntryIndex = entryIndex;
        nextTile.SetSelected(true);
        _refresh_details();
        _refresh_shop_selected_summary();
        _refresh_controls();
        if (_hoveredShopTile != null && _hoveredShopEntryIndex == entryIndex)
            _show_shop_hover_for_tile(_hoveredShopTile, _hoveredShopEntryIndex);
        return true;
    }

    public bool HoverShopEntry(int entryIndex)
    {
        if (!_isShopGridMode)
            return false;
        ItemSlotTile tile = GetShopSlotTileForEntry(entryIndex);
        if (tile == null || tile.IsEmpty)
            return false;

        if (
            _hoveredShopTile != null
            && _hoveredShopTile != tile
            && GodotObject.IsInstanceValid(_hoveredShopTile)
        )
        {
            ItemSlotTile previousTile = _hoveredShopTile;
            _hoveredShopTile = null;
            _hoveredShopEntryIndex = -1;
            if (previousTile.IsHovered)
                previousTile.TriggerUnhoverForTest();
        }

        if (!tile.IsHovered)
            tile.TriggerHoverForTest();
        if (
            _hoveredShopTile != tile
            || _hoveredShopEntryIndex != entryIndex
            || hover_tooltip == null
            || !hover_tooltip.Visible
        )
            _show_shop_hover_for_tile(tile, entryIndex);
        return true;
    }

    public void ClearShopHover()
    {
        ItemSlotTile previousTile = _hoveredShopTile;
        _hoveredShopTile = null;
        _hoveredShopEntryIndex = -1;
        if (
            previousTile != null
            && GodotObject.IsInstanceValid(previousTile)
            && previousTile.IsHovered
        )
            previousTile.TriggerUnhoverForTest();
        hover_tooltip?.HideTooltip();
    }

    public void SetShopCategoryFilter(string filterKey)
    {
        string normalized = _normalize_filter_key(filterKey);
        if (!_isShopGridMode)
        {
            _activeShopFilterKey = normalized;
            _sync_shop_filter_button_states();
            return;
        }
        if (_activeShopFilterKey == normalized)
        {
            _sync_shop_filter_button_states();
            return;
        }
        _activeShopFilterKey = normalized;
        ClearShopHover();
        _sync_shop_filter_button_states();
        _rebuild_shop_grids();
        _refresh_details();
        _refresh_shop_selected_summary();
        _refresh_controls();
    }

    private void _configure_shop_styles()
    {
        shop_buy_frame?.AddThemeStyleboxOverride("panel", ItemUiStyleFactory.CreateGridFrameStyle());
        shop_sell_frame?.AddThemeStyleboxOverride("panel", ItemUiStyleFactory.CreateGridFrameStyle());
        shop_action_dock?.AddThemeStyleboxOverride("panel", ItemUiStyleFactory.CreateActionDockStyle());
        if (shop_selected_icon_frame != null)
        {
            _shopSelectedIconFrameStyle = ItemUiStyleFactory.CreateSelectedIconFrameStyle();
            shop_selected_icon_frame.AddThemeStyleboxOverride("panel", _shopSelectedIconFrameStyle);
        }
        ItemUiStyleFactory.ApplyFilterPillButtonStyles(_shop_filter_buttons());
    }

    private IEnumerable<Button> _shop_filter_buttons()
    {
        if (shop_filter_all_button != null)
            yield return shop_filter_all_button;
        if (shop_filter_equipment_button != null)
            yield return shop_filter_equipment_button;
        if (shop_filter_skill_book_button != null)
            yield return shop_filter_skill_book_button;
        if (shop_filter_other_button != null)
            yield return shop_filter_other_button;
    }

    private void _sync_shop_filter_button_states()
    {
        shop_filter_all_button?.SetPressedNoSignal(_activeShopFilterKey == FilterAll);
        shop_filter_equipment_button?.SetPressedNoSignal(_activeShopFilterKey == FilterEquipment);
        shop_filter_skill_book_button?.SetPressedNoSignal(_activeShopFilterKey == FilterSkillBook);
        shop_filter_other_button?.SetPressedNoSignal(_activeShopFilterKey == FilterOther);
    }

    private void _apply_panel_mode_visibility()
    {
        if (legacy_body != null)
            legacy_body.Visible = !_isShopGridMode;
        if (shop_mode_body != null)
            shop_mode_body.Visible = _isShopGridMode;
    }

    private void _update_responsive_layout()
    {
        if (panel == null)
            return;

        if (!_isShopGridMode)
        {
            panel.CustomMinimumSize = DefaultNonShopPanelSize;
            panel.ResetSize();
            return;
        }

        Vector2 viewportSize = Size.X > 0f && Size.Y > 0f ? Size : GetViewportRect().Size;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            return;

        panel.CustomMinimumSize = ItemUiStyleFactory.ComputeResponsivePanelSize(
            viewportSize,
            ShopMinPanelSize,
            ShopMaxPanelSize
        );
        _on_shop_scroll_resized();
        if (
            _hoveredShopTile != null
            && GodotObject.IsInstanceValid(_hoveredShopTile)
            && hover_tooltip != null
            && hover_tooltip.Visible
            && _hoveredShopEntryIndex >= 0
        )
            _show_shop_hover_for_tile(_hoveredShopTile, _hoveredShopEntryIndex);
    }

    private void _on_shop_scroll_resized()
    {
        if (!_isShopGridMode)
            return;
        if (shop_buy_grid != null && shop_buy_scroll != null)
        {
            int buyColumns = ItemUiStyleFactory.ComputeGridColumns(
                shop_buy_scroll.Size.X,
                ItemSlotTile.TileSize,
                ShopGridCellSeparation,
                ShopMinGridColumns,
                ShopDefaultGridColumns
            );
            if (shop_buy_grid.Columns != buyColumns)
                shop_buy_grid.Columns = buyColumns;
        }
        if (shop_sell_grid != null && shop_sell_scroll != null)
        {
            int sellColumns = ItemUiStyleFactory.ComputeGridColumns(
                shop_sell_scroll.Size.X,
                ItemSlotTile.TileSize,
                ShopGridCellSeparation,
                ShopMinGridColumns,
                ShopDefaultGridColumns
            );
            if (shop_sell_grid.Columns != sellColumns)
                shop_sell_grid.Columns = sellColumns;
        }
    }

    private void _clear_shop_grids()
    {
        foreach (ItemSlotTile tile in _shopTiles)
        {
            if (tile == null || !GodotObject.IsInstanceValid(tile))
                continue;
            tile.SlotClicked -= _on_shop_slot_clicked;
            tile.SlotHovered -= _on_shop_slot_hovered;
            tile.SlotUnhovered -= _on_shop_slot_unhovered;
            Node parent = tile.GetParent();
            if (parent == shop_buy_grid || parent == shop_sell_grid)
                parent.RemoveChild(tile);
            tile.QueueFree();
        }
        _shopTiles.Clear();
        _shopTilesByEntryIndex.Clear();
        _shopBuyTileCount = 0;
        _shopSellTileCount = 0;
    }

    private void _rebuild_shop_grids()
    {
        _clear_shop_grids();
        if (shop_buy_grid == null || shop_sell_grid == null)
            return;

        _on_shop_scroll_resized();

        int totalBuyCount = 0;
        int totalSellCount = 0;
        var filteredBuyIndices = new List<int>();
        var filteredSellIndices = new List<int>();

        for (int index = 0; index < _windowData.Entries.Count; index++)
        {
            SettlementServiceWindowEntryData entry = _windowData.Entries[index];
            ResolvedShopFacts facts = _resolve_shop_facts(entry);
            if (facts.IsSell)
                totalSellCount++;
            else
                totalBuyCount++;

            if (!_matches_shop_filter(facts, _activeShopFilterKey))
                continue;

            if (facts.IsSell)
                filteredSellIndices.Add(index);
            else
                filteredBuyIndices.Add(index);
        }

        _resolve_shop_selection(filteredBuyIndices, filteredSellIndices);

        foreach (int entryIndex in filteredBuyIndices)
            _add_shop_tile(shop_buy_grid, entryIndex);
        foreach (int entryIndex in filteredSellIndices)
            _add_shop_tile(shop_sell_grid, entryIndex);

        _shopBuyTileCount = filteredBuyIndices.Count;
        _shopSellTileCount = filteredSellIndices.Count;

        if (shop_buy_section_label != null)
            shop_buy_section_label.Text = $"商店货物 · 购买 ({_shopBuyTileCount})";
        if (shop_sell_section_label != null)
            shop_sell_section_label.Text = $"行囊物品 · 出售 ({_shopSellTileCount})";

        if (shop_buy_empty_label != null)
        {
            shop_buy_empty_label.Visible = _shopBuyTileCount == 0;
            shop_buy_empty_label.Text = totalBuyCount == 0
                ? "当前商店暂无可购商品。"
                : "当前分类暂无可购商品。";
        }
        if (shop_sell_empty_label != null)
        {
            shop_sell_empty_label.Visible = _shopSellTileCount == 0;
            shop_sell_empty_label.Text = totalSellCount == 0
                ? "行囊中暂无可售物品。"
                : "当前分类暂无可售物品。";
        }
    }

    private void _resolve_shop_selection(
        IReadOnlyList<int> filteredBuyIndices,
        IReadOnlyList<int> filteredSellIndices
    )
    {
        if (filteredBuyIndices.Count == 0 && filteredSellIndices.Count == 0)
        {
            _selectedEntryIndex = -1;
            return;
        }
        if (_selectedEntryIndex >= 0)
        {
            foreach (int index in filteredBuyIndices)
            {
                if (index == _selectedEntryIndex)
                    return;
            }
            foreach (int index in filteredSellIndices)
            {
                if (index == _selectedEntryIndex)
                    return;
            }
        }
        _selectedEntryIndex = filteredBuyIndices.Count > 0
            ? filteredBuyIndices[0]
            : filteredSellIndices[0];
    }

    private void _add_shop_tile(GridContainer targetGrid, int entryIndex)
    {
        SettlementServiceWindowEntryData entry = _windowData.Entries[entryIndex];
        ResolvedShopFacts facts = _resolve_shop_facts(entry);
        Texture2D iconTexture = ItemUiStyleFactory.LoadItemIconTexture(this, entry.IconAssetId);
        bool isSelected = entryIndex == _selectedEntryIndex;

        ItemSlotVisualData visualData = _build_shop_slot_visual_data(
            entryIndex,
            entry,
            facts,
            iconTexture
        );
        ItemSlotTile tile = ItemSlotTile.CreateOccupiedTile(visualData, isSelected);
        tile.SlotClicked += _on_shop_slot_clicked;
        tile.SlotHovered += _on_shop_slot_hovered;
        tile.SlotUnhovered += _on_shop_slot_unhovered;
        targetGrid.AddChild(tile);
        _shopTiles.Add(tile);
        _shopTilesByEntryIndex[entryIndex] = tile;
    }

    private static ItemSlotVisualData _build_shop_slot_visual_data(
        int entryIndex,
        SettlementServiceWindowEntryData entry,
        ResolvedShopFacts facts,
        Texture2D iconTexture
    )
    {
        bool isSoldOut = !facts.IsSell && facts.Quantity <= 0;
        bool showQuantity = facts.IsSell
            ? facts.Quantity > 1
            : facts.Quantity > 1 || (!facts.IsEquipment && facts.Quantity > 0);
        string priceTag = "";
        Color? priceColor = null;
        if (facts.UnitPrice > 0)
        {
            if (facts.IsSell)
            {
                priceTag = $"+{facts.UnitPrice}金";
                priceColor = SellPriceGainColor;
            }
            else
            {
                priceTag = $"{facts.UnitPrice}金";
                priceColor = entry.IsEnabled ? BuyPriceAffordableColor : BuyPriceDisabledColor;
            }
        }

        ItemSlotBadgeData? topLeftBadge = facts.IsWorldUnique
            ? ItemSlotTile.CreateGoldBadge("唯")
            : null;
        ItemSlotBadgeData? topRightBadge = isSoldOut
            ? ItemSlotTile.CreateDangerBadge("罄")
            : null;

        return new ItemSlotVisualData
        {
            EntryIndex = entryIndex,
            DisplayName = entry.DisplayName,
            IconTexture = iconTexture,
            Rarity = facts.Rarity,
            IsEquipment = facts.IsEquipment,
            IsSkillBook = facts.IsSkillBook,
            ItemCategory = facts.ItemCategory,
            Quantity = facts.Quantity,
            ShowQuantity = showQuantity,
            ShowDurabilityStrip = facts.HasEquipmentInstance,
            IsWorldUnique = facts.IsWorldUnique,
            IsDimmed = !entry.IsEnabled,
            TopLeftBadge = topLeftBadge,
            TopRightBadge = topRightBadge,
            BottomLeftTagText = priceTag,
            BottomLeftTagColor = priceColor,
        };
    }

    private void _refresh_shop_selected_summary()
    {
        if (!_isShopGridMode)
            return;

        SettlementServiceWindowEntryData entry = _get_selected_entry_or_null();
        if (entry == null)
        {
            if (shop_selected_icon != null)
                shop_selected_icon.Texture = null;
            if (shop_selected_icon_frame != null)
                shop_selected_icon_frame.Visible = false;
            if (shop_selected_name_label != null)
            {
                shop_selected_name_label.Text = _windowData.Entries.Count == 0
                    ? "当前暂无可交易商品"
                    : "当前分类暂无可交易商品";
                shop_selected_name_label.AddThemeColorOverride(
                    "font_color",
                    ItemUiStyleFactory.SelectedNameMutedColor
                );
            }
            if (shop_selected_status_label != null)
            {
                shop_selected_status_label.Text = !string.IsNullOrEmpty(_windowData.StateSummaryText)
                    ? _windowData.StateSummaryText
                    : _windowData.Labels.EmptyDetailsText;
                shop_selected_status_label.AddThemeColorOverride("font_color", ShopStatusMutedColor);
            }
            return;
        }

        ResolvedShopFacts facts = _resolve_shop_facts(entry);
        ItemSlotTile selectedTile = GetShopSlotTileForEntry(_selectedEntryIndex);
        Texture2D iconTexture = selectedTile != null
            ? selectedTile.IconTexture
            : ItemUiStyleFactory.LoadItemIconTexture(this, entry.IconAssetId);

        if (shop_selected_icon != null)
            shop_selected_icon.Texture = iconTexture;
        if (shop_selected_icon_frame != null)
            shop_selected_icon_frame.Visible = iconTexture != null;

        Color accent = ItemSlotTile.GetRarityAccentColor(
            facts.Rarity,
            facts.IsEquipment,
            facts.IsSkillBook,
            facts.IsWorldUnique
        );
        if (_shopSelectedIconFrameStyle != null)
            _shopSelectedIconFrameStyle.BorderColor = accent;

        string actionWord = facts.IsSell ? "出售" : "购买";
        string pricePart = facts.UnitPrice > 0
            ? (facts.IsSell ? $"+{facts.UnitPrice} 金" : $"{facts.UnitPrice} 金")
            : entry.CostLabel;
        if (shop_selected_name_label != null)
        {
            shop_selected_name_label.Text = string.IsNullOrEmpty(pricePart)
                ? $"{actionWord} · {entry.DisplayName}"
                : $"{actionWord} · {entry.DisplayName}  ·  {pricePart}";
            shop_selected_name_label.AddThemeColorOverride(
                "font_color",
                ItemUiStyleFactory.SelectedNameIvoryColor.Lerp(accent, 0.28f)
            );
        }

        if (shop_selected_status_label != null)
        {
            var statusParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(entry.SummaryText))
                statusParts.Add(entry.SummaryText);
            if (!string.IsNullOrWhiteSpace(entry.StateLabel))
                statusParts.Add(entry.StateLabel);
            if (!string.IsNullOrWhiteSpace(entry.CostLabel))
                statusParts.Add(entry.CostLabel);
            if (!entry.IsEnabled && !string.IsNullOrWhiteSpace(entry.DisabledReason))
                statusParts.Add($"不可用：{entry.DisabledReason}");
            else if (!string.IsNullOrWhiteSpace(_windowData.StateSummaryText))
                statusParts.Add(_windowData.StateSummaryText);
            shop_selected_status_label.Text = string.Join("  ·  ", statusParts);
            shop_selected_status_label.AddThemeColorOverride(
                "font_color",
                entry.IsEnabled ? ShopStatusMutedColor : ItemUiStyleFactory.SummaryDangerColor
            );
        }
    }

    private void _show_shop_hover_for_tile(ItemSlotTile tile, int entryIndex)
    {
        if (
            !_isShopGridMode
            || tile == null
            || !GodotObject.IsInstanceValid(tile)
            || tile.IsEmpty
            || hover_tooltip == null
            || entryIndex < 0
            || entryIndex >= _windowData.Entries.Count
        )
            return;

        _hoveredShopTile = tile;
        _hoveredShopEntryIndex = entryIndex;

        SettlementServiceWindowEntryData entry = _windowData.Entries[entryIndex];
        ResolvedShopFacts facts = _resolve_shop_facts(entry);
        ItemTooltipData tooltipData = _build_shop_tooltip_data(entry, facts, tile.IconTexture);
        hover_tooltip.ShowTooltip(
            tooltipData,
            tile.GetGlobalRect(),
            GetViewportRect().Size,
            tile
        );
    }

    private static ItemTooltipData _build_shop_tooltip_data(
        SettlementServiceWindowEntryData entry,
        ResolvedShopFacts facts,
        Texture2D iconTexture
    )
    {
        Color accent = ItemSlotTile.GetRarityAccentColor(
            facts.Rarity,
            facts.IsEquipment,
            facts.IsSkillBook,
            facts.IsWorldUnique
        );
        string rarityName = ItemSlotTile.GetRarityDisplayName(facts.Rarity);
        string categoryName = ItemSlotTile.GetCategoryDisplayName(
            facts.IsEquipment,
            facts.IsSkillBook,
            facts.ItemCategory
        );
        string actionPrefix = facts.IsSell ? "行囊出售" : "商店购入";
        string subtitle = facts.IsEquipment
            ? $"{actionPrefix} · {rarityName} · {categoryName}"
            : $"{actionPrefix} · {categoryName}";

        Color? titleColorOverride = null;
        if ((facts.IsEquipment && facts.Rarity >= 1) || facts.IsWorldUnique)
            titleColorOverride = accent.Lerp(Colors.White, 0.22f);
        else if (facts.IsSkillBook)
            titleColorOverride = accent.Lerp(Colors.White, 0.35f);

        Color subtitleColor = facts.IsEquipment || facts.IsWorldUnique
            ? accent.Lerp(ItemTooltipPanel.InkColor, 0.25f)
            : accent.Lerp(ItemTooltipPanel.MutedColor, 0.35f);

        ItemTooltipMetricData[] metrics;
        if (facts.IsSell)
        {
            string sellPriceText = facts.UnitPrice > 0
                ? $"+{facts.UnitPrice} 金"
                : entry.CostLabel;
            ItemTooltipMetricData secondMetric = facts.HasEquipmentInstance
                ? new ItemTooltipMetricData("耐久", facts.CurrentDurability.ToString(), ItemTooltipPanel.InkColor)
                : new ItemTooltipMetricData("持有", facts.Quantity.ToString(), ItemTooltipPanel.InkColor);
            ItemTooltipMetricData thirdMetric = facts.HasEquipmentInstance
                ? new ItemTooltipMetricData(
                    "品质",
                    $"{rarityName} ({facts.Rarity})",
                    accent.Lerp(ItemTooltipPanel.InkColor, 0.2f)
                )
                : new ItemTooltipMetricData("类型", categoryName, ItemTooltipPanel.GoldColor);
            metrics = new[]
            {
                new ItemTooltipMetricData("回收价", sellPriceText, ItemTooltipPanel.PositiveColor),
                secondMetric,
                thirdMetric,
            };
        }
        else
        {
            string buyPriceText = facts.UnitPrice > 0
                ? $"{facts.UnitPrice} 金"
                : entry.CostLabel;
            string stockLabel = facts.Quantity <= 0
                ? "售罄"
                : facts.IsWorldUnique
                    ? "1 (唯一)"
                    : facts.Quantity.ToString();
            ItemTooltipMetricData thirdMetric = facts.HasEquipmentInstance
                ? new ItemTooltipMetricData(
                    "品质",
                    $"{rarityName} ({facts.Rarity})",
                    accent.Lerp(ItemTooltipPanel.InkColor, 0.2f)
                )
                : new ItemTooltipMetricData(
                    "状态",
                    entry.IsEnabled ? "可购" : "不可购",
                    entry.IsEnabled ? ItemTooltipPanel.PositiveColor : ItemTooltipPanel.DangerColor
                );
            metrics = new[]
            {
                new ItemTooltipMetricData(
                    "单价",
                    buyPriceText,
                    entry.IsEnabled ? ItemTooltipPanel.GoldColor : ItemTooltipPanel.DangerColor
                ),
                new ItemTooltipMetricData(
                    "库存",
                    stockLabel,
                    facts.Quantity <= 0 ? ItemTooltipPanel.DangerColor : ItemTooltipPanel.InkColor
                ),
                thirdMetric,
            };
        }

        var metaParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(entry.SummaryText))
            metaParts.Add(entry.SummaryText);
        if (!string.IsNullOrWhiteSpace(entry.StateLabel))
            metaParts.Add(entry.StateLabel);
        if (!string.IsNullOrWhiteSpace(entry.CostLabel))
            metaParts.Add(entry.CostLabel);

        string calloutText = "";
        ItemTooltipCalloutTone calloutTone = ItemTooltipCalloutTone.Neutral;
        if (!entry.IsEnabled && !string.IsNullOrWhiteSpace(entry.DisabledReason))
        {
            calloutText = $"不可交易：{entry.DisabledReason}";
            calloutTone = ItemTooltipCalloutTone.Danger;
        }
        else if (facts.IsWorldUnique)
        {
            calloutText = facts.IsSell
                ? "世界唯一装备 · 售出后将保留在当前商店库存中。"
                : "世界唯一装备";
            calloutTone = ItemTooltipCalloutTone.Gold;
        }
        else if (facts.IsSkillBook)
        {
            string skillLabel = !string.IsNullOrWhiteSpace(facts.GrantedSkillName)
                ? facts.GrantedSkillName
                : facts.GrantedSkillId.ToString();
            calloutText = string.IsNullOrWhiteSpace(skillLabel)
                ? "技能书 · 购入后可在共享仓库中研习。"
                : $"技能书 · 可研习技能：{skillLabel}。";
            calloutTone = ItemTooltipCalloutTone.SkillBook;
        }

        return new ItemTooltipData
        {
            Title = entry.DisplayName,
            Subtitle = subtitle,
            AccentColor = accent,
            TitleColorOverride = titleColorOverride,
            SubtitleColorOverride = subtitleColor,
            IconTexture = iconTexture,
            Metrics = metrics,
            MetaSummary = string.Join(" · ", metaParts),
            CalloutText = calloutText,
            CalloutTone = calloutTone,
            Description = string.IsNullOrWhiteSpace(entry.DetailsText)
                ? "暂无说明。"
                : entry.DetailsText,
            FooterHint = "点击选中商品，点击下方按钮确认交易",
        };
    }

    private static ResolvedShopFacts _resolve_shop_facts(SettlementServiceWindowEntryData entry)
    {
        bool isSell = entry.Selection is SettlementShopSelectionData
        {
            ActionKind: SettlementShopActionKind.Sell,
        };
        int quantity = entry.Selection is SettlementShopSelectionData selection
            ? Math.Max(selection.MaxQuantity, 0)
            : 1;

        SettlementShopItemPresentationData facts = entry.ShopItemFacts;
        if (facts != null)
        {
            return new ResolvedShopFacts(
                isSell,
                quantity,
                facts.ItemCategory ?? "",
                facts.IsEquipment,
                facts.IsSkillBook,
                facts.GrantedSkillId ?? "",
                facts.GrantedSkillName ?? "",
                facts.IsStackable,
                Math.Max(facts.StackLimit, 1),
                Math.Max(facts.UnitPrice, 0),
                facts.Rarity,
                facts.CurrentDurability,
                facts.HasEquipmentInstance,
                facts.IsWorldUnique
            );
        }

        bool inferredEquipment =
            entry.Selection is SettlementShopSelectionData shopSel
            && shopSel.InstanceId != (StringName)"";
        int inferredPrice = _parse_price_from_label(entry.CostLabel);
        return new ResolvedShopFacts(
            isSell,
            quantity,
            inferredEquipment ? "equipment" : "misc",
            inferredEquipment,
            false,
            "",
            "",
            !inferredEquipment,
            inferredEquipment ? 1 : Math.Max(quantity, 1),
            inferredPrice,
            0,
            0,
            inferredEquipment,
            false
        );
    }

    private static int _parse_price_from_label(string costLabel)
    {
        if (string.IsNullOrEmpty(costLabel))
            return 0;
        int value = 0;
        bool reading = false;
        foreach (char ch in costLabel)
        {
            if (ch >= '0' && ch <= '9')
            {
                reading = true;
                int digit = ch - '0';
                if (value <= (int.MaxValue - digit) / 10)
                    value = value * 10 + digit;
            }
            else if (reading)
            {
                break;
            }
        }
        return value;
    }

    private static string _normalize_filter_key(string filterKey) =>
        filterKey switch
        {
            FilterEquipment => FilterEquipment,
            FilterSkillBook => FilterSkillBook,
            FilterOther => FilterOther,
            _ => FilterAll,
        };

    private static bool _matches_shop_filter(ResolvedShopFacts facts, string filterKey)
    {
        bool isEquipment =
            facts.IsEquipment
            || facts.HasEquipmentInstance
            || facts.ItemCategory == (StringName)"equipment";
        bool isSkillBook =
            facts.IsSkillBook || facts.ItemCategory == (StringName)"skill_book";
        return filterKey switch
        {
            FilterEquipment => isEquipment,
            FilterSkillBook => isSkillBook,
            FilterOther => !isEquipment && !isSkillBook,
            _ => true,
        };
    }

    private string _build_meta_text()
    {
        if (!string.IsNullOrEmpty(_windowData.StateSummaryText))
            return $"{_windowData.Meta}\n{_windowData.StateSummaryText}";
        return _windowData.Meta;
    }

    private void _build_member_selector()
    {
        if (!_windowData.ShowMemberSelector)
        {
            member_selector.Clear();
            member_title_label.Visible = false;
            member_selector.Visible = false;
            member_state_label.Visible = false;
            shop_member_selector?.Clear();
            if (shop_member_box != null)
                shop_member_box.Visible = false;
            return;
        }

        member_title_label.Visible = true;
        member_selector.Visible = true;
        member_state_label.Visible = true;
        var options = new List<(StringName Id, string Label)>();
        var compactOptions = new List<(StringName Id, string Label)>();
        foreach (SettlementMemberOptionData option in _windowData.MemberOptions)
        {
            options.Add((option.MemberId, BuildMemberLabel(option)));
            compactOptions.Add((option.MemberId, BuildCompactMemberLabel(option)));
        }
        UiOptionButtonUtils.Populate(member_selector, options, new StringName(""));
        if (shop_member_selector != null)
            UiOptionButtonUtils.Populate(shop_member_selector, compactOptions, new StringName(""));

        member_selector.Visible = _windowData.MemberOptions.Count > 0;
        member_state_label.Visible = true;
        if (shop_member_title_label != null)
        {
            shop_member_title_label.Text = !string.IsNullOrEmpty(_windowData.Labels.MemberTitle)
                ? _windowData.Labels.MemberTitle
                : "交易成员";
        }
        if (shop_member_box != null)
            shop_member_box.Visible = _isShopGridMode && _windowData.MemberOptions.Count > 0;

        StringName selectedMemberId = _resolve_default_member_id();
        if (selectedMemberId == (StringName)"" && _windowData.MemberOptions.Count > 0)
            selectedMemberId = _windowData.MemberOptions[0].MemberId;
        _select_member(selectedMemberId);
    }

    private static string BuildMemberLabel(SettlementMemberOptionData option)
    {
        if (string.IsNullOrEmpty(option.DisplayName))
            return "";
        string prefix = option.IsLeader ? "队长 · " : "";
        string roleSuffix = !string.IsNullOrEmpty(option.RosterRole)
            ? $" · {option.RosterRole}"
            : "";
        return $"{prefix}{option.DisplayName}{roleSuffix}  |  HP {option.CurrentHp}  MP {option.CurrentMp}";
    }

    private static string BuildCompactMemberLabel(SettlementMemberOptionData option)
    {
        if (string.IsNullOrEmpty(option.DisplayName))
            return "";
        return option.IsLeader ? $"队长 · {option.DisplayName}" : option.DisplayName;
    }

    // The runtime already resolved the default member; the window only falls back to the
    // first renderable option when that member is not selectable here.
    private StringName _resolve_default_member_id()
    {
        if (
            _windowData.SelectedMemberId != (StringName)""
            && _windowData.MemberOptionMap.ContainsKey(_windowData.SelectedMemberId)
        )
            return _windowData.SelectedMemberId;
        if (
            _windowData.DefaultMemberId != (StringName)""
            && _windowData.MemberOptionMap.ContainsKey(_windowData.DefaultMemberId)
        )
            return _windowData.DefaultMemberId;
        foreach (SettlementMemberOptionData option in _windowData.MemberOptions)
        {
            if (option.MemberId != (StringName)"")
                return option.MemberId;
        }
        return "";
    }

    private void _select_member(StringName member_id)
    {
        _selectedMemberId =
            member_id != (StringName)"" && _windowData.MemberOptionMap.ContainsKey(member_id)
                ? member_id
                : "";
        UiOptionButtonUtils.SelectById(member_selector, _selectedMemberId);
        if (shop_member_selector != null)
            UiOptionButtonUtils.SelectById(shop_member_selector, _selectedMemberId);
    }

    private void _refresh_member_state()
    {
        if (!_windowData.ShowMemberSelector)
        {
            member_state_label.Text = "";
            member_state_label.Visible = false;
            return;
        }
        if (_windowData.MemberOptions.Count == 0)
        {
            member_state_label.Text = "成员：暂无可用成员。";
            return;
        }
        if (_selectedMemberId == (StringName)"")
        {
            member_state_label.Text = "成员：请选择一名成员。";
            return;
        }
        if (
            !_windowData.MemberOptionMap.TryGetValue(
                _selectedMemberId,
                out SettlementMemberOptionData option
            )
            || string.IsNullOrEmpty(option.DisplayName)
        )
        {
            member_state_label.Text = "成员：当前选择不可用。";
            return;
        }

        var lines = new List<string>
        {
            $"成员：{option.DisplayName}",
            $"编组：{option.RosterRole}",
            $"HP {option.CurrentHp} / MP {option.CurrentMp}",
        };
        if (option.IsLeader)
            lines.Add("状态：当前队长");
        if (!string.IsNullOrEmpty(_windowData.StateSummaryText))
            lines.Add(_windowData.StateSummaryText);
        member_state_label.Text = string.Join("\n", lines);
    }

    private void _rebuild_entry_list()
    {
        entry_list.Clear();
        foreach (SettlementServiceWindowEntryData entry in _windowData.Entries)
        {
            Texture2D icon = !string.IsNullOrEmpty(entry.IconAssetId)
                ? EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                    this, new StringName(entry.IconAssetId))
                : entry.Selection is SettlementShopSelectionData ? EmptyItemIcon : null;
            entry_list.AddItem(_build_entry_label(entry), icon);
        }
    }

    private static string _build_entry_label(SettlementServiceWindowEntryData entry)
    {
        string label = $"{entry.DisplayName}\n{entry.StateLabel}  |  {entry.CostLabel}";
        if (!entry.IsEnabled && !string.IsNullOrEmpty(entry.DisabledReason))
            label += $"\n{entry.DisabledReason}";
        return label;
    }

    private void _select_entry(int index)
    {
        if (_windowData.Entries.Count == 0)
        {
            _selectedEntryIndex = -1;
            return;
        }
        if (index < 0 || index >= _windowData.Entries.Count)
            index = 0;
        _selectedEntryIndex = index;
        entry_list.DeselectAll();
        entry_list.Select(index);
    }

    private void _refresh_details()
    {
        SettlementServiceWindowEntryData entry = _get_selected_entry_or_null();
        if (entry == null)
        {
            state_label.Text = _windowData.Labels.EmptyStateLabel;
            cost_label.Text = _windowData.Labels.EmptyCostLabel;
            details_label.Text = _windowData.Labels.EmptyDetailsText;
            confirm_button.Disabled = true;
            return;
        }

        state_label.Text = entry.StateLabel;
        cost_label.Text = entry.CostLabel;
        details_label.Text = _build_entry_details(entry);
    }

    private string _build_entry_details(SettlementServiceWindowEntryData entry)
    {
        var lines = new List<string>
        {
            $"条目：{entry.DisplayName}",
            $"摘要：{entry.SummaryText}",
            $"说明：{entry.DetailsText}",
            $"状态：{entry.StateLabel}",
            $"费用：{entry.CostLabel}",
        };
        if (!string.IsNullOrEmpty(entry.DisabledReason))
            lines.Add($"不可用原因：{entry.DisabledReason}");
        if (_windowData.ShowMemberSelector)
        {
            string selectedMemberDisplayName =
                _selectedMemberId != (StringName)""
                    ? _get_selected_member_display_name(_selectedMemberId)
                    : "";
            lines.Add(
                $"当前成员：{(!string.IsNullOrEmpty(selectedMemberDisplayName) ? selectedMemberDisplayName : "未选择")}"
            );
        }
        return string.Join("\n", lines);
    }

    private void _refresh_controls()
    {
        bool hasMember =
            _selectedMemberId != (StringName)""
            && _windowData.MemberOptionMap.ContainsKey(_selectedMemberId);
        SettlementServiceWindowEntryData selectedEntry = _get_selected_entry_or_null();
        bool entryEnabled = selectedEntry != null && selectedEntry.IsEnabled;
        confirm_button.Disabled = (_windowData.ShowMemberSelector && !hasMember) || !entryEnabled;
        member_selector.Disabled = _windowData.MemberOptions.Count == 0;
        if (shop_member_selector != null)
            shop_member_selector.Disabled = _windowData.MemberOptions.Count == 0;
    }

    private string _get_selected_member_display_name(StringName member_id)
    {
        return _windowData.MemberOptionMap.TryGetValue(
            member_id,
            out SettlementMemberOptionData option
        )
            ? option.DisplayName
            : "";
    }

    private void _on_shop_slot_clicked(int entryIndex) => SelectShopEntry(entryIndex);

    private void _on_shop_slot_hovered(ItemSlotTile tile, int entryIndex)
    {
        if (
            _hoveredShopTile != null
            && _hoveredShopTile != tile
            && GodotObject.IsInstanceValid(_hoveredShopTile)
        )
        {
            ItemSlotTile previousTile = _hoveredShopTile;
            _hoveredShopTile = null;
            _hoveredShopEntryIndex = -1;
            if (previousTile.IsHovered)
                previousTile.TriggerUnhoverForTest();
        }
        _show_shop_hover_for_tile(tile, entryIndex);
    }

    private void _on_shop_slot_unhovered(ItemSlotTile tile, int entryIndex)
    {
        if (_hoveredShopTile != tile && _hoveredShopEntryIndex != entryIndex)
            return;
        _hoveredShopTile = null;
        _hoveredShopEntryIndex = -1;
        hover_tooltip?.RequestHideTooltip();
    }

    private void _on_shop_filter_all_pressed() => SetShopCategoryFilter(FilterAll);

    private void _on_shop_filter_equipment_pressed() => SetShopCategoryFilter(FilterEquipment);

    private void _on_shop_filter_skill_book_pressed() => SetShopCategoryFilter(FilterSkillBook);

    private void _on_shop_filter_other_pressed() => SetShopCategoryFilter(FilterOther);

    private void _on_entry_selected_long(long index) => _on_entry_selected((int)index);

    private void _on_member_selected_long(long index) => _on_member_selected((int)index);

    private void _on_shop_member_selected_long(long index)
    {
        _selectedMemberId = UiOptionButtonUtils.GetIdAt(shop_member_selector, (int)index);
        UiOptionButtonUtils.SelectById(member_selector, _selectedMemberId);
        _refresh_member_state();
        _refresh_details();
        _refresh_shop_selected_summary();
        _refresh_controls();
    }

    private void _on_entry_selected(int index)
    {
        _select_entry(index);
        _refresh_details();
        _refresh_controls();
    }

    private void _on_member_selected(int index)
    {
        _selectedMemberId = UiOptionButtonUtils.GetIdAt(member_selector, index);
        if (shop_member_selector != null)
            UiOptionButtonUtils.SelectById(shop_member_selector, _selectedMemberId);
        _refresh_member_state();
        _refresh_details();
        _refresh_shop_selected_summary();
        _refresh_controls();
    }

    private void _show_confirmation_panel()
    {
        _isShowingConfirmation = true;
        confirm_button.Text = "确认";
        cancel_button.Text = "返回";
        details_label.Text = _windowData.Confirmation?.Text ?? "";
    }

    private void _hide_confirmation_panel()
    {
        _isShowingConfirmation = false;
        confirm_button.Text = _windowData.Labels.ConfirmLabel;
        cancel_button.Text = _windowData.Labels.CancelLabel;
        _refresh_details();
    }

    private void _on_confirm_button_pressed()
    {
        if (confirm_button.Disabled)
            return;
        if (_windowData.Confirmation != null && !_isShowingConfirmation)
        {
            _show_confirmation_panel();
            return;
        }
        SettlementServiceWindowEntryData entry = _get_selected_entry_or_null();
        if (entry == null)
            return;

        if (entry.Selection is SettlementRecruitmentSelectionData && !_isShowingConfirmation)
        {
            _isShowingConfirmation = true;
            confirm_button.Text = "确认";
            cancel_button.Text = "返回";
            details_label.Text =
                $"确认支付 {entry.CostLabel}，让 {entry.DisplayName} 加入队伍？\n"
                + "当前上阵未满四人时会直接上阵，否则进入替补。";
            return;
        }
        SettlementActionRequest action = _build_action_request();
        switch (entry.Selection)
        {
            case SettlementShopSelectionData shop:
                HideWindow();
                ShopActionRequested?.Invoke(
                    new SettlementShopActionRequest(
                        action,
                        shop.ActionKind,
                        shop.ItemId,
                        shop.InstanceId,
                        1
                    )
                );
                return;
            case SettlementForgeSelectionData forge:
                {
                    var request = new ForgeActionRequest(
                        action.SettlementId,
                        action.ServiceId,
                        action.ActionId,
                        action.MemberId,
                        forge.RecipeId
                    );
                    if (!request.IsValid)
                        return;
                    HideWindow();
                    ForgeActionRequested?.Invoke(request);
                    return;
                }
            case SettlementStagecoachSelectionData stagecoach:
                HideWindow();
                StagecoachActionRequested?.Invoke(
                    new SettlementStagecoachActionRequest(
                        action,
                        stagecoach.TargetSettlementId
                    )
                );
                return;
            case SettlementRecruitmentSelectionData recruitment:
                HideWindow();
                RecruitmentActionRequested?.Invoke(
                    new SettlementRecruitmentActionRequest(
                        action,
                        recruitment.CandidateId
                    )
                );
                return;
        }
    }

    private SettlementActionRequest _build_action_request() =>
        new(
            _windowData.SettlementId,
            _windowData.ActionId,
            _windowData.ActionId,
            _selectedMemberId,
            0,
            SettlementSubmissionSources.FromPanelKind(_windowData.PanelKind)
        );

    private void _on_cancel_button_pressed()
    {
        if (!Visible)
            return;
        if (_isShowingConfirmation)
        {
            _hide_confirmation_panel();
            return;
        }
        HideWindow();
        EmitSignal(SignalName.closed);
    }

    private void _close_window()
    {
        _on_cancel_button_pressed();
    }

    private SettlementServiceWindowEntryData _get_selected_entry_or_null()
    {
        if (_windowData.Entries.Count == 0)
            return null;
        if (_isShopGridMode)
        {
            if (_selectedEntryIndex < 0 || _selectedEntryIndex >= _windowData.Entries.Count)
                return null;
            return _windowData.Entries[_selectedEntryIndex];
        }
        if (_selectedEntryIndex >= 0 && _selectedEntryIndex < _windowData.Entries.Count)
            return _windowData.Entries[_selectedEntryIndex];
        return _windowData.Entries[0];
    }

    private void _apply_section_titles()
    {
        entry_title_label.Text = _windowData.Labels.EntryTitle;
        summary_title_label.Text = _windowData.Labels.SummaryTitle;
        state_title_label.Text = _windowData.Labels.StateTitle;
        cost_title_label.Text = _windowData.Labels.CostTitle;
        details_title_label.Text = _windowData.Labels.DetailsTitle;
        member_title_label.Text = _windowData.Labels.MemberTitle;
    }
}
