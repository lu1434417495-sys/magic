using System.Collections.Generic;
using Godot;

internal static class EquipmentHuntProfileValidation
{
    internal static void ValidateGraph(IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        foreach (var binding in bindings.Values)
            foreach (var profile in binding.GetProfiles<EquipmentHuntProfileDefinition>())
            {
                string path = "bindings." + binding.BindingId + ".hunt_profiles." + profile.ProfileId;
                if (profile.ControlProgressStatusId != "" && !context.KnownStatusIds.Contains(profile.ControlProgressStatusId))
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_CONTROL_STATUS_INVALID", path,
                        "control progress must reference a declared status identity");
                if (!System.Enum.IsDefined(profile.RetargetPolicy)
                    || profile.RetargetPolicy == EquipmentHuntRetargetPolicyKind.NextNormalAction && profile.RetargetTokenDurationTu != 0
                    || profile.RetargetPolicy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry
                        && (!profile.GrantRetargetToken || profile.RetargetTokenDurationTu <= 0))
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_RETARGET_POLICY_INVALID", path,
                        "retarget policy requires a supported lifetime and a valid designation owner");
                int capacity = 0;
                foreach (var candidate in bindings.Values)
                    foreach (var hunt in candidate.GetProfiles<EquipmentHuntProfileDefinition>())
                        if (hunt.LogicalGroupId == profile.LogicalGroupId) capacity = System.Math.Max(capacity, hunt.ProgressCapacity);
                if (profile.RequiredProgress > capacity || profile.CaptureCompleteCost > capacity || profile.CaptureQuickCost > capacity)
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_PROGRESS_GATE_INVALID", path,
                        "progress threshold and capture costs must fit the declared logical group's capacity");
                bool markOwner = false;
                if (bindings.TryGetValue(profile.MarkBindingId, out var markBinding))
                    foreach (var owner in markBinding.GetProfiles<EquipmentHuntProfileDefinition>())
                        if (owner.LogicalGroupId == profile.LogicalGroupId && owner.MarkStateKey == profile.MarkStateKey
                            && owner.DesignateSkillId != "") markOwner = true;
                if (!markOwner)
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_MARK_OWNER_INVALID", path,
                        "logical mark must reference a binding with a matching designation profile");
                if (profile.DesignateSkillId != "")
                {
                    bool granted = false;
                    foreach (var action in binding.GrantedActions)
                        if (action.SkillId == profile.DesignateSkillId) granted = true;
                    if (!granted || !context.KnownSkillDefinitions.ContainsKey(profile.DesignateSkillId))
                        EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_DESIGNATE_INVALID", path,
                            "designation skill must be defined and granted by its binding");
                }
                if (profile.FormStatusId != "" && binding.ActivationStatusId != profile.FormStatusId)
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_FORM_INVALID", path,
                        "form profile must be gated by its declared activation status");
            }
    }
}
