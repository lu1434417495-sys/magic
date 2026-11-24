internal interface IBattleCounterattackWeaponAttackDefinitionProvider
{
    bool TryResolve(
        BattleState state,
        BattleUnitReadView sourceUnit,
        BattleCounterattackCapability capability,
        out BattleImmediateWeaponAttackDefinition definition
    );
}
