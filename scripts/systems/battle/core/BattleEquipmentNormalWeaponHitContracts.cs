using System.Collections.Generic;
using Godot;

internal sealed record BattleNormalWeaponHitPacket(
    string SourceKey, StringName ProfileId, StringName DamageTag, int DiceCount, int DiceSides, int Priority,
    bool HasWeaponDice = true, BattleAttackDeliveryKind DeliveryKind = BattleAttackDeliveryKind.MeleeWeapon);

internal interface IBattleEquipmentNormalWeaponHitPort
{
    IReadOnlyList<BattleNormalWeaponHitPacket> ConsumeNormalWeaponHitBonuses(BattleUnitState source,
        BattleUnitState target, BattleState state, bool hasWeaponDice, BattleAttackDeliveryKind delivery);
    bool IsNormalWeaponHitPacketActive(BattleUnitState source, BattleNormalWeaponHitPacket packet,
        BattleState state, BattleUnitState target);
}
