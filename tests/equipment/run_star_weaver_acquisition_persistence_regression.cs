using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_star_weaver_acquisition_persistence_regression : LifecycleTestSceneTree
{
    private const string TempName = "star-weaver-acquisition-persistence";
    private const int BattleWorldStep = 7;
    private const int NextDayWorldStep = 22;
    private static readonly StringName SetId = "star_weaver_11_set";
    private static readonly StringName MirrorItemId = "acc_star_weaver_11_trinket";
    private static readonly StringName UsageId = "star_weaver_11_mirror_fixed";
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
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "production new save initializes the unique equipment pool");
            if (!session.HasActiveWorld()) return;

            var sets = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            _test.True(sets.TryGetValue(SetId, out var definition), "production snapshot publishes Star Weaver set");
            if (definition == null) return;
            _test.Eq(definition.MinimumMainCharacterHighestProfessionRank, 12, "production Star Weaver acquisition rank is twelve");
            _test.Eq(session.GetContentCatalogTyped().GetWorldUniqueGearSetIdsTyped().Count(id => id == SetId), 1,
                "production new-world registry contains the set exactly once");
            WorldRuntimeData initialWorld = ReadWorld(session);
            var initialInstances = initialWorld.UniqueEquipmentPool.SnapshotInstances()
                .Where(instance => definition.MemberItemIds.Contains(instance.item_id)).ToArray();
            _test.Eq(initialInstances.Length, 10, "new world mints all ten Star Weaver members");
            _test.Eq(initialInstances.Select(instance => instance.item_id).Distinct().Count(), 10, "each member is minted once");
            _test.Eq(initialInstances.Select(instance => instance.instance_id).Distinct().Count(), 10, "ten physical members have distinct stable identities");
            var originalMirror = initialInstances.Single(instance => instance.item_id == MirrorItemId);
            StringName mirrorInstanceId = originalMirror.instance_id;

            PartyState party = session.GetPartyState();
            var main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            _test.True(main?.progression != null, "new world supplies its authoritative main character");
            if (main?.progression == null) return;
            UnitProgress originalProgression = main.progression.DuplicateState();
            var profession = new UnitProfessionProgress { profession_id = "warrior", rank = 11 };
            main.progression.SetProfessionProgress(profession);
            main.progression.character_level = 20;
            var secondary = new UnitProfessionProgress { profession_id = "mage", rank = 1 };
            main.progression.SetProfessionProgress(secondary);
            var blocked = WorldUniqueEquipmentAcquisitionRules.Evaluate(MirrorItemId, party, sets);
            _test.False(blocked.Satisfied, "character level twenty and summed profession ranks twelve cannot satisfy highest-rank gate");
            _test.Eq(blocked.ActualHighestProfessionRank, 11, "gate uses highest single main-character profession rank");
            secondary.rank = 12;
            _test.True(WorldUniqueEquipmentAcquisitionRules.Evaluate(MirrorItemId, party, sets).Satisfied,
                "a second main-character profession at twelve satisfies the highest-rank gate");
            main.progression.RemoveProfessionProgress(secondary.profession_id);

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            IGameRuntimeBattleLootCommitPort loot = runtime;
            _test.True(loot.TryRollBattleLootEquipment(MirrorItemId, 1, 0, out var rejectedLoot), "rank-eleven specified-loot request resolves");
            _test.Eq(rejectedLoot.Count, 0, "formal loot port rejects Star Weaver below rank twelve");
            _test.True(runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.SnapshotInstances()
                .Any(instance => instance.instance_id == mirrorInstanceId), "rejected loot preserves original physical mirror in reserve");
            profession.rank = 12;
            _test.True(loot.TryRollBattleLootEquipment(MirrorItemId, 1, 0, out var awardedLoot), "rank-twelve specified-loot request resolves");
            _test.Eq(awardedLoot.Count, 1, "formal loot port releases one mirror at rank twelve");
            if (awardedLoot.Count != 1) return;
            _test.Eq(awardedLoot[0].instance_id, mirrorInstanceId, "acquisition transfers original world instance without minting replacement");

            party = runtime.GetPartyState();
            main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            // Rank-gate probes deliberately use inconsistent ranks/character level.
            // Restore the production new-save history before exercising strict persistence.
            main.progression = originalProgression;
            _test.True(main.equipment_state.SetEquippedEntry("special_trinket", MirrorItemId,
                new StringName[] { "special_trinket" }, awardedLoot[0]), "main character equips the acquired physical mirror");
            WorldRuntimeData world = runtime.GetActiveWorldRuntimeData();
            world.SetWorldStep(BattleWorldStep);
            var worldError = (Error)session.SetWorldData(world);
            _test.Eq(worldError, Error.Ok, "acquired reserve state enters session");
            if (worldError != Error.Ok) return;
            var partyError = (Error)session.SetPartyState(party);
            _test.Eq(partyError, Error.Ok, "equipped original mirror enters session");
            if (partyError != Error.Ok) return;
            var commitError = (Error)session.CommitRuntimeState("star_weaver_persistence_baseline");
            _test.Eq(commitError, Error.Ok, "pre-battle baseline persists");
            if (commitError != Error.Ok) return;
            runtime.Dispose(); runtime = null;
            runtime = new GameRuntimeFacade(); runtime.Setup(session);

            RuntimeCommandResult outsideBattle = runtime.CommandBattlePrepareRollTyped(
                "fixed:unavailable", PredeterminedCheckKind.Attack, "not_in_battle");
            _test.False(outsideBattle.Ok, "The preparation command must be denied outside a battle.");
            BattleState battle = StartBattle(session, runtime, out BattleUnitState holder, out BattleUnitState target);
            SpendBothMirrorUses(runtime, battle, holder, target);
            AssertUsage(holder.GetEquipmentView(), mirrorInstanceId, BattleWorldStep, 2, "battle owner");
            battle.PhaseKind = BattlePhaseKind.BattleEnded;
            BattleObjectiveTestFactory.SetEliminationDecision(battle, "player");
            var resolution = BattleObjectiveTestFactory.CreateEliminationResolution("player");
            resolution.battle_id = battle.battle_id; resolution.seed = battle.seed;
            resolution.world_coord = battle.world_coord; resolution.encounter_anchor_id = battle.encounter_anchor_id;
            resolution.terrain_profile_id = battle.terrain_profile_id;
            bool finalized = runtime.FinalizeBattleResolution(resolution);
            _test.True(finalized, "formal facade battle resolution writes equipment usage and commits save");
            if (!finalized) return;
            AssertPartyUsage(session.GetPartyState(), mirrorInstanceId, 2, "post-resolution session");

            string saveId = session.GetActiveSaveId();
            runtime.Dispose(); runtime = null;
            session.UnloadActiveWorld();
            var loadError = (Error)session.LoadSave(saveId);
            _test.Eq(loadError, Error.Ok, "isolated on-disk save reload succeeds");
            if (loadError != Error.Ok || !session.HasActiveWorld()) return;
            AssertPartyUsage(session.GetPartyState(), mirrorInstanceId, 2, "disk-reloaded party");
            var remaining = ReadWorld(session).UniqueEquipmentPool.SnapshotInstances()
                .Where(instance => definition.MemberItemIds.Contains(instance.item_id)).ToArray();
            _test.Eq(remaining.Length, 9, "load retains nine reserved members and does not mint another mirror");
            _test.False(remaining.Any(instance => instance.item_id == MirrorItemId), "equipped unique mirror does not reappear in reserve on load");
            _test.True(remaining.All(instance => initialInstances.Any(original => original.instance_id == instance.instance_id)),
                "all remaining unique members retain their original identities across disk reload");

            runtime = new GameRuntimeFacade(); runtime.Setup(session);
            BattleRuntimeModule reloadedBattleRuntime = runtime.GetBattleRuntime();
            var reloadedParty = runtime.GetPartyState();
            BattleUnitState reloadedHolder = reloadedBattleRuntime._unit_factory.BuildAllyUnits(reloadedParty, null)
                .Single(unit => unit.source_member_id == reloadedParty.GetResolvedMainCharacterMemberId());
            Prime(reloadedHolder, new(1, 3));
            BattleState reloadedBattle = BuildBattle("star_weaver_mirror_reloaded", reloadedHolder,
                BattleTestFixture.BuildUnit("reload_target", "player", new(2, 3), currentHp: 100), BattleWorldStep);
            reloadedBattleRuntime.SetupStateForTests(reloadedBattle);
            Accept(reloadedBattleRuntime, reloadedBattle, reloadedHolder);
            var mirrorOption = MirrorOption(reloadedBattleRuntime);
            _test.Eq(mirrorOption.RemainingUses, 0, "same-day reload exposes zero mirror uses remaining");
            _test.False(mirrorOption.IsAvailable, "same-day reload cannot reset daily preparation allowance");
            _test.True(reloadedHolder.PredeterminedRolls.Get(PredeterminedCheckKind.Attack) == null
                && reloadedHolder.PredeterminedRolls.Get(PredeterminedCheckKind.SavingThrow) == null,
                "battle-only target preparations are absent from a new battle after world save/load");
            reloadedBattle.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), NextDayWorldStep));
            reloadedBattleRuntime.ReconcileEquipmentTemporalState();
            Accept(reloadedBattleRuntime, reloadedBattle, reloadedHolder);
            var refreshed = MirrorOption(reloadedBattleRuntime);
            _test.Eq(refreshed.RemainingUses, 2, "next world day exposes exactly two mirror uses");
            _test.True(refreshed.IsAvailable, "next-day mirror preparation is available");
            AssertPartyUsage(session.GetPartyState(), mirrorInstanceId, 2, "read-only next-day query preserves previous-day persisted ledger");
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() => { if (session?.HasActiveWorld() == true) { session.SetBattleSaveLock(false); session.UnloadActiveWorld(); } });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempName, ownedDirectory));
            RequestTestExit(_test.Finish("Star Weaver acquisition and persistence regression"));
        }
        void Cleanup(Action action)
        {
            try { action(); }
            catch (Exception ex) { _test.Fail($"Isolated persistence cleanup failed: {ex}"); }
        }
    }

    private BattleState StartBattle(GameSession session, GameRuntimeFacade runtime,
        out BattleUnitState holder, out BattleUnitState target)
    {
        var party = runtime.GetPartyState();
        var module = runtime.GetBattleRuntime();
        holder = module._unit_factory.BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == party.GetResolvedMainCharacterMemberId());
        Prime(holder, new(1, 3));
        target = BattleTestFixture.BuildUnit("mirror_target", "player", new(2, 3), currentHp: 100);
        BattleState state = BuildBattle("star_weaver_mirror_persistence", holder, target, BattleWorldStep);
        state.seed = 83; state.world_coord = session.GetPlayerCoord(); state.encounter_anchor_id = "star_weaver_mirror_persistence_encounter";
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());
        session.SetBattleSaveLock(true);
        runtime.PrepareBattleStart(new EncounterAnchorData { entity_id = state.encounter_anchor_id,
            display_name = "Star Weaver mirror persistence regression", world_coord = state.world_coord });
        module.SetupStateForTests(state); runtime.SetRuntimeBattleState(state);
        Accept(module, state, holder);
        return state;
    }

    private void SpendBothMirrorUses(GameRuntimeFacade facade, BattleState state, BattleUnitState holder, BattleUnitState target)
    {
        BattleRuntimeModule runtime = facade.GetBattleRuntime();
        EquipmentState holderEquipment = holder.GetEquipmentView();
        int initialUses = Used(holderEquipment, BattleWorldStep);
        RuntimeCommandResult missingOption = facade.CommandBattlePrepareRollTyped(
            "", PredeterminedCheckKind.Attack, target.unit_id);
        RuntimeCommandResult missingTarget = facade.CommandBattlePrepareRollTyped(
            MirrorOption(runtime).OptionId, PredeterminedCheckKind.Attack, "");
        _test.False(missingOption.Ok, "A battle preparation needs a selected option.");
        _test.False(missingTarget.Ok, "A battle preparation needs a selected target.");
        _test.Eq(Used(holderEquipment, BattleWorldStep), initialUses,
            "Incomplete preparation does not consume the acquired instance's daily uses.");
        foreach (PredeterminedCheckKind kind in new[] { PredeterminedCheckKind.Attack, PredeterminedCheckKind.SavingThrow })
        {
            Accept(runtime, state, holder);
            var option = MirrorOption(runtime);
            _test.True(option.IsAvailable, "unused daily mirror charge is selectable in a fresh accepted action");
            BattleUnitState recipient = kind == PredeterminedCheckKind.Attack ? holder : target;
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.PrepareRoll,
                unit_id = holder.unit_id,
                target_unit_id = recipient.unit_id,
            };
            command.SetPredeterminedRollSelection(new(option.OptionId, kind));
            int before = Used(holder.GetEquipmentView(), BattleWorldStep);
            var preview = runtime.PreviewCommand(command);
            try
            {
                _test.True(preview.allowed, "production mirror preparation preview is legal");
                _test.Eq(Used(holder.GetEquipmentView(), BattleWorldStep), before, "mirror preview preserves persistent daily usage");
                RuntimeCommandResult submitted = facade.CommandBattlePrepareRollTyped(option.OptionId, kind, recipient.unit_id);
                _test.True(submitted.Ok, $"Production mirror preparation submits through the battle facade: {submitted.Message}");
                _test.Eq(Used(holder.GetEquipmentView(), BattleWorldStep), before + 1, "accepted preparation commits exactly one daily use");
                _test.True(BattlePredeterminedRollRules.Peek(state, recipient, kind)?.NaturalRoll == 20, "production mirror grants fixed natural twenty");
            }
            finally { BattleTestFixture.DisposeBattlePreview(preview); BattleTestFixture.DisposeBattleCommand(command); }
        }
        Accept(runtime, state, holder);
        _test.False(MirrorOption(runtime).IsAvailable, "third accepted action cannot spend a third mirror daily use");
        _test.Eq(Used(holder.GetEquipmentView(), BattleWorldStep), 2, "daily resource remains capped at two");
    }

    private static BattlePredeterminedRollOption MirrorOption(BattleRuntimeModule runtime) => runtime.GetPredeterminedRollOptions()
        .Single(option => option.OptionId.StartsWith("fixed:", StringComparison.Ordinal));
    private static void Accept(BattleRuntimeModule runtime, BattleState state, BattleUnitState holder)
    {
        holder.ResetPerTurnCharges(); holder.ResetTurnStateForTurnStartTyped(); holder.SetCurrentAp(0);
        state.PhaseKind = BattlePhaseKind.UnitActing; state.active_unit_id = holder.unit_id;
        runtime.OnEquipmentActivationAccepted(holder);
    }
    private static void Prime(BattleUnitState holder, Vector2I coord)
    {
        holder.faction_id = "player"; holder.control_mode = "manual"; holder.SetAnchorCoord(coord);
        holder.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100); holder.SetCombatResources(100, 0, 30, 0, 0, 2);
    }
    private static BattleState BuildBattle(string battleId, BattleUnitState holder, BattleUnitState target, int worldStep)
    {
        var state = BattleTestFixture.BuildFlatState(battleId, new(10, 7));
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), worldStep));
        var enemy = BattleTestFixture.BuildUnit("mirror_enemy", "enemy", new(6, 3), currentHp: 1000);
        BattleTestFixture.InstallUnits(state, new[] { holder, target }, new[] { enemy });
        return state;
    }
    private static WorldRuntimeData ReadWorld(GameSession session)
    {
        using var lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
    private static int Used(EquipmentState equipment, int worldStep) => EquipmentAbilityUsageRuntime.GetUsedCount(
        equipment?.GetEquippedInstance("special_trinket"), UsageId, EquipmentAbilityUsagePeriodKind.PerWorldDay,
        EquipmentAbilityUsageRuntime.ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind.PerWorldDay, worldStep));
    private void AssertPartyUsage(PartyState party, StringName expectedInstance, int expected, string label)
    {
        var member = party?.GetMemberState(party.GetResolvedMainCharacterMemberId());
        _test.True(member?.equipment_state != null, $"{label} exposes the persisted main-character equipment owner");
        if (member?.equipment_state == null) return;
        AssertUsage(member.equipment_state, expectedInstance, BattleWorldStep, expected, label);
    }
    private void AssertUsage(EquipmentState equipment, StringName expectedInstance, int worldStep, int expected, string label)
    {
        _test.Eq(equipment.GetEquippedInstanceId("special_trinket"), expectedInstance, $"{label} retains physical mirror identity");
        _test.Eq(Used(equipment, worldStep), expected, $"{label} retains exact daily mirror usage");
    }
}
