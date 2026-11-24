using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_settlement_shop_window_schema_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly PackedScene SettlementWindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/settlement_window.tscn"
    );
    private static readonly PackedScene ShopWindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/shop_window.tscn"
    );

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);

            await TestSettlementWindowRendersTypedOverviewData();
            await TestSettlementWindowRendersCountryIdWhenPresent();
            await TestSettlementWindowHidesOnInvalidOverviewData();
            await TestSettlementWindowAppliesMemberAvailability();
            await TestSettlementWindowSubmitsStableServiceIds();
            await TestShopWindowRendersTypedServiceWindowData();
            await TestShopWindowRendersItemIcons();
            await TestShopWindowCategoryFiltersKeepOriginalIndicesAndSubmission();
            await TestShopWindowHoverTooltipViewportBoundsAndPlainText();
            await TestShopWindowAdaptsTo720pAnd4K();
            await TestShopWindowHidesOnInvalidWindowData();
            await TestShopWindowSubmitsStableShopIds();
            await TestStagecoachWindowSubmitsStableDestinationId();
            await TestForgeWindowRaisesTypedCSharpEvent();
            await CaptureBg3ShopShowcaseIfRequested();
        }
        catch (System.Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Settlement/shop window schema regression"));
        }
    }

    private async Task<SettlementWindow> CreateSettlementWindow()
    {
        var window = SettlementWindowScene.Instantiate<SettlementWindow>();
        Root.AddChild(window);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        return window;
    }

    private async Task<ShopWindow> CreateShopWindow()
    {
        var window = ShopWindowScene.Instantiate<ShopWindow>();
        Root.AddChild(window);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        return window;
    }

    private async Task DisposeWindow(Node window)
    {
        window.QueueFree();
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private async Task TestSettlementWindowRendersTypedOverviewData()
    {
        SettlementWindow window = await CreateSettlementWindow();
        window.ShowSettlement(MakeSettlementOverviewData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "SettlementWindow 应接受含空 country_id 的 typed overview data。");
        _test.Eq(window.title_label.Text, "灰石镇", "SettlementWindow 应渲染 typed display_name。");
        _test.Eq(window.services_container.GetChildCount(), 1, "SettlementWindow 应渲染一条正式 service entry。");
        _test.True(
            window.meta_label.Text.Contains("占地 2x2"),
            "SettlementWindow 应渲染 typed footprint size。"
        );
        _test.False(
            window.meta_label.Text.Contains("国家"),
            "空 country_id 不应渲染国家段。"
        );
        _test.True(
            window.facilities_label.Text.Contains("仓库") && !window.facilities_label.Text.Contains("[storage]"),
            "SettlementWindow 应渲染设施名称，不暴露内部槽位标识。"
        );
        _test.True(
            window.resident_label.Text.Contains("仓库管理员"),
            "SettlementWindow 应渲染 typed 驻留 NPC。"
        );
        _test.True(
            window.member_state_label.Text.Contains("主角"),
            "SettlementWindow 应按 typed default_member_id 选中成员。"
        );
        await DisposeWindow(window);
    }

    private async Task TestSettlementWindowRendersCountryIdWhenPresent()
    {
        SettlementWindow window = await CreateSettlementWindow();
        window.ShowSettlement(MakeSettlementOverviewData(countryId: "spring_republic"));
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "SettlementWindow 应接受非空 country_id。");
        _test.True(
            window.meta_label.Text.Contains("国家 spring_republic"),
            "SettlementWindow 的元信息应暴露据点 country_id。"
        );
        await DisposeWindow(window);
    }

    private async Task TestSettlementWindowHidesOnInvalidOverviewData()
    {
        SettlementWindow window = await CreateSettlementWindow();

        window.ShowSettlement(MakeSettlementOverviewData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.True(window.Visible, "测试前置：合法 overview data 应打开窗口。");

        window.ShowSettlement(null);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.False(window.Visible, "null overview data 应关闭据点窗口。");
        _test.Eq(window.services_container.GetChildCount(), 0, "null overview data 不应保留 service 按钮。");

        window.ShowSettlement(SettlementOverviewWindowData.Empty);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.False(window.Visible, "缺少 settlement_id / display_name 的 overview data 应关闭据点窗口。");
        _test.Eq(window.services_container.GetChildCount(), 0, "非法 overview data 不应渲染 service 按钮。");

        await DisposeWindow(window);
    }

    private async Task TestSettlementWindowAppliesMemberAvailability()
    {
        SettlementWindow window = await CreateSettlementWindow();
        window.ShowSettlement(
            MakeSettlementOverviewData(
                service: MakeServiceEntry(
                    memberAvailability: new[]
                    {
                        new KeyValuePair<StringName, SettlementMemberAvailabilityData>(
                            "mage",
                            new SettlementMemberAvailabilityData(true, "")
                        ),
                    }
                )
            )
        );
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "带 member availability 的 typed service 应正常渲染。");
        _test.True(
            window.service_state_label.Text.Contains("当前成员不可用"),
            "当前成员不在 member availability 索引内时应按不可用渲染。"
        );
        _test.Eq(
            window.services_container.GetChildCount(),
            1,
            "member availability 不匹配不应移除 service 按钮。"
        );
        await DisposeWindow(window);
    }

    private async Task TestSettlementWindowSubmitsStableServiceIds()
    {
        SettlementWindow window = await CreateSettlementWindow();
        string capturedSettlementId = null;
        string capturedActionId = null;
        string capturedMemberId = null;
        int capturedQuantity = -1;
        string capturedSource = null;
        window.action_requested += (settlementId, _, actionId, memberId, quantity, source) =>
        {
            capturedSettlementId = settlementId;
            capturedActionId = actionId;
            capturedMemberId = memberId;
            capturedQuantity = quantity;
            capturedSource = source;
        };

        window.ShowSettlement(MakeSettlementOverviewData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        (window.services_container.GetChild(0) as Button).EmitSignal(
            BaseButton.SignalName.Pressed
        );
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.Eq(capturedSettlementId, "graystone_town_01", "服务提交应携带据点 id。");
        _test.Eq(capturedActionId, "service:warehouse", "服务提交应携带稳定 action id。");
        _test.Eq(capturedMemberId, "hero", "服务提交应携带当前选中成员。");
        _test.Eq(capturedQuantity, 0, "据点总览提交不带数量。");
        _test.Eq(
            capturedSource,
            SettlementSubmissionSources.ToPayloadValue(SettlementSubmissionSource.Settlement),
            "服务提交应标记 settlement 来源。"
        );
        await DisposeWindow(window);
    }

    private async Task TestShopWindowRendersTypedServiceWindowData()
    {
        ShopWindow window = await CreateShopWindow();
        try
        {
            window.ShowShop(MakeMultiEntryShopWindowData());
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.Visible, "ShopWindow 应接受 typed service window data。");
            _test.True(window.IsShopGridMode, "Shop 面板应启用 BG3 方格商品网格模式。");
            _test.True(window.shop_mode_body.Visible, "Shop 模式下应显示 ShopModeBody。");
            _test.False(window.legacy_body.Visible, "Shop 模式下应隐藏旧版双栏 Body。");
            _test.Eq(window.ShopBuyTileCount, 3, "Shop 买入网格应渲染 3 个商品槽位。");
            _test.Eq(window.ShopSellTileCount, 2, "Shop 出售网格应渲染 2 个行囊物品槽位。");
            _test.Eq(window.shop_buy_grid.GetChildCount(), 3, "shop_buy_grid 子节点数应与 ShopBuyTileCount 一致。");
            _test.Eq(window.shop_sell_grid.GetChildCount(), 2, "shop_sell_grid 子节点数应与 ShopSellTileCount 一致。");
            _test.Eq(window.title_label.Text, "灰石镇补给", "ShopWindow 应渲染 typed 标题。");
            _test.True(
                window.meta_label.Text.Contains("补给稳定"),
                "ShopWindow 元信息应附带 typed state_summary_text。"
            );
            _test.Eq(window.confirm_button.Text, "购买", "ShopWindow 应保留 typed confirm label。");
            _test.True(
                window.shop_selected_name_label.Text.Contains("治疗药水"),
                "Shop 底部操作栏应渲染默认选中商品名称。"
            );

            VerifySquareTiles(window.shop_buy_grid, 3, "买入网格");
            VerifySquareTiles(window.shop_sell_grid, 2, "出售网格");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestShopWindowRendersItemIcons()
    {
        ShopWindow window = await CreateShopWindow();
        try
        {
            window.ShowShop(MakeShopWindowData());
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            ItemSlotTile emptyIconTile = window.GetShopSlotTileForEntry(0);
            _test.True(emptyIconTile != null, "无图标商品仍应渲染正式 76x76 槽位。");
            _test.True(
                emptyIconTile?.IconTexture == null,
                "无图标商品槽位应使用字徽回退而不伪造贴图。"
            );
            _test.True(
                window.shop_selected_icon.Texture == null
                    && !window.shop_selected_icon_frame.Visible,
                "无图标商品底部预览不应残留贴图并应隐藏图标框。"
            );
            _test.True(window.HoverShopEntry(0), "应能悬停无图标商品槽位。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(
                window.hover_tooltip.Visible
                    && window.hover_tooltip.IconRect.Texture == null
                    && !window.hover_tooltip.IconFrame.Visible,
                "无图标商品的悬停提示卡不应显示旧贴图。"
            );

            window.ShowShop(MakeShopWindowData("ui.item.icon.default"));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            Texture2D expected = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                window,
                "ui.item.icon.default"
            );
            ItemSlotTile validIconTile = window.GetShopSlotTileForEntry(0);
            _test.True(expected != null, "ui.item.icon.default 应解析为正式 Texture2D。");
            _test.True(
                validIconTile?.IconTexture == expected,
                "商品槽位应使用条目提供的资产图标，不根据 item id 拼接路径。"
            );
            _test.True(
                window.shop_selected_icon.Texture == expected
                    && window.shop_selected_icon_frame.Visible,
                "商品底部选中预览应显示条目的正式资产图标。"
            );
            _test.True(window.HoverShopEntry(0), "应能悬停带图标商品槽位。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(
                window.hover_tooltip.IconRect.Texture == expected
                    && window.hover_tooltip.IconFrame.Visible,
                "商品悬停提示卡应显示条目的正式资产图标。"
            );

            // Switching back to a missing icon must clear any stale textures.
            window.ShowShop(MakeShopWindowData("res://missing/shop/stale_icon_probe.png"));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(
                window.GetShopSlotTileForEntry(0)?.IconTexture == null
                    && window.shop_selected_icon.Texture == null
                    && !window.shop_selected_icon_frame.Visible,
                "切换到无效图标路径后不得残留上一件商品图标。"
            );

            // Switching to non-shop Forge service must hide BG3 grid and restore legacy entry_list.
            window.ShowShop(MakeForgeWindowData());
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.False(window.IsShopGridMode, "切换到工坊服务后应退出商店方格模式。");
            _test.False(window.shop_mode_body.Visible, "切换到工坊服务后应隐藏 ShopModeBody。");
            _test.True(window.legacy_body.Visible, "切换到工坊服务后应恢复旧版 Body。");
            _test.Eq(window.ShopBuyTileCount, 0, "切换到工坊服务后应清空商店买入槽位。");
            _test.Eq(window.ShopSellTileCount, 0, "切换到工坊服务后应清空商店出售槽位。");
            _test.True(
                window.entry_list.GetItemIcon(0) == null,
                "切换到非商品服务时不应残留商店图标或物品空槽。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestShopWindowCategoryFiltersKeepOriginalIndicesAndSubmission()
    {
        ShopWindow window = await CreateShopWindow();
        try
        {
            SettlementShopActionRequest capturedRequest = default;
            bool requested = false;
            window.ShopActionRequested += request =>
            {
                requested = true;
                capturedRequest = request;
            };

            window.ShowShop(MakeMultiEntryShopWindowData());
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            window.SetShopCategoryFilter(ShopWindow.FilterEquipment);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(window.ShopBuyTileCount, 1, "装备分类下买入网格应只显示 1 件装备。");
            _test.Eq(window.ShopSellTileCount, 1, "装备分类下出售网格应只显示 1 件装备。");
            _test.True(
                window.GetShopSlotTileForEntry(1) != null,
                "过滤后买入装备槽位应保留原始 entry index 1。"
            );
            _test.True(
                window.GetShopSlotTileForEntry(3) != null,
                "过滤后出售装备槽位应保留原始 entry index 3。"
            );

            window.SetShopCategoryFilter(ShopWindow.FilterSkillBook);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(window.ShopBuyTileCount, 1, "技能书分类下买入网格应只显示 1 本技能书。");
            _test.Eq(window.ShopSellTileCount, 0, "技能书分类下出售网格应为空并显示空态。");
            _test.True(
                window.shop_sell_empty_label.Visible,
                "当前分类无可售物品时应显示出售空态文案。"
            );

            window.SetShopCategoryFilter(ShopWindow.FilterOther);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(window.ShopBuyTileCount, 1, "其他分类下买入网格应只显示 1 件补给品。");
            _test.Eq(window.ShopSellTileCount, 1, "其他分类下出售网格应只显示 1 件补给品。");

            // Select the sell equipment entry under equipment filter and verify stable Sell submission.
            window.SetShopCategoryFilter(ShopWindow.FilterEquipment);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.SelectShopEntry(3), "装备分类下应能按原始索引选中出售装备。");
            _test.True(
                window.shop_selected_name_label.Text.Contains("出售")
                    && window.shop_selected_name_label.Text.Contains("钢制短剑"),
                "选中出售装备后底部操作栏应显示出售摘要。"
            );
            window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(requested, "过滤后点击确认应提交强类型商店交易请求。");
            _test.Eq(
                capturedRequest.ActionKind,
                SettlementShopActionKind.Sell,
                "出售槽位应提交 Sell 语义。"
            );
            _test.Eq(
                capturedRequest.ItemId.ToString(),
                "weapon_steel_dagger",
                "出售请求应保留稳定 item id。"
            );
            _test.Eq(
                capturedRequest.InstanceId.ToString(),
                "eq_000042",
                "出售装备实例应保留稳定 instance id。"
            );
            _test.Eq(capturedRequest.Quantity, 1, "出售单件装备数量应为 1。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestShopWindowHoverTooltipViewportBoundsAndPlainText()
    {
        ShopWindow window = await CreateShopWindow();
        try
        {
            window.ShowShop(MakeMultiEntryShopWindowData());
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            // Entry 1 has raw BBCode-like tokens in DetailsText to verify BbcodeEnabled == false.
            _test.True(window.HoverShopEntry(1), "应能悬停买入装备槽位。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.hover_tooltip.Visible, "悬停商品槽位后应显示悬停提示卡。");
            _test.False(
                window.hover_tooltip.DescriptionLabel.BbcodeEnabled,
                "商店悬停提示卡说明正文必须保持纯文本（BbcodeEnabled = false）。"
            );
            _test.True(
                window.hover_tooltip.DescriptionLabel.Text.Contains("[b]传奇刻印[/b]"),
                "纯文本模式下应原样保留方括号标记而不解析 BBCode。"
            );
            _test.True(
                new Rect2(Vector2.Zero, Root.GetVisibleRect().Size).Encloses(
                    window.hover_tooltip.GetGlobalRect()
                ),
                $"买入槽位悬停卡片必须完整留在视口内，实际 {window.hover_tooltip.GetGlobalRect()}。"
            );

            // Hover a sell tile on the right pane and verify clamping inside viewport bounds.
            _test.True(window.HoverShopEntry(3), "应能悬停右侧出售槽位。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(
                window.hover_tooltip.Visible
                    && window.hover_tooltip.TitleLabel.Text.Contains("钢制短剑"),
                "悬停右侧出售槽位应切换到出售物品提示卡。"
            );
            _test.True(
                new Rect2(Vector2.Zero, Root.GetVisibleRect().Size).Encloses(
                    window.hover_tooltip.GetGlobalRect()
                ),
                $"出售槽位悬停卡片必须完整留在视口内，实际 {window.hover_tooltip.GetGlobalRect()}。"
            );

            window.ClearShopHover();
            _test.False(window.hover_tooltip.Visible, "ClearShopHover 应隐藏商店悬停提示卡。");
            _test.Eq(window.HoveredShopEntryIndex, -1, "ClearShopHover 应重置悬停索引。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestShopWindowAdaptsTo720pAnd4K()
    {
        ShopWindow window = await CreateShopWindow();
        try
        {
            SettlementServiceWindowData data = MakeMultiEntryShopWindowData();
            var displaySettings = new DisplaySettingsService();
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;

            // Baseline 720p check
            displaySettings.ApplySettings(new(new Vector2I(1280, 720), false), Root);
            window.ShowShop(data);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            Vector2 panel720 = window.panel.Size;
            int buyCols720 = window.shop_buy_grid.Columns;
            int sellCols720 = window.shop_sell_grid.Columns;
            _test.True(
                new Rect2(Vector2.Zero, Root.GetVisibleRect().Size).Encloses(
                    window.panel.GetGlobalRect()
                ),
                $"720p 下商店面板应完整留在视口内，实际 {window.panel.GetGlobalRect()}。"
            );

            // Production 4K (3840x2160 -> 1920x1080 logical @ 2x UI scale)
            displaySettings.ApplySettings(new(new Vector2I(3840, 2160), false), Root);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            Vector2 logicalViewport4K = Root.GetVisibleRect().Size;
            _test.Eq(
                Root.ContentScaleSize,
                new Vector2I(1920, 1080),
                "4K 下 DisplaySettingsService 应将逻辑画布映射为 1920x1080。"
            );
            _test.True(
                window.panel.Size.X >= 1500f && window.panel.Size.Y >= 860f,
                $"4K 逻辑画布下商店面板应自适应放大，实际 {window.panel.Size}（720p 为 {panel720}）。"
            );
            _test.True(
                new Rect2(Vector2.Zero, logicalViewport4K).Encloses(window.panel.GetGlobalRect()),
                $"4K 逻辑画布下商店面板应完整留在视口内，实际 {window.panel.GetGlobalRect()} vs {logicalViewport4K}。"
            );
            _test.True(
                window.shop_buy_grid.Columns > buyCols720
                    && window.shop_sell_grid.Columns > sellCols720,
                $"4K 下双栏方格网格均应扩展列数，buy {buyCols720}->{window.shop_buy_grid.Columns}, sell {sellCols720}->{window.shop_sell_grid.Columns}。"
            );

            ItemSlotTile tile = window.GetShopSlotTileForEntry(0);
            _test.True(
                tile != null
                    && Mathf.IsEqualApprox(tile.Size.X, ItemSlotTile.TileSize)
                    && Mathf.IsEqualApprox(tile.Size.Y, ItemSlotTile.TileSize),
                $"4K 下商品槽位仍应保持严格正方形 {ItemSlotTile.TileSize}x{ItemSlotTile.TileSize}，实际 {tile?.Size}。"
            );

            _test.True(window.HoverShopEntry(1), "4K 下应能悬停商品槽位触发提示卡。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(
                window.hover_tooltip.Visible
                    && window.hover_tooltip.Size.X >= ItemTooltipPanel.WideViewportWidth - 1f,
                $"4K 下商店悬停提示卡应采用宽屏宽度 >= {ItemTooltipPanel.WideViewportWidth}，实际 {window.hover_tooltip.Size}。"
            );
            _test.True(
                new Rect2(Vector2.Zero, logicalViewport4K).Encloses(
                    window.hover_tooltip.GetGlobalRect()
                ),
                $"4K 下商店悬停提示卡必须完整留在逻辑视口内，实际 {window.hover_tooltip.GetGlobalRect()} vs {logicalViewport4K}。"
            );
        }
        finally
        {
            await DisposeWindow(window);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task TestShopWindowHidesOnInvalidWindowData()
    {
        ShopWindow window = await CreateShopWindow();

        window.ShowShop(MakeShopWindowData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.True(window.Visible, "测试前置：合法 window data 应打开 ShopWindow。");

        window.ShowShop(null);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.False(window.Visible, "null window data 应关闭 ShopWindow。");
        _test.Eq(window.entry_list.ItemCount, 0, "null window data 不应保留 shop entry。");
        _test.Eq(window.ShopBuyTileCount, 0, "null window data 不应保留买入槽位。");
        _test.Eq(window.ShopSellTileCount, 0, "null window data 不应保留出售槽位。");
        _test.False(window.IsShopGridMode, "关闭窗口后应退出商店方格模式。");

        window.ShowShop(SettlementServiceWindowData.Empty);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.False(window.Visible, "缺少 settlement/action/panel 的 window data 应关闭 ShopWindow。");

        window.ShowStagecoach(MakeShopWindowData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.False(
            window.Visible,
            "ShowStagecoach 收到非 stagecoach panel kind 时应关闭窗口。"
        );

        await DisposeWindow(window);
    }

    private async Task TestShopWindowSubmitsStableShopIds()
    {
        ShopWindow window = await CreateShopWindow();
        SettlementShopActionRequest capturedRequest = default;
        bool requested = false;
        window.ShopActionRequested += request =>
        {
            requested = true;
            capturedRequest = request;
        };

        window.ShowShop(MakeShopWindowData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(requested, "shop 条目提交应触发强类型 C# 事件。");
        _test.Eq(
            capturedRequest.Action.SettlementId.ToString(),
            "graystone_town_01",
            "shop 请求应保留据点 id。"
        );
        _test.Eq(
            capturedRequest.Action.ActionId.ToString(),
            "shop:trade",
            "shop 请求应保留稳定 action id。"
        );
        _test.Eq(
            capturedRequest.ActionKind,
            SettlementShopActionKind.Buy,
            "买入条目应提交 Buy 语义。"
        );
        _test.Eq(capturedRequest.ItemId.ToString(), "healing_herb", "shop 请求应保留物品 id。");
        _test.Eq(capturedRequest.InstanceId.ToString(), "", "堆叠商品不应携带实例 id。");
        _test.Eq(capturedRequest.Quantity, 1, "shop 请求应提交单件数量。");
        _test.False(window.Visible, "提交 shop 请求后应隐藏窗口。");

        await DisposeWindow(window);
    }

    private async Task TestStagecoachWindowSubmitsStableDestinationId()
    {
        ShopWindow window = await CreateShopWindow();
        SettlementStagecoachActionRequest capturedRequest = default;
        bool requested = false;
        window.StagecoachActionRequested += request =>
        {
            requested = true;
            capturedRequest = request;
        };

        window.ShowStagecoach(MakeStagecoachWindowData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.True(window.Visible, "typed stagecoach window data 应打开窗口。");
        _test.False(window.IsShopGridMode, "驿站窗口应保持传统双栏模式。");
        window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(requested, "驿站路线提交应触发强类型 C# 事件。");
        _test.Eq(
            capturedRequest.TargetSettlementId.ToString(),
            "north_outpost",
            "驿站请求应保留目标据点 id。"
        );
        _test.False(window.Visible, "提交驿站请求后应隐藏窗口。");

        await DisposeWindow(window);
    }

    private async Task CaptureBg3ShopShowcaseIfRequested()
    {
        string configuredDirectory = OS.GetEnvironment("MAGIC_BG3_SHOP_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(configuredDirectory))
            return;

        if (DisplayServer.GetName() == "headless")
        {
            _test.Fail("BG3 商店界面截图需要原生显示环境。");
            return;
        }
        string captureDirectory = ValidateExternalCaptureDirectory(
            configuredDirectory,
            "BG3 商店界面截图目录必须位于仓库之外。"
        );
        Directory.CreateDirectory(captureDirectory);

        string resolutionTag = OS.GetEnvironment("MAGIC_BG3_SHOP_CAPTURE_TAG").Trim();
        if (string.IsNullOrEmpty(resolutionTag))
            resolutionTag = "1280x720";

        int width = ParseEnvInt("MAGIC_BG3_SHOP_CAPTURE_WIDTH", 1280);
        int height = ParseEnvInt("MAGIC_BG3_SHOP_CAPTURE_HEIGHT", 720);
        bool fullscreen = OS.GetEnvironment("MAGIC_BG3_SHOP_CAPTURE_FULLSCREEN") == "1";
        Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        Root.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        var displaySettings = new DisplaySettingsService();
        displaySettings.ApplySettings(new(new Vector2I(width, height), fullscreen), Root);

        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
            Root.GetNode<GameSession>("GameSession").GetItemDefsTyped();

        var entries = new List<SettlementServiceWindowEntryData>();

        // Buy wares: legendary world-unique gear, epic/rare/uncommon gear, consumable, skill book, sold-out item.
        string[] buyEquipmentIds =
        {
            "armor_flame_mage_head",
            "armor_flame_mage_body",
            "acc_flame_mage_cloak_4",
            "armor_silvermoon_ranger_head",
            "acc_silvermoon_ranger_cloak",
            "armor_storm_walker_head",
        };
        int[] buyRarities = { 4, 4, 3, 2, 2, 1 };
        int[] buyPrices = { 480, 520, 310, 185, 160, 95 };
        bool[] buyUniqueFlags = { true, false, false, false, false, false };
        for (int i = 0; i < buyEquipmentIds.Length; i++)
        {
            if (
                !itemDefinitions.TryGetValue(buyEquipmentIds[i], out ItemDefinition def)
                || def == null
            )
                continue;
            bool isUnique = buyUniqueFlags[i];
            int rarity = buyRarities[i];
            int price = buyPrices[i];
            bool affordable = price <= 620;
            entries.Add(
                new SettlementServiceWindowEntryData(
                    isUnique ? $"buy:{def.ItemId}:unique_shop_01" : $"buy:{def.ItemId}",
                    def.DisplayName,
                    isUnique ? "唯一实例 unique_shop_01" : "库存 1",
                    def.Description,
                    affordable ? "状态：可购" : "状态：不可购",
                    $"单价 {price} 金",
                    affordable,
                    affordable ? "" : "金币不足",
                    new SettlementShopSelectionData(
                        SettlementShopActionKind.Buy,
                        def.ItemId,
                        "",
                        1
                    ),
                    IconAssetId: def.IconAssetId,
                    ShopItemFacts: new SettlementShopItemPresentationData(
                        def.GetItemCategoryNormalized(),
                        true,
                        false,
                        "",
                        "",
                        false,
                        1,
                        price,
                        rarity,
                        EquipmentDurabilityRules.GetMaxDurabilityForRarity(rarity),
                        true,
                        isUnique
                    )
                )
            );
        }

        entries.Add(
            new SettlementServiceWindowEntryData(
                "buy:potion_healing_major",
                "强效治疗药剂",
                "库存 6",
                "由圣城炼金师调制的深红药剂，饮用后立即恢复目标大量生命值。",
                "状态：可购",
                "单价 45 金",
                true,
                "",
                new SettlementShopSelectionData(
                    SettlementShopActionKind.Buy,
                    "potion_healing_major",
                    "",
                    6
                ),
                IconAssetId: "ui.item.flame_mage.ash_bottle",
                ShopItemFacts: new SettlementShopItemPresentationData(
                    "consumable",
                    false,
                    false,
                    "",
                    "",
                    true,
                    20,
                    45,
                    1,
                    0,
                    false,
                    false
                )
            )
        );
        entries.Add(
            new SettlementServiceWindowEntryData(
                "buy:book_arcane_meteor",
                "典籍：陨星秘术",
                "库存 1",
                "封皮镶嵌星辰秘银的古旧法典，记载着召唤高空炽焰陨石的完整施法回路。",
                "状态：可购",
                "单价 240 金",
                true,
                "",
                new SettlementShopSelectionData(
                    SettlementShopActionKind.Buy,
                    "book_arcane_meteor",
                    "",
                    1
                ),
                IconAssetId: "ui.item.flame_mage.badge",
                ShopItemFacts: new SettlementShopItemPresentationData(
                    "skill_book",
                    false,
                    true,
                    "mage_meteor",
                    "陨星坠落",
                    true,
                    5,
                    240,
                    3,
                    0,
                    false,
                    false
                )
            )
        );
        entries.Add(
            new SettlementServiceWindowEntryData(
                "buy:sold_out_relic",
                "晨曦徽记",
                "售罄",
                "商队限量携带的古旧徽记，当前批次已全部售罄。",
                "状态：不可购",
                "单价 320 金",
                false,
                "库存不足",
                new SettlementShopSelectionData(
                    SettlementShopActionKind.Buy,
                    "sold_out_relic",
                    "",
                    0
                ),
                IconAssetId: "ui.item.flame_mage.ring_burning",
                ShopItemFacts: new SettlementShopItemPresentationData(
                    "equipment",
                    true,
                    false,
                    "",
                    "",
                    false,
                    1,
                    320,
                    3,
                    80,
                    true,
                    false
                )
            )
        );

        int firstSellIndex = entries.Count;
        string[] sellEquipmentIds =
        {
            "acc_flame_mage_ring_2_4",
            "acc_flame_mage_necklace_4",
            "armor_silvermoon_ranger_body",
            "armor_thunder_god_head",
        };
        int[] sellRarities = { 3, 2, 1, 0 };
        int[] sellPrices = { 145, 92, 54, 28 };
        for (int i = 0; i < sellEquipmentIds.Length; i++)
        {
            if (
                !itemDefinitions.TryGetValue(sellEquipmentIds[i], out ItemDefinition def)
                || def == null
            )
                continue;
            int rarity = sellRarities[i];
            int price = sellPrices[i];
            string instanceId = $"eq_sell_{i + 1:00}";
            entries.Add(
                new SettlementServiceWindowEntryData(
                    $"sell:{def.ItemId}:{instanceId}",
                    def.DisplayName,
                    $"持有 1 · 实例 {instanceId}",
                    def.Description,
                    "状态：可售",
                    $"回收 {price} 金",
                    true,
                    "",
                    new SettlementShopSelectionData(
                        SettlementShopActionKind.Sell,
                        def.ItemId,
                        instanceId,
                        1
                    ),
                    IconAssetId: def.IconAssetId,
                    ShopItemFacts: new SettlementShopItemPresentationData(
                        def.GetItemCategoryNormalized(),
                        true,
                        false,
                        "",
                        "",
                        false,
                        1,
                        price,
                        rarity,
                        EquipmentDurabilityRules.GetMaxDurabilityForRarity(rarity),
                        true,
                        false
                    )
                )
            );
        }

        entries.Add(
            new SettlementServiceWindowEntryData(
                "sell:camp_rations",
                "行军干粮",
                "持有 8",
                "风干肉脯与黑麦饼干组成的耐储存口粮，适合长途荒野行军时补给队伍体力。",
                "状态：可售",
                "回收 6 金",
                true,
                "",
                new SettlementShopSelectionData(
                    SettlementShopActionKind.Sell,
                    "camp_rations",
                    "",
                    8
                ),
                IconAssetId: "",
                ShopItemFacts: new SettlementShopItemPresentationData(
                    "consumable",
                    false,
                    false,
                    "",
                    "",
                    true,
                    20,
                    6,
                    0,
                    0,
                    false,
                    false
                )
            )
        );

        var shopData = new SettlementServiceWindowData(
            "graystone_town_01",
            "shop:trade",
            SettlementPanelKind.Shop,
            "灰石镇 · 秘银商行",
            "商店：秘银商行  |  金币：620",
            "持有金币：620",
            "悬停商品可查看详情，选中后点击下方按钮确认交易。",
            new SettlementServiceWindowLabelsData(
                "确认交易",
                "返回据点",
                "交易条目",
                "交易概况",
                "交易状态",
                "交易费用",
                "交易说明",
                "交易成员",
                "状态：暂无商品",
                "费用：暂无商品",
                "当前没有可交易条目。"
            ),
            true,
            "service_shop_showcase",
            "",
            "",
            "",
            "",
            "",
            entries,
            new[]
            {
                new SettlementMemberOptionData("hero", "主角 · 秘法学者", "上阵", true, 32, 18),
                new SettlementMemberOptionData("ally_ranger", "莱拉 · 银月游侠", "上阵", false, 28, 12),
            },
            "hero",
            "hero",
            null
        );

        ShopWindow window = await CreateShopWindow();
        try
        {
            window.ShowShop(shopData);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);

            // 1. Clean two-pane BG3 shop grid
            window.ClearShopHover();
            window.SelectShopEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveShowcaseImage(window, captureDirectory, $"bg3_shop_grid_{resolutionTag}.png");

            // 2. Hover legendary/unique buy equipment
            window.SelectShopEntry(0);
            window.HoverShopEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveShowcaseImage(
                window,
                captureDirectory,
                $"bg3_shop_hover_legendary_{resolutionTag}.png"
            );

            // 3. Select & hover warehouse sell item
            if (firstSellIndex < entries.Count)
            {
                window.SelectShopEntry(firstSellIndex);
                window.HoverShopEntry(firstSellIndex);
                await ToSignal(this, SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                SaveShowcaseImage(
                    window,
                    captureDirectory,
                    $"bg3_shop_hover_sell_{resolutionTag}.png"
                );
            }
        }
        finally
        {
            await DisposeWindow(window);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        }
    }

    private void SaveShowcaseImage(ShopWindow window, string directory, string fileName)
    {
        using Image image = window.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(directory, fileName);
        _test.Eq(image.SavePng(path), Error.Ok, $"应保存 BG3 商店原生截图 {fileName}。");
        ConsoleProcessOutput.WriteStandard($"BG3_SHOP_CAPTURE={path}");
    }

    private void VerifySquareTiles(GridContainer grid, int expectedCount, string paneLabel)
    {
        int checkedTiles = 0;
        foreach (Node child in grid.GetChildren())
        {
            if (child is not ItemSlotTile tile)
                continue;
            checkedTiles++;
            _test.True(
                Mathf.IsEqualApprox(tile.Size.X, tile.Size.Y)
                    && Mathf.IsEqualApprox(tile.Size.X, ItemSlotTile.TileSize),
                $"{paneLabel}每个商品槽位都应是严格 {ItemSlotTile.TileSize}x{ItemSlotTile.TileSize} 正方形，实际 {tile.Size}。"
            );
        }
        _test.Eq(checkedTiles, expectedCount, $"{paneLabel}应逐一校验所有 {expectedCount} 个槽位。");
    }

    private static int ParseEnvInt(string key, int fallback)
    {
        string raw = OS.GetEnvironment(key).Trim();
        return int.TryParse(raw, out int value) && value > 0 ? value : fallback;
    }

    private static string ValidateExternalCaptureDirectory(
        string configuredDirectory,
        string errorMessage
    )
    {
        string captureDirectory = Path.GetFullPath(configuredDirectory);
        string projectDirectory = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(ProjectSettings.GlobalizePath("res://"))
        );
        string projectPrefix = projectDirectory + Path.DirectorySeparatorChar;
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (
            string.Equals(captureDirectory, projectDirectory, comparison)
            || captureDirectory.StartsWith(projectPrefix, comparison)
        )
        {
            throw new InvalidOperationException(errorMessage);
        }
        return captureDirectory;
    }

    private static SettlementServiceEntryData MakeServiceEntry(
        IEnumerable<KeyValuePair<StringName, SettlementMemberAvailabilityData>> memberAvailability =
            null
    ) =>
        new(
            "service:warehouse",
            "facility_warehouse",
            "仓库",
            "npc_warehouse_keeper",
            "仓库管理员",
            "warehouse",
            "service_warehouse",
            "免费",
            "状态：可用",
            "仓库 · 仓库管理员 · warehouse",
            true,
            "",
            SettlementPanelKind.None,
            memberAvailability
        );

    private static SettlementOverviewWindowData MakeSettlementOverviewData(
        string countryId = "",
        SettlementServiceEntryData service = null
    ) =>
        new(
            "graystone_town_01",
            "灰石镇",
            "城镇",
            "graystone",
            countryId,
            "欢迎来到灰石镇。",
            "补给稳定",
            new Vector2I(2, 2),
            "hero",
            new[]
            {
                new SettlementMemberOptionData("hero", "主角", "上阵", true, 18, 6),
            },
            new[]
            {
                new SettlementFacilityEntryData(
                    "facility_warehouse",
                    "仓库",
                    "storage",
                    "warehouse"
                ),
            },
            new[]
            {
                new SettlementResidentEntryData(
                    "npc_warehouse_keeper",
                    "仓库管理员",
                    "warehouse",
                    "仓库"
                ),
            },
            new[] { service ?? MakeServiceEntry() }
        );

    private async Task TestForgeWindowRaisesTypedCSharpEvent()
    {
        ShopWindow window = await CreateShopWindow();
        ForgeActionRequest capturedRequest = default;
        bool typedEventRaised = false;
        bool shopEventRaised = false;
        window.ForgeActionRequested += request =>
        {
            typedEventRaised = true;
            capturedRequest = request;
        };
        window.ShopActionRequested += _ => shopEventRaised = true;

        window.ShowShop(MakeForgeWindowData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "正式 forge payload 应正常显示 ShopWindow。");
        _test.False(window.IsShopGridMode, "工坊应保持传统双栏模式。");
        _test.False(window.confirm_button.Disabled, "可用配方应允许提交。");

        window.confirm_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(typedEventRaised, "forge 提交应触发强类型 C# 事件。");
        _test.False(shopEventRaised, "forge 提交不应触发商店条目事件。");
        _test.Eq(
            capturedRequest.SettlementId.ToString(),
            "graystone_town_01",
            "typed forge request 应保留 settlement id。"
        );
        _test.Eq(
            capturedRequest.ServiceId.ToString(),
            "service:repair_gear",
            "typed forge request 应保留 service id。"
        );
        _test.Eq(
            capturedRequest.ActionId.ToString(),
            "service:repair_gear",
            "typed forge request 应保留 action id。"
        );
        _test.Eq(
            capturedRequest.MemberId.ToString(),
            "mage",
            "typed forge request 应保留当前成员。"
        );
        _test.Eq(
            capturedRequest.RecipeId.ToString(),
            "forge_militia_axe",
            "typed forge request 应保留 recipe id。"
        );
        _test.False(window.Visible, "提交 forge request 后应隐藏窗口。");

        await DisposeWindow(window);
    }

    private static SettlementServiceWindowData MakeForgeWindowData() =>
        new(
            "graystone_town_01",
            "service:repair_gear",
            SettlementPanelKind.Forge,
            "灰石镇工坊",
            "工坊：铁匠铺",
            "可选配方",
            "",
            new SettlementServiceWindowLabelsData(
                "锻造",
                "返回",
                "可选配方",
                "工坊概况",
                "配方状态",
                "材料消耗",
                "配方说明",
                "工坊成员",
                "状态：暂无配方",
                "材料：暂无配方",
                "当前没有可用配方。"
            ),
            false,
            "service_smith_forge",
            "",
            "",
            "",
            "",
            "",
            new[]
            {
                new SettlementServiceWindowEntryData(
                    "recipe:forge_militia_axe",
                    "民兵手斧",
                    "铁矿石 + 硬木板 -> 民兵手斧",
                    "锻造一把民兵手斧。",
                    "状态：可锻造",
                    "材料：铁矿石、硬木板",
                    true,
                    "",
                    new SettlementForgeSelectionData("forge_militia_axe")
                ),
            },
            new[] { new SettlementMemberOptionData("mage", "法师", "队员", false, 18, 12) },
            "mage",
            "mage",
            null
        );

    private static SettlementServiceWindowData MakeStagecoachWindowData() =>
        new(
            "graystone_town_01",
            "stagecoach:travel",
            SettlementPanelKind.Stagecoach,
            "灰石镇 · 驿站路线",
            "驿站：灰石镇  |  金币：120",
            "持有金币：120",
            "选择一个已访问据点并支付路费后即可启程。",
            new SettlementServiceWindowLabelsData(
                "确认出发",
                "返回据点",
                "可选路线",
                "行程概况",
                "行程状态",
                "行程费用",
                "行程说明",
                "出发成员",
                "状态：暂无路线",
                "费用：暂无路线",
                "当前没有可用路线。"
            ),
            true,
            "service_stagecoach",
            "",
            "",
            "",
            "",
            "",
            new[]
            {
                new SettlementServiceWindowEntryData(
                    "travel:north_outpost",
                    "北境哨站",
                    "哨站",
                    "哨站 ",
                    "状态：可出发",
                    "路费 12 金",
                    true,
                    "",
                    new SettlementStagecoachSelectionData("north_outpost")
                ),
            },
            new[] { new SettlementMemberOptionData("hero", "主角", "上阵", true, 18, 6) },
            "hero",
            "hero",
            null
        );

    private static SettlementServiceWindowData MakeShopWindowData(string iconAssetId = "") =>
        new(
            "graystone_town_01",
            "shop:trade",
            SettlementPanelKind.Shop,
            "灰石镇补给",
            "据点补给",
            "基础补给清单",
            "补给稳定",
            new SettlementServiceWindowLabelsData(
                "购买",
                "关闭",
                "商品",
                "摘要",
                "状态",
                "成本",
                "详情",
                "成员",
                "暂无状态",
                "暂无成本",
                "暂无详情"
            ),
            false,
            "service_basic_supply",
            "",
            "",
            "",
            "",
            "",
            new[]
            {
                new SettlementServiceWindowEntryData(
                    "buy:healing_herb",
                    "治疗药水",
                    "恢复少量生命",
                    "常见旅行补给。",
                    "现货",
                    "25 金",
                    true,
                    "",
                    new SettlementShopSelectionData(
                        SettlementShopActionKind.Buy,
                        "healing_herb",
                        "",
                        3
                    ),
                    IconAssetId: iconAssetId
                ),
            },
            null,
            "",
            "",
            null
        );

    private static SettlementServiceWindowData MakeMultiEntryShopWindowData() =>
        new(
            "graystone_town_01",
            "shop:trade",
            SettlementPanelKind.Shop,
            "灰石镇补给",
            "商店：灰石镇补给  |  金币：320",
            "持有金币：320",
            "补给稳定",
            new SettlementServiceWindowLabelsData(
                "购买",
                "返回据点",
                "交易条目",
                "交易概况",
                "交易状态",
                "交易费用",
                "交易说明",
                "交易成员",
                "暂无状态",
                "暂无成本",
                "暂无详情"
            ),
            false,
            "service_basic_supply",
            "",
            "",
            "",
            "",
            "",
            new[]
            {
                new SettlementServiceWindowEntryData(
                    "buy:healing_herb",
                    "治疗药水",
                    "库存 3",
                    "常见旅行补给。",
                    "状态：可购",
                    "单价 25 金",
                    true,
                    "",
                    new SettlementShopSelectionData(
                        SettlementShopActionKind.Buy,
                        "healing_herb",
                        "",
                        3
                    ),
                    IconAssetId: "ui.item.icon.default",
                    ShopItemFacts: new SettlementShopItemPresentationData(
                        "consumable",
                        false,
                        false,
                        "",
                        "",
                        true,
                        20,
                        25,
                        0,
                        0,
                        false,
                        false
                    )
                ),
                new SettlementServiceWindowEntryData(
                    "buy:armor_flame_mage_head:unique_01",
                    "灰烬冠冕",
                    "唯一实例 unique_01",
                    "铭刻 [b]传奇刻印[/b] 的火法师冠冕。",
                    "状态：可购",
                    "单价 280 金",
                    true,
                    "",
                    new SettlementShopSelectionData(
                        SettlementShopActionKind.Buy,
                        "armor_flame_mage_head",
                        "",
                        1
                    ),
                    IconAssetId: "ui.item.flame_mage.head",
                    ShopItemFacts: new SettlementShopItemPresentationData(
                        "equipment",
                        true,
                        false,
                        "",
                        "",
                        false,
                        1,
                        280,
                        4,
                        100,
                        true,
                        true
                    )
                ),
                new SettlementServiceWindowEntryData(
                    "buy:book_fireball",
                    "火球术秘典",
                    "库存 1",
                    "记录基础塑能火焰回路的法术典籍。",
                    "状态：可购",
                    "单价 90 金",
                    true,
                    "",
                    new SettlementShopSelectionData(
                        SettlementShopActionKind.Buy,
                        "book_fireball",
                        "",
                        1
                    ),
                    IconAssetId: "ui.item.flame_mage.badge",
                    ShopItemFacts: new SettlementShopItemPresentationData(
                        "skill_book",
                        false,
                        true,
                        "mage_fireball",
                        "火球术",
                        true,
                        5,
                        90,
                        2,
                        0,
                        false,
                        false
                    )
                ),
                new SettlementServiceWindowEntryData(
                    "sell:weapon_steel_dagger:eq_000042",
                    "钢制短剑",
                    "持有 1 · 实例 eq_000042",
                    "轻便锋利的防身短剑。",
                    "状态：可售",
                    "回收 42 金",
                    true,
                    "",
                    new SettlementShopSelectionData(
                        SettlementShopActionKind.Sell,
                        "weapon_steel_dagger",
                        "eq_000042",
                        1
                    ),
                    IconAssetId: "ui.item.icon.default",
                    ShopItemFacts: new SettlementShopItemPresentationData(
                        "equipment",
                        true,
                        false,
                        "",
                        "",
                        false,
                        1,
                        42,
                        2,
                        65,
                        true,
                        false
                    )
                ),
                new SettlementServiceWindowEntryData(
                    "sell:camp_rations",
                    "行军干粮",
                    "持有 4",
                    "耐储存的荒野旅行口粮。",
                    "状态：可售",
                    "回收 6 金",
                    true,
                    "",
                    new SettlementShopSelectionData(
                        SettlementShopActionKind.Sell,
                        "camp_rations",
                        "",
                        4
                    ),
                    IconAssetId: "",
                    ShopItemFacts: new SettlementShopItemPresentationData(
                        "consumable",
                        false,
                        false,
                        "",
                        "",
                        true,
                        20,
                        6,
                        0,
                        0,
                        false,
                        false
                    )
                ),
            },
            null,
            "",
            "",
            null
        );
}
