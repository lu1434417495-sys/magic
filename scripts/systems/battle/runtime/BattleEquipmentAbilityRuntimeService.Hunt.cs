internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    private static bool ObserveHuntDamage(BattleEquipmentAbilityDamageAppliedContext context)
    {
        BattleEquipmentHuntRules.ObserveWeaponDamage(context);
        return false;
    }
}
