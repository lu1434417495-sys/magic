using System;
using System.Linq;
using Godot;

// Profession defenses consume only battle-local typed budgets. The same rules run on
// detached command branches; they never reach back into world progression state.
internal static class BattleProfessionDefenseRules
{
    internal static bool HasRelevantFeature(BattleUnitState unit) => unit?.ProfessionFeatures.Any(
        f => f.Effect is ProfessionPhysicalReductionEffect or ProfessionLowHealthRecoveryEffect) == true;

    internal static int ReducePhysicalDamage(BattleUnitState source, BattleUnitState target,
        DamageResolutionContext context, StringName tag, int damage)
    {
        if (damage <= 1 || target?.IsAlive() != true || source == null
            || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, "enemy")
            || !DamageTagContentRules.IsPhysicalDamageTag(DamageTagContentRules.ToDamageTagKind(tag))
            || context?.DamageOriginKind is not (BattleDamageOriginKind.MainDirectEffect or BattleDamageOriginKind.EquipmentBonus))
            return 0;
        var root = context.DamageCommandState;
        int now = context.BattleState?.timeline?.current_tu ?? 0;
        if (now < target.ProfessionDefenseNextEligibleTu || root?.HasProfessionDefenseUse(target.unit_id) == true)
            return 0;
        var candidate = target.ProfessionFeatures
            .Where(f => f.Effect is ProfessionPhysicalReductionEffect p && p.Amount > 0 && p.IntervalTu > 0)
            .Select(f => (Feature: f, Effect: (ProfessionPhysicalReductionEffect)f.Effect))
            .OrderByDescending(p => Math.Min(p.Effect.Amount, damage / 2))
            .ThenBy(p => p.Feature.SourceProfessionId.ToString(), StringComparer.Ordinal)
            .ThenBy(p => p.Feature.FeatureId.ToString(), StringComparer.Ordinal).FirstOrDefault();
        if (candidate.Effect == null) return 0;
        int reduction = Math.Min(candidate.Effect.Amount, damage / 2);
        if (reduction <= 0) return 0;
        target.ProfessionDefenseNextEligibleTu = checked(now + candidate.Effect.IntervalTu);
        root?.RecordProfessionDefenseUse(target.unit_id);
        return reduction;
    }

    internal static void RecordDirectHpLoss(BattleUnitState source, BattleUnitState target,
        DamageResolutionContext context, int hpLoss, long deathSequenceBeforeDamage)
    {
        if (hpLoss <= 0 || source == null || target == null
            || context?.DamageOriginKind is not (BattleDamageOriginKind.MainDirectEffect or BattleDamageOriginKind.EquipmentBonus)
            || context.AttackAction?.Origin?.OriginKind != "player_command"
            || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, "enemy")) return;
        context.DamageCommandState?.RecordProfessionDirectHpLoss(target, deathSequenceBeforeDamage);
    }

    internal static void CompleteRoot(BattleState state, BattleRootDamageCommandState root, BattleEventBatch batch = null)
    {
        if (state == null || root == null) return;
        foreach (var fact in root.ProfessionDamageRecipients.OrderBy(p => p.Key.ToString(), StringComparer.Ordinal))
        {
            var unit = state.GetUnit(fact.Key);
            if (unit?.IsAlive() != true || unit.ProfessionDeathSequence != fact.Value) continue;
            foreach (var feature in unit.ProfessionFeatures.OrderBy(f => f.SourceProfessionId.ToString(), StringComparer.Ordinal)
                .ThenBy(f => f.FeatureId.ToString(), StringComparer.Ordinal))
            {
                if (feature.Effect is not ProfessionLowHealthRecoveryEffect recovery) continue;
                StringName key = $"{feature.SourceProfessionId}:{feature.FeatureId}";
                int maxHp = unit.attribute_snapshot?.GetValue("hp_max") ?? 0;
                if (unit.UsedProfessionRecoveryFeatureIds.Contains(key) || maxHp <= 0
                    || (long)unit.GetCurrentHp() * 100 > (long)maxHp * recovery.ThresholdPercent) continue;
                int hp = BattleStatusModifierRules.ApplyHealMultiplier(unit, recovery.Hp,
                    BattleHealingOriginKind.ProfessionRecovery, state.timeline?.current_tu ?? 0);
                int restoredHp = unit.ApplyHealing(hp, maxHp);
                int staminaMax = unit.attribute_snapshot?.GetValue("stamina_max") ?? 0;
                int stamina = Math.Min(Math.Max(recovery.Stamina, 0), Math.Max(staminaMax - unit.GetCurrentStamina(), 0));
                if (stamina > 0) unit.SetCurrentStamina(unit.GetCurrentStamina() + stamina);
                if (restoredHp <= 0 && stamina <= 0) continue;
                unit.UsedProfessionRecoveryFeatureIds.Add(key);
                batch?.AddChangedUnitId(unit.unit_id);
                batch?.AddLogLine($"{unit.display_name} 的{feature.DisplayName}恢复 {restoredHp} 点生命与 {stamina} 点体力。");
            }
        }
    }
}
