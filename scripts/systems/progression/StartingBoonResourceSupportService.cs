using System;
using System.Collections.Generic;
using Godot;

internal sealed class StartingBoonResourceSupportService
{
    private static readonly StringName AuraMaxAttributeId =
        AttributeService.ToStringName(AttributeIdKind.AuraMax);
    private static readonly StringName AuraResourceId =
        CombatResourceIds.ToStringName(CombatResourceIdKind.Aura);

    internal int ApplyInitialSupport(
        PartyMemberState memberState,
        StartingBoonDefinition definition
    )
    {
        if (memberState?.progression?.unit_base_attributes == null || definition == null)
            return 0;

        int initialAura = Mathf.Max(definition.InitialAura, 0);
        if (initialAura <= 0)
            return 0;

        UnitProgress progression = memberState.progression;
        UnitBaseAttributes baseAttributes = progression.unit_base_attributes;
        int supportedAuraMax = Mathf.Max(
            baseAttributes.GetAttributeValue(AuraMaxAttributeId),
            initialAura
        );
        baseAttributes.SetAttributeValue(AuraMaxAttributeId, supportedAuraMax);
        progression.UnlockCombatResource(AuraResourceId);
        memberState.SetCurrentAura(supportedAuraMax);
        return supportedAuraMax;
    }

    internal int ApplyDailyRecovery(
        PartyMemberState memberState,
        IReadOnlyDictionary<StringName, StartingBoonDefinition> definitions,
        int daysElapsed
    )
    {
        int baseAuraMax =
            memberState?.progression?.unit_base_attributes?.GetAttributeValue(AuraMaxAttributeId)
            ?? 0;
        return ApplyDailyRecovery(memberState, definitions, daysElapsed, baseAuraMax);
    }

    internal int ApplyDailyRecovery(
        PartyMemberState memberState,
        IReadOnlyDictionary<StringName, StartingBoonDefinition> definitions,
        int daysElapsed,
        int effectiveAuraMax
    )
    {
        StartingBoonReceipt receipt = memberState?.StartingBoon;
        UnitProgress progression = memberState?.progression;
        if (
            receipt == null
            || progression == null
            || definitions == null
            || daysElapsed <= 0
            || !definitions.TryGetValue(receipt.BoonId, out StartingBoonDefinition definition)
            || definition == null
            || definition.Id != receipt.BoonId
            || definition.TierId != receipt.TierId
            || definition.RewardKind != StartingBoonRewardKind.Skill
            || definition.RewardId == ""
            || definition.DailyAuraRecovery <= 0
        )
            return 0;

        UnitSkillProgress rewardProgress = progression.GetSkillProgress(definition.RewardId);
        if (rewardProgress == null || !rewardProgress.is_learned)
            return 0;

        int auraMax = Mathf.Max(effectiveAuraMax, 0);
        int currentAura = Mathf.Clamp(memberState.current_aura, 0, auraMax);
        long requestedRecovery = (long)definition.DailyAuraRecovery * daysElapsed;
        int nextAura = (int)Math.Min((long)auraMax, currentAura + requestedRecovery);
        memberState.SetCurrentAura(nextAura);
        return nextAura - currentAura;
    }
}
