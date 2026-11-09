using System;
using System.Linq;
using Godot;

public partial class run_eternal_apprentice_acquisition_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        GameSession session = null;
        string ownedDirectory = null;
        try
        {
            var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions("eternal-apprentice-acquisition", out ownedDirectory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "Create new world.");
            if (!session.HasActiveWorld()) return;
            var sets = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            var set = sets["eternal_apprentice_set"];
            _test.True(GameSession.GetRegisteredWorldUniqueEquipmentSetIds().Contains((StringName)"eternal_apprentice_set"), "Set is registered in the new-world unique pool.");
            using var lease = session.GetWorldDataLease();
            var pool = WorldRuntimeData.FromDictionary(lease.Value).UniqueEquipmentPool;
            var ids = set.MemberItemIds.ToHashSet();
            var instances = pool.SnapshotInstances().Where(x => ids.Contains(x.item_id)).ToArray();
            _test.Eq(instances.Length, 10, "New world mints ten unique instances.");
            _test.Eq(instances.Select(x => x.item_id).Distinct().Count(), 10, "Each member is minted once.");
            _test.True(instances.All(x => x.rarity == (int)EquipmentInstanceState.RarityTier.LEGENDARY
                && x.current_durability == 200), "New-world members are legendary with 200 durability.");
            var party = session.GetPartyState();
            var main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            var profession = new UnitProfessionProgress { profession_id = "mage", rank = 11 };
            main.progression.SetProfessionProgress(profession);
            main.progression.SetProfessionProgress(new UnitProfessionProgress { profession_id = "warrior", rank = 11 });
            foreach (var id in set.MemberItemIds)
            {
                var below = WorldUniqueEquipmentAcquisitionRules.Evaluate(id, party, sets, GameSession.GetRegisteredWorldUniqueEquipmentSetIds());
                _test.False(below.Satisfied, "Multiple rank-eleven professions do not sum to qualify.");
                _test.Eq(below.RequiredHighestProfessionRank, 12, "Member requires rank twelve.");
            }
            profession.rank = 12;
            main.progression.SetProfessionProgress(profession);
            foreach (var id in set.MemberItemIds)
                _test.True(WorldUniqueEquipmentAcquisitionRules.Evaluate(id, party, sets, GameSession.GetRegisteredWorldUniqueEquipmentSetIds()).Satisfied, "Rank twelve qualifies.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            Cleanup(() => { if (session?.HasActiveWorld() == true) session.UnloadActiveWorld(); });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory("eternal-apprentice-acquisition", ownedDirectory));
            RequestTestExit(_test.Finish("Eternal Apprentice acquisition regression"));
        }

        void Cleanup(Action action)
        {
            try { action(); }
            catch (Exception exception) { _test.Fail($"Acquisition fixture cleanup failed: {exception}"); }
        }
    }
}
