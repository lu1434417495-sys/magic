using System;
using System.Linq;
using Godot;

public partial class run_eternal_apprentice_usage_persistence_regression : LifecycleTestSceneTree
{
    private const int BattleWorldStep = 7;
    private const int NextDayWorldStep = 22;
    private static readonly StringName RingId = "acc_eternal_apprentice_ring_1";
    private static readonly StringName NecklaceId = "acc_eternal_apprentice_necklace";
    private static readonly StringName NecklaceSkillId = "equipment_eternal_apprentice_inspiration";
    private static readonly StringName BookId = "acc_eternal_apprentice_trinket";
    private static readonly StringName CopySkillId = "equipment_eternal_apprentice_copy_blur";
    private static readonly StringName ReadMpSkillId = "equipment_eternal_apprentice_read_mp";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { TestWritebackReloadAndReequip(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Eternal Apprentice daily usage persistence regression")); }
    }

    private void TestWritebackReloadAndReequip()
    {
        using var fixture = CreateFixture("writeback");
        if (!fixture.IsReady) return;
        var party = fixture.Session.GetPartyState();
        var member = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
        WorldRuntimeData world;
        using (var lease = fixture.Session.GetWorldDataLease()) world = WorldRuntimeData.FromDictionary(lease.Value);
        _test.True(world.UniqueEquipmentPool.TryTakeReserveByItem(RingId, out var ring), "Take the original world-unique ring.");
        _test.True(world.UniqueEquipmentPool.TryTakeReserveByItem(BookId, out var book), "Take the original world-unique book.");
        _test.True(world.UniqueEquipmentPool.TryTakeReserveByItem(NecklaceId, out var necklace), "Take the original world-unique necklace.");
        if (ring == null || book == null || necklace == null) return;
        _test.True(member.equipment_state.SetEquippedEntry("ring_1", RingId, new StringName[] { "ring_1" }, ring), "Equip ring.");
        _test.True(member.equipment_state.SetEquippedEntry("special_trinket", BookId, new StringName[] { "special_trinket" }, book), "Equip book.");
        _test.True(member.equipment_state.SetEquippedEntry("necklace", NecklaceId, new StringName[] { "necklace" }, necklace), "Equip necklace.");
        world.SetWorldStep(BattleWorldStep);
        _test.Eq((Error)fixture.Session.SetWorldData(world), Error.Ok, "Install world pool state.");
        _test.Eq((Error)fixture.Session.SetPartyState(party), Error.Ok, "Install equipped instances.");
        _test.Eq((Error)fixture.Session.CommitRuntimeState("apprentice_baseline"), Error.Ok, "Persist baseline.");
        fixture.Runtime = new GameRuntimeFacade(); fixture.Runtime.Setup(fixture.Session);
        var runtime = fixture.Runtime.GetBattleRuntime();
        party = fixture.Session.GetPartyState();
        var source = runtime._unit_factory.BuildAllyUnits(party, null).Single(u => u.source_member_id == member.member_id);
        source.faction_id = "player"; source.control_mode = "manual"; source.SetAnchorCoord(new Vector2I(1, 3));
        ConfigureResources(source);
        var enemy = BattleTestFixture.BuildUnit("apprentice_persistence_enemy", "enemy", new Vector2I(4, 3), currentHp: 100);
        var state = BattleTestFixture.BuildFlatState("apprentice_persistence", new Vector2I(12, 10));
        state.seed = 77; state.world_coord = fixture.Session.GetPlayerCoord(); state.encounter_anchor_id = "apprentice_persistence_encounter";
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(new Godot.Collections.Dictionary { ["world_step"] = BattleWorldStep }));
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());
        BattleTestFixture.InstallUnits(state, new[] { source }, new[] { enemy });
        fixture.Session.SetBattleSaveLock(true);
        fixture.Runtime.PrepareBattleStart(new EncounterAnchorData { entity_id = state.encounter_anchor_id,
            display_name = "Apprentice usage persistence", world_coord = state.world_coord });
        runtime.SetupStateForTests(state); fixture.Runtime.SetRuntimeBattleState(state); fixture.BattleState = state;

        // Seed the already-observed fact, then create the grant through the formal equipment command.
        source.TemporarySkills.Observe("mage_blur", 3, 0, 4);
        CastSelf(fixture, source, state, CopySkillId);
        _test.Eq(source.TemporarySkills.Grants.Count, 1, "Copy command creates a battle-only authorization.");
        CastSelf(fixture, source, state, ReadMpSkillId);
        _test.Eq(source.GetCurrentMp(), 500, "Book command restores missing MP.");
        CastSelf(fixture, source, state, NecklaceSkillId, enemy);
        CastSelf(fixture, source, state, NecklaceSkillId, enemy);
        _test.False(FindEquipmentSkill(fixture.Session, source, state, NecklaceSkillId)?.IsSelectable == true, "Necklace consumes both daily uses.");
        source.SetCurrentHp(900);
        _test.False(FindEquipmentSkill(fixture.Session, source, state, ReadMpSkillId)?.IsSelectable == true,
            "Book has exhausted its single daily recovery.");
        AssertUsage(source.GetEquipmentView(), BattleWorldStep, 1, 1, 2, "battle");
        state.PhaseKind = BattlePhaseKind.BattleEnded;
        BattleObjectiveTestFactory.SetEliminationDecision(state, "player");
        _test.True(fixture.Runtime.FinalizeBattleResolution(BuildResolution(state)), "Formal battle writeback and save succeeds.");
        AssertUsage(fixture.Session.GetPartyState().GetMemberState(member.member_id).equipment_state, BattleWorldStep, 1, 1, 2, "writeback");
        ReloadActiveSave(fixture);

        var reloaded = fixture.Session.GetPartyState();
        var loadedMember = reloaded.GetMemberState(reloaded.GetResolvedMainCharacterMemberId());
        AssertUsage(loadedMember.equipment_state, BattleWorldStep, 1, 1, 2, "cold reload");
        _test.False(loadedMember.progression.SkillsTyped.ContainsKey((StringName)"mage_blur"), "Copied spell was not permanently learned.");
        var ringInstanceId = loadedMember.equipment_state.GetEquippedInstanceId("ring_1");
        var bookInstanceId = loadedMember.equipment_state.GetEquippedInstanceId("special_trinket");
        var originalRing = loadedMember.equipment_state.PopEquippedInstance("ring_1");
        var originalBook = loadedMember.equipment_state.PopEquippedInstance("special_trinket");
        _test.True(loadedMember.equipment_state.SetEquippedEntry("ring_1", RingId, new StringName[] { "ring_1" }, originalRing), "Re-equip the original ring instance.");
        _test.True(loadedMember.equipment_state.SetEquippedEntry("special_trinket", BookId, new StringName[] { "special_trinket" }, originalBook), "Re-equip the original book instance.");
        _test.Eq(loadedMember.equipment_state.GetEquippedInstanceId("ring_1"), ringInstanceId, "Ring identity survives re-equip.");
        _test.Eq(loadedMember.equipment_state.GetEquippedInstanceId("special_trinket"), bookInstanceId, "Book identity survives re-equip.");
        AssertUsage(loadedMember.equipment_state, BattleWorldStep, 1, 1, 2, "same-day re-equip");
        _test.Eq((Error)fixture.Session.SetPartyState(reloaded), Error.Ok, "Install re-equipped party.");
        fixture.Runtime = new GameRuntimeFacade(); fixture.Runtime.Setup(fixture.Session);
        runtime = fixture.Runtime.GetBattleRuntime();
        var fresh = runtime._unit_factory.BuildAllyUnits(reloaded, null).Single(u => u.source_member_id == loadedMember.member_id);
        fresh.faction_id = "player"; fresh.control_mode = "manual"; fresh.SetAnchorCoord(new Vector2I(1, 3)); ConfigureResources(fresh);
        var next = BattleTestFixture.BuildFlatState("apprentice_reloaded", new Vector2I(12, 10));
        next.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(new Godot.Collections.Dictionary { ["world_step"] = BattleWorldStep }));
        BattleTestFixture.InstallUnits(next, new[] { fresh }, Array.Empty<BattleUnitState>());
        runtime.SetupStateForTests(next); ResetActivation(fresh, next);
        _test.Eq(fresh.TemporarySkills.Observations.Count, 0, "Observations do not enter the next battle.");
        _test.Eq(fresh.TemporarySkills.Grants.Count, 0, "Authorization does not enter the next battle.");
        fresh.TemporarySkills.Observe("mage_blur", 3, 0, 4);
        _test.False(FindEquipmentSkill(fixture.Session, fresh, next, CopySkillId)?.IsSelectable == true,
            "A new observation cannot bypass the same-day ring quota.");
        _test.False(FindEquipmentSkill(fixture.Session, fresh, next, ReadMpSkillId)?.IsSelectable == true, "Same-day re-equipped book remains exhausted.");
        _test.False(FindEquipmentSkill(fixture.Session, fresh, next, NecklaceSkillId)?.IsSelectable == true, "Same-day necklace remains exhausted.");
        next.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(new Godot.Collections.Dictionary { ["world_step"] = NextDayWorldStep }));
        AssertUsage(fresh.GetEquipmentView(), NextDayWorldStep, 0, 0, 0, "next day");
        _test.True(FindEquipmentSkill(fixture.Session, fresh, next, CopySkillId)?.IsSelectable == true, "Next day restores the ring quota.");
        _test.True(FindEquipmentSkill(fixture.Session, fresh, next, ReadMpSkillId)?.IsSelectable == true, "Next day restores the book quota.");
        _test.True(FindEquipmentSkill(fixture.Session, fresh, next, NecklaceSkillId)?.IsSelectable == true, "Next day restores the necklace quota.");
    }

    private static void ConfigureResources(BattleUnitState source)
    {
        source.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
        source.attribute_snapshot.SetValue(AttributeService.MP_MAX, 500);
        source.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 500);
        source.attribute_snapshot.SetValue(AttributeService.AURA_MAX, 100);
        source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        source.SetCombatResources(900, 480, 500, 100, 3, 4);
    }

    private void CastSelf(IsolatedRuntimeFixture fixture, BattleUnitState source, BattleState state, StringName skillId, BattleUnitState target = null)
    {
        target ??= source;
        ResetActivation(source, state);
        var entry = FindEquipmentSkill(fixture.Session, source, state, skillId);
        _test.True(entry?.IsSelectable == true, "Equipment entry is available: " + skillId);
        if (entry == null) return;
        var command = new BattleCommand { CommandKind = skillId == CopySkillId ? BattleCommandKind.PrepareTemporarySkill : BattleCommandKind.Skill, unit_id = source.unit_id,
            skill_id = entry.EntryRef.SkillId, skill_entry_id = entry.EntryRef.SkillEntryId,
            target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord() };
        try
        {
            command.AddTargetUnitId(target.unit_id);
            _test.True(fixture.Runtime.GetBattleRuntime().PreviewCommand(command).allowed, "Formal preview allows " + skillId);
            using var batch = fixture.Runtime.GetBattleRuntime().IssueCommand(command);
            _test.True(batch != null, "Formal command produces a result: " + skillId);
        }
        finally { BattleTestFixture.DisposeBattleCommand(command); }
    }

    private void AssertUsage(EquipmentState equipment, int step, int ringCount, int bookCount, int necklaceCount, string label)
    {
        int day = EquipmentAbilityUsageRuntime.ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind.PerWorldDay, step);
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(equipment.GetEquippedInstance("ring_1"), "eternal_apprentice_copy", EquipmentAbilityUsagePeriodKind.PerWorldDay, day), ringCount, label + " ring usage");
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(equipment.GetEquippedInstance("special_trinket"), "eternal_apprentice_read", EquipmentAbilityUsagePeriodKind.PerWorldDay, day), bookCount, label + " book usage");
        _test.Eq(EquipmentAbilityUsageRuntime.GetUsedCount(equipment.GetEquippedInstance("necklace"), "eternal_apprentice_inspiration", EquipmentAbilityUsagePeriodKind.PerWorldDay, day), necklaceCount, label + " necklace usage");
    }

    private IsolatedRuntimeFixture CreateFixture(string suffix)
    {
        string runId = $"{suffix}-{Guid.NewGuid():N}";
        string directory = $"user://test_eternal-apprentice_daily_usage/{runId}";
        var options = new GameSessionPersistenceOptions(directory, $"{directory}/index.dat");
        var session = new GameSession(options);
        ProcessContentHost host = Root
            .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
            .ContentHost;
        ContentSnapshot snapshot = host.GetSnapshot();
        string borrowerId = $"content-snapshot:eternal-apprentice-daily:{runId}";
        host.RegisterSnapshotBorrower(borrowerId, session);
        bool borrowerBound = false;
        try
        {
            session.BindContent(snapshot);
            session.BindContentBorrower(host, borrowerId);
            borrowerBound = true;
            session.SetRandomStartingSkillSelectorForTests(_ => "archer_aimed_shot");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "Isolated persistence fixture creates a save.");
            if (createError != Error.Ok)
            {
                session.ClearPersistedGame();
                session.Dispose();
                return IsolatedRuntimeFixture.Failed(options, _test);
            }
            return new IsolatedRuntimeFixture(options, session, _test);
        }
        catch
        {
            if (!borrowerBound)
                host.UnregisterSnapshotBorrower(borrowerId);
            if (!session.IsClosed)
                session.Dispose();
            throw;
        }
    }

    private static void ResetActivation(BattleUnitState source, BattleState state)
    {
        source.ResetPerTurnCharges();
        source.ResetTurnStateForTurnStartTyped();
        source.SetCombatResources(source.GetCurrentHp(), source.GetCurrentMp(), 500, 100, 3, 4);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = source.unit_id;
    }

    private static BattleAvailableSkillEntry FindEquipmentSkill(
        GameSession session,
        BattleUnitState source,
        BattleState state,
        StringName skillId
    )
    {
        return new BattleSkillAvailabilityService(
            session.GetSkillDefinitionsTyped(),
            session.GetEquipmentAbilityBindingDefinitionsTyped(),
            session.GetItemDefsTyped()
        ).BuildView(
            new BattleSkillAvailabilityQuery
            {
                User = source,
                IncludeKnownSkills = false,
                IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = state.GetEnvironmentSnapshot().WorldStep,
                BattleState = state,
            }
        ).SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == skillId);
    }

    private static BattleResolutionResult BuildResolution(BattleState state)
    {
        BattleResolutionResult result = BattleObjectiveTestFactory.CreateEliminationResolution("player");
        result.battle_id = state.battle_id;
        result.seed = state.seed;
        result.world_coord = state.world_coord;
        result.encounter_anchor_id = state.encounter_anchor_id;
        result.terrain_profile_id = state.terrain_profile_id;
        return result;
    }

    private void ReloadActiveSave(IsolatedRuntimeFixture fixture)
    {
        string saveId = fixture.Session.GetActiveSaveId();
        fixture.Runtime?.Dispose();
        fixture.Runtime = null;
        fixture.Session.UnloadActiveWorld();
        _test.False(fixture.Session.HasActiveWorld(), "验证前应先卸载 GameSession 的活动世界内存态。");
        _test.Eq(
            (Error)fixture.Session.LoadSave(saveId),
            Error.Ok,
            "永恒学徒每日次数应能从独立磁盘存档重新加载。"
        );
    }

    private sealed class IsolatedRuntimeFixture : IDisposable
    {
        private readonly TestHarness _test;
        private bool _disposed;

        internal IsolatedRuntimeFixture(
            GameSessionPersistenceOptions options,
            GameSession session,
            TestHarness test
        )
        {
            Options = options;
            Session = session;
            _test = test;
        }

        internal GameSessionPersistenceOptions Options { get; }
        internal GameSession Session { get; }
        internal GameRuntimeFacade Runtime { get; set; }
        internal BattleState BattleState { get; set; }
        internal bool IsReady => Session != null;

        internal static IsolatedRuntimeFixture Failed(
            GameSessionPersistenceOptions options,
            TestHarness test
        ) => new(options, null, test);

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Runtime?.Dispose();
            if (Session == null || Session.IsClosed)
                return;
            Session.fail_payload_write = false;
            Session.SetBattleSaveLock(false);
            _test.Eq(
                (Error)Session.ClearPersistedGame(),
                Error.Ok,
                "永恒学徒持久化回归应清理本次隔离存档目录。"
            );
            _test.False(
                DirAccess.DirExistsAbsolute(ProjectSettings.GlobalizePath(Options.SaveDirectory)),
                "永恒学徒持久化回归不应遗留本次隔离存档目录。"
            );
            Session.Dispose();
        }
    }
}
