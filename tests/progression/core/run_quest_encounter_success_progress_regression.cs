using System.Collections.Generic;
using Godot;

public partial class run_quest_encounter_success_progress_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        Run();
    }

    private void Run()
    {
        TestEncounterSuccessRequiresTheQuestOwnedWorldAnchor();
        RequestTestExit(_test.Finish("Quest encounter-success progress regression"));
    }

    private void TestEncounterSuccessRequiresTheQuestOwnedWorldAnchor()
    {
        QuestDefinition rescueQuest = BuildQuest("folk_missing_child", "rescue_child");
        QuestDefinition decoyQuest = BuildQuest("folk_other_rescue", "rescue_other_child");
        PartyMemberState member = new() { member_id = "hero", display_name = "Hero" };
        member.progression.unit_id = member.member_id;
        member.progression.display_name = member.display_name;
        PartyState partyState = new()
        {
            leader_member_id = member.member_id,
            main_character_member_id = member.member_id,
        };
        partyState.SetMemberState(member);
        partyState.active_member_ids.Add(member.member_id);
        QuestProgressService service = new();
        service.Setup(
            partyState,
            new Dictionary<StringName, QuestDefinition>
            {
                [rescueQuest.QuestId] = rescueQuest,
                [decoyQuest.QuestId] = decoyQuest,
            }
        );

        _test.True(service.AcceptQuest(rescueQuest.QuestId, 1), "营救任务应可接取。");
        _test.True(service.AcceptQuest(decoyQuest.QuestId, 1), "同 profile 对照任务应可接取。");
        _test.False(service.RecordProgress(rescueQuest.QuestId, "rescue_child", 1),
            "无战斗身份的直接 RecordProgress 不得完成营救目标。");

        service.ApplyDirectProgressTyped(
            rescueQuest.QuestId,
            "rescue_child",
            1,
            2,
            false,
            0,
            new QuestProgressEventContextData()
        );
        _test.Eq(GetProgress(partyState, rescueQuest, "rescue_child"), 0, "按 quest/objective 直写不得绕过任务 encounter anchor 校验。");

        service.ApplyQuestProgressEventsTyped(
            new[] { BuildEncounterSuccessEvent("wild_same_profile", 3) }
        );
        _test.Eq(GetProgress(partyState, rescueQuest, "rescue_child"), 0, "同 profile 的普通世界遭遇不得推进任务。");
        _test.Eq(GetProgress(partyState, decoyQuest, "rescue_other_child"), 0, "同 profile 的普通世界遭遇不得推进其他任务。");

        StringName rescueAnchorId = QuestEncounterIdentity.BuildStableAnchorId(rescueQuest.QuestId);
        service.ApplyQuestProgressEventsTyped(
            new[] { BuildEncounterSuccessEvent(rescueAnchorId, 4) }
        );
        _test.True(partyState.HasClaimableQuest(rescueQuest.QuestId), "任务自己的稳定 encounter anchor 胜利应完成遭遇目标。");
        _test.Eq(GetProgress(partyState, decoyQuest, "rescue_other_child"), 0, "同 profile 的另一任务不得被该 anchor 串进度。");

        service.ApplyQuestProgressEventsTyped(
            new[] { BuildEncounterSuccessEvent(rescueAnchorId, 5) }
        );
        _test.Eq(
            partyState.GetClaimableQuestState(rescueQuest.QuestId)?.GetObjectiveProgress("rescue_child") ?? -1,
            1,
            "任务进入 claimable 后重复结算事件必须保持幂等。"
        );
        _test.Eq(GetProgress(partyState, decoyQuest, "rescue_other_child"), 0, "重复事件也不得推进同 profile 的其他任务。");

        using GodotProjectionLease<Godot.Collections.Dictionary> saved =
            partyState.ToDictionaryLease("quest_encounter_success_round_trip");
        PartyState reloaded = PartyState.FromDictionary(saved.Value, out string failureReason);
        _test.True(reloaded != null, $"无杀敌目标的胜利必须能保存并加载：{failureReason}");
        _test.Eq(
            reloaded?.GetClaimableQuestState(rescueQuest.QuestId)?.GetObjectiveProgress("rescue_child") ?? -1,
            1,
            "保存往返必须保留救援胜利进度。"
        );
    }

    private static QuestDefinition BuildQuest(StringName questId, StringName objectiveId) =>
        new(
            questId,
            questId.ToString(),
            "",
            "village_elder",
            System.Array.Empty<StringName>(),
            System.Array.Empty<QuestAcceptRequirementDefinition>(),
            new[]
            {
                new QuestObjectiveDefinition(
                    objectiveId,
                    "encounter_success",
                    "folk_missing_child_rescue",
                    1,
                    "folk_missing_child_rescue",
                    "营救失踪的孩子",
                    0
                ),
            },
            System.Array.Empty<QuestRewardDefinition>(),
            false,
            "npc",
            new[] { new StringName("npc_dialogue") },
            "",
            "",
            "",
            ""
        );

    private static QuestProgressService.QuestProgressEventData BuildEncounterSuccessEvent(
        StringName encounterId,
        int worldStep
    ) =>
        QuestProgressService.QuestProgressEventData.CreateProgressByObjectiveTarget(
            QuestObjectiveKind.EncounterSuccess,
            "folk_missing_child_rescue",
            1,
            worldStep,
            encounterId: encounterId,
            encounterKind: "single"
        );

    private static int GetProgress(
        PartyState partyState,
        QuestDefinition quest,
        StringName objectiveId
    ) => partyState.GetActiveQuestState(quest.QuestId)?.GetObjectiveProgress(objectiveId) ?? -1;
}
