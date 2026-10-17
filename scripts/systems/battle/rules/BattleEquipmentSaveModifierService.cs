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
        foreach (BattleEquipmentSaveModifierCandidate candidate in candidates)
        {
            if (candidate?.Definition?.GrantAdvantage != true)
                continue;

            if (commitUsage && (sink == null || !sink.TryCommitSaveModifier(context, candidate)))
                continue;

            return new BattleEquipmentSaveModifierResolution(true, candidate);
        }
        return BattleEquipmentSaveModifierResolution.None;
    }
}
