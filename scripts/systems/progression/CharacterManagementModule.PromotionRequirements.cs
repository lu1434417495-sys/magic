using Godot;

public sealed partial class CharacterManagementModule
{
    public PromotionRequirementProgress GetPromotionRequirementProgress(StringName memberId,
        StringName professionId, StringName triggerSkillId = default)
    {
        PartyMemberState member = GetMemberState(memberId);
        return member?.progression == null || member.is_dead ? null
            : BuildProgressionService(member.progression)
                .GetPromotionRequirementProgress(professionId, triggerSkillId);
    }
}
