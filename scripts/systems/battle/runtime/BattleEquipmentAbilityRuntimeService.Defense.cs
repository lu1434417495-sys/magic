internal sealed partial class BattleEquipmentAbilityRuntimeService : IBattleEquipmentDefenseTransferSink
{
    internal bool SupportsIndependentDefensePreview(BattleUnitState unit)
    {
        foreach (var active in CollectActiveBindings(unit))
        {
            var binding = active.Binding;
            if (binding.Reactions.Count > 0 || binding.FatalIntercepts.Count > 0
                || binding.BattleResourceProfiles.Count > 0 || binding.NormalWeaponHitBonuses.Count > 0
                || binding.MitigationAuras.Count > 0 || binding.RescueRelocations.Count > 0
                || binding.IncomingDamageConversions.Count > 0 || binding.CheckAuras.Count > 0
                || binding.ChargeProfiles.Count > 0 || binding.MeleeBursts.Count > 0
                || binding.DamageResonances.Count > 0 || binding.TemporalProfiles.Count > 0
                || binding.SpellModifiers.Count > 0 || binding.RangedModifiers.Count > 0
                || binding.TemporaryHitPoints.Count > 0 || binding.EnvironmentalModifiers.Count > 0)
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
