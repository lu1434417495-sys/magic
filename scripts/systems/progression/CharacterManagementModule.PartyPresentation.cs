using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class CharacterManagementModule : IPartyManagementViewQuery
{
    PartyManagementMemberView IPartyManagementViewQuery.CaptureMemberView(
        StringName memberId,
        PartyMemberState detachedMember,
        int worldStep,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings
    )
    {
        EquipmentState equipment = detachedMember.equipment_state;
        AttributeSnapshot effective = GetMemberAttributeSnapshotForEquipmentView(memberId, equipment);

        BattleEffectiveTraitProjection traits = BattleEffectiveTraitProjection.Empty;
        GearSetEvaluationSnapshot gear;
        if (_character_trait_service != null && memberId != "")
        {
            EffectiveTraitSet set = _character_trait_service.BuildEffectiveTraits(memberId, equipment, out gear);
            traits = new BattleEffectiveTraitProjection(set.ToBattleEffectiveInstances());
        }
        else
            gear = EvaluateGearSets(memberId, equipment);

        IReadOnlyList<GearSetGrantedActionSummary> gearSetGrantedActions =
            equipmentAbilityBindings != null && equipmentAbilityBindings.Count > 0
                ? GearSetGrantedActionProjection.Build(
                    gear,
                    equipment,
                    equipmentAbilityBindings,
                    _trait_def_index,
                    _item_def_view,
                    _skill_definition_index,
                    worldStep >= 0 ? worldStep : 0
                )
                : Array.Empty<GearSetGrantedActionSummary>();

        GDictionary identity = GetIdentitySummaryForMember(memberId)?.Duplicate(true) ?? new GDictionary();
        int offers = GetPromotionOffers(memberId).Count;
        PracticeTrackSnapshot mp = null, aura = null;
        PartyMemberState member = GetMemberState(memberId);
        if (member?.progression != null && _practice_definitions != null)
        {
            AttributeSnapshot permanent = GetPermanentPracticeAttributes(memberId);
            PracticeGrowthService service = _build_practice_growth_service();
            mp = service.Describe(member, PracticeGrowthResource.Mp, permanent, effective);
            aura = service.Describe(member, PracticeGrowthResource.Aura, permanent, effective);
        }

        return new PartyManagementMemberView(detachedMember, effective,
            traits.GetInstancesReadView(), gear, identity, offers, mp, aura, gearSetGrantedActions);
    }
}
