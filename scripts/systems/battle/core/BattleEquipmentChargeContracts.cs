using System.Collections.Generic;
using Godot;

internal sealed record BattleEquipmentDamagePacket(string SourceKey, StringName ModifierId,
    StringName DamageTag, int DiceCount, int DiceSides);
internal interface IBattleEquipmentChargeDamagePort
{
    bool HasAbsorptionSource(BattleUnitState target);
    bool HasSequentialDamageSource(BattleUnitState source);
    bool HasPotentialSequentialDamageSource(BattleUnitState source) => true;
    bool TryAbsorb(BattleUnitState source, BattleUnitState target, DamageResolutionContext context,
        StringName damageTag, int hpDamage);
    void OnPrimaryHpDamage(BattleUnitState source, BattleUnitState target, DamageResolutionContext context,
        StringName damageTag, int hpDamage);
    BattleEquipmentDamagePacket TryDischarge(BattleUnitState source, BattleUnitState target,
        DamageResolutionContext context, int primaryHpDamage);
    BattleEquipmentDamagePacket TryMeleeBurst(BattleUnitState source, BattleUnitState target,
        DamageResolutionContext context);
    IReadOnlyList<BattleEquipmentDamagePacket> CollectResonances(BattleUnitState source, BattleState state,
        IReadOnlySet<StringName> submittedTags);
    bool IsPacketSourceActive(BattleUnitState source, string sourceKey);
}

