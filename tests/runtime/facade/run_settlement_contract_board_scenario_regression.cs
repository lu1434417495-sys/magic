#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_settlement_contract_board_scenario_regression : LifecycleTestSceneTree
{
    private const string SettlementId = "board_test_settlement";
    private const string ActionId = "service:contract_board";
    private const string QuestId = "board_confirmation_quest";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(RunAsync);

    private async void RunAsync()
    {
        RuntimeFixture? fixture = null;
        try
        {
            fixture = await CreateFixture();
            if (fixture is not { } readyFixture)
                throw new InvalidOperationException("Contract-board fixture was not created.");
            ExerciseConfirmationCancellationAndAcceptance(readyFixture.Runtime);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected settlement contract-board scenario exception: {exception}");
        }
        finally
        {
            if (fixture is { } readyFixture)
                await DisposeFixture(readyFixture);
            RequestTestExit(_test.Finish("Settlement contract-board facade scenario regression"));
        }
    }

    private void ExerciseConfirmationCancellationAndAcceptance(GameRuntimeFacade runtime)
    {
        RuntimeCommandResult opened = runtime.CommandExecuteSettlementActionTyped(
            ActionId,
            new GDictionary()
        );
        _test.True(opened.Ok, $"contract-board service must open through the facade. message={opened.Message}");
        _test.Eq(runtime.GetActiveModalKind(), RuntimeModalKind.ContractBoard, "opening must select the contract-board modal");

        SettlementActionRequest action = new(
            SettlementId,
            ActionId,
            ActionId,
            "",
            0,
            SettlementSubmissionSource.ContractBoard
        );
        var primary = new SettlementQuestBoardActionRequest(
            action,
            QuestBoardKind.ContractBoard,
            QuestBoardActionKind.PrimaryAction,
            QuestId
        );
        RuntimeCommandResult confirmationRequested = runtime.CommandExecuteQuestBoardActionTyped(primary);
        QuestBoardWindowData pending = runtime.GetActiveQuestBoardWindowDataTyped();
        _test.True(confirmationRequested.Ok, "a confirmation-gated contract must request confirmation before acceptance");
        _test.Eq(pending.Confirmation?.QuestId.ToString() ?? "", QuestId, "board context must retain the pending quest confirmation");
        _test.False(runtime.GetPartyState().HasActiveQuest(QuestId), "requesting confirmation must not accept the quest");

        RuntimeCommandResult cancelled = runtime.CommandExecuteQuestBoardActionTyped(
            new SettlementQuestBoardActionRequest(
                action,
                QuestBoardKind.ContractBoard,
                QuestBoardActionKind.CancelConfirmation,
                ""
            )
        );
        QuestBoardWindowData afterCancel = runtime.GetActiveQuestBoardWindowDataTyped();
        _test.True(cancelled.Ok, $"facade cancellation must route to the active board. message={cancelled.Message}");
        _test.True(afterCancel.IsValid && afterCancel.Confirmation == null, "cancellation must refresh a valid board context without confirmation");
        _test.Eq(runtime.GetActiveModalKind(), RuntimeModalKind.ContractBoard, "cancellation must not close the board");

        _test.False(
            runtime.CommandExecuteQuestBoardActionTyped(primary with { ConfirmAccept = true }).Ok,
            "confirmation bypass after cancellation must be rejected"
        );
        _test.False(runtime.GetPartyState().HasActiveQuest(QuestId), "rejected bypass must not mutate party quest state");

        _test.True(runtime.CommandExecuteQuestBoardActionTyped(primary).Ok, "a later primary submission must request confirmation again");
        RuntimeCommandResult accepted = runtime.CommandExecuteQuestBoardActionTyped(
            primary with { ConfirmAccept = true }
        );
        QuestBoardWindowData acceptedBoard = runtime.GetActiveQuestBoardWindowDataTyped();
        _test.True(accepted.Ok, $"confirmed contract must accept through the facade. message={accepted.Message}");
        _test.True(runtime.GetPartyState().HasActiveQuest(QuestId), "confirmed acceptance must persist the active quest state");
        _test.True(acceptedBoard.Entries.Any(entry => entry.QuestId == QuestId && entry.StateId == "active"), "board refresh must publish the active state after acceptance");
        _test.Eq(acceptedBoard.Confirmation, null, "accepted contract must clear its confirmation context");
    }

    private async Task<RuntimeFixture> CreateFixture()
    {
        GameSession session = GameSessionTestFactory.CreateSyntheticFromProcessSnapshot(
            seed => seed.Quests = new Dictionary<StringName, QuestDefinition>
            {
                [QuestId] = BuildQuestDefinition(),
            }
        );
        session.Name = "SettlementContractBoardScenarioSession";
        Root.AddChild(session);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        PartyState party = BuildParty();
        GDictionary world = BuildWorld();
        session.ConfigureRuntimeWorldForTests(
            "settlement_contract_board_scenario",
            "test",
            world,
            party,
            "settlement_contract_board_scenario",
            "Settlement Contract Board Scenario",
            new Vector2I(8, 8),
            TestWorldGenerationDefinitionFactory.Load("test")
        );
        var runtime = new GameRuntimeFacade();
        runtime.SetupForTestFixture(session, party, Vector2I.Zero, Vector2I.Zero, "player");
        runtime.SetActiveSettlementId(SettlementId);
        runtime.SetRuntimeActiveModalKind(RuntimeModalKind.Settlement);
        runtime._world_map_data_context.BindRootWorldData(world);
        runtime._world_map_data_context.SyncActiveWorldContext(
            session._generation_definition,
            new WorldMapGridSystem(),
            Vector2I.Zero,
            Vector2I.Zero
        );
        runtime._fog_system.Setup(new Vector2I(8, 8));
        runtime._fog_system.RebuildVisibilityForFaction(
            "player",
            new[] { new VisionSourceData("board-scenario", Vector2I.Zero, 6, "player") }
        );
        IReadOnlyDictionary<StringName, ItemDefinition> items = session.GetItemDefsTyped();
        runtime._character_management.setup(party, session.GetContentCatalogTyped().GetSkillDefinitionsTyped(), session.GetProfessionDefsTyped(), session.GetAchievementDefsTyped(), items, session.GetQuestDefsTyped(), session.AllocateEquipmentInstanceId, session.GetProgressionIdentityCatalogTyped());
        runtime._party_warehouse_service.Setup(party, items, session.AllocateEquipmentInstanceId);
        runtime._settlement_command_handler.SetupRuntime(runtime);
        runtime._warehouse_handler.Setup(runtime);
        runtime._quest_command_handler.Setup(runtime);
        runtime._reward_flow_handler.Setup(runtime);
        return new RuntimeFixture(runtime, session);
    }

    private async Task DisposeFixture(RuntimeFixture fixture)
    {
        fixture.Session.DiscardPendingSave();
        fixture.Runtime.Dispose();
        _test.Eq(fixture.Session.ClearPersistedGame(), (int)Error.Ok, "scenario save cleanup must succeed");
        fixture.Session.QueueFree();
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static QuestDefinition BuildQuestDefinition() => new(
        QuestId, "确认契约", "验证确认取消与接取。", "service_contract_board",
        Array.Empty<StringName>(), Array.Empty<QuestAcceptRequirementDefinition>(),
        new[] { new QuestObjectiveDefinition("defeat_once", "defeat_enemy", "", 1) },
        new[] { new QuestRewardDefinition("gold", 1, "", 0, "", Array.Empty<QuestPendingRewardEntryDefinition>()) },
        false, "service_contract_board", new StringName[] { "contract_board" },
        "", "已确认接取确认契约。", "", "确认要接取这个契约吗？"
    );

    private static PartyState BuildParty()
    {
        var party = new PartyState { leader_member_id = "hero", main_character_member_id = "hero", active_member_ids = new StringNameList { "hero" }, gold = 100 };
        var hero = new PartyMemberState { member_id = "hero", display_name = "Hero", current_hp = 20, current_mp = 4, progression = new UnitProgress { unit_id = "hero", display_name = "Hero", unit_base_attributes = new UnitBaseAttributes() } };
        hero.progression.unit_base_attributes.custom_stats["storage_space"] = 12;
        hero.progression.unit_base_attributes.custom_stats["hp_max"] = 40;
        hero.progression.unit_base_attributes.custom_stats["mp_max"] = 12;
        party.SetMemberState(hero);
        return party;
    }

    private static GDictionary BuildWorld() => new()
    {
        ["map_seed"] = 1, ["world_step"] = 0, ["next_equipment_instance_serial"] = 1,
        ["active_submap_id"] = "", ["submap_return_stack"] = new GArray(), ["world_events"] = new GArray(),
        ["encounter_anchors"] = new GArray(), ["resource_nodes"] = new GArray(), ["mounted_submaps"] = new GDictionary(), ["world_npcs"] = new GArray(),
        ["player_start_coord"] = Vector2I.Zero, ["player_start_settlement_id"] = SettlementId, ["player_start_settlement_name"] = "测试据点",
        ["fog_states"] = new GDictionary { ["version"] = WorldMapFogSystem.PersistentStateVersion, ["factions"] = new GDictionary() },
        ["settlements"] = new GArray { new GDictionary
        {
            ["entity_id"] = "settlement_board", ["template_id"] = "template_board", ["settlement_id"] = SettlementId, ["display_name"] = "测试据点", ["tier"] = 1, ["tier_name"] = "村镇", ["faction_id"] = "neutral", ["country_id"] = "", ["origin"] = Vector2I.Zero, ["footprint_size"] = Vector2I.One,
            ["facilities"] = new GArray(), ["service_npcs"] = new GArray(), ["is_player_start"] = true,
            ["settlement_state"] = new GDictionary { ["visited"] = true, ["reputation"] = 0, ["active_conditions"] = new GArray(), ["cooldowns"] = new GDictionary(), ["shop_states"] = new GDictionary() },
            ["available_services"] = new GArray { new GDictionary { ["action_id"] = ActionId, ["facility_name"] = "任务板", ["npc_name"] = "传令官", ["service_type"] = "契约", ["interaction_script_id"] = "service_contract_board" } },
        } },
    };

    private sealed record RuntimeFixture(GameRuntimeFacade Runtime, GameSession Session);
}
