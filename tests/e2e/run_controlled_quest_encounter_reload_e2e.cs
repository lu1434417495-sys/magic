using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_controlled_quest_encounter_reload_e2e
    : ControlledQuestEncounterE2eSceneTree
{
    private protected override string ScenarioLabel =>
        "Controlled quest encounter cold-process reload";

    private protected override async Task RunScenarioAsync()
    {
        if (DisplayServer.GetName() == "headless")
            throw new InvalidOperationException(
                "Controlled quest reload acceptance must run through tests/run_e2e_suite.py --native."
            );

        ControlledQuestEncounterCase testCase = ControlledQuestEncounterCases.Current();
        WorldMapSystem worldMap = await LoadOnlySaveThroughUiAsync();
        GameRuntimeFacade runtime = worldMap._runtime;
        GameSession gameSession = worldMap._game_session;
        PartyState party = gameSession.GetPartyState();
        StringName anchorId = StableAnchorId(testCase);

        QuestState claimable = party.GetClaimableQuestState(testCase.QuestId);
        QuestState progressed = claimable ?? party.GetActiveQuestState(testCase.QuestId);
        Test.True(
            progressed != null,
            "Cold-process UI load should restore the progressed encounter quest."
        );
        Test.Eq(
            progressed?.GetObjectiveProgress(testCase.EncounterObjectiveId) ?? -1,
            1,
            "Cold-process UI load should retain encounter_success 1/1."
        );
        Test.Eq(
            claimable != null,
            testCase.ExpectClaimableAfterEncounter,
            "Cold-process UI load should retain the quest's expected active or claimable stage."
        );
        Test.True(
            runtime
                .GetActiveWorldRuntimeData()
                .EncounterAnchors.All(anchor => anchor == null || anchor.entity_id != anchorId),
            "Cold-process UI load should retain the permanently cleared quest encounter anchor."
        );
        Test.True(
            worldMap.world_map_view.IsVisibleInTree()
                && !runtime.IsBattleActive()
                && !gameSession.IsBattleSaveLocked(),
            "The reloaded save should render an interactive world map with no retained battle lock."
        );

        await OpenQuestJournalThroughUiAsync(worldMap);
        Test.Eq(
            worldMap.quest_journal_window.title_label.Text,
            testCase.QuestDisplayName,
            "The reloaded rendered journal should show the controlled boss quest."
        );
        Test.True(
            worldMap.quest_journal_window.objectives_label.Text.Contains(
                "1 / 1",
                StringComparison.Ordinal
            )
                && (
                    testCase.QuestId != new StringName("main_crack_seal")
                    || worldMap.quest_journal_window.objectives_label.Text.Contains(
                        "2 / 2",
                        StringComparison.Ordinal
                    )
                ),
            "The reloaded rendered journal should retain the completed encounter objective."
        );
        await CaptureQuestAsync(
            worldMap,
            $"{testCase.ScenarioName}-04-reloaded-world-clear"
        );
    }
}
