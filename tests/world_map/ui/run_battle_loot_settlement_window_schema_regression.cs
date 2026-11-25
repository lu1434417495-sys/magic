using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class run_battle_loot_settlement_window_schema_regression : LifecycleTestSceneTree
{
    private const string ValidIconAssetId = "ui.item.flame_mage.head";
    private static readonly PackedScene WindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/battle_loot_settlement_window.tscn"
    );

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);

            await TestMandatoryConfirmationIgnoresShadeAndEscape();
            await TestTwoPaneGridRendersSquareTilesAndCapacitySlots();
            await TestTakeDiscardTogglesButtonsAndSignalPayloads();
            await TestKeyboardSelectionFollowsTheCapacityPreview();
            await TestHoverTooltipBoundsAndPlainText();
            await TestResponsiveLayout720pAnd4K();
            await TestEmptyLootStaleIconsAndUnavailableData();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle loot settlement window schema regression"));
        }
    }

    private async Task TestKeyboardSelectionFollowsTheCapacityPreview()
    {
        BattleLootSettlementWindow window = await CreateWindow();
        var wait = new E2eWait(this);
        var input = new E2eInputDriver(this, wait);
        try
        {
            StringName[] taken = Array.Empty<StringName>();
            StringName[] discarded = Array.Empty<StringName>();
            StringName[] confirmed = Array.Empty<StringName>();
            int confirmationCount = 0;
            window.selection_changed += (take, _, instances) =>
            {
                taken = take.ToArray();
                discarded = instances.ToArray();
            };
            window.confirm_requested += (take, _, _) =>
            {
                confirmed = take.ToArray();
                confirmationCount++;
            };

            BattleLootSettlementWindowData data = BuildSampleWindowData(capacity: 12);
            window.ShowSettlement(data);
            await wait.NextFrameAsync();
            Root.GuiGetFocusOwner()?.ReleaseFocus();
            await input.TapKeyAsync(Key.A);
            _test.Eq(taken.Length, data.PendingEntries.Count, "键盘全选应加入整批战利品。");

            window.ApplyPreview(MakePreview(false, 13, 12));
            await input.TapKeyAsync(Key.Enter);
            _test.Eq(confirmationCount, 0, "超容时回车不能提交。");
            _test.Eq(taken.Length, data.PendingEntries.Count, "超容提示不能改动玩家选择。");

            await input.TapKeyAsync(Key.X);
            _test.Eq(taken.Length, 0, "键盘放弃全部应清空拿取列表。");
            await input.TapKeyAsync(Key.Space);
            _test.True(taken.SequenceEqual(new[] { data.PendingEntries[0].EntryId }),
                "空格只应切换当前选中的战利品。");

            window.GetWarehouseSlotTile(0).TriggerClickForTest();
            Root.GuiGetFocusOwner()?.ReleaseFocus();
            await input.TapKeyAsync(Key.Space);
            _test.True(discarded.SequenceEqual(new[] { data.WarehouseEntries[0].InstanceId }),
                "切到仓库后，空格标记精确的装备实例。");

            await input.TapKeyAsync(Key.R);
            _test.True(data.DefaultTakeEntryIds.All(taken.Contains) && taken.Length == data.DefaultTakeEntryIds.Count,
                "恢复默认应还原拿取集合。");
            _test.Eq(discarded.Length, 0, "恢复默认应撤回仓库丢弃标记。");
            window.ApplyPreview(MakePreview(true, 10, 12));
            await input.TapKeyAsync(Key.Enter);
            _test.Eq(confirmationCount, 1, "可容纳的方案应通过回车提交一次。");
            _test.True(confirmed.SequenceEqual(taken), "提交的批次应与最终显示的拿取列表相同。");
        }
        finally
        {
            await input.ReleaseAllAsync();
            await DisposeWindow(window);
        }
    }

    private async Task TestMandatoryConfirmationIgnoresShadeAndEscape()
    {
        BattleLootSettlementWindow window = await CreateWindow();
        try
        {
            window.ShowSettlement(BuildSampleWindowData());
            window.ApplyPreview(MakePreview(true, 4, 12));
            await ToSignal(this, SignalName.ProcessFrame);

            _test.True(window.Visible, "战利品结算窗口应在 ShowSettlement 后可见。");
            _test.True(
                window.GetNodeOrNull("CenterContainer/Panel/MarginContainer/Content/Header/CloseButton") == null,
                "战利品结算为强制确认窗口，不应提供关闭按钮。"
            );

            var escapeEvent = new InputEventKey
            {
                Keycode = Key.Escape,
                Pressed = true,
                Echo = false,
            };
            window._UnhandledInput(escapeEvent);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(window.Visible, "按 Esc 不得关闭战利品结算窗口。");

            var shadeClick = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Pressed = true,
            };
            window.shade.EmitSignal(Control.SignalName.GuiInput, shadeClick);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(window.Visible, "点击遮罩不得关闭战利品结算窗口。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestTwoPaneGridRendersSquareTilesAndCapacitySlots()
    {
        BattleLootSettlementWindow window = await CreateWindow();
        try
        {
            BattleLootSettlementWindowData data = BuildSampleWindowData(capacity: 12);
            window.ShowSettlement(data);
            window.ApplyPreview(MakePreview(true, 5, 12));
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(this, SignalName.ProcessFrame);

            _test.Eq(window.title_label.Text, "战利品结算", "窗口标题应为战利品结算。");
            _test.True(
                window.meta_label.Text.Contains("荒狼巢穴", StringComparison.Ordinal),
                "副标题应包含战斗名称。"
            );
            _test.Eq(window.LootSlotCount, 4, "左栏应渲染 4 个战利品方格。");
            _test.Eq(window.loot_grid.GetChildCount(), 4, "LootGrid 子节点数应等于战利品条目数。");
            _test.Eq(window.WarehouseOccupiedSlotCount, 3, "右栏应渲染 3 个已占仓库槽位。");
            _test.Eq(window.WarehouseTotalSlotCount, 12, "右栏应按容量 12 补齐空槽位。");
            _test.Eq(window.warehouse_grid.GetChildCount(), 12, "WarehouseGrid 子节点数应等于总槽位数。");
            _test.False(window.loot_empty_label.Visible, "有战利品时左栏空提示应隐藏。");
            _test.False(window.warehouse_empty_label.Visible, "仓库非空时右栏空提示应隐藏。");

            int checkedLootTiles = 0;
            foreach (Node child in window.loot_grid.GetChildren())
            {
                if (child is not ItemSlotTile tile)
                    continue;
                checkedLootTiles++;
                _test.True(
                    Mathf.IsEqualApprox(tile.Size.X, ItemSlotTile.TileSize)
                        && Mathf.IsEqualApprox(tile.Size.Y, ItemSlotTile.TileSize),
                    $"左栏每个战利品槽位都应是严格 {ItemSlotTile.TileSize}x{ItemSlotTile.TileSize} 正方形，实际 {tile.Size}。"
                );
            }
            _test.Eq(checkedLootTiles, 4, "左栏 4 个子节点应全部为 ItemSlotTile。");

            int checkedWarehouseTiles = 0;
            int emptyWarehouseTiles = 0;
            foreach (Node child in window.warehouse_grid.GetChildren())
            {
                if (child is not ItemSlotTile tile)
                    continue;
                checkedWarehouseTiles++;
                if (tile.IsEmpty)
                    emptyWarehouseTiles++;
                _test.True(
                    Mathf.IsEqualApprox(tile.Size.X, ItemSlotTile.TileSize)
                        && Mathf.IsEqualApprox(tile.Size.Y, ItemSlotTile.TileSize),
                    $"右栏每个仓库槽位（含空容量槽）都应是严格 {ItemSlotTile.TileSize}x{ItemSlotTile.TileSize} 正方形，实际 {tile.Size}。"
                );
            }
            _test.Eq(checkedWarehouseTiles, 12, "右栏 12 个子节点应全部为 ItemSlotTile。");
            _test.Eq(emptyWarehouseTiles, 9, "右栏应包含 9 个空容量槽位。");

            ItemSlotTile takenTile = window.GetLootSlotTile(0);
            ItemSlotTile leftTile = window.GetLootSlotTile(2);
            _test.True(
                takenTile != null
                    && takenTile.VisualData.IsMarkedPositive
                    && !takenTile.VisualData.IsDimmed,
                "默认拿取的战利品槽位应处于正向高亮且非暗显状态。"
            );
            _test.True(
                leftTile != null
                    && !leftTile.VisualData.IsMarkedPositive
                    && leftTile.VisualData.IsDimmed,
                "默认放弃的战利品槽位应处于暗显状态。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestTakeDiscardTogglesButtonsAndSignalPayloads()
    {
        BattleLootSettlementWindow window = await CreateWindow();
        try
        {
            GStringNameArray lastSelectionTake = null;
            GStringNameArray lastSelectionDiscardItems = null;
            GStringNameArray lastSelectionDiscardInstances = null;
            int selectionChangedCount = 0;
            window.selection_changed += (take, itemIds, instanceIds) =>
            {
                selectionChangedCount++;
                lastSelectionTake = take;
                lastSelectionDiscardItems = itemIds;
                lastSelectionDiscardInstances = instanceIds;
            };

            GStringNameArray confirmedTake = null;
            GStringNameArray confirmedDiscardItems = null;
            GStringNameArray confirmedDiscardInstances = null;
            int confirmCount = 0;
            window.confirm_requested += (take, itemIds, instanceIds) =>
            {
                confirmCount++;
                confirmedTake = take;
                confirmedDiscardItems = itemIds;
                confirmedDiscardInstances = instanceIds;
            };

            BattleLootSettlementWindowData data = BuildSampleWindowData(capacity: 12);
            window.ShowSettlement(data);
            await ToSignal(this, SignalName.ProcessFrame);

            _test.Eq(selectionChangedCount, 1, "ShowSettlement 应立即发出一次 selection_changed。");
            _test.Eq(lastSelectionTake?.Count ?? -1, 2, "默认拿取应包含 2 项战利品。");
            _test.Eq(lastSelectionDiscardItems?.Count ?? -1, 0, "默认不应标记丢弃任何仓库物品。");
            _test.Eq(window.SelectedLootIndex, 0, "打开窗口后默认应选中第 0 个战利品。");
            _test.True(window.toggle_loot_button.Visible && !window.toggle_loot_button.Disabled, "选中战利品时应显示并启用切换拿取按钮。");
            _test.Eq(window.toggle_loot_button.Text, "改为放弃", "已拿取战利品的切换按钮文案应为改为放弃。");
            _test.False(window.toggle_discard_button.Visible, "选中战利品时仓库丢弃按钮应隐藏。");

            // 双击（TriggerActivateForTest）索引 2 的唯一遗物 -> 加入拿取列表
            ItemSlotTile uniqueLootTile = window.GetLootSlotTile(2);
            _test.True(uniqueLootTile != null, "索引 2 的战利品槽位应存在。");
            uniqueLootTile?.TriggerActivateForTest();
            await ToSignal(this, SignalName.ProcessFrame);

            _test.Eq(lastSelectionTake?.Count ?? -1, 3, "双击未拿取战利品后拿取列表应增至 3 项。");
            _test.True(
                ContainsId(lastSelectionTake, "salvage_eq_000150"),
                "拿取 payload 应包含刚双击切换的唯一遗物 EntryId。"
            );
            _test.Eq(window.SelectedLootIndex, 2, "双击切换后应选中该战利品。");
            _test.True(
                window.summary_counts_label.Text.Contains("拿取 3/4", StringComparison.Ordinal),
                $"计数摘要应反映拿取 3/4，实际：{window.summary_counts_label.Text}"
            );

            // 点击底部 toggle_loot_button -> 切回放弃
            window.toggle_loot_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(lastSelectionTake?.Count ?? -1, 2, "点击改为放弃按钮后拿取列表应回到 2 项。");
            _test.Eq(window.toggle_loot_button.Text, "改为拿取", "改为放弃后按钮文案应切换为改为拿取。");

            // 单击仓库槽位 0 -> 切换选中，取消左栏选中
            ItemSlotTile warehouseEquipTile = window.GetWarehouseSlotTile(0);
            _test.True(warehouseEquipTile != null, "仓库第 0 个槽位应存在。");
            warehouseEquipTile?.TriggerClickForTest();
            await ToSignal(this, SignalName.ProcessFrame);

            _test.Eq(window.SelectedLootIndex, -1, "选中仓库物品后左栏选中索引应清空。");
            _test.Eq(window.SelectedWarehouseRow, 0, "仓库选中行应为 0。");
            _test.False(window.GetLootSlotTile(2)?.IsSelected ?? true, "切换选中到仓库后旧战利品槽位应取消高亮。");
            _test.True(window.GetWarehouseSlotTile(0)?.IsSelected ?? false, "新选中的仓库槽位应高亮。");
            _test.True(window.toggle_discard_button.Visible && !window.toggle_discard_button.Disabled, "选中仓库物品时应显示并启用丢弃按钮。");
            _test.Eq(window.toggle_discard_button.Text, "丢弃此项", "保留状态的仓库物品按钮应显示丢弃此项。");

            // 双击仓库槽位 0 -> 标记丢弃
            window.GetWarehouseSlotTile(0)?.TriggerActivateForTest();
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(lastSelectionDiscardItems?.Count ?? -1, 1, "双击仓库槽位后丢弃列表应为 1 项。");
            _test.Eq(lastSelectionDiscardItems?[0], new StringName("bronze_sword"), "丢弃 item_id 应精确匹配。");
            _test.Eq(lastSelectionDiscardInstances?[0], new StringName("eq_000100"), "丢弃装备 instance_id 应精确匹配。");
            _test.True(
                window.GetWarehouseSlotTile(0)?.VisualData.IsMarkedDanger ?? false,
                "标记丢弃的仓库槽位应带危险红框标记。"
            );
            _test.Eq(window.toggle_discard_button.Text, "改为保留", "已标记丢弃后按钮文案应切换为改为保留。");

            // 点击底部 toggle_discard_button -> 改回保留，再标记堆叠物品(行 2)丢弃
            window.toggle_discard_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(lastSelectionDiscardItems?.Count ?? -1, 0, "点击改为保留后丢弃列表应清空。");

            _test.True(window.ToggleWarehouseEntry(2), "应能标记仓库堆叠条目丢弃。");
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(lastSelectionDiscardItems?.Count ?? -1, 1, "堆叠条目丢弃后列表应为 1 项。");
            _test.Eq(lastSelectionDiscardItems?[0], new StringName("healing_herb"), "堆叠条目丢弃 item_id 应匹配。");
            _test.Eq(lastSelectionDiscardInstances?[0], new StringName(""), "堆叠条目丢弃 instance_id 应为空。");

            // 预览超容：禁用确认按钮，触发 Pressed 不应发出 confirm_requested
            window.ApplyPreview(MakePreview(false, 14, 12));
            _test.True(window.confirm_button.Disabled, "超容预览应禁用确认按钮。");
            _test.Eq(window.capacity_bar.MaxValue, 12.0, "容量进度条上限应同步为 12。");
            _test.Eq(window.capacity_bar.Value, 12.0, "超容时容量进度条值应钳制在上限 12。");
            _test.True(
                window.capacity_label.Text.Contains("空间不足", StringComparison.Ordinal),
                "超容预览文案应渲染到 capacity_label。"
            );
            window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(confirmCount, 0, "超容状态下不应发出 confirm_requested。");

            // 预览可容纳：启用确认按钮并发出准确 payload
            window.ApplyPreview(MakePreview(true, 11, 12));
            _test.False(window.confirm_button.Disabled, "可容纳预览应启用确认按钮。");
            _test.Eq(window.capacity_bar.Value, 11.0, "可容纳时容量进度条应反映 11。");
            window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(confirmCount, 1, "可容纳状态下点击确认应发出一次 confirm_requested。");
            _test.Eq(confirmedTake?.Count ?? -1, 2, "确认 payload 应携带当前 2 项拿取战利品。");
            _test.Eq(confirmedDiscardItems?.Count ?? -1, 1, "确认 payload 应携带当前 1 项丢弃仓库物品。");
            _test.Eq(confirmedDiscardItems?[0], new StringName("healing_herb"), "确认 payload 丢弃项应匹配。");
            _test.Eq(confirmedDiscardInstances?[0], new StringName(""), "确认 payload 堆叠丢弃实例 ID 应为空。");

            // 按顺序选满 -> 重置为默认拿取并清空丢弃
            window.fill_default_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(lastSelectionTake?.Count ?? -1, 2, "按顺序选满应恢复默认拿取数。");
            _test.Eq(lastSelectionDiscardItems?.Count ?? -1, 0, "按顺序选满应清空所有仓库丢弃标记。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestHoverTooltipBoundsAndPlainText()
    {
        BattleLootSettlementWindow window = await CreateWindow();
        try
        {
            window.ShowSettlement(BuildSampleWindowData());
            window.ApplyPreview(MakePreview(true, 5, 12));
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(this, SignalName.ProcessFrame);

            Vector2 viewportSize = Root.GetVisibleRect().Size;
            Rect2 viewportRect = new(Vector2.Zero, viewportSize);

            _test.True(window.HoverLootEntry(2), "应能悬停唯一遗物战利品槽位。");
            await ToSignal(this, SignalName.ProcessFrame);

            _test.True(window.hover_tooltip.Visible, "悬停战利品槽位后提示卡应可见。");
            _test.False(window.hover_tooltip.DescriptionLabel.BbcodeEnabled, "战利品悬停说明必须关闭 BBCode 防止注入。");
            _test.True(
                window.hover_tooltip.DescriptionLabel.Text.Contains("[color=red]原始标记[/color]", StringComparison.Ordinal),
                "战利品说明中的 BBCode 字面量应原样保留。"
            );
            _test.True(
                window.hover_tooltip.TitleLabel.Text.Contains("涅槃火凤项链", StringComparison.Ordinal),
                "提示卡标题应渲染物品名。"
            );
            _test.True(
                viewportRect.Encloses(window.hover_tooltip.GetGlobalRect()),
                $"战利品悬停提示卡必须完整留在视口内，实际 {window.hover_tooltip.GetGlobalRect()} vs {viewportSize}。"
            );

            // 切换到悬停仓库槽位 0
            _test.True(window.HoverWarehouseEntry(0), "应能悬停仓库槽位 0。");
            await ToSignal(this, SignalName.ProcessFrame);

            _test.False(window.GetLootSlotTile(2)?.IsHovered ?? true, "悬停仓库槽位后原战利品槽位应退出悬停状态。");
            _test.True(window.hover_tooltip.Visible, "悬停仓库槽位后提示卡应保持可见。");
            _test.False(window.hover_tooltip.DescriptionLabel.BbcodeEnabled, "仓库悬停说明必须关闭 BBCode。");
            _test.True(
                window.hover_tooltip.DescriptionLabel.Text.Contains("[b]仓库字面[/b]", StringComparison.Ordinal),
                "仓库说明中的 BBCode 字面量应原样保留。"
            );
            _test.True(
                viewportRect.Encloses(window.hover_tooltip.GetGlobalRect()),
                $"仓库悬停提示卡必须完整留在视口内，实际 {window.hover_tooltip.GetGlobalRect()} vs {viewportSize}。"
            );

            window.ClearHover();
            await ToSignal(this, SignalName.ProcessFrame);
            _test.False(window.hover_tooltip.Visible, "ClearHover 应隐藏悬停提示卡。");
            _test.False(window.GetWarehouseSlotTile(0)?.IsHovered ?? true, "ClearHover 应复位槽位悬停态。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestResponsiveLayout720pAnd4K()
    {
        BattleLootSettlementWindow window = await CreateWindow();
        try
        {
            BattleLootSettlementWindowData data = BuildSampleWindowData(capacity: 36);
            var displaySettings = new DisplaySettingsService();
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;

            displaySettings.ApplySettings(new(new Vector2I(1280, 720), false), Root);
            window.ShowSettlement(data);
            window.ApplyPreview(MakePreview(true, 10, 36));
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(this, SignalName.ProcessFrame);

            Vector2 panel720 = window.panel.Size;
            int lootCols720 = window.loot_grid.Columns;
            int warehouseCols720 = window.warehouse_grid.Columns;
            _test.True(
                new Rect2(Vector2.Zero, Root.GetVisibleRect().Size).Encloses(
                    window.panel.GetGlobalRect()
                ),
                $"720p 下战利品结算面板应完整留在视口内，实际 {window.panel.GetGlobalRect()}。"
            );

            // 4K (3840x2160 -> 1920x1080 logical @ 2x UI scale)
            displaySettings.ApplySettings(new(new Vector2I(3840, 2160), false), Root);
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(this, SignalName.ProcessFrame);

            Vector2 logicalViewport4K = Root.GetVisibleRect().Size;
            _test.Eq(
                Root.ContentScaleSize,
                new Vector2I(1920, 1080),
                "4K 下 DisplaySettingsService 应将逻辑画布映射为 1920x1080。"
            );
            _test.True(
                window.panel.Size.X >= 1500f && window.panel.Size.Y >= 860f,
                $"4K 逻辑画布下面板应自适应放大，实际 {window.panel.Size}（720p 为 {panel720}）。"
            );
            _test.True(
                new Rect2(Vector2.Zero, logicalViewport4K).Encloses(window.panel.GetGlobalRect()),
                $"4K 逻辑画布下面板应完整留在视口内，实际 {window.panel.GetGlobalRect()} vs {logicalViewport4K}。"
            );
            _test.True(
                window.loot_grid.Columns > lootCols720
                    && window.warehouse_grid.Columns > warehouseCols720,
                $"4K 下双栏网格应扩展列数：loot {lootCols720}->{window.loot_grid.Columns}, warehouse {warehouseCols720}->{window.warehouse_grid.Columns}。"
            );

            ItemSlotTile lootTile = window.GetLootSlotTile(0);
            ItemSlotTile warehouseTile = window.GetWarehouseSlotTile(0);
            _test.True(
                lootTile != null
                    && Mathf.IsEqualApprox(lootTile.Size.X, ItemSlotTile.TileSize)
                    && Mathf.IsEqualApprox(lootTile.Size.Y, ItemSlotTile.TileSize),
                $"4K 下战利品槽位应保持严格 {ItemSlotTile.TileSize}x{ItemSlotTile.TileSize}，实际 {lootTile?.Size}。"
            );
            _test.True(
                warehouseTile != null
                    && Mathf.IsEqualApprox(warehouseTile.Size.X, ItemSlotTile.TileSize)
                    && Mathf.IsEqualApprox(warehouseTile.Size.Y, ItemSlotTile.TileSize),
                $"4K 下仓库槽位应保持严格 {ItemSlotTile.TileSize}x{ItemSlotTile.TileSize}，实际 {warehouseTile?.Size}。"
            );

            _test.True(window.HoverLootEntry(0), "4K 下应能悬停触发宽版提示卡。");
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(
                window.hover_tooltip.Visible
                    && window.hover_tooltip.Size.X >= ItemTooltipPanel.WideViewportWidth - 1f,
                $"4K 下提示卡应放宽至 >= {ItemTooltipPanel.WideViewportWidth}，实际 {window.hover_tooltip.Size}。"
            );
            _test.True(
                new Rect2(Vector2.Zero, logicalViewport4K).Encloses(
                    window.hover_tooltip.GetGlobalRect()
                ),
                $"4K 下提示卡必须完整留在逻辑视口内，实际 {window.hover_tooltip.GetGlobalRect()} vs {logicalViewport4K}。"
            );
        }
        finally
        {
            await DisposeWindow(window);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private async Task TestEmptyLootStaleIconsAndUnavailableData()
    {
        BattleLootSettlementWindow window = await CreateWindow();
        try
        {
            var iconProbePending = new List<BattleLootSettlementEntrySnapshot>
            {
                new()
                {
                    EntryId = "loot_valid_icon",
                    ItemId = "armor_flame_mage_head",
                    DisplayName = "有效图标冠冕",
                    Description = "正式图标测试。",
                    Icon = ValidIconAssetId,
                    Quantity = 1,
                    IsEquipment = true,
                    InstanceId = "eq_valid_1",
                    Rarity = 4,
                    CurrentDurability = 100,
                    OriginLabel = "战斗掉落",
                    ItemCategory = "equipment",
                },
                new()
                {
                    EntryId = "loot_invalid_icon",
                    ItemId = "invalid_probe",
                    DisplayName = "无效路径道具",
                    Description = "无效图标路径应回退为字母缩略且不得残留旧贴图。",
                    Icon = "res://missing/loot/stale_icon_probe.png",
                    Quantity = 2,
                    IsEquipment = false,
                    IsStackable = true,
                    StackLimit = 20,
                    OriginLabel = "战斗掉落",
                    ItemCategory = "misc",
                },
                new()
                {
                    EntryId = "loot_empty_icon",
                    ItemId = "empty_probe",
                    DisplayName = "空图标道具",
                    Description = "空图标 ID 不得残留旧贴图。",
                    Icon = "",
                    Quantity = 1,
                    IsEquipment = false,
                    OriginLabel = "战斗掉落",
                    ItemCategory = "misc",
                },
            };
            var iconProbeData = new BattleLootSettlementWindowData(
                true,
                "灰烬试炼",
                iconProbePending,
                Array.Empty<BattleLootWarehouseEntrySnapshot>(),
                new StringName[] { "loot_valid_icon" },
                12,
                0
            );
            window.ShowSettlement(iconProbeData);
            window.ApplyPreview(MakePreview(true, 1, 12));
            await ToSignal(this, SignalName.ProcessFrame);

            _test.True(window.SelectLootEntry(0) && window.HoverLootEntry(0), "应能选中并悬停有效图标战利品。");
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(
                window.GetLootSlotTile(0)?.IconTexture != null
                    && window.item_icon.Texture != null
                    && window.hover_tooltip.IconRect.Texture != null,
                "有效图标前置应在槽位、底部栏与提示卡上均显示正式贴图。"
            );

            _test.True(window.SelectLootEntry(1) && window.HoverLootEntry(1), "应能切换至无效图标路径条目。");
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(
                window.GetLootSlotTile(1)?.IconTexture == null
                    && window.item_icon.Texture == null
                    && !window.item_icon.GetParent<Control>().Visible
                    && window.hover_tooltip.IconRect.Texture == null
                    && !window.hover_tooltip.IconFrame.Visible,
                "切换到无效图标路径后不得残留旧贴图，且图标框应隐藏。"
            );

            _test.True(window.SelectLootEntry(2) && window.HoverLootEntry(2), "应能切换至空图标条目。");
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(
                window.GetLootSlotTile(2)?.IconTexture == null
                    && window.item_icon.Texture == null
                    && window.hover_tooltip.IconRect.Texture == null,
                "切换到空图标 ID 后不得恢复旧贴图。"
            );

            // 空战利品 + 空仓库
            var emptyLootData = new BattleLootSettlementWindowData(
                true,
                "巡逻清剿",
                Array.Empty<BattleLootSettlementEntrySnapshot>(),
                Array.Empty<BattleLootWarehouseEntrySnapshot>(),
                Array.Empty<StringName>(),
                12,
                0
            );
            window.ShowSettlement(emptyLootData);
            window.ApplyPreview(MakePreview(true, 0, 12));
            await ToSignal(this, SignalName.ProcessFrame);

            _test.True(window.Visible, "空战利品批次仍应显示窗口以供确认。");
            _test.True(window.loot_empty_label.Visible, "无战利品时应显示左栏空状态文案。");
            _test.True(window.warehouse_empty_label.Visible, "无仓库物品时应显示右栏空状态文案。");
            _test.True(window.item_icon.Texture == null, "空战利品状态不得残留旧图标。");
            _test.True(window.toggle_loot_button.Disabled, "无战利品时切换按钮应禁用。");
            _test.False(window.confirm_button.Disabled, "空战利品可容纳预览应允许确认。");

            // unavailable / null 数据 -> 彻底隐藏并清理
            window.ShowSettlement(BattleLootSettlementWindowData.Empty);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.False(window.Visible, "Empty 数据应隐藏战利品结算窗口。");
            _test.Eq(window.LootSlotCount, 0, "隐藏后左栏网格应清空。");
            _test.Eq(window.WarehouseTotalSlotCount, 0, "隐藏后右栏网格应清空。");
            _test.False(window.hover_tooltip.Visible, "隐藏后悬停提示卡应隐藏。");
            _test.True(window.item_icon.Texture == null, "隐藏后底部栏图标应清空。");

            window.ShowSettlement(null);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.False(window.Visible, "null 数据应保持窗口隐藏。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private static BattleLootSettlementWindowData BuildSampleWindowData(int capacity = 12)
    {
        var pending = new List<BattleLootSettlementEntrySnapshot>
        {
            new()
            {
                EntryId = "loot_stack_01",
                ItemId = "iron_ore",
                DisplayName = "铁矿石",
                Description = "可用于锻造基础武具的粗矿。",
                Icon = ValidIconAssetId,
                Quantity = 5,
                IsEquipment = false,
                OriginLabel = "战斗掉落",
                ItemCategory = "misc",
                IsStackable = true,
                StackLimit = 20,
            },
            new()
            {
                EntryId = "loot_book_01",
                ItemId = "book_fireball",
                DisplayName = "典籍：烈焰火球",
                Description = "记录基础火系法术回路的秘传手稿。",
                Icon = ValidIconAssetId,
                Quantity = 1,
                IsEquipment = false,
                OriginLabel = "战斗掉落",
                ItemCategory = "skill_book",
                IsSkillBook = true,
                GrantedSkillId = "mage_fireball",
                GrantedSkillName = "火球术",
                IsStackable = true,
                StackLimit = 5,
            },
            new()
            {
                EntryId = "salvage_eq_000150",
                ItemId = "acc_phoenix_rebirth_necklace",
                DisplayName = "涅槃火凤项链",
                Description = "携带 [color=red]原始标记[/color] 的世界唯一饰品，在烈焰中重燃生机。",
                Icon = ValidIconAssetId,
                Quantity = 1,
                IsEquipment = true,
                InstanceId = "eq_000150",
                Rarity = 4,
                CurrentDurability = 200,
                OriginLabel = "阵亡队员 护卫 的遗物",
                IsDeathSalvage = true,
                IsWorldUnique = true,
                ItemCategory = "equipment",
            },
            new()
            {
                EntryId = "loot_eq_000201",
                ItemId = "leather_cap",
                DisplayName = "硬化皮帽",
                Description = "轻便耐用的侦察兵护具。",
                Icon = ValidIconAssetId,
                Quantity = 1,
                IsEquipment = true,
                InstanceId = "eq_000201",
                Rarity = 1,
                CurrentDurability = 60,
                OriginLabel = "战斗掉落",
                ItemCategory = "equipment",
            },
        };
        var warehouse = new List<BattleLootWarehouseEntrySnapshot>
        {
            new()
            {
                ItemId = "bronze_sword",
                InstanceId = "eq_000100",
                DisplayName = "青铜长剑",
                Description = "测试 [b]仓库字面[/b] 的制式单手剑。",
                Icon = ValidIconAssetId,
                Quantity = 1,
                IsEquipment = true,
                Rarity = 1,
                CurrentDurability = 55,
                ItemCategory = "equipment",
            },
            new()
            {
                ItemId = "leather_jerkin",
                InstanceId = "eq_000101",
                DisplayName = "游侠皮甲",
                Description = "贴身轻甲。",
                Icon = ValidIconAssetId,
                Quantity = 1,
                IsEquipment = true,
                Rarity = 2,
                CurrentDurability = 80,
                ItemCategory = "equipment",
            },
            new()
            {
                ItemId = "healing_herb",
                InstanceId = "",
                DisplayName = "疗伤草药",
                Description = "营地整备时用于包扎伤口的草药。",
                Icon = ValidIconAssetId,
                Quantity = 12,
                IsEquipment = false,
                ItemCategory = "consumable",
                IsStackable = true,
                StackLimit = 20,
            },
        };
        return new BattleLootSettlementWindowData(
            true,
            "荒狼巢穴",
            pending,
            warehouse,
            new StringName[] { "loot_stack_01", "loot_book_01" },
            capacity,
            3
        );
    }

    private static BattleLootSettlementPreviewSnapshot MakePreview(
        bool fits,
        int usedAfter,
        int capacity
    ) =>
        new()
        {
            Ok = true,
            Fits = fits,
            UsedSlotsAfter = usedAfter,
            Capacity = capacity,
            Message = fits
                ? $"确认后共享仓库占用 {usedAfter}/{capacity} 格。"
                : $"共享仓库空间不足：确认后需要 {usedAfter} 格，容量 {capacity} 格。请少拿一些或丢弃仓库物品。",
        };

    private static bool ContainsId(GStringNameArray ids, StringName target)
    {
        if (ids == null)
            return false;
        foreach (StringName id in ids)
        {
            if (id == target)
                return true;
        }
        return false;
    }

    private async Task<BattleLootSettlementWindow> CreateWindow()
    {
        var window = WindowScene.Instantiate<BattleLootSettlementWindow>();
        Root.AddChild(window);
        await ToSignal(this, SignalName.ProcessFrame);
        return window;
    }

    private async Task DisposeWindow(Node window)
    {
        window.QueueFree();
        await ToSignal(this, SignalName.ProcessFrame);
    }
}
