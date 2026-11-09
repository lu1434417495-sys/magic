using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class BattleSkillTargetValidationService
{
    private static string GetEffectApplicabilityValidationMessage(
        IReadOnlyList<BattleUnitState> targets,
        SkillDefinition skillDefinition
    )
    {
        if (skillDefinition?.CombatProfile?.RequireApplicableRecoveryTarget != true)
            return "";
        IReadOnlyList<CombatEffectDefinition> effects =
            skillDefinition?.CombatProfile?.EffectDefinitions
            ?? Array.Empty<CombatEffectDefinition>();
        bool hasConditionalRecovery = false;
        foreach (CombatEffectDefinition effect in effects)
        {
            if (effect == null)
                continue;
            if (effect.EffectKind != BattleEffectKind.Heal
                && effect.EffectKind != BattleEffectKind.DispelMagic)
                return "";
            hasConditionalRecovery = true;
            foreach (BattleUnitState target in targets ?? Array.Empty<BattleUnitState>())
            {
                if (effect.EffectKind == BattleEffectKind.Heal
                    && target?.IsAlive() == true
                    && target.GetCurrentHp() < (target.attribute_snapshot?.GetValue("hp_max") ?? 0))
                    return "";
                if (effect.EffectKind == BattleEffectKind.DispelMagic
                    && HasEligibleDispelTarget(target, effect))
                    return "";
            }
        }
        return hasConditionalRecovery ? "目标没有可恢复的生命或可移除的状态。" : "";
    }

    private static bool HasEligibleDispelTarget(
        BattleUnitState target,
        CombatEffectDefinition effect
    )
    {
        if (target == null)
            return false;
        bool canRemoveBeneficial = effect.RemoveBeneficial || effect.RemoveBeneficialFromEnemies;
        if (canRemoveBeneficial && effect.DispelRequiredStatusId == "" && effect.DispelRequiredSaveTag == ""
            && BattleConcealmentRules.IsInvisible(target)) return true;
        foreach (BattleStatusEffectState status in target.GetStatusEffectsTyped())
        {
            bool canRemoveHarmful = effect.RemoveHarmful || effect.RemoveHarmfulFromAllies;
            bool preciseSource = effect.DispelRequiredStatusId != "" && status.HasSourceContributionsTyped();
            bool eligible = preciseSource
                ? status.GetSourceContributionsTyped().Any(c =>
                    (canRemoveHarmful && c.DispellableHarmful) || (canRemoveBeneficial && c.DispellableBeneficial))
                : (canRemoveHarmful && BattleStatusSemanticTable.IsDispellableHarmfulStatusEntry(status))
                    || (canRemoveBeneficial && BattleStatusSemanticTable.IsDispellableBeneficialStatusEntry(status));
            if (!eligible)
                continue;
            if ((effect.DispelRequiredStatusId == "" || status.status_id == effect.DispelRequiredStatusId)
                && (effect.DispelRequiredSaveTag == "" || status.self_save_tag == effect.DispelRequiredSaveTag))
                return true;
        }
        return false;
    }
}
