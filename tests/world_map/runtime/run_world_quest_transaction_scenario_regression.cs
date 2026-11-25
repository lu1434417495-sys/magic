using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Exercises a player-visible production journey instead of invoking one owner in isolation:
// arrive at the village, reject a gated offer, accept its predecessor, make durable progress,
// recover from a failed save, then claim and reload the reward.
public partial class run_world_quest_transaction_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName FirstBloodQuestId = "tutorial_first_blood";
    private static readonly StringName WolfAlphaQuestId = "tutorial_wolf_alpha";
    private static readonly StringName WolvesObjectiveId = "defeat_wolves";
    private static readonly StringName FarmQuestId = "folk_farmers_plea";
    private static readonly StringName FarmEncounterId = "quest_folk_farmers_plea_encounter";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameTextCommandRunner runner = new();
        WorldMapRuntimeProxy proxy = new();
        try
        {
            runner.initialize();
            using GameTextCommandResult created = runner.ExecuteLine("game new test");
            _test.True(created.ok, $"Production test world should be created: {created.message}");

            HeadlessGameTestSession headless = runner.GetSession();
            GameSession session = headless?.GetGameSessionTyped();
            GameRuntimeFacade runtime = headless?.GetRuntimeFacadeTyped();
            _test.True(session != null && runtime != null, "Scenario requires the production session and runtime facade.");
            if (session == null || runtime == null)
                return;

            proxy.Setup(runtime);
            WorldMapSettlementRecordData village = runtime
                .GetActiveWorldRuntimeData()
                .Settlements
                .FirstOrDefault(entry =>
                    new Rect2I(entry.Origin, entry.FootprintSize).HasPoint(runtime.GetPlayerCoord())
                );
            _test.True(village != null, "The production test world should include the tutorial village.");
            if (village == null)
                return;

            AssertOk(proxy.CommandOpenSettlement(village.Origin), "Opening the tutorial village should use the proxy/facade world flow.");
            _test.Eq(runtime.GetActiveModalKind(), RuntimeModalKind.Settlement, "Arriving at the village should open the settlement modal.");

            AssertPrerequisiteDenialDoesNotMutate(proxy, runtime);
            AssertFirstBloodAcceptsThroughWorldFlow(proxy, runtime);
            AssertProgressRollbackRestoresActiveQuest(proxy, runtime, session);
            AssertProgressClaimAndReload(proxy, runtime, session, runner);
            AssertFollowupEncounterCanBeInspectedThenRemoved(runner);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            proxy.Dispose();
            runner.Dispose(true);
            RequestTestExit(_test.Finish("World quest transaction scenario regression"));
        }
    }

    private void AssertPrerequisiteDenialDoesNotMutate(WorldMapRuntimeProxy proxy, GameRuntimeFacade runtime)
    {
        int goldBefore = runtime.GetPartyState().GetGold();
        RuntimeCommandResult denied = proxy.CommandAcceptQuest(WolfAlphaQuestId);
        _test.False(denied.Ok, "The wolf-alpha quest must be denied before its predecessor is completed.");
        _test.Eq(denied.Code, RuntimeCommandCode.InvalidState, "Prerequisite rejection should be an invalid-state result.");
        _test.False(runtime.GetPartyState().HasActiveQuest(WolfAlphaQuestId), "Denied offer must not create an active quest.");
        _test.Eq(runtime.GetPartyState().GetGold(), goldBefore, "Denied offer must not mutate unrelated party state.");
    }

    private void AssertFirstBloodAcceptsThroughWorldFlow(WorldMapRuntimeProxy proxy, GameRuntimeFacade runtime)
    {
        RuntimeCommandResult accepted = proxy.CommandAcceptQuest(FirstBloodQuestId);
        AssertOk(accepted, "The village-chief production quest should accept at its provider settlement.");
        _test.True(runtime.GetPartyState().HasActiveQuest(FirstBloodQuestId), "Accepted quest should be visible in PartyState.active_quests.");
        _test.False(runtime.GetPartyState().HasClaimableQuest(FirstBloodQuestId), "Accepted quest must not be claimable before progress.");
        _test.Eq(runtime.GetActiveModalKind(), RuntimeModalKind.Settlement, "Accepting through the provider should preserve the open settlement context for subsequent provider actions.");
    }

    private void AssertProgressRollbackRestoresActiveQuest(
        WorldMapRuntimeProxy proxy,
        GameRuntimeFacade runtime,
        GameSession session
    )
    {
        RuntimeCommandResult initialProgress = proxy.CommandProgressQuest(
            FirstBloodQuestId,
            WolvesObjectiveId,
            2,
            BuildWolfDefeatPayload(runtime)
        );
        AssertOk(initialProgress, "Two canonical wolf-defeat progress events should commit.");
        _test.Eq(GetWolfProgress(runtime), 2, "Committed progress should update the active quest state.");

        RuntimeCommandResult failedFinalProgress;
        session.fail_payload_write = true;
        try
        {
            failedFinalProgress = proxy.CommandProgressQuest(
                FirstBloodQuestId,
                WolvesObjectiveId,
                1,
                BuildWolfDefeatPayload(runtime)
            );
        }
        finally
        {
            session.fail_payload_write = false;
        }

        _test.False(failedFinalProgress.Ok, "A failed quest-progress save must reject the final objective event.");
        _test.Eq(failedFinalProgress.Code, RuntimeCommandCode.PersistenceFailure, "Save failure should report the typed persistence code.");
        _test.True(runtime.GetPartyState().HasActiveQuest(FirstBloodQuestId), "Rollback should restore the quest to active state.");
        _test.False(runtime.GetPartyState().HasClaimableQuest(FirstBloodQuestId), "Rollback must not leave a false claimable quest.");
        _test.Eq(GetWolfProgress(runtime), 2, "Rollback should restore the pre-transaction objective progress.");
    }

    private void AssertProgressClaimAndReload(
        WorldMapRuntimeProxy proxy,
        GameRuntimeFacade runtime,
        GameSession session,
        GameTextCommandRunner runner
    )
    {
        RuntimeCommandResult finalProgress = proxy.CommandProgressQuest(
            FirstBloodQuestId,
            WolvesObjectiveId,
            1,
            BuildWolfDefeatPayload(runtime)
        );
        AssertOk(finalProgress, "Retrying the final wolf-defeat event should commit.");
        _test.True(runtime.GetPartyState().HasClaimableQuest(FirstBloodQuestId), "Completed objective should become claimable.");

        int goldBeforeClaim = runtime.GetPartyState().GetGold();
        int booksBeforeClaim = runtime.GetPartyWarehouseService().CountItem("skill_book_warrior_heavy_strike");
        // Claim is intentionally sent through the facade because the projection proxy does not expose a claim verb.
        RuntimeCommandResult claim = runtime.CommandClaimQuestTyped(FirstBloodQuestId);
        AssertOk(claim, "Claiming a completed production quest at its provider should commit.");
        _test.True(runtime.GetPartyState().HasCompletedQuest(FirstBloodQuestId), "Claimed quest should enter completed history.");
        _test.False(runtime.GetPartyState().HasClaimableQuest(FirstBloodQuestId), "Claimed quest must leave the claimable list.");
        _test.Eq(runtime.GetPartyState().GetGold(), goldBeforeClaim + 50, "Quest claim should grant its configured gold exactly once.");
        _test.Eq(runtime.GetPartyWarehouseService().CountItem("skill_book_warrior_heavy_strike"), booksBeforeClaim + 1, "Quest claim should grant its configured skill book exactly once.");

        using GameTextCommandResult loaded = runner.ExecuteLine($"game load {session.GetActiveSaveId()}");
        _test.True(loaded.ok, $"Reloading the active save should succeed: {loaded.message}");
        GameRuntimeFacade reloaded = runner.GetSession().GetRuntimeFacadeTyped();
        _test.True(reloaded.GetPartyState().HasCompletedQuest(FirstBloodQuestId), "Completed quest history should survive reload.");
        RuntimeCommandResult duplicateClaim = reloaded.CommandClaimQuestTyped(FirstBloodQuestId);
        _test.False(duplicateClaim.Ok, "The saved claim must reject a repeated claim after reload.");
        _test.Eq(reloaded.GetPartyState().GetGold(), goldBeforeClaim + 50, "Claimed gold should survive reload without duplication.");
        _test.Eq(reloaded.GetPartyWarehouseService().CountItem("skill_book_warrior_heavy_strike"), booksBeforeClaim + 1, "Claimed item should survive reload without duplication.");
    }

    private static QuestProgressCommandPayloadData BuildWolfDefeatPayload(GameRuntimeFacade runtime) =>
        QuestProgressCommandPayloadData.FromNamedArgs(
            new Dictionary<string, string>
            {
                ["world_step"] = runtime.GetWorldStep().ToString(),
                ["enemy_template_id"] = "wolf_pack",
                ["source_type"] = "battle",
                ["source_id"] = "tutorial_wolf_pack",
            },
            runtime.GetWorldStep()
        );

    private void AssertFollowupEncounterCanBeInspectedThenRemoved(GameTextCommandRunner runner)
    {
        GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
        AssertOk(runtime.CommandOpenSettlementTyped(runtime.GetPlayerCoord()), "The provider settlement should reopen after reload.");
        AssertOk(runtime.CommandAcceptQuestTyped(FarmQuestId, false), "Completing First Blood should unlock the farm quest.");
        _test.True(runtime.GetPartyState().HasActiveQuest(FarmQuestId), "The follow-up must remain active while inspecting the encounter.");
        EncounterAnchorData encounter = runtime.GetActiveWorldRuntimeData().EncounterAnchors
            .Single(anchor => anchor.entity_id == FarmEncounterId);
        AssertOk(runtime.CommandCloseActiveModalTyped(), "Closing the provider window should restore world selection.");

        Vector2I positionBefore = runtime.GetPlayerCoord();
        int worldStepBefore = runtime.GetWorldStep();
        Vector2I coord = encounter.world_coord;
        _test.True(runtime.IsWorldCoordVisible(coord, runtime.GetPlayerFactionId()), "The quest marker should be visible from the starting settlement.");
        using GameTextCommandResult described = runner.ExecuteLine($"world click {coord.X} {coord.Y}");
        _test.True(described.ok, $"Selecting the quest marker should succeed: {described.message}");
        string description = runtime.GetStatusText();
        _test.True(description.Contains(encounter.display_name, StringComparison.Ordinal), "The selected marker should show the authored encounter name.");
        _test.True(description.Contains("任务目标", StringComparison.Ordinal), "The marker should be identified as a quest objective.");
        _test.Eq(runtime.GetSelectedCoord(), coord, "Selecting an encounter should update the selected coordinate.");
        _test.Eq(runtime.GetPlayerCoord(), positionBefore, "Inspecting an encounter does not move the party.");
        _test.Eq(runtime.GetWorldStep(), worldStepBefore, "Inspecting an encounter does not advance world time.");
        _test.False(runtime.IsBattleActive(), "Inspecting a quest target should leave the battle pending until the party enters the cell.");

        AssertOk(runtime.CommandAbandonQuestTyped(FarmQuestId), "Abandoning the quest should remove its world marker.");
        _test.False(runtime.GetPartyState().HasActiveQuest(FarmQuestId), "The abandoned quest must leave the active list.");
        _test.False(runtime.GetActiveWorldRuntimeData().EncounterAnchors.Any(anchor => anchor.entity_id == FarmEncounterId),
            "Abandoning the quest should clean up its scoped encounter anchor.");
        using GameTextCommandResult selected = runner.ExecuteLine($"world click {coord.X} {coord.Y}");
        _test.True(selected.ok, "The former target coordinate should still be selectable.");
        _test.False(runtime.GetStatusText().Contains(encounter.display_name, StringComparison.Ordinal),
            "Reinspecting the cell after cleanup should not expose stale quest guidance.");
    }

    private static int GetWolfProgress(GameRuntimeFacade runtime) =>
        runtime.GetPartyState().GetActiveQuestState(FirstBloodQuestId)?.GetObjectiveProgress(WolvesObjectiveId) ?? -1;

    private void AssertOk(RuntimeCommandResult result, string message) =>
        _test.True(result.Ok, $"{message} message={result.Message}");
}
