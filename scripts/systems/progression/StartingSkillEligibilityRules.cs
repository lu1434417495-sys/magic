using System;
using System.Collections.Generic;
using Godot;

internal static class StartingSkillEligibilityRules
{
    private static readonly StringName TierBasic = "basic";
    private static readonly StringName TierIntermediate = "intermediate";
    private static readonly StringName TierAdvanced = "advanced";
    private static readonly StringName TierUltimate = "ultimate";

    private static readonly IReadOnlyDictionary<StringName, int> InitialLevelByTier =
        new Dictionary<StringName, int>
        {
            [TierBasic] = 3,
            [TierIntermediate] = 2,
            [TierAdvanced] = 1,
            [TierUltimate] = 0,
        };

    private static readonly string[] UltimateKeywords = { "终极", "大招" };
    private static readonly string[] AdvancedKeywords = { "高阶", "招牌", "大型召唤" };
    private static readonly string[] IntermediateKeywords = { "中段", "中后期" };
    private static readonly string[] BasicKeywords = { "基础", "低耗", "起手", "最小保障" };

    internal static bool IsEligible(
        SkillDefinition skillDefinition,
        UnitProgress progression,
        AttributeSnapshot attributes
    )
    {
        if (skillDefinition == null || skillDefinition.SkillId == "")
            return false;
        if (skillDefinition.LearnSourceKind != SkillLearnSourceKind.Book)
            return false;
        if (skillDefinition.UnlockModeKind == SkillUnlockMode.CompositeUpgrade)
            return false;
        if (
            skillDefinition.LearnRequirements.Count > 0
            || skillDefinition.KnowledgeRequirements.Count > 0
            || skillDefinition.SkillLevelRequirements.Count > 0
            || skillDefinition.AttributeRequirements.Count > 0
            || skillDefinition.AchievementRequirements.Count > 0
        )
        {
            return false;
        }

        int initialLevel = ResolveInitialLevel(skillDefinition, progression);
        CombatSkillDefinition combatProfile = skillDefinition.CombatProfile;
        if (combatProfile != null)
        {
            CombatSkillResourceCosts costs = BattleTargetSlotCostRules.Resolve(
                combatProfile,
                initialLevel,
                1
            );
            int availableActionPoints = attributes?.GetValue("action_points") ?? 0;
            int availableStamina = attributes?.GetValue("stamina_max") ?? 0;
            int availableAura = attributes?.GetValue("aura_max") ?? 0;
            if (costs.ApCost > Mathf.Max(availableActionPoints, 0))
                return false;
            if (costs.MpCost > RandomStartingSkillResourceSupportService.StandardMpSeed)
                return false;
            if (costs.StaminaCost > Mathf.Max(availableStamina, 0))
                return false;
            if (
                costs.AuraCost > 0
                && (
                    progression == null
                    || !progression.HasCombatResourceUnlocked(
                        CombatResourceIds.ToStringName(CombatResourceIdKind.Aura)
                    )
                    || costs.AuraCost > Mathf.Max(availableAura, 0)
                )
            )
                return false;
        }

        UnitSkillProgress learnedProgress = progression?.GetSkillProgress(
            skillDefinition.SkillId
        );
        return learnedProgress == null || !learnedProgress.is_learned;
    }

    internal static int ResolveInitialLevel(
        SkillDefinition skillDefinition,
        UnitProgress progression = null
    )
    {
        if (skillDefinition == null)
            return 0;
        int mappedLevel = InitialLevelByTier.TryGetValue(
            ResolveTier(skillDefinition),
            out int configuredLevel
        )
            ? configuredLevel
            : 0;
        int maxInitialLevel =
            skillDefinition.MaxLevel >= 0 ? Mathf.Max(skillDefinition.MaxLevel, 0) : 999;
        if (progression != null && skillDefinition.DynamicMaxLevelStatId != "")
        {
            int effectiveMax = SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(
                skillDefinition,
                null,
                progression
            );
            if (effectiveMax > 0)
                maxInitialLevel = Mathf.Min(maxInitialLevel, effectiveMax);
        }
        if (skillDefinition.NonCoreMaxLevel > 0)
            maxInitialLevel = Mathf.Min(maxInitialLevel, skillDefinition.NonCoreMaxLevel);
        return Mathf.Clamp(mappedLevel, 0, maxInitialLevel);
    }

    private static StringName ResolveTier(SkillDefinition skillDefinition)
    {
        if (skillDefinition == null)
            return TierBasic;

        string description = skillDefinition.Description ?? "";
        if (DescriptionContainsAnyKeyword(description, UltimateKeywords))
            return TierUltimate;
        if (DescriptionContainsAnyKeyword(description, AdvancedKeywords))
            return TierAdvanced;
        if (DescriptionContainsAnyKeyword(description, IntermediateKeywords))
            return TierIntermediate;
        if (DescriptionContainsAnyKeyword(description, BasicKeywords))
            return TierBasic;

        int tierScore = BuildTierScore(skillDefinition);
        if (tierScore >= 14)
            return TierUltimate;
        if (tierScore >= 9)
            return TierAdvanced;
        if (tierScore >= 6)
            return TierIntermediate;
        return TierBasic;
    }

    private static bool DescriptionContainsAnyKeyword(string description, string[] keywords)
    {
        foreach (string keyword in keywords)
        {
            if ((description ?? "").Contains(keyword, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static int BuildTierScore(SkillDefinition skillDefinition)
    {
        if (skillDefinition?.CombatProfile == null)
            return 0;

        CombatSkillDefinition combatProfile = skillDefinition.CombatProfile;
        CombatSkillResourceCosts costs = BattleTargetSlotCostRules.Resolve(combatProfile, 0, 1);
        int score = 0;
        score += costs.ApCost * 2;
        score += costs.MpCost;
        score += costs.StaminaCost;
        score += costs.AuraCost * 2;
        score += Mathf.Max(costs.CooldownTu / 5 - 1, 0);
        if (combatProfile.TargetModeKind == BattleTargetMode.Ground)
            score += 1;
        BattleAreaPattern areaPattern = BattleTypedNames.ToAreaPattern(combatProfile.AreaPattern);
        if (areaPattern != BattleAreaPattern.Unknown && areaPattern != BattleAreaPattern.Single)
            score += 1;
        if (skillDefinition.HasTag("aoe"))
            score += 1;
        if (skillDefinition.HasTag("finisher"))
            score += 2;
        if (skillDefinition.UnlockModeKind == SkillUnlockMode.CompositeUpgrade)
            score += 2;
        return score;
    }
}
