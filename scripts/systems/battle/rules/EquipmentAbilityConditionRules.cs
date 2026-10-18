using System;
using System.Collections.Generic;
using Godot;

/// <summary>Three-valued result of one condition leaf or group.</summary>
internal enum EquipmentConditionOutcome : byte
{
    Pass,
    Fail,
    /// <summary>A required input (subject, battle, catalog, anchor...) could not be read.</summary>
    Unavailable,
}

/// <summary>
/// Result of evaluating a condition leaf or group. <see cref="Reason"/> and
/// <see cref="Path"/> are set only for <see cref="EquipmentConditionOutcome.Unavailable"/>;
/// the path is relative to the evaluated group (for example
/// <c>groups/0/conditions/1/payload/left</c>).
/// </summary>
internal readonly struct EquipmentConditionResult
{
    internal static readonly EquipmentConditionResult Pass = new(EquipmentConditionOutcome.Pass, "", "");
    internal static readonly EquipmentConditionResult Fail = new(EquipmentConditionOutcome.Fail, "", "");

    internal readonly EquipmentConditionOutcome Outcome;
    internal readonly string Reason;
    internal readonly string Path;

    private EquipmentConditionResult(EquipmentConditionOutcome outcome, string reason, string path)
    {
        Outcome = outcome;
        Reason = reason ?? "";
        Path = path ?? "";
    }

    internal bool Passed => Outcome == EquipmentConditionOutcome.Pass;
    internal bool IsUnavailable => Outcome == EquipmentConditionOutcome.Unavailable;

    internal static EquipmentConditionResult Of(bool passed) => passed ? Pass : Fail;

    internal static EquipmentConditionResult Unavailable(string reason, string path = "") =>
        new(EquipmentConditionOutcome.Unavailable, reason, path);

    /// <summary>Pass and Fail swap; Unavailable stays Unavailable.</summary>
    internal EquipmentConditionResult Negated() =>
        Outcome switch
        {
            EquipmentConditionOutcome.Pass => Fail,
            EquipmentConditionOutcome.Fail => Pass,
            _ => this,
        };

    internal EquipmentConditionResult WithPathPrefix(string prefix) =>
        IsUnavailable ? new(Outcome, Reason, JoinPath(prefix, Path)) : this;

    internal static string JoinPath(string prefix, string path) =>
        string.IsNullOrEmpty(path) ? prefix ?? "" : string.IsNullOrEmpty(prefix) ? path : $"{prefix}/{path}";
}

/// <summary>One unreadable input met while evaluating a group, in authored order.</summary>
internal readonly record struct EquipmentConditionDiagnostic(string Reason, string Path);

/// <summary>
/// Leaf evaluation supplied by one condition domain. Each domain resolves its own
/// subjects and dependencies through the shared fact owners; a leaf the domain does not
/// support, or whose input cannot be read, returns Unavailable.
/// </summary>
internal interface IEquipmentConditionLeafEvaluator
{
    EquipmentConditionResult CompareFact(CompareFactConditionPayloadDefinition payload);
    EquipmentConditionResult HasStatus(HasStatusConditionPayloadDefinition payload);
    EquipmentConditionResult HasEquipmentTag(HasEquipmentTagConditionPayloadDefinition payload);
}

/// <summary>
/// Single owner of the equipment-ability condition tree walk and of the pure
/// comparisons and arithmetic every condition domain computes the same way.
/// Fact acquisition goes through <see cref="EquipmentAbilitySharedFacts"/> and the
/// domain adapters (reaction evaluator, granted availability, weapon-profile overlay);
/// this type never reads battle state.
/// </summary>
internal static class EquipmentAbilityConditionRules
{

    internal const string ReasonUnknownMode = "condition_group_mode_unknown";
    internal const string ReasonInvalidCondition = "condition_definition_invalid";

    /// <summary>
    /// Evaluates a condition group to Pass, Fail or Unavailable. A null group passes.
    /// Conditions are evaluated before child groups and every leaf and child is
    /// evaluated without short-circuiting, so reads happen in authored order even once
    /// the result is decided. An empty group (including an empty <c>any</c>) passes
    /// before negate is applied. <c>all</c>: any Fail fails, else any Unavailable is
    /// Unavailable. <c>any</c>: any Pass passes, else any Unavailable is Unavailable.
    /// Negate swaps Pass and Fail and keeps Unavailable. An unknown non-empty mode is
    /// Unavailable after its children are read; content publishing rejects such modes.
    /// When the result is Unavailable, its reason and path come from the first
    /// unreadable input in authored order; <paramref name="diagnostics"/>, when given,
    /// receives every unreadable input in that order.
    /// </summary>
    internal static EquipmentConditionResult Evaluate<TLeaf>(
        EquipmentConditionGroupDefinition group,
        ref TLeaf leaf,
        List<EquipmentConditionDiagnostic> diagnostics = null
    )
        where TLeaf : struct, IEquipmentConditionLeafEvaluator
    {
        if (group == null)
            return EquipmentConditionResult.Pass;
        bool anyMode = group.Mode == "any";
        bool knownMode = group.Mode == "" || group.Mode == "all" || anyMode;
        bool sawAny = false;
        bool sawPass = false;
        bool sawFail = false;
        EquipmentConditionResult firstUnavailable = default;
        bool sawUnavailable = false;

        IReadOnlyList<EquipmentAbilityConditionDefinition> conditions =
            group.Conditions ?? Array.Empty<EquipmentAbilityConditionDefinition>();
        for (int index = 0; index < conditions.Count; index++)
        {
            sawAny = true;
            EquipmentConditionResult result = Leaf(conditions[index], ref leaf);
            if (result.IsUnavailable)
            {
                result = result.WithPathPrefix($"conditions/{index}");
                diagnostics?.Add(new EquipmentConditionDiagnostic(result.Reason, result.Path));
            }
            Accumulate(result, ref sawPass, ref sawFail, ref sawUnavailable, ref firstUnavailable);
        }
        IReadOnlyList<EquipmentConditionGroupDefinition> groups =
            group.Groups ?? Array.Empty<EquipmentConditionGroupDefinition>();
        for (int index = 0; index < groups.Count; index++)
        {
            sawAny = true;
            int diagnosticStart = diagnostics?.Count ?? 0;
            EquipmentConditionResult result = Evaluate(groups[index], ref leaf, diagnostics);
            if (diagnostics != null)
                PrefixDiagnostics(diagnostics, diagnosticStart, $"groups/{index}");
            if (result.IsUnavailable)
                result = result.WithPathPrefix($"groups/{index}");
            Accumulate(result, ref sawPass, ref sawFail, ref sawUnavailable, ref firstUnavailable);
        }

        if (!knownMode)
        {
            var unknown = EquipmentConditionResult.Unavailable(ReasonUnknownMode, "mode");
            diagnostics?.Add(new EquipmentConditionDiagnostic(unknown.Reason, unknown.Path));
            return unknown;
        }
        EquipmentConditionResult combined;
        if (!sawAny)
            combined = EquipmentConditionResult.Pass;
        else if (anyMode)
            combined = sawPass ? EquipmentConditionResult.Pass
                : sawUnavailable ? firstUnavailable
                : EquipmentConditionResult.Fail;
        else
            combined = sawFail ? EquipmentConditionResult.Fail
                : sawUnavailable ? firstUnavailable
                : EquipmentConditionResult.Pass;
        return group.Negate ? combined.Negated() : combined;
    }

    /// <summary>Only Pass enables an action or ability; Fail and Unavailable both block.</summary>
    internal static bool GroupPasses<TLeaf>(EquipmentConditionGroupDefinition group, ref TLeaf leaf)
        where TLeaf : struct, IEquipmentConditionLeafEvaluator =>
        Evaluate(group, ref leaf).Passed;

    private static void Accumulate(
        EquipmentConditionResult result,
        ref bool sawPass,
        ref bool sawFail,
        ref bool sawUnavailable,
        ref EquipmentConditionResult firstUnavailable
    )
    {
        switch (result.Outcome)
        {
            case EquipmentConditionOutcome.Pass:
                sawPass = true;
                break;
            case EquipmentConditionOutcome.Fail:
                sawFail = true;
                break;
            default:
                if (!sawUnavailable)
                    firstUnavailable = result;
                sawUnavailable = true;
                break;
        }
    }

    private static void PrefixDiagnostics(
        List<EquipmentConditionDiagnostic> diagnostics,
        int start,
        string prefix
    )
    {
        for (int index = start; index < diagnostics.Count; index++)
        {
            EquipmentConditionDiagnostic diagnostic = diagnostics[index];
            diagnostics[index] = diagnostic with
            {
                Path = EquipmentConditionResult.JoinPath(prefix, diagnostic.Path),
            };
        }
    }

    private static EquipmentConditionResult Leaf<TLeaf>(
        EquipmentAbilityConditionDefinition condition,
        ref TLeaf leaf
    )
        where TLeaf : struct, IEquipmentConditionLeafEvaluator
    {
        if (condition == null)
            return EquipmentConditionResult.Unavailable(ReasonInvalidCondition);
        EquipmentConditionResult result;
        if (
            condition.Kind == EquipmentAbilityConditionKind.HasEquipmentTag
            && condition.PayloadDefinition
                is HasEquipmentTagConditionPayloadDefinition equipmentPayload
        )
        {
            result = leaf.HasEquipmentTag(equipmentPayload);
        }
        else if (
            condition.Kind == EquipmentAbilityConditionKind.HasStatus
            && condition.PayloadDefinition is HasStatusConditionPayloadDefinition statusPayload
        )
        {
            result = leaf.HasStatus(statusPayload);
        }
        else if (
            condition.Kind == EquipmentAbilityConditionKind.CompareFact
            && condition.PayloadDefinition is CompareFactConditionPayloadDefinition comparePayload
        )
        {
            result = leaf.CompareFact(comparePayload);
        }
        else
        {
            return EquipmentConditionResult.Unavailable(ReasonInvalidCondition, "kind");
        }
        return result.WithPathPrefix("payload");
    }

    /// <summary>
    /// True when any <c>compare_fact</c> leaf in the tree reads <paramref name="factId"/>
    /// on either side. Structural only; it does not evaluate the tree.
    /// </summary>
    internal static bool GroupReferencesFact(
        EquipmentConditionGroupDefinition group,
        EquipmentAbilityFactKind factId
    )
    {
        if (group == null || factId == EquipmentAbilityFactKind.None)
            return false;
        foreach (
            EquipmentAbilityConditionDefinition condition
            in group.Conditions ?? Array.Empty<EquipmentAbilityConditionDefinition>()
        )
        {
            if (
                condition?.Kind == EquipmentAbilityConditionKind.CompareFact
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

    /// <summary>
    /// Integer value of a literal query: a <c>bool</c> literal reads <c>BoolLiteral</c>
    /// as 1/0, every other literal reads <c>IntLiteral</c>.
    /// </summary>
    internal static int LiteralInt(EquipmentAbilityFactQueryDefinition query) =>
        query.ValueKind == "bool" ? (query.BoolLiteral ? 1 : 0) : query.IntLiteral;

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
