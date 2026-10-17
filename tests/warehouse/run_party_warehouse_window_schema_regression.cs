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
            await TestPartyWarehouseWindowRendersFormalWindowData();
            await TestPartyWarehouseWindowUsesInstanceOnlyDiscardForEquipment();
            await TestPartyWarehouseWindowKeepsDetailsPlainText();
            await TestPartyWarehouseWindowToleratesInvalidIconPath();
            await TestPartyWarehouseWindowHidesOnUnavailableWindowData();
            await TestFormalFlameMageWarehouseProjectionAndIconIdentity();
            await TestPartyWarehouseWindowClearsStaleIcons();
            await CaptureFormalFlameMageIconsIfRequested();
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
            throw new InvalidOperationException(
                "灰烬之环装备图标截图目录必须位于仓库之外。"
            );
        }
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
                window.stack_list.Select(index);
                window.stack_list.EmitSignal(ItemList.SignalName.ItemSelected, index);
                await ToSignal(this, SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

                WarehouseInventoryEntrySnapshot entry = entries[index];
                _test.True(
                    window.item_icon.Texture != null,
                    $"正式仓库详情应解析 {entry.ItemId} 的图标资产。"
                );
                _test.True(
                    window.details_label.Text.Contains(entry.DisplayName, StringComparison.Ordinal)
                        && window.details_label.Text.Contains(entry.Description, StringComparison.Ordinal),
                    $"正式仓库详情应从 snapshot 渲染 {entry.ItemId} 的名称与说明。"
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

    private static WarehouseInventoryEntrySnapshot MakeFormalEquipmentEntry(
        ItemDefinition definition,
        int index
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
            Rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY,
            CurrentDurability = EquipmentDurabilityRules.GetMaxDurabilityForRarity(
                (int)EquipmentInstanceState.RarityTier.LEGENDARY
            ),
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

            var presentedTextureIds = new HashSet<ulong>();
            foreach ((StringName itemId, StringName iconAssetId) in FlameMageIcons)
            {
                int entryIndex = FindEntryIndex(snapshot.Entries, itemId);
                _test.True(entryIndex >= 0, $"正式仓库 snapshot 应包含灰烬成员 {itemId}。");
                if (entryIndex < 0)
                    continue;

                WarehouseInventoryEntrySnapshot entry = snapshot.Entries[entryIndex];
                _test.Eq(entry.Icon, iconAssetId.ToString(), $"{itemId} 应投影专属图标 ID。");

                window.stack_list.Select(entryIndex);
                window.stack_list.EmitSignal(ItemList.SignalName.ItemSelected, entryIndex);
                await ToSignal(this, SceneTree.SignalName.ProcessFrame);

                Texture2D canonical = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                    window,
                    iconAssetId
                );
                Texture2D presented = window.item_icon.Texture;
                _test.True(canonical != null, $"{iconAssetId} 应解析为正式 Texture2D。");
                _test.Eq(
                    presented?.GetInstanceId() ?? 0UL,
                    canonical?.GetInstanceId() ?? 0UL,
                    $"仓库详情应为 {itemId} 显示其 canonical texture。"
                );
                _test.True(
                    window.item_icon.GetParent<Control>().Visible,
                    $"{itemId} 的图标框应在正式仓库详情中可见。"
                );
                if (presented != null)
                    presentedTextureIds.Add(presented.GetInstanceId());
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
            _test.True(window.item_icon.Texture != null, "有效图标前置应显示正式贴图。");

            await SelectEntry(window, 1);
            _test.True(window.item_icon.Texture == null, "切换到无效图标后不得残留上一件图标。");
            _test.False(
                window.item_icon.GetParent<Control>().Visible,
                "无效图标的图标框应对玩家隐藏。"
            );

            await SelectEntry(window, 2);
            _test.True(window.item_icon.Texture == null, "切换到空 icon ID 后不得恢复旧图标。");
            _test.False(
                window.item_icon.GetParent<Control>().Visible,
                "空 icon ID 的图标框应对玩家隐藏。"
            );

            window.ShowWarehouse(null);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.False(window.Visible, "unavailable 数据应隐藏仓库窗口。");

            window.ShowWarehouse(MakeWarehouseWindowData(MakeStackEntry(icon: "")));
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(window.Visible, "仓库窗口应能从 unavailable 状态重新打开。");
            _test.True(
                window.item_icon.Texture == null
                    && !window.item_icon.GetParent<Control>().Visible,
                "重新打开无图标条目时，玩家不应看到 unavailable 前的旧图标。"
            );
        }
        finally
        {
            await DisposeWindow(window);
        }
    }

    private async Task SelectEntry(PartyWarehouseWindow window, int index)
    {
        window.stack_list.Select(index);
        window.stack_list.EmitSignal(ItemList.SignalName.ItemSelected, index);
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

    private async Task TestPartyWarehouseWindowRendersFormalWindowData()
    {
        PartyWarehouseWindow window = await CreateWindow();
        StringName discardedAllItemId = "";
        window.discard_all_requested += itemId => discardedAllItemId = itemId;
        window.ShowWarehouse(MakeWarehouseWindowData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "共享仓库窗口应在 ShowWarehouse 后保持可见。");
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.True(window.details_label.Size.X >= 240, "仓库详情应有可读宽度，不能被图标列挤成竖排。");
        _test.Eq(window.title_label.Text, "共享仓库", "typed window data 的标题应渲染。");
        _test.Eq(window.summary_label.Text, "已用 1/12 格", "typed window data 的容量摘要应渲染。");
        _test.Eq(window.status_label.Text, "可用", "typed window data 的状态文案应渲染。");
        _test.Eq(window.stack_list.ItemCount, 1, "typed entries 应渲染一条仓库条目。");
        _test.Eq(window.target_member_selector.GetItemCount(), 1, "typed target_members 应渲染一个目标角色。");
        _test.Eq(window.discard_one_button.Text, "丢弃 1 件", "堆叠条目应提供按数量丢弃一件的操作。");
        _test.True(window.discard_all_button.Visible, "堆叠条目应显示丢弃全部同类操作。");
        _test.False(window.discard_all_button.Disabled, "有选中的堆叠条目时应允许丢弃全部同类。");

        window.discard_all_button.EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.Eq(
            discardedAllItemId,
            new StringName("potion"),
            "堆叠条目的 discard-all 信号只应提交 item_id。"
        );
        await DisposeWindow(window);
    }

    private async Task TestPartyWarehouseWindowUsesInstanceOnlyDiscardForEquipment()
    {
        PartyWarehouseWindow window = await CreateWindow();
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
        _test.True(
            window.details_label.Text.Contains("装备实例条目"),
            "装备详情应明确当前条目代表一个独立实例。"
        );
        _test.True(
            window.details_label.Text.Contains("耐久：80"),
            "装备条目应展示实例耐久。"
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
        await DisposeWindow(window);
    }

    private async Task TestPartyWarehouseWindowKeepsDetailsPlainText()
    {
        PartyWarehouseWindow window = await CreateWindow();
        window.ShowWarehouse(
            MakeWarehouseWindowData(
                MakeStackEntry(displayName: "[b]治疗药水[/b]", description: "[url]不要解释为链接[/url]")
            )
        );
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "仓库窗口应接受 typed window data。");
        _test.False(window.details_label.BbcodeEnabled, "仓库详情必须保持纯文本模式，内容字段不应被解释为 BBCode。");
        _test.True(
            window.details_label.Text.Contains("[b]治疗药水[/b]")
                && window.details_label.Text.Contains("[url]不要解释为链接[/url]"),
            "仓库详情应保留原始方括号文本，而不是按 BBCode 渲染或吞掉。"
        );
        await DisposeWindow(window);
    }

    private async Task TestPartyWarehouseWindowToleratesInvalidIconPath()
    {
        PartyWarehouseWindow window = await CreateWindow();
        window.ShowWarehouse(
            MakeWarehouseWindowData(
                MakeStackEntry(icon: "res://missing/warehouse/not_a_texture.png")
            )
        );
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        _test.True(window.Visible, "坏 icon 路径不应导致仓库窗口拒绝整份 typed window data。");
        _test.True(window.item_icon.Texture == null, "坏 icon 路径应降级为空贴图，而不是保留脏贴图。");
        await DisposeWindow(window);
    }

    private async Task TestPartyWarehouseWindowHidesOnUnavailableWindowData()
    {
        PartyWarehouseWindow window = await CreateWindow();

        window.ShowWarehouse(MakeWarehouseWindowData());
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.True(window.Visible, "测试前置：可用 window data 应打开窗口。");

        window.ShowWarehouse(null);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        _test.False(window.Visible, "null window data 应关闭共享仓库窗口。");
        _test.Eq(window.stack_list.ItemCount, 0, "null window data 不应保留仓库条目。");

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

        await DisposeWindow(window);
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

    private static WarehouseInventoryEntrySnapshot MakeEquipmentEntry() =>
        new()
        {
            ItemId = "bronze_sword",
            DisplayName = "青铜短剑",
            Description = "一把独立记录属性的短剑。",
            Icon = "",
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

    private static WarehouseWindowData MakeWarehouseWindowData(
        WarehouseInventoryEntrySnapshot entry = null
    ) => MakeWarehouseWindowData(
        new List<WarehouseInventoryEntrySnapshot> { entry ?? MakeStackEntry() }
    );

    private static WarehouseWindowData MakeWarehouseWindowData(
        IReadOnlyList<WarehouseInventoryEntrySnapshot> entries
    ) => new(
            "共享仓库",
            "共享背包按堆栈占格，不计算重量。",
            "已用 1/12 格",
            "可用",
            new WarehouseWindowSnapshot(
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
                },
                entries
            )
        );

    private static WarehouseWindowData MakeEquipmentWarehouseWindowData() =>
        MakeWarehouseWindowData(MakeEquipmentEntry());
}
