using Godot;

internal static class BattleSkillSpellClassificationRules
{
    private static readonly StringName TagMagic = "magic";
    private static readonly StringName DeliveryProjectileSpell = "projectile_spell";
    private static readonly StringName DeliverySpell = "spell";

    internal static bool IsNormalSpell(SkillDefinition skill)
    {
        if (skill?.CombatProfile == null || skill.SkillTypeKind != SkillTypeKind.Active
            || skill.LearnSourceKind == SkillLearnSourceKind.Internal) return false;
        foreach (var tag in skill.Tags)
            if (tag == TagMagic) return true;
        foreach (var category in skill.CombatProfile.DeliveryCategories)
            if (category == DeliveryProjectileSpell || category == DeliverySpell) return true;
        return skill.CombatProfile.HasSpellFateControl();
    }
}
