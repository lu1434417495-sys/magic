using System;
using System.Collections.Generic;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

// 战后战利品结算窗口：左列勾选要带走的战利品（含阵亡队员遗物），中列勾选要丢弃以腾位的共享仓库物品，
// 右列显示详情与确认后的仓库占用。容量与合法性只由 runtime 预览判定；窗口只保存本次勾选状态。
// 必须确认后才能关闭，遮罩与 Esc 不会关闭窗口。
[GlobalClass]
public partial class BattleLootSettlementWindow : ModalWindowShell
{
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

    private static readonly Color LeftColor = new Color(0.58f, 0.57f, 0.53f, 1.0f);
    private static readonly Color DiscardColor = new Color(0.86f, 0.47f, 0.40f, 1.0f);

    public Label title_label;
    public Label meta_label;
    public ItemList loot_list;
    public ItemList warehouse_list;
    public TextureRect item_icon;
    public RichTextLabel details_label;
    public Label capacity_label;
    public Button toggle_loot_button;
    public Button toggle_discard_button;
    public Button fill_default_button;
    public Button confirm_button;

    private BattleLootSettlementWindowData _windowData = BattleLootSettlementWindowData.Empty;
    private readonly HashSet<StringName> _takeEntryIds = new();
    private readonly HashSet<int> _discardRows = new();
    private bool _previewFits;

    protected override bool DismissOnShade => false;

    protected override bool DismissOnEscape => false;

    public override void _Ready()
    {
        const string root = "CenterContainer/Panel/MarginContainer/Content";
        title_label = GetNode<Label>($"{root}/Header/HeaderText/TitleLabel");
        meta_label = GetNode<Label>($"{root}/Header/HeaderText/MetaLabel");
        loot_list = GetNode<ItemList>($"{root}/Body/LootColumn/LootList");
        warehouse_list = GetNode<ItemList>($"{root}/Body/WarehouseColumn/WarehouseList");
        item_icon = GetNode<TextureRect>($"{root}/Body/DetailsColumn/ItemRow/IconFrame/ItemIcon");
        details_label = GetNode<RichTextLabel>($"{root}/Body/DetailsColumn/ItemRow/DetailsLabel");
        capacity_label = GetNode<Label>($"{root}/Body/DetailsColumn/CapacityLabel");
        toggle_loot_button = GetNode<Button>($"{root}/Body/LootColumn/ToggleLootButton");
        toggle_discard_button = GetNode<Button>($"{root}/Body/WarehouseColumn/ToggleDiscardButton");
        fill_default_button = GetNode<Button>($"{root}/Footer/FillDefaultButton");
        confirm_button = GetNode<Button>($"{root}/Footer/ConfirmButton");
        UiListTheme.Apply(loot_list);
        UiListTheme.Apply(warehouse_list);
        details_label.BbcodeEnabled = false;

        HideWindow();
        loot_list.ItemSelected += index => _on_loot_selected((int)index);
        loot_list.ItemActivated += index => _toggle_loot((int)index);
        warehouse_list.ItemSelected += index => _on_warehouse_selected((int)index);
        warehouse_list.ItemActivated += index => _toggle_discard((int)index);
        toggle_loot_button.Pressed += () => _toggle_loot(_selected_index(loot_list));
        toggle_discard_button.Pressed += () => _toggle_discard(_selected_index(warehouse_list));
        fill_default_button.Pressed += _on_fill_default_pressed;
        confirm_button.Pressed += _on_confirm_pressed;
        base._Ready();
    }

    internal void ShowSettlement(BattleLootSettlementWindowData windowData)
    {
        if (windowData == null || !windowData.Available)
        {
            HideWindow();
            return;
        }
        bool sameBatch = Visible && _windowData.Available && _same_entries(_windowData, windowData);
        _windowData = windowData;
        if (!sameBatch)
        {
            _takeEntryIds.Clear();
            foreach (StringName entryId in windowData.DefaultTakeEntryIds)
                _takeEntryIds.Add(entryId);
            _discardRows.Clear();
        }
        Visible = true;
        title_label.Text = "战利品结算";
        meta_label.Text =
            $"{windowData.BattleLabel}  ·  勾选要带走的物品；空间不够时可勾选丢弃仓库物品腾位。未带走的物品将被放弃。";
        _rebuild_lists();
        if (!sameBatch)
        {
            if (loot_list.ItemCount > 0)
            {
                loot_list.Select(0);
                _on_loot_selected(0);
            }
            else
            {
                _show_details(null, null);
            }
        }
        _emit_selection_changed();
    }

    internal void ApplyPreview(BattleLootSettlementPreviewSnapshot preview)
    {
        _previewFits = preview != null && preview.Fits;
        capacity_label.Text = preview?.Message ?? "";
        capacity_label.AddThemeColorOverride(
            "font_color",
            _previewFits ? new Color(0.78f, 0.74f, 0.60f, 1.0f) : DiscardColor
        );
        confirm_button.Disabled = !_previewFits;
    }

    public void HideWindow()
    {
        Visible = false;
        _windowData = BattleLootSettlementWindowData.Empty;
        _takeEntryIds.Clear();
        _discardRows.Clear();
        _previewFits = false;
        loot_list?.Clear();
        warehouse_list?.Clear();
        if (details_label != null)
            details_label.Text = "";
        if (capacity_label != null)
            capacity_label.Text = "";
        if (item_icon != null)
            item_icon.Texture = null;
    }

    private void _rebuild_lists()
    {
        int lootSelection = _selected_index(loot_list);
        int warehouseSelection = _selected_index(warehouse_list);
        loot_list.Clear();
        foreach (BattleLootSettlementEntrySnapshot entry in _windowData.PendingEntries)
        {
            bool take = _takeEntryIds.Contains(entry.EntryId);
            string quantity = entry.IsEquipment ? "" : $" x{entry.Quantity}";
            // 列表只放短标记，完整来源（哪位阵亡队员）在详情区显示，避免长名称被截断。
            string tags = entry.IsDeathSalvage || entry.IsWorldUnique
                ? "  · " + string.Join("·", _entry_tags(entry))
                : "";
            int index = loot_list.AddItem($"{(take ? "【拿取】" : "【放弃】")} {entry.DisplayName}{quantity}{tags}");
            if (!take)
                loot_list.SetItemCustomFgColor(index, LeftColor);
        }
        warehouse_list.Clear();
        for (int row = 0; row < _windowData.WarehouseEntries.Count; row++)
        {
            BattleLootWarehouseEntrySnapshot entry = _windowData.WarehouseEntries[row];
            bool discard = _discardRows.Contains(row);
            string quantity = entry.IsEquipment ? "" : $" x{entry.Quantity}";
            int index = warehouse_list.AddItem($"{(discard ? "【丢弃】" : "【保留】")} {entry.DisplayName}{quantity}");
            if (discard)
                warehouse_list.SetItemCustomFgColor(index, DiscardColor);
        }
        if (lootSelection >= 0 && lootSelection < loot_list.ItemCount)
            loot_list.Select(lootSelection);
        if (warehouseSelection >= 0 && warehouseSelection < warehouse_list.ItemCount)
            warehouse_list.Select(warehouseSelection);
        toggle_loot_button.Disabled = loot_list.ItemCount == 0;
        toggle_discard_button.Disabled = warehouse_list.ItemCount == 0;
    }

    private static IEnumerable<string> _entry_tags(BattleLootSettlementEntrySnapshot entry)
    {
        if (entry.IsDeathSalvage)
            yield return "遗物";
        if (entry.IsWorldUnique)
            yield return "唯一";
    }

    private void _on_loot_selected(int index)
    {
        warehouse_list.DeselectAll();
        if (index < 0 || index >= _windowData.PendingEntries.Count)
            return;
        BattleLootSettlementEntrySnapshot entry = _windowData.PendingEntries[index];
        bool take = _takeEntryIds.Contains(entry.EntryId);
        toggle_loot_button.Text = take ? "改为放弃" : "改为拿取";
        _show_details(
            entry.Icon,
            _build_detail_lines(
                entry.DisplayName,
                entry.Quantity,
                entry.IsEquipment,
                entry.Rarity,
                entry.CurrentDurability,
                entry.Description,
                $"来源：{entry.OriginLabel}" + (entry.IsWorldUnique ? "（世界唯一，放弃后回到世界中）" : "")
            )
        );
    }

    private void _on_warehouse_selected(int row)
    {
        loot_list.DeselectAll();
        if (row < 0 || row >= _windowData.WarehouseEntries.Count)
            return;
        BattleLootWarehouseEntrySnapshot entry = _windowData.WarehouseEntries[row];
        toggle_discard_button.Text = _discardRows.Contains(row) ? "改为保留" : "丢弃此项";
        _show_details(
            entry.Icon,
            _build_detail_lines(
                entry.DisplayName,
                entry.Quantity,
                entry.IsEquipment,
                entry.Rarity,
                entry.CurrentDurability,
                entry.Description,
                entry.IsEquipment ? "共享仓库中的装备，丢弃后不可恢复。" : "共享仓库中的堆叠物品，丢弃会移除全部数量。"
            )
        );
    }

    private void _toggle_loot(int index)
    {
        if (index < 0 || index >= _windowData.PendingEntries.Count)
            return;
        StringName entryId = _windowData.PendingEntries[index].EntryId;
        if (!_takeEntryIds.Remove(entryId))
            _takeEntryIds.Add(entryId);
        _rebuild_lists();
        loot_list.Select(index);
        _on_loot_selected(index);
        _emit_selection_changed();
    }

    private void _toggle_discard(int row)
    {
        if (row < 0 || row >= _windowData.WarehouseEntries.Count)
            return;
        if (!_discardRows.Remove(row))
            _discardRows.Add(row);
        _rebuild_lists();
        warehouse_list.Select(row);
        _on_warehouse_selected(row);
        _emit_selection_changed();
    }

    private void _on_fill_default_pressed()
    {
        _takeEntryIds.Clear();
        foreach (StringName entryId in _windowData.DefaultTakeEntryIds)
            _takeEntryIds.Add(entryId);
        _discardRows.Clear();
        _rebuild_lists();
        _emit_selection_changed();
    }

    private void _on_confirm_pressed()
    {
        if (!Visible || !_previewFits)
            return;
        (GStringNameArray take, GStringNameArray itemIds, GStringNameArray instanceIds) = _build_selection();
        EmitSignal(SignalName.confirm_requested, take, itemIds, instanceIds);
    }

    private void _emit_selection_changed()
    {
        (GStringNameArray take, GStringNameArray itemIds, GStringNameArray instanceIds) = _build_selection();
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

    private static string _build_detail_lines(
        string displayName,
        int quantity,
        bool isEquipment,
        int rarity,
        int durability,
        string description,
        string originLine
    )
    {
        var lines = new List<string> { $"物品：{displayName}" };
        if (isEquipment)
        {
            lines.Add($"品质：{rarity}");
            lines.Add($"耐久：{durability}");
        }
        else
        {
            lines.Add($"数量：{quantity}");
        }
        lines.Add(originLine);
        if (!string.IsNullOrEmpty(description))
            lines.Add($"\n{description}");
        return string.Join("\n", lines);
    }

    private void _show_details(string iconAssetId, string text)
    {
        item_icon.Texture = _load_icon_texture(iconAssetId);
        item_icon.GetParent<Control>().Visible = item_icon.Texture != null;
        details_label.Text = text ?? (_windowData.PendingEntries.Count == 0 ? "本场战斗没有战利品，确认即可继续。" : "");
    }

    private Texture2D _load_icon_texture(string iconAssetId)
    {
        if (
            string.IsNullOrEmpty(iconAssetId)
            || iconAssetId.Contains("/", StringComparison.Ordinal)
            || iconAssetId.Contains("\\", StringComparison.Ordinal)
        )
            return null;
        return EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(this, new StringName(iconAssetId));
    }

    private static int _selected_index(ItemList list)
    {
        if (list == null)
            return -1;
        int[] selected = list.GetSelectedItems();
        return selected.Length > 0 ? selected[0] : -1;
    }

    private static bool _same_entries(BattleLootSettlementWindowData left, BattleLootSettlementWindowData right)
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
