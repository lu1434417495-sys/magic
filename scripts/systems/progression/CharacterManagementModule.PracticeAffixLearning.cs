#nullable enable

using Godot;

public sealed partial class CharacterManagementModule
{
    public bool TryComprehendPracticeAffix(
        StringName memberId,
        StringName affixId,
        out string errorCode
    )
    {
        errorCode = string.Empty;
        StringName normalizedMemberId = ProgressionDataUtils.to_string_name(memberId);
        StringName normalizedAffixId = ProgressionDataUtils.to_string_name(affixId);
        PartyMemberState? member = GetMemberState(normalizedMemberId);
        if (member?.progression == null || member.is_dead)
        {
            errorCode = "missing_or_dead_member";
            return false;
        }
        if (
            _practice_definitions == null
            || !_practice_definitions.Affixes.TryGetValue(
                normalizedAffixId,
                out PracticeAffixDefinition? affix
            )
            || affix == null
        )
        {
            errorCode = "unknown_practice_affix";
            return false;
        }
        if (!affix.IsWorldSecret)
        {
            errorCode = "practice_affix_not_world_secret";
            return false;
        }
        if (!member.progression.PracticeState.ComprehendedAffixIds.Add(normalizedAffixId))
        {
            errorCode = "affix_already_comprehended";
            return false;
        }

        PromotionAvailabilityRevision++;
        return true;
    }
}
