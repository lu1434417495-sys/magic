using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            await TestPartyWarehouseWindowTooltipFullBodyScrolling();
            await TestPartyWarehouseWindowOutOfBattleEquipUi();
            await TestSinglePieceGearSetWarehouseProjectionAndStructuredCards();
            await TestEquipmentAffixesFixedTraitsAndNonSetWarehouseCards();
            await TestGearSetTooltipOverflowScrollingAndPointerHandoff();
            await CaptureFormalFlameMageIconsIfRequested();
            await CaptureBg3WarehouseShowcaseIfRequested();
            await CaptureWarehouseGearSetTooltipIfRequested();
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

    private async Task TestPartyWarehouseWindowTooltipFullBodyScrolling()
    {
        PartyWarehouseWindow window = await CreateWindow();
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            // Medium-long description: expands the card width but still fits without scrolling.
            var mediumBuilder = new System.Text.StringBuilder();
            for (int i = 0; i < 14; i++)
            {
                if (i > 0)
                    mediumBuilder.Append('\n');
                mediumBuilder.Append($"第 {i + 1} 条效果：铭刻星火符文的护甲在战场上稳固魔力流转。");
            }
            string mediumDescription = mediumBuilder.ToString();

            // Ultra-long description: far taller than the 720p viewport even at expanded width.
            var ultraBuilder = new System.Text.StringBuilder();
            for (int i = 0; i < 65; i++)
            {
                if (i > 0)
                    ultraBuilder.Append('\n');
                ultraBuilder.Append($"第 {i + 1} 段古卷记载：超长物品说明用于验证 720p 下正文完整保留并可滚动阅读。");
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

            // 1. Medium-long description widens and fits without an unnecessary scroll range.
            _test.True(window.HoverEntry(0), "应能悬停中长说明条目。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.hover_tooltip.Visible, "中长说明悬浮卡片应可见。");
            _test.False(
                window.hover_tooltip.IsBodyScrollable,
                $"中长说明经加宽后应在 720p 视口内完整展示，不应产生正文滚动范围。"
                    + $" tooltip={window.hover_tooltip.Size}, body={window.hover_tooltip.BodyScroll.Size},"
                    + $" body_min={window.hover_tooltip.BodyScroll.GetCombinedMinimumSize()},"
                    + $" description_min={window.hover_tooltip.DescriptionLabel.GetCombinedMinimumSize()},"
                    + $" scroll_max={window.hover_tooltip.BodyScroll.GetVScrollBar().MaxValue},"
                    + $" scroll_page={window.hover_tooltip.BodyScroll.GetVScrollBar().Page}。"
            );
            _test.True(
                window.hover_tooltip.DescriptionLabel.FitContent,
                "共享正文滚动由 BodyScroll 承担，DescriptionLabel 应保持 FitContent。"
            );
            _test.True(
                viewportRect.Encloses(window.hover_tooltip.GetGlobalRect()),
                $"中长说明悬浮卡片应完整留在 720p 视口内，actual={window.hover_tooltip.GetGlobalRect()}。"
            );

            // 2. Ultra-long description keeps every source line and scrolls the whole shared body.
            _test.True(window.HoverEntry(1), "应能悬停超长说明条目。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.hover_tooltip.Visible, "超长说明悬浮卡片应可见。");
            _test.True(
                window.hover_tooltip.IsBodyScrollable,
                "超出 720p 视口高度的超长说明应启用共享正文滚动。"
            );
            _test.Eq(
                window.hover_tooltip.DescriptionLabel.Text,
                ultraDescription,
                "共享悬浮卡片必须逐字保留超长说明，不得裁切或用摘要替换正文。"
            );
            _test.True(
                window.hover_tooltip.FooterHintLabel.Visible
                    && window.hover_tooltip.FooterHintLabel.Text.Contains(
                        ItemTooltipPanel.ScrollFooterHint,
                        StringComparison.Ordinal
                    ),
                "可滚动悬浮卡片页脚应提示“滚轮查看完整内容”。"
            );
            _test.True(
                viewportRect.Encloses(window.hover_tooltip.GetGlobalRect()),
                $"超长说明悬浮卡片必须被约束在 720p 视口内，actual={window.hover_tooltip.GetGlobalRect()}。"
            );
            _test.True(
                window.hover_tooltip.GetGlobalRect().Encloses(
                    window.hover_tooltip.BodyScroll.GetGlobalRect()
                ),
                "BodyScroll 的可视区域应完整位于悬浮卡片边框内。"
            );

            VScrollBar bodyScrollBar = window.hover_tooltip.BodyScroll.GetVScrollBar();
            int maxScroll = Math.Max(
                0,
                Mathf.CeilToInt((float)(bodyScrollBar.MaxValue - bodyScrollBar.Page))
            );
            _test.True(maxScroll > 0, "超长说明应产生可到达末尾的纵向滚动范围。");
            window.hover_tooltip.BodyScroll.ScrollVertical = maxScroll;
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(
                window.hover_tooltip.DescriptionLabel.GetGlobalRect().End.Y
                    <= window.hover_tooltip.BodyScroll.GetGlobalRect().End.Y + 1f,
                "滚动到底部后超长说明的实际末尾应到达 BodyScroll 可视区域底边。"
            );
            _test.True(
                window.hover_tooltip.GetGlobalRect().Encloses(
                    window.hover_tooltip.FooterHintLabel.GetGlobalRect()
                )
                    && viewportRect.Encloses(
                        window.hover_tooltip.FooterHintLabel.GetGlobalRect()
                    )
                    && window.hover_tooltip.FooterHintLabel.GetGlobalRect().Position.Y
                        >= window.hover_tooltip.BodyScroll.GetGlobalRect().End.Y - 1f,
                "固定页脚应位于 BodyScroll 下方，并完整保留在悬浮卡片与 720p 视口内。"
            );

            // 3. A new item cancels an old delayed hide and always starts at the top.
            window.hover_tooltip.RequestHideTooltip();
            _test.True(window.HoverEntry(0), "延迟隐藏期间应能直接切换到新的仓库条目。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.Eq(
                window.hover_tooltip.BodyScroll.ScrollVertical,
                0,
                "切换到新条目时共享正文滚动位置应重置到顶部。"
            );
            await ToSignal(CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            _test.True(
                window.hover_tooltip.Visible
                    && window.hover_tooltip.TitleLabel.Text.Contains(
                        "中长说明秘药",
                        StringComparison.Ordinal
                    ),
                "新条目应取消旧条目遗留的延迟隐藏请求。"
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

    private async Task TestSinglePieceGearSetWarehouseProjectionAndStructuredCards()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameRuntimeFacade runtime = null;
        PartyWarehouseWindow window = null;
        try
        {
            session.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "单件套装仓库投影回归应能创建隔离测试存档。");
            if (createError != Error.Ok)
                return;

            PartyState partyState = session.GetPartyState();
            ClearAllPartyEquipment(partyState);
            partyState.warehouse_state = new WarehouseState();
            SetWarehouseCapacity(partyState, 16);

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            PartyWarehouseService warehouse = runtime.GetPartyWarehouseService();

            // Scenario A: ONLY 1 piece of phoenix_rebirth_set in warehouse, 0 equipped on any member.
            EquipmentInstanceState phoenixBody = EquipmentInstanceState.CreateInstance(
                "armor_phoenix_rebirth_body",
                "test_single_phoenix_body"
            );
            phoenixBody.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            _test.Eq(
                warehouse.AddEquipmentInstanceTyped(phoenixBody).AddedQuantity,
                1,
                "仓库应能放入单件凤凰涅槃板甲。"
            );

            WarehouseWindowSnapshot phoenixSnapshot = ((IGameRuntimeWarehousePort)runtime)
                .CaptureWarehouseWindowSnapshot();
            _test.Eq(phoenixSnapshot.Entries.Count, 1, "仓库快照应仅包含 1 件凤凰涅槃板甲。");
            WarehouseInventoryEntrySnapshot phoenixEntry = phoenixSnapshot.Entries[0];
            _test.True(
                phoenixEntry.EquipmentDetails != null,
                "正式装备条目应投影分离的 EquipmentDetails。"
            );
            _test.Eq(
                phoenixEntry.GearSets.Count,
                1,
                "即使仓库仅有 1 件且无人穿戴，单件凤凰涅槃板甲也应投影所属套装。"
            );

            WarehouseGearSetSnapshot phoenixSet = phoenixEntry.GearSets.FirstOrDefault();
            _test.True(
                phoenixSet != null
                    && phoenixSet.GearSetId == new StringName("phoenix_rebirth_set")
                    && phoenixSet.DisplayName == "凤凰重生"
                    && phoenixSet.TotalPieceCount == 10
                    && phoenixSet.OwnedInWarehousePieceCount == 1
                    && phoenixSet.Members.Count == 10
                    && phoenixSet.Thresholds.Count == 4,
                "凤凰重生套装快照应完整投影 10 名成员、仓库 1/10 件与全部 4 档阈值。"
            );
            if (phoenixSet != null)
            {
                _test.Eq(
                    phoenixSet.Members.Count(m => m.IsCurrentItem),
                    1,
                    "凤凰重生套装成员列表中应恰好有 1 件标记为当前物品。"
                );
                _test.True(
                    phoenixSet.Members.Any(
                        m =>
                            m.ItemId == new StringName("armor_phoenix_rebirth_body")
                            && m.IsCurrentItem
                            && m.IsOwnedInWarehouse
                    ),
                    "凤凰涅槃板甲应在套装成员列表中标记为当前且在库。"
                );
                int[] actualCounts = phoenixSet.Thresholds.Select(t => t.RequiredPieceCount).ToArray();
                _test.True(
                    actualCounts.SequenceEqual(new[] { 3, 5, 7, 10 }),
                    $"凤凰重生套装阈值件数应按升序完整投影为 3/5/7/10，实际 [{string.Join(",", actualCounts)}]。"
                );
                WarehouseGearSetThresholdSnapshot fivePiece = phoenixSet.Thresholds.FirstOrDefault(
                    t => t.RequiredPieceCount == 5
                );
                _test.True(
                    fivePiece != null && fivePiece.AttributeModifierLabels.Count > 0,
                    "凤凰重生 5 件套阈值应投影属性加成标签。"
                );
            }

            window = await CreateWindow();
            window.ShowWarehouse(
                new WarehouseWindowData(
                    "共享仓库",
                    "单件套装投影验证",
                    $"已用 {phoenixSnapshot.UsedSlots}/{phoenixSnapshot.TotalCapacity} 格",
                    "可用",
                    phoenixSnapshot
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await SelectAndHoverEntry(window, 0);

            PartyWarehouseItemTooltipPanel tooltip = window.hover_tooltip;
            _test.True(
                tooltip.Visible
                    && tooltip.EntriesSection != null
                    && tooltip.EntriesSection.Visible
                    && !tooltip.DescriptionLabel.Visible,
                "悬停正式装备时应展示结构化词条区 EntriesSection 并隐藏纯文本 DescriptionLabel。"
            );
            VerifyEntryCardStructure(tooltip, "单件凤凰涅槃板甲");
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "防具", "护甲敏捷上限：2")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "属性", "护甲 AC")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "属性", "生命上限 +20")
                    && CountRenderedEntryCards(tooltip.EntriesSection, "固有特性") >= 1,
                "单件凤凰涅槃板甲应渲染与人物装备页一致的防具、属性与固有特性结构化卡片。"
            );
            _test.True(
                tooltip.DisplayedData.Entries.Any(
                    e => e.CategoryTag == "套装" && e.Tone == ItemTooltipEntryTone.GearSet
                )
                    && HasRenderedEntryCard(tooltip.EntriesSection, "套装", "凤凰重生", "凤凰涅槃板甲（当前）")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "套装", "共 10 件", "仓库 1/10"),
                "单件凤凰涅槃板甲应渲染 GearSet 套装总览卡并标记当前部件与仓库 1/10 计数。"
            );
            if (phoenixSet != null)
            {
                ItemTooltipEntryData setHeaderEntry = tooltip.DisplayedData.Entries.FirstOrDefault(
                    e => e.CategoryTag == "套装"
                );
                foreach (WarehouseGearSetMemberSnapshot member in phoenixSet.Members)
                {
                    _test.True(
                        !string.IsNullOrEmpty(setHeaderEntry.Body)
                            && setHeaderEntry.Body.Contains(member.DisplayName, StringComparison.Ordinal),
                        $"套装总览卡正文应列出全部成员，缺失 {member.DisplayName}。"
                    );
                }
            }
            _test.Eq(
                tooltip.DisplayedData.Entries.Count(
                    e => e.Tone == ItemTooltipEntryTone.GearSetThreshold
                ),
                4,
                "凤凰重生套装应完整展开全部 4 张 GearSetThreshold 阈值卡片，不得折叠高阶档位。"
            );
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "3件套", "凤凰血脉")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "5件套", "不灭心火")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "7件套", "余烬展翼")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "10件套", "太阳涅槃"),
                "凤凰重生 3/5/7/10 件套阈值卡片应全部渲染在 EntriesSection 中。"
            );

            // Scenario B: ONLY 1 piece of plague_doctor_set (with mandatory_member_item_ids on 5/8/10 thresholds).
            partyState.warehouse_state = new WarehouseState();
            EquipmentInstanceState plagueHead = EquipmentInstanceState.CreateInstance(
                "armor_plague_doctor_head",
                "test_single_plague_head"
            );
            plagueHead.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            _test.Eq(
                warehouse.AddEquipmentInstanceTyped(plagueHead).AddedQuantity,
                1,
                "仓库应能放入单件瘟疫医生面具。"
            );

            WarehouseWindowSnapshot plagueSnapshot = ((IGameRuntimeWarehousePort)runtime)
                .CaptureWarehouseWindowSnapshot();
            _test.Eq(plagueSnapshot.Entries.Count, 1, "仓库快照应仅包含 1 件瘟疫医生面具。");
            WarehouseGearSetSnapshot plagueSet = plagueSnapshot.Entries[0].GearSets.FirstOrDefault();
            _test.True(
                plagueSet != null
                    && plagueSet.GearSetId == new StringName("plague_doctor_set")
                    && plagueSet.TotalPieceCount == 10
                    && plagueSet.OwnedInWarehousePieceCount == 1
                    && plagueSet.Thresholds.Count == 4,
                "瘟疫医生单件快照应完整投影 10 名成员与 4 档阈值。"
            );
            if (plagueSet != null)
            {
                foreach (int requiredCount in new[] { 5, 8, 10 })
                {
                    WarehouseGearSetThresholdSnapshot tier = plagueSet.Thresholds.FirstOrDefault(
                        t => t.RequiredPieceCount == requiredCount
                    );
                    _test.True(
                        tier != null
                            && tier.MandatoryMemberDisplayNames.Contains("瘟疫医生烧瓶"),
                        $"瘟疫医生 {requiredCount} 件套阈值快照应包含必需部件「瘟疫医生烧瓶」。"
                    );
                }
            }

            window.ShowWarehouse(
                new WarehouseWindowData(
                    "共享仓库",
                    "单件瘟疫医生套装投影验证",
                    $"已用 {plagueSnapshot.UsedSlots}/{plagueSnapshot.TotalCapacity} 格",
                    "可用",
                    plagueSnapshot
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await SelectAndHoverEntry(window, 0);

            VerifyEntryCardStructure(tooltip, "单件瘟疫医生面具");
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "套装", "乌鸦面具·瘟疫医生", "瘟疫医生面具（当前）")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "2件套", "防疫学识")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "5件套", "医者之触", "必需：瘟疫医生烧瓶")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "8件套", "定向感染", "必需：瘟疫医生烧瓶")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "10件套", "瘟疫专精", "必需：瘟疫医生烧瓶"),
                "单件瘟疫医生面具应渲染完整套装卡与 2/5/8/10 档阈值卡（含必需部件标注）。"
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

    private async Task TestEquipmentAffixesFixedTraitsAndNonSetWarehouseCards()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameRuntimeFacade runtime = null;
        PartyWarehouseWindow window = null;
        try
        {
            session.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "词条与非套装装备回归应能创建隔离测试存档。");
            if (createError != Error.Ok)
                return;

            PartyState partyState = session.GetPartyState();
            ClearAllPartyEquipment(partyState);
            partyState.warehouse_state = new WarehouseState();
            SetWarehouseCapacity(partyState, 16);

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            PartyWarehouseService warehouse = runtime.GetPartyWarehouseService();

            // 1. Dragon Scale Helmet (2 fixed traits + 4-piece set) + random affix in trait_instances
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            StringName sampleTraitId = content.Traits.Keys.First();
            EquipmentInstanceState dragonHead = EquipmentInstanceState.CreateInstance(
                "armor_dragon_scale_head",
                "test_dragon_head_affix"
            );
            dragonHead.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            dragonHead.trait_instances.Add(
                TraitInstanceState.Create(
                    "wh_affix_roll_1",
                    sampleTraitId,
                    TraitSourceKind.EquipmentRoll,
                    dragonHead.instance_id,
                    rank: 2,
                    stacks: 3,
                    rollValues: new[] { TraitRollValueState.CreateInt("strength", 4) }
                )
            );
            _test.Eq(
                warehouse.AddEquipmentInstanceTyped(dragonHead).AddedQuantity,
                1,
                "仓库应能放入带随机词条的龙鳞头盔。"
            );

            // 2. Non-set formal weapon (ash_longbow)
            EquipmentInstanceState ashLongbow = EquipmentInstanceState.CreateInstance(
                "ash_longbow",
                "test_non_set_ash_longbow"
            );
            ashLongbow.rarity = (int)EquipmentInstanceState.RarityTier.RARE;
            _test.Eq(
                warehouse.AddEquipmentInstanceTyped(ashLongbow).AddedQuantity,
                1,
                "仓库应能放入非套装正式武器 Ash Longbow。"
            );

            WarehouseWindowSnapshot snapshot = ((IGameRuntimeWarehousePort)runtime)
                .CaptureWarehouseWindowSnapshot();
            int dragonIndex = FindEntryIndex(snapshot.Entries, "armor_dragon_scale_head");
            int bowIndex = FindEntryIndex(snapshot.Entries, "ash_longbow");
            _test.True(dragonIndex >= 0 && bowIndex >= 0, "仓库快照应同时包含龙鳞头盔与非套装长弓。");
            if (dragonIndex < 0 || bowIndex < 0)
                return;

            WarehouseInventoryEntrySnapshot dragonEntry = snapshot.Entries[dragonIndex];
            WarehouseInventoryEntrySnapshot bowEntry = snapshot.Entries[bowIndex];
            _test.True(
                dragonEntry.EquipmentDetails != null
                    && dragonEntry.EquipmentDetails.FixedTraits.Count >= 2
                    && dragonEntry.EquipmentDetails.RandomAffixes.Count == 1
                    && dragonEntry.EquipmentDetails.RandomAffixes[0].Rank == 2
                    && dragonEntry.EquipmentDetails.RandomAffixes[0].Stacks == 3
                    && dragonEntry.GearSets.Count == 1
                    && dragonEntry.GearSets[0].GearSetId == new StringName("dragon_scale_set"),
                "龙鳞头盔快照应包含 2 条固有特性、1 条随机词条（rank=2, stacks=3）与龙鳞铠甲套装。"
            );
            _test.True(
                bowEntry.EquipmentDetails != null
                    && !string.IsNullOrWhiteSpace(bowEntry.EquipmentDetails.WeaponDamageLabel)
                    && bowEntry.GearSets.Count == 0,
                "非套装正式武器快照应投影武器详情且 GearSets 为空。"
            );

            window = await CreateWindow();
            window.ShowWarehouse(
                new WarehouseWindowData(
                    "共享仓库",
                    "词条与非套装装备卡片验证",
                    $"已用 {snapshot.UsedSlots}/{snapshot.TotalCapacity} 格",
                    "可用",
                    snapshot
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            // Hover dragon scale helmet
            await SelectAndHoverEntry(window, dragonIndex);
            PartyWarehouseItemTooltipPanel tooltip = window.hover_tooltip;
            VerifyEntryCardStructure(tooltip, "带随机词条龙鳞头盔");
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "防具", "护甲敏捷上限：1")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "属性", "护甲 AC +2")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "固有特性", "龙鳞头盔火焰抗性")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "固有特性", "屠龙专注")
                    && CountRenderedEntryCards(tooltip.EntriesSection, "固有特性") >= 2,
                "龙鳞头盔应渲染独立的防具、属性与 2 张固有特性卡片。"
            );
            _test.True(
                CountRenderedEntryCards(tooltip.EntriesSection, "随机词条") == 1
                    && HasRenderedEntryCard(tooltip.EntriesSection, "随机词条", "等级 2 · 层数 3", "4"),
                "龙鳞头盔应将 trait_instances 渲染为独立的随机词条卡片（含等级、层数与掷骰结果）。"
            );
            _test.True(
                HasRenderedEntryCard(tooltip.EntriesSection, "套装", "龙鳞铠甲", "龙鳞头盔（当前）")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "2件套", "龙之威慑")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "4件套", "屠龙者之誓"),
                "龙鳞头盔应渲染完整龙鳞铠甲 4 件套总览与 2/4 件套阈值卡片。"
            );

            // Hover non-set ash_longbow
            await SelectAndHoverEntry(window, bowIndex);
            VerifyEntryCardStructure(tooltip, "非套装 Ash Longbow");
            _test.True(
                tooltip.EntriesSection.Visible
                    && !tooltip.DescriptionLabel.Visible
                    && HasRenderedEntryCard(tooltip.EntriesSection, "武器伤害", "")
                    && HasRenderedEntryCard(tooltip.EntriesSection, "武器特性", "双手"),
                "非套装武器应渲染武器伤害与双手特性卡片，并隐藏纯文本 DescriptionLabel。"
            );
            _test.Eq(
                CountRenderedEntryCards(tooltip.EntriesSection, "套装"),
                0,
                "非套装武器不得渲染伪造的套装总览卡片。"
            );
            _test.False(
                tooltip.DisplayedData.Entries.Any(
                    e =>
                        e.Tone == ItemTooltipEntryTone.GearSet
                        || e.Tone == ItemTooltipEntryTone.GearSetThreshold
                ),
                "非套装武器不得包含任何 GearSet 或 GearSetThreshold 词条。"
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

    private async Task TestGearSetTooltipOverflowScrollingAndPointerHandoff()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameRuntimeFacade runtime = null;
        PartyWarehouseWindow window = null;
        var wait = new E2eWait(this);
        var input = new E2eInputDriver(this, wait);
        try
        {
            session.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "套装弹窗溢出滚动回归应能创建隔离测试存档。");
            if (createError != Error.Ok)
                return;

            PartyState partyState = session.GetPartyState();
            ClearAllPartyEquipment(partyState);
            partyState.warehouse_state = new WarehouseState();
            SetWarehouseCapacity(partyState, 120);

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            PartyWarehouseService warehouse = runtime.GetPartyWarehouseService();

            EquipmentInstanceState phoenixBody = EquipmentInstanceState.CreateInstance(
                "armor_phoenix_rebirth_body",
                "test_overflow_phoenix_body"
            );
            phoenixBody.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            _test.Eq(
                warehouse.AddEquipmentInstanceTyped(phoenixBody).AddedQuantity,
                1,
                "溢出滚动回归应能放入单件凤凰涅槃板甲。"
            );

            WarehouseWindowSnapshot snapshot = ((IGameRuntimeWarehousePort)runtime)
                .CaptureWarehouseWindowSnapshot();
            var windowData = new WarehouseWindowData(
                "共享仓库",
                "套装超长详情滚动与指针交接回归",
                $"已用 {snapshot.UsedSlots}/{snapshot.TotalCapacity} 格",
                "可用",
                snapshot
            );

            var displaySettings = new DisplaySettingsService();
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            displaySettings.ApplySettings(new(new Vector2I(1280, 720), false), Root);

            window = await CreateWindow();
            window.ShowWarehouse(windowData);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            // 1. 720p overflow, viewport enclosure, and programmatic scroll to bottom
            Rect2 viewport720 = new(Vector2.Zero, Root.GetVisibleRect().Size);
            _test.True(window.HoverEntry(0), "720p 下应能悬停凤凰涅槃板甲槽位。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            PartyWarehouseItemTooltipPanel tooltip = window.hover_tooltip;
            _test.True(
                tooltip.Visible && tooltip.IsBodyScrollable,
                "720p 下十件套凤凰涅槃板甲长卡片应启用共享正文滚动。"
            );
            _test.True(
                tooltip.FooterHintLabel.Visible
                    && tooltip.FooterHintLabel.Text.Contains(
                        ItemTooltipPanel.ScrollFooterHint,
                        StringComparison.Ordinal
                    ),
                "720p 下可滚动套装卡片页脚应提示“滚轮查看完整内容”。"
            );
            _test.True(
                viewport720.Encloses(tooltip.GetGlobalRect())
                    && tooltip.GetGlobalRect().Encloses(tooltip.BodyScroll.GetGlobalRect()),
                $"720p 下套装悬浮卡片与 BodyScroll 必须完整留在视口与边框内，tooltip={tooltip.GetGlobalRect()}。"
            );
            await ScrollTooltipToBottomAndAssertFinalEntry(tooltip, "720p 凤凰涅槃板甲", "太阳涅槃");

            // 2. Real mouse hover handoff + wheel scrolling on hover_tooltip without scrolling slot_scroll
            window.ClearHover();
            window.slot_scroll.ScrollVertical = 0;
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            VScrollBar slotScrollBar = window.slot_scroll.GetVScrollBar();
            _test.True(
                slotScrollBar.MaxValue > slotScrollBar.Page,
                "120 格仓库在 720p 下应具备可滚动的下层 slot_scroll，用于验证滚轮不穿透。"
            );

            await VerifyNativePointerHandoffAndWheelScroll(
                window,
                entryIndex: 0,
                input,
                contextLabel: "720p 仓库指针交接",
                expectedTitleNeedle: "凤凰涅槃板甲",
                expectedFinalEntryNeedle: "太阳涅槃",
                requireScrollable: true
            );

            // 3. 4K (3840x2160 -> 1920x1080 logical @ 2x UI scale) enclosure & reachability
            displaySettings.ApplySettings(new(new Vector2I(3840, 2160), false), Root);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            Rect2 viewport4K = new(Vector2.Zero, Root.GetVisibleRect().Size);
            _test.True(window.HoverEntry(0), "4K 下应能悬停凤凰涅槃板甲槽位。");
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);

            _test.True(
                tooltip.Visible
                    && viewport4K.Encloses(tooltip.GetGlobalRect())
                    && tooltip.GetGlobalRect().Encloses(tooltip.BodyScroll.GetGlobalRect()),
                $"4K 下套装悬浮卡片与 BodyScroll 必须完整留在逻辑视口与边框内，tooltip={tooltip.GetGlobalRect()}, viewport={viewport4K}。"
            );
            if (tooltip.IsBodyScrollable)
            {
                await ScrollTooltipToBottomAndAssertFinalEntry(tooltip, "4K 凤凰涅槃板甲", "太阳涅槃");
            }
            else
            {
                int finalIndex = tooltip.EntriesSection.GetChildCount() - 1;
                Control finalEntry = finalIndex >= 0
                    ? tooltip.EntriesSection.GetChildOrNull<Control>(finalIndex)
                    : null;
                _test.True(
                    finalEntry != null
                        && tooltip.BodyScroll.GetGlobalRect().Encloses(finalEntry.GetGlobalRect()),
                    "4K 下若套装卡片未溢出，末张 10 件套卡片应直接完整位于 BodyScroll 内。"
                );
            }
        }
        finally
        {
            await input.ReleaseAllAsync();
            if (window != null)
                await DisposeWindow(window);
            runtime?.Dispose();
            session.ClearPersistedGame();
            session.Dispose();
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task CaptureWarehouseGearSetTooltipIfRequested()
    {
        string configuredDirectory = OS.GetEnvironment("MAGIC_WAREHOUSE_GEARSET_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(configuredDirectory))
            return;

        if (DisplayServer.GetName() == "headless")
        {
            _test.Fail("仓库套装悬浮卡原生截图需要原生显示环境。");
            return;
        }
        string captureDirectory = ValidateExternalCaptureDirectory(
            configuredDirectory,
            "仓库套装悬浮卡原生截图目录必须位于仓库之外。"
        );
        Directory.CreateDirectory(captureDirectory);

        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameRuntimeFacade runtime = null;
        PartyWarehouseWindow window = null;
        var wait = new E2eWait(this);
        var input = new E2eInputDriver(this, wait);
        try
        {
            session.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "仓库套装原生截图应能创建隔离测试存档。");
            if (createError != Error.Ok)
                return;

            PartyState partyState = session.GetPartyState();
            ClearAllPartyEquipment(partyState);
            partyState.warehouse_state = new WarehouseState();
            SetWarehouseCapacity(partyState, 96);

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            PartyWarehouseService warehouse = runtime.GetPartyWarehouseService();

            EquipmentInstanceState phoenixBody = EquipmentInstanceState.CreateInstance(
                "armor_phoenix_rebirth_body",
                "native_gearset_phoenix_body"
            );
            phoenixBody.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            warehouse.AddEquipmentInstanceTyped(phoenixBody);

            EquipmentInstanceState plagueHead = EquipmentInstanceState.CreateInstance(
                "armor_plague_doctor_head",
                "native_gearset_plague_head"
            );
            plagueHead.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            warehouse.AddEquipmentInstanceTyped(plagueHead);

            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            EquipmentInstanceState dragonHead = EquipmentInstanceState.CreateInstance(
                "armor_dragon_scale_head",
                "native_gearset_dragon_head"
            );
            dragonHead.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            dragonHead.trait_instances.Add(
                TraitInstanceState.Create(
                    "native_wh_affix_1",
                    content.Traits.Keys.First(),
                    TraitSourceKind.EquipmentRoll,
                    dragonHead.instance_id,
                    rank: 2,
                    stacks: 2,
                    rollValues: new[] { TraitRollValueState.CreateInt("strength", 4) }
                )
            );
            warehouse.AddEquipmentInstanceTyped(dragonHead);

            EquipmentInstanceState ashLongbow = EquipmentInstanceState.CreateInstance(
                "ash_longbow",
                "native_gearset_ash_longbow"
            );
            ashLongbow.rarity = (int)EquipmentInstanceState.RarityTier.RARE;
            warehouse.AddEquipmentInstanceTyped(ashLongbow);

            WarehouseWindowSnapshot snapshot = ((IGameRuntimeWarehousePort)runtime)
                .CaptureWarehouseWindowSnapshot();
            int phoenixIndex = FindEntryIndex(snapshot.Entries, "armor_phoenix_rebirth_body");
            int plagueIndex = FindEntryIndex(snapshot.Entries, "armor_plague_doctor_head");
            _test.True(phoenixIndex >= 0 && plagueIndex >= 0, "原生截图仓库应包含凤凰涅槃板甲与瘟疫医生面具。");
            if (phoenixIndex < 0 || plagueIndex < 0)
                return;

            var displaySettings = new DisplaySettingsService();
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            Root.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
            displaySettings.ApplySettings(new(new Vector2I(1280, 720), false), Root);

            window = await CreateWindow();
            window.ShowWarehouse(
                new WarehouseWindowData(
                    "共享仓库",
                    "单件套装完整信息与滚轮原生验收",
                    $"已用 {snapshot.UsedSlots}/{snapshot.TotalCapacity} 格",
                    "可用",
                    snapshot
                )
            );
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);

            // 720p: native pointer hover top + handoff wheel scroll bottom
            await VerifyNativePointerHandoffAndWheelScroll(
                window,
                phoenixIndex,
                input,
                contextLabel: "720p 原生凤凰涅槃板甲",
                expectedTitleNeedle: "凤凰涅槃板甲",
                expectedFinalEntryNeedle: "太阳涅槃",
                requireScrollable: true,
                captureDirectory: captureDirectory,
                topCaptureFileName: "warehouse-gearset-phoenix-top-720.png",
                bottomCaptureFileName: "warehouse-gearset-phoenix-bottom-720.png"
            );

            // 720p: plague doctor single piece (mandatory piece requirements)
            await SelectAndHoverEntry(window, plagueIndex);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveGearSetCaptureImage(window, captureDirectory, "warehouse-gearset-plague-720.png");
            window.ClearHover();

            // 4K (3840x2160, logical 1920x1080)
            displaySettings.ApplySettings(new(new Vector2I(3840, 2160), false), Root);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            await ToSignal(CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);

            await VerifyNativePointerHandoffAndWheelScroll(
                window,
                phoenixIndex,
                input,
                contextLabel: "4K 原生凤凰涅槃板甲",
                expectedTitleNeedle: "凤凰涅槃板甲",
                expectedFinalEntryNeedle: "太阳涅槃",
                requireScrollable: false,
                captureDirectory: captureDirectory,
                topCaptureFileName: "warehouse-gearset-phoenix-top-2160.png",
                bottomCaptureFileName: "warehouse-gearset-phoenix-bottom-2160.png"
            );
        }
        finally
        {
            await input.ReleaseAllAsync();
            if (window != null)
                await DisposeWindow(window);
            runtime?.Dispose();
            session.ClearPersistedGame();
            session.Dispose();
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task VerifyNativePointerHandoffAndWheelScroll(
        PartyWarehouseWindow window,
        int entryIndex,
        E2eInputDriver input,
        string contextLabel,
        string expectedTitleNeedle,
        string expectedFinalEntryNeedle,
        bool requireScrollable,
        string captureDirectory = null,
        string topCaptureFileName = null,
        string bottomCaptureFileName = null
    )
    {
        PartyWarehouseSlotTile tile = window.GetSlotTileForEntry(entryIndex);
        _test.True(tile != null, $"{contextLabel}：应存在对应仓库槽位瓦片。");
        if (tile == null)
            return;

        window.slot_scroll.EnsureControlVisible(tile);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        await input.ClickAtAsync(tile, tile.Size * 0.5f, MouseButton.WheelUp);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        PartyWarehouseItemTooltipPanel tooltip = window.hover_tooltip;
        _test.True(
            tooltip != null
                && tooltip.Visible
                && tooltip.TitleLabel.Text.Contains(expectedTitleNeedle, StringComparison.Ordinal),
            $"{contextLabel}：真实指针移入仓库槽位后应显示 {expectedTitleNeedle} 悬浮卡片。"
        );
        if (tooltip == null || !tooltip.Visible)
            return;

        if (requireScrollable)
        {
            _test.True(
                tooltip.IsBodyScrollable,
                $"{contextLabel}：超长套装卡片应产生正文滚动范围。"
            );
        }

        if (!string.IsNullOrEmpty(captureDirectory) && !string.IsNullOrEmpty(topCaptureFileName))
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveGearSetCaptureImage(window, captureDirectory, topCaptureFileName);
        }

        int slotScrollBeforeTransfer = window.slot_scroll.ScrollVertical;
        int tooltipScrollBeforeTransfer = tooltip.BodyScroll.ScrollVertical;

        // Move real pointer from warehouse tile onto tooltip.BodyScroll and wheel down.
        await input.ClickAtAsync(
            tooltip.BodyScroll,
            tooltip.BodyScroll.Size * 0.5f,
            MouseButton.WheelDown
        );
        await ToSignal(CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        _test.True(
            tooltip.Visible,
            $"{contextLabel}：指针从槽位移入 hover_tooltip 后，超过 exit grace 仍应保持可见。"
        );

        if (tooltip.IsBodyScrollable)
        {
            for (int attempt = 0; attempt < 64; attempt++)
            {
                VScrollBar scrollBar = tooltip.BodyScroll.GetVScrollBar();
                int maxScroll = Math.Max(
                    0,
                    Mathf.CeilToInt((float)(scrollBar.MaxValue - scrollBar.Page))
                );
                if (tooltip.BodyScroll.ScrollVertical >= maxScroll - 1)
                    break;
                await input.ClickAtAsync(
                    tooltip.BodyScroll,
                    tooltip.BodyScroll.Size * 0.5f,
                    MouseButton.WheelDown
                );
            }

            _test.True(
                tooltip.BodyScroll.ScrollVertical > tooltipScrollBeforeTransfer,
                $"{contextLabel}：指针位于 hover_tooltip 时，真实滚轮输入应向下滚动 BodyScroll。"
            );

            int bottomScroll = tooltip.BodyScroll.ScrollVertical;
            int slotScrollBeforeBottomEdge = window.slot_scroll.ScrollVertical;
            await input.ClickAtAsync(
                tooltip.BodyScroll,
                tooltip.BodyScroll.Size * 0.5f,
                MouseButton.WheelDown
            );
            _test.Eq(
                tooltip.BodyScroll.ScrollVertical,
                bottomScroll,
                $"{contextLabel}：滚动到底部后继续滚轮应停留在底部。"
            );
            _test.Eq(
                window.slot_scroll.ScrollVertical,
                slotScrollBeforeBottomEdge,
                $"{contextLabel}：滚动到底部后额外滚轮不得穿透滚动下层 slot_scroll。"
            );
        }

        int finalIndex = tooltip.EntriesSection.GetChildCount() - 1;
        Control finalEntry = finalIndex >= 0
            ? tooltip.EntriesSection.GetChildOrNull<Control>(finalIndex)
            : null;
        Label finalTitle = finalEntry?.FindChild("EntryTitle", recursive: true, owned: false) as Label;
        _test.True(
            finalEntry != null
                && tooltip.BodyScroll.GetGlobalRect().Encloses(finalEntry.GetGlobalRect())
                && (
                    string.IsNullOrEmpty(expectedFinalEntryNeedle)
                    || (finalTitle?.Text ?? "").Contains(
                        expectedFinalEntryNeedle,
                        StringComparison.Ordinal
                    )
                ),
            $"{contextLabel}：底部状态应在 BodyScroll 内完整展示末张词条卡（期望含 {expectedFinalEntryNeedle}）。"
        );
        _test.Eq(
            window.slot_scroll.ScrollVertical,
            slotScrollBeforeTransfer,
            $"{contextLabel}：hover_tooltip 滚轮交互全程不得带动下层 slot_scroll 滚动。"
        );

        if (!string.IsNullOrEmpty(captureDirectory) && !string.IsNullOrEmpty(bottomCaptureFileName))
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveGearSetCaptureImage(window, captureDirectory, bottomCaptureFileName);
        }

        await input.ClickAtAsync(window, new Vector2(8f, 8f), MouseButton.WheelUp);
        await ToSignal(CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
        _test.False(
            tooltip.Visible,
            $"{contextLabel}：指针离开 hover_tooltip 与来源槽位后，超过 exit grace 应自动隐藏。"
        );
        window.ClearHover();
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private void SaveGearSetCaptureImage(
        PartyWarehouseWindow window,
        string directory,
        string fileName
    )
    {
        using Image image = window.GetViewport().GetTexture().GetImage();
        string path = Path.Combine(directory, fileName);
        _test.Eq(image.SavePng(path), Error.Ok, $"应保存仓库套装原生截图 {fileName}。");
        ConsoleProcessOutput.WriteStandard($"WAREHOUSE_GEARSET_CAPTURE={path}");
    }

    private void VerifyEntryCardStructure(ItemTooltipPanel tooltip, string contextLabel)
    {
        _test.True(
            tooltip != null
                && tooltip.DisplayedData != null
                && tooltip.DisplayedData.Entries != null
                && tooltip.EntriesSection != null,
            $"{contextLabel}：弹窗应包含有效的 DisplayedData.Entries 与 EntriesSection。"
        );
        if (tooltip?.DisplayedData?.Entries == null || tooltip.EntriesSection == null)
            return;

        int expectedCount = tooltip.DisplayedData.Entries.Count;
        _test.Eq(
            tooltip.EntriesSection.GetChildCount(),
            expectedCount,
            $"{contextLabel}：EntriesSection 渲染的词条卡片数量应与 DisplayedData.Entries 一致。"
        );
        for (int i = 0; i < Math.Min(expectedCount, tooltip.EntriesSection.GetChildCount()); i++)
        {
            Node child = tooltip.EntriesSection.GetChild(i);
            _test.Eq(
                child.Name.ToString(),
                $"TooltipEntry_{i}",
                $"{contextLabel}：第 {i} 张词条卡片节点名应为 TooltipEntry_{i}。"
            );
            _test.True(
                child is PanelContainer,
                $"{contextLabel}：TooltipEntry_{i} 应为独立的 PanelContainer 卡片。"
            );
            Label entryTitle = child.FindChild("EntryTitle", recursive: true, owned: false) as Label;
            _test.True(
                entryTitle != null && !string.IsNullOrWhiteSpace(entryTitle.Text),
                $"{contextLabel}：TooltipEntry_{i} 应包含非空 EntryTitle 标签。"
            );
        }
    }

    private async Task ScrollTooltipToBottomAndAssertFinalEntry(
        ItemTooltipPanel tooltip,
        string contextLabel,
        string expectedFinalTitleNeedle = ""
    )
    {
        if (tooltip?.BodyScroll == null || tooltip.EntriesSection == null)
        {
            _test.Fail($"{contextLabel}：共享正文滚动容器与词条区必须存在。");
            return;
        }

        VScrollBar scrollBar = tooltip.BodyScroll.GetVScrollBar();
        int maxScroll = Math.Max(
            0,
            Mathf.CeilToInt((float)(scrollBar.MaxValue - scrollBar.Page))
        );
        _test.True(maxScroll > 0, $"{contextLabel}：长词条应产生可到达末尾的滚动范围。");
        tooltip.BodyScroll.ScrollVertical = maxScroll;
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        int finalIndex = tooltip.EntriesSection.GetChildCount() - 1;
        Control finalEntry = finalIndex >= 0
            ? tooltip.EntriesSection.GetChildOrNull<Control>(finalIndex)
            : null;
        Label finalTitle = finalEntry?.FindChild("EntryTitle", recursive: true, owned: false) as Label;
        _test.True(
            finalEntry != null
                && tooltip.BodyScroll.GetGlobalRect().Encloses(finalEntry.GetGlobalRect())
                && (
                    string.IsNullOrEmpty(expectedFinalTitleNeedle)
                    || (finalTitle?.Text ?? "").Contains(
                        expectedFinalTitleNeedle,
                        StringComparison.Ordinal
                    )
                ),
            $"{contextLabel}：滚动到底部后末张词条卡应完整进入 BodyScroll 可视区域。"
        );
        _test.True(
            tooltip.GetGlobalRect().Encloses(tooltip.FooterHintLabel.GetGlobalRect())
                && tooltip.FooterHintLabel.GetGlobalRect().Position.Y
                    >= tooltip.BodyScroll.GetGlobalRect().End.Y - 1f,
            $"{contextLabel}：固定页脚应完整位于悬浮卡片内和 BodyScroll 下方。"
        );
    }

    private static bool HasRenderedEntryCard(
        VBoxContainer entriesSection,
        string categoryTag,
        string titleNeedle,
        string bodyNeedle = null
    )
    {
        if (entriesSection == null)
            return false;
        int count = entriesSection.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            Node card = entriesSection.GetChild(i);
            if (!card.Name.ToString().StartsWith("TooltipEntry_", StringComparison.Ordinal))
                continue;
            Label catLabel = card.FindChild("CategoryLabel", recursive: true, owned: false) as Label;
            Label titleLabel = card.FindChild("EntryTitle", recursive: true, owned: false) as Label;
            Label bodyLabel = card.FindChild("EntryBody", recursive: true, owned: false) as Label;

            string catText = catLabel?.Text ?? "";
            string titleText = titleLabel?.Text ?? "";
            string bodyText = bodyLabel?.Text ?? "";

            if (!string.Equals(catText, categoryTag, StringComparison.Ordinal))
                continue;
            if (
                !string.IsNullOrEmpty(titleNeedle)
                && !titleText.Contains(titleNeedle, StringComparison.Ordinal)
            )
                continue;
            if (
                !string.IsNullOrEmpty(bodyNeedle)
                && !bodyText.Contains(bodyNeedle, StringComparison.Ordinal)
                && !titleText.Contains(bodyNeedle, StringComparison.Ordinal)
            )
                continue;
            return true;
        }
        return false;
    }

    private static int CountRenderedEntryCards(VBoxContainer entriesSection, string categoryTag)
    {
        if (entriesSection == null)
            return 0;
        int matched = 0;
        int count = entriesSection.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            Node card = entriesSection.GetChild(i);
            if (!card.Name.ToString().StartsWith("TooltipEntry_", StringComparison.Ordinal))
                continue;
            Label catLabel = card.FindChild("CategoryLabel", recursive: true, owned: false) as Label;
            if (string.Equals(catLabel?.Text ?? "", categoryTag, StringComparison.Ordinal))
                matched++;
        }
        return matched;
    }

    private static void ClearAllPartyEquipment(PartyState partyState)
    {
        foreach (
            PartyMemberState memberState in partyState?.GetMemberStates()
                ?? new List<PartyMemberState>()
        )
        {
            if (memberState != null)
                memberState.equipment_state = new EquipmentState();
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
