internal static class BattleOrbitContentRules
{
    internal static bool Supports(SkillDefinition skill) => skill?.CombatProfile?.RangedWeaponReaction != null
        && !string.IsNullOrEmpty(skill.CombatProfile.AnimationProfileId);
}
