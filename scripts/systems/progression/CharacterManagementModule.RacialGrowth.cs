using System.Collections.Generic;
using Godot;

public sealed partial class CharacterManagementModule
{
    internal bool AdvanceRacialGrowthToWorldStep(int worldStep)
    {
        bool changed = false;
        foreach (string memberKey in _party_state.member_states.GetSortedIdStrings())
        {
            var member = _party_state.GetMemberState(new StringName(memberKey));
            if (!RacialGrowthService.AdvanceToWorldStep(member, _progression_identity_catalog, worldStep))
                continue;
            _clamp_member_vitals_to_current_attribute_snapshot(member);
            changed = true;
        }
        return changed;
    }

    private bool HasValidRacialGrowthRewards(StringName memberId, IEnumerable<PendingCharacterRewardEntry> entries)
    {
        foreach (var entry in entries)
            if (entry?.EntryKind == PendingCharacterRewardEntryKind.RacialGrowth
                && !RacialGrowthService.CanGrant(GetMemberState(memberId), _progression_identity_catalog,
                    entry.target_id, entry.amount))
                return false;
        return true;
    }

    private static bool HasRacialGrowthReward(PendingCharacterReward reward)
    {
        if (reward != null)
            foreach (var entry in reward.entries)
                if (entry?.EntryKind == PendingCharacterRewardEntryKind.RacialGrowth)
                    return true;
        return false;
    }
}
