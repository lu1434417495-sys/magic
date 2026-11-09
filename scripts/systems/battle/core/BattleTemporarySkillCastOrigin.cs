using System.Collections.Generic;
using Godot;

internal sealed record BattleTemporarySkillCastOrigin(
    StringName GrantId, StringName SkillId, int SkillLevel, StringName BindingId,
    StringName InstanceId, StringName EffectiveInstanceKey, StringName RequiredTraitId)
{
    internal static BattleTemporarySkillCastOrigin FromGrant(BattleTemporarySkillGrant grant) => grant == null ? null
        : new(grant.GrantId, grant.SkillId, grant.SkillLevel, grant.SourceBindingId,
            grant.SourceEquipmentInstanceId, grant.SourceEffectiveInstanceKey, grant.RequiredTraitId);
    internal bool SourceIsPresent(BattleUnitState unit) => unit?.IsAlive() == true
        && BattleTemporarySkillRules.SourceIsPresent(unit, BindingId, InstanceId, EffectiveInstanceKey)
        && (RequiredTraitId == "" || unit.HasEffectiveTrait(RequiredTraitId));
    internal Dictionary<string, object> ToPlainSnapshot() => new()
    {
        ["grant_id"] = GrantId.ToString(), ["skill_id"] = SkillId.ToString(), ["level"] = SkillLevel,
        ["binding_id"] = BindingId.ToString(), ["instance_id"] = InstanceId.ToString(),
        ["effective_instance_key"] = EffectiveInstanceKey.ToString(), ["required_trait_id"] = RequiredTraitId.ToString(),
    };
}
