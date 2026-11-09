using System;
using System.Linq;
using Godot;

public partial class run_highland_eagle_acquisition_regression : LifecycleTestSceneTree
{
    private const string TempName = "highland-eagle-acquisition-persistence";
    private const int Today = 7;
    private const int Tomorrow = 22;
    private static readonly StringName SetId = "highland_eagle_set";
    private static readonly StringName BodyId = "armor_highland_eagle_body";
    private static readonly StringName NecklaceId = "acc_highland_eagle_necklace";
    private static readonly StringName RavenId = "acc_highland_eagle_trinket";
    private static readonly StringName LifeSupportId = "equipment_highland_eagle_life_support";
    private static readonly StringName RavenStrikeId = "equipment_highland_eagle_raven_strike";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string ownedDirectory = null;
        try
        {
            var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(TempName, out ownedDirectory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "Create an isolated production save.");
            if (!session.HasActiveWorld()) return;
            var sets = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            _test.True(sets.TryGetValue(SetId, out var set), "Production content publishes the highland-eagle set.");
            if (set == null) return;
            _test.Eq(GameSession.GetRegisteredWorldUniqueEquipmentSetIds().Count(id => id == SetId), 1, "The unique set is registered exactly once.");
            EquipmentInstanceState[] originals = ReadWorld(session).UniqueEquipmentPool.SnapshotInstances()
                .Where(instance => set.MemberItemIds.Contains(instance.item_id)).ToArray();
            _test.Eq(originals.Length, 10, "New worlds mint exactly ten set members.");
            _test.Eq(originals.Select(instance => instance.item_id).Distinct().Count(), 10, "Every member item appears exactly once.");
            _test.Eq(originals.Select(instance => instance.instance_id).Distinct().Count(), 10, "Every member has its own physical identity.");
            _test.True(originals.All(instance => instance.rarity == (int)EquipmentInstanceState.RarityTier.LEGENDARY && instance.current_durability == 200), "The original members are legendary and have 200 durability.");

            PartyState party = session.GetPartyState();
            PartyMemberState main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            StringName memberId = main.member_id;
            UnitProgress originalProgress = main.progression.DuplicateState();
            var profession = new UnitProfessionProgress { profession_id = "warrior", rank = 11 };
            main.progression.SetProfessionProgress(profession);
            var registered = GameSession.GetRegisteredWorldUniqueEquipmentSetIds();
            var rank11 = WorldUniqueEquipmentAcquisitionRules.Evaluate(BodyId, party, sets, registered);
            _test.False(rank11.Satisfied, "Highest profession rank eleven fails the acquisition gate.");
            _test.Eq(rank11.RequiredHighestProfessionRank, 12, "The set requires profession rank twelve.");
            runtime = new GameRuntimeFacade(); runtime.Setup(session);
            IGameRuntimeBattleLootCommitPort loot = runtime;
            _test.True(loot.TryRollBattleLootEquipment(BodyId, 1, 0, out var rejected), "The formal rank-eleven loot request resolves.");
            _test.Eq(rejected.Count, 0, "The formal rank-eleven loot path transfers no member.");
            profession.rank = 12;
            var rank12 = WorldUniqueEquipmentAcquisitionRules.Evaluate(BodyId, party, sets, registered);
            _test.True(rank12.Satisfied, "Highest profession rank twelve qualifies.");
            _test.Eq(rank12.ActualHighestProfessionRank, 12, "The gate reads the main character's highest single profession rank.");
            foreach (StringName itemId in new[] { BodyId, NecklaceId, RavenId })
            {
                _test.True(loot.TryRollBattleLootEquipment(itemId, 1, 0, out var awarded), "The formal eligible loot path resolves " + itemId);
                _test.Eq(awarded.Count, 1, "An eligible request transfers exactly one original member.");
                if (awarded.Count != 1) return;
                _test.Eq(awarded[0].instance_id, originals.Single(instance => instance.item_id == itemId).instance_id,
                    "Loot transfers the pre-existing world instance instead of minting a replacement.");
                party = runtime.GetPartyState(); main = party.GetMemberState(memberId);
                var item = session.GetItemDefsTyped()[itemId];
                _test.True(main.equipment_state.SetEquippedEntry(item.EquipmentSlotIds.First(), itemId,
                    item.GetEquipmentSlotIdsTyped(), awarded[0]), "Equip the awarded original instance.");
                _test.True(loot.TryRollBattleLootEquipment(itemId, 1, 0, out var duplicate), "A repeat unique-member request resolves.");
                _test.Eq(duplicate.Count, 0, "A claimed unique member cannot be awarded twice.");
            }
            // Return to ordinary authored progression after the separate rank-twelve gate probe.
            main.progression = originalProgress;
            var world = runtime.GetActiveWorldRuntimeData(); world.SetWorldStep(Today);
            _test.Eq((Error)session.SetWorldData(world), Error.Ok, "The transferred reserve enters the strict world codec.");
            _test.Eq((Error)session.SetPartyState(party), Error.Ok, "Original equipped instances enter the strict party codec.");
            _test.Eq((Error)session.CommitRuntimeState("highland_eagle_baseline"), Error.Ok, "Persist the acquisition baseline.");
            runtime.Dispose(); runtime = new GameRuntimeFacade(); runtime.Setup(session);
            StringName necklaceInstanceId = originals.Single(instance => instance.item_id == NecklaceId).instance_id;
            StringName ravenInstanceId = originals.Single(instance => instance.item_id == RavenId).instance_id;

            string saveId = session.GetActiveSaveId();
            runtime.Dispose(); runtime = null;
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "Reload the world and equipped instances.");
            var loaded = session.GetPartyState().GetMemberState(memberId).equipment_state;
            _test.Eq(loaded.GetEquippedInstanceId("necklace"), necklaceInstanceId, "Necklace identity survives reload.");
            _test.Eq(loaded.GetEquippedInstanceId("special_trinket"), ravenInstanceId, "Trinket identity survives reload.");
            var remaining = ReadWorld(session).UniqueEquipmentPool.SnapshotInstances().Where(instance => set.MemberItemIds.Contains(instance.item_id)).ToArray();
            _test.Eq(remaining.Length, 7, "Seven unclaimed originals survive reload.");
            _test.True(remaining.All(instance => originals.Any(original => original.instance_id == instance.instance_id)), "Reserve identities survive reload.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() => session?.SetBattleSaveLock(false));
            Cleanup(() => { if (session?.HasActiveWorld() == true) session.UnloadActiveWorld(); });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempName, ownedDirectory));
            RequestTestExit(_test.Finish("Highland Eagle acquisition and instance persistence regression"));
        }
        void Cleanup(Action action) { try { action(); } catch (Exception error) { _test.Fail(error.ToString()); } }
    }

    private static WorldRuntimeData ReadWorld(GameSession session)
    {
        using var lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
}
