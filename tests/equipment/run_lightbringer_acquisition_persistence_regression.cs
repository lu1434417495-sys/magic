using System;
using System.Linq;
using Godot;

public partial class run_lightbringer_acquisition_persistence_regression : LifecycleTestSceneTree
{
    private const string TempName = "lightbringer-acquisition-persistence";
    private const int Today = 7;
    private const int Tomorrow = 22;
    private static readonly StringName SetId = "lightbringer_set";
    private static readonly StringName CandleId = "acc_lightbringer_trinket";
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
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "Create isolated production save.");
            if (!session.HasActiveWorld()) return;
            var sets = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            GearSetDefinition set = sets[SetId];
            _test.Eq(GameSession.GetRegisteredWorldUniqueEquipmentSetIds().Count(id => id == SetId), 1, "Set is registered once.");
            WorldRuntimeData world = ReadWorld(session);
            var originals = world.UniqueEquipmentPool.SnapshotInstances().Where(x => set.MemberItemIds.Contains(x.item_id)).ToArray();
            _test.Eq(originals.Length, 10, "New world creates ten unique members.");
            _test.Eq(originals.Select(x => x.item_id).Distinct().Count(), 10, "Each item is created once.");
            _test.Eq(originals.Select(x => x.instance_id).Distinct().Count(), 10, "Every member has a distinct physical identity.");
            StringName candleInstanceId = originals.Single(x => x.item_id == CandleId).instance_id;
            PartyState party = session.GetPartyState();
            var main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            UnitProgress originalProgress = main.progression.DuplicateState();
            var profession = new UnitProfessionProgress { profession_id = "warrior", rank = 11 };
            main.progression.SetProfessionProgress(profession);
            var registered = GameSession.GetRegisteredWorldUniqueEquipmentSetIds();
            _test.False(WorldUniqueEquipmentAcquisitionRules.Evaluate(CandleId, party, sets, registered).Satisfied, "Rank eleven is rejected.");
            runtime = new GameRuntimeFacade(); runtime.Setup(session);
            IGameRuntimeBattleLootCommitPort loot = runtime;
            _test.True(loot.TryRollBattleLootEquipment(CandleId, 1, 0, out var rejected), "Rank eleven loot request resolves.");
            _test.Eq(rejected.Count, 0, "Rank eleven receives no candle.");
            profession.rank = 12;
            _test.True(WorldUniqueEquipmentAcquisitionRules.Evaluate(CandleId, party, sets, registered).Satisfied, "Rank twelve is eligible.");
            _test.True(loot.TryRollBattleLootEquipment(CandleId, 1, 0, out var awarded), "Rank twelve loot request resolves.");
            _test.Eq(awarded.Count, 1, "Rank twelve receives one candle.");
            if (awarded.Count != 1) return;
            _test.Eq(awarded[0].instance_id, candleInstanceId, "Loot transfers the original world instance.");
            party = runtime.GetPartyState(); main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            main.progression = originalProgress;
            _test.True(main.equipment_state.SetEquippedEntry("special_trinket", CandleId, new StringName[] { "special_trinket" }, awarded[0]), "Equip original candle.");
            world = runtime.GetActiveWorldRuntimeData();
            // Supply seven additional originals as a fixture for the eight-piece grant.
            foreach (StringName id in set.MemberItemIds.Where(id => id != CandleId).Take(7))
            {
                _test.True(world.UniqueEquipmentPool.TryTakeReserveByItem(id, out EquipmentInstanceState instance), "Reserve supplies another original member.");
                if (instance == null) return;
                var item = session.GetItemDefsTyped()[id];
                StringName slot = item.EquipmentSlotIds.First();
                _test.True(main.equipment_state.SetEquippedEntry(slot, id, new[] { slot }, instance), "Equip fixture member.");
            }
            world.SetWorldStep(Today);
            _test.Eq((Error)session.SetWorldData(world), Error.Ok, "World reserve is saved in session.");
            _test.Eq((Error)session.SetPartyState(party), Error.Ok, "Equipment enters session.");
            _test.Eq((Error)session.CommitRuntimeState("lightbringer_baseline"), Error.Ok, "Baseline persists.");
            runtime.Dispose(); runtime = new GameRuntimeFacade(); runtime.Setup(session);
            party = runtime.GetPartyState();
            BattleUnitState holder = runtime.GetBattleRuntime()._unit_factory.BuildAllyUnits(party, null)
                .Single(x => x.source_member_id == party.GetResolvedMainCharacterMemberId());
            var battle = BattleTestFixture.BuildFlatState("lightbringer_usage", new Vector2I(8, 8));
            battle.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), Today));
            BattleTestFixture.InstallUnits(battle, new[] { holder }, new[] { BattleTestFixture.BuildUnit("enemy", "enemy", new Vector2I(5, 5), currentHp: 100) });
            var availability = new BattleSkillAvailabilityService(session.GetSkillDefinitionsTyped(), session.GetEquipmentAbilityBindingDefinitionsTyped(), session.GetItemDefsTyped());
            BattleAvailableSkillEntry Entry(string skill) => availability.BuildView(new BattleSkillAvailabilityQuery
            {
                User = holder, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, WorldStep = Today, BattleState = battle,
            }).SkillEntries.FirstOrDefault(x => x?.EntryRef.SkillId == skill);
            var prayer = Entry("equipment_lightbringer_candle_heal");
            var burst = Entry("equipment_lightbringer_burst");
            _test.True(prayer != null && burst != null, "Real equipment projection grants prayer and eight-piece burst.");
            if (prayer == null || burst == null) return;
            _test.True(EquipmentAbilityUsageRuntime.TryCommitUsage(holder, prayer, Today, battle), "Prayer commits through usage owner.");
            AssertUsage(holder.GetEquipmentView(), candleInstanceId, Today, 1, 0, "Prayer alone");
            _test.True(EquipmentAbilityUsageRuntime.TryCommitUsage(holder, burst, Today, battle), "Separate burst group remains usable.");
            AssertUsage(holder.GetEquipmentView(), candleInstanceId, Today, 1, 0, "Both groups");
            EquipmentInstanceState used = holder.GetEquipmentView().GetEquippedInstance("special_trinket");
            var otherEquipment = new EquipmentState();
            _test.True(otherEquipment.SetEquippedEntry("special_trinket", CandleId, new StringName[] { "special_trinket" }, used), "Transfer candle to another equipment owner.");
            AssertUsage(otherEquipment, candleInstanceId, Today, 1, 0, "Transferred candle");
            AssertUsage(otherEquipment, candleInstanceId, Tomorrow, 0, 0, "Next world day");
            main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            _test.True(main.equipment_state.SetEquippedEntry("special_trinket", CandleId, new StringName[] { "special_trinket" }, otherEquipment.GetEquippedInstance("special_trinket")), "Return same instance to persistent party.");
            _test.Eq((Error)session.SetPartyState(party), Error.Ok, "Updated usage owner enters session.");
            _test.Eq((Error)session.CommitRuntimeState("lightbringer_usage"), Error.Ok, "Candle ledger persists.");
            string saveId = session.GetActiveSaveId(); runtime.Dispose(); runtime = null;
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "On-disk save reloads.");
            if (!session.HasActiveWorld()) return;
            var reloaded = session.GetPartyState();
            var reloadedMain = reloaded.GetMemberState(reloaded.GetResolvedMainCharacterMemberId());
            AssertUsage(reloadedMain.equipment_state, candleInstanceId, Today, 1, 0, "Reloaded party");
            AssertUsage(reloadedMain.equipment_state, candleInstanceId, Tomorrow, 0, 0, "Reloaded next day");
            var remaining = ReadWorld(session).UniqueEquipmentPool.SnapshotInstances().Where(x => set.MemberItemIds.Contains(x.item_id)).ToArray();
            _test.Eq(remaining.Length, 2, "Reload keeps only two unclaimed original members in reserve.");
            _test.True(remaining.All(x => originals.Any(y => y.instance_id == x.instance_id)), "Reserve identities survive reload.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() => { if (session?.HasActiveWorld() == true) session.UnloadActiveWorld(); });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempName, ownedDirectory));
            RequestTestExit(_test.Finish("Lightbringer acquisition and persistence regression"));
        }
        void Cleanup(Action action) { try { action(); } catch (Exception exception) { _test.Fail(exception.ToString()); } }
    }

    private void AssertUsage(EquipmentState equipment, StringName instanceId, int step, int prayer, int burst, string label)
    {
        _test.Eq(equipment.GetEquippedInstanceId("special_trinket"), instanceId, $"{label}: original identity.");
        EquipmentInstanceState instance = equipment.GetEquippedInstance("special_trinket");
        int day = EquipmentAbilityUsageRuntime.ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind.PerWorldDay, step);
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(instance, "lantern_prayer", EquipmentAbilityUsagePeriodKind.PerWorldDay, day), prayer, $"{label}: prayer usage.");
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(instance, "lantern_burst", EquipmentAbilityUsagePeriodKind.PerWorldDay, day), burst, $"{label}: burst usage.");
    }
    private static WorldRuntimeData ReadWorld(GameSession session)
    {
        using var lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
}
