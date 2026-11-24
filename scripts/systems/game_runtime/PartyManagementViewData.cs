using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

// Capture-time queries only. The window never retains a runtime or query provider.
internal interface IPartyManagementViewQuery
{
    PartyManagementMemberView CaptureMemberView(
        StringName memberId,
        PartyMemberState detachedMember,
        int worldStep = 0,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null
    );
}

internal sealed record PartyManagementMemberView(
    PartyMemberState DetachedMember,
    AttributeSnapshot Attributes,
    IReadOnlyList<BattleEffectiveTraitInstanceReadView> EffectiveTraits,
    GearSetEvaluationSnapshot GearSets,
    GDictionary IdentitySummary,
    int PromotionOfferCount,
    PracticeTrackSnapshot MpPractice = null,
    PracticeTrackSnapshot AuraPractice = null,
    IReadOnlyList<GearSetGrantedActionSummary> GearSetGrantedActions = null
)
{
    public IReadOnlyList<GearSetGrantedActionSummary> GearSetGrantedActions { get; init; } =
        GearSetGrantedActions ?? Array.Empty<GearSetGrantedActionSummary>();
}

// Contains detached member facts and derived display values, never the party's save graph.
internal sealed record PartyManagementViewData(
    StringName LeaderMemberId,
    StringName MainCharacterMemberId,
    IReadOnlyList<StringName> ActiveMemberIds,
    IReadOnlyList<StringName> ReserveMemberIds,
    IReadOnlyDictionary<StringName, PartyManagementMemberView> Members
);

internal static class PartyManagementViewBuilder
{
    internal static PartyManagementViewData Capture(
        PartyState party,
        IPartyManagementViewQuery query = null,
        int worldStep = 0,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null
    )
    {
        if (party == null)
            return null;

        int normalizedWorldStep = worldStep >= 0 ? worldStep : 0;
        var members = new Dictionary<StringName, PartyManagementMemberView>();
        foreach (StringName key in party.member_states.Keys)
        {
            StringName memberId = ProgressionDataUtils.to_string_name(key);
            PartyMemberState member = party.GetMemberState(memberId)?.DuplicateState();
            if (memberId == "" || member == null)
                continue;
            members[memberId] = query?.CaptureMemberView(
                memberId,
                member,
                normalizedWorldStep,
                equipmentAbilityBindings
            ) ?? new PartyManagementMemberView(
                member,
                null,
                Array.Empty<BattleEffectiveTraitInstanceReadView>(),
                null,
                new GDictionary(),
                0
            );
        }
        return new PartyManagementViewData(
            party.leader_member_id,
            party.GetResolvedMainCharacterMemberId(),
            CopyMemberIds(party.active_member_ids),
            CopyMemberIds(party.reserve_member_ids),
            new ReadOnlyDictionary<StringName, PartyManagementMemberView>(members)
        );
    }

    private static IReadOnlyList<StringName> CopyMemberIds(IEnumerable<StringName> values)
    {
        var result = new List<StringName>();
        foreach (StringName value in values ?? Array.Empty<StringName>())
        {
            StringName memberId = ProgressionDataUtils.to_string_name(value);
            if (memberId != "")
                result.Add(memberId);
        }
        return result.AsReadOnly();
    }
}
