#nullable enable
using System;

public partial class BattleDamageResolver
{
    private static DamageApplicationInput ApplyPracticeIncomingDamageRules(
        BattleUnitState targetUnit,
        DamageApplicationInput input,
        DamageResolutionContext context
    )
    {
        if (targetUnit == null || input.ResolvedDamage <= 0)
            return input;

        int currentTu = context?.BattleState?.timeline?.current_tu ?? 0;
        BattlePracticeStaggerResult stagger =
            BattlePracticeDamageRules.InterceptIncomingSpikeDamage(
                targetUnit,
                input.ResolvedDamage,
                currentTu,
                context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown
            );
        if (stagger.DeferredDamage <= 0)
            return input;

        DamageEventResult damageEvent = input.Event;
        int damageBeforeStagger = input.ResolvedDamage;
        if (
            damageEvent.ConvertedDamageTag != null
            && damageEvent.ConvertedDamageTag != ""
            && damageEvent.OriginalTypeResolvedDamage
                + damageEvent.ConvertedTypeResolvedDamage
                == damageBeforeStagger
        )
        {
            // Preserve the resolver's canonical original-type-first budget ordering.
            int originalDeferred = Math.Min(
                stagger.DeferredDamage,
                Math.Max(damageEvent.OriginalTypeResolvedDamage, 0)
            );
            damageEvent.OriginalTypeResolvedDamage -= originalDeferred;
            damageEvent.ConvertedTypeResolvedDamage = Math.Max(
                damageEvent.ConvertedTypeResolvedDamage
                    - (stagger.DeferredDamage - originalDeferred),
                0
            );
        }

        return (input with { Event = damageEvent })
            .WithResolvedDamage(stagger.ImmediateDamage);
    }

    private bool ResolveFinalizedPracticeDamage(
        BattleUnitState targetUnit,
        BattleUnitState sourceUnit,
        int realHpDamage,
        bool shieldBroken,
        DamageResolutionContext context
    )
    {
        if (sourceUnit != null
            && sourceUnit.PracticeState.Header.HarmonyResonanceTier >= 3
            && context?.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect
            && context.AttackSuccess
            && BattleTargetTeamRules.IsUnitValidForFilter(sourceUnit, targetUnit, "enemy")
            && BattlePracticeAffixRules.IsMartial(GetSkillDefinitionTyped(context.SkillId)))
        {
            sourceUnit.PracticeState.Values.HarmonyMartialSpiritReady = true;
        }
        return BattlePracticeDamageRules.ResolveFinalizedIncomingDamage(
            targetUnit,
            realHpDamage,
            shieldBroken,
            sourceUnit,
            context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown,
            context?.BattleState
        );
    }
}
