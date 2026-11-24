using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_profession_ranks_1_20_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            foreach (ProfessionDefinition profession in content.Professions.Values)
                CheckProfession(content, profession);
            CheckBookPurchaseAndUse(content);
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Profession ranks 1–20 regression"));
    }

    private void CheckProfession(ContentSnapshot content, ProfessionDefinition profession)
    {
        StringName id = profession.ProfessionId;
        _test.Eq(profession.MaxRank, 20, $"{id}: production ceiling is 20.");
        _test.True(ProfessionRankProgressionTestFixture.GetGrowthPool(content, id).Count >= 20,
            $"{id}: at least twenty real obtainable book skills can trigger growth.");
        foreach (SkillDefinition skill in ProfessionRankProgressionTestFixture.GetGrowthPool(content, id).Take(20))
        {
            StringName bookId = SkillBookItemFactory.BuildItemIdForSkill(skill.SkillId);
            ItemDefinition book = content.Items[bookId];
            _test.True(book.IsSkillBook() && book.BuyPrice > 0 && book.GrantedSkillId == skill.SkillId,
                $"{id}: {skill.SkillId} has a positive-price production skill book.");
            bool introductory = skill.GrowthTier == "" && skill.MaxLevel <= 3
                && skill.AttributeGrowthProgress.Count == 0;
            _test.True(skill.GrowthTier != "" || introductory,
                $"{id}: only short skills without attribute growth use the introductory book price category.");
            StringName serviceId = skill.GrowthTier == "basic" || introductory ? "service_basic_supply"
                : skill.GrowthTier == "intermediate" ? "service_local_trade" : "service_city_market";
            _test.True(content.GameplayConfiguration.SettlementShopsByInteractionId[serviceId]
                .GuaranteedItems.Any(offer => offer.ItemId == bookId && offer.MinQuantity > 0),
                $"{id}: {skill.SkillId} has guaranteed supply at the appropriate settlement tier.");
        }
        for (int rank = 6; rank <= 20; rank++)
        {
            ProfessionRankRequirementDefinition requirement = profession.GetRankRequirement(rank);
            _test.True(requirement != null, $"{id}: rank {rank} is configured.");
            if (requirement == null) return;
            _test.Eq(requirement.RequiredTagRules.First(rule =>
                rule.SkillStateKind == TagRequirementSkillState.CoreQualified).Count, rank,
                $"{id}: rank {rank} advances the qualified-core count.");
        }

        var grantsBefore = new Dictionary<StringName, (int Level, int Mastery)>();
        var completed = ProfessionRankProgressionTestFixture.BuildMember(content, id, 20,
            (member, service, rank, selection) =>
            {
                grantsBefore.Clear();
                foreach (ProfessionGrantedSkillDefinition grant in profession.GetGrantedSkillsForRank(rank))
                {
                    UnitSkillProgress existing = member.progression.GetSkillProgress(grant.SkillId);
                    grantsBefore[grant.SkillId] = (existing?.skill_level ?? 0, existing?.total_mastery_earned ?? 0);
                    _test.True(content.Skills.ContainsKey(grant.SkillId), $"{id}: grant refers to existing skill.");
                }
                _test.Eq(member.progression.character_level, rank - 1,
                    $"{id}: rank {rank} begins from genuinely completed prior history.");
                _test.True(member.progression.HasValidPromotionHistory(), $"{id}: prior history is valid.");
                CheckRejectedIncompleteTrigger(content, member, id, rank, selection);
                if (rank is 8 or 12 or 16 or 20)
                    CheckRejectedMissingFullMastery(content, member, id, rank, selection);
            }, member => CheckPreviousGrants(member.progression, grantsBefore, id));
        CheckPreviousGrants(completed.progression, grantsBefore, id);
        UnitProgress progress = completed.progression;
        _test.Eq(progress.character_level, 20, $"{id}: twenty formal commits reach level 20.");
        _test.Eq(progress.GetProfessionProgress(id).rank, 20, $"{id}: actual profession rank reaches 20.");
        _test.Eq(progress.GetProfessionProgress(id).promotion_history.Count, 20, $"{id}: all ranks have records.");
        _test.Eq(progress.GetProfessionProgress(id).promotion_history.Select(record => record.growth_trigger_skill_id)
            .Distinct().Count(), 20, $"{id}: twenty unique triggers, without recycled skill IDs.");
        _test.Eq(progress.GetProfessionProgress(id).core_skill_ids.Count, 20, $"{id}: twenty assigned cores fit capacity.");
        _test.Eq(progress.ActiveCoreSkillIdsTyped.Count, 20, $"{id}: total core count fits character capacity.");
        _test.True(progress.HasValidPromotionHistory(), $"{id}: final history is valid.");
        using (var payload = progress.ToDictionary())
        {
            UnitProgress restored = UnitProgress.FromDictionary(payload);
            _test.True(restored?.HasValidPromotionHistory() == true, $"{id}: rank 20 survives strict save decoding.");
            _test.Eq(restored?.character_level ?? -1, 20, $"{id}: save round-trip retains level 20.");
        }
        var rules = new ProfessionRuleService();
        rules.Setup(progress, content.Skills, content.Professions);
        _test.False(rules.EvaluatePromotionPrerequisites(id, 21), $"{id}: next sequential rank is capped at 20.");
        _test.False(ProfessionRankProgressionTestFixture.CreateService(content, progress)
            .GetProfessionUpgradeCandidates().Any(choice => choice.CandidateProfessionIdsTyped.Contains(id)),
            $"{id}: capped profession exposes no further offer.");
        GD.Print($"[profession-rank-path] {id}: 20 commits, " +
                 $"pool={ProfessionRankProgressionTestFixture.GetGrowthPool(content, id).Count}, " +
                 $"mastery={progress.GetSortedSkillIdsTyped().Sum(skill => progress.GetSkillProgress(skill).total_mastery_earned)}, " +
                 $"hp={progress.unit_base_attributes.GetAttributeValue("hp_max")}");
    }

    private void CheckRejectedIncompleteTrigger(ContentSnapshot content, PartyMemberState member,
        StringName professionId, int rank, PromotionCommitRequest selection)
    {
        UnitProgress invalid = member.progression.DuplicateState();
        SkillDefinition definition = content.Skills[selection.GrowthTriggerSkillId];
        invalid.GetSkillProgress(selection.GrowthTriggerSkillId).skill_level =
            PromotionEligibilityRules.GetMilestoneLevel(definition, invalid) - 1;
        var service = ProfessionRankProgressionTestFixture.CreateService(content, invalid);
        int hp = invalid.unit_base_attributes.GetAttributeValue("hp_max");
        PreparedPromotion rejected = service.PreparePromotion(professionId, selection,
            CharacterHealthGrowthRules.ResolveContext(member, content.IdentityCatalog));
        _test.Eq(rejected.Failure, PromotionFailureKind.NotEligible,
            $"{professionId}: rank {rank} rejects a not-yet-trained trigger.");
        _test.True(rejected.Candidate == null, "Rejected promotion does not publish a partial candidate.");
        _test.Eq(invalid.character_level, rank - 1, "Rejected promotion preserves level.");
        _test.Eq(invalid.unit_base_attributes.GetAttributeValue("hp_max"), hp, "Rejected promotion preserves HP.");
        _test.False(invalid.HasUsedGrowthTrigger(selection.GrowthTriggerSkillId), "Rejection does not consume the skill.");
    }

    private void CheckRejectedMissingFullMastery(ContentSnapshot content, PartyMemberState member,
        StringName professionId, int rank, PromotionCommitRequest selection)
    {
        UnitProgress invalid = member.progression.DuplicateState();
        foreach (StringName skillId in invalid.GetProfessionProgress(professionId).core_skill_ids)
        {
            UnitSkillProgress skill = invalid.GetSkillProgress(skillId);
            int maximum = SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(content.Skills[skillId], skill, invalid);
            skill.skill_level = Math.Max(0, maximum - 1);
            _test.True(PromotionEligibilityRules.HasCoreQualification(content.Skills[skillId], skill, invalid),
                "Historical core qualification survives; this negative case isolates full mastery.");
        }
        var service = ProfessionRankProgressionTestFixture.CreateService(content, invalid);
        _test.False(service.PreparePromotion(professionId, selection,
            CharacterHealthGrowthRules.ResolveContext(member, content.IdentityCatalog)).Ok,
            $"{professionId}: rank {rank} requires deep training beyond qualification.");
        _test.False(service.GetProfessionUpgradeCandidates().Any(choice =>
            choice.CandidateProfessionIdsTyped.Contains(professionId)),
            $"{professionId}: insufficient deep training is excluded from offers too.");
    }

    private void CheckPreviousGrants(UnitProgress progress,
        IReadOnlyDictionary<StringName, (int Level, int Mastery)> expected, StringName professionId)
    {
        foreach (var pair in expected)
        {
            UnitSkillProgress skill = progress.GetSkillProgress(pair.Key);
            _test.True(skill?.is_learned == true, $"{professionId}: stage reward learns {pair.Key}.");
            if (skill == null) continue;
            _test.Eq(skill.skill_level, pair.Value.Level, "Granting an existing skill does not gift skill levels.");
            _test.Eq(skill.total_mastery_earned, pair.Value.Mastery, "Stage grant does not grant free mastery.");
        }
    }

    private void CheckBookPurchaseAndUse(ContentSnapshot content)
    {
        var member = new PartyMemberState
        {
            member_id = "profession_book_reader", display_name = "Book reader",
            progression = new UnitProgress { unit_id = "profession_book_reader" }, current_hp = 8,
        };
        member.progression.unit_base_attributes.custom_stats["storage_space"] = 10;
        var party = new PartyState
        {
            gold = 5000, active_member_ids = new StringNameList { member.member_id },
            leader_member_id = member.member_id, main_character_member_id = member.member_id,
        };
        party.SetMemberState(member);
        using var warehouse = new PartyWarehouseService();
        warehouse.Setup(party, content.Items);
        using var characters = new CharacterManagementModule();
        characters.setup(party, content.Skills, content.Professions, content.Achievements,
            content.Items, content.Quests, content.Traits, null, content.IdentityCatalog);
        var use = new PartyItemUseService();
        use.Setup(party, content.Items, content.Skills, warehouse, characters);
        using var shops = new SettlementShopService(content.GameplayConfiguration.SettlementShopsByInteractionId);
        try
        {
          foreach (SettlementShopDefinition shop in content.GameplayConfiguration.SettlementShops)
          {
            SettlementShopItemDefinition stock = shop.GuaranteedItems.FirstOrDefault(offer =>
                content.Items[offer.ItemId].Tags.Contains(new StringName("profession_training")));
            if (stock == null) continue;
            ItemDefinition book = content.Items[stock.ItemId];
            int goldBefore = party.GetGold();
            SettlementShopTradeResult purchase = shops.BuyTyped(shop.InteractionScriptId.ToString(),
                WorldMapSettlementStateData.CreateDefault(true), 0, content.Items, warehouse,
                party, book.ItemId, 1);
            _test.True(purchase.Success, $"{shop.ShopId}: production book purchase succeeds: {purchase.Message}");
            _test.Eq(party.GetGold(), goldBefore - book.GetBuyPrice(stock.PriceBasisPoints),
                "Book acquisition pays the actual positive price.");
            _test.Eq(warehouse.CountItem(book.ItemId), 1, "Purchase adds the book to the real warehouse.");
            var result = use.UseItemTyped(book.ItemId, member.member_id);
            _test.True(result.Success, $"{shop.ShopId}: purchased book can be used: {result.Reason}");
            _test.Eq(warehouse.CountItem(book.ItemId), 0, "Successful use consumes the purchased book.");
            UnitSkillProgress learned = party.GetMemberState(member.member_id).progression.GetSkillProgress(book.GrantedSkillId);
            _test.True(learned?.is_learned == true, "Warehouse use reaches formal learning.");
            _test.Eq(learned?.skill_level ?? -1, 0, "Buying a book does not grant free skill levels.");
            _test.Eq(learned?.total_mastery_earned ?? -1, 0, "Buying a book does not grant free mastery.");
            _test.Eq(party.GetMemberState(member.member_id).progression.character_level, 0,
                "Book acquisition does not skip promotion.");
          }
        }
        finally { use.Dispose(); }
    }
}
