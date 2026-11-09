using System;
using System.Linq;
using Godot;

public partial class run_blood_moon_hunter_acquisition_regression : LifecycleTestSceneTree
{
    private const string TempName = "bloodmoon-acquisition";
    private static readonly StringName SetId = "blood_moon_hunter_set";
    private static readonly StringName CloakId = "acc_blood_moon_hunter_cloak";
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
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "Create an isolated real save.");
            if (!session.HasActiveWorld()) return;
            var sets = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            GearSetDefinition set = sets[SetId];
            _test.Eq(GameSession.GetRegisteredWorldUniqueEquipmentSetIds().Count(id => id == SetId), 1, "Registered once.");
            WorldRuntimeData world;
            using (var lease = session.GetWorldDataLease()) world = WorldRuntimeData.FromDictionary(lease.Value);
            var originals = world.UniqueEquipmentPool.SnapshotInstances().Where(x => set.MemberItemIds.Contains(x.item_id)).ToArray();
            _test.Eq(originals.Length, 10, "New worlds mint ten originals.");
            _test.Eq(originals.Select(x => x.instance_id).Distinct().Count(), 10, "Ten distinct real identities.");
            var party = session.GetPartyState();
            var main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            main.progression.SetProfessionProgress(new UnitProfessionProgress { profession_id = "warrior", rank = 11 });
            foreach (StringName id in set.MemberItemIds)
                _test.False(WorldUniqueEquipmentAcquisitionRules.Evaluate(id, party, sets, GameSession.GetRegisteredWorldUniqueEquipmentSetIds()).Satisfied, "Rank eleven cannot acquire members.");
            runtime = new GameRuntimeFacade(); runtime.Setup(session);
            IGameRuntimeBattleLootCommitPort loot = runtime;
            _test.True(loot.TryRollBattleLootEquipment(CloakId, 1, 0, out var rejected), "Rejected loot request resolves.");
            _test.Eq(rejected.Count, 0, "Rank eleven transfers no unique instance.");
            main.progression.SetProfessionProgress(new UnitProfessionProgress { profession_id = "warrior", rank = 12 });
            _test.True(loot.TryRollBattleLootEquipment(CloakId, 1, 0, out var awarded), "Rank twelve loot request resolves.");
            _test.Eq(awarded.Count, 1, "Rank twelve transfers the cloak.");
            if (awarded.Count != 1) return;
            _test.Eq(awarded[0].instance_id, originals.Single(x => x.item_id == CloakId).instance_id, "Loot transfers the original identity.");
            _test.True(loot.TryRollBattleLootEquipment(CloakId, 1, 0, out var duplicate), "A second request resolves.");
            _test.Eq(duplicate.Count, 0, "Claimed originals cannot be minted twice.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() => { if (session?.HasActiveWorld() == true) session.UnloadActiveWorld(); });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempName, ownedDirectory));
            RequestTestExit(_test.Finish("Blood moon hunter acquisition regression"));
        }
        void Cleanup(Action action) { try { action(); } catch (Exception exception) { _test.Fail(exception.ToString()); } }
    }
}
