using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

// Opt-in diagnostic, not a regression or a GPU timer. Each lane loads the same save bytes.
public partial class run_world_ui_refresh_benchmark : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private E2eWait _wait;
    private int _warmup, _samples;
    private Dictionary<string, byte[]> _baselineFiles;
    private string _baselineSaveId, _baselineHash;
    private bool _profileSave;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private static int Count(string name, int fallback)
    {
        return int.TryParse(System.Environment.GetEnvironmentVariable(name), out int value) && value >= 0
            ? value : fallback;
    }

    private async void Run()
    {
        _wait = new E2eWait(this);
        _warmup = Count("MAGIC_WORLD_UI_BENCH_WARMUP", 5);
        _samples = Count("MAGIC_WORLD_UI_BENCH_SAMPLES", 20);
        _profileSave = System.Environment.GetEnvironmentVariable("MAGIC_WORLD_UI_BENCH_PROFILE_SAVE") == "1";
        try
        {
            new DisplaySettingsService().ApplySettings(new(new Vector2I(1600, 900), false), Root);
            var coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            await coordinator.CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string[] lanes = System.Environment.GetEnvironmentVariable("MAGIC_WORLD_UI_BENCH_REVERSE") == "1"
                ? new[] { "proxy_without_render_target", "scene_proxy" }
                : new[] { "scene_proxy", "proxy_without_render_target" };
            foreach (string scenario in new[] { "movement", "party", "warehouse", "quest_claim" })
                foreach (string lane in lanes)
                    await RunLane(coordinator, scenario, lane);
            ConsoleProcessOutput.WriteStandard("WORLD_UI_BENCH " + JsonSerializer.Serialize(new { type = "pass" }));
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally { RequestTestExit(_test.Finish("World UI refresh benchmark")); }
    }

    private async Task RunLane(ApplicationLifetimeCoordinator coordinator, string scenario, string lane)
    {
        const string owner = "world-ui-refresh-benchmark";
        string directory = null;
        GameSession session = null;
        WorldMapSystem world = null;
        WorldMapRuntimeProxy detached = null;
        try
        {
            var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(owner, out directory);
            if (_baselineFiles != null)
                foreach (var file in _baselineFiles)
                    File.WriteAllBytes(Path.Combine(directory, file.Key), file.Value);
            session = GameSessionTestFactory.CreateForCoordinatorAttachment(options);
            Root.AddChild(session);
            if (_baselineFiles == null)
            {
                if ((Error)session.StartNewGame("test") != Error.Ok)
                    throw new InvalidOperationException("Could not create isolated test world.");
                _baselineSaveId = session.GetActiveSaveId();
                _baselineFiles = Directory.GetFiles(directory, "*.dat")
                    .ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes);
                _baselineHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(session.GetActiveSavePath())));
            }
            if ((Error)session.LoadSave(_baselineSaveId) != Error.Ok)
                throw new InvalidOperationException("Could not load identical baseline save in isolated lane.");
            world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(world);
            world.SetProcess(false);
            await _wait.UntilAsync(() => world._runtime != null, 180, "world runtime ready");
            var runtime = world._runtime;
            var party = runtime.GetPartyState();
            var first = party.GetMemberStates().First(m => !m.is_dead);
            var second = first.DuplicateState();
            second.member_id = "benchmark_second_member";
            second.display_name = "Benchmark member";
            second.equipment_state = new EquipmentState();
            party.SetMemberState(second);
            party.reserve_member_ids.Add(second.member_id);
            detached = new WorldMapRuntimeProxy();
            detached.Setup(runtime);
            var proxy = lane == "scene_proxy" ? world._runtime_proxy : detached;
            runtime.RefreshPromotionNotifications(invalidate: true);
            for (int prompt = 0; runtime.GetActiveModalId() == "promotion" && prompt < 8; prompt++)
                Require(proxy.CancelPromotionChoice(), "defer initial promotion outside measurement");
            if (runtime.IsModalWindowOpen())
                throw new InvalidOperationException($"Unexpected initial modal {runtime.GetActiveModalId()}.");
            var size = runtime.GetGridSystem().GetWorldSizeCells();
            ConsoleProcessOutput.WriteStandard("WORLD_UI_BENCH " + JsonSerializer.Serialize(new {
                type = "metadata", scenario, lane, map_width = size.X, map_height = size.Y,
                party_members = party.GetMemberStates().Count,
                inventory_entries = party.warehouse_state.GetNonEmptyStacksTyped().Count
                    + party.warehouse_state.GetNonEmptyEquipmentInstancesTyped().Count,
                display_server = DisplayServer.GetName(), native = DisplayServer.GetName() != "headless",
                viewport_width = Root.Size.X, viewport_height = Root.Size.Y,
                warmup = _warmup, samples = _samples,
                save_stage_profile = _profileSave,
                baseline_save_sha256 = _baselineHash,
                semantics = "render_repeat is a warmed redundant synchronous refresh probe; frame_wait_us is not GPU timing; quest uses direct claim and optional explicit render"
            }));

            Vector2I origin = runtime.GetPlayerCoord();
            Vector2I direction = Vector2I.Zero;
            if (scenario == "movement")
            {
                bool PlainCell(Vector2I coord) => runtime.GetGridSystem().IsCellWalkable(coord)
                    && runtime._world_map_data_context.GetSettlementAt(coord).IsEmpty
                    && runtime._world_map_data_context.GetEncounterAnchorAt(coord) == null
                    && runtime._world_map_data_context.GetWorldEventAt(coord) == null;
                bool found = false;
                for (int radius = 0; radius < 20 && !found; radius++)
                    for (int y = -radius; y <= radius && !found; y++)
                        for (int x = -radius; x <= radius && !found; x++)
                        {
                            Vector2I candidateOrigin = origin + new Vector2I(x, y);
                            if (!PlainCell(candidateOrigin) || !PlainCell(candidateOrigin + Vector2I.Right)) continue;
                            origin = candidateOrigin;
                            runtime.SetPlayerCoord(origin);
                            runtime.SetSelectedCoord(origin);
                            found = true;
                        }
                if (!found) throw new InvalidOperationException("No ordinary two-cell movement fixture found.");
                foreach (var candidate in new[] { Vector2I.Right, Vector2I.Left, Vector2I.Up, Vector2I.Down })
                {
                    if (!PlainCell(origin + candidate)) continue;
                    var probe = proxy.CommandWorldMove(candidate, 1);
                    if (probe.Ok && runtime.GetPlayerCoord() == origin + candidate
                        && !runtime.IsModalWindowOpen() && !runtime.IsBattleActive())
                    {
                        var reverse = proxy.CommandWorldMove(-candidate, 1);
                        if (reverse.Ok && runtime.GetPlayerCoord() == origin
                            && !runtime.IsModalWindowOpen() && !runtime.IsBattleActive())
                        { direction = candidate; break; }
                    }
                    throw new InvalidOperationException($"Movement probe failed: origin={origin}, actual={runtime.GetPlayerCoord()}, modal={runtime.GetActiveModalId()}, battle={runtime.IsBattleActive()}, status={runtime.GetStatusText()}.");
                }
                if (direction == Vector2I.Zero) throw new InvalidOperationException("No safe adjacent cell found.");
            }
            else if (scenario == "warehouse")
            {
                Require(proxy.CommandOpenParty(), "open party setup");
                Require(proxy.CommandOpenPartyWarehouse(), "open warehouse setup");
            }
            RuntimeTransaction questTransaction = null;
            RuntimeTransactionRollbackState questCheckpoint = null;
            StringName questId = "tutorial_first_blood";
            int questGoldReward = 0, questPendingRewardCount = 0;
            if (scenario == "quest_claim")
            {
                QuestDefinition quest = session.GetContentCatalogTyped().GetQuestDefTyped(questId);
                if (quest.Rewards.Any(reward => reward.RewardKind == QuestRewardKind.Item))
                    throw new InvalidOperationException("Quest benchmark must exercise a non-item reward fixture.");
                questGoldReward = quest.Rewards.Where(reward => reward.RewardKind == QuestRewardKind.Gold)
                    .Sum(reward => reward.GoldAmount);
                questPendingRewardCount = quest.Rewards.Count(reward => reward.RewardKind == QuestRewardKind.PendingCharacterReward);
                if (questGoldReward != 50 || questPendingRewardCount == 0)
                    throw new InvalidOperationException("Quest benchmark fixture must grant 50 gold and a pending character reward.");
                var claimable = new QuestState { quest_id = questId };
                claimable.MarkAccepted(runtime.GetWorldStep());
                foreach (var objective in quest.Objectives)
                    claimable.RecordObjectiveProgress(objective.ObjectiveId, objective.TargetValue, objective.TargetValue);
                claimable.MarkCompleted(runtime.GetWorldStep());
                if (!party.SetClaimableQuestState(claimable))
                    throw new InvalidOperationException("Could not seed controlled claimable quest.");
                var settlement = runtime.GetActiveWorldRuntimeData().Settlements.First(s =>
                    s.BuildSaveSnapshotPlain().TryGetValue("template_id", out object id) && (string)id == "template_village");
                runtime.ClearSettlementEntryContext();
                runtime.SetPlayerCoord(settlement.Origin);
                runtime.SetSelectedCoord(settlement.Origin);
                runtime.SetActiveSettlementId(settlement.SettlementId);
                runtime.SetRuntimeActiveModalKind(RuntimeModalKind.None);
                Require(proxy.CommandOpenQuestJournal(), "quest journal setup");
                questTransaction = new RuntimeTransaction().MarkPartyChanged().MarkWorldChanged().MarkPlayerCoordChanged();
                questCheckpoint = RuntimeTransactionRollbackState.Capture(runtime, questTransaction);
            }
            await _wait.FramesAsync(2);

            for (int i = 0; i < _warmup + _samples; i++)
            {
                bool warm = i < _warmup;
                int index = warm ? i : i - _warmup;
                session.GetLogService().ClearEntries();
                if (scenario == "quest_claim")
                {
                    questTransaction.Rollback(runtime, questCheckpoint);
                    runtime.SetRuntimeActiveModalKind(RuntimeModalKind.QuestJournal);
                    world.RenderFromRuntime(true);
                    await _wait.FramesAsync(2);
                }
                if (scenario == "party")
                {
                    RuntimeCommandResult open = null;
                    await Measure(scenario, lane, "open_party", warm, index, () => open = proxy.CommandOpenParty());
                    Require(open, "open party");
                }
                if (scenario == "warehouse")
                    Require(runtime.CommandWarehouseAddItemTyped("healing_herb", 1), "replenish outside measurement");
                int inventoryBefore = runtime.GetPartyWarehouseService().CountItem("healing_herb");
                await _wait.FramesAsync(2);
                Vector2I before = runtime.GetPlayerCoord();
                StringName member = i % 2 == 0 ? second.member_id : first.member_id;
                RuntimeCommandResult result = null;
                int goldBefore = 0, pendingBefore = 0, questPendingBefore = 0;
                string warehouseBefore = null;
                if (scenario == "quest_claim")
                {
                    var claimParty = runtime.GetPartyState();
                    goldBefore = claimParty.GetGold();
                    pendingBefore = claimParty.pending_character_rewards.Count;
                    questPendingBefore = claimParty.pending_character_rewards.Count(reward => reward.source_id == questId);
                    warehouseBefore = WarehouseSnapshot(claimParty.warehouse_state);
                }
                await Measure(scenario, lane, "command", warm, index, () => {
                    result = scenario == "movement" ? proxy.CommandWorldMove(i % 2 == 0 ? direction : -direction, 1)
                        : scenario == "party" ? proxy.CommandSelectPartyMember(member)
                        : scenario == "warehouse" ? proxy.CommandWarehouseDiscardOne("healing_herb")
                        : runtime.CommandClaimQuestTyped(questId);
                    if (scenario == "quest_claim" && lane == "scene_proxy") world.RenderFromRuntime(true);
                    return result;
                });
                Require(result, scenario);
                if (scenario == "movement" && (runtime.GetPlayerCoord() != before + (i % 2 == 0 ? direction : -direction)
                    || runtime.IsModalWindowOpen() || runtime.IsBattleActive()))
                    throw new InvalidOperationException("Movement did not remain an ordinary move.");
                if (scenario == "party" && proxy.GetPartySelectedMemberId() != member)
                    throw new InvalidOperationException("Party selection did not change.");
                if (scenario == "warehouse" && runtime.GetPartyWarehouseService().CountItem("healing_herb") != inventoryBefore - 1)
                    throw new InvalidOperationException("Warehouse command did not remove exactly one item.");
                if (scenario == "quest_claim")
                {
                    var claimedParty = runtime.GetPartyState();
                    if (!claimedParty.HasCompletedQuest(questId))
                        throw new InvalidOperationException("Quest claim did not complete its reward transaction.");
                    if (claimedParty.GetGold() != goldBefore + questGoldReward)
                        throw new InvalidOperationException("Quest claim did not grant exactly the defined gold reward.");
                    if (claimedParty.pending_character_rewards.Count != pendingBefore + questPendingRewardCount)
                        throw new InvalidOperationException("Quest claim did not enqueue exactly the defined pending rewards.");
                    if (claimedParty.pending_character_rewards.Count(reward => reward.source_id == questId)
                        != questPendingBefore + questPendingRewardCount)
                        throw new InvalidOperationException("New pending rewards did not belong to the claimed quest.");
                    if (WarehouseSnapshot(claimedParty.warehouse_state) != warehouseBefore)
                        throw new InvalidOperationException("Non-item quest claim mutated warehouse contents.");
                }
                if (lane == "scene_proxy")
                {
                    await Measure(scenario, lane, "render_repeat", warm, index, () => { world.RenderFromRuntime(true); return null; });
                    await Measure(scenario, lane, "dto_build", warm, index, () => {
                    if (scenario == "movement") proxy.GetWorldRuntimeViewModel(0);
                    else if (scenario == "party") proxy.GetPartyManagementViewDataTyped();
                    else if (scenario == "warehouse") proxy.GetWarehouseWindowDataTyped();
                    else proxy.GetQuestJournalWindowDataTyped();
                    return null;
                    });
                }
                if (scenario == "party") Require(proxy.CommandCloseActiveModal(), "close party outside measurement");
                await _wait.FramesAsync(2);
            }
        }
        finally
        {
            detached?.Dispose();
            if (world != null && GodotObject.IsInstanceValid(world)) { world.QueueFree(); await _wait.FramesAsync(2); }
            if (session != null && GodotObject.IsInstanceValid(session))
            {
                if (!session.IsClosed) session.ClearPersistedGame();
                await coordinator.CloseSessionAsync(session);
            }
            GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(owner, directory);
        }
    }

    private static void Require(RuntimeCommandResult result, string action)
    {
        if (result == null || !result.Ok) throw new InvalidOperationException($"{action}: {result?.Message}");
    }

    // Full content comparison is deliberately outside every measured command/render interval.
    private static string WarehouseSnapshot(WarehouseState warehouse) => JsonSerializer.Serialize(new {
        stacks = warehouse.stacks.Select(stack => stack == null ? null : new {
            item_id = stack.item_id.ToString(), stack.quantity
        }).ToArray(),
        equipment_instances = warehouse.equipment_instances.Select(instance => instance?.BuildSaveSnapshotPlain()).ToArray()
    });

    private async Task Measure(string scenario, string lane, string operation, bool warmup, int index,
        Func<RuntimeCommandResult> action)
    {
        // Run this diagnostic flag in a separate process; observer overhead changes command measurements.
        bool profile = _profileSave && scenario == "quest_claim" && operation == "command";
        List<RuntimeSaveTiming.Sample> saveSamples = profile ? new(32) : null;
        Action<RuntimeSaveTiming.Sample> previousObserver = RuntimeSaveTiming.Observer;
        if (profile) RuntimeSaveTiming.Observer = saveSamples.Add;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        RuntimeCommandResult result;
        long elapsed;
        try
        {
            result = action();
            elapsed = Stopwatch.GetTimestamp() - started;
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        }
        finally
        {
            if (profile) RuntimeSaveTiming.Observer = previousObserver;
        }
        long frameStarted = Stopwatch.GetTimestamp();
        await _wait.FramesAsync(2);
        long frameElapsed = Stopwatch.GetTimestamp() - frameStarted;
        if (saveSamples != null)
            foreach (RuntimeSaveTiming.Sample sample in saveSamples)
                ConsoleProcessOutput.WriteStandard("WORLD_UI_BENCH " + JsonSerializer.Serialize(new {
                    type = "save_stage", scenario, lane, warmup, index, stage = sample.Stage.ToString(),
                    elapsed_us = sample.ElapsedTicks * 1000000.0 / Stopwatch.Frequency,
                    managed_alloc_bytes = sample.AllocatedBytes
                }));
        ConsoleProcessOutput.WriteStandard("WORLD_UI_BENCH " + JsonSerializer.Serialize(new {
            type = "sample", scenario, lane, operation, warmup, index,
            elapsed_us = elapsed * 1000000.0 / Stopwatch.Frequency,
            managed_alloc_bytes = allocated, execution_count = 1,
            command_ok = result?.Ok, command_code = result?.Code.ToString(), command_message = result?.Message,
            frame_wait_us = frameElapsed * 1000000.0 / Stopwatch.Frequency
        }));
    }
}
