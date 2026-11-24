using System;
using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentDefenseActivationRules
{
    internal static string SourceKey(BattleEquipmentAbilitySourceReadView source, StringName bindingId, StringName profileId) =>
        $"{source.EffectiveInstanceKey}\u001f{bindingId}\u001f{profileId}";

    internal static StringName ActivationSkill(EquipmentDefenseProfileDefinition profile) => profile switch
    {
        EquipmentPreparedGuardDefenseDefinition p => p.ActivationSkillId,
        EquipmentFortressFormDefenseDefinition p => p.ActivationSkillId,
        EquipmentCoverInterceptionDefenseDefinition p => p.ActivationSkillId,
        EquipmentDamageRedirectDefenseDefinition p => p.ActivationSkillId,
        EquipmentTemporaryAllyDefenseDefinition p => p.ActivationSkillId,
        EquipmentTemporaryAllyRallyDefinition p => p.ActivationSkillId,
        _ => new StringName(""),
    };

    internal static bool CanPrepare(BattleUnitState unit, EquipmentAbilityBindingDefinition binding,
        BattleEquipmentAbilitySourceReadView equipmentSource, StringName skillId, int now, out StringName reason)
    {
        reason = "";
        foreach (var profile in binding.GetProfiles<EquipmentDefenseProfileDefinition>())
        {
            if (ActivationSkill(profile) != skillId) continue;
            string key = SourceKey(equipmentSource, binding.BindingId, profile.ProfileId);
            if (unit.EquipmentDefenseState.Preparations.ContainsKey(key)) { reason = "defense_already_prepared"; return false; }
            if (profile is EquipmentPreparedGuardDefenseDefinition guard)
            {
                if (guard.OpportunityGroupId != "" && unit.EquipmentDefenseState.SpentOpportunityGroups.Contains(guard.OpportunityGroupId.ToString()))
                { reason = "defense_opportunity_spent"; return false; }
                string budget = BattleEquipmentDefenseRules.CooldownKey(binding.BindingId, profile);
                if (unit.EquipmentDefenseState.CooldownUntilTu.GetValueOrDefault(budget) > now)
                { reason = "defense_cooldown"; return false; }
                // A weaker preparation cannot overwrite the team protection already paid for.
                foreach (var existing in unit.EquipmentDefenseState.Sources)
                    if (existing.Profile is EquipmentPreparedGuardDefenseDefinition previous
                        && previous.OpportunityGroupId == guard.OpportunityGroupId
                        && previous.ReplacementPriority > guard.ReplacementPriority
                        && unit.EquipmentDefenseState.Preparations.ContainsKey(existing.Key))
                    { reason = "stronger_defense_prepared"; return false; }
            }
        }
        return true;
    }

}
