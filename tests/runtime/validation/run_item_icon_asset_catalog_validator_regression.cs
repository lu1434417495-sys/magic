using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

public partial class run_item_icon_asset_catalog_validator_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ApplicationLifetimeCoordinator coordinator =
                Root.GetNode<ApplicationLifetimeCoordinator>(
                    "ApplicationLifetimeCoordinator"
                );
            AssertProductionInventory(coordinator);
            AssertInvalidItemsBlockPublication(coordinator);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected item icon asset catalog exception: {exception}");
        }

        RequestTestExit(_test.Finish("Item icon asset catalog validator regression"));
    }

    private void AssertProductionInventory(ApplicationLifetimeCoordinator coordinator)
    {
        using ItemContentRegistry registry = new();
        IReadOnlyDictionary<StringName, ItemDefinition> formalItems =
            registry.GetItemDefsTyped();
        ContentSnapshot snapshot = coordinator.ContentHost.GetSnapshot();
        ItemDefinition[] withIcons = formalItems.Values
            .Where(definition => !string.IsNullOrEmpty(definition?.IconAssetId))
            .ToArray();
        _test.Eq(
            withIcons.Length,
            ContentJsonSourceEntryCounter.CountEntries(
                ItemContentJsonAuthoringDomain.ProductionDirectory,
                entry => ContentJsonSourceEntryCounter.HasNonEmptyString(entry, "icon_asset_id")
            ),
            "formal items should retain every authored non-empty icon asset ID"
        );
        _test.Eq(
            withIcons.Count(definition => definition.IconAssetId == EngineAssetIds.DefaultItemIcon),
            ContentJsonSourceEntryCounter.CountEntries(
                ItemContentJsonAuthoringDomain.ProductionDirectory,
                entry => entry.TryGetProperty("icon_asset_id", out System.Text.Json.JsonElement icon)
                    && icon.GetString() == EngineAssetIds.DefaultItemIcon
            ),
            "formal items authored with the default item icon should keep it"
        );
        var flameMageIcons = new Dictionary<StringName, string>
        {
            ["armor_flame_mage_head"] = "ui.item.flame_mage.head",
            ["armor_flame_mage_body"] = "ui.item.flame_mage.body",
            ["armor_flame_mage_hands"] = "ui.item.flame_mage.hands",
            ["armor_flame_mage_feet"] = "ui.item.flame_mage.feet",
            ["acc_flame_mage_cloak_4"] = "ui.item.flame_mage.cloak",
            ["acc_flame_mage_necklace_4"] = "ui.item.flame_mage.necklace",
            ["acc_flame_mage_ring_1_4"] = "ui.item.flame_mage.ring_burning",
            ["acc_flame_mage_ring_2_4"] = "ui.item.flame_mage.ring_conversion",
            ["acc_flame_mage_trinket_4"] = "ui.item.flame_mage.ash_bottle",
            ["acc_flame_mage_badge_4"] = "ui.item.flame_mage.badge",
        };

        foreach ((StringName itemId, string iconAssetId) in flameMageIcons)
        {
            _test.True(formalItems.TryGetValue(itemId, out ItemDefinition definition),
                $"flame mage item {itemId} should exist in the formal item catalog");
            _test.Eq(definition?.IconAssetId, iconAssetId,
                $"flame mage item {itemId} should retain its dedicated icon asset ID");
        }
        var silvermoonIcons = new Dictionary<StringName, string>
        {
            ["armor_silvermoon_ranger_head"] = "item.silvermoon_ranger.head",
            ["armor_silvermoon_ranger_body"] = "item.silvermoon_ranger.body",
            ["armor_silvermoon_ranger_hands"] = "item.silvermoon_ranger.hands",
            ["armor_silvermoon_ranger_feet"] = "item.silvermoon_ranger.feet",
            ["acc_silvermoon_ranger_cloak"] = "item.silvermoon_ranger.cloak",
            ["acc_silvermoon_ranger_necklace"] = "item.silvermoon_ranger.necklace",
            ["acc_silvermoon_ranger_ring_1"] = "item.silvermoon_ranger.ring_1",
            ["acc_silvermoon_ranger_ring_2"] = "item.silvermoon_ranger.ring_2",
            ["acc_silvermoon_ranger_trinket"] = "item.silvermoon_ranger.trinket",
            ["acc_silvermoon_ranger_badge"] = "item.silvermoon_ranger.badge",
        };

        _test.Eq(silvermoonIcons.Count, 10, "silvermoon ranger should define ten dedicated item icons");
        foreach ((StringName itemId, string iconAssetId) in silvermoonIcons)
        {
            _test.True(formalItems.TryGetValue(itemId, out ItemDefinition definition),
                $"silvermoon ranger item {itemId} should exist in the formal item catalog");
            _test.Eq(definition?.IconAssetId, iconAssetId,
                $"silvermoon ranger item {itemId} should retain its dedicated icon asset ID");
            _test.True(
                snapshot.Items.TryGetValue(itemId, out ItemDefinition snapshotDefinition)
                    && snapshotDefinition.IconAssetId == iconAssetId,
                $"published silvermoon ranger item {itemId} should retain its dedicated icon asset ID"
            );
            _test.True(
                coordinator.ContentHost.EngineAssets.ResolveContentAssetBorrowed<Texture2D>(
                    new StringName(iconAssetId)
                ) != null,
                $"silvermoon ranger icon {iconAssetId} should resolve to a Texture2D"
            );
        }
        _test.Eq(
            ItemIconAssetCatalogValidator.Validate(
                snapshot.Items,
                coordinator.ContentHost.EngineAssets
            ).Count,
            0,
            "every non-empty formal item icon ID should resolve as a catalog Texture2D"
        );
    }

    private void AssertInvalidItemsBlockPublication(
        ApplicationLifetimeCoordinator coordinator
    )
    {
        ItemDefinition unknown = BuildItem("unknown_item_icon", "test.item_icon.unknown");
        ItemDefinition wrongType = BuildItem("wrong_type_item_icon", "battle.board.prop_scene");
        var items = new Dictionary<StringName, ItemDefinition>
        {
            [unknown.ItemId] = unknown,
            [wrongType.ItemId] = wrongType,
        };
        ProcessContentHost mainHost = coordinator.ContentHost;
        long mainEpoch = mainHost.Epoch;
        Exception failure;

        using (
            ProcessContentHost probe = ProcessContentHost.CreateSyntheticPublicationProbeForTest(
                epoch => new ContentSnapshotBuildArtifact(
                    SyntheticContentSnapshotFactory.Create(
                        new SyntheticContentSnapshotSeed
                        {
                            Epoch = epoch,
                            Items = items,
                        }
                    )
                ),
                mainHost.EngineAssets
            )
        )
        {
            failure = Capture(() => probe.BuildAndSeal());
            _test.False(probe.HasSnapshot, "invalid item icons must not publish a snapshot");
            _test.Eq(
                probe.RollbackAttemptCountForTest,
                1,
                "invalid item icon publication should roll back once"
            );
        }

        _test.True(
            failure is InvalidDataException,
            "unknown or wrong-type item icons should fail snapshot publication"
        );
        _test.True(
            failure?.Message.Contains("test.item_icon.unknown", StringComparison.Ordinal) == true,
            "publication failure should identify the unknown item icon ID"
        );
        _test.True(
            failure?.Message.Contains("battle.board.prop_scene", StringComparison.Ordinal) == true,
            "publication failure should identify the wrong-type item icon ID"
        );
        _test.Eq(mainHost.Epoch, mainEpoch, "failed item publication must not advance epoch");
    }

    private static ItemDefinition BuildItem(StringName itemId, string iconAssetId) =>
        new TestItemDefinitionBuilder
        {
            item_id = itemId,
            display_name = itemId.ToString(),
            icon_asset_id = iconAssetId,
            is_stackable = false,
            max_stack = 1,
        }.ToDefinition();

    private static Exception Capture(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
