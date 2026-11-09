using System;
using System.Collections.Generic;

internal static class BattleAmbushCompletionRules
{
    internal static CombatEffectDefinition BuildEffect(BattleAmbushCandidate candidate)
    {
        var completion = candidate.Ambush;
        IReadOnlyList<CombatAdditionalStatusApplicationDefinition> additional =
            string.IsNullOrEmpty(completion.CompletionAdditionalStatusId)
                ? Array.Empty<CombatAdditionalStatusApplicationDefinition>()
                : new[] { new CombatAdditionalStatusApplicationDefinition(completion.CompletionAdditionalStatusId,
                    completion.CompletionAdditionalDurationTu) };
        return BattleRuntimeEffectDefinitions.Create(effectType: "status", statusId: completion.CompletionStatusId,
            durationTu: completion.CompletionDurationTu, power: 1, stackBehavior: "refresh", stackLimit: 1,
            saveDc: candidate.CompletionSaveDc, saveDcMode: "static", saveAbility: completion.CompletionSaveAbility,
            saveTag: completion.CompletionSaveTag, countsAsDebuffOverride: true, countsAsDebuff: true,
            additionalStatusApplications: additional);
    }
}
