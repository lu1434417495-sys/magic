using System;
using System.Linq;

internal enum BattleRangedShotControl { None, Pin, Stagger }

internal static class BattleRangedShotContentRules
{
    // One immediate attack roll using the current weapon's projectile, with either
    // weapon dice or authored fixed damage, optionally followed by a supported status.
    // Multi-hit/movement actions need their own ordered facts.
    internal static bool Supports(SkillDefinition skill)
    {
        var profile = skill?.CombatProfile;
        if (profile == null || profile.TargetModeKind != BattleTargetMode.Unit
            || profile.TargetSelectionModeKind != BattleTargetSelectionMode.SingleUnit
            || profile.MinTargetCount != 1 || profile.MaxTargetCount != 1
            || profile.ProjectileKindTyped != CombatProjectileKind.CurrentWeapon
            || profile.SpecialResolutionProfileId != "" || profile.CastVariants.Count != 0
            || profile.RearAttack != null || profile.Windup != null
            || profile.ApproachAttack != null || profile.LineThroughAttack != null
            || profile.SequentialLineHit != null || profile.DirectionalPiercing != null
            || profile.RangedWeaponReaction != null
            || profile.GroundPresentationStyle != BattleGroundPresentationStyle.None)
            return false;
        for (int level = 0; level <= Math.Max(0, skill.MaxLevel); level++)
        {
            var effects = profile.EffectDefinitions.Where(effect => effect.IsUnlockedAtSkillLevel(level)).ToArray();
            if (profile.GetEffectiveCastingTimeTu(level) != 0 || profile.GetEffectiveAreaPattern(level) != "single"
                || effects.Length is < 1 or > 2 || effects[0].EffectKind != BattleEffectKind.Damage) return false;
            bool weaponDamage = effects[0].AddWeaponDice && effects[0].ResolveAsWeaponAttack;
            bool fixedAttackDamage = !effects[0].AddWeaponDice && !effects[0].ResolveAsWeaponAttack
                && !effects[0].RequiresWeapon && effects[0].SaveDc <= 0
                && effects[0].SaveDcModeKind != BattleSaveDcMode.CasterSpell
                && profile.GetEffectiveAttackResolutionMode(level) != CombatSkillAttackResolutionMode.DirectEffect;
            if (!weaponDamage && !fixedAttackDamage) return false;
            if (effects.Length == 2 && (effects[1].EffectKind is not (BattleEffectKind.Status or BattleEffectKind.ApplyStatus)
                || (ControlForStatus(effects[1].StatusId) == BattleRangedShotControl.None
                    && effects[1].StatusId != "armor_break"))) return false;
        }
        return true;
    }

    internal static bool Enabled(SkillDefinition skill) =>
        skill?.CombatProfile?.AnimationProfileId != "" && Supports(skill);

    internal static BattleRangedShotControl ControlForStatus(Godot.StringName statusId) => statusId.ToString() switch
    {
        "pinned" => BattleRangedShotControl.Pin,
        "staggered" => BattleRangedShotControl.Stagger,
        _ => BattleRangedShotControl.None,
    };
}
