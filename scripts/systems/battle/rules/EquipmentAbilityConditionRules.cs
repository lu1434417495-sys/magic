using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// How a condition group with a non-empty mode other than <c>all</c>/<c>any</c>
/// combines. Reaction and availability historically differ here; stage 3a of
/// docs/proposals/battle/equipment_ability/dispatch_fact_consolidation.md rejects
/// unknown modes at publish time and retires this distinction.
/// </summary>
internal enum EquipmentConditionUnknownModePolicy
{
    /// <summary>Reaction evaluation: the group fails without reading its leaves or applying negate.</summary>
    FailGroup,
    /// <summary>Granted availability and weapon-profile overlays: the group combines as <c>all</c>.</summary>
    CombineAsAll,
}

/// <summary>
/// Leaf evaluation supplied by one condition domain. Each domain resolves its own
/// subjects, facts and dependencies; a leaf it does not support returns false.
/// </summary>
internal interface IEquipmentConditionLeafEvaluator
{
    bool CompareFact(CompareFactConditionPayloadDefinition payload);
    bool HasStatus(HasStatusConditionPayloadDefinition payload);
    bool HasEquipmentTag(HasEquipmentTagConditionPayloadDefinition payload);
}

/// <summary>
/// Single owner of the equipment-ability condition tree walk and of the pure
/// comparisons and arithmetic every condition domain computes the same way.
/// Fact acquisition stays in the domain adapters (reaction evaluator, granted
/// availability, weapon-profile overlay); this type never reads battle state.
/// </summary>
internal static class EquipmentAbilityConditionRules
{
    internal static readonly StringName ConditionKindCompareFact = "compare_fact";
    internal static readonly StringName ConditionKindHasStatus = "has_status";
    internal static readonly StringName ConditionKindHasEquipmentTag = "has_equipment_tag";

    /// <summary>
    /// Evaluates a condition group. A null group passes. Conditions are evaluated
    /// before child groups and every leaf and child is evaluated without
    /// short-circuiting, so reads happen in authored order. An empty group
    /// (including an empty <c>any</c>) passes before negate is applied.
    /// </summary>
    internal static bool GroupPasses<TLeaf>(
        EquipmentConditionGroupDefinition group,
        EquipmentConditionUnknownModePolicy unknownModePolicy,
        ref TLeaf leaf
    )
        where TLeaf : struct, IEquipmentConditionLeafEvaluator
    {
        if (group == null)
            return true;
        if (
            unknownModePolicy == EquipmentConditionUnknownModePolicy.FailGroup
            && group.Mode != ""
            && group.Mode != "all"
            && group.Mode != "any"
        )
        {
            return false;
        }
        bool anyMode = group.Mode == "any";
        bool sawAny = false;
        bool passed = !anyMode;

        foreach (
            EquipmentAbilityConditionDefinition condition in group.Conditions
                ?? Array.Empty<EquipmentAbilityConditionDefinition>()
        )
        {
            sawAny = true;
            bool conditionPassed = LeafPasses(condition, ref leaf);
            passed = anyMode ? passed || conditionPassed : passed && conditionPassed;
        }
        foreach (
            EquipmentConditionGroupDefinition child in group.Groups
                ?? Array.Empty<EquipmentConditionGroupDefinition>()
        )
        {
            sawAny = true;
            bool childPassed = GroupPasses(child, unknownModePolicy, ref leaf);
            passed = anyMode ? passed || childPassed : passed && childPassed;
        }
        if (!sawAny)
            passed = true;
        return group.Negate ? !passed : passed;
    }

    private static bool LeafPasses<TLeaf>(
        EquipmentAbilityConditionDefinition condition,
        ref TLeaf leaf
    )
        where TLeaf : struct, IEquipmentConditionLeafEvaluator
    {
        if (condition == null)
            return false;
        if (
            condition.Kind == ConditionKindHasEquipmentTag
            && condition.PayloadDefinition
                is HasEquipmentTagConditionPayloadDefinition equipmentPayload
        )
        {
            return leaf.HasEquipmentTag(equipmentPayload);
        }
        if (
            condition.Kind == ConditionKindHasStatus
            && condition.PayloadDefinition is HasStatusConditionPayloadDefinition statusPayload
        )
        {
            return leaf.HasStatus(statusPayload);
        }
        if (
            condition.Kind == ConditionKindCompareFact
            && condition.PayloadDefinition is CompareFactConditionPayloadDefinition comparePayload
        )
        {
            return leaf.CompareFact(comparePayload);
        }
        return false;
    }

    /// <summary>
    /// True when any <c>compare_fact</c> leaf in the tree reads <paramref name="factId"/>
    /// on either side. Structural only; it does not evaluate the tree.
    /// </summary>
    internal static bool GroupReferencesFact(
        EquipmentConditionGroupDefinition group,
        StringName factId
    )
    {
        factId = ProgressionDataUtils.to_string_name(factId);
        if (group == null || factId == "")
            return false;
        foreach (
            EquipmentAbilityConditionDefinition condition
            in group.Conditions ?? Array.Empty<EquipmentAbilityConditionDefinition>()
        )
        {
            if (
                condition?.Kind == ConditionKindCompareFact
                && condition.PayloadDefinition
                    is CompareFactConditionPayloadDefinition comparePayload
                && (comparePayload.Left?.FactId == factId
                    || comparePayload.Right?.FactId == factId)
            )
            {
                return true;
            }
        }
        foreach (
            EquipmentConditionGroupDefinition child
            in group.Groups ?? Array.Empty<EquipmentConditionGroupDefinition>()
        )
        {
            if (GroupReferencesFact(child, factId))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Integer comparison for the closed compare vocabulary shared by conditions
    /// and roll gates. Any other operator fails.
    /// </summary>
    internal static bool CompareInt(int value, StringName compare, int threshold) =>
        ProgressionDataUtils.to_string_name(compare).ToString() switch
        {
            "lte" => value <= threshold,
            "lt" => value < threshold,
            "gte" => value >= threshold,
            "gt" => value > threshold,
            "eq" => value == threshold,
            _ => false,
        };

    /// <summary><c>contains</c> over a resolved set; an empty value or missing set fails.</summary>
    internal static bool SetContains(IReadOnlyList<StringName> set, StringName value)
    {
        if (value == "" || set == null)
            return false;
        foreach (StringName element in set)
        {
            if (element == value)
                return true;
        }
        return false;
    }

    /// <summary><c>eq</c> over resolved string names; an empty side fails.</summary>
    internal static bool StringNamesEqual(StringName left, StringName right) =>
        left != "" && right != "" && left == right;

    /// <summary>
    /// Current HP in basis points of max HP. Max HP is floored at 1 and the result
    /// is clamped to [0, 10000]. The multiplication stays in <c>int</c>; widening
    /// it is a separate numeric fix, not part of the shared extraction.
    /// </summary>
    internal static int HpPercentBp(int currentHp, int maxHp) =>
        Math.Clamp(currentHp * 10000 / Math.Max(maxHp, 1), 0, 10000);

    /// <summary>
    /// Applies a fact query's integer aggregation to a raw non-negative value:
    /// <c>floor_div</c> divides by <c>IntLiteral</c> (at least 1); every other
    /// aggregation keeps the value. Negative input reads as 0.
    /// </summary>
    internal static int ApplyFactIntAggregation(
        EquipmentAbilityFactQueryDefinition query,
        long rawValue
    )
    {
        long normalizedValue = Math.Max(rawValue, 0L);
        StringName aggregation = ProgressionDataUtils.to_string_name(
            query?.Aggregation ?? new StringName("")
        );
        if (aggregation == "floor_div")
        {
            int divisor = Math.Max(query?.IntLiteral ?? 0, 1);
            return ClampFactInt(normalizedValue / divisor);
        }
        return ClampFactInt(normalizedValue);
    }

    internal static int ClampFactInt(long value) =>
        value > int.MaxValue ? int.MaxValue : (int)Math.Max(value, 0L);
}
