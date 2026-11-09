using Godot;

public partial class CharacterManagementModule : IPartyManagementViewQuery
{
    PracticeTrackSnapshot IPartyManagementViewQuery.GetPracticeSnapshot(StringName memberId, PracticeGrowthResource resource) =>
        GetPracticeSnapshot(memberId, resource);
    int IPartyManagementViewQuery.GetPromotionOfferCount(StringName memberId) =>
        GetPromotionOffers(memberId).Count;
}
