using System.Collections.Generic;

internal interface IBattleEquipmentRangedRuntime
{
    BattleEquipmentWeaponBurstPlan PrepareWeaponBurst(
        BattleUnitState source, BattleUnitState target, CombatEffectDefinition effect,
        DamageResolutionContext context);

    int ResolveMainDirectDamageMultiplierPercent(
        BattleUnitState source,
        BattleUnitState target,
        DamageResolutionContext context
    );

    AttackEffectResolutionResult ResolveAfterMainDirectDamage(
        BattleUnitState source,
        BattleUnitState target,
        IReadOnlyList<CombatEffectDefinition> effects,
        DamageResolutionContext context,
        AttackEffectResolutionResult parentResult,
        Godot.Vector2I targetCoordAtResolutionStart
    );
}
