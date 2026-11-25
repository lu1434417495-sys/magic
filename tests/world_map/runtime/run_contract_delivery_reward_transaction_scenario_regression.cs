using System;
using System.Linq;
using Godot;

public partial class run_contract_delivery_reward_transaction_scenario_regression : LifecycleTestSceneTree
{
    private const string QuestId = "side_dispatch_delivery";
    private static readonly StringName ItemId = "sealed_dispatch";
    private static readonly StringName MemberId = "player_sword_01";
    private static readonly StringName Perception = "perception";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var commands = new GameTextCommandRunner();
        var proxy = new WorldMapRuntimeProxy();
        try
        {
            commands.initialize();
            RunOk(commands, "game new test");
            GameRuntimeFacade runtime = commands.GetSession().GetRuntimeFacadeTyped();
            GameSession session = commands.GetSession().GetGameSessionTyped();
            var provider = runtime.GetActiveWorldRuntimeData().Settlements
                .OrderBy(settlement => (settlement.Origin - runtime.GetPlayerCoord()).LengthSquared())
                .Select(settlement => (Settlement: settlement, Service: runtime.GetSettlementOverviewWindowData(settlement.SettlementId)
                    ?.Services.FirstOrDefault(service => service.InteractionScriptId == "service_contract_board" && service.IsEnabled)))
                .First(choice => choice.Service != null);
            string saveId = session.GetActiveSaveId();

            // Seed arrival at the actual generated provider. Opening the settlement and every
            // later action still use the normal command, presentation data, and save paths.
            runtime.SetPlayerCoord(provider.Settlement.Origin);
            _test.Eq((Error)runtime.PersistPlayerCoord(), Error.Ok, "The active world persists the fixture arrival.");
            proxy.Setup(runtime);
            _test.Eq(session.GetPlayerCoord(), provider.Settlement.Origin, "The save owner records the actual provider location.");
            string faction = runtime.GetPlayerFactionId();
            proxy.GetFogSystem().RebuildVisibilityForFaction(faction,
                new[] { new VisionSourceData("contract_delivery_reader", runtime.GetPlayerCoord(), 4, faction) });
            _test.True(proxy.IsWorldCoordVisible(provider.Settlement.Origin, faction), "The arrived party observes the provider cell.");

            int startingGold = runtime.GetPartyState().GetGold();
            int startingProgress = PerceptionProgress(runtime);
            SettlementQuestBoardActionRequest primary = OpenBoard(proxy, provider.Settlement, provider.Service);
            AcceptAndDeliver(commands, proxy, runtime, primary);
            ClaimWithRetry(proxy, session, runtime, primary, startingGold);

            RunOk(commands, $"game load {saveId}");
            runtime = commands.GetSession().GetRuntimeFacadeTyped();
            session = commands.GetSession().GetGameSessionTyped();
            proxy.Setup(runtime);
            AssertClaimed(runtime, startingGold);
            ConfirmGrowthWithRetry(proxy, session, runtime, startingProgress);

            RunOk(commands, $"game load {saveId}");
            runtime = commands.GetSession().GetRuntimeFacadeTyped();
            _test.True(runtime.GetPartyState().HasCompletedQuest(QuestId), "The completed quest survives a fresh facade.");
            _test.Eq(runtime.GetPartyState().GetGold(), startingGold + 60, "Reload preserves exactly one gold grant.");
            _test.Eq(PerceptionProgress(runtime), startingProgress + 10, "Reload preserves exactly one growth grant.");
            _test.Eq(runtime.GetPendingRewardCount(), 0, "A resolved pending reward does not reappear after reload.");
        }
        catch (Exception exception)
        {
            _test.Fail($"Contract delivery reward scenario: {exception}");
        }
        finally
        {
            proxy.Dispose();
            commands.Dispose(true);
            RequestTestExit(_test.Finish("Contract delivery reward transaction scenario regression"));
        }
    }

    private SettlementQuestBoardActionRequest OpenBoard(
        WorldMapRuntimeProxy proxy,
        WorldMapSettlementRecordData settlement,
        SettlementServiceEntryData service)
    {
        AssertOk(proxy.CommandOpenSettlement(settlement.Origin), "The provider settlement opens after arrival.");
        var action = new SettlementActionRequest(settlement.SettlementId, service.ActionId, service.ActionId,
            MemberId, 0, SettlementSubmissionSource.Settlement);
        AssertOk(proxy.CommandExecuteSettlementAction(action), "The generated provider opens its contract board.");
        QuestBoardWindowData board = proxy.GetQuestBoardWindowDataTyped();
        QuestBoardEntryData offer = board.Entries.Single(entry => entry.QuestId == QuestId);
        _test.True(offer.IsEnabled && offer.RewardSummary.Contains("感知成长 +10", StringComparison.Ordinal),
            $"The board publishes the authored attribute-growth reward: {offer.RewardSummary}");
        _test.True(offer.RewardSummary.Contains("60 金", StringComparison.Ordinal), "The same offer publishes its gold grant.");
        return new SettlementQuestBoardActionRequest(
            action with { Source = SettlementSubmissionSource.ContractBoard },
            QuestBoardKind.ContractBoard, QuestBoardActionKind.PrimaryAction, QuestId);
    }

    private void AcceptAndDeliver(
        GameTextCommandRunner commands,
        WorldMapRuntimeProxy proxy,
        GameRuntimeFacade runtime,
        SettlementQuestBoardActionRequest primary)
    {
        AssertOk(proxy.CommandExecuteQuestBoardAction(primary), "The unblocked quest accepts through the board.");
        RuntimeCommandResult missing = proxy.CommandExecuteQuestBoardAction(primary);
        _test.False(missing.Ok, "Submitting with no dispatch must fail.");
        _test.True(runtime.GetPartyState().HasActiveQuest(QuestId), "Missing dispatch leaves the active quest available for retry.");
        _test.False(runtime.GetPartyState().HasClaimableQuest(QuestId), "Missing dispatch cannot yield a claimable quest.");

        RunOk(commands, $"warehouse add {ItemId} 1");
        AssertOk(proxy.CommandExecuteQuestBoardAction(primary), "Submitting the acquired dispatch completes the objective.");
        _test.Eq(runtime.GetPartyWarehouseService().CountItem(ItemId), 0, "The board consumes the real inventory item once.");
        _test.True(runtime.GetPartyState().HasClaimableQuest(QuestId), "A successful submission unlocks claim.");
    }

    private void ClaimWithRetry(WorldMapRuntimeProxy proxy, GameSession session, GameRuntimeFacade runtime,
        SettlementQuestBoardActionRequest primary, int startingGold)
    {
        session.fail_payload_write = true;
        try
        {
            _test.False(proxy.CommandExecuteQuestBoardAction(primary).Ok, "The claim surfaces the injected save failure.");
        }
        finally
        {
            session.fail_payload_write = false;
        }
        _test.True(runtime.GetPartyState().HasClaimableQuest(QuestId), "A failed claim leaves the quest available.");
        _test.Eq(runtime.GetPartyState().GetGold(), startingGold, "A failed claim rolls back its gold grant.");
        _test.Eq(runtime.GetPendingRewardCount(), 0, "A failed claim rolls back its queued growth grant.");

        AssertOk(proxy.CommandExecuteQuestBoardAction(primary), "Retrying a failed claim commits both grants.");
        AssertClaimed(runtime, startingGold);
    }

    private void AssertClaimed(GameRuntimeFacade runtime, int startingGold)
    {
        _test.True(runtime.GetPartyState().HasCompletedQuest(QuestId), "The journal marks the single committed claim.");
        _test.Eq(runtime.GetPartyState().GetGold(), startingGold + 60, "The claimed gold is durable.");
        _test.Eq(runtime.GetPendingRewardCount(), 1, "The claim queues one character reward for confirmation.");
    }

    private void ConfirmGrowthWithRetry(WorldMapRuntimeProxy proxy, GameSession session, GameRuntimeFacade runtime,
        int startingProgress)
    {
        if (runtime.GetActiveModalKind() != RuntimeModalKind.Reward)
            runtime.PresentPendingRewardIfReady();
        var reward = proxy.GetActiveReward();
        _test.Eq(reward?.member_id ?? new StringName(""), MemberId, "Reload restores the authored reward recipient.");
        _test.Eq(PerceptionProgress(runtime), startingProgress, "Queued growth awaits confirmation.");
        _test.False(proxy.CommandCloseActiveModal().Ok, "The pending reward cannot be dismissed through the close command.");

        session.fail_payload_write = true;
        try
        {
            RuntimeCommandResult failed = proxy.ConfirmActiveReward();
            _test.Eq(failed.Code, RuntimeCommandCode.PersistenceFailure, "Confirming growth exposes a persistence failure.");
        }
        finally
        {
            session.fail_payload_write = false;
        }
        _test.Eq(PerceptionProgress(runtime), startingProgress, "A failed save rolls back member growth.");
        _test.Eq(proxy.GetActiveReward()?.reward_id, reward?.reward_id, "A failed save restores the original pending reward.");

        AssertOk(proxy.ConfirmActiveReward(), "Confirming the restored reward commits growth once.");
        _test.Eq(PerceptionProgress(runtime), startingProgress + 10, "The target gains precisely the authored growth amount.");
        _test.Eq(runtime.GetPendingRewardCount(), 0, "Confirmation empties the pending queue.");
        _test.False(proxy.ConfirmActiveReward().Ok, "A repeated confirmation cannot grant growth again.");
    }

    private static int PerceptionProgress(GameRuntimeFacade runtime)
    {
        runtime.GetPartyState().GetMemberState(MemberId).progression.TryGetAttributeGrowthProgressAmount(Perception, out int amount);
        return amount;
    }

    private void RunOk(GameTextCommandRunner commands, string command)
    {
        using GameTextCommandResult result = commands.ExecuteLine(command);
        _test.True(result.ok, $"{command}: {result.message}");
    }

    private void AssertOk(RuntimeCommandResult result, string message) => _test.True(result.Ok, $"{message} {result.Message}");
}
