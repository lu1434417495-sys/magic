using System;
using System.Collections.Generic;

internal static class BattleEquipmentSaveModifierService
{
    internal static BattleEquipmentSaveModifierResolution Resolve(
        BattleEquipmentSaveModifierContext context,
        bool alreadyHasAdvantage,
        IBattleEquipmentSaveModifierQuery query,
        IBattleEquipmentSaveModifierSink sink,
        bool commitUsage
    )
    {
        if (context?.TargetUnit == null || alreadyHasAdvantage || query == null)
            return BattleEquipmentSaveModifierResolution.None;

        IReadOnlyList<BattleEquipmentSaveModifierCandidate> candidates =
            query.CollectSaveModifiers(context)
            ?? Array.Empty<BattleEquipmentSaveModifierCandidate>();
        return Resolve(context, alreadyHasAdvantage, candidates, sink, commitUsage);
    }

    internal static BattleEquipmentSaveModifierResolution Resolve(
        BattleEquipmentSaveModifierContext context,
        bool alreadyHasAdvantage,
        IReadOnlyList<BattleEquipmentSaveModifierCandidate> candidates,
        IBattleEquipmentSaveModifierSink sink,
        bool commitUsage
    )
    {
        if (context?.TargetUnit == null || alreadyHasAdvantage)
            return BattleEquipmentSaveModifierResolution.None;

        foreach (BattleEquipmentSaveModifierCandidate candidate in candidates
            ?? Array.Empty<BattleEquipmentSaveModifierCandidate>())
        {
            if (candidate?.Definition?.GrantAdvantage != true
                || !MatchesRequiredSaveTag(context, candidate.Definition))
                continue;

            if (commitUsage && (sink == null || !sink.TryCommitSaveModifier(context, candidate)))
                continue;

            return new BattleEquipmentSaveModifierResolution(true, false, candidate);
        }
        return BattleEquipmentSaveModifierResolution.None;
    }

    internal static BattleEquipmentSaveModifierResolution ResolveFailedSaveReroll(
        BattleEquipmentSaveModifierContext context,
        IBattleEquipmentSaveModifierQuery query,
        IBattleEquipmentSaveModifierSink sink,
        bool commitUsage
    )
    {
        if (context?.TargetUnit == null || query == null)
            return BattleEquipmentSaveModifierResolution.None;

        IReadOnlyList<BattleEquipmentSaveModifierCandidate> candidates =
            query.CollectSaveModifiers(context)
            ?? Array.Empty<BattleEquipmentSaveModifierCandidate>();
        return ResolveFailedSaveReroll(context, candidates, sink, commitUsage);
    }

    internal static BattleEquipmentSaveModifierResolution ResolveFailedSaveReroll(
        BattleEquipmentSaveModifierContext context,
        IReadOnlyList<BattleEquipmentSaveModifierCandidate> candidates,
        IBattleEquipmentSaveModifierSink sink,
        bool commitUsage
    )
    {
        if (context?.TargetUnit == null)
            return BattleEquipmentSaveModifierResolution.None;

        foreach (BattleEquipmentSaveModifierCandidate candidate in candidates
            ?? Array.Empty<BattleEquipmentSaveModifierCandidate>())
        {
            if (candidate?.Definition?.RerollOnFailure != true
                || !MatchesRequiredSaveTag(context, candidate.Definition))
                continue;

            if (commitUsage && (sink == null || !sink.TryCommitSaveModifier(context, candidate)))
                continue;

            return new BattleEquipmentSaveModifierResolution(false, true, candidate);
        }
        return BattleEquipmentSaveModifierResolution.None;
    }

    private static bool MatchesRequiredSaveTag(
        BattleEquipmentSaveModifierContext context,
        EquipmentSaveModifierDefinition definition
    )
    {
        IReadOnlyList<Godot.StringName> required = definition?.RequiredSaveTags;
        if (required == null)
            return false;
        if (required.Count == 0)
            return true;
        Godot.StringName actual = context?.SaveTag ?? new Godot.StringName("");
        if (actual == "")
            return false;
        foreach (Godot.StringName candidate in required)
            if (candidate == actual)
                return true;
        return false;
    }
}
