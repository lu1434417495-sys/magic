using System;
using System.Linq;

// Eligibility for a presentation preset; weapon delivery remains a runtime fact.
internal static class BattleAuraRepeatAttackContentRules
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
                || effects.Length != 2 || effects[0].EffectKind != BattleEffectKind.Damage
                || !effects[0].AddWeaponDice || !effects[0].RequiresWeapon
                || effects[1].EffectKind is not (BattleEffectKind.RepeatAttackUntilFail or BattleEffectKind.FixedRepeatAttack))
                return false;
        }
        return true;
    }
}
