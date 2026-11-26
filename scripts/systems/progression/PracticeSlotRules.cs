// scripts/systems/progression/PracticeSlotRules.cs
#nullable enable
using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct HarmonyEvaluationResult(
    int Tier,
    bool IsSkewedFallback,
    PrimalAspectKind PrimalAspect
);

internal static class PracticeSlotRules
{
    private static readonly StringName DyingSparkAffixId = "af_dying_spark";

    internal static bool ValidateSlotOverride(
        PracticeMethodDefinition method,
        int methodTier,
        int currentMethodLevel,
        PracticeMethodState methodState,
        IReadOnlySet<StringName> comprehendedAffixIds,
        IReadOnlyDictionary<StringName, PracticeAffixDefinition> affixCatalog,
        PracticeGrowthResource methodResource,
        int slotIndex,
        StringName overrideAffixId,
        out string errorCode
    )
    {
        errorCode = string.Empty;
        int slotCount = methodTier + 1;
        if (slotIndex < 0 || slotIndex >= slotCount)
        {
            errorCode = "practice_slot_out_of_range";
            return false;
        }
        if (slotIndex == 0)
        {
            errorCode = "practice_slot_zero_locked";
            return false;
        }
        if (currentMethodLevel < method.UnlockLevels[slotIndex])
        {
            errorCode = "practice_slot_level_locked";
            return false;
        }
        if (overrideAffixId != "")
        {
            if (!comprehendedAffixIds.Contains(overrideAffixId))
            {
                errorCode = "practice_affix_not_comprehended";
                return false;
            }
            if (!affixCatalog.TryGetValue(overrideAffixId, out PracticeAffixDefinition? affix) || affix == null)
            {
                errorCode = "practice_affix_unknown";
                return false;
            }
            bool matchesTrack = affix.Track == PracticeAffixTrackKind.Dual
                || methodResource == PracticeGrowthResource.Mp && affix.Track == PracticeAffixTrackKind.Mp
                || methodResource == PracticeGrowthResource.Aura && affix.Track == PracticeAffixTrackKind.Aura;
            if (!matchesTrack)
            {
                errorCode = "practice_affix_track_mismatch";
                return false;
            }
            if (affix.Tier == PracticeAffixTierKind.Keystone)
            {
                bool isUltimateFourthSlot = methodTier == 3 && slotIndex == 3;
                bool isDyingSparkPermit = overrideAffixId == DyingSparkAffixId && methodTier >= 1 && slotIndex == 1;
                if (!isUltimateFourthSlot && !isDyingSparkPermit)
                {
                    errorCode = "practice_keystone_requires_ultimate_slot4";
                    return false;
                }
            }
            else if ((int)affix.Tier > slotIndex)
            {
                errorCode = "practice_affix_exceeds_slot_tier";
                return false;
            }
        }
        var seen = new HashSet<StringName>();
        for (int i = 0; i < slotCount; i++)
        {
            StringName candidate = i == slotIndex
                ? (overrideAffixId != "" ? overrideAffixId : method.DefaultSlotAffixIds[i])
                : methodState.ResolveSlotAffix(method, i);
            if (candidate != "" && !seen.Add(candidate))
            {
                errorCode = "practice_duplicate_affix_in_method";
                return false;
            }
        }
        return true;
    }

    internal static int ImprintMaxLevelAffixes(
        PracticeMethodDefinition method,
        int methodTier,
        ISet<StringName> comprehendedAffixIds
    )
    {
        int added = 0;
        if (methodTier == 0)
        {
            if (method.DefaultSlotAffixIds.Count > 0
                && method.DefaultSlotAffixIds[0] != ""
                && comprehendedAffixIds.Add(method.DefaultSlotAffixIds[0]))
            {
                added++;
            }
            return added;
        }
        for (int slot = 1; slot < method.DefaultSlotAffixIds.Count; slot++)
        {
            if (method.DefaultSlotAffixIds[slot] != "" && comprehendedAffixIds.Add(method.DefaultSlotAffixIds[slot]))
                added++;
        }
        return added;
    }

    internal static void AppendActiveTrackAffixes(
        PracticeMethodDefinition method,
        int methodLevel,
        bool isAttuning,
        PracticeMethodState? methodState,
        IReadOnlyDictionary<StringName, PracticeAffixDefinition> affixCatalog,
        ref ulong effectiveMask,
        ICollection<StringName>? orderedIdsOut = null
    )
    {
        int maxSlot = isAttuning ? 1 : method.DefaultSlotAffixIds.Count;
        for (int slot = 0; slot < maxSlot; slot++)
        {
            if (methodLevel < method.UnlockLevels[slot]) continue;
            StringName resolved = slot == 0 || methodState == null
                ? method.DefaultSlotAffixIds[slot]
                : methodState.ResolveSlotAffix(method, slot);
            if (resolved == "" || !affixCatalog.TryGetValue(resolved, out PracticeAffixDefinition? definition)) continue;
            if ((effectiveMask & definition.BitMask) == 0)
            {
                effectiveMask |= definition.BitMask;
                orderedIdsOut?.Add(resolved);
            }
        }
    }

    internal static HarmonyEvaluationResult EvaluateHarmonyResonance(
        HarmonyResonanceDefinition resonanceDef,
        StringName activeMpMethodId,
        int mpMethodTier,
        int mpMethodLevel,
        int baseMpCapacity,
        int mpThreshold,
        bool mpAttuning,
        StringName activeAuraMethodId,
        int auraMethodTier,
        int auraMethodLevel,
        int baseAuraCapacity,
        int auraThreshold,
        bool auraAttuning
    )
    {
        if (activeMpMethodId == "" || activeAuraMethodId == "" || mpAttuning || auraAttuning)
            return new(0, false, PrimalAspectKind.None);
        int cap = resonanceDef.ResolveQualifiedGateTier(
            baseMpCapacity, baseAuraCapacity,
            mpMethodTier, mpMethodLevel,
            auraMethodTier, auraMethodLevel
        );
        if (cap <= 0) return new(0, false, PrimalAspectKind.None);
        double mpRatio = (double)baseMpCapacity / Math.Max(1, mpThreshold);
        double auraRatio = (double)baseAuraCapacity / Math.Max(1, auraThreshold);
        int balancePermil = (int)Math.Round(
            1000.0 * Math.Min(mpRatio, auraRatio) / Math.Max(.0001, Math.Max(mpRatio, auraRatio)),
            MidpointRounding.AwayFromZero
        );
        int tier = 0;
        for (int candidate = cap; candidate >= 1; candidate--)
        {
            if (balancePermil >= resonanceDef.GetMinBalancePermilForTier(candidate))
            {
                tier = candidate;
                break;
            }
        }
        bool skewed = tier < cap;
        if (tier == 0)
        {
            tier = 1;
            skewed = true;
        }
        PrimalAspectKind aspect = tier >= 4
            ? resonanceDef.ResolvePrimalAspect(activeMpMethodId, activeAuraMethodId)
            : PrimalAspectKind.None;
        return new(tier, skewed, aspect);
    }
}
