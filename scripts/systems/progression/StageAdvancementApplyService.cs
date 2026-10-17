using System.Collections.Generic;
using Godot;

public sealed class StageAdvancementApplyService
{
    private Dictionary<StringName, StageAdvancementDefinition> _stageAdvancementDefs = new();

    public void Setup(ProgressionIdentityCatalogData identityCatalog)
    {
        identityCatalog ??= new ProgressionIdentityCatalogData();
        _stageAdvancementDefs = new Dictionary<StringName, StageAdvancementDefinition>(
            identityCatalog.StageAdvancementDefs
        );
    }

    public bool AddStageAdvancementModifier(PartyMemberState memberState, StringName modifierId)
    {
        if (memberState == null || modifierId == "")
            return false;
        _stageAdvancementDefs.TryGetValue(modifierId, out StageAdvancementDefinition modifier);
        if (modifier == null || modifier.ModifierId != modifierId)
            return false;
        if (!StageAdvancementApplicabilityRules.AppliesToMember(modifier, memberState))
            return false;
        var activeIds = memberState.active_stage_advancement_modifier_ids;
        if (activeIds.Contains(modifierId))
            return false;
        activeIds.Add(modifierId);
        return true;
    }

    public bool RemoveStageAdvancementModifier(PartyMemberState memberState, StringName modifierId)
    {
        if (memberState == null || modifierId == "")
            return false;
        var activeIds = memberState.active_stage_advancement_modifier_ids;
        if (!activeIds.Contains(modifierId))
            return false;
        activeIds.Remove(modifierId);
        return true;
    }
}
