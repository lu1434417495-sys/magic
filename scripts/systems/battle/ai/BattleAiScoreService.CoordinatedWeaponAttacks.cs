using System;

public partial class BattleAiScoreService
{
    private void PopulateCoordinatedWeaponAttackMetrics(
        BattleAiScoreInput scoreInput
    )
    {
        if (scoreInput?.preview == null)
            return;
        long expectedDamage = 0;
        foreach (
            BattleEquipmentAbilityActionPreviewResult action
            in scoreInput.preview.EquipmentAbilityPreviewTyped.Actions
                ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>()
        )
        {
            if (action?.Supported != true || !action.Applied)
                continue;
            foreach (
                BattleCoordinatedWeaponAttackPreview attack
                in action.CoordinatedWeaponAttacks
                    ?? Array.Empty<BattleCoordinatedWeaponAttackPreview>()
            )
            {
                if (attack == null)
                    continue;
                if (attack.ContinuationConditional)
                {
                    // Reactions, a prior kill, movement, or a legality change can stop a
                    // later frozen actor. The preview declares no probability for that
                    // branch, so only the mandatory first attempt contributes damage.
                    continue;
                }
                long hitDamage = 0;
                foreach (
                    BattleDamagePreviewResult damage
                    in attack.DamagePreviews
                        ?? Array.Empty<BattleDamagePreviewResult>()
                )
                {
                    hitDamage += Math.Max(damage?.HpDamage ?? 0, 0);
                }
                expectedDamage += hitDamage
                    * Math.Clamp(attack.HitProbabilityBasisPoints, 0, 10000)
                    / 10000L;
                if (
                    attack.TargetUnitId != ""
                    && scoreInput.CountedEffectiveTargetIdsTyped.Add(
                        attack.TargetUnitId
                    )
                )
                {
                    scoreInput.effective_target_count += 1;
                    scoreInput.enemy_target_count += 1;
                }
            }
        }
        int bounded = (int)Math.Min(Math.Max(expectedDamage, 0L), int.MaxValue);
        scoreInput.estimated_damage += bounded;
        scoreInput.estimated_enemy_damage += bounded;
        scoreInput.hit_payoff_score +=
            bounded * Math.Max(_scoreProfile?.DamageWeight ?? 0, 0);
    }
}
