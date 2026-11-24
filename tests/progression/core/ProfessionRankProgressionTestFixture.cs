using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Production-content reachability fixture. Learning and training are accelerated;
/// every rank, growth reward and history record comes from PreparePromotion.
/// This is not a measurement of book acquisition or natural training time.
/// </summary>
internal static class ProfessionRankProgressionTestFixture
{
    internal static PartyMemberState BuildMember(ContentSnapshot content, StringName professionId, int targetRank,
        Action<PartyMemberState, ProgressionService, int, PromotionCommitRequest> beforePromotion = null,
        Action<PartyMemberState> afterPromotion = null,
        Func<PartyMemberState, PromotionCommitRequest, CharacterProgressionDelta> commitPromotion = null)
    {
        if (targetRank < 0 || targetRank > content.Professions[professionId].MaxRank)
            throw new ArgumentOutOfRangeException(nameof(targetRank));
        var member = new PartyMemberState
        {
            member_id = $"profession_path_{professionId}",
            display_name = $"{professionId} progression fixture",
            progression = new UnitProgress
            {
                unit_id = $"profession_path_{professionId}",
                display_name = $"{professionId} progression fixture",
            },
        };
        member.SetIdentity("human", content.Races["human"].DefaultSubraceId);
        foreach (StringName attribute in new StringName[]
                 { "strength", "agility", "constitution", "intelligence", "perception", "willpower" })
            member.progression.unit_base_attributes.SetAttributeValue(attribute, 10);
        member.progression.unit_base_attributes.SetAttributeValue("hp_max", content.Races["human"].HitDieSides);
        member.current_hp = content.Races["human"].HitDieSides;
        var skills = GetProgressionPath(content, professionId).ToArray();
        if (skills.Length < 20)
            throw new InvalidOperationException($"{professionId} has only {skills.Length} accessible book triggers.");

        var service = CreateService(content, member.progression);
        int initialQualifiers = content.Professions[professionId].UnlockRequirement.RequiredTagRules
            .Where(rule => rule.SelectionRoleKind == TagRequirementSelectionRole.Qualifier)
            .Select(rule => rule.Count).DefaultIfEmpty(1).Max();
        foreach (SkillDefinition skill in skills.Take(targetRank == 0 ? 0 : initialQualifiers))
            if (!service.LearnSkill(skill.SkillId))
                throw new InvalidOperationException($"Cannot learn {skill.SkillId} for {professionId}.");

        for (int rank = 1; rank <= targetRank; rank++)
        {
            service = CreateService(content, member.progression);
            SkillDefinition trigger = skills[rank - 1];
            if (member.progression.GetSkillProgress(trigger.SkillId)?.is_learned != true
                && !service.LearnSkill(trigger.SkillId))
                throw new InvalidOperationException($"Cannot learn rank {rank} trigger {trigger.SkillId}.");
            TrainToLevel(service, member.progression, trigger,
                PromotionEligibilityRules.GetMilestoneLevel(trigger, member.progression));
            TrainRequiredCoreMax(content, member.progression, service, professionId, rank, trigger.SkillId);

            PendingProfessionChoice offer = service.GetProfessionUpgradeCandidates().FirstOrDefault(choice =>
                choice.CandidateProfessionIdsTyped.Contains(professionId)
                && choice.DefaultSelection.GrowthTriggerSkillId == trigger.SkillId);
            if (offer == null)
                throw new InvalidOperationException($"No legal {professionId} rank {rank} offer using {trigger.SkillId}.");
            beforePromotion?.Invoke(member, service, rank, offer.DefaultSelection);
            if (commitPromotion != null)
            {
                CharacterProgressionDelta delta = commitPromotion(member, offer.DefaultSelection);
                if (delta?.PromotionFailure != PromotionFailureKind.None
                    || member.progression.GetProfessionProgress(professionId)?.rank != rank)
                    throw new InvalidOperationException($"{professionId} rank {rank}: formal commit failed ({delta?.PromotionFailure}).");
            }
            else
            {
                PreparedPromotion prepared = service.PreparePromotion(professionId, offer.DefaultSelection,
                    CharacterHealthGrowthRules.ResolveContext(member, content.IdentityCatalog));
                if (!prepared.Ok)
                    throw new InvalidOperationException($"{professionId} rank {rank}: {prepared.Failure}.");
                member.progression = prepared.Candidate;
                member.current_hp = member.progression.unit_base_attributes.GetAttributeValue("hp_max");
            }
            afterPromotion?.Invoke(member);
        }
        return member;
    }

    internal static UnitProgress Build(ContentSnapshot content, StringName professionId, int targetRank) =>
        BuildMember(content, professionId, targetRank).progression;

    internal static ProgressionService CreateService(ContentSnapshot content, UnitProgress progress)
    {
        var service = new ProgressionService();
        service.SetupDefinitions(progress, content.Skills, content.Professions);
        return service;
    }

    internal static IReadOnlyList<SkillDefinition> GetGrowthPool(ContentSnapshot content, StringName professionId)
    {
        StringName tag = content.Professions[professionId].UnlockRequirement.RequiredTagRules
            .First(rule => rule.SelectionRoleKind == TagRequirementSelectionRole.AssignedCore).Tag;
        return content.Skills.Values.Where(skill => skill.HasTag(tag)
                && skill.LearnSourceKind == SkillLearnSourceKind.Book
                && !skill.HasTag("equipment")
                && SkillProfessionPromotionRules.CanTriggerProfessionPromotion(skill)
                && skill.LearnRequirements.Count == 0 && skill.KnowledgeRequirements.Count == 0
                && skill.SkillLevelRequirements.Count == 0 && skill.AttributeRequirements.Count == 0
                && skill.AchievementRequirements.Count == 0
                && HasPurchasableBook(content, skill.SkillId))
            .OrderBy(skill => MilestoneMasteryCost(skill))
            .ThenBy(skill => skill.SkillId.ToString(), StringComparer.Ordinal).ToArray();
    }

    internal static IReadOnlyList<SkillDefinition> GetProgressionPath(ContentSnapshot content, StringName professionId)
    {
        var skills = GetGrowthPool(content, professionId).Take(20).ToArray();
        if (skills.Length == 20 && content.Professions[professionId].RankRequirements
            .Any(requirement => requirement.RequiredTagRules.Any(rule => rule.RequirePreviousProfessionPromotion)))
        {
            // This representative route brings the sixth/eighth trainable old cores forward.
            (skills[14], skills[17]) = (skills[17], skills[14]);
            (skills[16], skills[19]) = (skills[19], skills[16]);
        }
        return skills;
    }

    internal static bool HasPurchasableBook(ContentSnapshot content, StringName skillId)
    {
        StringName bookId = SkillBookItemFactory.BuildItemIdForSkill(skillId);
        return content.Items.TryGetValue(bookId, out ItemDefinition book)
            && book.BuyPrice > 0 && book.GrantedSkillId == skillId
            && content.GameplayConfiguration.SettlementShops.Any(shop =>
                shop.GuaranteedItems.Any(offer => offer.ItemId == bookId && offer.MinQuantity > 0));
    }

    internal static int MilestoneMasteryCost(SkillDefinition skill)
    {
        int milestone = skill.NonCoreMaxLevel > 0 ? Math.Min(skill.MaxLevel, skill.NonCoreMaxLevel) : skill.MaxLevel;
        return Enumerable.Range(0, milestone).Sum(skill.GetMasteryRequiredForLevel);
    }

    private static void TrainRequiredCoreMax(ContentSnapshot content, UnitProgress progress,
        ProgressionService service, StringName professionId, int rank, StringName triggerId)
    {
        ProfessionRankRequirementDefinition requirement = content.Professions[professionId].GetRankRequirement(rank);
        if (requirement == null) return;
        var rules = new ProfessionRuleService();
        rules.Setup(progress, content.Skills, content.Professions);
        StringName[] projected = { triggerId };
        foreach (TagRequirementDefinition rule in requirement.RequiredTagRules
                     .Where(value => value.SkillStateKind == TagRequirementSkillState.CoreMax))
        {
            int MatchingCount() => progress.GetSortedSkillIdsTyped().Count(id =>
                rules.SkillMatchesTagRequirement(id, professionId, rule, false, projected));
            var supports = progress.GetProfessionProgress(professionId)?.core_skill_ids
                .Select(id => content.Skills[id])
                .OrderBy(skill => RemainingCost(skill, progress))
                .ThenBy(skill => skill.SkillId.ToString(), StringComparer.Ordinal).ToArray()
                ?? Array.Empty<SkillDefinition>();
            foreach (SkillDefinition support in supports)
            {
                if (MatchingCount() >= rule.Count) break;
                if (!support.HasTag(rule.Tag)) continue;
                if (SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(support,
                    progress.GetSkillProgress(support.SkillId), progress) < rule.MinSkillLevel)
                    continue;
                TrainToLevel(service, progress, support,
                    SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(support,
                        progress.GetSkillProgress(support.SkillId), progress));
            }
            if (MatchingCount() < rule.Count)
                throw new InvalidOperationException($"{professionId} rank {rank} cannot reach {rule.Count} current-cap cores.");
        }
    }

    private static int RemainingCost(SkillDefinition skill, UnitProgress progress)
    {
        UnitSkillProgress learned = progress.GetSkillProgress(skill.SkillId);
        int maximum = SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(skill, learned, progress);
        return Enumerable.Range(learned.skill_level, Math.Max(0, maximum - learned.skill_level))
            .Sum(skill.GetMasteryRequiredForLevel) - learned.current_mastery;
    }

    internal static void TrainToLevel(ProgressionService service, UnitProgress progress,
        SkillDefinition skill, int targetLevel)
    {
        UnitSkillProgress learned = progress.GetSkillProgress(skill.SkillId);
        int needed = Enumerable.Range(learned.skill_level, Math.Max(0, targetLevel - learned.skill_level))
            .Sum(skill.GetMasteryRequiredForLevel) - learned.current_mastery;
        if (needed <= 0) return;
        StringName source = skill.MasterySources.Count == 0 || skill.MasterySources.Contains(new StringName("training"))
            ? new StringName("training") : skill.MasterySources[0];
        int points = (needed + skill.MasteryUnitScale - 1) / skill.MasteryUnitScale;
        if (!service.GrantSkillMastery(skill.SkillId, points, source)
            || progress.GetSkillProgress(skill.SkillId).skill_level < targetLevel)
            throw new InvalidOperationException($"Cannot train {skill.SkillId} to level {targetLevel} via {source}.");
    }
}
