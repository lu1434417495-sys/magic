using System;
using System.Linq;
using Godot;

public partial class run_pirate_captain_flask_daily_persistence_regression
    : LifecycleTestSceneTree
{
    private const int BattleWorldStep = 7;
    private const int NextDayWorldStep = 22;
    private static readonly StringName FlaskItemId =
        "acc_pirate_captain_trinket";
    private static readonly StringName FlaskSkillId =
        "equipment_pirate_flask";
    private static readonly StringName UsageGroupId = "pirate_flask";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestFlaskProductionEntriesAndDailyPersistence();
        }
        catch (Exception exception)
        {
            _test.Fail($"Pirate Captain flask persistence crashed: {exception}");
        }
        RequestTestExit(
            _test.Finish("Pirate Captain flask daily persistence regression")
        );
    }

    private void TestFlaskProductionEntriesAndDailyPersistence()
    {
        using IsolatedFixture fixture = CreateFixture();
        if (!fixture.IsReady)
            return;

        EquipWorldUniqueFlask(fixture);
        StartBattleAndSpendFlask(fixture);
        BattleResolutionResult resolution = BuildResolution(fixture.BattleState);
        _test.True(
            fixture.Runtime.FinalizeBattleResolution(resolution),
            "酒壶战斗应通过正式 facade 结算、装备写回和存档提交。"
        );
        AssertPartyUsage(
            fixture.Session.GetPartyState(),
            BattleWorldStep,
            1,
            "facade结算后的GameSession内存态"
        );

        string saveId = fixture.Session.GetActiveSaveId();
        fixture.Runtime.Dispose();
        fixture.Runtime = null;
        fixture.Session.UnloadActiveWorld();
        _test.Eq(
            (Error)fixture.Session.LoadSave(saveId),
            Error.Ok,
            "酒壶每日额度应能从隔离磁盘存档加载。"
        );
        AssertPartyUsage(
            fixture.Session.GetPartyState(),
            BattleWorldStep,
            1,
            "磁盘读回后的PartyState"
        );

        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        PartyState party = fixture.Runtime.GetPartyState();
        BattleUnitState holder = battleRuntime._unit_factory
            .BuildAllyUnits(party, null)
            .Single(unit =>
                unit.source_member_id == party.GetResolvedMainCharacterMemberId()
            );
        PrimeHolder(holder, new Vector2I(1, 3));
        BattleUnitState enemy = BuildEnemy("flask_reload_enemy");
        BattleState state = BuildBattleState(
            "pirate_captain_flask_reloaded",
            new[] { holder },
            enemy,
            BattleWorldStep
        );
        battleRuntime.SetupStateForTests(state);
        ResetActivation(holder, state);
        AssertAllEntriesSelectable(
            fixture.Session,
            holder,
            state,
            expected: false,
            "同日磁盘读回"
        );

        EquipmentInstanceState removed = holder.GetEquipmentView().PopEquippedInstance("special_trinket");
        _test.True(removed != null, "重穿测试应保留原酒壶实例。");
        holder.GetEquipmentView().SetEquippedEntry("special_trinket", FlaskItemId,
            new StringName[] { "special_trinket" }, removed);
        battleRuntime._unit_factory.RefreshEquipmentProjection(holder);
        ResetActivation(holder, state);
        AssertAllEntriesSelectable(fixture.Session, holder, state, false, "同日拆装原实例后");

        EquipmentInstanceState transferred = holder.GetEquipmentView()
            .PopEquippedInstance("special_trinket");
        _test.True(transferred != null, "转交测试应取出原酒壶物理实例。");
        BattleUnitState recipient = BuildAlly(
            "flask_transfer_recipient",
            new Vector2I(1, 5),
            hp: 400,
            maxHp: 400
        );
        recipient.source_member_id = holder.source_member_id;
        recipient.GetEquipmentView().SetEquippedEntry(
            "special_trinket",
            FlaskItemId,
            new StringName[] { "special_trinket" },
            transferred
        );
        state.SetUnit(recipient);
        state.ally_unit_ids.Add(recipient.unit_id);
        using (var grid = new BattleGridService())
            grid.PlaceUnit(state, recipient, recipient.GetAnchorCoord(), ignore_height: true);
        battleRuntime._unit_factory.RefreshEquipmentProjection(holder);
        battleRuntime._unit_factory.RefreshEquipmentProjection(recipient);
        ResetActivation(recipient, state);
        AssertAllEntriesSelectable(
            fixture.Session,
            recipient,
            state,
            expected: false,
            "同一酒壶实例转交后"
        );

        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary
                {
                    ["world_step"] = NextDayWorldStep,
                }
            )
        );
        ResetActivation(recipient, state);
        AssertAllEntriesSelectable(
            fixture.Session,
            recipient,
            state,
            expected: true,
            "下一世界日"
        );
        AssertPartyUsage(
            party,
            BattleWorldStep,
            1,
            "跨日查询后的原日账本"
        );
        AssertPartyUsage(
            party,
            NextDayWorldStep,
            0,
            "跨日只读查询的新日账本"
        );

        BattleAvailableSkillEntry entry = FindEquipmentSkill(fixture.Session, recipient, state, FlaskSkillId);
        BattleCommand nextDay = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(recipient, recipient, entry, FlaskSkillId);
        _test.True(battleRuntime.PreviewCommand(nextDay).allowed, "跨日后酒壶自身施用应可预览。");
        using (BattleEventBatch batch = battleRuntime.IssueCommand(nextDay))
            _test.True(batch != null, "跨日恢复后酒壶应能正式提交。");
        BattleTestFixture.DisposeBattleCommand(nextDay);
        _test.True(recipient.HasStatusEffect("pirate_flask_courage"), "跨日使用应施加正式勇气状态。");
        ResetActivation(recipient, state);
        AssertAllEntriesSelectable(fixture.Session, recipient, state, false, "下一日提交后");
    }

    private IsolatedFixture CreateFixture()
    {
        string runId = Guid.NewGuid().ToString("N");
        string directory = $"user://test_pirate_captain_flask/{runId}";
        var options = new GameSessionPersistenceOptions(
            directory,
            $"{directory}/index.dat"
        );
        var session = new GameSession(options);
        ProcessContentHost host = Root
            .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
            .ContentHost;
        ContentSnapshot snapshot = host.GetSnapshot();
        string borrowerId = $"content-snapshot:pirate-captain-flask:{runId}";
        host.RegisterSnapshotBorrower(borrowerId, session);
        bool borrowerBound = false;
        try
        {
            session.BindContent(snapshot);
            session.BindContentBorrower(host, borrowerId);
            borrowerBound = true;
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(
                createError,
                Error.Ok,
                "隔离酒壶持久化回归应创建正式新世界存档。"
            );
            if (createError != Error.Ok)
            {
                session.ClearPersistedGame();
                session.Dispose();
                return IsolatedFixture.Failed(options, _test);
            }
            return new IsolatedFixture(options, session, _test);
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

    private void EquipWorldUniqueFlask(IsolatedFixture fixture)
    {
        PartyState party = fixture.Session.GetPartyState();
        PartyMemberState member = party.GetMemberState(
            party.GetResolvedMainCharacterMemberId()
        );
        _test.True(member != null, "正式新档应包含可装备酒壶的主角。");
        if (member == null)
            return;

        WorldRuntimeData world;
        using (
            GodotProjectionLease<Godot.Collections.Dictionary> lease =
                fixture.Session.GetWorldDataLease()
        )
        {
            world = WorldRuntimeData.FromDictionary(lease.Value);
        }
        _test.True(
            world?.UniqueEquipmentPool != null,
            "正式新档应初始化世界唯一装备池。"
        );
        if (world?.UniqueEquipmentPool == null)
            return;
        _test.True(
            world.UniqueEquipmentPool.TryTakeReserveByItem(
                FlaskItemId,
                out EquipmentInstanceState flask
            ),
            "正式世界唯一reserve应提供酒壶原实例。"
        );
        if (flask == null)
            return;
        _test.True(
            member.equipment_state.SetEquippedEntry(
                "special_trinket",
                FlaskItemId,
                new StringName[] { "special_trinket" },
                flask
            ),
            "主角应能装备世界唯一酒壶实例。"
        );

        world.SetWorldStep(BattleWorldStep);
        _test.Eq(
            (Error)fixture.Session.SetWorldData(world),
            Error.Ok,
            "测试世界步应写入GameSession。"
        );
        _test.Eq(
            (Error)fixture.Session.SetPartyState(party),
            Error.Ok,
            "酒壶装备态应写入GameSession。"
        );
        _test.Eq(
            (Error)fixture.Session.CommitRuntimeState(
                "pirate_captain_flask_fixture"
            ),
            Error.Ok,
            "酒壶战前基线应先独立落盘。"
        );
        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
    }

    private void StartBattleAndSpendFlask(IsolatedFixture fixture)
    {
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        PartyState party = fixture.Runtime.GetPartyState();
        StringName memberId = party.GetResolvedMainCharacterMemberId();
        BattleUnitState holder = battleRuntime._unit_factory
            .BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == memberId);
        PrimeHolder(holder, new Vector2I(1, 3));
        BattleUnitState ally = BuildAlly(
            "flask_target",
            new Vector2I(2, 3),
            hp: 100,
            maxHp: 400
        );
        BattleUnitState enemy = BuildEnemy("flask_daily_enemy");
        BattleState state = BuildBattleState(
            "pirate_captain_flask_persistence",
            new[] { holder, ally },
            enemy,
            BattleWorldStep
        );
        state.seed = 83;
        state.world_coord = fixture.Session.GetPlayerCoord();
        state.encounter_anchor_id = "pirate_captain_flask_persistence_encounter";
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());

        fixture.Session.SetBattleSaveLock(true);
        fixture.Runtime.PrepareBattleStart(
            new EncounterAnchorData
            {
                entity_id = state.encounter_anchor_id,
                display_name = "酒壶每日额度持久化测试",
                world_coord = state.world_coord,
            }
        );
        battleRuntime.SetupStateForTests(state);
        fixture.Runtime.SetRuntimeBattleState(state);
        fixture.BattleState = state;

        BattleAvailableSkillEntry entry = FindEquipmentSkill(fixture.Session, holder, state, FlaskSkillId);
        _test.True(entry?.IsSelectable == true, "正式酒壶授予可用的烈酒壮胆入口。");
        ally.SetStatusEffect(new BattleStatusEffectState { status_id = "frightened", source_unit_id = enemy.unit_id,
            duration = 120, stacks = 1, power = 1 });
        BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, ally, entry, FlaskSkillId);
        _test.True(battleRuntime.PreviewCommand(command).allowed, "酒壶应能预览合法友方。");
        using (BattleEventBatch batch = battleRuntime.IssueCommand(command))
            _test.True(batch != null, "酒壶应通过正式 IssueCommand 提交。");
        BattleTestFixture.DisposeBattleCommand(command);
        _test.False(ally.HasStatusEffect("frightened"), "酒壶提交应解除恐惧。");
        _test.True(ally.HasStatusEffect("pirate_flask_courage"), "酒壶提交应授予勇气状态。");
        AssertBattleUsage(state, BattleWorldStep, 1, "酒壶正式提交后");
        ResetActivation(holder, state);
        AssertAllEntriesSelectable(fixture.Session, holder, state, false, "酒壶提交后");

        state.PhaseKind = BattlePhaseKind.BattleEnded;
        BattleObjectiveTestFactory.SetEliminationDecision(state, "player");
    }

    private void AssertAllEntriesSelectable(
        GameSession session,
        BattleUnitState holder,
        BattleState state,
        bool expected,
        string prefix
    )
    {
        foreach (StringName skillId in FlaskSkillIds())
        {
            BattleAvailableSkillEntry entry = FindEquipmentSkill(
                session,
                holder,
                state,
                skillId
            );
            _test.True(entry != null, $"{prefix}应保留酒壶入口 {skillId}。");
            _test.Eq(
                entry?.IsSelectable == true,
                expected,
                $"{prefix}时 {skillId} 可用性应为 {expected}。"
            );
        }
    }

    private static BattleAvailableSkillEntry FindEquipmentSkill(
        GameSession session,
        BattleUnitState holder,
        BattleState state,
        StringName skillId
    ) => new BattleSkillAvailabilityService(
        session.GetSkillDefinitionsTyped(),
        session.GetEquipmentAbilityBindingDefinitionsTyped(),
        session.GetItemDefsTyped()
    ).BuildView(new BattleSkillAvailabilityQuery
    {
        User = holder,
        IncludeKnownSkills = false,
        IncludeEquipmentSkills = true,
        Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
        WorldStep = state.GetEnvironmentSnapshot().WorldStep,
        BattleState = state,
    }).SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == skillId);

    private static BattleState BuildBattleState(
        StringName battleId,
        BattleUnitState[] allies,
        BattleUnitState enemy,
        int worldStep
    )
    {
        BattleState state = BattleTestFixture.BuildFlatState(
            battleId,
            new Vector2I(12, 10)
        );
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary
                {
                    ["world_step"] = worldStep,
                }
            )
        );
        BattleTestFixture.InstallUnits(state, allies, new[] { enemy });
        return state;
    }

    private static void PrimeHolder(BattleUnitState holder, Vector2I coord)
    {
        holder.faction_id = "player";
        holder.SetAnchorCoord(coord);
        holder.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
        holder.attribute_snapshot.SetValue(AttributeService.MP_MAX, 500);
        holder.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 500);
        holder.UnlockCombatResource(
            CombatResourceIds.ToStringName(CombatResourceIdKind.Mp)
        );
        holder.SetCombatResources(1000, 500, 500, 0, 4, 4);
        holder.SetUnarmedWeaponProjectionTyped(
            "physical_slash",
            new WeaponDice { dice_count = 1, dice_sides = 6 },
            1
        );
    }

    private static BattleUnitState BuildAlly(
        StringName id,
        Vector2I coord,
        int hp,
        int maxHp
    )
    {
        BattleUnitState ally = BattleTestFixture.BuildUnit(
            id,
            "player",
            coord,
            currentAp: 4,
            currentHp: hp
        );
        ally.attribute_snapshot.SetValue(AttributeService.HP_MAX, maxHp);
        ally.SetEquipmentView(new EquipmentState());
        return ally;
    }

    private static BattleUnitState BuildEnemy(StringName id)
    {
        BattleUnitState enemy = BattleTestFixture.BuildUnit(
            id,
            "enemy",
            new Vector2I(5, 3),
            currentHp: 2000
        );
        enemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 2000);
        enemy.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        enemy.SetEquipmentView(new EquipmentState());
        return enemy;
    }

    private static void ResetActivation(BattleUnitState holder, BattleState state)
    {
        holder.ResetPerTurnCharges();
        holder.ResetTurnStateForTurnStartTyped();
        holder.SetCombatResources(
            holder.GetCurrentHp(),
            holder.GetCurrentMp(),
            500,
            0,
            4,
            4
        );
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = holder.unit_id;
    }

    private void AssertBattleUsage(
        BattleState state,
        int worldStep,
        int expected,
        string prefix
    )
    {
        BattleUnitState holder = state?.GetUnit(state.ally_unit_ids.FirstOrDefault());
        AssertUsage(holder?.GetEquipmentView(), worldStep, expected, prefix);
    }

    private void AssertPartyUsage(
        PartyState party,
        int worldStep,
        int expected,
        string prefix
    )
    {
        PartyMemberState member = party?.GetMemberState(
            party.GetResolvedMainCharacterMemberId()
        );
        AssertUsage(member?.equipment_state, worldStep, expected, prefix);
    }

    private void AssertUsage(
        EquipmentState equipment,
        int worldStep,
        int expected,
        string prefix
    )
    {
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                equipment?.GetEquippedInstance("special_trinket"),
                UsageGroupId,
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
                    EquipmentAbilityUsagePeriodKind.PerWorldDay,
                    worldStep
                )
            ),
            expected,
            $"{prefix}，酒壶日用量账本计数应为{expected}。"
        );
    }

    private static StringName[] FlaskSkillIds() => new[] { FlaskSkillId };

    private static BattleResolutionResult BuildResolution(BattleState state)
    {
        BattleResolutionResult result =
            BattleObjectiveTestFactory.CreateEliminationResolution("player");
        result.battle_id = state.battle_id;
        result.seed = state.seed;
        result.world_coord = state.world_coord;
        result.encounter_anchor_id = state.encounter_anchor_id;
        result.terrain_profile_id = state.terrain_profile_id;
        return result;
    }

    private sealed class IsolatedFixture : IDisposable
    {
        private readonly TestHarness _test;
        private bool _disposed;

        internal IsolatedFixture(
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

        internal static IsolatedFixture Failed(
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
                "酒壶持久化回归应清理本次隔离存档目录。"
            );
            _test.False(
                DirAccess.DirExistsAbsolute(
                    ProjectSettings.GlobalizePath(Options.SaveDirectory)
                ),
                "酒壶持久化回归不应遗留隔离存档目录。"
            );
            Session.Dispose();
        }
    }
}
