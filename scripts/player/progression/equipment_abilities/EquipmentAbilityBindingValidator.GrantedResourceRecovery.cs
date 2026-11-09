using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class EquipmentAbilityBindingValidator
{
    internal static void ValidateGrantedResourceRecoveries(EquipmentAbilityBindingImportModel binding, EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recovery in binding.granted_resource_recoveries)
        {
            var grant = recovery == null ? null : binding.granted_actions.FirstOrDefault(x => x.granted_action_id == recovery.granted_action_id);
            bool valid = recovery != null && recovery.mp_amount >= 0 && recovery.mp_amount <= 1000000
                && recovery.hp_max_percent >= 0 && recovery.hp_max_percent <= 100
                && recovery.mp_max_percent >= 0 && recovery.mp_max_percent <= 100
                && (Convert.ToInt32(recovery.mp_amount > 0) + Convert.ToInt32(recovery.hp_max_percent > 0)
                    + Convert.ToInt32(recovery.mp_max_percent > 0)) == 1
                && !string.IsNullOrWhiteSpace(recovery.granted_action_id)
                && ids.Add(recovery.granted_action_id) && grant != null && grant.max_uses_per_period > 0
                && context.KnownSkillDefinitions.TryGetValue(grant.skill_id, out SkillDefinition skill)
                && skill.CombatProfile != null && skill.CombatProfile.TargetSelectionMode == "self"
                && skill.CombatProfile.EffectDefinitions.Count == 0;
            if (!valid) EquipmentAbilityContentRegistry.AddError(errors, "EQA_GRANTED_RESOURCE_RECOVERY_INVALID",
                EquipmentAbilityContentRegistry.BindingPath(binding) + ".granted_resource_recoveries",
                "Recovery requires a distinct limited self-targeted granted action and exactly one positive bounded flat MP, maximum HP percent, or maximum MP percent.");
        }
    }
}
