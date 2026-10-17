using System;
using System.Collections.Generic;
using Godot;

public partial class run_quest_battle_encounter_content_regression : LifecycleTestSceneTree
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
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            AssertRescueEncounter(snapshot.BattleEncounters);
            AssertDefenseEncounter(snapshot.BattleEncounters);
            AssertCrackSealBossEncounter(snapshot.BattleEncounters);
            AssertProductionQuestBindings(snapshot);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled quest battle encounter content exception: {exception}");
        }

        RequestTestExit(_test.Finish("Quest battle encounter content regression"));
    }

    private void AssertProductionQuestBindings(ContentSnapshot snapshot)
    {
        foreach ((string questId, string encounterId) in new[] {
            ("folk_missing_child", "folk_missing_child_rescue"),
            ("main_border_patrol", "main_border_patrol_defense"),
            ("main_crack_seal", "main_crack_seal_boss") })
        {
            QuestDefinition quest = snapshot.Quests[questId];
            QuestObjectiveDefinition success = System.Linq.Enumerable.Single(
                quest.Objectives, value => value.ObjectiveKind == QuestObjectiveKind.EncounterSuccess);
            _test.Eq(success.EncounterProfileId.ToString(), encounterId, $"{questId} 必须绑定可进入的专属战斗。");
            _test.Eq(success.TargetId, success.EncounterProfileId, "成功事件必须指向同一个 encounter profile。");
        }
        QuestDefinition first = snapshot.Quests["tutorial_first_blood"];
        _test.Eq(first.ProviderInteractionId.ToString(), "npc_village_chief", "开场必须仍由村长发布。");
        _test.Eq(first.Objectives[0].TargetValue, 3, "初阵仍累计击败三只狼。");
        _test.Eq(first.Objectives[0].ObjectiveKind, QuestObjectiveKind.DefeatEnemy, "初阵不改成单战五狼。");
        foreach (QuestDefinition quest in snapshot.Quests.Values)
            foreach (QuestRewardDefinition reward in quest.Rewards)
                if (reward.RewardKind == QuestRewardKind.PendingCharacterReward)
                    _test.Eq(reward.PendingRewardMemberId.ToString(), "player_sword_01",
                        $"{quest.QuestId} 角色奖励必须交给正式主角。");
        QuestDefinition alpha = snapshot.Quests["tutorial_wolf_alpha"];
        _test.Eq(alpha.ProviderInteractionId.ToString(), "npc_old_hunter", "技能奖励仍由老猎人任务提供。");
        _test.True(System.Linq.Enumerable.Any(alpha.Rewards,
            reward => System.Linq.Enumerable.Any(reward.PendingRewardEntries,
                entry => entry.EntryKind == PendingCharacterRewardEntryKind.SkillUnlock && entry.TargetId == "warrior_guard")),
            "狼群首领奖励必须保留格挡技能。");
    }

    private void AssertRescueEncounter(
        IReadOnlyDictionary<StringName, BattleEncounterDefinition> encounters
    )
    {
        _test.True(
            encounters.TryGetValue(
                "folk_missing_child_rescue",
                out BattleEncounterDefinition encounter
            ),
            "失踪儿童任务应发布独立 rescue 遭遇。"
        );
        if (encounter == null)
            return;
        _test.True(encounter.Objective is BattleRescueObjectiveDefinition, "失踪儿童遭遇必须使用正式 rescue objective。");
        BattleRescueObjectiveDefinition objective = encounter.Objective as BattleRescueObjectiveDefinition;
        _test.Eq(objective?.TargetActorId ?? new StringName(""), new StringName("missing_child"), "rescue objective 应绑定失踪儿童 actor。");
        _test.Eq(encounter.ScenarioActors.Count, 1, "营救目标应是单一 battle-only scenario actor。");
        AssertClearsOnSuccess(encounter);
    }

    private void AssertDefenseEncounter(
        IReadOnlyDictionary<StringName, BattleEncounterDefinition> encounters
    )
    {
        _test.True(
            encounters.TryGetValue(
                "main_border_patrol_defense",
                out BattleEncounterDefinition encounter
            ),
            "边境巡逻任务应发布独立 defense 遭遇。"
        );
        if (encounter == null)
            return;
        _test.True(encounter.Objective is BattleDefenseObjectiveDefinition, "边境巡逻遭遇必须使用正式 defense objective。");
        BattleDefenseObjectiveDefinition objective = encounter.Objective as BattleDefenseObjectiveDefinition;
        _test.Eq(objective?.TargetActorId ?? new StringName(""), new StringName("border_scout"), "defense objective 应绑定边境斥候 actor。");
        _test.Eq(objective?.DurationTu ?? 0, 200, "边境防守应使用明确的 200 TU 成功期限。");
        AssertClearsOnSuccess(encounter);
    }

    private void AssertCrackSealBossEncounter(
        IReadOnlyDictionary<StringName, BattleEncounterDefinition> encounters
    )
    {
        _test.True(
            encounters.TryGetValue(
                "main_crack_seal_boss",
                out BattleEncounterDefinition encounter
            ),
            "裂隙封印任务应发布独立 boss 遭遇。"
        );
        if (encounter == null)
            return;
        _test.True(encounter.Objective is BattleBossObjectiveDefinition, "裂隙封印遭遇必须使用正式 boss objective。");
        BattleBossObjectiveDefinition objective = encounter.Objective as BattleBossObjectiveDefinition;
        _test.Eq(objective?.TargetActorId ?? new StringName(""), new StringName("crack_seal_weaver"), "boss objective 应绑定唯一迷雾织咒者 actor。");
        _test.True(objective?.RequireAllHostilesDefeated == true, "裂隙封印必须清除首领和随从后再结算，不能留下旧击杀目标。");
        _test.Eq(encounter.RosterProfileId, new StringName("main_crack_seal_boss"), "裂隙封印遭遇应使用保留旧击杀目标的独立 roster。");
        AssertClearsOnSuccess(encounter);
    }

    private void AssertClearsOnSuccess(BattleEncounterDefinition encounter)
    {
        _test.Eq(
            encounter.WorldResolution.PlayerSuccessMode,
            BattleWorldResolutionMode.Clear,
            $"任务遭遇 {encounter.EncounterId} 成功后应永久清除专属世界 anchor。"
        );
        _test.Eq(
            encounter.WorldResolution.PlayerFailureMode,
            BattleWorldResolutionMode.Preserve,
            $"任务遭遇 {encounter.EncounterId} 失败后应保留以便重试。"
        );
    }
}
