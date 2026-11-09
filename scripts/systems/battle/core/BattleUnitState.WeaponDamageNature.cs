public partial class BattleUnitState
{
    public DamageNatureKind WeaponDamageNature
    {
        get
        {
            BattleUnitWeaponProjectionReadView weapon =
                GetWeaponProjectionReadViewTyped();
            return weapon.OwnerPresent
                ? weapon.Values.DamageNature
                : DamageNatureKind.Unknown;
        }
    }
}
