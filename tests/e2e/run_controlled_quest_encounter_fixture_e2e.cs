using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_controlled_quest_encounter_fixture_e2e
    : ControlledQuestEncounterE2eSceneTree
{
    private protected override string ScenarioLabel =>
        "Controlled quest encounter fixture preparation";

    private protected override async Task RunScenarioAsync()
    {
        ControlledQuestEncounterCase testCase = ControlledQuestEncounterCases.Current();
        WorldMapSystem worldMap = await CreateSmallGameThroughUiAsync(
            $"受控验收-{testCase.QuestDisplayName}"
        );
        GameRuntimeFacade runtime = worldMap._runtime;
        GameSession gameSession = worldMap._game_session;
        PartyState party = gameSession.GetPartyState();
        WorldRuntimeData worldData = runtime.GetActiveWorldRuntimeData();

        Test.True(
            gameSession.GetWorldGenerationId() == new StringName("small"),
            "The controlled fixture should use the production small world preset."
        );
        Test.True(
            !party.HasActiveQuest(testCase.QuestId),
            "The controlled fixture must not pre-accept the quest under test."
        );

        foreach (StringName prerequisite in testCase.CompletedPrerequisites)
            Test.True(
                party.AddCompletedQuestId(prerequisite),
                $"The controlled fixture should stage prerequisite {prerequisite}."
            );

        party.SetGold(10000);
        RecruitmentMutationResult recruited = RecruitControlledCompanion(
            gameSession,
            runtime,
            party
        );
        Test.True(
            recruited.Success && recruited.AssignedToActiveRoster,
            $"The controlled fixture should add the configured level-0 companion through RecruitmentService. {recruited.Message}"
        );
        Test.True(
            party.active_member_ids.Count >= 2,
            "The controlled fixture should persist at least two formally created active members."
        );

        WorldMapSettlementRecordData provider = FindControlledContractSettlement(worldData);
        Test.True(
            provider != null,
            "The small world should contain a contract-board settlement outside the 200x200 starting-area cap."
        );
        if (provider == null)
            return;

        Vector2I providerCoord = ResolveControlledSettlementCoord(provider);
        runtime.SetPlayerCoord(providerCoord);
        Test.True(
            providerCoord.X >= provider.Origin.X
                && providerCoord.Y >= provider.Origin.Y
                && providerCoord.X < provider.Origin.X + Math.Max(provider.FootprintSize.X, 1)
                && providerCoord.Y < provider.Origin.Y + Math.Max(provider.FootprintSize.Y, 1),
            "The controlled coordinate should remain inside the selected provider settlement."
        );
        Test.True(
            worldData.EncounterAnchors.All(anchor =>
                anchor == null || anchor.entity_id != StableAnchorId(testCase)
            ),
            "Fixture preparation must not inject the quest encounter anchor."
        );

        StageControlledPartyGrowth(
            testCase,
            gameSession,
            runtime,
            party,
            provider.SettlementId
        );

        await ConfirmControlledSetupRewardsThroughUiAsync(worldMap);
        using var finalRestPayload = new Godot.Collections.Dictionary
        {
            ["interaction_script_id"] = "service_rest_full",
        };
        SettlementServiceResult finalRest = runtime._settlement_command_handler.ExecuteSettlementActionTyped(
            provider.SettlementId, "service:rest_full", finalRestPayload);
        Test.True(finalRest.Success, "The controlled party should rest after confirming its earned growth rewards.");
        foreach (StringName memberId in party.active_member_ids)
            Test.Eq(party.GetMemberState(memberId).current_hp,
                runtime.GetMemberAttributeSnapshot(memberId).GetValue("hp_max"),
                "The final controlled chapter save should retain full HP after growth rewards.");

        Test.Eq(
            runtime.FlushCanonicalRuntimeState("e2e.controlled_quest_fixture"),
            (int)Error.Ok,
            "The controlled prerequisite, formal companion, and provider coordinate should persist through the canonical transaction."
        );
        Test.Eq(
            gameSession.GetPlayerCoord(),
            providerCoord,
            "The canonical save should stage the controlled provider coordinate."
        );
        Test.True(
            FileAccess.FileExists(gameSession.GetActiveSavePath()),
            "The controlled fixture should leave one canonical save for the native UI steps."
        );
    }
}
