internal static class BattleSkillSpellClassificationRules
{
    internal static bool IsNormalSpell(SkillDefinition skill)
    {
        if (skill?.CombatProfile == null || skill.SkillTypeKind != SkillTypeKind.Active
            || skill.LearnSourceKind == SkillLearnSourceKind.Internal) return false;
        foreach (var tag in skill.Tags)
            if (tag == "magic") return true;
        foreach (var category in skill.CombatProfile.DeliveryCategories)
            if (category == "projectile_spell" || category == "spell") return true;
        return skill.CombatProfile.HasSpellFateControl();
    }
}
