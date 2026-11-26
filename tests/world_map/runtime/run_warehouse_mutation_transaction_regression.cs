using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_warehouse_mutation_transaction_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { TestEquipmentAdd(); TestBookUse(); TestPracticeScrollUse(); }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally { RequestTestExit(_test.Finish("Warehouse mutation transaction regression")); }
    }

    private void TestEquipmentAdd()
    {
        var runner = new GameTextCommandRunner(); runner.initialize();
        try
        {
            _test.True(runner.ExecuteLine("game new test").ok, "Create equipment fixture.");
            GameSession session = runner.GetSession().GetGameSessionTyped();
            GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
            _test.True(runner.ExecuteLine("party open").ok && runner.ExecuteLine("party warehouse").ok, "Open warehouse.");
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.add.baseline"), Error.Ok, "Save baseline.");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "Retire runtime party using real reload.");
            int sessionSerial = session.GetNextEquipmentInstanceSerial();
            var world = runtime._world_map_data_context.RootRuntimeData;
            world.AdvanceNextEquipmentInstanceSerial(sessionSerial + 20);
            int runtimeSerial = world.NextEquipmentInstanceSerial;
            runtime._world_map_data_context.SetWorldStep(31);
            using (var lease = session.GetWorldDataLease())
            {
                lease.Value["world_step"] = 47;
                _test.Eq((Error)session.SetWorldData(WorldRuntimeData.FromDictionary(lease.Value)), Error.Ok, "Set distinct session world.");
            }
            session.QueuePostDecodeSave("warehouse.add.checkpoint");
            session.SetPlayerCoord(session.GetPlayerCoord() + Vector2I.Right);
            SaveStatus before = CaptureStatus(session);
            int count = runtime.GetPartyWarehouseService().CountItem("bronze_sword");
            StringName selected = runtime.GetPartySelectedMemberId();
            RuntimeCommandResult failed = SuppressRetiredGraph(() => runtime.CommandWarehouseAddItemTyped("bronze_sword", 1));
            _test.Eq(failed.Code, RuntimeCommandCode.PersistenceFailure, "Retired root rejects add during stage.");
            _test.True(ReferenceEquals(runtime.GetPartyState(), session.GetPartyState()), "Rollback restores canonical party.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem("bronze_sword"), count, "Failed add restores inventory.");
            _test.Eq(runtime.GetPartySelectedMemberId(), selected, "Failed add restores selection.");
            _test.Eq(runtime._world_map_data_context.RootRuntimeData.NextEquipmentInstanceSerial, runtimeSerial, "Failed add restores runtime serial.");
            _test.Eq(session.GetNextEquipmentInstanceSerial(), sessionSerial, "Failed add restores session serial.");
            _test.Eq(runtime.GetWorldStep(), 31, "Failed add preserves runtime world.");
            using (var lease = session.GetWorldDataLease())
                _test.Eq(lease.Value["world_step"].AsInt32(), 47, "Failed add preserves session world.");
            _test.Eq(CaptureStatus(session), before, "Failed add restores dirty checkpoint.");
            session.fail_payload_write = true;
            _test.True(runtime.CommandWarehouseAddItemTyped("bronze_sword", 1).Ok, "Add stages despite payload failure injection.");
            var added = runtime.GetPartyState().warehouse_state.GetNonEmptyEquipmentInstancesTyped()
                .Where(item => item.item_id == new StringName("bronze_sword")).Last();
            StringName id = added.instance_id;
            _test.True(session.HasPendingSave(), "Add leaves pending staged changes.");
            session.fail_payload_write = false;
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.add.flush"), Error.Ok, "Flush added equipment.");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "Reload added equipment.");
            runtime.SetPartyState(session.GetPartyState());
            _test.True(runtime.GetPartyWarehouseService().GetEquipmentInstanceById(id, "bronze_sword") != null, "Persisted instance survives reload.");
            _test.True(runtime.CommandWarehouseAddItemTyped("bronze_sword", 1).Ok, "Next equipment add succeeds.");
            var ids = runtime.GetPartyState().warehouse_state.GetNonEmptyEquipmentInstancesTyped()
                .Where(item => item.item_id == new StringName("bronze_sword")).Select(item => item.instance_id).ToArray();
            _test.Eq(ids.Distinct().Count(), ids.Length, "Allocator never reuses persisted instance ID.");
            _test.True(session.GetNextEquipmentInstanceSerial() > runtimeSerial, "Serial advances after reload.");
        }
        finally { runner.Dispose(true); }
    }

    private void TestBookUse()
    {
        var runner = new GameTextCommandRunner(); runner.initialize();
        try
        {
            _test.True(runner.ExecuteLine("game new test").ok, "Create skill book fixture.");
            GameSession session = runner.GetSession().GetGameSessionTyped();
            GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
            StringName member = "player_sword_01";
            var progress = runtime.GetPartyState().GetMemberState(member).progression;
            var skill = session.GetSkillDefinitionsTyped().OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal)
                .First(pair => pair.Value.LearnSource == "book" &&
                    !(progress.GetSkillProgress(pair.Key)?.is_learned ?? false) &&
                    session.GetItemDefsTyped().ContainsKey(new StringName($"skill_book_{pair.Key}")));
            StringName book = new($"skill_book_{skill.Key}");
            _test.True(runtime.CommandWarehouseAddItemTyped(book, 1).Ok, "Add production skill book.");
            _test.True(runner.ExecuteLine("party open").ok && runner.ExecuteLine("party warehouse").ok, "Open book warehouse.");
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.book.baseline"), Error.Ok, "Persist book baseline.");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "Retire runtime party using real reload.");
            session.QueuePostDecodeSave("warehouse.book.checkpoint");
            SaveStatus before = CaptureStatus(session);
            string practice = Practice(runtime.GetPartyState(), member);
            RuntimeCommandResult failed = SuppressRetiredGraph(() => runtime.CommandWarehouseUseItemTyped(book, member, new PartyItemUseService.PartyItemUseOptions(true)));
            _test.Eq(failed.Code, RuntimeCommandCode.PersistenceFailure, "Learn succeeds before stage rejects retired party.");
            _test.True(ReferenceEquals(runtime.GetPartyState(), session.GetPartyState()), "Book rollback restores canonical party.");
            _test.False(runtime.GetPartyState().GetMemberState(member).progression.GetSkillProgress(skill.Key)?.is_learned ?? false, "Failed use restores unlearned skill.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem(book), 1, "Failed use restores book.");
            _test.Eq(Practice(runtime.GetPartyState(), member), practice, "Failed use restores practice state.");
            _test.Eq(CaptureStatus(session), before, "Failed use restores dirty checkpoint.");
            session.fail_payload_write = true;
            RuntimeCommandResult success = runtime.CommandWarehouseUseItemTyped(book, member, new PartyItemUseService.PartyItemUseOptions(true));
            _test.True(success.Ok, $"Use stages without payload write: {success.Message}");
            _test.True(runtime.GetPartyState().GetMemberState(member).progression.GetSkillProgress(skill.Key)?.is_learned ?? false, "Retry learns skill.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem(book), 0, "Retry consumes one book.");
            _test.True(session.HasPendingSave(), "Use remains pending until flush.");
            session.fail_payload_write = false;
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.book.flush"), Error.Ok, "Flush learned skill.");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "Reload learned skill.");
            runtime.SetPartyState(session.GetPartyState());
            _test.True(runtime.GetPartyState().GetMemberState(member).progression.GetSkillProgress(skill.Key)?.is_learned ?? false, "Learned skill survives reload.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem(book), 0, "Consumed book stays consumed.");
        }
        finally { runner.Dispose(true); }
    }

    private void TestPracticeScrollUse()
    {
        var runner = new GameTextCommandRunner();
        runner.initialize();
        try
        {
            _test.True(runner.ExecuteLine("game new test").ok, "Create a practice scroll fixture.");
            GameSession session = runner.GetSession().GetGameSessionTyped();
            GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
            StringName memberId = "player_sword_01";
            StringName scrollId = "practice_scroll_gentle_slope";
            StringName affixId = "af_gentle_slope";
            _test.True(runtime.CommandWarehouseAddItemTyped(scrollId, 1).Ok, "Stock the production secret scroll.");
            _test.True(runner.ExecuteLine("party open").ok && runner.ExecuteLine("party warehouse").ok, "Open the shared warehouse.");
            var entry = ((IGameRuntimeWarehousePort)runtime).CaptureWarehouseWindowSnapshot().Entries
                .FirstOrDefault(candidate => candidate.ItemId == scrollId);
            _test.True(entry?.IsPracticeAffixScroll == true && entry.GrantedPracticeAffixId == affixId,
                "The warehouse window receives a usable typed scroll entry.");

            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.scroll.baseline"), Error.Ok, "Persist the scroll baseline.");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "Retire the runtime party through the normal reload path.");
            RuntimeCommandResult failed = SuppressRetiredGraph(() => runtime.CommandWarehouseUseItemTyped(scrollId, memberId, null));
            _test.Eq(failed.Code, RuntimeCommandCode.PersistenceFailure, "Stage failure rolls back scroll use.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem(scrollId), 1, "The rolled-back scroll remains in inventory.");
            _test.False(runtime.GetPartyState().GetMemberState(memberId).progression.PracticeState.ComprehendedAffixIds.Contains(affixId),
                "The rolled-back character has not learned the affix.");

            RuntimeCommandResult success = runtime.CommandWarehouseUseItemTyped(scrollId, memberId, null);
            _test.True(success.Ok && success.Message.Contains("领悟词条"), "The normal warehouse command reports comprehension.");
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.scroll.flush"), Error.Ok, "Persist the learned affix.");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "Strictly reload the learned affix.");
            runtime.SetPartyState(session.GetPartyState());
            _test.True(runtime.GetPartyState().GetMemberState(memberId).progression.PracticeState.ComprehendedAffixIds.Contains(affixId),
                "Comprehension survives reload.");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem(scrollId), 0, "The consumed scroll stays consumed.");
        }
        finally { runner.Dispose(true); }
    }

    private static string Practice(PartyState party, StringName member)
    {
        using var value = party.GetMemberState(member).progression.PracticeState.ToDictionary();
        return Json.Stringify(value);
    }
    private RuntimeCommandResult SuppressRetiredGraph(Func<RuntimeCommandResult> command)
    {
        var sink = new RecordingSink(); bool console = GameLog.IsConsoleOutputEnabled;
        try { GameLog.AddSink(sink); GameLog.IsConsoleOutputEnabled = false; return command(); }
        finally
        {
            GameLog.IsConsoleOutputEnabled = console; GameLog.RemoveSink(sink);
            _test.True(sink.Has("session.party.retired_graph"), "Failure is the real retired graph check.");
            _test.False(sink.HasUnexpectedErrors(), "No other errors hidden.");
        }
    }
    private readonly record struct SaveStatus(bool Pending, bool Locked, int Error, string Reason, bool PostDecode, string Scopes, string Reasons);
    private static SaveStatus CaptureStatus(GameSession session)
    {
        using var lease = session.GetSaveStatusLease(); GDictionary status = lease.Value;
        return new(status["has_pending_save"].AsBool(), status["battle_save_locked"].AsBool(), status["last_error"].AsInt32(),
            status["last_error_reason"].AsString(), status["post_decode_save_pending"].AsBool(), Join(status["dirty_scopes"]), Join(status["post_decode_save_reasons"]));
    }
    private static string Join(Variant array)
    {
        var values = new List<string>(); foreach (Variant entry in array.AsGodotArray()) values.Add(entry.AsString());
        return string.Join("\u001f", values);
    }
    private sealed class RecordingSink : IGameLogSink
    {
        private readonly List<GameLogRecord> _records = new();
        public void Write(GameLogRecord record) => _records.Add(record);
        public bool Has(string id) => _records.Exists(record => record.EventId == id);
        public bool HasUnexpectedErrors() => _records.Exists(record => record.Level >= GameLogLevel.Error && record.EventId != "session.party.retired_graph");
    }
}
