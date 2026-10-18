using System.Collections.Generic;

internal static class BattleAttackDeliveryRules
{
    internal static bool IsRangedAttack(BattleAttackDeliveryKind deliveryKind) =>
        deliveryKind == BattleAttackDeliveryKind.RangedWeapon
        || deliveryKind == BattleAttackDeliveryKind.ProjectileSpell;

    internal static bool IncludesWeaponDamage(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    ) =>
        BattleUnitSkillDefinitionExecutionRules
            .IncludesWeaponDamage(effectDefinitions);

    internal static BattleAttackDeliveryKind Resolve(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitWeaponProjectionReadView weaponProjection
    )
    {
        if (!IncludesWeaponDamage(effectDefinitions))
            return BattleAttackDeliveryKind.NonWeapon;
        if (
            !weaponProjection.OwnerPresent
            || weaponProjection.Values.AttackRange <= 0
        )
        {
            return BattleAttackDeliveryKind.Unknown;
        }
        return BattleWeaponRangeTypeNames.Parse(
            weaponProjection.Values.RangeType
        ) switch
        {
            BattleWeaponRangeTypeKind.Melee =>
                BattleAttackDeliveryKind.MeleeWeapon,
            BattleWeaponRangeTypeKind.Ranged =>
                BattleAttackDeliveryKind.RangedWeapon,
            _ => BattleAttackDeliveryKind.Unknown,
        };
    }


    internal static BattleAttackDeliveryKind Resolve(
        SkillDefinition skillDefinition,
        BattleUnitReadView source
    ) => Resolve(skillDefinition, null, source);

    internal static BattleAttackDeliveryKind Resolve(
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectiveEffectDefinitions,
        BattleUnitReadView source
    )
    {
        if (skillDefinition?.CombatProfile?.AttackDeliveryKind == BattleSpellAttackDeliveryKind.MeleeWeapon)
            return BattleAttackDeliveryKind.MeleeWeapon;
        if (
            skillDefinition?.CombatProfile?.AttackDeliveryKind
            == BattleSpellAttackDeliveryKind.ProjectileSpell
        )
        {
            return BattleAttackDeliveryKind.ProjectileSpell;
        }
        if (
            skillDefinition?.CombatProfile?.AttackDeliveryKind
            == BattleSpellAttackDeliveryKind.RangedWeapon
        )
        {
            return !source.IsValid
                    || source.WeaponAttackRange <= 0
                    || BattleWeaponRangeTypeNames.Parse(source.WeaponRangeType)
                        != BattleWeaponRangeTypeKind.Ranged
                ? BattleAttackDeliveryKind.Unknown
                : BattleAttackDeliveryKind.RangedWeapon;
        }
        return Resolve(
            effectiveEffectDefinitions
                ?? skillDefinition?.CombatProfile?.EffectDefinitions
                ?? System.Array.Empty<CombatEffectDefinition>(),
            source
        );
    }

    private static BattleAttackDeliveryKind Resolve(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitReadView source
    )
    {
        if (!IncludesWeaponDamage(effectDefinitions))
            return BattleAttackDeliveryKind.NonWeapon;
        if (!source.IsValid || source.WeaponAttackRange <= 0)
            return BattleAttackDeliveryKind.Unknown;
        return BattleWeaponRangeTypeNames.Parse(source.WeaponRangeType) switch
        {
            BattleWeaponRangeTypeKind.Melee => BattleAttackDeliveryKind.MeleeWeapon,
            BattleWeaponRangeTypeKind.Ranged => BattleAttackDeliveryKind.RangedWeapon,
            _ => BattleAttackDeliveryKind.Unknown,
        };
    }
}
