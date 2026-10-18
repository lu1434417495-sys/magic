internal interface IBattleEquipmentDefenseTransferSink
{
    void OnRedirectDamageCommitted(BattleUnitState attacker, BattleUnitState originalTarget,
        BattleUnitState protector, BattleEventBatch batch, DamagePacketId packetId, int hpDamage);
}
