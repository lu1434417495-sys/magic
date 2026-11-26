using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

public partial class run_party_warehouse_window_schema_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly PackedScene WindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/party_warehouse_window.tscn"
    );
    private static readonly (StringName ItemId, StringName IconAssetId)[] FlameMageIcons =
    {
        ("armor_flame_mage_head", "ui.item.flame_mage.head"),
        ("armor_flame_mage_body", "ui.item.flame_mage.body"),
        ("armor_flame_mage_hands", "ui.item.flame_mage.hands"),
        ("armor_flame_mage_feet", "ui.item.flame_mage.feet"),
        ("acc_flame_mage_cloak_4", "ui.item.flame_mage.cloak"),
        ("acc_flame_mage_necklace_4", "ui.item.flame_mage.necklace"),
        ("acc_flame_mage_ring_1_4", "ui.item.flame_mage.ring_burning"),
        ("acc_flame_mage_ring_2_4", "ui.item.flame_mage.ring_conversion"),
        ("acc_flame_mage_trinket_4", "ui.item.flame_mage.ash_bottle"),
        ("acc_flame_mage_badge_4", "ui.item.flame_mage.badge"),
    };

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);

            await TestPartyWarehouseWindowRendersFormalWindowData();
            await TestPartyWarehouseWindowHoverTooltipAndViewportBounds();
            await TestPartyWarehouseWindowAdaptsToHighResolutionAnd4K();
            await TestPartyWarehouseWindowUsesInstanceOnlyDiscardForEquipment();
            await TestPartyWarehouseWindowLearningItemsAndTargetSelector();
            await TestPartyWarehouseWindowCategoryFiltersKeepOriginalIndicesAndActions();
            await TestPartyWarehouseWindowKeepsDetailsPlainText();
            await TestPartyWarehouseWindowToleratesInvalidIconPath();
            await TestPartyWarehouseWindowHidesOnUnavailableWindowData();
            await TestFormalFlameMageWarehouseProjectionAndIconIdentity();
            await TestPartyWarehouseWindowClearsStaleIcons();
            await TestPartyWarehouseWindowWorldUniqueIndicatorAndPlainProjection();
            await TestPartyWarehouseWindowTooltipTruncationAndExpansion();
            await TestPartyWarehouseWindowOutOfBattleEquipUi();
            await CaptureFormalFlameMageIconsIfRequested();
            await CaptureBg3WarehouseShowcaseIfRequested();
        }
        catch (System.Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Party warehouse window schema regression"));
        }
    }

    private async Task CaptureFormalFlameMageIconsIfRequested()
    {
        string configuredDirectory = OS.GetEnvironment("MAGIC_FLAME_SET_ICON_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(configuredDirectory))
            return;

        if (DisplayServer.GetName() == "headless")
        {
            _test.Fail("灰烬之环装备图标截图需要原生显示环境。");
            return;
        }
        string captureDirectory = ValidateExternalCaptureDirectory(
            configuredDirectory,
            "灰烬之环装备图标截图目录必须位于仓库之外。"
        );
        Directory.CreateDirectory(captureDirectory);

        Root.ContentScaleSize = new Vector2I(1280, 720);
        Root.Size = new Vector2I(1280, 720);
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
            Root.GetNode<GameSession>("GameSession").GetItemDefsTyped();
        var entries = new List<WarehouseInventoryEntrySnapshot>();
        for (int index = 0; index < FlameMageIcons.Length; index++)
        {
            StringName itemId = FlameMageIcons[index].ItemId;
            _test.True(
                itemDefinitions.TryGetValue(itemId, out ItemDefinition definition),
                $"正式物品目录应包含灰烬之环成员 {itemId}。"
            );
            if (definition != null)
                entries.Add(MakeFormalEquipmentEntry(definition, index));
        }
        if (entries.Count != FlameMageIcons.Length)
            return;

        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            window.ShowWarehouse(
                new WarehouseWindowData(
                    "灰烬之环·不灭薪火",
                    "正式物品目录与仓库详情图标原生验收",
                    "已用 10/12 格",
                    "十件传奇装备",
                    new WarehouseWindowSnapshot(
                        true,
                        12,
                        10,
                        2,
                        false,
                        "原生图标验收",
                        "hero",
                        new List<WarehouseTargetMemberSnapshot>
                        {
                            new("hero", "主角", "leader"),
                        },
                        entries
                    )
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(CreateTimer(0.3), SceneTreeTimer.SignalName.Timeout);

            for (int index = 0; index < entries.Count; index++)
            {
                window.SelectEntry(index);
                window.HoverEntry(index);
                await ToSignal(this, SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

                WarehouseInventoryEntrySnapshot entry = entries[index];
                PartyWarehouseSlotTile tile = window.GetSlotTileForEntry(index);
                _test.True(
                    tile != null && tile.IconTexture != null && window.item_icon.Texture != null,
                    $"正式仓库应解析 {entry.ItemId} 的槽位与选中预览图标资产。"
                );
                _test.True(
                    window.hover_tooltip.Visible
                        && window.hover_tooltip.IconRect.Texture != null
                        && window.hover_tooltip.TitleLabel.Text.Contains(entry.DisplayName, StringComparison.Ordinal)
                        && window.hover_tooltip.DescriptionLabel.Text.Contains(entry.Description, StringComparison.Ordinal),
                    $"正式仓库悬停卡片应从 snapshot 渲染 {entry.ItemId} 的图标、名称与说明。"
                );
                using Image image = window.GetViewport().GetTexture().GetImage();
                string path = Path.Combine(
                    captureDirectory,
                    $"{index + 1:00}_{entry.ItemId}.png"
                );
                _test.Eq(
                    image.SavePng(path),
                    Error.Ok,
                    $"应保存 {entry.ItemId} 的原生仓库图标截图。"
                );
            }
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task CaptureBg3WarehouseShowcaseIfRequested()
    {
        string configuredDirectory = OS.GetEnvironment("MAGIC_BG3_WAREHOUSE_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(configuredDirectory))
            return;

        if (DisplayServer.GetName() == "headless")
        {
            _test.Fail("BG3 仓库界面截图需要原生显示环境。");
            return;
        }
        string captureDirectory = ValidateExternalCaptureDirectory(
            configuredDirectory,
            "BG3 仓库界面截图目录必须位于仓库之外。"
        );
        Directory.CreateDirectory(captureDirectory);

        string resolutionTag = OS.GetEnvironment("MAGIC_BG3_WAREHOUSE_CAPTURE_TAG").Trim();
        if (string.IsNullOrEmpty(resolutionTag))
            resolutionTag = "1280x720";

        int width = ParseEnvInt("MAGIC_BG3_WAREHOUSE_CAPTURE_WIDTH", 1280);
        int height = ParseEnvInt("MAGIC_BG3_WAREHOUSE_CAPTURE_HEIGHT", 720);
        bool fullscreen = OS.GetEnvironment("MAGIC_BG3_WAREHOUSE_CAPTURE_FULLSCREEN") == "1";
        Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        Root.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        var displaySettings = new DisplaySettingsService();
        displaySettings.ApplySettings(new(new Vector2I(width, height), fullscreen), Root);

        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
            Root.GetNode<GameSession>("GameSession").GetItemDefsTyped();

        var entries = new List<WarehouseInventoryEntrySnapshot>();
        // Mix of Flame Mage legendary equipment, Silvermoon epic equipment, rare/uncommon/common items, consumables, and a skill book.
        string[] sampleEquipmentIds =
        {
            "armor_flame_mage_head",
            "armor_flame_mage_body",
            "acc_flame_mage_cloak_4",
            "acc_flame_mage_ring_1_4",
            "acc_flame_mage_trinket_4",
            "armor_silvermoon_ranger_head",
            "armor_silvermoon_ranger_body",
            "acc_silvermoon_ranger_cloak",
            "armor_storm_walker_head",
            "armor_thunder_god_head",
        };
        int[] sampleRarities = { 4, 4, 4, 3, 3, 3, 2, 2, 1, 0 };
        for (int i = 0; i < sampleEquipmentIds.Length; i++)
        {
            if (itemDefinitions.TryGetValue(sampleEquipmentIds[i], out ItemDefinition def) && def != null)
            {
                entries.Add(MakeFormalEquipmentEntry(def, i, sampleRarities[i]));
            }
        }

        // Add consumables & skill book
        entries.Add(
            new WarehouseInventoryEntrySnapshot
            {
                ItemId = "potion_healing_major",
                DisplayName = "强效治疗药剂",
                Description = "由圣城炼金师调制的深红药剂，饮用后可立即恢复目标大量生命值，并稳定伤口流血。",
                Icon = "ui.item.flame_mage.ash_bottle",
                Quantity = 12,
                TotalQuantity = 12,
                IsStackable = true,
                StackLimit = 20,
                ItemCategory = "consumable",
                IsSkillBook = false,
                GrantedSkillId = "",
                GrantedSkillName = "",
                StorageMode = "stack",
                InstanceId = "",
                Rarity = 1,
                CurrentDurability = 0,
                HasEquipmentInstance = false,
            }
        );
        entries.Add(
            new WarehouseInventoryEntrySnapshot
            {
                ItemId = "book_arcane_meteor",
                DisplayName = "典籍：陨星秘术",
                Description = "封皮镶嵌星辰秘银的古旧法典，记载着召唤高空炽焰陨石的完整施法回路。供队伍中符合条件的成员研习。",
                Icon = "ui.item.flame_mage.badge",
                Quantity = 2,
                TotalQuantity = 2,
                IsStackable = true,
                StackLimit = 5,
                ItemCategory = "skill_book",
                IsSkillBook = true,
                GrantedSkillId = "mage_meteor",
                GrantedSkillName = "陨星坠落",
                StorageMode = "stack",
                InstanceId = "",
                Rarity = 3,
                CurrentDurability = 0,
                HasEquipmentInstance = false,
            }
        );
        entries.Add(
            new WarehouseInventoryEntrySnapshot
            {
                ItemId = "camp_rations",
                DisplayName = "行军干粮",
                Description = "风干肉脯与黑麦饼干组成的耐储存口粮，适合长途荒野行军时补给队伍体力。",
                Icon = "",
                Quantity = 8,
                TotalQuantity = 8,
                IsStackable = true,
                StackLimit = 20,
                ItemCategory = "consumable",
                IsSkillBook = false,
                GrantedSkillId = "",
                GrantedSkillName = "",
                StorageMode = "stack",
                InstanceId = "",
                Rarity = 0,
                CurrentDurability = 0,
                HasEquipmentInstance = false,
            }
        );

        int totalCapacity = width >= 1920 ? 126 : 44;
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            window.ShowWarehouse(
                new WarehouseWindowData(
                    "共享仓库",
                    "队伍共享行囊 · 悬停槽位查看详情，点击选中执行操作",
                    $"已用 {entries.Count}/{totalCapacity} 格",
                    "可用",
                    new WarehouseWindowSnapshot(
                        true,
                        totalCapacity,
                        entries.Count,
                        totalCapacity - entries.Count,
                        false,
                        "队伍管理",
                        "hero",
                        new List<WarehouseTargetMemberSnapshot>
                        {
                            new("hero", "主角 · 秘法学者", "leader"),
                            new("ally_ranger", "莱拉 · 银月游侠", "member"),
                        },
                        entries
                    )
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);

            // 1. Full BG3 grid (no hover)
            window.ClearHover();
            window.SelectEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveShowcaseImage(window, captureDirectory, $"bg3_warehouse_grid_{resolutionTag}.png");

            // 2. Hover legendary equipment tile
            window.SelectEntry(0);
            window.HoverEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveShowcaseImage(
                window,
                captureDirectory,
                $"bg3_warehouse_hover_equipment_{resolutionTag}.png"
            );

            // 3. Select and hover skill book tile (shows skill book tooltip + target selector + use button)
            int skillBookIndex = entries.Count - 2;
            window.SelectEntry(skillBookIndex);
            window.HoverEntry(skillBookIndex);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveShowcaseImage(
                window,
                captureDirectory,
                $"bg3_warehouse_hover_skillbook_{resolutionTag}.png"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private void SaveShowcaseImage(PartyWarehouseWindow window, string directory, string fileName)
    {
        using Image image = window.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(directory, fileName);
        _test.Eq(image.SavePng(path), Error.Ok, $"应保存 BG3 仓库原生截图 {fileName}。");
        ConsoleProcessOutput.WriteStandard($"BG3_WAREHOUSE_CAPTURE={path}");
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

    private static WarehouseInventoryEntrySnapshot MakeFormalEquipmentEntry(
        ItemDefinition definition,
        int index,
        int rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY
    ) =>
        new()
        {
            ItemId = definition.ItemId,
            DisplayName = definition.DisplayName,
            Description = definition.Description,
            Icon = definition.IconAssetId,
            Quantity = 1,
            TotalQuantity = 1,
            IsStackable = definition.IsStackable,
            StackLimit = definition.GetEffectiveMaxStack(),
            ItemCategory = definition.ItemCategory,
            IsSkillBook = false,
            GrantedSkillId = definition.GrantedSkillId,
            GrantedSkillName = "",
            StorageMode = "instance",
            InstanceId = $"native_flame_mage_{index + 1:00}",
            Rarity = rarity,
            CurrentDurability = EquipmentDurabilityRules.GetMaxDurabilityForRarity(rarity),
            HasEquipmentInstance = true,
        };

    private async Task TestFormalFlameMageWarehouseProjectionAndIconIdentity()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameRuntimeFacade runtime = null;
        PartyWarehouseWindow window = null;
        try
        {
            session.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(
                createError,
                Error.Ok,
                "灰烬图标回归应能创建隔离测试存档。"
            );
            if (createError != Error.Ok)
                return;

            PartyState partyState = session.GetPartyState();
            partyState.warehouse_state = new WarehouseState();
            SetWarehouseCapacity(partyState, FlameMageIcons.Length + 2);

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            PartyWarehouseService warehouse = runtime.GetPartyWarehouseService();
            for (int index = 0; index < FlameMageIcons.Length; index++)
            {
                StringName itemId = FlameMageIcons[index].ItemId;
                PartyWarehouseService.WarehouseAddItemResult addResult =
                    warehouse.AddEquipmentInstanceTyped(
                        EquipmentInstanceState.CreateInstance(
                            itemId,
                            new StringName($"test_flame_icon_{index + 1:00}")
                        )
                    );
                _test.Eq(
                    addResult.AddedQuantity,
                    1,
                    $"正式 PartyWarehouseService 应接收灰烬装备实例 {itemId}。"
                );
            }

            WarehouseWindowSnapshot snapshot = ((IGameRuntimeWarehousePort)runtime)
                .CaptureWarehouseWindowSnapshot();
            _test.Eq(
                snapshot.Entries.Count,
                FlameMageIcons.Length,
                "正式 facade 仓库 snapshot 应包含灰烬之环十件装备。"
            );

            window = await CreateWindow();
            window.ShowWarehouse(
                new WarehouseWindowData(
                    "灰烬之环·不灭薪火",
                    "正式 PartyWarehouseService / facade snapshot",
                    $"已用 {snapshot.UsedSlots}/{snapshot.TotalCapacity} 格",
                    "常规图标身份回归",
                    snapshot
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.Eq(
                window.OccupiedSlotCount,
                FlameMageIcons.Length,
                "灰烬之环十件装备应占据十个正式方格槽位。"
            );
            _test.Eq(
                window.TotalSlotCount,
                FlameMageIcons.Length + 2,
                "全部视图应补齐两个空容量方格。"
            );

            var presentedTextureIds = new HashSet<ulong>();
            foreach ((StringName itemId, StringName iconAssetId) in FlameMageIcons)
            {
                int entryIndex = FindEntryIndex(snapshot.Entries, itemId);
                _test.True(entryIndex >= 0, $"正式仓库 snapshot 应包含灰烬成员 {itemId}。");
                if (entryIndex < 0)
                    continue;

                WarehouseInventoryEntrySnapshot entry = snapshot.Entries[entryIndex];
                _test.Eq(entry.Icon, iconAssetId.ToString(), $"{itemId} 应投影专属图标 ID。");

                await SelectAndHoverEntry(window, entryIndex);

                PartyWarehouseSlotTile tile = window.GetSlotTileForEntry(entryIndex);
                Texture2D canonical = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                    window,
                    iconAssetId
                );
                Texture2D tileTexture = tile?.IconTexture;
                Texture2D previewTexture = window.item_icon.Texture;
                Texture2D tooltipTexture = window.hover_tooltip.IconRect.Texture;

                _test.True(canonical != null, $"{iconAssetId} 应解析为正式 Texture2D。");
                _test.Eq(
                    tileTexture?.GetInstanceId() ?? 0UL,
                    canonical?.GetInstanceId() ?? 0UL,
                    $"方格槽位应为 {itemId} 显示其 canonical texture。"
                );
                _test.Eq(
                    previewTexture?.GetInstanceId() ?? 0UL,
                    canonical?.GetInstanceId() ?? 0UL,
                    $"底部选中预览应为 {itemId} 显示其 canonical texture。"
                );
                _test.Eq(
                    tooltipTexture?.GetInstanceId() ?? 0UL,
                    canonical?.GetInstanceId() ?? 0UL,
                    $"悬停提示卡应为 {itemId} 显示其 canonical texture。"
                );
                _test.True(
                    window.item_icon.GetParent<Control>().Visible,
                    $"{itemId} 的底部预览图标框应在正式仓库中可见。"
                );
                if (tileTexture != null)
                    presentedTextureIds.Add(tileTexture.GetInstanceId());
            }

            _test.Eq(
                presentedTextureIds.Count,
                FlameMageIcons.Length,
                "灰烬之环十件装备应显示十张不同的 canonical texture。"
            );
        }
        finally
        {
            if (window != null)
                await DisposeWindow(window);
            runtime?.Dispose();
            session.ClearPersistedGame();
            session.Dispose();
        }
    }

    private async Task TestPartyWarehouseWindowClearsStaleIcons()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            var entries = new List<WarehouseInventoryEntrySnapshot>
            {
                MakeStackEntry(icon: FlameMageIcons[0].IconAssetId.ToString()),
                MakeStackEntry(
                    displayName: "无效图标",
                    icon: "res://missing/warehouse/stale_icon_probe.png"
                ),
                MakeStackEntry(displayName: "空图标", icon: ""),
            };
            window.ShowWarehouse(MakeWarehouseWindowData(entries));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            await SelectAndHoverEntry(window, 0);
            _test.True(
                window.GetSlotTileForEntry(0)?.IconTexture != null
                    && window.item_icon.Texture != null
                    && window.hover_tooltip.IconRect.Texture != null,
                "有效图标前置应在槽位、底部预览与悬停卡片上均显示正式贴图。"
            );

            await SelectAndHoverEntry(window, 1);
            _test.True(
                window.GetSlotTileForEntry(1)?.IconTexture == null,
                "无效图标槽位不得残留上一件图标。"
            );
            _test.True(window.item_icon.Texture == null, "切换到无效图标后底部预览不得残留上一件图标。");
            _test.False(
                window.item_icon.GetParent<Control>().Visible,
                "无效图标的底部预览图标框应对玩家隐藏。"
            );
            _test.True(
                window.hover_tooltip.IconRect.Texture == null
                    && !window.hover_tooltip.IconFrame.Visible,
                "无效图标的悬停提示卡不得残留旧图标并应隐藏图标框。"
            );

            await SelectAndHoverEntry(window, 2);
            _test.True(
                window.GetSlotTileForEntry(2)?.IconTexture == null
                    && window.item_icon.Texture == null
                    && window.hover_tooltip.IconRect.Texture == null,
                "切换到空 icon ID 后槽位、底部预览与悬停卡片均不得恢复旧图标。"
            );
            _test.False(
                window.item_icon.GetParent<Control>().Visible,
                "空 icon ID 的底部预览图标框应对玩家隐藏。"
            );

            window.ShowWarehouse(null);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.False(window.Visible, "unavailable 数据应隐藏仓库窗口。");

            window.ShowWarehouse(MakeWarehouseWindowData(MakeStackEntry(icon: "")));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.Visible, "仓库窗口应能从 unavailable 状态重新打开。");
            _test.True(
                window.GetSlotTileForEntry(0)?.IconTexture == null
                    && window.item_icon.Texture == null
                    && !window.item_icon.GetParent<Control>().Visible,
                "重新打开无图标条目时，玩家不应看到 unavailable 前的旧图标。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task SelectAndHoverEntry(PartyWarehouseWindow window, int index)
    {
        _test.True(window.SelectEntry(index), $"应能选中仓库条目 {index}。");
        _test.True(window.HoverEntry(index), $"应能悬停仓库条目 {index}。");
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static int FindEntryIndex(
        IReadOnlyList<WarehouseInventoryEntrySnapshot> entries,
        StringName itemId
    )
    {
        for (int index = 0; index < entries.Count; index++)
        {
            if (entries[index]?.ItemId == itemId)
                return index;
        }
        return -1;
    }

    private static void SetWarehouseCapacity(PartyState partyState, int capacity)
    {
        bool assigned = false;
        foreach (PartyMemberState memberState in partyState?.GetMemberStates()
            ?? new List<PartyMemberState>())
        {
            UnitBaseAttributes attributes = memberState?.progression?.unit_base_attributes;
            if (attributes == null)
                continue;
            attributes.SetAttributeValue(
                PartyWarehouseService.StorageSpaceAttributeId,
                assigned ? 0 : capacity
            );
            assigned = true;
        }
    }

    private async Task<PartyWarehouseWindow> CreateWindow()
    {
        var window = WindowScene.Instantiate<PartyWarehouseWindow>();
        Root.AddChild(window);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        return window;
    }

    private async Task DisposeWindow(Node window)
    {
        window.QueueFree();
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private async Task TestPartyWarehouseWindowAdaptsToHighResolutionAnd4K()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            var entries = new List<WarehouseInventoryEntrySnapshot>
            {
                MakeStackEntry(icon: FlameMageIcons[0].IconAssetId.ToString()),
                MakeEquipmentEntry(),
            };
            WarehouseWindowData data = MakeWarehouseWindowData(entries, totalCapacity: 90);
            var displaySettings = new DisplaySettingsService();
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;

            // Baseline 720p check
            displaySettings.ApplySettings(new(new Vector2I(1280, 720), false), Root);
            window.ShowWarehouse(data);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            Vector2 panel720 = window.panel.Size;
            int cols720 = window.slot_grid.Columns;
            _test.True(
                new Rect2(Vector2.Zero, Root.GetVisibleRect().Size).Encloses(
                    window.panel.GetGlobalRect()
                ),
                $"720p 下仓库面板应完整留在视口内，实际 {window.panel.GetGlobalRect()}。"
            );

            // Production 4K (3840x2160 -> 1920x1080 logical @ 2x UI scale)
            displaySettings.ApplySettings(new(new Vector2I(3840, 2160), false), Root);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            Vector2 logicalViewport4K = Root.GetVisibleRect().Size;
            _test.Eq(
                Root.ContentScaleSize,
                new Vector2I(1920, 1080),
                "4K 下 DisplaySettingsService 应将逻辑画布映射为 1920x1080（2 倍 UI）。"
            );
            _test.True(
                window.panel.Size.X >= 1500f && window.panel.Size.Y >= 860f,
                $"4K 逻辑画布下面板应自适应放大利用大屏空间，实际 {window.panel.Size}（720p 为 {panel720}）。"
            );
            _test.True(
                new Rect2(Vector2.Zero, logicalViewport4K).Encloses(window.panel.GetGlobalRect()),
                $"4K 逻辑画布下面板应完整留在视口内，实际 {window.panel.GetGlobalRect()} vs {logicalViewport4K}。"
            );
            _test.True(
                window.slot_grid.Columns > cols720 && window.slot_grid.Columns >= 16,
                $"4K 下正方形网格应扩展列数以展示更多槽位，720p={cols720} 列，4K={window.slot_grid.Columns} 列。"
            );

            PartyWarehouseSlotTile tile = window.GetSlotTileForEntry(0);
            _test.True(
                tile != null
                    && Mathf.IsEqualApprox(tile.Size.X, PartyWarehouseSlotTile.TileSize)
                    && Mathf.IsEqualApprox(tile.Size.Y, PartyWarehouseSlotTile.TileSize),
                $"4K 下每个格子仍应保持严格正方形 {PartyWarehouseSlotTile.TileSize}x{PartyWarehouseSlotTile.TileSize}，实际 {tile?.Size}。"
            );

            _test.True(window.HoverEntry(0), "4K 下应能悬停触发详情卡片。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(
                window.hover_tooltip.Visible
                    && window.hover_tooltip.Size.X >= PartyWarehouseItemTooltipPanel.WideViewportWidth - 1f,
                $"4K 下悬浮卡片应采用宽屏宽度 >= {PartyWarehouseItemTooltipPanel.WideViewportWidth}，实际 {window.hover_tooltip.Size}。"
            );
            _test.True(
                new Rect2(Vector2.Zero, logicalViewport4K).Encloses(
                    window.hover_tooltip.GetGlobalRect()
                ),
                $"4K 下悬浮卡片必须完整留在逻辑视口内，实际 {window.hover_tooltip.GetGlobalRect()} vs {logicalViewport4K}。"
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

    private async Task TestPartyWarehouseWindowRendersFormalWindowData()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            StringName discardedAllItemId = "";
            window.discard_all_requested += itemId => discardedAllItemId = itemId;
            window.ShowWarehouse(MakeWarehouseWindowData());
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.Visible, "共享仓库窗口应在 ShowWarehouse 后保持可见。");
            _test.Eq(window.title_label.Text, "共享仓库", "typed window data 的标题应渲染。");
            _test.Eq(window.summary_label.Text, "已用 1/12 格", "typed window data 的容量摘要应渲染。");
            _test.Eq(window.status_label.Text, "可用", "typed window data 的状态文案应渲染。");
            _test.Eq(window.OccupiedSlotCount, 1, "typed entries 应渲染一个已占方格槽位。");
            _test.Eq(window.TotalSlotCount, 12, "全部视图应按仓库容量补齐 12 个方格槽位。");
            _test.Eq(window.slot_grid.GetChildCount(), 12, "SlotGrid 子节点总数应与 TotalSlotCount 一致。");
            _test.Eq(window.target_member_selector.GetItemCount(), 1, "typed target_members 应渲染一个目标角色。");
            _test.Eq(window.discard_one_button.Text, "丢弃 1 件", "堆叠条目应提供按数量丢弃一件的操作。");
            _test.True(window.discard_all_button.Visible, "堆叠条目应显示丢弃全部同类操作。");
            _test.False(window.discard_all_button.Disabled, "有选中的堆叠条目时应允许丢弃全部同类。");

            int checkedTiles = 0;
            foreach (Node child in window.slot_grid.GetChildren())
            {
                if (child is not PartyWarehouseSlotTile tile)
                    continue;
                checkedTiles++;
                _test.True(
                    Mathf.IsEqualApprox(tile.Size.X, tile.Size.Y)
                        && Mathf.IsEqualApprox(tile.Size.X, PartyWarehouseSlotTile.TileSize),
                    $"每个已占/空槽位都应是严格 {PartyWarehouseSlotTile.TileSize}x{PartyWarehouseSlotTile.TileSize} 正方形，实际 {tile.Size}。"
                );
            }
            _test.Eq(checkedTiles, 12, "应逐一校验所有 12 个方格槽位的正方形尺寸。");

            window.discard_all_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(
                discardedAllItemId,
                new StringName("potion"),
                "堆叠条目的 discard-all 信号只应提交 item_id。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowHoverTooltipAndViewportBounds()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            var entries = new List<WarehouseInventoryEntrySnapshot>
            {
                MakeEquipmentEntry(icon: FlameMageIcons[0].IconAssetId.ToString()),
                MakeStackEntry(icon: FlameMageIcons[1].IconAssetId.ToString()),
            };
            window.ShowWarehouse(MakeWarehouseWindowData(entries));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.False(
                window.hover_tooltip.Visible,
                "未悬停槽位时悬浮详情卡片应默认隐藏。"
            );

            // Hover equipment tile
            _test.True(window.HoverEntry(0), "应能悬停已占用的装备槽位。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            Rect2 viewportRect = new(Vector2.Zero, Root.GetVisibleRect().Size);
            _test.True(window.hover_tooltip.Visible, "悬停已占用槽位应显示悬浮详情卡片。");
            _test.True(window.hover_tooltip.DisplayedEntry != null, "悬浮详情卡片应记录当前展示条目。");
            _test.True(window.hover_tooltip.IconRect.Texture != null, "有效图标条目应在悬浮卡片显示图标。");
            _test.Eq(window.hover_tooltip.TitleLabel.Text, "青铜短剑", "悬浮卡片标题应显示装备名称。");
            _test.True(
                window.hover_tooltip.MetaSummaryLabel.Text.Contains("稀有", StringComparison.Ordinal)
                    && window.hover_tooltip.MetaSummaryLabel.Text.Contains("耐久：80", StringComparison.Ordinal),
                "悬浮卡片应展示装备品质与耐久信息。"
            );
            _test.True(
                window.hover_tooltip.DescriptionLabel.Text.Contains("一把独立记录属性的短剑。", StringComparison.Ordinal),
                "悬浮卡片应展示装备说明正文。"
            );
            _test.True(
                viewportRect.Encloses(window.hover_tooltip.GetGlobalRect()),
                $"装备悬浮卡片应完全位于视口内，viewport={viewportRect}, tooltip={window.hover_tooltip.GetGlobalRect()}。"
            );
            _test.True(
                window.hover_tooltip.Size.Y >= 140f && window.hover_tooltip.Size.Y < 450f,
                $"短说明装备悬浮卡片高度应紧凑贴合内容，实际高度 {window.hover_tooltip.Size.Y}。"
            );

            // Hover stackable tile
            _test.True(window.HoverEntry(1), "应能切换悬停至堆叠槽位。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(window.hover_tooltip.TitleLabel.Text, "治疗药水", "切换悬停后卡片标题应更新。");
            _test.True(
                window.hover_tooltip.MetaSummaryLabel.Text.Contains("3/20", StringComparison.Ordinal),
                "堆叠条目悬浮卡片应展示当前堆叠与上限。"
            );
            _test.True(
                viewportRect.Encloses(window.hover_tooltip.GetGlobalRect()),
                $"堆叠条目悬浮卡片应完全位于视口内，viewport={viewportRect}, tooltip={window.hover_tooltip.GetGlobalRect()}。"
            );

            // ClearHover hides tooltip
            window.ClearHover();
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.False(window.hover_tooltip.Visible, "取消悬停后应隐藏悬浮详情卡片。");
            _test.True(
                window.hover_tooltip.DisplayedEntry == null,
                "取消悬停后应清空悬浮卡片的 DisplayedEntry。"
            );

            // HideWindow also hides tooltip
            window.HoverEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.hover_tooltip.Visible, "再次悬停应重新显示悬浮卡片。");
            window.HideWindow();
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.False(window.hover_tooltip.Visible, "隐藏仓库窗口后必须同步隐藏悬浮卡片。");
            _test.True(
                window.hover_tooltip.DisplayedEntry == null,
                "隐藏仓库窗口后必须清空悬浮卡片的 DisplayedEntry。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowUsesInstanceOnlyDiscardForEquipment()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            StringName discardedItemId = "";
            StringName discardedInstanceId = "";
            bool discardAllRequested = false;
            window.discard_one_requested += (itemId, instanceId) =>
            {
                discardedItemId = itemId;
                discardedInstanceId = instanceId;
            };
            window.discard_all_requested += _ => discardAllRequested = true;

            window.ShowWarehouse(MakeEquipmentWarehouseWindowData());
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.Eq(window.discard_one_button.Text, "丢弃此装备", "装备条目应明确按当前实例丢弃。");
            _test.False(window.discard_one_button.Disabled, "有选中的装备实例时应允许丢弃此装备。");
            _test.False(window.discard_all_button.Visible, "装备条目不应显示丢弃全部同类操作。");
            _test.True(window.discard_all_button.Disabled, "装备条目的 discard-all 控件应保持禁用。");

            window.HoverEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(
                window.hover_tooltip.MetaSummaryLabel.Text.Contains("装备实例条目"),
                "装备悬浮详情应明确当前条目代表一个独立实例。"
            );
            _test.True(
                window.hover_tooltip.MetaSummaryLabel.Text.Contains("耐久：80"),
                "装备悬浮详情应展示实例耐久。"
            );

            window.discard_all_button.EmitSignal(BaseButton.SignalName.Pressed);
            window.discard_one_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.False(discardAllRequested, "即使外部触发隐藏按钮，装备条目也不应发出 discard-all 信号。");
            _test.Eq(discardedItemId, new StringName("bronze_sword"), "丢弃装备应提交装备 item_id。");
            _test.Eq(
                discardedInstanceId,
                new StringName("eq_warehouse_bronze_sword_001"),
                "丢弃装备应提交被选中的唯一 instance_id。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowLearningItemsAndTargetSelector()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            StringName usedItemId = "";
            StringName usedMemberId = "";
            window.use_requested += (itemId, memberId) =>
            {
                usedItemId = itemId;
                usedMemberId = memberId;
            };

            var snapshot = new WarehouseWindowSnapshot(
                true,
                12,
                1,
                11,
                false,
                "队伍管理",
                "hero",
                new List<WarehouseTargetMemberSnapshot>
                {
                    new("hero", "主角", "leader"),
                    new("ally_1", "奥术师", "member"),
                },
                new List<WarehouseInventoryEntrySnapshot> { MakeSkillBookEntry() }
            );
            window.ShowWarehouse(
                new WarehouseWindowData("共享仓库", "技能书使用回归", "已用 1/12 格", "可用", snapshot)
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.target_member_label.Visible, "选中技能书时应显示目标角色标签。");
            _test.True(window.target_member_selector.Visible, "选中技能书时应显示目标角色下拉框。");
            _test.True(window.use_button.Visible, "选中技能书时应显示使用按钮。");
            _test.False(window.use_button.Disabled, "有合法目标角色时应允许使用技能书。");

            window.target_member_selector.Select(1);
            window.target_member_selector.EmitSignal(OptionButton.SignalName.ItemSelected, 1L);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            window.use_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.Eq(usedItemId, new StringName("book_fireball"), "使用技能书应提交技能书 item_id。");
            _test.Eq(usedMemberId, new StringName("ally_1"), "使用技能书应提交新选中的目标角色 ID。");

            StringName scrollId = "practice_scroll_gentle_slope";
            window.ShowWarehouse(MakeWarehouseWindowData(new WarehouseInventoryEntrySnapshot
            {
                ItemId = scrollId,
                DisplayName = "心印秘卷·缓坡深蓄",
                Quantity = 1,
                TotalQuantity = 1,
                IsStackable = true,
                ItemCategory = "misc",
                IsPracticeAffixScroll = true,
                GrantedPracticeAffixId = "af_gentle_slope",
                StorageMode = "stack",
            }));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.target_member_selector.Visible && window.use_button.Visible && !window.use_button.Disabled,
                "选中心印秘卷时可以选择角色并使用。");
            window.use_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(usedItemId, scrollId, "使用心印秘卷应提交秘卷 ID。");
            _test.Eq(usedMemberId, (StringName)"hero", "使用心印秘卷应提交目标角色 ID。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowCategoryFiltersKeepOriginalIndicesAndActions()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            StringName usedItemId = "";
            StringName discardedAllItemId = "";
            window.use_requested += (itemId, _) => usedItemId = itemId;
            window.discard_all_requested += itemId => discardedAllItemId = itemId;

            var entries = new List<WarehouseInventoryEntrySnapshot>
            {
                MakeEquipmentEntry(),
                MakeSkillBookEntry(),
                MakeStackEntry(),
            };
            window.ShowWarehouse(MakeWarehouseWindowData(entries));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.Eq(window.ActiveFilterKey, PartyWarehouseWindow.FilterAll, "默认分类应为 all。");
            _test.Eq(window.OccupiedSlotCount, 3, "all 分类应显示全部 3 个已占槽位。");
            _test.Eq(window.TotalSlotCount, 12, "all 分类应按容量补齐 12 个方格槽位。");

            window.SetCategoryFilter(PartyWarehouseWindow.FilterEquipment);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(window.OccupiedSlotCount, 1, "equipment 分类应只显示 1 件装备。");
            _test.Eq(window.TotalSlotCount, 1, "非 all 分类不应补齐空容量槽位。");
            _test.True(window.GetSlotTileForEntry(0) != null, "equipment 分类应保留装备原始索引 0。");
            _test.True(window.GetSlotTileForEntry(1) == null, "equipment 分类不应包含技能书索引 1。");
            _test.Eq(window.SelectedEntryIndex, 0, "切换至 equipment 分类后应选中原始索引 0。");

            window.SetCategoryFilter(PartyWarehouseWindow.FilterSkillBook);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(window.OccupiedSlotCount, 1, "skill_book 分类应只显示 1 本技能书。");
            _test.True(window.GetSlotTileForEntry(1) != null, "skill_book 分类应保留原始索引 1。");
            _test.Eq(window.SelectedEntryIndex, 1, "切换至 skill_book 分类后应自动选中原始索引 1。");
            _test.True(window.use_button.Visible && !window.use_button.Disabled, "筛选到技能书后使用按钮应可用。");
            window.use_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(usedItemId, new StringName("book_fireball"), "筛选状态下使用技能书应提交正确 item_id。");

            window.SetCategoryFilter(PartyWarehouseWindow.FilterOther);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(window.OccupiedSlotCount, 1, "other 分类应只显示 1 件消耗品。");
            _test.True(window.GetSlotTileForEntry(2) != null, "other 分类应保留原始索引 2。");
            _test.Eq(window.SelectedEntryIndex, 2, "切换至 other 分类后应自动选中原始索引 2。");
            window.discard_all_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(discardedAllItemId, new StringName("potion"), "筛选状态下丢弃全部应提交正确 item_id。");

            window.SetCategoryFilter(PartyWarehouseWindow.FilterAll);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(window.OccupiedSlotCount, 3, "切回 all 分类后应恢复全部 3 个已占槽位。");
            _test.Eq(window.TotalSlotCount, 12, "切回 all 分类后应恢复 12 个容量方格。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowKeepsDetailsPlainText()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            window.ShowWarehouse(
                MakeWarehouseWindowData(
                    MakeStackEntry(
                        displayName: "[b]治疗药水[/b]",
                        description: "[url]不要解释为链接[/url]"
                    )
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.Visible, "仓库窗口应接受 typed window data。");
            window.HoverEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.False(
                window.hover_tooltip.DescriptionLabel.BbcodeEnabled,
                "仓库悬浮详情必须保持纯文本模式，内容字段不应被解释为 BBCode。"
            );
            _test.Eq(
                window.hover_tooltip.TitleLabel.Text,
                "[b]治疗药水[/b]",
                "悬浮卡片标题应原样保留方括号文本。"
            );
            _test.True(
                window.hover_tooltip.DescriptionLabel.Text.Contains("[url]不要解释为链接[/url]"),
                "悬浮卡片说明应保留原始方括号文本，而不是按 BBCode 渲染或吞掉。"
            );
            _test.True(
                window.selected_name_label.Text.Contains("[b]治疗药水[/b]"),
                "底部选中摘要也应原样保留方括号文本。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowToleratesInvalidIconPath()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            window.ShowWarehouse(
                MakeWarehouseWindowData(
                    MakeStackEntry(icon: "res://missing/warehouse/not_a_texture.png")
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            window.HoverEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.Visible, "坏 icon 路径不应导致仓库窗口拒绝整份 typed window data。");
            _test.True(
                window.GetSlotTileForEntry(0)?.IconTexture == null,
                "坏 icon 路径在方格槽位应降级为空贴图。"
            );
            _test.True(window.item_icon.Texture == null, "坏 icon 路径在底部预览应降级为空贴图。");
            _test.True(
                window.hover_tooltip.IconRect.Texture == null
                    && !window.hover_tooltip.IconFrame.Visible,
                "坏 icon 路径在悬浮卡片应降级为空贴图并隐藏图标框。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowHidesOnUnavailableWindowData()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            window.ShowWarehouse(MakeWarehouseWindowData());
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            window.HoverEntry(0);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.Visible, "测试前置：可用 window data 应打开窗口。");
            _test.True(window.hover_tooltip.Visible, "测试前置：悬停后悬浮卡片应可见。");

            window.ShowWarehouse(null);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.False(window.Visible, "null window data 应关闭共享仓库窗口。");
            _test.Eq(window.OccupiedSlotCount, 0, "null window data 不应保留已占槽位。");
            _test.Eq(window.TotalSlotCount, 0, "null window data 不应保留空容量槽位。");
            _test.False(window.hover_tooltip.Visible, "null window data 应隐藏悬浮卡片。");
            _test.True(
                window.hover_tooltip.DisplayedEntry == null,
                "null window data 应清空悬浮卡片的 DisplayedEntry。"
            );

            window.ShowWarehouse(
                new WarehouseWindowData("共享仓库", "", "", "", WarehouseWindowSnapshot.Empty)
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.False(window.Visible, "不可用 snapshot 应关闭共享仓库窗口。");
            _test.Eq(
                window.target_member_selector.GetItemCount(),
                0,
                "不可用 snapshot 不应保留目标角色选项。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowWorldUniqueIndicatorAndPlainProjection()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            var uniqueEntry = new WarehouseInventoryEntrySnapshot
            {
                ItemId = "unique_star_blade",
                DisplayName = "星陨遗刃",
                Description = "全世仅存一把的古星铁长剑。",
                Icon = FlameMageIcons[0].IconAssetId.ToString(),
                Quantity = 1,
                TotalQuantity = 1,
                IsStackable = false,
                StackLimit = 1,
                ItemCategory = "equipment",
                IsSkillBook = false,
                GrantedSkillId = "",
                GrantedSkillName = "",
                StorageMode = "instance",
                InstanceId = "eq_warehouse_world_unique_001",
                Rarity = 4,
                CurrentDurability = 100,
                HasEquipmentInstance = true,
                IsWorldUnique = true,
            };
            WarehouseWindowData windowData = MakeWarehouseWindowData(uniqueEntry);
            IReadOnlyDictionary<string, object> plain = windowData.BuildSnapshotPlain();
            _test.True(
                plain.TryGetValue("entries", out object rawEntries)
                    && rawEntries is List<object> plainEntries
                    && plainEntries.Count == 1
                    && plainEntries[0] is IReadOnlyDictionary<string, object> firstEntry
                    && firstEntry.TryGetValue("is_world_unique", out object uniqueFlag)
                    && uniqueFlag is bool isUnique
                    && isUnique,
                "WarehouseWindowData.BuildSnapshotPlain() 应将世界唯一标记投影为 is_world_unique: true。"
            );

            window.ShowWarehouse(windowData);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await SelectAndHoverEntry(window, 0);

            PartyWarehouseSlotTile tile = window.GetSlotTileForEntry(0);
            _test.True(
                tile != null && tile.VisualData != null && tile.VisualData.IsWorldUnique,
                "世界唯一槽位应记录 IsWorldUnique 视觉状态。"
            );
            _test.Eq(
                tile?.VisualData?.TopLeftBadge?.Text ?? "",
                "唯",
                "世界唯一槽位左上角徽章数据应为“唯”。"
            );
            Node badgeNode = tile?.FindChild("TopLeftBadge", recursive: true, owned: false);
            Label badgeLabel = null;
            if (badgeNode != null)
            {
                foreach (Node child in badgeNode.GetChildren())
                {
                    if (child is Label label)
                    {
                        badgeLabel = label;
                        break;
                    }
                }
            }
            _test.True(
                badgeLabel != null && badgeLabel.Text == "唯",
                "PartyWarehouseSlotTile 应渲染文本为“唯”的世界唯一徽章节点。"
            );
            _test.True(
                window.hover_tooltip.Visible
                    && window.hover_tooltip.SubtitleLabel.Text.Contains("世界唯一", StringComparison.Ordinal)
                    && window.hover_tooltip.MetaSummaryLabel.Text.Contains("世界唯一", StringComparison.Ordinal)
                    && window.hover_tooltip.CalloutLabel.Text.Contains("世界唯一", StringComparison.Ordinal),
                "PartyWarehouseItemTooltipPanel 应在副标题、元数据摘要与提示框中显示“世界唯一”。"
            );
            _test.True(
                window.selected_name_label.Text.Contains("世界唯一", StringComparison.Ordinal),
                "底部选中详情摘要应包含“世界唯一”标识。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowTooltipTruncationAndExpansion()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            // Medium-long description: >320px at default width, expands width and fits without truncation on 1280x720.
            var mediumBuilder = new System.Text.StringBuilder();
            for (int i = 0; i < 14; i++)
            {
                if (i > 0)
                    mediumBuilder.Append('\n');
                mediumBuilder.Append($"第 {i + 1} 条效果：铭刻星火符文的护甲在战场上稳固魔力流转。");
            }
            string mediumDescription = mediumBuilder.ToString();

            // Ultra-long description: far taller than 1280x720 viewport height even at expanded width.
            var ultraBuilder = new System.Text.StringBuilder();
            for (int i = 0; i < 65; i++)
            {
                if (i > 0)
                    ultraBuilder.Append('\n');
                ultraBuilder.Append($"第 {i + 1} 段古卷记载：超长物品说明用于验证 720p 下不会静默裁切而应显示截断提示。");
            }
            string ultraDescription = ultraBuilder.ToString();

            var entries = new List<WarehouseInventoryEntrySnapshot>
            {
                MakeStackEntry(displayName: "中长说明秘药", description: mediumDescription),
                MakeStackEntry(displayName: "超长说明古卷", description: ultraDescription),
            };
            window.ShowWarehouse(MakeWarehouseWindowData(entries));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            Rect2 viewportRect = new(Vector2.Zero, Root.GetVisibleRect().Size);

            // 1. Medium-long description widens and fits WITHOUT truncation.
            _test.True(window.HoverEntry(0), "应能悬停中长说明条目。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.hover_tooltip.Visible, "中长说明悬浮卡片应可见。");
            _test.False(
                window.hover_tooltip.IsDescriptionTruncated,
                "中长说明经加宽后应在 720p 视口内完整展示，不得截断。"
            );
            _test.True(
                window.hover_tooltip.DescriptionLabel.FitContent,
                "未截断时 DescriptionLabel.FitContent 应保持 true。"
            );
            _test.True(
                viewportRect.Encloses(window.hover_tooltip.GetGlobalRect()),
                $"中长说明悬浮卡片应完整留在 720p 视口内，actual={window.hover_tooltip.GetGlobalRect()}。"
            );

            // 2. Ultra-long description triggers truncation + visible Chinese hint.
            _test.True(window.HoverEntry(1), "应能悬停超长说明条目。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.hover_tooltip.Visible, "超长说明悬浮卡片应可见。");
            _test.True(
                window.hover_tooltip.IsDescriptionTruncated,
                "超出 720p 视口高度的超长说明应标记 IsDescriptionTruncated = true。"
            );
            _test.False(
                window.hover_tooltip.DescriptionLabel.ScrollActive,
                "截断模式下不得启用无法交互的 ScrollActive。"
            );
            _test.True(
                window.hover_tooltip.FooterHintLabel.Visible
                    && window.hover_tooltip.FooterHintLabel.Text.Contains("说明过长", StringComparison.Ordinal),
                "截断模式下应在 FooterHintLabel 中展示可见的中文“说明过长”提示。"
            );
            _test.True(
                viewportRect.Encloses(window.hover_tooltip.GetGlobalRect()),
                $"超长说明悬浮卡片必须被约束在 720p 视口内，actual={window.hover_tooltip.GetGlobalRect()}。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task TestPartyWarehouseWindowOutOfBattleEquipUi()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            StringName equippedItemId = "";
            StringName equippedInstanceId = "";
            StringName equippedMemberId = "";
            int equipSignalCount = 0;
            window.equip_requested += (itemId, instanceId, memberId) =>
            {
                equipSignalCount++;
                equippedItemId = itemId;
                equippedInstanceId = instanceId;
                equippedMemberId = memberId;
            };

            var snapshot = new WarehouseWindowSnapshot(
                true,
                12,
                1,
                11,
                false,
                "队伍管理",
                "hero",
                new List<WarehouseTargetMemberSnapshot>
                {
                    new("hero", "主角", "leader"),
                    new("ally_1", "游侠", "member"),
                },
                new List<WarehouseInventoryEntrySnapshot> { MakeEquipmentEntry() }
            );
            window.ShowWarehouse(
                new WarehouseWindowData("共享仓库", "战外穿戴回归", "已用 1/12 格", "可用", snapshot)
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.SelectEntry(0), "应能选中装备实例条目。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(window.target_member_label.Visible, "选中装备条目时应显示目标角色标签。");
            _test.True(
                window.target_member_selector.Visible && !window.target_member_selector.Disabled,
                "选中装备条目时应显示并启用目标角色下拉框。"
            );
            _test.True(
                window.equip_button.Visible && !window.equip_button.Disabled,
                "选中装备条目且存在合法目标角色时应显示并启用装备按钮。"
            );

            window.target_member_selector.Select(1);
            window.target_member_selector.EmitSignal(OptionButton.SignalName.ItemSelected, 1L);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            window.equip_button.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.Eq(equipSignalCount, 1, "点击装备按钮应发出一次 equip_requested 信号。");
            _test.Eq(equippedItemId, new StringName("bronze_sword"), "equip_requested 应携带装备 item_id。");
            _test.Eq(
                equippedInstanceId,
                new StringName("eq_warehouse_bronze_sword_001"),
                "equip_requested 应携带装备 instance_id。"
            );
            _test.Eq(equippedMemberId, new StringName("ally_1"), "equip_requested 应携带选中的目标角色 ID。");
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private static WarehouseInventoryEntrySnapshot MakeStackEntry(
        string displayName = "治疗药水",
        string description = "恢复生命。",
        string icon = ""
    ) =>
        new()
        {
            ItemId = "potion",
            DisplayName = displayName,
            Description = description,
            Icon = icon,
            Quantity = 3,
            TotalQuantity = 3,
            IsStackable = true,
            StackLimit = 20,
            ItemCategory = "consumable",
            IsSkillBook = false,
            GrantedSkillId = "",
            GrantedSkillName = "",
            StorageMode = "stack",
            InstanceId = "",
            Rarity = 1,
            CurrentDurability = 0,
            HasEquipmentInstance = false,
        };

    private static WarehouseInventoryEntrySnapshot MakeEquipmentEntry(string icon = "") =>
        new()
        {
            ItemId = "bronze_sword",
            DisplayName = "青铜短剑",
            Description = "一把独立记录属性的短剑。",
            Icon = icon,
            Quantity = 1,
            TotalQuantity = 2,
            IsStackable = false,
            StackLimit = 1,
            ItemCategory = "equipment",
            IsSkillBook = false,
            GrantedSkillId = "",
            GrantedSkillName = "",
            StorageMode = "instance",
            InstanceId = "eq_warehouse_bronze_sword_001",
            Rarity = 2,
            CurrentDurability = 80,
            HasEquipmentInstance = true,
        };

    private static WarehouseInventoryEntrySnapshot MakeSkillBookEntry(string icon = "") =>
        new()
        {
            ItemId = "book_fireball",
            DisplayName = "火球术典籍",
            Description = "记载高阶火焰法术的技能书。",
            Icon = icon,
            Quantity = 1,
            TotalQuantity = 1,
            IsStackable = true,
            StackLimit = 5,
            ItemCategory = "skill_book",
            IsSkillBook = true,
            GrantedSkillId = "mage_fireball",
            GrantedSkillName = "火球术",
            StorageMode = "stack",
            InstanceId = "",
            Rarity = 2,
            CurrentDurability = 0,
            HasEquipmentInstance = false,
        };

    private static WarehouseWindowData MakeWarehouseWindowData(
        WarehouseInventoryEntrySnapshot entry = null
    ) => MakeWarehouseWindowData(
        new List<WarehouseInventoryEntrySnapshot> { entry ?? MakeStackEntry() }
    );

    private static WarehouseWindowData MakeWarehouseWindowData(
        IReadOnlyList<WarehouseInventoryEntrySnapshot> entries,
        int totalCapacity = 12
    ) => new(
            "共享仓库",
            "共享背包按堆栈占格，不计算重量。",
            $"已用 {entries.Count}/{totalCapacity} 格",
            "可用",
            new WarehouseWindowSnapshot(
                true,
                totalCapacity,
                entries.Count,
                Math.Max(0, totalCapacity - entries.Count),
                entries.Count > totalCapacity,
                "队伍管理",
                "hero",
                new List<WarehouseTargetMemberSnapshot>
                {
                    new("hero", "主角", "leader"),
                },
                entries
            )
        );

    private static WarehouseWindowData MakeEquipmentWarehouseWindowData() =>
        MakeWarehouseWindowData(MakeEquipmentEntry());
}
