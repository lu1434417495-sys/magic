using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class GameSession
{
    private Func<IReadOnlyList<StartingBoonDefinition>, StartingBoonDefinition> _startingBoonSelectorForTests;
    private bool _newGamePersistFailureForTests;

    internal void SetNewGamePersistFailureForTests(bool fail) => _newGamePersistFailureForTests = fail;

    internal void SetStartingBoonSelectorForTests(
        Func<IReadOnlyList<StartingBoonDefinition>, StartingBoonDefinition> selector) =>
        _startingBoonSelectorForTests = selector;

    internal IReadOnlyDictionary<StringName, StartingBoonDefinition> GetStartingBoonDefinitionsTyped() =>
        RequireContentSnapshot().StartingBoons;

    private bool ValidateStartingBoonReceipts(PartyState party)
    {
        foreach (PartyMemberState member in party.GetMemberStates())
        {
            StartingBoonReceipt receipt = member.StartingBoon;
            if (receipt != null && (!GetStartingBoonDefinitionsTyped().TryGetValue(
                receipt.BoonId, out StartingBoonDefinition definition)
                || definition.TierId != receipt.TierId))
                return false;
        }
        // Receipts are history, not a command to restore spent or removed rewards.
        return true;
    }

    internal int CreateNewSaveFromDraft(
        StringName worldGenerationId, StringName presetId, string presetName,
        CharacterCreationDraft draft, SealedNewGameSubmission submission)
    {
        if (draft == null || submission == null || !draft.HasRolled)
            return (int)Error.InvalidParameter;
        if (submission.Draft != null && !ReferenceEquals(submission.Draft, draft))
            return (int)Error.InvalidParameter;
        if (draft.IsSealed && submission.Draft == null && !submission.IsPersisted)
            return (int)Error.AlreadyExists;
        submission.Draft ??= draft;
        CharacterCreationDraft.Payload payload = draft.Snapshot();
        if (string.IsNullOrWhiteSpace(payload.DisplayName) || payload.RawAttributes.Count != 6)
            return (int)Error.InvalidData;
        foreach (string id in new[] { "strength", "agility", "constitution", "perception", "intelligence", "willpower" })
            if (!payload.RawAttributes.TryGetValue(id, out int value) || value is < 4 or > 14)
                return (int)Error.InvalidData;
        using GDictionary boundary = payload.ToDictionary();
        return CreateNewSaveCore(worldGenerationId, presetId, presetName, boundary, submission, draft);
    }

    private void SealStartingBoon(SealedNewGameSubmission submission)
    {
        PartyMemberState main = _party_state.GetMemberState(_party_state.GetResolvedMainCharacterMemberId());
        int luck = main.GetHiddenLuckAtBirth();
        var candidates = StartingBoonRules.GetCandidates(GetStartingBoonDefinitionsTyped(), main.race_id, luck);
        if (candidates.Count == 0)
            return;
        StartingBoonDefinition selected = _startingBoonSelectorForTests?.Invoke(candidates)
            ?? candidates[TrueRandomSeedService.RandiRange(0, candidates.Count - 1)];
        if (!candidates.Contains(selected))
            throw new InvalidOperationException("Starting boon selector returned an ineligible reward.");
        submission.Boon = selected;
        submission.Receipt = new StartingBoonReceipt(Guid.NewGuid().ToString("N"), selected.TierId, selected.Id, luck);
    }

    private int GrantStartingBoon(SealedNewGameSubmission submission)
    {
        StartingBoonDefinition boon = submission.Boon;
        if (boon == null)
            return (int)Error.Ok;
        PartyMemberState main = _party_state.GetMemberState(_party_state.GetResolvedMainCharacterMemberId());
        if (main == null || main.StartingBoon != null || main.race_id != boon.RaceId)
            return (int)Error.InvalidData;
        switch (boon.RewardKind)
        {
            case StartingBoonRewardKind.Trait:
                main.trait_instances.Add(TraitInstanceState.Create(
                    $"starting_boon_{submission.Receipt.DrawId}", boon.RewardId,
                    TraitSourceKind.Character, boon.Id));
                break;
            case StartingBoonRewardKind.Skill:
                var progression = new ProgressionService();
                progression.SetupDefinitions(main.progression, GetSkillDefinitionsTyped(), GetProfessionDefsTyped());
                if (!progression.LearnStartingBoonSkill(boon.RewardId, boon.BypassInitialLearningRequirements))
                    return RejectStartingLoadout(main, "starting_boon_skill_requirements");
                new StartingBoonResourceSupportService().ApplyInitialSupport(main, boon);
                break;
            case StartingBoonRewardKind.Equipment:
                if (!GrantStartingBoonEquipment(main, boon.RewardId))
                    return RejectStartingLoadout(main, "starting_boon_equipment");
                break;
            case StartingBoonRewardKind.Gold:
                _party_state.AddGold(boon.Amount);
                break;
            default:
                return (int)Error.InvalidData;
        }
        main.StartingBoon = submission.Receipt;
        return (int)Error.Ok;
    }

    private bool GrantStartingBoonEquipment(PartyMemberState member, StringName itemId)
    {
        if (!GetItemDefsTyped().TryGetValue(itemId, out ItemDefinition definition))
            return false;
        EquipmentInstanceState instance;
        WorldRuntimeData world = null;
        if (WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(definition))
        {
            using var worldLease = WorldDataPayloadLease();
            world = WorldRuntimeData.FromDictionary(worldLease.Value);
            if (world?.UniqueEquipmentPool == null
                || !world.UniqueEquipmentPool.TryTakeReserveByItem(itemId, out instance))
                return false;
        }
        else
        {
            StringName instanceId = AllocateEquipmentInstanceId();
            if (instanceId == "")
                return false;
            instance = EquipmentInstanceState.CreateInstance(itemId, instanceId);
        }
        foreach (StringName slot in definition.GetEquipmentSlotIdsTyped())
        {
            var occupied = definition.GetFinalOccupiedSlotIdsTyped(slot);
            bool free = true;
            foreach (StringName occupiedSlot in occupied)
                if (member.equipment_state.GetEntryForSlot(occupiedSlot) != null)
                    free = false;
            if (!free || !member.equipment_state.SetEquippedEntry(slot, itemId, occupied, instance))
                continue;
            if (world != null)
                ReplaceWorldDataOwnedPlain(world.BuildSaveSnapshotPlain());
            return true;
        }
        return false;
    }

    private bool GrantStartingBoonSupportWeapon(PartyMemberState member, StartingBoonDefinition boon)
    {
        if (boon == null || boon.SupportWeaponId == "")
            return true;
        EquipmentEntryState mainHand = member.equipment_state.GetEntryForSlot("main_hand");
        if (mainHand?.item_id == boon.SupportWeaponId)
            return true;
        StringName instanceId = AllocateEquipmentInstanceId();
        if (instanceId == "")
            return false;
        var warehouse = new PartyWarehouseService();
        warehouse.Setup(_party_state, GetItemDefsTyped(), AllocateEquipmentInstanceId);
        return warehouse.AddEquipmentInstanceTyped(
            EquipmentInstanceState.CreateInstance(boon.SupportWeaponId, instanceId)).AddedQuantity == 1;
    }
}
