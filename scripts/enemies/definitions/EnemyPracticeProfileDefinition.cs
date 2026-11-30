#nullable enable
using System;
using System.Collections.Generic;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal sealed class EnemyPracticeProfileDefinition
{
    internal EnemyPracticeProfileDefinition(
        StringName identityOrSubraceId,
        StringName stageId,
        int mpFillRatioPercent,
        int auraFillRatioPercent,
        bool startWithAuraActive,
        int harmonyResonanceTier,
        PrimalAspectKind primalAspect,
        IReadOnlyList<StringName>? signatureAffixIds
    )
    {
        IdentityOrSubraceId = identityOrSubraceId;
        StageId = stageId;
        MpFillRatioPercent = Math.Max(0, mpFillRatioPercent);
        AuraFillRatioPercent = Math.Max(0, auraFillRatioPercent);
        StartWithAuraActive = startWithAuraActive;
        HarmonyResonanceTier = Math.Clamp(harmonyResonanceTier, 0, 4);
        PrimalAspect = HarmonyResonanceTier >= 4 ? primalAspect : PrimalAspectKind.None;

        if (signatureAffixIds == null || signatureAffixIds.Count == 0)
        {
            SignatureAffixIds = Array.Empty<StringName>();
            SignatureAffixMask = 0UL;
            return;
        }
        var copy = new StringName[signatureAffixIds.Count];
        ulong mask = 0UL;
        for (int index = 0; index < signatureAffixIds.Count; index += 1)
        {
            copy[index] = signatureAffixIds[index];
            if (PracticeAffixDefinition.TryResolveKind(copy[index], out PracticeAffixKind kind))
                mask |= 1UL << (int)kind;
        }
        SignatureAffixIds = Array.AsReadOnly(copy);
        SignatureAffixMask = mask;
    }

    internal StringName IdentityOrSubraceId { get; }
    internal StringName StageId { get; }
    internal int MpFillRatioPercent { get; }
    internal int AuraFillRatioPercent { get; }
    internal bool StartWithAuraActive { get; }
    internal int HarmonyResonanceTier { get; }
    internal PrimalAspectKind PrimalAspect { get; }
    internal IReadOnlyList<StringName> SignatureAffixIds { get; }
    internal ulong SignatureAffixMask { get; }
}
