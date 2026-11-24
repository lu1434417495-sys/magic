internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal bool TryDeferSpellCompletion(BattleUnitState unit, BattleEquipmentSpellCast cast)
    {
        var root = _runtime?._attackActionCoordinator.CurrentRootDamageState;
        if (root == null) return false;
        root.RegisterSpellCompletion(unit.unit_id, cast);
        return true;
    }
}
