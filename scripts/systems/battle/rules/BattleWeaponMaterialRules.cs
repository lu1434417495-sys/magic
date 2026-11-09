using Godot;

internal static class BattleWeaponMaterialRules
{
    internal static WeaponMaterialKind ResolvePhysicalWeaponMaterial(StringName damageTag,
        CombatEffectDefinition effect, DamageResolutionContext context)
    {
        if (!DamageTagContentRules.IsPhysicalDamageTag(DamageTagContentRules.ToDamageTagKind(damageTag))
            || context?.DamageOriginKind is not (BattleDamageOriginKind.MainDirectEffect or BattleDamageOriginKind.EquipmentTriggeredSkill)
            || context?.AttackAction?.DeliveryKind is not (BattleAttackDeliveryKind.MeleeWeapon or BattleAttackDeliveryKind.RangedWeapon))
            return WeaponMaterialKind.Unspecified;
        if (context.SourceFacts.HuntPlan is BattleHuntSegmentPlan plan)
            foreach (var source in plan.Sources)
                if (source.Specialized && source.Source.Profile.SilverPhysicalVsSpecialized)
                    return WeaponMaterialKind.Silver;
        return effect?.UseWeaponPhysicalDamageTag == true ? context.SourceFacts.WeaponMaterial : WeaponMaterialKind.Unspecified;
    }

    internal static bool Bypasses(BattleStatusEffectState status, StringName damageTag,
        CombatEffectDefinition effect, DamageResolutionContext context) =>
        status?.MitigationBypassWeaponMaterial is WeaponMaterialKind required
        && ResolvePhysicalWeaponMaterial(damageTag, effect, context) == required;
}
