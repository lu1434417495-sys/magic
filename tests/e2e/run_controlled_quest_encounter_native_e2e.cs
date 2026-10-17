using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_controlled_quest_encounter_native_e2e
    : ControlledQuestEncounterE2eSceneTree
{
    private protected override string ScenarioLabel =>
        "Controlled quest encounter rendered objective journey";

    private protected override async Task RunScenarioAsync()
    {
        if (DisplayServer.GetName() == "headless")
            throw new InvalidOperationException(
                "Controlled quest objective acceptance must run through tests/run_e2e_suite.py --native."
            );

        ControlledQuestEncounterCase testCase = ControlledQuestEncounterCases.Current();
        WorldMapSystem worldMap = await LoadOnlySaveThroughUiAsync();
        GameRuntimeFacade runtime = worldMap._runtime;
        GameSession gameSession = worldMap._game_session;
        PartyState party = gameSession.GetPartyState();
        StringName anchorId = StableAnchorId(testCase);

        Test.True(
            party.active_member_ids.Count >= 2,
            "The native objective step should load the formally recruited controlled party."
        );
        Test.True(
            testCase.CompletedPrerequisites.All(party.HasCompletedQuest),
            "The native objective step should load only the declared prerequisite completion."
        );
        Test.True(
            !party.HasActiveQuest(testCase.QuestId),
            "Quest acceptance must occur in this native UI step."
        );

        await OpenAndAcceptContractThroughUiAsync(worldMap, testCase);
        party = gameSession.GetPartyState();
        QuestState accepted = party.GetActiveQuestState(testCase.QuestId);
        Test.True(
            accepted != null,
            $"The real contract board should accept {testCase.QuestDisplayName}."
        );
        EncounterAnchorData acceptedAnchor = runtime
            .GetActiveWorldRuntimeData()
            .EncounterAnchors.FirstOrDefault(anchor =>
                anchor != null && anchor.entity_id == anchorId
            );
        Test.True(
            acceptedAnchor != null,
            "Native acceptance should create the stable quest-owned world anchor."
        );
        Test.Eq(
            acceptedAnchor?.encounter_profile_id ?? new StringName(""),
            testCase.EncounterProfileId,
            "The quest-owned anchor should bind the declared production encounter profile."
        );

        await OpenQuestJournalThroughUiAsync(worldMap);
        Test.Eq(
            worldMap.quest_journal_window.title_label.Text,
            testCase.QuestDisplayName,
            "The rendered journal should show the accepted controlled quest."
        );
        Test.True(
            worldMap.quest_journal_window.objectives_label.Text.Contains(
                "0 / 1",
                StringComparison.Ordinal
            ),
            "The rendered encounter objective should begin at 0/1."
        );
        await CaptureQuestAsync(
            worldMap,
            $"{testCase.ScenarioName}-01-accepted-journal"
        );
        await CloseQuestJournalThroughUiAsync(worldMap);

        EnteredEncounterJourney journey = await EnterEncounterThroughUiAsync(
            worldMap,
            testCase.EncounterProfileId
        );
        Test.True(
            journey != null && journey.Target.entity_id == anchorId,
            "Real world input should enter the unique quest anchor, not another encounter sharing its profile."
        );
        if (journey == null || journey.Target.entity_id != anchorId)
            throw new InvalidOperationException(
                "Controlled native journey did not enter its quest-owned anchor."
            );

        await Wait.UntilAsync(
            () =>
                worldMap.battle_map_panel.objective_status_label.IsVisibleInTree()
                && worldMap.battle_map_panel.objective_status_label.Text.Contains(
                    testCase.BattleObjectiveText,
                    StringComparison.Ordinal
                ),
            1800,
            15000,
            $"the rendered {testCase.QuestDisplayName} battle objective"
        );
        await CaptureQuestAsync(
            worldMap,
            $"{testCase.ScenarioName}-02-battle-objective"
        );

        await CompleteActiveBattleAndReturnThroughUiAsync(worldMap);
        party = gameSession.GetPartyState();
        QuestState claimable = party.GetClaimableQuestState(testCase.QuestId);
        QuestState progressed = claimable ?? party.GetActiveQuestState(testCase.QuestId);
        Test.True(
            progressed != null,
            "The formal encounter victory should retain the quest in an active or claimable stage."
        );
        Test.Eq(
            progressed?.GetObjectiveProgress(testCase.EncounterObjectiveId) ?? -1,
            1,
            "The unique quest anchor victory should advance encounter_success to exactly 1/1."
        );
        Test.Eq(
            claimable != null,
            testCase.ExpectClaimableAfterEncounter,
            "The encounter should reach the stage declared by the production quest's remaining objectives."
        );
        if (testCase.QuestId == new StringName("main_crack_seal"))
        {
            Test.Eq(
                progressed?.GetObjectiveProgress("defeat_mist_beasts") ?? -1,
                2,
                "The boss roster should preserve and complete the existing two-mist-beast goal."
            );
            Test.Eq(
                progressed?.GetObjectiveProgress("defeat_mist_weaver") ?? -1,
                1,
                "The boss roster should preserve and complete the existing mist-weaver goal."
            );
        }
        Test.True(
            runtime
                .GetActiveWorldRuntimeData()
                .EncounterAnchors.All(anchor => anchor == null || anchor.entity_id != anchorId),
            "Player success should permanently clear the quest-owned encounter anchor."
        );
        Test.True(
            !gameSession.HasPendingSave(),
            "Formal battle finalization should persist the objective and cleared world anchor."
        );
        await CaptureQuestAsync(
            worldMap,
            $"{testCase.ScenarioName}-03-world-cleared"
        );

        await OpenQuestJournalThroughUiAsync(worldMap);
        Test.Eq(
            worldMap.quest_journal_window.title_label.Text,
            testCase.QuestDisplayName,
            "The rendered post-battle journal should retain the boss quest."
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
            "The rendered journal should show the encounter objective complete."
        );
        await CaptureQuestAsync(
            worldMap,
            $"{testCase.ScenarioName}-04-progressed-and-cleared"
        );
    }
}
