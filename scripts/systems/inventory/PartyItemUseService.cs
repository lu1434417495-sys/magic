using System;
using System.Collections.Generic;
using Godot;

public class PartyItemUseService
{
    private PartyState _party_state = new();
    private Dictionary<StringName, ItemDefinition> _itemDefinitions = new();
    private Dictionary<StringName, SkillDefinition> _skill_definitions = new();
    private PartyWarehouseService _warehouse_service;
    private ICharacterSkillLearningGateway _skillLearningGateway;

    internal sealed class PartyItemUseOptions
    {
        public bool ConfirmPracticeReplacement { get; }

        public PartyItemUseOptions(bool confirmPracticeReplacement = false)
        {
            ConfirmPracticeReplacement = confirmPracticeReplacement;
        }

    }

    internal sealed class PartyItemUseResult
    {
        public bool Success { get; private set; }
        public StringName Reason { get; private set; }
        public StringName ItemId { get; }
        public StringName MemberId { get; }
        public StringName SkillId { get; private set; }
        public StringName PracticeAffixId { get; private set; }
        public int ConsumedQuantity { get; private set; }
        public bool NeedsConfirmation { get; private set; }
        public PracticeSkillLearnStatus PracticeReplacementStatus { get; private set; }

        private PartyItemUseResult(StringName itemId, StringName memberId)
        {
            Success = false;
            Reason = "invalid_request";
            ItemId = itemId;
            MemberId = memberId;
            SkillId = "";
            PracticeAffixId = "";
            ConsumedQuantity = 0;
            NeedsConfirmation = false;
            PracticeReplacementStatus = PracticeSkillLearnStatus.NonPractice();
        }

        public static PartyItemUseResult Create(StringName itemId, StringName memberId) =>
            new(itemId, memberId);

        public PartyItemUseResult WithReason(string reason)
        {
            Reason = new StringName(reason ?? "");
            return this;
        }

        public PartyItemUseResult WithSkill(StringName skillId)
        {
            SkillId = ProgressionDataUtils.to_string_name(skillId);
            return this;
        }

        public PartyItemUseResult WithPracticeAffix(StringName affixId)
        {
            PracticeAffixId = ProgressionDataUtils.to_string_name(affixId);
            return this;
        }

        public PartyItemUseResult WithConfirmationRequired(PracticeSkillLearnStatus status)
        {
            Reason = "practice_replacement_confirmation_required";
            NeedsConfirmation = true;
            PracticeReplacementStatus = status ?? PracticeSkillLearnStatus.NonPractice();
            return this;
        }

        public PartyItemUseResult WithSuccess(int consumedQuantity)
        {
            Success = true;
            Reason = "ok";
            ConsumedQuantity = Mathf.Max(consumedQuantity, 0);
            return this;
        }
    }

    public void Setup(
        PartyState partyState,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        PartyWarehouseService warehouseService,
        ICharacterSkillLearningGateway skillLearningGateway
    )
    {
        _party_state = partyState ?? new PartyState();
        _itemDefinitions = itemDefinitions != null
            ? new Dictionary<StringName, ItemDefinition>(itemDefinitions)
            : new Dictionary<StringName, ItemDefinition>();
        _skill_definitions = skillDefinitions != null
            ? new Dictionary<StringName, SkillDefinition>(skillDefinitions)
            : new Dictionary<StringName, SkillDefinition>();
        _warehouse_service = warehouseService;
        _skillLearningGateway = skillLearningGateway;
    }

    public void Dispose()
    {
        _party_state = null;
        _itemDefinitions.Clear();
        _skill_definitions.Clear();
        _warehouse_service = null;
        _skillLearningGateway = null;
    }

    internal PartyItemUseResult UseItemTyped(
        StringName itemId,
        StringName memberId,
        PartyItemUseOptions options = null
    )
    {
        var normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        var normalizedMemberId = ProgressionDataUtils.to_string_name(memberId);
        var result = PartyItemUseResult.Create(normalizedItemId, normalizedMemberId);

        if (normalizedItemId == "" || normalizedMemberId == "")
            return result;
        if (_party_state == null || _warehouse_service == null || _skillLearningGateway == null)
            return result.WithReason("service_unavailable");

        if (!TryGetItemDef(normalizedItemId, out var itemDef))
            return result.WithReason("missing_item_def");
        if (!itemDef.IsSkillBook() && !itemDef.IsPracticeAffixScroll())
            return result.WithReason("item_not_usable");

        var memberState = _party_state.GetMemberState(normalizedMemberId);
        if (memberState == null || memberState.progression == null)
            return result.WithReason("missing_member");
        if (_warehouse_service.CountItem(normalizedItemId) <= 0)
            return result.WithReason("missing_inventory");

        if (itemDef.IsPracticeAffixScroll())
        {
            StringName affixId = itemDef.GrantedPracticeAffixId;
            result.WithPracticeAffix(affixId);

            WarehouseState warehouseSnapshot =
                _warehouse_service.CaptureWarehouseStateForTransaction();

            PartyWarehouseService.WarehouseRemoveItemResult removeScroll =
                _warehouse_service.RemoveItemTyped(normalizedItemId, 1);
            if (removeScroll.RemovedQuantity != 1)
                return result.WithReason("consume_failed");

            if (
                !_skillLearningGateway.TryComprehendPracticeAffix(
                    normalizedMemberId,
                    affixId,
                    out string affixError
                )
            )
            {
                _warehouse_service.RestoreWarehouseStateForTransaction(warehouseSnapshot);
                return result.WithReason(
                    string.IsNullOrEmpty(affixError) ? "comprehend_failed" : affixError
                );
            }

            return result.WithSuccess(1);
        }

        var skillId = itemDef.GrantedSkillId;
        result.WithSkill(skillId);
        if (!TryGetSkillDefinition(skillId, out _))
            return result.WithReason("missing_skill_def");

        options ??= new PartyItemUseOptions();
        var practiceStatus = GetPracticeSkillLearnStatus(normalizedMemberId, skillId);
        bool needsReplacement = practiceStatus.NeedsReplacement;
        bool confirmed = options.ConfirmPracticeReplacement;
        if (needsReplacement && !confirmed)
            return result.WithConfirmationRequired(practiceStatus);

        if (
            !_skillLearningGateway.LearnSkill(
                normalizedMemberId,
                skillId,
                options.ConfirmPracticeReplacement
            )
        )
            return result.WithReason("learn_failed");

        var removeResult = _warehouse_service.RemoveItemTyped(normalizedItemId, 1);
        if (removeResult.RemovedQuantity <= 0)
            return result.WithReason("consume_failed");

        return result.WithSuccess(removeResult.RemovedQuantity);
    }

    private bool TryGetItemDef(StringName itemId, out ItemDefinition itemDefinition)
    {
        var normalizedItemId = ProgressionDataUtils.to_string_name(itemId);
        if (normalizedItemId != "")
            return _itemDefinitions.TryGetValue(normalizedItemId, out itemDefinition);
        itemDefinition = null;
        return false;
    }

    private bool TryGetSkillDefinition(StringName skillId, out SkillDefinition skillDefinition)
    {
        var normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
        if (normalizedSkillId != "")
            return _skill_definitions.TryGetValue(normalizedSkillId, out skillDefinition);
        skillDefinition = null;
        return false;
    }

    private PracticeSkillLearnStatus GetPracticeSkillLearnStatus(
        StringName memberId,
        StringName skillId
    )
    {
        if (_skillLearningGateway == null)
            return PracticeSkillLearnStatus.NonPractice();
        return _skillLearningGateway.GetPracticeSkillLearnStatus(memberId, skillId)
            ?? PracticeSkillLearnStatus.NonPractice();
    }
}
