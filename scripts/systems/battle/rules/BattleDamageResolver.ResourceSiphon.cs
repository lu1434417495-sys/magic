using System;
using Godot;

public partial class BattleDamageResolver
{
    private static bool IsResourceSiphonMpTarget(
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition
    ) =>
        effectDefinition?.ResourceSiphon?.Kind == ResourceSiphonKind.MpOrLife
        && Math.Max(
            targetUnit?.attribute_snapshot?.GetValue(AttributeService.MP_MAX) ?? 0,
            0
        ) > 0;

    private DamageOutcomeResult ResolveResourceSiphonMpPreview(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        DamageOutcomeResult outcome,
        DamagePreviewSaveEstimate saveEstimate
    )
    {
        int actualDrain = Math.Min(
            Math.Max(targetUnit?.GetCurrentMp() ?? 0, 0),
            saveEstimate.Immune ? 0 : Math.Max(saveEstimate.DamageAfterSave, 0)
        );
        if (actualDrain > 0)
            targetUnit.SetCurrentMp(targetUnit.GetCurrentMp() - actualDrain);

        int sourceMaxMp = Math.Max(
            sourceUnit?.attribute_snapshot?.HasValue(AttributeService.MP_MAX_UNRESERVED) == true
                ? sourceUnit.attribute_snapshot.GetValue(AttributeService.MP_MAX_UNRESERVED)
                : sourceUnit?.attribute_snapshot?.GetValue(AttributeService.MP_MAX) ?? 0,
            sourceUnit?.GetCurrentMp() ?? 0
        );
        int restored = sourceUnit?.IsAlive() == true
            ? Math.Min(actualDrain, Math.Max(sourceMaxMp - sourceUnit.GetCurrentMp(), 0))
            : 0;
        if (restored > 0)
            sourceUnit.SetCurrentMp(sourceUnit.GetCurrentMp() + restored);

        DamageEventResult resultEvent = outcome.Event;
        resultEvent.ResourceTransferKind = "mp";
        resultEvent.ResourceDrained = actualDrain;
        resultEvent.ResourceRestored = restored;
        resultEvent.ResolvedDamage = 0;
        resultEvent.Damage = 0;
        resultEvent.HpDamage = 0;
        return outcome.WithResolvedDamage(0) with { Event = resultEvent };
    }

    private bool TryResolveResourceSiphonMpBranch(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        BattleSaveResult saveResult,
        DamageResolutionContext context,
        ref DamageOutcomeResult outcome
    )
    {
        ResourceSiphonDefinition siphon = effectDefinition?.ResourceSiphon;
        int targetMaxMp = Math.Max(
            targetUnit?.attribute_snapshot?.GetValue(AttributeService.MP_MAX) ?? 0,
            0
        );
        if (siphon?.Kind != ResourceSiphonKind.MpOrLife || targetMaxMp <= 0)
            return false;

        int attemptedDrain = saveResult.Immune
            ? 0
            : saveResult.HasSave && saveResult.Success
                ? Math.Max(outcome.Event.RolledDamage, 0) / 2
                : Math.Max(outcome.Event.RolledDamage, 0);
        int actualDrain = Math.Min(Math.Max(targetUnit.GetCurrentMp(), 0), attemptedDrain);
        targetUnit.SetCurrentMp(targetUnit.GetCurrentMp() - actualDrain);

        int sourceMaxMp = Math.Max(
            sourceUnit?.attribute_snapshot?.HasValue(AttributeService.MP_MAX_UNRESERVED) == true
                ? sourceUnit.attribute_snapshot.GetValue(AttributeService.MP_MAX_UNRESERVED)
                : sourceUnit?.attribute_snapshot?.GetValue(AttributeService.MP_MAX) ?? 0,
            sourceUnit?.GetCurrentMp() ?? 0
        );
        int restored = sourceUnit?.IsAlive() == true
            ? Math.Min(actualDrain, Math.Max(sourceMaxMp - sourceUnit.GetCurrentMp(), 0))
            : 0;
        if (restored > 0)
            sourceUnit.SetCurrentMp(sourceUnit.GetCurrentMp() + restored);

        DamageEventResult resultEvent = outcome.Event;
        resultEvent.ResourceTransferKind = "mp";
        resultEvent.ResourceDrained = actualDrain;
        resultEvent.ResourceRestored = restored;
        resultEvent.ResolvedDamage = 0;
        resultEvent.Damage = 0;
        resultEvent.HpDamage = 0;
        outcome = outcome.WithResolvedDamage(0) with { Event = resultEvent };
        if (context?.IsPreview != true)
        {
            context?.DamageApplicationHookBatch?.AddChangedUnitId(targetUnit.unit_id);
            context?.DamageApplicationHookBatch?.AddChangedUnitId(sourceUnit.unit_id);
        }
        return true;
    }

    private int ResolveResourceSiphonLifeHeal(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition,
        int actualHpDamage,
        DamageResolutionContext context
    )
    {
        ResourceSiphonDefinition siphon = effectDefinition?.ResourceSiphon;
        if (
            siphon?.Kind != ResourceSiphonKind.MpOrLife
            || sourceUnit?.IsAlive() != true
            || actualHpDamage <= 0
        )
            return 0;
        int amount = Math.Min(
            Math.Max((int)((long)actualHpDamage * siphon.HealPercent / 100), 0),
            Math.Max(siphon.MaxHeal, 0)
        );
        int adjustedAmount = CapResourceSiphonHealingAfterModifiers(
            BattleStatusModifierRules.ApplyHealMultiplier(sourceUnit, amount, BattleHealingOriginKind.LifeSiphon),
            siphon.MaxHeal
        );
        int hpBefore = sourceUnit.GetCurrentHp();
        ApplyHealing(sourceUnit, adjustedAmount);
        int restored = Math.Max(sourceUnit.GetCurrentHp() - hpBefore, 0);
        if (restored <= 0)
            return 0;
        if (context?.IsPreview != true)
        {
            context?.DamageApplicationHookBatch?.AddChangedUnitId(sourceUnit.unit_id);
        }
        return restored;
    }

    internal static int CapResourceSiphonHealingAfterModifiers(
        int adjustedAmount,
        int maxHeal
    ) => Math.Min(Math.Max(adjustedAmount, 0), Math.Max(maxHeal, 0));
}
