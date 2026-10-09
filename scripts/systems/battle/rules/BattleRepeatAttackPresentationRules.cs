using System.Collections.Generic;

internal static class BattleRepeatAttackPresentationRules
{
    internal static BattleRepeatAttackPresentationStyle Resolve(
        BattleUnitState source,
        IReadOnlyList<CombatEffectDefinition> effects,
        CombatEffectDefinition repeatEffect)
    {
        if (source == null
            || repeatEffect?.EffectKind is not (BattleEffectKind.RepeatAttackUntilFail
                or BattleEffectKind.FixedRepeatAttack)
            || !BattleAttackDeliveryRules.IncludesWeaponDamage(effects)
            || !BattleRangeService.UnitHasMeleeWeapon(source))
            return BattleRepeatAttackPresentationStyle.None;

        return BattleRepeatAttackPresentationStyle.MeleeWeapon;
    }
}
