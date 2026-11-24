using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

// Controlled claimable production quest; verifies the runtime transaction, not natural quest progression.
public partial class run_quest_claim_transaction_regression : LifecycleTestSceneTree
{
    private static readonly StringName QuestId = "tutorial_first_blood";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try { TestClaim(false); TestClaim(true); }
        catch (Exception ex) { _test.Fail($"Unexpected exception: {ex}"); }
        finally { RequestTestExit(_test.Finish("Quest claim transaction regression")); }
    }

    private void TestClaim(bool locked)
    {
        var runner = new GameTextCommandRunner();
        runner.initialize();
        try
        {
            _test.True(runner.ExecuteLine("game new test").ok, "Create test world.");
            GameSession session = runner.GetSession().GetGameSessionTyped();
            GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
            QuestDefinition quest = session.GetContentCatalogTyped().GetQuestDefTyped(QuestId);
            var state = new QuestState { quest_id = QuestId };
            state.MarkAccepted(runtime.GetWorldStep());
            foreach (var objective in quest.Objectives)
                state.RecordObjectiveProgress(objective.ObjectiveId, objective.TargetValue, objective.TargetValue);
            state.MarkCompleted(runtime.GetWorldStep());
            _test.True(runtime.GetPartyState().SetClaimableQuestState(state), "Seed completed production quest.");
            var village = runtime.GetActiveWorldRuntimeData().Settlements.First(s =>
                s.BuildSaveSnapshotPlain().TryGetValue("template_id", out object id) && (string)id == "template_village");
            runtime.ClearSettlementEntryContext();
            runtime.SetPlayerCoord(village.Origin);
            runtime.SetSelectedCoord(village.Origin);
            runtime.SetActiveSettlementId(village.SettlementId);
            runtime.SetRuntimeActiveModalKind(RuntimeModalKind.None);
            _test.True(runtime.CommandWarehouseAddItemTyped("iron_ore", 3).Ok, "Seed unrelated warehouse stock.");
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.quest_claim.baseline"), Error.Ok, "Persist legal fixture.");
            // Distinct session and runtime projections catch accidental cross-over during rollback.
            runtime._world_map_data_context.SetWorldStep(31);
            using (var world = session.GetWorldDataLease())
            {
                world.Value["world_step"] = 47;
                _test.Eq((Error)session.SetWorldData(WorldRuntimeData.FromDictionary(world.Value)), Error.Ok, "Set independent session world step.");
            }
            session.QueuePostDecodeSave("quest.claim.checkpoint");
            session.SetPlayerCoord(session.GetPlayerCoord() + Vector2I.Right);
            if (locked)
            {
                session.SetBattleSaveLock(true);
                _test.Eq((Error)session.FlushGameState(), Error.Busy, "Establish locked error checkpoint.");
            }
            else session.fail_payload_write = true;
            PartyState oldRoot = runtime.GetPartyState();
            int gold = oldRoot.GetGold();
            int pending = oldRoot.pending_character_rewards.Count;
            int ore = runtime.GetPartyWarehouseService().CountItem("iron_ore");
            int heavyStrikeBooks = runtime.GetPartyWarehouseService().CountItem("skill_book_warrior_heavy_strike");
            Vector2I player = runtime.GetPlayerCoord();
            Vector2I selected = runtime.GetSelectedCoord();
            Vector2I sessionCoord = session.GetPlayerCoord();
            int step = runtime.GetWorldStep();
            StringName member = runtime.GetPartySelectedMemberId();
            int fog = runtime.GetFogSystem().GetFogState(player, "player");
            SaveStatus status = CaptureStatus(session);
            RuntimeCommandResult failure = runtime.CommandClaimQuestTyped(QuestId);
            _test.Eq(failure.Code, RuntimeCommandCode.PersistenceFailure, "Failed save rejects claim.");
            PartyState restored = runtime.GetPartyState();
            _test.True(ReferenceEquals(restored, session.GetPartyState()), "Runtime and session share canonical party after rollback.");
            _test.Eq(restored.GetGold(), gold, "Failed claim restores gold.");
            _test.Eq(restored.pending_character_rewards.Count, pending, "Failed claim restores reward queue.");
            _test.True(restored.HasClaimableQuest(QuestId), "Failed claim remains claimable.");
            _test.False(restored.HasCompletedQuest(QuestId), "Failed claim is not completed.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem("iron_ore"), ore, "Unrelated stock survives rollback.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem("skill_book_warrior_heavy_strike"), heavyStrikeBooks, "Failed claim restores skill book stock.");
            _test.Eq(runtime.GetPlayerCoord(), player, "Runtime coordinate survives rollback.");
            _test.Eq(runtime.GetSelectedCoord(), selected, "Selection survives rollback.");
            _test.Eq(runtime.GetPartySelectedMemberId(), member, "Selected party member survives rollback.");
            _test.Eq(session.GetPlayerCoord(), sessionCoord, "Session coordinate survives rollback.");
            _test.Eq(runtime.GetWorldStep(), step, "Runtime world step survives rollback.");
            using (var world = session.GetWorldDataLease())
                _test.Eq(world.Value["world_step"].AsInt32(), 47, "Independent session world step survives rollback.");
            _test.Eq(runtime.GetFogSystem().GetFogState(player, "player"), fog, "Fog survives rollback.");
            _test.Eq(CaptureStatus(session), status, "Dirty scopes, reasons and error checkpoint survive rollback.");
            _test.False(ReferenceEquals(oldRoot, restored), "Rollback retires the mutated root.");
            {
                var sink = new RecordingSink();
                bool console = GameLog.IsConsoleOutputEnabled;
                try
                {
                    GameLog.AddSink(sink); GameLog.IsConsoleOutputEnabled = false;
                    _test.Eq((Error)session.SetPartyState(oldRoot), Error.InvalidData, "Retired root cannot be written back.");
                }
                finally { GameLog.IsConsoleOutputEnabled = console; GameLog.RemoveSink(sink); }
                _test.True(sink.Has("session.party.retired_graph"), "Old root rejection is the retired-graph contract.");
                _test.False(sink.HasUnexpectedErrors(), "No unrelated errors are hidden.");
            }
            session.fail_payload_write = false;
            session.SetBattleSaveLock(false);
            RuntimeCommandResult success = runtime.CommandClaimQuestTyped(QuestId);
            _test.True(success.Ok, $"Retry succeeds: {success.Message}");
            _test.Eq(runtime.GetPartyState().GetGold(), gold + 50, "One claim grants 50 gold.");
            _test.Eq(runtime.GetPendingRewardCount(), pending, "Skill book reward does not queue pending character reward.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem("skill_book_warrior_heavy_strike"), heavyStrikeBooks + 1, "One claim grants 1 heavy-strike skill book.");
            _test.False(runtime.CommandClaimQuestTyped(QuestId).Ok, "Repeated claim is rejected.");
            _test.Eq(runtime.GetPartyState().GetGold(), gold + 50, "Repeated claim grants no gold.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem("skill_book_warrior_heavy_strike"), heavyStrikeBooks + 1, "Repeated claim grants no duplicate skill book.");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "Read durable claim.");
            PartyState loaded = session.GetPartyState();
            _test.True(loaded.HasCompletedQuest(QuestId), "Completion survives reload.");
            _test.Eq(loaded.GetGold(), gold + 50, "Gold survives reload.");
            _test.Eq(loaded.pending_character_rewards.Count, pending, "Pending reward count survives reload.");
            _test.Eq(CountWarehouseStack(loaded, "skill_book_warrior_heavy_strike"), heavyStrikeBooks + 1, "Skill book reward survives reload.");
            runtime.SetPartyState(loaded);
        }
        finally { runner.Dispose(true); }
    }

    private static int CountWarehouseStack(PartyState party, string itemId)
    {
        if (party?.warehouse_state?.stacks == null)
            return 0;
        int total = 0;
        foreach (WarehouseStackState stack in party.warehouse_state.stacks)
        {
            if (stack != null && stack.item_id == new StringName(itemId))
                total += stack.quantity;
        }
        return total;
    }

    private readonly record struct SaveStatus(bool Pending, bool Locked, int Error, string ErrorReason,
        bool PostDecodePending, string DirtyScopes, string PostDecodeReasons);
    private static SaveStatus CaptureStatus(GameSession session)
    {
        using var lease = session.GetSaveStatusLease();
        GDictionary status = lease.Value;
        return new SaveStatus(status["has_pending_save"].AsBool(), status["battle_save_locked"].AsBool(),
            status["last_error"].AsInt32(), status["last_error_reason"].AsString(),
            status["post_decode_save_pending"].AsBool(), Join(status["dirty_scopes"]), Join(status["post_decode_save_reasons"]));
    }
    private static string Join(Variant value)
    {
        var items = new List<string>();
        foreach (Variant entry in value.AsGodotArray()) items.Add(entry.AsString());
        return string.Join("\u001f", items);
    }
    private sealed class RecordingSink : IGameLogSink
    {
        private readonly List<GameLogRecord> _records = new();
        public void Write(GameLogRecord record) => _records.Add(record);
        public bool Has(string id) => _records.Exists(record => record.EventId == id);
        public bool HasUnexpectedErrors() => _records.Exists(record => record.Level >= GameLogLevel.Error && record.EventId != "session.party.retired_graph");
    }
}
