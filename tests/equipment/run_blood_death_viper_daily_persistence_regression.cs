using System;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

public partial class run_blood_death_viper_daily_persistence_regression : LifecycleTestSceneTree
{
    private const int BattleWorldStep = 7;
    private const int NextDayWorldStep = 22;

    private static readonly StringName BloodItemId = "acc_blood_knight_cloak";
    private static readonly StringName BloodSkillId = "equipment_blood_knight_blood_mist";
    private static readonly StringName BloodUsageId = "grant.blood_knight.cloak.blood_mist";
    private static readonly StringName DeathItemId = "acc_death_reaper_ring_1_7";
    private static readonly StringName DeathSkillId = "equipment_death_reaper_ring_drain";
    private static readonly StringName DeathUsageId = "grant.death_reaper.ring_1.life_drain";
    private static readonly StringName ViperItemId = "armor_vipers_kiss_hands";
    private static readonly StringName ViperSkillId = "equipment_viper_toxin_lethal";
    private static readonly StringName ViperUsageId = "viper_toxin_kit";
    private static readonly StringName[] ViperSharedSkillIds =
    {
        "equipment_viper_toxin_paralysis",
        "equipment_viper_toxin_sleep",
        "equipment_viper_toxin_lethal",
        "equipment_viper_antidote",
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDailyUsageSurvivesFacadeWritebackDiskReloadAndDayAdvance();
        }
        catch (Exception exception)
        {
            _test.Fail($"Blood/Death/Viper daily persistence crashed: {exception}");
        }
        RequestTestExit(_test.Finish("Blood/Death/Viper daily persistence regression"));
    }

    private void TestDailyUsageSurvivesFacadeWritebackDiskReloadAndDayAdvance()
    {
        using IsolatedFixture fixture = CreateFixture();
        if (!fixture.IsReady)
            return;

        EquipDailyItems(fixture);
        StartBattleAndSpendDailyUses(fixture);
        BattleResolutionResult resolution = BuildResolution(fixture.BattleState);
        _test.True(
            fixture.Runtime.FinalizeBattleResolution(resolution),
            "三套每日技能应通过正式facade结算、装备写回和存档提交。"
        );
        AssertPartyUsage(fixture.Session.GetPartyState(), BattleWorldStep, "facade结算后的内存态");

        string saveId = fixture.Session.GetActiveSaveId();
        fixture.Runtime.Dispose();
        fixture.Runtime = null;
        fixture.Session.UnloadActiveWorld();
        _test.Eq((Error)fixture.Session.LoadSave(saveId), Error.Ok,
            "三套每日账本应能从隔离磁盘存档加载。" );
        AssertPartyUsage(fixture.Session.GetPartyState(), BattleWorldStep, "磁盘读回后的PartyState");

        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        PartyState party = fixture.Runtime.GetPartyState();
        BattleUnitState holder = battleRuntime._unit_factory.BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == party.GetResolvedMainCharacterMemberId());
        PrimeHolder(holder);
        BattleState state = BuildBattleState(
            "blood_death_viper_daily_reloaded",
            holder,
            BuildEnemy("blood_death_viper_reload_enemy"),
            BattleWorldStep
        );
        battleRuntime.SetupStateForTests(state);
        ResetActivation(holder, state);
        AssertSameDayExhausted(fixture.Session, holder, state);

        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = NextDayWorldStep }
            )
        );
        ResetActivation(holder, state);
        AssertNextDayAvailable(fixture.Session, holder, state);
        AssertPartyUsage(party, BattleWorldStep, "跨日查询后的原日账本");
        AssertNewDayUncommitted(party);
    }

    private IsolatedFixture CreateFixture()
    {
        string runId = Guid.NewGuid().ToString("N");
        string directory = $"user://test_blood_death_viper_daily/{runId}";
        var options = new GameSessionPersistenceOptions(directory, $"{directory}/index.dat");
        var session = new GameSession(options);
        ProcessContentHost host = Root
            .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
            .ContentHost;
        ContentSnapshot snapshot = host.GetSnapshot();
        string borrowerId = $"content-snapshot:blood-death-viper-daily:{runId}";
        host.RegisterSnapshotBorrower(borrowerId, session);
        bool borrowerBound = false;
        try
        {
            session.BindContent(snapshot);
            session.BindContentBorrower(host, borrowerId);
            borrowerBound = true;
            session.SetRandomStartingSkillSelectorForTests(_ => "archer_aimed_shot");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "隔离每日持久化回归应创建正式新世界存档。");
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

    private void EquipDailyItems(IsolatedFixture fixture)
    {
        PartyState party = fixture.Session.GetPartyState();
        PartyMemberState member = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
        _test.True(member != null, "正式新档应包含可装备每日技能物品的主角。");
        if (member == null)
            return;

        Equip(member.equipment_state, "cloak", BloodItemId, "daily_blood_cloak");
        Equip(member.equipment_state, "ring_1", DeathItemId, "daily_death_ring");
        Equip(member.equipment_state, "hands", ViperItemId, "daily_viper_hands");

        WorldRuntimeData world;
        using (GodotProjectionLease<Godot.Collections.Dictionary> lease = fixture.Session.GetWorldDataLease())
            world = WorldRuntimeData.FromDictionary(lease.Value);
        world.SetWorldStep(BattleWorldStep);
        _test.Eq((Error)fixture.Session.SetWorldData(world), Error.Ok, "测试世界步应写入GameSession。");
        _test.Eq((Error)fixture.Session.SetPartyState(party), Error.Ok, "三套装备态应写入GameSession。");
        _test.Eq((Error)fixture.Session.CommitRuntimeState("blood_death_viper_daily_fixture"), Error.Ok,
            "三套每日账本战前基线应独立落盘。" );

        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
    }

    private void StartBattleAndSpendDailyUses(IsolatedFixture fixture)
    {
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        PartyState party = fixture.Runtime.GetPartyState();
        StringName memberId = party.GetResolvedMainCharacterMemberId();
        BattleUnitState holder = battleRuntime._unit_factory.BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == memberId);
        PrimeHolder(holder);
        BattleUnitState enemy = BuildEnemy("blood_death_viper_daily_enemy");
        BattleState state = BuildBattleState(
            "blood_death_viper_daily",
            holder,
            enemy,
            BattleWorldStep
        );
        state.seed = 91;
        state.world_coord = fixture.Session.GetPlayerCoord();
        state.encounter_anchor_id = "blood_death_viper_daily_encounter";
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());

        fixture.Session.SetBattleSaveLock(true);
        fixture.Runtime.PrepareBattleStart(new EncounterAnchorData
        {
            entity_id = state.encounter_anchor_id,
            display_name = "三套每日次数持久化测试",
            world_coord = state.world_coord,
        });
        battleRuntime.SetupStateForTests(state);
        fixture.Runtime.SetRuntimeBattleState(state);
        fixture.BattleState = state;
        BattleTestFixture.ConfigureHitResolverForTests(battleRuntime, new FixedHitResolver(20));
        BattleTestFixture.ConfigureDamageResolverForTests(
            battleRuntime,
            new FixedRollDamageResolver(new GArray
            {
                6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6,
            })
        );

        SpendSkill(
            fixture.Session,
            battleRuntime,
            holder,
            holder,
            state,
            BloodSkillId,
            1,
            groundTarget: true
        );
        SpendSkill(fixture.Session, battleRuntime, holder, enemy, state, DeathSkillId, 3);
        SpendSkill(fixture.Session, battleRuntime, holder, enemy, state, ViperSkillId, 3);

        AssertBattleUsage(state, BattleWorldStep, "正式命令提交后");
        AssertSameDayExhausted(fixture.Session, holder, state);
        state.PhaseKind = BattlePhaseKind.BattleEnded;
        BattleObjectiveTestFactory.SetEliminationDecision(state, "player");
    }

    private void SpendSkill(
        GameSession session,
        BattleRuntimeModule runtime,
        BattleUnitState holder,
        BattleUnitState target,
        BattleState state,
        StringName skillId,
        int count,
        bool groundTarget = false
    )
    {
        for (int use = 0; use < count; use++)
        {
            ResetActivation(holder, state);
            BattleAvailableSkillEntry entry = FindEquipmentSkill(session, holder, state, skillId);
            _test.True(entry?.IsSelectable == true, $"{skillId} 第{use + 1}次正式提交前应可用。");
            if (entry == null)
                return;
            BattleCommand command = groundTarget
                ? new BattleCommand
                {
                    CommandKind = BattleCommandKind.Skill,
                    unit_id = holder.unit_id,
                    skill_entry_id = entry.EntryRef.SkillEntryId,
                    skill_id = skillId,
                    target_coord = holder.GetAnchorCoord(),
                }
                : WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
                    holder,
                    target,
                    entry,
                    skillId
                );
            BattlePreview preview = runtime.PreviewCommand(command);
            try
            {
                _test.True(preview?.allowed == true, $"{skillId} 第{use + 1}次应通过正式预览。");
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(preview);
            }
            using (BattleEventBatch batch = runtime.IssueCommand(command))
                _test.True(batch != null, $"{skillId} 第{use + 1}次应提交正式事件批次。");
            BattleTestFixture.DisposeBattleCommand(command);
        }
        ResetActivation(holder, state);
    }

    private void AssertSameDayExhausted(
        GameSession session,
        BattleUnitState holder,
        BattleState state
    )
    {
        _test.False(FindEquipmentSkill(session, holder, state, BloodSkillId)?.IsSelectable == true,
            "血雾同日读回后应保持耗尽。" );
        _test.False(FindEquipmentSkill(session, holder, state, DeathSkillId)?.IsSelectable == true,
            "生命收割同日读回后应保持三次耗尽。" );
        foreach (StringName skillId in ViperSharedSkillIds)
            _test.False(FindEquipmentSkill(session, holder, state, skillId)?.IsSelectable == true,
                $"毒素工具共享组三次耗尽后 {skillId} 同日均应不可用。" );
    }

    private void AssertNextDayAvailable(
        GameSession session,
        BattleUnitState holder,
        BattleState state
    )
    {
        _test.True(FindEquipmentSkill(session, holder, state, BloodSkillId)?.IsSelectable == true,
            "血雾下一世界日应恢复可用。" );
        _test.True(FindEquipmentSkill(session, holder, state, DeathSkillId)?.IsSelectable == true,
            "生命收割下一世界日应恢复可用。" );
        foreach (StringName skillId in ViperSharedSkillIds)
            _test.True(FindEquipmentSkill(session, holder, state, skillId)?.IsSelectable == true,
                $"毒素工具共享组 {skillId} 下一世界日应恢复可用。" );
    }

    private void AssertBattleUsage(BattleState state, int worldStep, string prefix)
    {
        BattleUnitState holder = state?.GetUnit(state.ally_unit_ids.FirstOrDefault());
        AssertUsage(holder?.GetEquipmentView(), worldStep, prefix);
    }

    private void AssertPartyUsage(PartyState party, int worldStep, string prefix)
    {
        PartyMemberState member = party?.GetMemberState(party.GetResolvedMainCharacterMemberId());
        AssertUsage(member?.equipment_state, worldStep, prefix);
    }

    private void AssertUsage(EquipmentState equipment, int worldStep, string prefix)
    {
        int day = WorldTimeSystem.StepToDay(worldStep);
        _test.Eq(Used(equipment, "cloak", BloodUsageId, day), 1,
            $"{prefix}血雾原日账本应为1。" );
        _test.Eq(Used(equipment, "ring_1", DeathUsageId, day), 3,
            $"{prefix}生命收割原日账本应为3。" );
        _test.Eq(Used(equipment, "hands", ViperUsageId, day), 3,
            $"{prefix}毒素工具共享组原日账本应为3。" );
    }

    private void AssertNewDayUncommitted(PartyState party)
    {
        EquipmentState equipment = party
            ?.GetMemberState(party.GetResolvedMainCharacterMemberId())
            ?.equipment_state;
        int nextDay = WorldTimeSystem.StepToDay(NextDayWorldStep);
        _test.Eq(Used(equipment, "cloak", BloodUsageId, nextDay), 0,
            "跨日只读查询不得新增血雾账本。" );
        _test.Eq(Used(equipment, "ring_1", DeathUsageId, nextDay), 0,
            "跨日只读查询不得新增生命收割账本。" );
        _test.Eq(Used(equipment, "hands", ViperUsageId, nextDay), 0,
            "跨日只读查询不得新增毒素工具账本。" );
    }

    private static int Used(
        EquipmentState equipment,
        StringName slotId,
        StringName usageId,
        int day
    ) => EquipmentAbilityUsageRuntime.GetUsedCount(
        equipment?.GetEquippedInstance(slotId),
        usageId,
        EquipmentAbilityUsagePeriodKind.PerWorldDay,
        day
    );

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
        holder.attribute_snapshot.SetValue("agility_modifier", 20);
        holder.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        holder.SetCombatResources(500, 500, 500, 0, 20, 4);
        holder.SetUnarmedWeaponProjectionTyped(
            "physical_slash",
            new WeaponDice { dice_count = 1, dice_sides = 6 },
            1
        );
    }

    private static BattleUnitState BuildEnemy(StringName id)
    {
        BattleUnitState enemy = BattleTestFixture.BuildUnit(
            id,
            "enemy",
            new Vector2I(2, 3),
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
        holder.SetCombatResources(holder.GetCurrentHp(), holder.GetCurrentMp(), 500, 0, 20, 4);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = holder.unit_id;
    }

    private static void Equip(
        EquipmentState equipment,
        StringName slotId,
        StringName itemId,
        StringName instanceId
    ) => equipment.SetEquippedEntry(
        slotId,
        itemId,
        new StringName[] { slotId },
        EquipmentInstanceState.CreateInstance(itemId, instanceId)
    );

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
                "三套每日持久化回归应清理本次隔离存档目录。" );
            _test.False(
                DirAccess.DirExistsAbsolute(ProjectSettings.GlobalizePath(Options.SaveDirectory)),
                "三套每日持久化回归不应遗留隔离存档目录。"
            );
            Session.Dispose();
        }
    }
}
