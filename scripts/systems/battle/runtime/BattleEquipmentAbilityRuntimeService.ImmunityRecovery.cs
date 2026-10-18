using System.Collections.Generic;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal IReadOnlyList<EquipmentImmunityRecoveryDefinition> CollectImmunityRecoveries(BattleUnitState target)
    {
        var result = new List<EquipmentImmunityRecoveryDefinition>();
        if (target?.IsAlive() != true) return result;
        foreach (var active in CollectActiveBindings(target))
            foreach (var profile in active.Binding.ImmunityRecoveries)
                if (profile.RequiredStatusId == "" || target.GetStatusEffect(profile.RequiredStatusId) != null)
                    result.Add(profile);
        return result.AsReadOnly();
    }
}

internal sealed partial class BattleEquipmentAttackModifierResolver
{
    System.Collections.Generic.IReadOnlyList<EquipmentImmunityRecoveryDefinition>
        IBattleEquipmentDamageQuery.CollectImmunityRecoveries(BattleUnitState target) =>
        _owner?.CollectImmunityRecoveries(target) ?? System.Array.Empty<EquipmentImmunityRecoveryDefinition>();
}
