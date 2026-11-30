using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

public partial class run_world_map_view_color_config_regression : LifecycleTestSceneTree
{
    private const string TestConfigPath = "test";
    private static readonly PackedScene WorldMapScene = GD.Load<PackedScene>(
        "res://scenes/main/world_map.tscn"
    );

    private readonly TestHarness _test = new();
    private GameSession _gameSession;

    public override async void _Initialize()
    {
        try
        {
            try
            {
                await EnsureGameSession();
                await ResetSession();
                await TestWorldMapSceneExposesDefaultViewPalette();
                TestSettlementDefinitionFootprintSizes();
            }
            finally
            {
                await Cleanup();
            }
        }
        catch (System.Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("World map view color config regression"));
        }
    }

    private async Task TestWorldMapSceneExposesDefaultViewPalette()
    {
        Error createError = (Error)_gameSession.StartNewGame(TestConfigPath);
        _test.Eq(createError, Error.Ok, "world_map view color 回归前置：应能成功创建测试世界。");
        if (createError != Error.Ok)
            return;

        WorldMapSystem worldMap = WorldMapScene.Instantiate<WorldMapSystem>();
        Root.AddChild(worldMap);
        await ProcessFrames(2);

        WorldMapView worldMapView = worldMap.GetNode<WorldMapView>("MapViewport/WorldMapView");
        _test.True(worldMapView != null, "world_map.tscn 应继续提供 WorldMapView 节点。");
        _test.True(worldMapView != null && worldMapView.Visible, "世界态初始化后 WorldMapView 应保持可见。");
        _test.True(
            worldMapView != null && worldMapView.Size.X > 0.0f && worldMapView.Size.Y > 0.0f,
            "WorldMapView 应在场景中获得有效尺寸。"
        );

        if (worldMapView != null)
        {
            worldMap.RenderFromRuntime(true);
            await ProcessFrames(1);

            var expectedColors = new Dictionary<string, Color>
            {
                ["selection_outline_color"] = new(0.92f, 0.77f, 0.44f, 0.96f),
                ["world_event_marker_fill_color"] = new(0.88f, 0.71f, 0.34f, 0.96f),
                ["world_event_marker_outline_color"] = new(0.16f, 0.10f, 0.04f, 1.0f),
                ["world_event_marker_center_color"] = new(0.10f, 0.06f, 0.04f, 1.0f),
                ["farm_resource_marker_color"] = new(0.76f, 0.64f, 0.32f, 0.95f),
                ["herb_resource_marker_color"] = new(0.32f, 0.68f, 0.48f, 0.95f),
                ["mine_resource_marker_color"] = new(0.56f, 0.62f, 0.70f, 0.95f),
                ["resource_marker_outline_color"] = new(0.06f, 0.05f, 0.04f, 0.96f),
                ["encounter_marker_outer_color"] = new(0.78f, 0.24f, 0.20f, 0.96f),
                ["encounter_marker_inner_color"] = new(0.10f, 0.03f, 0.03f, 0.96f),
                ["npc_marker_body_color"] = new(0.34f, 0.64f, 0.74f, 0.96f),
                ["npc_marker_head_color"] = new(0.92f, 0.89f, 0.82f, 1.0f),
                ["village_tier_color"] = new(0.54f, 0.64f, 0.42f, 1.0f),
                ["town_tier_color"] = new(0.46f, 0.60f, 0.72f, 1.0f),
                ["city_tier_color"] = new(0.76f, 0.60f, 0.36f, 1.0f),
                ["capital_tier_color"] = new(0.66f, 0.46f, 0.68f, 1.0f),
                ["world_stronghold_tier_color"] = new(0.80f, 0.38f, 0.26f, 1.0f),
                ["metropolis_tier_color"] = new(0.90f, 0.75f, 0.38f, 1.0f),
                ["fallback_tier_color"] = new(0.46f, 0.44f, 0.40f, 1.0f),
            };

            foreach ((string propertyName, Color expectedColor) in expectedColors)
            {
                _test.True(
                    PropertyListHasName(worldMapView, propertyName),
                    $"WorldMapView 应把 {propertyName} 暴露为可配置导出字段。"
                );
                _test.Eq(
                    worldMapView.Get(propertyName).AsColor(),
                    expectedColor,
                    $"WorldMapView 的 {propertyName} 默认值应继续贴近当前主线视觉。"
                );
            }

            _test.True(
                PropertyListHasName(worldMapView, "village_settlement_texture"),
                "WorldMapView 应把 village_settlement_texture 暴露为可配置导出字段。"
            );
            Texture2D villageTexture = worldMapView.Get("village_settlement_texture").As<Texture2D>();
            _test.True(villageTexture != null, "world_map.tscn 应绑定村级据点贴图。");
            if (villageTexture != null)
            {
                _test.Eq(
                    villageTexture.ResourcePath,
                    "res://assets/main/basic_map/village_dark.png",
                    "world_map.tscn 的村级据点贴图应指向暗黑风的 village_dark.png。"
                );
            }

            var expectedTierTextures = new (SettlementTierKind Tier, string PropertyName, string ExpectedPath)[]
            {
                (SettlementTierKind.Village, "village_settlement_texture", "res://assets/main/basic_map/village_dark.png"),
                (SettlementTierKind.Town, "town_settlement_texture", "res://assets/main/basic_map/town_dark.png"),
                (SettlementTierKind.City, "city_settlement_texture", "res://assets/main/basic_map/city_dark.png"),
                (SettlementTierKind.Capital, "capital_settlement_texture", "res://assets/main/basic_map/capital_dark.png"),
                (SettlementTierKind.WorldStronghold, "world_stronghold_settlement_texture", "res://assets/main/basic_map/world_stronghold_dark.png"),
                (SettlementTierKind.Metropolis, "metropolis_settlement_texture", "res://assets/main/basic_map/metropolis_dark.png"),
            };

            foreach ((SettlementTierKind tier, string propertyName, string expectedPath) in expectedTierTextures)
            {
                _test.True(
                    PropertyListHasName(worldMapView, propertyName),
                    $"WorldMapView 应把 {propertyName} 暴露为可配置导出字段。"
                );
                Texture2D boundTexture = worldMapView.Get(propertyName).As<Texture2D>();
                _test.True(boundTexture != null, $"world_map.tscn 应绑定 {propertyName} 贴图。");
                if (boundTexture != null)
                {
                    _test.Eq(
                        boundTexture.ResourcePath,
                        expectedPath,
                        $"world_map.tscn 的 {propertyName} 应指向 {expectedPath}。"
                    );
                }
                _test.True(
                    ReferenceEquals(worldMapView._get_settlement_texture((int)tier), boundTexture),
                    $"_get_settlement_texture({tier}) 应返回 {propertyName} 绑定的贴图实例。"
                );
            }
            _test.True(
                worldMapView._get_settlement_texture(-999) == null,
                "未知 tier 的 _get_settlement_texture 应返回 null。"
            );

            Color villageSentinel = new(0.11f, 0.12f, 0.13f, 0.14f);
            Color townSentinel = new(0.21f, 0.22f, 0.23f, 0.24f);
            Color citySentinel = new(0.31f, 0.32f, 0.33f, 0.34f);
            Color capitalSentinel = new(0.41f, 0.42f, 0.43f, 0.44f);
            Color strongholdSentinel = new(0.51f, 0.52f, 0.53f, 0.54f);
            Color metropolisSentinel = new(0.61f, 0.62f, 0.63f, 0.64f);
            Color fallbackSentinel = new(0.71f, 0.72f, 0.73f, 0.74f);
            worldMapView.village_tier_color = villageSentinel;
            worldMapView.town_tier_color = townSentinel;
            worldMapView.city_tier_color = citySentinel;
            worldMapView.capital_tier_color = capitalSentinel;
            worldMapView.world_stronghold_tier_color = strongholdSentinel;
            worldMapView.metropolis_tier_color = metropolisSentinel;
            worldMapView.fallback_tier_color = fallbackSentinel;

            var tierToSentinel = new Dictionary<int, Color>
            {
                [(int)SettlementTierKind.Village] = villageSentinel,
                [(int)SettlementTierKind.Town] = townSentinel,
                [(int)SettlementTierKind.City] = citySentinel,
                [(int)SettlementTierKind.Capital] = capitalSentinel,
                [(int)SettlementTierKind.WorldStronghold] = strongholdSentinel,
                [(int)SettlementTierKind.Metropolis] = metropolisSentinel,
            };
            foreach ((int tier, Color expectedColor) in tierToSentinel)
            {
                _test.Eq(
                    worldMapView._get_settlement_color(tier),
                    expectedColor,
                    $"tier {tier} 应返回当前导出配置的 sentinel 颜色。"
                );
            }
            _test.Eq(
                worldMapView._get_settlement_color(-999),
                fallbackSentinel,
                "未知 tier 应返回当前导出配置的 fallback sentinel 颜色。"
            );
        }

        VerifyChronicleHudStyleAssets(worldMap);

        await DisposeNode(worldMap);
    }

    private void VerifyChronicleHudStyleAssets(WorldMapSystem worldMap)
    {
        const string hudBarPath = "res://scenes/ui/styles/chronicle_hud_bar.tres";
        const string hudCardPath = "res://scenes/ui/styles/chronicle_hud_card.tres";

        var barPanelNodes = new[]
        {
            ("StatusPanel", worldMap.status_panel as PanelContainer),
            ("BottomActionBar", worldMap.bottom_action_bar as PanelContainer),
        };
        foreach ((string label, PanelContainer panel) in barPanelNodes)
        {
            _test.True(panel != null, $"world_map.tscn 应提供 {label} PanelContainer。");
            if (panel == null)
                continue;
            StyleBox panelStyle = panel.GetThemeStylebox("panel");
            _test.Eq(
                panelStyle?.ResourcePath ?? "",
                hudBarPath,
                $"{label} 应复用共享样式资产 {hudBarPath}。"
            );
        }

        var cardPanelNodes = new[]
        {
            ("SubmapHintPanel", worldMap.submap_hint_panel as PanelContainer),
            ("QuestTrackerPanel", worldMap.GetNodeOrNull<PanelContainer>("%QuestTrackerPanel")),
            ("QuestToastPanel", worldMap.GetNodeOrNull<PanelContainer>("%QuestToastPanel")),
        };
        foreach ((string label, PanelContainer panel) in cardPanelNodes)
        {
            _test.True(panel != null, $"world_map.tscn 应提供 {label} PanelContainer。");
            if (panel == null)
                continue;
            StyleBox panelStyle = panel.GetThemeStylebox("panel");
            _test.Eq(
                panelStyle?.ResourcePath ?? "",
                hudCardPath,
                $"{label} 应复用共享样式资产 {hudCardPath}。"
            );
        }

        var themeDrivenButtons = new (string Name, Button Button, string ExpectedVariation)[]
        {
            ("PartyButton", worldMap.party_button, "ChronicleHudBarButton"),
            ("WarehouseButton", worldMap.warehouse_button, "ChronicleHudBarButton"),
            ("QuestButton", worldMap.quest_button, "ChronicleHudBarButton"),
            ("RecenterButton", worldMap.recenter_button, "ChronicleHudBarButton"),
            ("LegendButton", worldMap.legend_button, "ChronicleHudBarButton"),
            ("LogToggleButton", worldMap.log_toggle_button, "ChronicleHudBarButton"),
            ("MenuButton", worldMap.menu_button, "ChronicleHudBarButton"),
            ("PromotionReminderButton", worldMap.promotion_reminder_button, "ChronicleHudPrimaryButton"),
            ("ContextActionButton", worldMap.context_action_button, "ChronicleHudPrimaryButton"),
            ("SubmapReturnButton", worldMap.submap_return_button, "ChronicleHudPrimaryButton"),
        };
        foreach ((string name, Button button, string expectedVariation) in themeDrivenButtons)
        {
            _test.True(button != null, $"world_map.tscn 应提供 {name} 按钮。");
            if (button == null)
                continue;
            _test.Eq(
                button.ThemeTypeVariation.ToString(),
                expectedVariation,
                $"{name} 应通过 chronicle_theme 变体 {expectedVariation} 驱动样式。"
            );
            _test.False(
                button.HasThemeStyleboxOverride("normal"),
                $"{name} 不得在 C# 中重复覆盖 normal StyleBox。"
            );
            _test.False(
                button.HasThemeStyleboxOverride("hover"),
                $"{name} 不得在 C# 中重复覆盖 hover StyleBox。"
            );
        }
    }

    private void TestSettlementDefinitionFootprintSizes()
    {
        var expectedFootprints = new (SettlementTierKind Tier, Vector2I ExpectedSize)[]
        {
            (SettlementTierKind.Village, new Vector2I(2, 2)),
            (SettlementTierKind.Town, new Vector2I(3, 3)),
            (SettlementTierKind.City, new Vector2I(3, 3)),
            (SettlementTierKind.Capital, new Vector2I(4, 4)),
            (SettlementTierKind.WorldStronghold, new Vector2I(5, 5)),
            (SettlementTierKind.Metropolis, new Vector2I(6, 6)),
        };

        foreach ((SettlementTierKind tier, Vector2I expectedSize) in expectedFootprints)
        {
            var definition = new SettlementDefinition(
                $"test_{tier}",
                tier.ToString(),
                (int)tier,
                Array.Empty<FacilitySlotDefinition>(),
                Array.Empty<string>(),
                Array.Empty<WeightedFacilityDefinition>(),
                0
            );
            _test.Eq(
                definition.GetFootprintSize(),
                expectedSize,
                $"SettlementDefinition.GetFootprintSize() 对 {tier} 应返回 {expectedSize}。"
            );
            _test.Eq(
                definition.FootprintSize,
                expectedSize,
                $"SettlementDefinition.FootprintSize 对 {tier} 应返回 {expectedSize}。"
            );
        }
    }

    private async Task EnsureGameSession()
    {
        _gameSession = Root.GetNodeOrNull<GameSession>("GameSession");
        if (_gameSession != null)
            return;
        _gameSession = GameSessionTestFactory.CreateForCoordinatorAttachment();
        Root.AddChild(_gameSession);
        await ProcessFrames(1);
    }

    private async Task ResetSession()
    {
        _gameSession?.ClearPersistedGame();
        await ProcessFrames(1);
    }

    private async Task Cleanup()
    {
        _gameSession?.ClearPersistedGame();
        await ProcessFrames(1);
    }

    private async Task DisposeNode(Node node)
    {
        node.QueueFree();
        await ProcessFrames(1);
    }

    private async Task ProcessFrames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static bool PropertyListHasName(GodotObject instance, string propertyName)
    {
        if (instance == null)
            return false;
        foreach (Godot.Collections.Dictionary propertyInfo in instance.GetPropertyList())
        {
            if (propertyInfo.ContainsKey("name") && propertyInfo["name"].AsString() == propertyName)
                return true;
        }
        return false;
    }
}
