using System;
using System.Linq;
using Godot;

internal static class BattleProfessionSkillRules
{
    internal static CombatSkillResourceCosts ApplyStartupDiscount(BattleUnitState unit,
        SkillDefinition skill, CombatSkillResourceCosts costs)
    {
        if (unit == null || skill?.CombatProfile == null || skill.SkillTypeKind != SkillTypeKind.Active
            || costs.ApCost < 1 || costs.StaminaCost <= 0 || !unit.ProfessionStartupDiscountEligible
            || unit.CurrentSkillProgressionEligibility == SkillProgressionEligibility.Ineligible
            || !unit.ProfessionCoreAssignments.TryGetValue(skill.SkillId, out StringName profession)) return costs;
        int percent = 0;
        foreach (ActiveProfessionFeature feature in unit.ProfessionFeatures)
            if (feature.SourceProfessionId == profession
                && feature.Effect is ProfessionStaminaDiscountEffect discount
                && skill.HasTag(discount.RequiredSkillTag))
                percent = Math.Max(percent, discount.Percent);
        if (percent <= 0) return costs;
        int paid = (int)Math.Max(1L, ((long)costs.StaminaCost * (100 - percent) + 99) / 100);
        return costs with { StaminaCost = paid };
    }

    internal static int SaveBonusDelta(BattleUnitState unit, StringName saveTag, int peerPositiveBonus)
    {
        int bonus = 0;
        if (unit != null)
            foreach (ActiveProfessionFeature feature in unit.ProfessionFeatures)
                if (feature.Effect is ProfessionSaveBonusEffect save && save.SaveTags.Contains(saveTag))
                    bonus = Math.Max(bonus, save.Bonus);
        return Math.Max(0, bonus - peerPositiveBonus);
    }
}
