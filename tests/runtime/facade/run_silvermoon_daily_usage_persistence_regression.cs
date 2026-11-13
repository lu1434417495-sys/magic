using System;
using System.Linq;
using Godot;

public partial class run_silvermoon_daily_usage_persistence_regression : LifecycleTestSceneTree
{
    private const int BattleWorldStep = 7;
    private const int NextDayWorldStep = 22;

    private static readonly StringName CloakItemId = "acc_silvermoon_ranger_cloak";
    private static readonly StringName TrinketItemId = "acc_silvermoon_ranger_trinket";
    private static readonly StringName MoonFlashSkillId = "equipment_silvermoon_moon_flash";
    private static readonly StringName MoonlightSkillId = "equipment_silvermoon_moonlight";
    private static readonly StringName MoonFlashUsageId = "grant.silvermoon_ranger.moon_flash";
    private static readonly StringName MoonlightUsageId = "grant.silvermoon_ranger.moonlight";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestSuccessfulFinalizePersistsDailyUsageAcrossReload();
            TestFailedFinalizeRetainsRetryableUsageWithoutResetOrDoubleCount();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Silvermoon daily usage persistence regression"));
        }
    }

    private void TestSuccessfulFinalizePersistsDailyUsageAcrossReload()
    {
        using var fixture = CreateFixture("success");
        if (!fixture.IsReady)
            return;

        EquipSilvermoonDailyItems(fixture);
        StartBattleAndSpendBothDailyUses(fixture, "silvermoon_daily_success");

        BattleResolutionResult resolution = BuildResolution(fixture.BattleState);
        _test.True(
            fixture.Runtime.FinalizeBattleResolution(resolution),
            "银月每日技能战斗应通过正式 facade 结算并写回。"
        );

        AssertPartyUsage(fixture.Session.GetPartyState(), 1, 1, "结算后的 GameSession 内存态");
        AssertCanonicalPartyBindings(fixture, "成功结算后");
        ReloadActiveSave(fixture);
        AssertReloadedAvailability(fixture, "成功结算并卸载重载后");
    }

    private void TestFailedFinalizeRetainsRetryableUsageWithoutResetOrDoubleCount()
    {
        using var fixture = CreateFixture("retry");
        if (!fixture.IsReady)
            return;

        EquipSilvermoonDailyItems(fixture);
        StartBattleAndSpendBothDailyUses(fixture, "silvermoon_daily_retry");
        BattleResolutionResult resolution = BuildResolution(fixture.BattleState);

        fixture.Session.fail_payload_write = true;
        bool firstFinalize = fixture.Runtime.FinalizeBattleResolution(resolution);
        fixture.Session.fail_payload_write = false;

        _test.False(firstFinalize, "最终 payload 写入失败时，银月战斗结算应明确失败。");
        _test.True(fixture.Session.IsBattleSaveLocked(), "保存失败后应恢复 battle save lock 以保留重试边界。");
        BattleState retainedState = fixture.Runtime.GetBattleRuntime().GetState();
        _test.True(
            retainedState != null && retainedState.battle_id == fixture.BattleState.battle_id,
            "保存失败后应保留同一战斗上下文以供重试。"
        );
        AssertBattleUsage(retainedState, 1, 1, "保存失败回滚后");

        _test.True(
            fixture.Runtime.FinalizeBattleResolution(resolution),
            "清除可控写入故障后，同一战斗结算应可重试成功。"
        );
        AssertPartyUsage(fixture.Session.GetPartyState(), 1, 1, "重试成功后的 GameSession 内存态");
        AssertCanonicalPartyBindings(fixture, "失败重试成功后");

        ReloadActiveSave(fixture);
        AssertReloadedAvailability(fixture, "失败后重试并卸载重载后");
    }

    private void AssertCanonicalPartyBindings(IsolatedRuntimeFixture fixture, string context)
    {
        PartyState canonical = fixture.Session.GetPartyState();
        _test.True(ReferenceEquals(canonical, fixture.Runtime.GetPartyState()),
            $"{context} session 与 runtime 必须采用同一队伍聚合。");
        _test.True(ReferenceEquals(canonical, fixture.Runtime.GetCharacterManagement().GetPartyState()),
            $"{context}角色服务必须采用 session 接纳的聚合。");
    }

    private IsolatedRuntimeFixture CreateFixture(string suffix)
    {
        string runId = $"{suffix}-{Guid.NewGuid():N}";
        string directory = $"user://test_silvermoon_daily_usage/{runId}";
        var options = new GameSessionPersistenceOptions(directory, $"{directory}/index.dat");
        var session = new GameSession(options);
        ProcessContentHost host = Root
            .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
            .ContentHost;
        ContentSnapshot snapshot = host.GetSnapshot();
        string borrowerId = $"content-snapshot:silvermoon-daily:{runId}";
        host.RegisterSnapshotBorrower(borrowerId, session);
        bool borrowerBound = false;
        try
        {
            session.BindContent(snapshot);
            session.BindContentBorrower(host, borrowerId);
            borrowerBound = true;
            session.SetRandomStartingSkillSelectorForTests(_ => "archer_aimed_shot");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "隔离银月持久化回归应能创建正式测试世界存档。");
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

    private void EquipSilvermoonDailyItems(IsolatedRuntimeFixture fixture)
    {
        PartyState party = fixture.Session.GetPartyState();
        StringName memberId = party.GetResolvedMainCharacterMemberId();
        PartyMemberState member = party.GetMemberState(memberId);
        _test.True(member != null, "测试新档应包含正式主角成员。");
        if (member == null)
            return;

        WorldRuntimeData world;
        using (GodotProjectionLease<Godot.Collections.Dictionary> lease = fixture.Session.GetWorldDataLease())
            world = WorldRuntimeData.FromDictionary(lease.Value);
        _test.True(world?.UniqueEquipmentPool != null, "测试新档应初始化世界唯一装备池。");
        if (world?.UniqueEquipmentPool == null)
            return;

        _test.True(
            world.UniqueEquipmentPool.TryTakeReserveByItem(CloakItemId, out EquipmentInstanceState cloak),
            "唯一池应提供银月斗篷原实例。"
        );
        _test.True(
            world.UniqueEquipmentPool.TryTakeReserveByItem(TrinketItemId, out EquipmentInstanceState trinket),
            "唯一池应提供银月吊坠原实例。"
        );
        if (cloak == null || trinket == null)
            return;

        _test.True(
            member.equipment_state.SetEquippedEntry(
                "cloak",
                CloakItemId,
                new StringName[] { "cloak" },
                cloak
            ),
            "主角应能装备唯一池中的银月斗篷实例。"
        );
        _test.True(
            member.equipment_state.SetEquippedEntry(
                "special_trinket",
                TrinketItemId,
                new StringName[] { "special_trinket" },
                trinket
            ),
            "主角应能装备唯一池中的银月吊坠实例。"
        );

        world.SetWorldStep(BattleWorldStep);
        _test.Eq((Error)fixture.Session.SetWorldData(world), Error.Ok, "银月测试世界态应能写入 session。");
        _test.Eq((Error)fixture.Session.SetPartyState(party), Error.Ok, "银月测试装备态应能写入 session。");
        _test.Eq(
            (Error)fixture.Session.CommitRuntimeState("silvermoon_daily_fixture"),
            Error.Ok,
            "银月测试的战前基线应先独立落盘。"
        );

        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
    }

    private void StartBattleAndSpendBothDailyUses(
        IsolatedRuntimeFixture fixture,
        StringName battleId
    )
    {
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        PartyState party = fixture.Runtime.GetPartyState();
        StringName memberId = party.GetResolvedMainCharacterMemberId();
        BattleUnitState source = battleRuntime._unit_factory
            .BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == memberId);
        source.faction_id = "player";
        source.SetAnchorCoord(new Vector2I(1, 3));
        source.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
        source.attribute_snapshot.SetValue(AttributeService.MP_MAX, 500);
        source.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 500);
        source.attribute_snapshot.SetValue(AttributeService.AURA_MAX, 100);
        source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        source.SetCombatResources(1000, 500, 500, 100, 3, 4);

        BattleUnitState enemy = BattleTestFixture.BuildUnit(
            $"{battleId}_enemy",
            "enemy",
            new Vector2I(4, 3),
            currentHp: 2000
        );
        enemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 2000);
        enemy.attribute_snapshot.SetValue("agility", 10);
        enemy.attribute_snapshot.SetValue("constitution", 10);
        enemy.attribute_snapshot.SetValue("armor_class", 10);
        enemy.SetEquipmentView(new EquipmentState());
        BattleState state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(12, 10));
        state.seed = 77;
        state.world_coord = fixture.Session.GetPlayerCoord();
        state.encounter_anchor_id = $"{battleId}_encounter";
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = BattleWorldStep }
            )
        );
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());
        BattleTestFixture.InstallUnits(state, new[] { source }, new[] { enemy });

        fixture.Session.SetBattleSaveLock(true);
        fixture.Runtime.PrepareBattleStart(
            new EncounterAnchorData
            {
                entity_id = state.encounter_anchor_id,
                display_name = "银月每日次数持久化测试",
                world_coord = state.world_coord,
            }
        );
        battleRuntime.SetupStateForTests(state);
        fixture.Runtime.SetRuntimeBattleState(state);
        fixture.BattleState = state;
        BattleTestFixture.ConfigureHitResolverForTests(battleRuntime, new FixedHitResolver(20));

        ResetActivation(source, state);
        BattleAvailableSkillEntry flash = FindEquipmentSkill(fixture.Session, source, state, MoonFlashSkillId);
        _test.True(flash?.IsSelectable == true, "正式战斗中月光致盲应在当日可用。");
        if (flash == null)
            return;
        BattleCommand flashCommand = new()
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = source.unit_id,
            skill_id = flash.EntryRef.SkillId,
            skill_entry_id = flash.EntryRef.SkillEntryId,
            target_unit_id = enemy.unit_id,
            target_coord = enemy.GetAnchorCoord(),
        };
        flashCommand.AddTargetUnitId(enemy.unit_id);
        _test.True(battleRuntime.PreviewCommand(flashCommand).allowed, "月光致盲正式命令应可提交。");
        battleRuntime.IssueCommand(flashCommand);

        ResetActivation(source, state);
        BattleAvailableSkillEntry moonlight = FindEquipmentSkill(
            fixture.Session,
            source,
            state,
            MoonlightSkillId
        );
        _test.True(moonlight?.IsSelectable == true, "正式战斗中人工月光应在当日可用。");
        if (moonlight == null)
            return;
        BattleCommand moonlightCommand = new()
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = source.unit_id,
            skill_id = moonlight.EntryRef.SkillId,
            skill_entry_id = moonlight.EntryRef.SkillEntryId,
            target_coord = source.GetAnchorCoord(),
        };
        moonlightCommand.AddTargetCoord(source.GetAnchorCoord());
        _test.True(battleRuntime.PreviewCommand(moonlightCommand).allowed, "人工月光正式命令应可提交。");
        battleRuntime.IssueCommand(moonlightCommand);

        ResetActivation(source, state);
        AssertBattleUsage(state, 1, 1, "两项正式技能提交后");
        _test.False(
            FindEquipmentSkill(fixture.Session, source, state, MoonFlashSkillId)?.IsSelectable == true,
            "同一世界日月光致盲应已耗尽。"
        );
        _test.False(
            FindEquipmentSkill(fixture.Session, source, state, MoonlightSkillId)?.IsSelectable == true,
            "同一世界日人工月光应已耗尽。"
        );

        state.PhaseKind = BattlePhaseKind.BattleEnded;
        BattleObjectiveTestFactory.SetEliminationDecision(state, "player");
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
            "银月每日次数应能从独立磁盘存档重新加载。"
        );
    }

    private void AssertReloadedAvailability(IsolatedRuntimeFixture fixture, string prefix)
    {
        PartyState party = fixture.Session.GetPartyState();
        AssertPartyUsage(party, 1, 1, prefix);
        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        StringName memberId = party.GetResolvedMainCharacterMemberId();
        BattleUnitState source = battleRuntime._unit_factory
            .BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == memberId);
        source.faction_id = "player";
        source.SetAnchorCoord(new Vector2I(1, 3));
        source.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
        source.attribute_snapshot.SetValue(AttributeService.MP_MAX, 500);
        source.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 500);
        source.attribute_snapshot.SetValue(AttributeService.AURA_MAX, 100);
        source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        source.SetCombatResources(1000, 500, 500, 100, 3, 4);

        BattleState state = BattleTestFixture.BuildFlatState(
            "silvermoon_daily_reloaded_availability",
            new Vector2I(12, 10)
        );
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = BattleWorldStep }
            )
        );
        BattleTestFixture.InstallUnits(
            state,
            new[] { source },
            Array.Empty<BattleUnitState>()
        );
        battleRuntime.SetupStateForTests(state);
        ResetActivation(source, state);

        BattleAvailableSkillEntry sameDayFlash = FindEquipmentSkill(
            fixture.Session,
            source,
            state,
            MoonFlashSkillId
        );
        BattleAvailableSkillEntry sameDayMoonlight = FindEquipmentSkill(
            fixture.Session,
            source,
            state,
            MoonlightSkillId
        );
        _test.True(sameDayFlash != null, $"{prefix}，正式 ally 投影仍应包含月光致盲入口。");
        _test.True(sameDayMoonlight != null, $"{prefix}，正式 ally 投影仍应包含人工月光入口。");
        _test.False(sameDayFlash?.IsSelectable == true, $"{prefix}，月光致盲在原世界日仍应耗尽。");
        _test.False(sameDayMoonlight?.IsSelectable == true, $"{prefix}，人工月光在原世界日仍应耗尽。");

        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = NextDayWorldStep }
            )
        );
        BattleAvailableSkillEntry nextDayFlash = FindEquipmentSkill(
            fixture.Session,
            source,
            state,
            MoonFlashSkillId
        );
        BattleAvailableSkillEntry nextDayMoonlight = FindEquipmentSkill(
            fixture.Session,
            source,
            state,
            MoonlightSkillId
        );
        _test.True(nextDayFlash?.IsSelectable == true, $"{prefix}，下一世界日月光致盲应恢复。");
        _test.True(nextDayMoonlight?.IsSelectable == true, $"{prefix}，下一世界日人工月光应恢复。");
    }

    private void AssertBattleUsage(BattleState state, int flashCount, int moonlightCount, string prefix)
    {
        BattleUnitState source = state?.GetUnit(state.ally_unit_ids.FirstOrDefault());
        EquipmentState equipment = source?.GetEquipmentView();
        AssertUsageCounts(equipment, flashCount, moonlightCount, prefix);
    }

    private void AssertPartyUsage(PartyState party, int flashCount, int moonlightCount, string prefix)
    {
        PartyMemberState member = party?.GetMemberState(party.GetResolvedMainCharacterMemberId());
        AssertUsageCounts(member?.equipment_state, flashCount, moonlightCount, prefix);
    }

    private void AssertUsageCounts(
        EquipmentState equipment,
        int flashCount,
        int moonlightCount,
        string prefix
    )
    {
        int dayIndex = EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
            EquipmentAbilityUsagePeriodKind.PerWorldDay,
            BattleWorldStep
        );
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                equipment?.GetEquippedInstance("cloak"),
                MoonFlashUsageId,
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                dayIndex
            ),
            flashCount,
            $"{prefix}，月光致盲日账本应恰好记录一次。"
        );
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                equipment?.GetEquippedInstance("special_trinket"),
                MoonlightUsageId,
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                dayIndex
            ),
            moonlightCount,
            $"{prefix}，人工月光日账本应恰好记录一次。"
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
                "银月持久化回归应清理本次隔离存档目录。"
            );
            _test.False(
                DirAccess.DirExistsAbsolute(ProjectSettings.GlobalizePath(Options.SaveDirectory)),
                "银月持久化回归不应遗留本次隔离存档目录。"
            );
            Session.Dispose();
        }
    }
}
