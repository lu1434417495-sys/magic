using System;
using System.Collections.Generic;
using Godot;

public partial class run_racial_growth_acquisition_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ContentSnapshot _content;
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            TestAnnualWorldEntryAndRemainder();
            TestCreationToNaturalMaturity();
            TestQuestRewardAndReplay();
            TestRewardRollback();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Racial growth acquisition regression")); }
    }

    private PartyState Party(int points = 18)
    {
        using var payload = new Godot.Collections.Dictionary
        {
            ["display_name"] = "半巨人", ["race_id"] = "half_giant",
            ["subrace_id"] = "standard_half_giant", ["age_years"] = 18,
            ["biological_age_years"] = 18, ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0, ["age_profile_id"] = "half_giant_age_profile",
            ["natural_age_stage_id"] = "child", ["effective_age_stage_id"] = "child",
            ["effective_age_stage_source_type"] = "", ["effective_age_stage_source_id"] = "",
            ["strength"] = 10, ["agility"] = 10, ["constitution"] = 10,
            ["perception"] = 10, ["intelligence"] = 10, ["willpower"] = 10,
            ["action_threshold"] = 30, ["reroll_count"] = 0,
        };
        var member = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            "hero", payload, _content.IdentityCatalog, creationWorldStep: 3);
        if (points != 18)
            member.SetRacialGrowth("half_giant_growth", points, 3);
        member.SetCurrentHp(3);
        var party = new PartyState
        {
            leader_member_id = "hero", main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
        };
        party.SetMemberState(member);
        return party;
    }

    private void Setup(CharacterManagementModule manager, PartyState party,
        IReadOnlyDictionary<StringName, QuestDefinition> quests = null) =>
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, quests ?? _content.Quests, _content.Traits, null, _content.IdentityCatalog);

    private void TestAnnualWorldEntryAndRemainder()
    {
        var party = Party(99);
        using var runtime = new GameRuntimeFacade();
        runtime.SetupForTestFixture(partyState: party);
        Setup(runtime._character_management, party);
        runtime._world_map_data_context.BindRootWorldData(WorldRuntimeData.Empty());
        runtime._world_map_data_context.SetWorldStep(3);
        var member = party.GetMemberState("hero");
        int hp = member.progression.unit_base_attributes.GetAttributeValue("hp_max");
        runtime.AdvanceWorldTimeBySteps(5399);
        _test.Eq(member.racial_growth_points, 99, "Incomplete personal year grants no growth.");
        runtime.AdvanceWorldTimeBySteps(1);
        _test.Eq(member.racial_growth_points, 100, "World advancement reaches the first growth threshold on the exact anniversary.");
        _test.Eq(member.age_years, 19, "Natural growth advances actual age independently.");
        _test.Eq(member.biological_age_years, 19, "Natural growth advances biological age.");
        _test.Eq(member.racial_growth_year_boundary_world_step, 5403, "Personal annual cursor retains creation offset.");
        _test.False(runtime._character_management.AdvanceNaturalProgressionToWorldStep(5403), "Repeated cursor cannot grant twice.");
        runtime.AdvanceWorldTimeBySteps(10807);
        _test.Eq(member.racial_growth_points, 102, "A large time step grants every complete year.");
        _test.Eq(member.racial_growth_year_boundary_world_step, 16203, "Partial year remainder is retained.");
        _test.Eq(member.progression.unit_base_attributes.GetAttributeValue("hp_max"), hp, "Maturity never reissues birth or past promotion HP.");
        _test.Eq(member.GetCurrentHp(), 3, "Maturity never heals current HP.");
        using var lease = party.ToDictionaryLease();
        var restored = PartyState.FromDictionary(lease.Value);
        _test.True(restored != null, "Age, growth and annual cursor survive canonical save roundtrip.");
        if (restored == null) return;
        Setup(runtime._character_management, restored);
        _test.False(runtime._character_management.AdvanceNaturalProgressionToWorldStep(16210), "Reload does not re-award elapsed years.");
        var loaded = restored.GetMemberState("hero");
        _test.Eq(loaded.racial_growth_points, 102, "Reload retains growth points.");
        _test.Eq(loaded.age_years, 21, "Reload retains independent age.");
    }

    private QuestDefinition Quest(string id, string recipient, int amount) => new(
        id, id, "成长奖励夹具", "npc_talk", Array.Empty<StringName>(),
        Array.Empty<QuestAcceptRequirementDefinition>(),
        new[] { new QuestObjectiveDefinition("done", "direct", "", 1) },
        new[] { new QuestRewardDefinition("pending_character_reward", 0, "", 0, recipient,
            new[] { new QuestPendingRewardEntryDefinition("racial_growth", "half_giant_growth", amount) }) },
        false, "npc", new StringName[] { "npc" }, "", "", "", "");

    private void TestCreationToNaturalMaturity()
    {
        var party = Party();
        using var runtime = new GameRuntimeFacade();
        runtime.SetupForTestFixture(partyState: party);
        Setup(runtime._character_management, party);
        runtime._world_map_data_context.BindRootWorldData(WorldRuntimeData.Empty());
        runtime._world_map_data_context.SetWorldStep(3);
        runtime.AdvanceWorldTimeBySteps(82 * WorldTimeSystem.StepsPerYear);
        var member = party.GetMemberState("hero");
        _test.Eq(member.racial_growth_points, 100, "A formally created G18 character reaches G100 through the world time entry.");
        _test.Eq(member.age_years, 100, "Natural time also reaches biological age100.");
        _test.Eq(CharacterHealthGrowthRules.ResolveContext(member, _content.IdentityCatalog).RacialHitDieCount,
            3, "Natural maturity changes the next promotion's dice without test-side G mutation.");
        _test.Eq(member.progression.unit_base_attributes.GetAttributeValue("hp_max"), 14,
            "Natural maturity preserves original birth HP.");
    }

    private static void Claimable(PartyState party, string questId)
    {
        var state = new QuestState { quest_id = questId };
        state.MarkAccepted(1);
        state.MarkCompleted(2);
        party.SetClaimableQuestState(state);
    }

    private void TestQuestRewardAndReplay()
    {
        var party = Party();
        using var manager = new CharacterManagementModule();
        var quests = new Dictionary<StringName, QuestDefinition>
        {
            ["mature"] = Quest("mature", "hero", 82),
            ["cap"] = Quest("cap", "hero", 1000),
            ["bad_member"] = Quest("bad_member", "missing", 1),
            ["negative"] = Quest("negative", "hero", -1),
        };
        Setup(manager, party, quests);
        Claimable(party, "bad_member");
        _test.False(manager.ClaimQuestRewardTyped("bad_member", 4).Ok, "Growth reward rejects a missing beneficiary before marking the claim.");
        _test.True(party.HasClaimableQuest("bad_member"), "Rejected reward remains claimable.");
        Claimable(party, "negative");
        _test.False(manager.ClaimQuestRewardTyped("negative", 4).Ok, "Negative growth cannot enter the queue.");
        Claimable(party, "mature");
        _test.True(manager.ClaimQuestRewardTyped("mature", 4).Ok, "Configured quest reward reaches the canonical pending queue.");
        _test.False(manager.ClaimQuestRewardTyped("mature", 4).Ok, "Repeated quest claim cannot enqueue a duplicate.");
        var reward = party.GetNextPendingCharacterReward();
        _test.True(reward != null, "Claim produces a pending growth reward.");
        if (reward == null) return;
        using (var lease = party.ToDictionaryLease())
        {
            party = PartyState.FromDictionary(lease.Value);
            _test.True(party != null, "Pending racial growth reward survives save roundtrip.");
        }
        if (party == null) return;
        Setup(manager, party, quests);
        var member = party.GetMemberState("hero");
        var delta = manager.ApplyPendingCharacterReward(reward);
        _test.Eq(delta.RacialGrowthPointsGranted, 82, "Confirmation reports actual growth to the UI.");
        using (var payload = delta.ToDictionary())
            _test.Eq(CharacterProgressionDelta.FromDictionary(payload)?.RacialGrowthPointsGranted ?? -1,
                82, "Typed reward result survives its UI projection.");
        _test.Eq(member.racial_growth_points, 100, "The configured recipient receives the exact growth reward.");
        _test.Eq(member.age_years, 18, "Reward growth does not age the recipient.");
        _test.Eq(member.racial_growth_year_boundary_world_step, 3, "Reward growth does not consume the natural annual remainder.");
        _test.Eq(member.age_year_boundary_world_step, 3, "Reward growth does not reset or consume the independent age year.");
        _test.Eq(member.GetCurrentHp(), 3, "Reward maturity does not restore spent HP.");
        _test.Eq(party.pending_character_rewards.Count, 0, "Confirmed growth reward leaves the queue.");
        manager.ApplyPendingCharacterReward(reward);
        _test.Eq(member.racial_growth_points, 100, "Replaying a consumed confirmation is inert even below the cap.");
        Claimable(party, "cap");
        _test.True(manager.ClaimQuestRewardTyped("cap", 5).Ok, "A second distinct reward can be claimed.");
        var capped = manager.ApplyPendingCharacterReward(party.GetNextPendingCharacterReward());
        _test.Eq(capped.RacialGrowthPointsGranted, 200, "Overflow is discarded and the result reports only actual growth.");
        _test.Eq(member.racial_growth_points, 300, "Large legal rewards select the final stage.");
        manager.AdvanceNaturalProgressionToWorldStep(5403);
        _test.Eq(member.racial_growth_points, 300, "Annual growth stays capped.");
        _test.Eq(member.age_years, 19, "Age continues after maturity reaches its cap.");
        _test.Eq(member.biological_age_years, 19, "A capped growth profile still ages exactly once.");
        _test.Eq(member.age_year_boundary_world_step, 5403, "Age keeps its own anniversary after reward growth reaches the cap.");
        var invalid = reward.DuplicateState();
        invalid.reward_id = "stale_identity_reward";
        invalid.entries[0].target_id = "not_the_member_profile";
        party.EnqueuePendingCharacterReward(invalid);
        manager.ApplyPendingCharacterReward(invalid);
        _test.Eq(party.pending_character_rewards.Count, 0, "A stale queued reward cannot trap the player in repeated confirmation.");
    }

    private void TestRewardRollback()
    {
        var party = Party(99);
        using var runtime = new GameRuntimeFacade();
        runtime.SetupForTestFixture(partyState: party);
        Setup(runtime._character_management, party);
        runtime._reward_flow_handler.Setup(runtime);
        var reward = new PendingCharacterReward
        {
            reward_id = "annual_blessing", member_id = "hero", member_name = "半巨人",
            source_type = "quest", source_id = "test", source_label = "成长",
            entries = new List<PendingCharacterRewardEntry>
            {
                new() { EntryKind = PendingCharacterRewardEntryKind.RacialGrowth,
                    target_id = "half_giant_growth", amount = 1 },
            },
        };
        runtime._reward_flow_handler.EnqueuePendingCharacterRewardsTyped(new[] { reward });
        _test.True(runtime._reward_flow_handler.PresentPendingRewardIfReady(), "Growth reward uses the normal confirmation flow.");
        var result = runtime._reward_flow_handler.CommandConfirmPendingRewardTyped();
        _test.False(result.Ok, "A missing persistence session rejects the reward transaction.");
        _test.Eq(runtime.GetPartyState().GetMemberState("hero").racial_growth_points, 99, "Failed persistence rolls growth back.");
        _test.Eq(runtime.GetPendingRewardCount(), 1, "Failed persistence retains the reward for retry.");
    }
}
