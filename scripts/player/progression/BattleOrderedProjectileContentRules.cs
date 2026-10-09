using System.Linq;

internal static class BattleOrderedProjectileContentRules
{
    // One magical damage result per selected slot; neither weapon combos nor chains.
    internal static bool Supports(SkillDefinition skill)
    {
        var profile = skill?.CombatProfile;
        if (profile == null || !BattleTargetSlotCostRules.UsesOrderedTargetSlots(skill)
            || profile.ProjectileKindTyped != CombatProjectileKind.Magical
            || profile.AttackResolutionModeKind != CombatSkillAttackResolutionMode.ForceHitNoCrit
            || profile.SpecialResolutionProfileId != "" || profile.CastVariants.Count != 0
            || profile.RearAttack != null || profile.Windup != null) return false;
        return profile.EffectDefinitions.Count > 0 && profile.EffectDefinitions.All(effect =>
            effect.EffectKind == BattleEffectKind.Damage && !effect.AddWeaponDice && !effect.ResolveAsWeaponAttack);
    }

    internal static bool Enabled(SkillDefinition skill) =>
        skill?.CombatProfile?.AnimationProfileId != "" && Supports(skill);
}
