using System;
using System.Linq;
using Godot;

public partial class run_rusted_gear_acquisition_regression : LifecycleTestSceneTree
{
    private const string TempName = "rusted-gear-acquisition-persistence";
    private const int Today = 7;
    private const int Tomorrow = 22;
    private static readonly StringName SetId = "rusted_gear_set";
    private static readonly StringName BodyId = "armor_rusted_gear_body";
    private static readonly StringName NecklaceId = "acc_rusted_gear_necklace";
    private static readonly StringName RavenId = "acc_rusted_gear_trinket";
    private static readonly StringName LifeSupportId = "equipment_rusted_gear_life_support";
    private static readonly StringName RavenStrikeId = "equipment_rusted_gear_raven_strike";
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
            _test.True(sets.TryGetValue(SetId, out var set), "Production content publishes the rusted-gear set.");
            if (set == null) return;
            _test.Eq(GameSession.GetRegisteredWorldUniqueEquipmentSetIds().Count(id => id == SetId), 1, "The unique set is registered exactly once.");
            EquipmentInstanceState[] originals = ReadWorld(session).UniqueEquipmentPool.SnapshotInstances()
                .Where(instance => set.MemberItemIds.Contains(instance.item_id)).ToArray();
            _test.Eq(originals.Length, 10, "New worlds mint exactly ten set members.");
            _test.Eq(originals.Select(instance => instance.item_id).Distinct().Count(), 10, "Every member item appears exactly once.");
            _test.Eq(originals.Select(instance => instance.instance_id).Distinct().Count(), 10, "Every member has its own physical identity.");
            _test.True(originals.All(instance => instance.rarity == (int)EquipmentInstanceState.RarityTier.LEGENDARY), "The original members are legendary.");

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
            _test.Eq((Error)session.CommitRuntimeState("rusted_gear_baseline"), Error.Ok, "Persist the acquisition baseline.");
            runtime.Dispose(); runtime = new GameRuntimeFacade(); runtime.Setup(session);
            StringName necklaceInstanceId = originals.Single(instance => instance.item_id == NecklaceId).instance_id;
            StringName ravenInstanceId = originals.Single(instance => instance.item_id == RavenId).instance_id;

            var first = StartControlledBattle(session, runtime, "rusted_gear_usage_first", Today);
            Cast(session, runtime, first, LifeSupportId, first.Source);
            Cast(session, runtime, first, RavenStrikeId, first.Enemy);
            AssertUsage(first.Source.GetEquipmentView(), necklaceInstanceId, ravenInstanceId, Today, 1, 1, "First battle");
            _test.True(runtime.FinalizeBattleResolution(Finish(first.State)), "The first formal battle finalization writes equipment usage back to the party and save.");
            AssertUsage(session.GetPartyState().GetMemberState(memberId).equipment_state, necklaceInstanceId, ravenInstanceId, Today, 1, 1, "First writeback");
            ConfirmVictoryLoot(runtime);

            var second = StartControlledBattle(session, runtime, "rusted_gear_usage_second", Today);
            AssertUsage(second.Source.GetEquipmentView(), necklaceInstanceId, ravenInstanceId, Today, 1, 1, "Second battle projection");
            Cast(session, runtime, second, LifeSupportId, second.Source);
            Cast(session, runtime, second, RavenStrikeId, second.Enemy);
            Cast(session, runtime, second, RavenStrikeId, second.Enemy);
            AssertUsage(second.Source.GetEquipmentView(), necklaceInstanceId, ravenInstanceId, Today, 2, 3, "Second battle exhaustion");
            second.Source.SetCurrentHp(500);
            _test.False(Entry(session, second.Source, second.State, LifeSupportId)?.IsSelectable == true, "Two same-day life-support commands exhaust the necklace across battles.");
            _test.False(Entry(session, second.Source, second.State, RavenStrikeId)?.IsSelectable == true, "Three same-day raven commands exhaust the raven across battles.");
            _test.True(runtime.FinalizeBattleResolution(Finish(second.State)), "The second formal battle finalization persists both exhausted daily ledgers.");
            ConfirmVictoryLoot(runtime);

            string saveId = session.GetActiveSaveId();
            runtime.Dispose(); runtime = null;
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "The isolated on-disk world and party reload successfully.");
            if (!session.HasActiveWorld()) return;
            var loadedMain = session.GetPartyState().GetMemberState(memberId);
            AssertUsage(loadedMain.equipment_state, necklaceInstanceId, ravenInstanceId, Today, 2, 3, "Disk reload");
            AssertUsage(loadedMain.equipment_state, necklaceInstanceId, ravenInstanceId, Tomorrow, 0, 0, "Next-day ledger view");
            var remaining = ReadWorld(session).UniqueEquipmentPool.SnapshotInstances().Where(instance => set.MemberItemIds.Contains(instance.item_id)).ToArray();
            _test.Eq(remaining.Length, 7, "World reload retains seven unclaimed set originals.");
            _test.True(remaining.All(instance => originals.Any(original => original.instance_id == instance.instance_id)), "Reserve identities survive the canonical world round trip.");
            runtime = new GameRuntimeFacade(); runtime.Setup(session);
            var third = StartControlledBattle(session, runtime, "rusted_gear_usage_reloaded", Today);
            _test.False(Entry(session, third.Source, third.State, LifeSupportId)?.IsSelectable == true, "Reprojecting after reload cannot reset the same necklace's daily quota.");
            _test.False(Entry(session, third.Source, third.State, RavenStrikeId)?.IsSelectable == true, "Reprojecting after reload cannot reset the same raven's daily quota.");
            third.State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), Tomorrow));
            _test.True(Entry(session, third.Source, third.State, LifeSupportId)?.IsSelectable == true, "A new world day restores life support.");
            _test.True(Entry(session, third.Source, third.State, RavenStrikeId)?.IsSelectable == true, "A new world day restores raven strikes.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() => session?.SetBattleSaveLock(false));
            Cleanup(() => { if (session?.HasActiveWorld() == true) session.UnloadActiveWorld(); });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempName, ownedDirectory));
            RequestTestExit(_test.Finish("Rusted Gear acquisition and daily usage persistence regression"));
        }
        void Cleanup(Action action) { try { action(); } catch (Exception error) { _test.Fail(error.ToString()); } }
    }

    private sealed record ControlledBattle(BattleState State, BattleUnitState Source, BattleUnitState Enemy);
    private void ConfirmVictoryLoot(GameRuntimeFacade runtime)
    {
        // Production victory creates a settlement batch even without item drops.
        // Complete that transaction before another controlled battle is installed.
        _test.True(runtime.HasPendingBattleLoot(), "A finalized victory exposes its formal loot settlement batch.");
        RuntimeCommandResult settled = runtime.CommandConfirmBattleLootDefaultTyped();
        _test.True(settled.Ok, "The formal default loot confirmation persists and closes the completed victory: " + settled.Message);
        _test.False(runtime.HasPendingBattleLoot(), "No prior victory batch remains when the next battle starts.");
    }
    private ControlledBattle StartControlledBattle(GameSession session, GameRuntimeFacade runtime, string id, int worldStep)
    {
        _test.False(runtime.HasPendingBattleLoot(), "Controlled battle setup respects the production pending-loot boundary.");
        PartyState party = runtime.GetPartyState();
        var source = runtime.GetBattleRuntime()._unit_factory.BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == party.GetResolvedMainCharacterMemberId());
        source.faction_id = "player"; source.control_mode = "manual"; source.SetAnchorCoord(new(2, 3));
        source.attribute_snapshot.SetValue("hp_max", 1000); source.SetCurrentHp(500); source.SetCurrentAp(4);
        var enemy = BattleTestFixture.BuildUnit(id + "_enemy", "enemy", new(4, 3), currentHp: 500);
        enemy.attribute_snapshot.SetValue("hp_max", 500); enemy.attribute_snapshot.SetValue("armor_class", 10);
        enemy.attribute_snapshot.SetValue("agility", 10); enemy.attribute_snapshot.SetValue("agility_modifier", 0);
        var state = BattleTestFixture.BuildFlatState(id, new(10, 8));
        state.seed = 77; state.world_coord = session.GetPlayerCoord(); state.encounter_anchor_id = id + "_anchor";
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), worldStep));
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());
        BattleTestFixture.InstallUnits(state, new[] { source }, new[] { enemy });
        session.SetBattleSaveLock(true);
        runtime.PrepareBattleStart(new EncounterAnchorData { entity_id = state.encounter_anchor_id,
            display_name = "Rusted Gear controlled persistence battle", world_coord = state.world_coord });
        runtime.GetBattleRuntime().SetupStateForTests(state); runtime.SetRuntimeBattleState(state);
        source.EnsureCooldownAnchorTyped(0);
        return new(state, source, enemy);
    }

    private void Cast(GameSession session, GameRuntimeFacade runtime, ControlledBattle battle, StringName skillId, BattleUnitState target)
    {
        int nextTu = battle.State.timeline.current_tu + 60;
        battle.State.timeline.current_tu = nextTu;
        battle.Source.AdvanceCooldownClockToTyped(nextTu, 1);
        battle.Source.ResetPerTurnCharges(); battle.Source.ResetTurnStateForTurnStartTyped(); battle.Source.SetCurrentAp(4);
        if (skillId == LifeSupportId) battle.Source.SetCurrentHp(500);
        battle.State.PhaseKind = BattlePhaseKind.UnitActing; battle.State.active_unit_id = battle.Source.unit_id;
        runtime.GetBattleRuntime().OnEquipmentActivationStarted(battle.Source);
        runtime.GetBattleRuntime().OnEquipmentActivationAccepted(battle.Source);
        BattleAvailableSkillEntry entry = Entry(session, battle.Source, battle.State, skillId);
        _test.True(entry?.IsSelectable == true, "The real equipment entry is available before " + skillId);
        if (entry == null) return;
        BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(battle.Source, target, entry, skillId);
        try
        {
            _test.True(runtime.GetBattleRuntime().PreviewCommand(command).allowed, "Canonical command preview permits " + skillId);
            int previousHp = target.GetCurrentHp();
            using var batch = runtime.GetBattleRuntime().IssueCommand(command);
            _test.True(batch != null, "Formal equipment execution produces an event batch.");
            _test.Eq(battle.Source.GetCurrentAp(), 3, "Formal equipment execution pays exactly one AP.");
            _test.True(skillId == LifeSupportId ? target.GetCurrentHp() > previousHp : target.GetCurrentHp() < previousHp,
                "The paid command applies its actual healing or raven damage before writeback.");
        }
        finally { BattleTestFixture.DisposeBattleCommand(command); }
    }

    private static BattleAvailableSkillEntry Entry(GameSession session, BattleUnitState source, BattleState state, StringName skillId) =>
        new BattleSkillAvailabilityService(session.GetSkillDefinitionsTyped(), session.GetEquipmentAbilityBindingDefinitionsTyped(), session.GetItemDefsTyped())
            .BuildView(new BattleSkillAvailabilityQuery { User = source, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, WorldStep = state.GetEnvironmentSnapshot().WorldStep, BattleState = state })
            .SkillEntries.FirstOrDefault(entry => entry.EntryRef.SkillId == skillId);

    private void AssertUsage(EquipmentState equipment, StringName necklaceId, StringName ravenId, int step, int lifeSupport, int ravenStrike, string label)
    {
        _test.Eq(equipment.GetEquippedInstanceId("necklace"), necklaceId, label + ": necklace physical identity.");
        _test.Eq(equipment.GetEquippedInstanceId("special_trinket"), ravenId, label + ": raven physical identity.");
        int period = EquipmentAbilityUsageRuntime.ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind.PerWorldDay, step);
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(equipment.GetEquippedInstance("necklace"), "rusted_gear_life_support",
            EquipmentAbilityUsagePeriodKind.PerWorldDay, period), lifeSupport, label + ": life-support daily count.");
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(equipment.GetEquippedInstance("special_trinket"), "rusted_gear_raven_strike",
            EquipmentAbilityUsagePeriodKind.PerWorldDay, period), ravenStrike, label + ": raven daily count.");
    }
    private static BattleResolutionResult Finish(BattleState state)
    {
        state.PhaseKind = BattlePhaseKind.BattleEnded;
        BattleObjectiveTestFactory.SetEliminationDecision(state, "player");
        var result = BattleObjectiveTestFactory.CreateEliminationResolution("player");
        result.battle_id = state.battle_id; result.seed = state.seed; result.world_coord = state.world_coord;
        result.encounter_anchor_id = state.encounter_anchor_id; result.terrain_profile_id = state.terrain_profile_id;
        return result;
    }
    private static WorldRuntimeData ReadWorld(GameSession session)
    {
        using var lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
}
