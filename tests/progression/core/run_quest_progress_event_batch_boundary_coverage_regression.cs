using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_quest_progress_event_batch_boundary_coverage_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestBatchSummarizesEachQuestOnce();
            TestAutoAcceptAppliesFirstProgress();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected quest progress event batch failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Quest progress event batch boundary coverage regression"));
        }
    }

    private void TestBatchSummarizesEachQuestOnce()
    {
        QuestDefinition quest = BuildQuest("quest_train", "train", 3, false, true);
        PartyState party = new();
        QuestProgressService service = BuildService(party, quest);

        QuestProgressApplyResultData result = service.ApplyQuestProgressEventsTyped(new QuestProgressService.QuestProgressEventData[]
        {
            null,
            QuestProgressService.QuestProgressEventData.CreateProgress("", "objective", 1, 1, false, 0, null),
            Parse(new GDictionary { ["event_type"] = "accept", ["quest_id"] = quest.QuestId, ["world_step"] = 2 }),
            Parse(new GDictionary { ["event_type"] = "accept", ["quest_id"] = quest.QuestId, ["world_step"] = 2 }),
            QuestProgressService.QuestProgressEventData.CreateProgress(quest.QuestId, "objective", 1, 3, false, 0, null),
            QuestProgressService.QuestProgressEventData.CreateProgress(quest.QuestId, "objective", 1, 4, false, 0, null),
        });

        var accepted = result.CloneAcceptedQuestIds();
        var progressed = result.CloneProgressedQuestIds();
        _test.Eq(accepted.Count, 1, "Duplicate accepts should be summarized once.");
        _test.Eq(progressed.Count, 1, "Repeated progress for one quest should be summarized once.");
        _test.True(accepted.Contains(quest.QuestId) && progressed.Contains(quest.QuestId), "The summary identifies the affected quest.");
        _test.False(party.HasClaimableQuest(quest.QuestId), "Two of three progress should keep quest active.");
        _test.Eq(party.GetActiveQuestState(quest.QuestId)?.GetObjectiveProgress("objective"), 2, "Only valid progress events should mutate objective progress.");
    }

    private void TestAutoAcceptAppliesFirstProgress()
    {
        QuestDefinition quest = BuildQuest("quest_rest", "rest_basic", 2, false, true);
        PartyState party = new();
        QuestProgressService service = BuildService(party, quest);

        using var eventPayload = new GDictionary
        {
            ["event_type"] = "progress",
            ["quest_id"] = quest.QuestId,
            ["objective_id"] = "objective",
            ["progress_delta"] = 2,
            ["world_step"] = 5,
        };
        var withoutAutoAccept = Parse(eventPayload);
        service.ApplyQuestProgressEventsTyped(new[] { withoutAutoAccept });
        _test.False(party.HasActiveQuest(quest.QuestId), "Normal progress must not accept an inactive quest.");
        _test.False(party.HasClaimableQuest(quest.QuestId), "Normal progress must not complete an inactive quest.");

        eventPayload["world_step"] = 6;
        eventPayload["auto_accept"] = true;
        var withAutoAccept = Parse(eventPayload);
        var summary = service.ApplyQuestProgressEventsTyped(new[] { withAutoAccept });
        var accepted = summary.CloneAcceptedQuestIds();
        var claimable = summary.CloneClaimableQuestIds();
        _test.True(accepted.Contains(quest.QuestId), "The summary reports the automatic acceptance.");
        _test.True(claimable.Contains(quest.QuestId), "The first opted-in event can complete the objective.");
        _test.Eq(party.GetClaimableQuestState(quest.QuestId)?.GetObjectiveProgress("objective"), 2,
            "The objective records exactly the opted-in progress.");
    }

    private static QuestProgressService.QuestProgressEventData Parse(GDictionary data) =>
        QuestProgressService.QuestProgressEventData.FromDictionary(data);

    private static QuestProgressService BuildService(PartyState party, params QuestDefinition[] quests)
    {
        var catalog = new Dictionary<StringName, QuestDefinition>();
        foreach (QuestDefinition quest in quests)
            catalog[quest.QuestId] = quest;
        QuestProgressService service = new();
        service.Setup(party, catalog);
        return service;
    }

    private static QuestDefinition BuildQuest(
        StringName questId,
        StringName targetId,
        int targetValue,
        bool repeatable,
        bool canAbandon,
        bool canRestartAfterFailure = false
    ) => new(
        questId,
        questId.ToString(),
        "",
        "service_contract_board",
        canAbandon ? Array.Empty<StringName>() : new[] { new StringName("tutorial") },
        Array.Empty<QuestAcceptRequirementDefinition>(),
        new[] { new QuestObjectiveDefinition("objective", "settlement_action", targetId, targetValue) },
        Array.Empty<QuestRewardDefinition>(),
        repeatable,
        "service_contract_board",
        new[] { new StringName("contract_board") },
        "",
        "",
        "",
        "",
        canRestartAfterFailure: canRestartAfterFailure
    );
}
