internal sealed partial class BattleEquipmentAbilityRuntimeService : IBattleEquipmentDefenseTransferSink
{
    internal bool SupportsIndependentDefensePreview(BattleUnitState unit)
    {
        foreach (var active in CollectActiveBindings(unit))
        {
            var binding = active.Binding;
            if (binding.Reactions.Count > 0 || binding.FatalIntercepts.Count > 0
                || binding.GetProfiles<EquipmentBattleResourceProfileDefinition>().Count > 0 || binding.GetProfiles<EquipmentNormalWeaponHitBonusDefinition>().Count > 0
                || binding.GetProfiles<EquipmentMitigationAuraDefinition>().Count > 0 || binding.GetProfiles<EquipmentRescueRelocationDefinition>().Count > 0
                || binding.GetProfiles<EquipmentIncomingDamageConversionDefinition>().Count > 0 || binding.GetProfiles<EquipmentCheckAuraDefinition>().Count > 0
                || binding.GetProfiles<EquipmentChargeProfileDefinition>().Count > 0 || binding.GetProfiles<EquipmentMeleeBurstDefinition>().Count > 0
                || binding.GetProfiles<EquipmentDamageResonanceDefinition>().Count > 0 || binding.GetProfiles<EquipmentTemporalProfileDefinition>().Count > 0
                || binding.GetProfiles<EquipmentSpellModifierDefinition>().Count > 0 || binding.GetProfiles<EquipmentRangedModifierDefinition>().Count > 0
                || binding.GetProfiles<EquipmentTemporaryHitPointDefinition>().Count > 0 || binding.GetProfiles<EquipmentEnvironmentalModifierDefinition>().Count > 0)
                return false;
        }
        return true;
    }

    public void OnRedirectDamageCommitted(BattleUnitState attacker, BattleUnitState originalTarget,
        BattleUnitState protector, BattleEventBatch batch, DamagePacketId packetId, int hpDamage)
    {
        if (protector == null || protector.IsAlive() || _runtime == null) return;
        batch ??= _runtime.CurrentEquipmentEventBatch;
        if (batch == null) return;
        _runtime.HandleUnitDefeatedByRuntimeEffect(protector, attacker, batch,
            $"{protector.display_name} 为 {originalTarget?.display_name} 承担伤害后倒下。",
            new BattleDefeatHandlingOptions(recordEnemyDefeatedAchievement: attacker != null));
    }
}
