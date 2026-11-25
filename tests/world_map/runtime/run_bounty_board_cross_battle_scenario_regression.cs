using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_bounty_board_cross_battle_scenario_regression : LifecycleTestSceneTree
{
    private const string QuestId = "bounty_mist_harrier";
    private const string ObjectiveId = "defeat_harriers";
    private const string EnemyId = "mist_harrier";
    private const string ProviderId = "service_bounty_registry";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var commands = new GameTextCommandRunner();
        var proxy = new WorldMapRuntimeProxy();
        try
        {
            commands.initialize();
            RunOk(commands, "game new small");
            HeadlessGameTestSession headless = commands.GetSession();
            GameRuntimeFacade runtime = headless.GetRuntimeFacadeTyped();
            GameSession session = headless.GetGameSessionTyped();
            string saveId = session.GetActiveSaveId();
            proxy.Setup(runtime);

            var provider = runtime.GetActiveWorldRuntimeData().Settlements
                .OrderBy(settlement => (settlement.Origin - runtime.GetPlayerCoord()).LengthSquared())
                .Select(settlement => (Settlement: settlement, Service: runtime.GetSettlementOverviewWindowData(settlement.SettlementId)
                    ?.Services.FirstOrDefault(service => service.InteractionScriptId == ProviderId && service.IsEnabled)))
                .First(candidate => candidate.Service != null);

            SettlementQuestBoardActionRequest primary = OpenBoard(proxy, runtime, provider.Settlement, provider.Service);
            CheckAbandonAndReaccept(proxy, runtime, session, primary);
            AssertOk(proxy.CommandCloseActiveModal(), "Leave the restored bounty board.");
            _test.Eq(runtime.GetActiveModalKind(), RuntimeModalKind.Settlement, "The board returns to settlement services.");
            AssertOk(proxy.CommandCloseActiveModal(), "Leave the provider settlement before the hunt.");

            var encountered = new HashSet<StringName>();
            FinishEncounter(commands, runtime, "wolf_wilds", encountered, expectedBountyTargets: false);
            _test.Eq(Progress(runtime), 0, "Defeating the wolves leaves the harrier bounty at zero.");

            int firstCount = FinishEncounter(commands, runtime, "mist_hollow", encountered, expectedBountyTargets: true);
            _test.True(firstCount is > 0 and < 3, "One authored mist-hollow roster only partly fulfils the objective.");
            _test.Eq(Progress(runtime), firstCount, "The first real mist-hollow victory updates the active objective.");
            RunOk(commands, $"game load {saveId}");
            runtime = headless.GetRuntimeFacadeTyped();
            proxy.Setup(runtime);
            _test.Eq(Progress(runtime), firstCount, "Partial victory progress survives reloading the slot.");

            int remaining = 3 - firstCount;
            while (remaining > 0)
            {
                remaining -= FinishEncounter(commands, runtime, "mist_hollow", encountered, expectedBountyTargets: true);
            }
            _test.True(runtime.GetPartyState().HasClaimableQuest(QuestId), "Distinct wins complete the cumulative bounty.");
            _test.Eq(Progress(runtime), 3, "Progress caps at the authored goal across battle results.");

            primary = OpenBoard(proxy, runtime, provider.Settlement, provider.Service);
            _test.Eq(Entry(proxy).StateId, "claimable", "The provider now offers the bounty reward.");
            _test.False(proxy.CommandExecuteQuestBoardAction(primary with { ActionKind = QuestBoardActionKind.Abandon }).Ok,
                "The finished bounty cannot be discarded while awaiting claim.");
            int gold = runtime.GetPartyState().GetGold();
            AssertOk(proxy.CommandExecuteQuestBoardAction(primary), "Claim the bounty through the real provider.");
            _test.Eq(runtime.GetPartyState().GetGold(), gold + 250, "Claim grants the authored gold once.");
            _test.False(runtime.CommandClaimQuestTyped(QuestId).Ok, "A repeat claim cannot grant any more gold.");
            _test.Eq(Entry(proxy).StateId, "repeatable", "The same entry changes from claim to repeat acceptance.");
            AssertOk(proxy.CommandExecuteQuestBoardAction(primary), "Take the repeatable bounty through the same provider.");
            _test.Eq(Progress(runtime), 0, "A repeat bounty starts fresh after the prior claim.");

            RunOk(commands, $"game load {saveId}");
            runtime = headless.GetRuntimeFacadeTyped();
            _test.Eq(runtime.GetPartyState().GetGold(), gold + 250, "Only the committed first reward survives reload.");
            _test.True(runtime.GetPartyState().HasActiveQuest(QuestId), "The repeat stays active in the reloaded journal.");
            _test.Eq(Progress(runtime), 0, "The new attempt reloads without progress from the prior attempt.");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected bounty board journey failure: {exception}");
        }
        finally
        {
            proxy.Dispose();
            commands.Dispose(true);
            RequestTestExit(_test.Finish("Bounty board cross-battle scenario regression"));
        }
    }

    private SettlementQuestBoardActionRequest OpenBoard(
        WorldMapRuntimeProxy proxy,
        GameRuntimeFacade runtime,
        WorldMapSettlementRecordData settlement,
        SettlementServiceEntryData service)
    {
        // Seed arrival, then exercise the normal typed settlement admission and service commands.
        runtime.SetPlayerCoord(settlement.Origin);
        _test.Eq((Error)runtime.PersistPlayerCoord(), Error.Ok, "Persist the fixture arrival at the provider.");
        string faction = runtime.GetPlayerFactionId();
        proxy.GetFogSystem().RebuildVisibilityForFaction(faction,
            new[] { new VisionSourceData("bounty_board_reader", settlement.Origin, 4, faction) });
        AssertOk(proxy.CommandOpenSettlement(settlement.Origin), "Open the actual settlement.");
        var action = new SettlementActionRequest(settlement.SettlementId, service.ActionId, service.ActionId,
            "player_sword_01", 0, SettlementSubmissionSource.Settlement);
        AssertOk(proxy.CommandExecuteSettlementAction(action), "Open the authored bounty service.");
        QuestBoardWindowData board = proxy.GetQuestBoardWindowDataTyped();
        _test.Eq(board.BoardKind, QuestBoardKind.BountyBoard, "The provider opens the bounty board.");
        _test.Eq(board.SettlementId, settlement.SettlementId.ToString(), "The board is bound to this settlement.");
        _test.Eq(board.ProviderInteractionId, ProviderId, "The board is bound to its authored provider.");
        QuestDefinition quest = GameSessionTestFactory.GetProcessSnapshot().Quests[QuestId];
        _test.True(quest.ListingSettlementIds.Contains(new StringName(board.SettlementTemplateId)),
            "The generated provider uses an eligible settlement template.");
        return new SettlementQuestBoardActionRequest(action with { Source = SettlementSubmissionSource.BountyBoard },
            QuestBoardKind.BountyBoard, QuestBoardActionKind.PrimaryAction, QuestId);
    }

    private void CheckAbandonAndReaccept(WorldMapRuntimeProxy proxy, GameRuntimeFacade runtime, GameSession session,
        SettlementQuestBoardActionRequest primary)
    {
        string originalMeta = proxy.GetQuestBoardWindowDataTyped().Meta;
        _test.Eq(Entry(proxy).StateId, "available", "A new journal sees the offer as available.");
        AssertOk(proxy.CommandExecuteQuestBoardAction(primary), "Accept the selected bounty.");
        _test.True(Entry(proxy).CanAbandon && !Entry(proxy).IsEnabled,
            "An active bounty can be abandoned and its completion action is unavailable.");
        var abandon = primary with { ActionKind = QuestBoardActionKind.Abandon };
        session.fail_payload_write = true;
        try
        {
            _test.False(proxy.CommandExecuteQuestBoardAction(abandon).Ok, "A failed save rejects abandonment.");
            _test.True(runtime.GetPartyState().HasActiveQuest(QuestId), "The rejected command restores the active journal entry.");
            _test.Eq(Entry(proxy).StateId, "active", "The board keeps the active offer after rollback.");
        }
        finally
        {
            session.fail_payload_write = false;
        }

        AssertOk(proxy.CommandExecuteQuestBoardAction(abandon), "A successful retry abandons the selected bounty.");
        _test.False(runtime.GetPartyState().HasActiveQuest(QuestId), "Abandonment clears the active journal entry.");
        QuestBoardWindowData refreshed = proxy.GetQuestBoardWindowDataTyped();
        _test.Eq(refreshed.Meta, originalMeta, "Refreshing after abandonment preserves provider identity and labels.");
        _test.True(refreshed.FeedbackText.Contains("已放弃", StringComparison.Ordinal), "Refresh exposes abandonment feedback.");
        _test.Eq(Entry(proxy).StateId, "available", "The same board immediately offers reacceptance.");
        AssertOk(proxy.CommandExecuteQuestBoardAction(primary), "Reaccept from the refreshed board.");
        _test.Eq(Progress(runtime), 0, "The reaccepted bounty starts without progress.");
    }

    private int FinishEncounter(GameTextCommandRunner commands, GameRuntimeFacade runtime, StringName profile,
        HashSet<StringName> encountered, bool expectedBountyTargets)
    {
        EncounterAnchorData anchor = runtime.GetActiveWorldRuntimeData().EncounterAnchors
            .FirstOrDefault(candidate => candidate.encounter_kind == "single" && candidate.encounter_profile_id == profile
                && !candidate.is_cleared && !encountered.Contains(candidate.entity_id))
            ?? throw new InvalidOperationException($"No unused wild encounter uses the authored {profile} roster.");
        encountered.Add(anchor.entity_id);
        runtime.SetPlayerCoord(anchor.world_coord);
        RunOk(commands, "battle start single");
        _test.Eq(runtime.GetActiveBattleEncounterId(), anchor.entity_id, "The battle starts at the selected wild encounter.");
        RunOk(commands, "battle confirm");
        BattleState state = runtime.GetBattleState();
        int count = state.GetEnemyUnitIdsTyped().Count(id => state.GetUnit(id).enemy_template_id == EnemyId);
        if ((count > 0) != expectedBountyTargets)
            throw new InvalidOperationException($"Unexpected targets in {anchor.entity_id} ({profile}): {count}");
        RunOk(commands, "battle finish player");
        RunOk(commands, "loot confirm take=");
        for (int followups = runtime.GetPendingRewardCount() + 1; followups > 0; followups--)
        {
            if (runtime.GetActiveModalKind() == RuntimeModalKind.Reward)
                AssertOk(runtime.CommandConfirmActiveRewardTyped(), "Acknowledge the battle's pending character reward.");
            else if (runtime.GetActiveModalKind() == RuntimeModalKind.Promotion)
                AssertOk(runtime.CommandCloseActiveModalTyped(), "Defer the battle's optional promotion before returning to town.");
            else
                break;
        }
        _test.Eq(runtime.GetActiveModalKind(), RuntimeModalKind.None,
            "Finishing the battle aftermath returns control to the world map.");
        return count;
    }

    private static QuestBoardEntryData Entry(WorldMapRuntimeProxy proxy) => proxy.GetQuestBoardWindowDataTyped().Entries
        .Single(entry => entry.QuestId == QuestId);

    private static int Progress(GameRuntimeFacade runtime)
    {
        PartyState party = runtime.GetPartyState();
        return (party.GetActiveQuestState(QuestId) ?? party.GetClaimableQuestState(QuestId))
            ?.GetObjectiveProgress(ObjectiveId) ?? -1;
    }

    private static void RunOk(GameTextCommandRunner commands, string command)
    {
        using GameTextCommandResult result = commands.ExecuteLine(command);
        if (!result.ok)
            throw new InvalidOperationException($"{command}: {result.message}");
    }

    private static void AssertOk(RuntimeCommandResult result, string context)
    {
        if (!result.Ok)
            throw new InvalidOperationException($"{context} {result.Message}");
    }
}
