using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class CharacterManagementModule : IPartyManagementViewQuery
{
    PartyManagementMemberView IPartyManagementViewQuery.CaptureMemberView(
        StringName memberId,
        PartyMemberState detachedMember,
        int worldStep,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings
    )
    {
        EquipmentState equipment = detachedMember.equipment_state;
        AttributeSnapshot effective = GetMemberAttributeSnapshotForEquipmentView(memberId, equipment);

        BattleEffectiveTraitProjection traits = BattleEffectiveTraitProjection.Empty;
        GearSetEvaluationSnapshot gear;
        if (_character_trait_service != null && memberId != "")
        {
            EffectiveTraitSet set = _character_trait_service.BuildEffectiveTraits(memberId, equipment, out gear);
            traits = new BattleEffectiveTraitProjection(set.ToBattleEffectiveInstances());
        }
        else
            gear = EvaluateGearSets(memberId, equipment);

        IReadOnlyList<GearSetGrantedActionSummary> gearSetGrantedActions =
            equipmentAbilityBindings != null && equipmentAbilityBindings.Count > 0
                ? GearSetGrantedActionProjection.Build(
                    gear,
                    equipment,
                    equipmentAbilityBindings,
                    _trait_def_index,
                    _item_def_view,
                    _skill_definition_index,
                    worldStep >= 0 ? worldStep : 0
                )
                : Array.Empty<GearSetGrantedActionSummary>();

        GDictionary identity = GetIdentitySummaryForMember(memberId)?.Duplicate(true) ?? new GDictionary();
        IReadOnlyList<PendingProfessionChoice> promotionOffers = GetPromotionOffers(memberId);
        int offers = promotionOffers.Count;
        PracticeTrackSnapshot mp = null, aura = null;
        PartyMemberState member = GetMemberState(memberId);
        if (member?.progression != null && _practice_definitions != null)
        {
            AttributeSnapshot permanent = GetPermanentPracticeAttributes(memberId);
            PracticeGrowthService service = _build_practice_growth_service();
            mp = service.Describe(member, PracticeGrowthResource.Mp, permanent, effective);
            aura = service.Describe(member, PracticeGrowthResource.Aura, permanent, effective);
        }

        IReadOnlyList<PartyPromotionReadyProfessionSnapshot> promotionReadyProfessions =
            BuildPromotionReadyProfessions(member, detachedMember, promotionOffers);

        return new PartyManagementMemberView(detachedMember, effective,
            traits.GetInstancesReadView(), gear, identity, offers, mp, aura, gearSetGrantedActions,
            promotionReadyProfessions);
    }

    private sealed class PromotionReadyProfessionAccumulator
    {
        public int TargetRank { get; }
        public int OfferCount { get; set; }
        public HashSet<StringName> SeenTriggerSkillIds { get; } = new();
        public List<PartyPromotionTriggerPreview> TriggerOptions { get; } = new();

        public PromotionReadyProfessionAccumulator(int targetRank)
        {
            TargetRank = targetRank;
        }
    }

    private IReadOnlyList<PartyPromotionReadyProfessionSnapshot> BuildPromotionReadyProfessions(
        PartyMemberState member,
        PartyMemberState detachedMember,
        IReadOnlyList<PendingProfessionChoice> promotionOffers
    )
    {
        if (promotionOffers == null || promotionOffers.Count == 0)
            return Array.Empty<PartyPromotionReadyProfessionSnapshot>();

        int racialHitDieCount = 0;
        int racialHitDieSides = 0;
        PartyMemberState healthSource = member ?? detachedMember;
        if (
            healthSource != null
            && CharacterHealthGrowthRules.TryResolveContext(
                healthSource,
                _progression_identity_catalog,
                out CharacterHealthGrowthContext health
            )
        )
        {
            racialHitDieCount = health.RacialHitDieCount;
            racialHitDieSides = health.RacialHitDieSides;
        }

        var orderedProfessionIds = new List<StringName>();
        var groups = new Dictionary<StringName, PromotionReadyProfessionAccumulator>();
        UnitProgress progression = detachedMember?.progression;

        foreach (PendingProfessionChoice offer in promotionOffers)
        {
            if (offer?.DefaultSelection?.IsWellFormed != true)
                continue;

            PromotionCommitRequest selection = offer.DefaultSelection;
            IReadOnlyList<StringName> candidateProfessions = offer.CandidateProfessionIdsTyped;
            if (candidateProfessions == null || candidateProfessions.Count == 0)
                continue;

            foreach (StringName professionId in candidateProfessions)
            {
                if (professionId is null || professionId == "")
                    continue;
                if (
                    !offer.TryGetTargetRank(professionId, out int targetRank)
                    || targetRank <= 0
                    || selection.TargetRank != targetRank
                )
                {
                    continue;
                }

                if (!groups.TryGetValue(professionId, out PromotionReadyProfessionAccumulator group))
                {
                    group = new PromotionReadyProfessionAccumulator(targetRank);
                    groups[professionId] = group;
                    orderedProfessionIds.Add(professionId);
                }

                group.OfferCount++;

                StringName triggerSkillId = selection.GrowthTriggerSkillId;
                if (
                    triggerSkillId is not null
                    && triggerSkillId != ""
                    && group.SeenTriggerSkillIds.Add(triggerSkillId)
                )
                {
                    SkillDefinition triggerSkillDef = null;
                    if (_skill_definition_index != null)
                        _skill_definition_index.TryGetValue(triggerSkillId, out triggerSkillDef);

                    string triggerDisplayName =
                        triggerSkillDef != null && !string.IsNullOrWhiteSpace(triggerSkillDef.DisplayName)
                            ? triggerSkillDef.DisplayName
                            : triggerSkillId.ToString();

                    int triggerSkillLevel;
                    int triggerMilestoneLevel;
                    PromotionRequirementProgress reqProgress = offer.RequirementProgress;
                    if (
                        reqProgress != null
                        && reqProgress.TargetRank == targetRank
                        && reqProgress.TriggerSkillId == triggerSkillId
                    )
                    {
                        triggerSkillLevel = reqProgress.TriggerLevel;
                        triggerMilestoneLevel = reqProgress.TriggerMilestoneLevel;
                    }
                    else
                    {
                        triggerSkillLevel = progression?.GetSkillProgress(triggerSkillId)?.skill_level ?? 0;
                        triggerMilestoneLevel = triggerSkillDef != null
                            ? PromotionEligibilityRules.GetMilestoneLevel(triggerSkillDef, progression)
                            : 0;
                    }

                    group.TriggerOptions.Add(
                        new PartyPromotionTriggerPreview(
                            triggerSkillId,
                            triggerDisplayName,
                            triggerSkillLevel,
                            triggerMilestoneLevel,
                            CopyDetachedStringNames(selection.AssignedCoreSkillIds),
                            CopyDetachedStringNames(selection.QualifierSkillIds)
                        )
                    );
                }
            }
        }

        if (orderedProfessionIds.Count == 0)
            return Array.Empty<PartyPromotionReadyProfessionSnapshot>();

        var snapshots = new PartyPromotionReadyProfessionSnapshot[orderedProfessionIds.Count];
        for (int index = 0; index < orderedProfessionIds.Count; index++)
        {
            StringName professionId = orderedProfessionIds[index];
            PromotionReadyProfessionAccumulator group = groups[professionId];
            ProfessionDefinition professionDef = null;
            if (_profession_def_index != null)
                _profession_def_index.TryGetValue(professionId, out professionDef);

            int currentRank = progression?.GetProfessionProgress(professionId)?.rank ?? 0;
            string displayName =
                professionDef != null && !string.IsNullOrWhiteSpace(professionDef.DisplayName)
                    ? professionDef.DisplayName
                    : professionId.ToString();
            string description = professionDef?.Description ?? "";
            int maxRank = professionDef?.MaxRank ?? 0;
            int hitDieSides = professionDef?.HitDieSides ?? 0;
            StringName babProgression = professionDef?.BabProgression ?? (StringName)"";

            snapshots[index] = new PartyPromotionReadyProfessionSnapshot(
                professionId,
                displayName,
                description,
                currentRank,
                group.TargetRank,
                maxRank,
                hitDieSides,
                babProgression,
                group.OfferCount,
                group.TriggerOptions.Count == 0
                    ? Array.Empty<PartyPromotionTriggerPreview>()
                    : Array.AsReadOnly(group.TriggerOptions.ToArray()),
                BuildNextRankGrantedSkillIds(professionDef, group.TargetRank),
                BuildNextRankFeatureSummaries(professionDef, currentRank, group.TargetRank),
                racialHitDieCount,
                racialHitDieSides
            );
        }

        return Array.AsReadOnly(snapshots);
    }

    private static IReadOnlyList<StringName> CopyDetachedStringNames(IReadOnlyList<StringName> source)
    {
        if (source == null || source.Count == 0)
            return Array.Empty<StringName>();

        var copied = new List<StringName>(source.Count);
        foreach (StringName id in source)
        {
            if (id is not null && id != "")
                copied.Add(id);
        }

        return copied.Count == 0
            ? Array.Empty<StringName>()
            : Array.AsReadOnly(copied.ToArray());
    }

    private static IReadOnlyList<StringName> BuildNextRankGrantedSkillIds(
        ProfessionDefinition professionDef,
        int targetRank
    )
    {
        if (professionDef == null || targetRank <= 0)
            return Array.Empty<StringName>();

        IReadOnlyList<ProfessionGrantedSkillDefinition> grantedSkills =
            professionDef.GetGrantedSkillsForRank(targetRank);
        if (grantedSkills == null || grantedSkills.Count == 0)
            return Array.Empty<StringName>();

        var result = new List<StringName>(grantedSkills.Count);
        var seen = new HashSet<StringName>();
        foreach (ProfessionGrantedSkillDefinition grantedSkill in grantedSkills)
        {
            if (grantedSkill == null || grantedSkill.SkillId is null || grantedSkill.SkillId == "")
                continue;
            if (seen.Add(grantedSkill.SkillId))
                result.Add(grantedSkill.SkillId);
        }

        return result.Count == 0
            ? Array.Empty<StringName>()
            : Array.AsReadOnly(result.ToArray());
    }

    private static IReadOnlyList<string> BuildNextRankFeatureSummaries(
        ProfessionDefinition professionDef,
        int currentRank,
        int targetRank
    )
    {
        if (
            professionDef == null
            || targetRank <= 0
            || professionDef.RankFeatures == null
            || professionDef.RankFeatures.Count == 0
        )
        {
            return Array.Empty<string>();
        }

        int clampedTargetRank = professionDef.MaxRank > 0
            ? Math.Min(targetRank, professionDef.MaxRank)
            : targetRank;
        int clampedCurrentRank = currentRank > 0
            ? (professionDef.MaxRank > 0 ? Math.Min(currentRank, professionDef.MaxRank) : currentRank)
            : 0;

        var summaries = new List<string>();
        foreach (ProfessionRankFeatureDefinition feature in professionDef.RankFeatures)
        {
            if (feature == null)
                continue;

            ProfessionFeatureEffect nextEffect = feature.Resolve(clampedTargetRank);
            if (nextEffect == null)
                continue;
            if (
                nextEffect is ProfessionAttributeBonusEffect attrBonus
                && attrBonus.HpMax == 0
                && attrBonus.StaminaMax == 0
            )
            {
                continue;
            }

            ProfessionFeatureEffect currentEffect = clampedCurrentRank > 0
                ? feature.Resolve(clampedCurrentRank)
                : null;
            if (currentEffect != null && AreFeatureEffectsEquivalent(currentEffect, nextEffect))
                continue;

            string displayName = feature.DisplayName ?? "";
            string effectText = ProfessionRankFeatureDisplayText.DescribeEffect(nextEffect);
            string summary = !string.IsNullOrEmpty(effectText)
                ? (!string.IsNullOrEmpty(displayName) ? $"{displayName}：{effectText}" : effectText)
                : displayName;
            if (!string.IsNullOrEmpty(summary))
                summaries.Add(summary);
        }

        return summaries.Count == 0
            ? Array.Empty<string>()
            : Array.AsReadOnly(summaries.ToArray());
    }

    private static bool AreFeatureEffectsEquivalent(
        ProfessionFeatureEffect left,
        ProfessionFeatureEffect right
    )
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left == null || right == null)
            return false;
        if (left.Equals(right))
            return true;
        if (left is ProfessionSaveBonusEffect leftSave && right is ProfessionSaveBonusEffect rightSave)
        {
            if (leftSave.Bonus != rightSave.Bonus || leftSave.SaveTags.Count != rightSave.SaveTags.Count)
                return false;
            for (int index = 0; index < leftSave.SaveTags.Count; index++)
            {
                if (leftSave.SaveTags[index] != rightSave.SaveTags[index])
                    return false;
            }
            return true;
        }
        return false;
    }
}
