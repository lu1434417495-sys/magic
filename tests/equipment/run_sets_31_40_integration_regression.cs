using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_sets_31_40_integration_regression : LifecycleTestSceneTree
{
    private const string TempName = "sets-31-40-integration";
    private static readonly StringName[] SetIds =
    {
        "wind_whisperer_set", "wave_walker_set", "earthquake_seer_set", "night_bard_set",
        "white_raven_set", "red_fox_set", "green_viper_set", "golden_butterfly_set",
        "amethyst_psychic_set", "black_iron_warlock_set",
    };
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string ownedDirectory = null;
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            var members = new HashSet<StringName>();
            foreach (StringName setId in SetIds)
            {
                _test.True(content.GearSets.TryGetValue(setId, out GearSetDefinition set),
                    $"{setId}: the process snapshot publishes production content.");
                if (set == null) continue;
                _test.Eq(set.MemberItemIds.Count, 10, $"{setId}: ten authored members.");
                foreach (StringName itemId in set.MemberItemIds)
                {
                    _test.True(members.Add(itemId), $"{itemId}: member identity is distinct across the batch.");
                    _test.True(content.Items.TryGetValue(itemId, out ItemDefinition item)
                        && item.IsEquipment() && WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(item),
                        $"{itemId}: resolves to world-unique production equipment.");
                }
                TestThresholdsAndBattleProjection(content, set);
            }
            _test.Eq(members.Count, 100, "The batch publishes one hundred distinct member items.");

            var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(TempName, out ownedDirectory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "Create an isolated production world.");
            if (!session.HasActiveWorld()) return;
            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            TestUniquePoolAndAcquisition(content, runtime, members);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() => { if (session?.HasActiveWorld() == true) session.UnloadActiveWorld(); });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempName, ownedDirectory));
            RequestTestExit(_test.Finish("Sets 31-40 production integration regression"));
        }

        void Cleanup(Action action)
        {
            try { action(); }
            catch (Exception exception) { _test.Fail($"Batch fixture cleanup failed: {exception}"); }
        }
    }

    private void TestThresholdsAndBattleProjection(ContentSnapshot content, GearSetDefinition set)
    {
        EquipmentState full = BuildEquipment(content, set.MemberItemIds);
        GearSetEvaluationSnapshot evaluation = Evaluate(full);
        GearSetActivationSummary summary = evaluation.ActiveSets.Single(value => value.GearSetId == set.GearSetId);
        _test.Eq(summary.EquippedPieceCount, 10, $"{set.GearSetId}: all members coexist in legal production slots.");
        _test.True(summary.Thresholds.Count > 1 && summary.Thresholds.All(value => value.IsActive),
            $"{set.GearSetId}: a complete set activates its entire threshold ladder.");
        _test.True(set.Thresholds.Any(value => value.RequiredPieceCount < 10),
            $"{set.GearSetId}: supports a partial-set threshold.");
        _test.True(set.Thresholds.Any(value => value.RequiredPieceCount == 10),
            $"{set.GearSetId}: includes a full-set threshold.");

        foreach (GearSetThresholdDefinition threshold in set.Thresholds)
        {
            // Include authored mandatory members before filling the exact threshold count.
            StringName[] selected = threshold.MandatoryMemberItemIds.Concat(set.MemberItemIds)
                .Distinct().Take(threshold.RequiredPieceCount).ToArray();
            EquipmentState exact = BuildEquipment(content, selected);
            _test.True(IsActive(Evaluate(exact), threshold.ThresholdId),
                $"{set.GearSetId}/{threshold.ThresholdId}: exact intact piece requirement activates.");
            foreach (StringName traitId in threshold.GrantedTraitIds)
                _test.True(Evaluate(exact).DerivedTraitInstances.Any(value => value.GearSetId == set.GearSetId
                    && value.ThresholdId == threshold.ThresholdId && value.TraitId == traitId),
                    $"{set.GearSetId}/{threshold.ThresholdId}: authored trait reaches evaluation.");

            StringName removedSlot = exact.GetEntrySlotIdsTyped()[0];
            exact.GetEquippedInstance(removedSlot).current_durability = 0;
            _test.False(IsActive(Evaluate(exact), threshold.ThresholdId),
                $"{set.GearSetId}/{threshold.ThresholdId}: one broken member disables this threshold.");
            _test.False(Evaluate(exact).DerivedTraitInstances.Any(value => value.GearSetId == set.GearSetId
                && value.ThresholdId == threshold.ThresholdId),
                $"{set.GearSetId}/{threshold.ThresholdId}: broken threshold emits no trait.");
            exact.ClearEntrySlot(removedSlot);
            _test.False(IsActive(Evaluate(exact), threshold.ThresholdId),
                $"{set.GearSetId}/{threshold.ThresholdId}: unequipping cannot reactivate the threshold.");
        }

        foreach (StringName entrySlot in full.GetEntrySlotIdsTyped())
        {
            EquipmentState broken = full.DuplicateState();
            broken.GetEquippedInstance(entrySlot).current_durability = 0;
            _test.Eq(Evaluate(broken).ActiveSets.Single(value => value.GearSetId == set.GearSetId).EquippedPieceCount,
                9, $"{set.GearSetId}/{entrySlot}: a broken real member contributes no piece.");
        }
        TestInvalidPlacement();

        var gateway = new TraitGateway(full, content.Items);
        var traitService = new CharacterTraitService(content.Traits.Values, gateway, content.GearSets);
        var unit = new BattleUnitState();
        BattleEquipmentAbilityProjectionResult projected = Project(full);
        BattleEquipmentAbilitySourceState[] sources = projected.Sources.Where(value => value.GearSetId == set.GearSetId).ToArray();
        _test.True(sources.Length > 0, $"{set.GearSetId}: production threshold trait reaches battle ability projection.");
        foreach (BattleEquipmentAbilitySourceState source in sources)
        {
            _test.Eq(source.SourceKind, EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold,
                $"{set.GearSetId}: battle source retains threshold provenance.");
            _test.True(summary.ContributingItemInstanceIds.Contains(source.SourceEquipmentInstanceId),
                $"{set.GearSetId}: ability usage belongs to an actual equipped instance.");
            _test.True(source.AbilityIds.Count > 0 && source.AbilityIds.All(content.EquipmentAbilityBindings.ContainsKey),
                $"{set.GearSetId}: ability source binds published production abilities.");
        }
        IReadOnlyList<GearSetGrantedActionSummary> grants = Grants(full);
        foreach (GearSetGrantedActionSummary grant in grants.Where(value => value.GearSetId == set.GearSetId))
            _test.True(content.Skills.ContainsKey(grant.SkillId) && grant.IsAvailable,
                $"{set.GearSetId}/{grant.GrantedActionId}: formal granted action resolves an available production skill.");

        EquipmentState empty = full.DuplicateState();
        foreach (StringName entrySlot in empty.GetEntrySlotIdsTyped()) empty.ClearEntrySlot(entrySlot);
        _test.False(Project(empty).Sources.Any(value => value.GearSetId == set.GearSetId),
            $"{set.GearSetId}: unequip removes threshold battle ability sources.");
        _test.False(Grants(empty).Any(value => value.GearSetId == set.GearSetId),
            $"{set.GearSetId}: unequip removes formal granted actions.");

        GearSetEvaluationSnapshot Evaluate(EquipmentState equipment) =>
            GearSetEvaluationService.Evaluate(equipment, content.Items, content.GearSets);
        bool IsActive(GearSetEvaluationSnapshot snapshot, StringName thresholdId) => snapshot.ActiveSets
            .Where(value => value.GearSetId == set.GearSetId).SelectMany(value => value.Thresholds)
            .Any(value => value.ThresholdId == thresholdId && value.IsActive);
        BattleEquipmentAbilityProjectionResult Project(EquipmentState equipment)
        {
            unit.SetEquipmentView(equipment);
            unit.ReplaceEffectiveTraitsTyped(traitService.BuildEffectiveTraits("batch_wearer", equipment).ToBattleEffectiveInstances());
            return BattleEquipmentAbilityProjectionService.ProjectPlayerPersistent(unit, content.EquipmentAbilityBindings,
                content.Traits, content.Items, content.GearSets);
        }
        IReadOnlyList<GearSetGrantedActionSummary> Grants(EquipmentState equipment) =>
            GearSetGrantedActionProjection.Build(Evaluate(equipment), equipment, content.EquipmentAbilityBindings,
                content.Traits, content.Items, content.Skills, 0);
        void TestInvalidPlacement()
        {
            StringName originalSlot = full.GetEntrySlotIdsTyped()[0];
            ItemDefinition item = content.Items[full.GetEquippedItemId(originalSlot)];
            StringName invalidSlot = EquipmentRules.GetAllSlotIdsTyped().First(slot =>
                !item.EquipmentSlotIds.Contains(slot) && full.GetEquippedItemId(slot) == "");
            EquipmentState misplaced = full.DuplicateState();
            EquipmentInstanceState instance = misplaced.PopEquippedInstance(originalSlot);
            _test.True(misplaced.SetEquippedEntry(invalidSlot, item.ItemId, new[] { invalidSlot }, instance),
                "The malformed placement fixture is stored for defensive evaluation.");
            _test.Eq(Evaluate(misplaced).ActiveSets.Single(value => value.GearSetId == set.GearSetId).EquippedPieceCount,
                9, $"{set.GearSetId}: an item in a disallowed slot does not count.");
        }
    }

    private EquipmentState BuildEquipment(ContentSnapshot content, IEnumerable<StringName> itemIds)
    {
        var equipment = new EquipmentState();
        foreach (StringName itemId in itemIds)
        {
            ItemDefinition item = content.Items[itemId];
            StringName slot = item.EquipmentSlotIds.First(candidate => item.GetFinalOccupiedSlotIdsTyped(candidate)
                .All(occupied => equipment.GetEquippedItemId(occupied) == ""));
            var instance = EquipmentInstanceState.CreateInstance(itemId, $"batch:{itemId}");
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = EquipmentDurabilityRules.GetDefaultCurrentDurability(instance.rarity);
            _test.True(equipment.SetEquippedEntry(slot, itemId, item.GetFinalOccupiedSlotIdsTyped(slot), instance)
                && EquipmentRules.HasValidEquipmentPlacement(slot, equipment, item),
                $"{itemId}: fixture uses the real item placement contract.");
        }
        return equipment;
    }

    private void TestUniquePoolAndAcquisition(ContentSnapshot content, GameRuntimeFacade runtime, HashSet<StringName> members)
    {
        IReadOnlyList<StringName> registered = content.WorldUniqueGearSetIds;
        foreach (StringName setId in SetIds)
            _test.Eq(registered.Count(value => value == setId), 1, $"{setId}: new-world unique pool registration occurs once.");
        WorldUniqueEquipmentPoolState pool = runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool;
        EquipmentInstanceState[] originals = pool.SnapshotInstances().Where(value => members.Contains(value.item_id)).ToArray();
        _test.Eq(originals.Length, 100, "A real new world seeds all one hundred batch members.");
        _test.Eq(originals.Select(value => value.instance_id).Distinct().Count(), 100, "New-world members have distinct physical identities.");
        foreach (StringName itemId in members)
            _test.Eq(originals.Count(value => value.item_id == itemId), 1, $"{itemId}: minted exactly once in a new world.");

        IGameRuntimeBattleLootCommitPort loot = runtime;
        foreach (StringName itemId in members)
        {
            WorldUniqueEquipmentAcquisitionGateResult access = WorldUniqueEquipmentAcquisitionRules.Evaluate(
                itemId, runtime.GetPartyState(), content.GearSets);
            _test.True(access.Satisfied, $"{itemId}: declared quest/monster rewards require no profession rank.");
            _test.Eq(access.RequiredHighestProfessionRank, 0, $"{itemId}: acquisition is controlled by the hunt chain.");
            _test.False(WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(itemId, content.GearSets),
                $"{itemId}: generic random loot and shops cannot consume a dedicated hunt reward.");
            _test.True(loot.TryRollBattleLootEquipment(itemId, 1, 0, out var awarded),
                $"{itemId}: formal eligible loot request resolves.");
            _test.Eq(awarded.Count, 1, $"{itemId}: a declared reward transfers exactly one original member.");
            if (awarded.Count == 1)
                _test.Eq(awarded[0].instance_id, originals.Single(value => value.item_id == itemId).instance_id,
                    $"{itemId}: acquisition transfers the existing instance identity.");
            _test.True(loot.TryRollBattleLootEquipment(itemId, 1, 0, out var repeated) && repeated.Count == 0,
                $"{itemId}: repeat acquisition cannot mint a second unique member.");
        }
        _test.False(runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.SnapshotInstances().Any(value => members.Contains(value.item_id)),
            "Successful acquisitions consume the batch reserve.");

    }

    private sealed class TraitGateway : CharacterTraitService.ICharacterTraitGateway
    {
        private readonly EquipmentState _equipment;
        private readonly IReadOnlyDictionary<StringName, ItemDefinition> _items;
        private readonly PartyMemberState _member = new() { member_id = "batch_wearer", display_name = "Batch wearer" };
        internal TraitGateway(EquipmentState equipment, IReadOnlyDictionary<StringName, ItemDefinition> items)
        { _equipment = equipment; _items = items; }
        public RaceDefinition GetRaceDefForTraitAggregation(StringName memberId) => null;
        public SubraceDefinition GetSubraceDefForTraitAggregation(StringName memberId) => null;
        public OriginDefinition GetOriginDefForTraitAggregation(StringName memberId) => null;
        public BloodlineDefinition GetBloodlineDefForTraitAggregation(StringName memberId) => null;
        public BloodlineStageDefinition GetBloodlineStageDefForTraitAggregation(StringName memberId) => null;
        public AscensionDefinition GetAscensionDefForTraitAggregation(StringName memberId) => null;
        public AscensionStageDefinition GetAscensionStageDefForTraitAggregation(StringName memberId) => null;
        public PartyMemberState GetMemberStateForTraitAggregation(StringName memberId) => memberId == _member.member_id ? _member : null;
        public EquipmentState GetEquipmentStateForTraitAggregation(StringName memberId) => _equipment;
        public ItemDefinition GetItemDefForTraitAggregation(StringName itemId) => _items.TryGetValue(itemId, out ItemDefinition item) ? item : null;
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsForTraitAggregation() => _items;
    }
}
