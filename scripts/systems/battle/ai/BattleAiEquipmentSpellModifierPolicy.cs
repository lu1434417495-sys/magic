internal static class BattleAiEquipmentSpellModifierPolicy
{
    internal static bool ShouldSpendRareUse(
        BattleAiScoreInput baseline,
        BattleAiScoreInput boosted
    ) => baseline != null
        && boosted != null
        && boosted.estimated_lethal_target_count > baseline.estimated_lethal_target_count
        && boosted.estimated_friendly_lethal_target_count
            <= baseline.estimated_friendly_lethal_target_count
        && boosted.estimated_friendly_fire_damage <= baseline.estimated_friendly_fire_damage;
}
