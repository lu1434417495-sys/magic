using System;
using Godot;

internal static class BattleEquipmentRitualRules
{
    internal static bool TryPrepare(BattleEquipmentRitualState ritual, int now)
    {
        if (ritual?.IsActive(now) != true || ritual.Profile == null
            || ritual.HasPreparation(now) || now < ritual.NextPreparationAtTu
            || ritual.PreparationsGranted >= ritual.Profile.PreparationMaxUses)
            return false;
        ritual.PreparationsGranted++;
        ritual.PreparationExpiresAtTu = checked(now + ritual.Profile.PreparationDurationTu);
        ritual.NextPreparationAtTu = checked(now + ritual.Profile.PreparationCooldownTu);
        return true;
    }

    // Called only for an accepted ordinary attack. The result belongs to that attack,
    // including its miss path; a preparation must never survive a legal missed attack.
    internal static WeaponDice ConsumePreparation(BattleEquipmentRitualState ritual, int now)
    {
        if (ritual?.HasPreparation(now) != true) return null;
        ritual.PreparationExpiresAtTu = -1;
        return new WeaponDice { dice_count = ritual.Profile.PreparationDiceCount,
            dice_sides = ritual.Profile.PreparationDiceSides };
    }

    internal static int ApplyHpMaxPenalty(int unpenalizedHpMax, int penalty) =>
        Math.Max(1, unpenalizedHpMax - Math.Max(penalty, 0));

    internal static int ResolveRank(int highestProfessionRank) => Math.Clamp(highestProfessionRank, 1, 20);
    internal static int RankQuotient(int rank, int divisor) => divisor > 0 ? ResolveRank(rank) / divisor : 0;
}
