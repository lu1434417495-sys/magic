using System.Linq;

internal static class BattleSequentialLanceContentRules
{
    internal static bool Supports(SkillDefinition skill)
    {
        var combat = skill?.CombatProfile;
        return combat?.SequentialLineHit != null
            && combat.ProjectileKindTyped == CombatProjectileKind.Magical
            && combat.SpecialResolutionProfileId == "" && combat.CastVariants.Count == 0
            && combat.RearAttack == null && combat.Windup == null
            && combat.EffectDefinitions.Count > 0 && combat.EffectDefinitions.All(effect =>
                effect.EffectKind == BattleEffectKind.Damage && !effect.AddWeaponDice && !effect.ResolveAsWeaponAttack);
    }

    internal static bool Enabled(SkillDefinition skill) =>
        skill?.CombatProfile is { } combat && combat.AnimationProfileId != "" && Supports(skill);
}
