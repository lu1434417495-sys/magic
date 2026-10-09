using System;
using System.Linq;

// One immediate spell contact. Ordered, area, movement and weapon effects require
// their own fact contracts; animation selection never changes their settlement.
internal static class BattleUnitSpellContentRules
{
    internal static bool Supports(SkillDefinition skill)
    {
        var profile = skill?.CombatProfile;
        if (profile == null || profile.TargetModeKind != BattleTargetMode.Unit
            || profile.TargetSelectionModeKind != BattleTargetSelectionMode.SingleUnit
            || profile.MinTargetCount != 1 || profile.MaxTargetCount != 1 || profile.AllowRepeatTarget
            || profile.AttackDeliveryKind != BattleSpellAttackDeliveryKind.ProjectileSpell
            || profile.ProjectileKindTyped != CombatProjectileKind.Magical
            || profile.SpecialResolutionProfileId != "" || profile.CastVariants.Count != 0
            || profile.RearAttack != null || profile.Windup != null || profile.ApproachAttack != null
            || profile.LineThroughAttack != null || profile.SequentialLineHit != null
            || profile.DirectionalPiercing != null || profile.RangedWeaponReaction != null
            || profile.SpellReaction != null
            || profile.GroundPresentationStyle != BattleGroundPresentationStyle.None)
            return false;
        for (int level = 0; level <= Math.Max(0, skill.MaxLevel); level++)
        {
            var effects = profile.EffectDefinitions.Where(effect => effect.IsUnlockedAtSkillLevel(level)).ToArray();
            if (profile.GetEffectiveCastingTimeTu(level) != 0 || profile.GetEffectiveAreaPattern(level) != "single"
                || profile.GetEffectiveAttackResolutionMode(level) == CombatSkillAttackResolutionMode.DirectEffect
                || effects.Count(effect => effect.EffectKind == BattleEffectKind.Damage) != 1
                || effects.Any(effect => effect.EffectKind is not (BattleEffectKind.Damage
                        or BattleEffectKind.Status or BattleEffectKind.ApplyStatus)
                    || effect.ResolveAsWeaponAttack || effect.AddWeaponDice || effect.RequiresWeapon
                    || effect.EffectTargetTeamFilter == "self"
                    || effect.SaveDc > 0 || effect.SaveDcModeKind == BattleSaveDcMode.CasterSpell))
                return false;
        }
        return true;
    }

    internal static bool Enabled(SkillDefinition skill) =>
        !string.IsNullOrEmpty(skill?.CombatProfile?.AnimationProfileId) && Supports(skill);
}
