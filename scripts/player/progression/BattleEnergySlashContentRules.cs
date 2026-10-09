using System;
using System.Linq;

// An immediate, single-target slash with its own damage dice. Visual selection
// never changes delivery, hit checks, costs, or the skill's target footprint.
internal static class BattleEnergySlashContentRules
{
    internal static bool Supports(SkillDefinition skill)
    {
        var profile = skill?.CombatProfile;
        if (profile == null || profile.TargetModeKind != BattleTargetMode.Unit
            || profile.TargetSelectionModeKind != BattleTargetSelectionMode.SingleUnit
            || profile.MinTargetCount != 1 || profile.MaxTargetCount != 1
            || profile.SpecialResolutionProfileId != "" || profile.CastVariants.Count != 0
            || profile.RearAttack != null || profile.Windup != null || profile.ApproachAttack != null
            || profile.LineThroughAttack != null || profile.SequentialLineHit != null
            || profile.GroundPresentationStyle != BattleGroundPresentationStyle.None)
            return false;
        for (int level = 0; level <= Math.Max(0, skill.MaxLevel); level++)
        {
            var effects = profile.EffectDefinitions.Where(effect => effect.IsUnlockedAtSkillLevel(level)).ToArray();
            if (profile.GetEffectiveCastingTimeTu(level) != 0 || profile.GetEffectiveAreaPattern(level) != "single"
                || effects.Length != 1 || effects[0].EffectKind != BattleEffectKind.Damage
                || effects[0].DamageTag != "physical_slash" || effects[0].AddWeaponDice
                || effects[0].RequiresWeapon
                || effects[0].SaveDc > 0 || effects[0].SaveDcModeKind == BattleSaveDcMode.CasterSpell
                || profile.GetEffectiveAttackResolutionMode(level) == CombatSkillAttackResolutionMode.DirectEffect)
                return false;
        }
        return true;
    }

    internal static bool Enabled(SkillDefinition skill) =>
        skill?.CombatProfile?.AnimationProfileId != "" && Supports(skill);
}
