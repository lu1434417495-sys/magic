using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Protects devotion's transaction boundary: failures must not spend gold or
/// enqueue rewards, while a queued rank reward counts before its later claim.
/// </summary>
public partial class run_faith_devotion_transaction_boundary_regression : LifecycleTestSceneTree
{
    private static readonly StringName HeroId = "faith_hero";
    private static readonly StringName DeityId = "test_deity";
    private static readonly StringName RankStatId = "test_faith_rank";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestRequestAndLookupFailuresAreNoOps();
            TestRequirementFailuresAreNoOps();
            TestMissingRankDefinitionRejectsWithoutSpend();
            TestInvalidRewardRefundsGold();
            TestCustomRewardStatIsSeededBeforeQueueing();
            TestPendingRewardAdvancesVisibleRankBeforeClaim();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected faith devotion transaction failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Faith devotion transaction boundary regression"));
        }
    }

    private void TestRequestAndLookupFailuresAreNoOps()
    {
        FaithService service = new(new Dictionary<StringName, FaithDeityDefinition>());
        PartyState party = BuildParty(100, 5);

        AssertFailure(service.ExecuteDevotion(null, HeroId, DeityId), "invalid_request", "Null party should reject.");
        AssertFailure(service.ExecuteDevotion(party, "", DeityId), "invalid_request", "Empty member should reject.");
        AssertFailure(service.ExecuteDevotion(party, HeroId, ""), "invalid_request", "Empty deity should reject.");
        AssertFailure(service.ExecuteDevotion(party, "missing", DeityId), "member_not_found", "Unknown member should reject before deity lookup.");
        AssertFailure(service.ExecuteDevotion(party, HeroId, DeityId), "deity_not_found", "Unknown deity should reject.");
        _test.Eq(party.GetGold(), 100, "Lookup failures must not spend gold.");
        _test.True(party.GetNextPendingCharacterReward() == null, "Lookup failures must not enqueue a reward.");
    }

    private void TestRequirementFailuresAreNoOps()
    {
        AssertRequirementFailure(BuildDeity(new FaithRankDefinition(1, "Gold", 101, 1, "", 0, "", ValidReward())), 100, 5, "insufficient_gold");
        AssertRequirementFailure(BuildDeity(new FaithRankDefinition(1, "Level", 10, 6, "", 0, "", ValidReward())), 100, 5, "level_too_low");
        AssertRequirementFailure(BuildDeity(new FaithRankDefinition(1, "Stat", 10, 1, "gate", 2, "", ValidReward())), 100, 5, "custom_stat_requirement_unmet");
        AssertRequirementFailure(BuildDeity(new FaithRankDefinition(1, "Achievement", 10, 1, "", 0, "heroic_deed", ValidReward())), 100, 5, "achievement_requirement_unmet");
    }

    private void TestInvalidRewardRefundsGold()
    {
        FaithDeityDefinition deity = BuildDeity(new FaithRankDefinition(
            1, "Broken", 25, 1, "", 0, "",
            new[] { new FaithRankRewardEntryDefinition("unsupported", "target", 1, "", "") }
        ));
        PartyState party = BuildParty(100, 5);
        FaithDevotionResult result = new FaithService(Catalog(deity)).ExecuteDevotion(party, HeroId, DeityId);

        AssertFailure(result, "invalid_rank_reward", "Unsupported reward must reject after transactional validation.");
        _test.Eq(party.GetGold(), 100, "Invalid reward must refund the spent gold.");
        _test.True(party.GetNextPendingCharacterReward() == null, "Invalid reward must not enqueue partial state.");
    }

    private void TestMissingRankDefinitionRejectsWithoutSpend()
    {
        FaithDeityDefinition deity = BuildDeity(new FaithRankDefinition(2, "Second", 10, 1, "", 0, "", ValidReward()));
        PartyState party = BuildParty(100, 5);
        FaithDevotionResult result = new FaithService(Catalog(deity)).ExecuteDevotion(party, HeroId, DeityId);
        AssertFailure(result, "missing_rank_def", "A deity with no next rank definition must not charge devotion.");
        _test.Eq(party.GetGold(), 100, "Missing rank definition must not spend gold.");
    }

    private void TestCustomRewardStatIsSeededBeforeQueueing()
    {
        StringName customRewardStat = "new_faith_bonus";
        FaithRankDefinition rank = new(
            1, "Seed", 10, 1, "", 0, "",
            new[] { new FaithRankRewardEntryDefinition("attribute_delta", customRewardStat, 2, "", "") }
        );
        PartyState party = BuildParty(100, 5);
        PartyMemberState member = party.GetMemberState(HeroId);
        _test.False(member.progression.unit_base_attributes.custom_stats.ContainsKey(customRewardStat), "Fixture starts without the custom reward stat.");

        FaithDevotionResult result = new FaithService(Catalog(BuildDeity(rank))).ExecuteDevotion(party, HeroId, DeityId);
        _test.True(result.Success, "A valid custom attribute reward should queue.");
        _test.True(member.progression.unit_base_attributes.custom_stats.ContainsKey(customRewardStat), "Queueing custom attribute reward must seed a writable stat.");
        _test.Eq(member.progression.unit_base_attributes.custom_stats[customRewardStat], 0, "Seeding should preserve the current default value until reward claim.");
    }

    private void TestPendingRewardAdvancesVisibleRankBeforeClaim()
    {
        FaithDeityDefinition deity = BuildDeity(new FaithRankDefinition(1, "First", 25, 1, "", 0, "", ValidReward()));
        PartyState party = BuildParty(100, 5);
        FaithService service = new(Catalog(deity));

        FaithDevotionResult result = service.ExecuteDevotion(party, HeroId, DeityId);
        _test.True(result.Success, "Valid devotion should queue a rank reward.");
        _test.Eq(result.GoldSpent, 25, "Successful devotion reports its spend.");
        _test.Eq(party.GetGold(), 75, "Successful devotion spends gold exactly once.");
        _test.True(result.PendingReward != null, "Successful devotion returns its queued reward.");
        _test.Eq(service.GetCurrentRank(party, HeroId, DeityId), 1, "Pending rank reward must count toward rank before claim.");
        AssertFailure(service.ExecuteDevotion(party, HeroId, DeityId), "max_rank_reached", "Pending final-rank reward prevents duplicate purchase.");
        _test.Eq(party.GetGold(), 75, "Cap rejection with pending reward must not spend gold.");
    }

    private void AssertRequirementFailure(FaithDeityDefinition deity, int gold, int level, string code)
    {
        PartyState party = BuildParty(gold, level);
        FaithDevotionResult result = new FaithService(Catalog(deity)).ExecuteDevotion(party, HeroId, DeityId);
        AssertFailure(result, code, $"Requirement should reject with {code}.");
        _test.Eq(party.GetGold(), gold, $"{code} must not spend gold.");
        _test.True(party.GetNextPendingCharacterReward() == null, $"{code} must not enqueue a reward.");
    }

    private void AssertFailure(FaithDevotionResult result, string code, string message)
    {
        _test.False(result.Success, message);
        _test.Eq(result.ErrorCode, code, message);
    }

    private static IReadOnlyList<FaithRankRewardEntryDefinition> ValidReward() =>
        new[] { new FaithRankRewardEntryDefinition("attribute_delta", RankStatId, 1, "Faith rank", "") };

    private static FaithDeityDefinition BuildDeity(FaithRankDefinition rank) =>
        new(DeityId, "Test Deity", "shrine", "Faith", Array.Empty<StringName>(), RankStatId, new[] { rank });

    private static IReadOnlyDictionary<StringName, FaithDeityDefinition> Catalog(FaithDeityDefinition deity) =>
        new Dictionary<StringName, FaithDeityDefinition> { [DeityId] = deity };

    private static PartyState BuildParty(int gold, int level)
    {
        PartyMemberState member = new() { member_id = HeroId, display_name = "Faith Hero" };
        member.progression.unit_id = HeroId;
        member.progression.display_name = "Faith Hero";
        member.progression.character_level = level;
        member.progression.unit_base_attributes.custom_stats[RankStatId] = 0;
        PartyState party = new() { leader_member_id = HeroId, main_character_member_id = HeroId };
        party.SetGold(gold);
        party.SetMemberState(member);
        party.active_member_ids.Add(HeroId);
        return party;
    }
}
