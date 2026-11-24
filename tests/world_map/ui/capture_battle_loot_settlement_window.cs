using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Native capture of the production battle-loot settlement window scene (no save is created or touched).
/// Window data uses real catalog item names/icons; selection toggles go through the window's tile/toggle APIs.
/// Output: MAGIC_BATTLE_LOOT_CAPTURE_DIR or %TEMP%/magic-animation/battle-loot-20261017/captures (never the repo).
/// </summary>
public partial class capture_battle_loot_settlement_window : LifecycleTestSceneTree
{
    private static readonly PackedScene WindowScene = GD.Load<PackedScene>(
        "res://scenes/ui/battle_loot_settlement_window.tscn"
    );

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        BattleLootSettlementWindow window = null;
        try
        {
            if (DisplayServer.GetName() == "headless")
                throw new InvalidOperationException("The battle loot window capture requires a native display.");
            string outputDirectory = ResolveCaptureDirectory();
            using GameSession contentSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameContentCatalog catalog = contentSession.GetContentCatalogTyped();
            _test.True(catalog != null, "Native loot capture needs the process content catalog.");
            if (catalog == null)
                return;
            IReadOnlyDictionary<StringName, ItemDefinition> items = catalog.GetItemDefsTyped();

            window = WindowScene.Instantiate<BattleLootSettlementWindow>();
            Root.AddChild(window);
            await ToSignal(this, SignalName.ProcessFrame);
            BattleLootSettlementWindowData data = BuildWindowData(items);
            window.ShowSettlement(data);
            window.ApplyPreview(Preview(true, 12, 12));

            var display = new DisplaySettingsService();
            foreach (Vector2I resolution in new[] { new Vector2I(1280, 720), new Vector2I(3840, 2160) })
            {
                display.ApplySettings(new DisplaySettingsService.DisplaySettings(resolution, false), Root);
                await WaitForResolution(resolution);
                window.ClearHover();
                await Capture(outputDirectory, $"loot-default-{resolution.X}x{resolution.Y}.png", resolution);

                // Hover the legendary/unique death-salvage relic (index 2) to capture BG3 hover tooltip.
                _test.True(window.SelectLootEntry(2), "Capture should select the unique relic loot tile.");
                _test.True(window.HoverLootEntry(2), "Capture should hover the unique relic loot tile.");
                await Capture(outputDirectory, $"loot-hover-unique-{resolution.X}x{resolution.Y}.png", resolution);
            }

            // 全拿：通过方格槽位激活被放弃的条目 → 超容提示且确认按钮禁用。
            window.ClearHover();
            for (int index = 0; index < data.PendingEntries.Count; index++)
            {
                if (!ContainsId(data.DefaultTakeEntryIds, data.PendingEntries[index].EntryId))
                {
                    ItemSlotTile tile = window.GetLootSlotTile(index);
                    _test.True(tile != null, $"Loot slot tile {index} should exist before activation.");
                    tile?.TriggerActivateForTest();
                }
            }
            window.ApplyPreview(Preview(false, 14, 12));
            _test.True(window.confirm_button.Disabled, "Over-capacity preview must disable confirmation.");
            await Capture(outputDirectory, "loot-over-capacity-3840x2160.png", new Vector2I(3840, 2160));

            // 丢弃两件仓库装备腾位 → 可以确认。
            _test.True(window.ToggleWarehouseEntry(0), "Warehouse row 0 should toggle to discard.");
            _test.True(window.ToggleWarehouseEntry(1), "Warehouse row 1 should toggle to discard.");
            window.ApplyPreview(Preview(true, 12, 12));
            _test.False(window.confirm_button.Disabled, "A fitting preview must enable confirmation.");
            _test.True(window.HoverWarehouseEntry(0), "Hovering discarded warehouse slot should show discard tooltip.");
            await Capture(outputDirectory, "loot-discard-to-fit-3840x2160.png", new Vector2I(3840, 2160));

            display.ApplySettings(new DisplaySettingsService.DisplaySettings(new Vector2I(1280, 720), false), Root);
            await WaitForResolution(new Vector2I(1280, 720));
            window.ClearHover();
            await Capture(outputDirectory, "loot-discard-to-fit-1280x720.png", new Vector2I(1280, 720));
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            window?.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
            RequestTestExit(_test.Finish("Battle loot settlement window native capture"));
        }
    }

    private static BattleLootSettlementWindowData BuildWindowData(
        IReadOnlyDictionary<StringName, ItemDefinition> items
    )
    {
        var pending = new List<BattleLootSettlementEntrySnapshot>
        {
            Pending(items, "loot_stack_01", "iron_ore", 5, false, "战斗掉落", false, false),
            Pending(items, "loot_eq_000201", "leather_cap", 1, true, "战斗掉落", false, false),
            Pending(items, "salvage_eq_000150", "acc_phoenix_rebirth_necklace", 1, true, "阵亡队员 护卫 的遗物", true, true),
            Pending(items, "salvage_eq_000151", "leather_jerkin", 1, true, "阵亡队员 护卫 的遗物", true, false),
        };
        var warehouse = new List<BattleLootWarehouseEntrySnapshot>();
        for (int index = 0; index < 9; index++)
            warehouse.Add(Warehouse(items, "bronze_sword", $"eq_{100 + index:D6}", 1, true));
        warehouse.Add(Warehouse(items, "healing_herb", "", 12, false));
        warehouse.Add(Warehouse(items, "travel_ration", "", 20, false));
        return new BattleLootSettlementWindowData(
            true,
            "荒狼巢穴",
            pending,
            warehouse,
            new StringName[] { "loot_stack_01" },
            12,
            11
        );
    }

    private static BattleLootSettlementEntrySnapshot Pending(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        string entryId,
        string itemId,
        int quantity,
        bool equipment,
        string origin,
        bool salvage,
        bool unique
    )
    {
        items.TryGetValue(itemId, out ItemDefinition item);
        StringName grantedSkillId =
            item != null && item.GrantedSkillId != null ? item.GrantedSkillId : (StringName)"";
        return new BattleLootSettlementEntrySnapshot
        {
            EntryId = entryId,
            ItemId = itemId,
            DisplayName = item?.DisplayName ?? itemId,
            Description = item?.Description ?? "",
            Icon = item?.IconAssetId ?? "",
            Quantity = quantity,
            IsEquipment = equipment,
            InstanceId = equipment ? entryId.Replace("salvage_", "").Replace("loot_", "") : "",
            Rarity = unique ? 4 : 1,
            CurrentDurability = unique ? 200 : 60,
            OriginLabel = origin,
            IsDeathSalvage = salvage,
            IsWorldUnique = unique,
            ItemCategory = item != null ? item.GetItemCategoryNormalized() : (StringName)(equipment ? "equipment" : "misc"),
            IsSkillBook = item?.CategoryKind == ItemCategoryKind.SkillBook || grantedSkillId != (StringName)"",
            GrantedSkillId = grantedSkillId,
            GrantedSkillName = "",
            IsStackable = item?.IsStackable ?? !equipment,
            StackLimit = item?.GetEffectiveMaxStack() ?? (equipment ? 1 : 99),
        };
    }

    private static BattleLootWarehouseEntrySnapshot Warehouse(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        string itemId,
        string instanceId,
        int quantity,
        bool equipment
    )
    {
        items.TryGetValue(itemId, out ItemDefinition item);
        StringName grantedSkillId =
            item != null && item.GrantedSkillId != null ? item.GrantedSkillId : (StringName)"";
        return new BattleLootWarehouseEntrySnapshot
        {
            ItemId = itemId,
            InstanceId = instanceId,
            DisplayName = item?.DisplayName ?? itemId,
            Description = item?.Description ?? "",
            Icon = item?.IconAssetId ?? "",
            Quantity = quantity,
            IsEquipment = equipment,
            Rarity = 1,
            CurrentDurability = equipment ? 60 : 0,
            ItemCategory = item != null ? item.GetItemCategoryNormalized() : (StringName)(equipment ? "equipment" : "misc"),
            IsSkillBook = item?.CategoryKind == ItemCategoryKind.SkillBook || grantedSkillId != (StringName)"",
            GrantedSkillId = grantedSkillId,
            GrantedSkillName = "",
            IsStackable = item?.IsStackable ?? !equipment,
            StackLimit = item?.GetEffectiveMaxStack() ?? (equipment ? 1 : 99),
        };
    }

    private static BattleLootSettlementPreviewSnapshot Preview(bool fits, int used, int capacity) =>
        new()
        {
            Ok = true,
            Fits = fits,
            UsedSlotsAfter = used,
            Capacity = capacity,
            Message = fits
                ? $"确认后共享仓库占用 {used}/{capacity} 格。"
                : $"共享仓库空间不足：确认后需要 {used} 格，容量 {capacity} 格。请少拿一些或丢弃仓库物品。",
        };

    private static bool ContainsId(IReadOnlyList<StringName> ids, StringName id)
    {
        foreach (StringName candidate in ids)
        {
            if (candidate == id)
                return true;
        }
        return false;
    }

    private async Task Capture(string directory, string fileName, Vector2I expected)
    {
        await ToSignal(this, SignalName.ProcessFrame);
        await ToSignal(this, SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image frame = Root.GetTexture().GetImage();
        _test.Eq(frame.GetSize(), expected, "Native capture must preserve the requested viewport pixels.");
        string path = Path.Combine(directory, fileName);
        _test.Eq(frame.SavePng(path), Error.Ok, "Native loot window capture should save outside the repository.");
        ConsoleProcessOutput.WriteStandard($"BATTLE_LOOT_CAPTURE={path}");
    }

    private async Task WaitForResolution(Vector2I expected)
    {
        for (int frame = 0; frame < 120; frame++)
        {
            if (Root.Size == expected)
                return;
            await ToSignal(this, SignalName.ProcessFrame);
        }
        throw new TimeoutException($"Native window did not reach {expected}.");
    }

    private static string ResolveCaptureDirectory()
    {
        string configured = OS.GetEnvironment("MAGIC_BATTLE_LOOT_CAPTURE_DIR").Trim();
        string directory = configured.Length > 0
            ? configured
            : Path.Combine(Path.GetTempPath(), "magic-animation", "battle-loot-20261017", "captures");
        if (!Path.IsPathFullyQualified(directory))
            throw new InvalidOperationException("MAGIC_BATTLE_LOOT_CAPTURE_DIR must be an absolute path.");
        string fullDirectory = Path.GetFullPath(directory);
        string projectRoot = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(ProjectSettings.GlobalizePath("res://"))
        );
        string projectPrefix = projectRoot + Path.DirectorySeparatorChar;
        if (fullDirectory.StartsWith(projectPrefix, StringComparison.OrdinalIgnoreCase)
            || string.Equals(fullDirectory, projectRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Native captures must stay outside the repository.");
        Directory.CreateDirectory(fullDirectory);
        return fullDirectory;
    }
}
