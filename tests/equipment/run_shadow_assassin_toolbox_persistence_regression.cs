using System;
using System.Linq;
using Godot;

public partial class run_shadow_assassin_toolbox_persistence_regression : LifecycleTestSceneTree
{
    private const int BattleWorldStep = 7;
    private const int NextDayWorldStep = 22;
    private static readonly StringName TrinketItemId = "acc_shadow_assassin_trinket_2";
    private static readonly StringName PoisonSkillId = "equipment_shadow_poison_needle";
    private static readonly StringName GarroteSkillId = "equipment_shadow_garrote";
    private static readonly StringName SmokeSkillId = "equipment_shadow_smoke_bomb";
    private static readonly StringName UsageGroupId = "shadow_assassin_toolbox_daily";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestToolboxUsageSurvivesFacadeFinalizeAndDiskReload();
        }
        catch (Exception exception)
        {
            _test.Fail($"Shadow Assassin toolbox persistence crashed: {exception}");
        }
        RequestTestExit(_test.Finish("Shadow Assassin toolbox persistence regression"));
    }

    private void TestToolboxUsageSurvivesFacadeFinalizeAndDiskReload()
    {
        using IsolatedFixture fixture = CreateFixture();
        if (!fixture.IsReady)
            return;

        EquipWorldUniqueTrinket(fixture);
        StartBattleAndSpendToolbox(fixture);
        BattleResolutionResult resolution = BuildResolution(fixture.BattleState);
        _test.True(
            fixture.Runtime.FinalizeBattleResolution(resolution),
            "暗影之匣战斗应通过正式GameRuntimeFacade结算、装备写回和存档提交。"
        );
        AssertPartyUsage(fixture.Session.GetPartyState(), BattleWorldStep, 1, "facade结算后的GameSession内存态");

        string saveId = fixture.Session.GetActiveSaveId();
        fixture.Runtime.Dispose();
        fixture.Runtime = null;
        fixture.Session.UnloadActiveWorld();
        _test.False(fixture.Session.HasActiveWorld(), "磁盘读回前应卸载活动世界图。");
        _test.Eq((Error)fixture.Session.LoadSave(saveId), Error.Ok,
            "暗影之匣共享日额度应能从隔离磁盘存档加载。"
        );
        AssertPartyUsage(fixture.Session.GetPartyState(), BattleWorldStep, 1, "磁盘读回后的PartyState");

        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        PartyState party = fixture.Runtime.GetPartyState();
        BattleUnitState holder = battleRuntime._unit_factory.BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == party.GetResolvedMainCharacterMemberId());
        PrimeHolder(holder);
        BattleState state = BuildBattleState("shadow_toolbox_reloaded", holder, BuildEnemy("shadow_toolbox_reload_enemy"), BattleWorldStep);
        battleRuntime.SetupStateForTests(state);
        ResetActivation(holder, state);

        foreach (StringName skillId in ToolboxSkillIds())
        {
            BattleAvailableSkillEntry sameDay = FindEquipmentSkill(fixture.Session, holder, state, skillId);
            _test.True(sameDay != null && !sameDay.IsSelectable,
                $"同日磁盘读回后共享工具入口 {skillId} 应保持耗尽。"
            );
        }

        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = NextDayWorldStep }
            )
        );
        ResetActivation(holder, state);
        foreach (StringName skillId in ToolboxSkillIds())
        {
            _test.True(FindEquipmentSkill(fixture.Session, holder, state, skillId)?.IsSelectable == true,
                $"下一世界日共享工具入口 {skillId} 应恢复可用。"
            );
        }
        AssertPartyUsage(party, BattleWorldStep, 1, "跨日查询后原日账本");
        AssertPartyUsage(party, NextDayWorldStep, 0, "跨日查询未提交时的新日账本");
    }

    private IsolatedFixture CreateFixture()
    {
        string runId = Guid.NewGuid().ToString("N");
        string directory = $"user://test_shadow_assassin_toolbox/{runId}";
        var options = new GameSessionPersistenceOptions(directory, $"{directory}/index.dat");
        var session = new GameSession(options);
        ProcessContentHost host = Root
            .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
            .ContentHost;
        ContentSnapshot snapshot = host.GetSnapshot();
        string borrowerId = $"content-snapshot:shadow-toolbox:{runId}";
        host.RegisterSnapshotBorrower(borrowerId, session);
        bool borrowerBound = false;
        try
        {
            session.BindContent(snapshot);
            session.BindContentBorrower(host, borrowerId);
            borrowerBound = true;
            session.SetRandomStartingSkillSelectorForTests(_ => "archer_aimed_shot");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "隔离暗影之匣持久化回归应创建正式新世界存档。");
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

    private void EquipWorldUniqueTrinket(IsolatedFixture fixture)
    {
        PartyState party = fixture.Session.GetPartyState();
        PartyMemberState member = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
        _test.True(member != null, "正式新档应包含可装备暗影之匣的主角。");
        if (member == null)
            return;

        WorldRuntimeData world;
        using (GodotProjectionLease<Godot.Collections.Dictionary> lease = fixture.Session.GetWorldDataLease())
            world = WorldRuntimeData.FromDictionary(lease.Value);
        _test.True(world?.UniqueEquipmentPool != null, "正式新档应初始化世界唯一装备池。");
        if (world?.UniqueEquipmentPool == null)
            return;
        _test.True(
            world.UniqueEquipmentPool.TryTakeReserveByItem(TrinketItemId, out EquipmentInstanceState trinket),
            "正式世界唯一reserve应提供暗影之匣原实例。"
        );
        if (trinket == null)
            return;
        _test.True(
            member.equipment_state.SetEquippedEntry(
                "special_trinket",
                TrinketItemId,
                new StringName[] { "special_trinket" },
                trinket
            ),
            "主角应能装备世界唯一暗影之匣实例。"
        );

        world.SetWorldStep(BattleWorldStep);
        _test.Eq((Error)fixture.Session.SetWorldData(world), Error.Ok, "测试世界步应写入GameSession。");
        _test.Eq((Error)fixture.Session.SetPartyState(party), Error.Ok, "暗影之匣装备态应写入GameSession。");
        _test.Eq((Error)fixture.Session.CommitRuntimeState("shadow_toolbox_fixture"), Error.Ok,
            "暗影之匣战前基线应先独立落盘。"
        );

        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
    }

    private void StartBattleAndSpendToolbox(IsolatedFixture fixture)
    {
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        PartyState party = fixture.Runtime.GetPartyState();
        StringName memberId = party.GetResolvedMainCharacterMemberId();
        BattleUnitState holder = battleRuntime._unit_factory.BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == memberId);
        PrimeHolder(holder);
        BattleUnitState enemy = BuildEnemy("shadow_toolbox_enemy");
        BattleState state = BuildBattleState("shadow_toolbox_persistence", holder, enemy, BattleWorldStep);
        state.seed = 77;
        state.world_coord = fixture.Session.GetPlayerCoord();
        state.encounter_anchor_id = "shadow_toolbox_persistence_encounter";
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());

        fixture.Session.SetBattleSaveLock(true);
        fixture.Runtime.PrepareBattleStart(
            new EncounterAnchorData
            {
                entity_id = state.encounter_anchor_id,
                display_name = "暗影之匣日额度持久化测试",
                world_coord = state.world_coord,
            }
        );
        battleRuntime.SetupStateForTests(state);
        fixture.Runtime.SetRuntimeBattleState(state);
        fixture.BattleState = state;
        BattleTestFixture.ConfigureHitResolverForTests(battleRuntime, new FixedHitResolver(20));

        ResetActivation(holder, state);
        BattleAvailableSkillEntry poison = FindEquipmentSkill(fixture.Session, holder, state, PoisonSkillId);
        _test.True(poison?.IsSelectable == true, "正式facade战斗中暗影之匣毒针应可用。");
        if (poison == null)
            return;
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, enemy, poison, PoisonSkillId);
        BattlePreview preview = battleRuntime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true, "正式facade战斗中毒针应通过预览。");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        using (BattleEventBatch batch = battleRuntime.IssueCommand(command))
        {
            _test.True(batch != null, "正式facade战斗中毒针应提交事件批次。");
        }
        BattleTestFixture.DisposeBattleCommand(command);

        ResetActivation(holder, state);
        AssertBattleUsage(state, BattleWorldStep, 1, "毒针正式提交后");
        foreach (StringName skillId in ToolboxSkillIds())
            _test.False(FindEquipmentSkill(fixture.Session, holder, state, skillId)?.IsSelectable == true,
                $"毒针提交后共享工具入口 {skillId} 同日应耗尽。"
            );

        state.PhaseKind = BattlePhaseKind.BattleEnded;
        BattleObjectiveTestFactory.SetEliminationDecision(state, "player");
    }

    private static BattleState BuildBattleState(
        StringName battleId,
        BattleUnitState holder,
        BattleUnitState enemy,
        int worldStep
    )
    {
        BattleState state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(12, 10));
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = worldStep }
            )
        );
        BattleTestFixture.InstallUnits(state, new[] { holder }, new[] { enemy });
        return state;
    }

    private static void PrimeHolder(BattleUnitState holder)
    {
        holder.faction_id = "player";
        holder.SetAnchorCoord(new Vector2I(1, 3));
        holder.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
        holder.attribute_snapshot.SetValue(AttributeService.MP_MAX, 500);
        holder.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 500);
        holder.attribute_snapshot.SetValue("agility_modifier", 4);
        holder.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        holder.SetCombatResources(1000, 500, 500, 0, 3, 4);
        holder.SetUnarmedWeaponProjectionTyped("physical_slash", new WeaponDice { dice_count = 1, dice_sides = 6 }, 1);
    }

    private static BattleUnitState BuildEnemy(StringName id)
    {
        BattleUnitState enemy = BattleTestFixture.BuildUnit(id, "enemy", new Vector2I(4, 3), currentHp: 2000);
        enemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 2000);
        enemy.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        enemy.attribute_snapshot.SetValue("constitution", 10);
        enemy.SetEquipmentView(new EquipmentState());
        return enemy;
    }

    private static void ResetActivation(BattleUnitState holder, BattleState state)
    {
        holder.ResetPerTurnCharges();
        holder.ResetTurnStateForTurnStartTyped();
        holder.SetCombatResources(holder.GetCurrentHp(), holder.GetCurrentMp(), 500, 0, 3, 4);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = holder.unit_id;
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

    private void AssertBattleUsage(BattleState state, int worldStep, int expected, string prefix)
    {
        BattleUnitState holder = state?.GetUnit(state.ally_unit_ids.FirstOrDefault());
        AssertUsage(holder?.GetEquipmentView(), worldStep, expected, prefix);
    }

    private void AssertPartyUsage(PartyState party, int worldStep, int expected, string prefix)
    {
        PartyMemberState member = party?.GetMemberState(party.GetResolvedMainCharacterMemberId());
        AssertUsage(member?.equipment_state, worldStep, expected, prefix);
    }

    private void AssertUsage(EquipmentState equipment, int worldStep, int expected, string prefix)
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
            $"{prefix}，暗影之匣共享组账本计数应为{expected}。"
        );
    }

    private static StringName[] ToolboxSkillIds() => new[]
    {
        PoisonSkillId,
        GarroteSkillId,
        SmokeSkillId,
    };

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
            _test.Eq((Error)Session.ClearPersistedGame(), Error.Ok,
                "暗影之匣持久化回归应清理本次隔离存档目录。"
            );
            _test.False(
                DirAccess.DirExistsAbsolute(ProjectSettings.GlobalizePath(Options.SaveDirectory)),
                "暗影之匣持久化回归不应遗留隔离存档目录。"
            );
            Session.Dispose();
        }
    }
}
