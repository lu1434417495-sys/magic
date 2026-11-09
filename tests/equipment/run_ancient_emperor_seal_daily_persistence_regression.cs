using System;
using System.Linq;
using Godot;

public partial class run_ancient_emperor_seal_daily_persistence_regression
    : LifecycleTestSceneTree
{
    private const int BattleWorldStep = 7;
    private const int NextDayWorldStep = 22;
    private static readonly StringName SealItemId =
        "acc_ancient_emperor_trinket_10";
    private static readonly StringName HealSkillId =
        "equipment_ancient_emperor_edict_heal";
    private static readonly StringName GuardSkillId =
        "equipment_ancient_emperor_edict_guard";
    private static readonly StringName AssaultSkillId =
        "equipment_ancient_emperor_edict_assault";
    private static readonly StringName UsageGroupId = "imperial_seal_edict";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestSealProductionEntriesAndDailyPersistence();
        }
        catch (Exception exception)
        {
            _test.Fail($"Ancient Emperor seal persistence crashed: {exception}");
        }
        RequestTestExit(
            _test.Finish("Ancient Emperor seal daily persistence regression")
        );
    }

    private void TestSealProductionEntriesAndDailyPersistence()
    {
        using IsolatedFixture fixture = CreateFixture();
        if (!fixture.IsReady)
            return;

        EquipWorldUniqueSeal(fixture);
        StartBattleAndSpendSeal(fixture);
        BattleResolutionResult resolution = BuildResolution(fixture.BattleState);
        _test.True(
            fixture.Runtime.FinalizeBattleResolution(resolution),
            "玉玺战斗应通过正式 facade 结算、装备写回和存档提交。"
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
            "玉玺共享日额度应能从隔离磁盘存档加载。"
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
        BattleUnitState enemy = BuildEnemy("seal_reload_enemy");
        BattleState state = BuildBattleState(
            "ancient_emperor_seal_reloaded",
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

        EquipmentInstanceState transferred = holder.GetEquipmentView()
            .PopEquippedInstance("special_trinket");
        _test.True(transferred != null, "转交测试应取出原玉玺物理实例。");
        BattleUnitState recipient = BuildAlly(
            "seal_transfer_recipient",
            new Vector2I(1, 5),
            hp: 400,
            maxHp: 400
        );
        recipient.source_member_id = holder.source_member_id;
        recipient.GetEquipmentView().SetEquippedEntry(
            "special_trinket",
            SealItemId,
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
            "同一玉玺实例转交后"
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

        BattleAvailableSkillEntry guard = FindEquipmentSkill(
            fixture.Session,
            recipient,
            state,
            GuardSkillId
        );
        BattleCommand selfGuard = WeaponAbilityCommandTestSupport
            .BuildUnitSkillCommand(recipient, recipient, guard, GuardSkillId);
        using (BattleEventBatch batch = battleRuntime.IssueCommand(selfGuard))
            _test.True(batch != null, "跨日恢复后赦免应能正式施加给自身。");
        BattleTestFixture.DisposeBattleCommand(selfGuard);
        _test.True(
            recipient.EquipmentTemporalState.CommandSupportPreparations.Values
                .Any(preparation =>
                    preparation?.Kind == EquipmentCommandSupportKind.Guard
                ),
            "正式自身赦免命令应建立120 TU guard准备。"
        );
        AssertAllEntriesSelectable(
            fixture.Session,
            recipient,
            state,
            expected: false,
            "下一日赦免提交后"
        );
    }

    private IsolatedFixture CreateFixture()
    {
        string runId = Guid.NewGuid().ToString("N");
        string directory = $"user://test_ancient_emperor_seal/{runId}";
        var options = new GameSessionPersistenceOptions(
            directory,
            $"{directory}/index.dat"
        );
        var session = new GameSession(options);
        ProcessContentHost host = Root
            .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
            .ContentHost;
        ContentSnapshot snapshot = host.GetSnapshot();
        string borrowerId = $"content-snapshot:ancient-emperor-seal:{runId}";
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
                "隔离玉玺持久化回归应创建正式新世界存档。"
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

    private void EquipWorldUniqueSeal(IsolatedFixture fixture)
    {
        PartyState party = fixture.Session.GetPartyState();
        PartyMemberState member = party.GetMemberState(
            party.GetResolvedMainCharacterMemberId()
        );
        _test.True(member != null, "正式新档应包含可装备玉玺的主角。");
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
                SealItemId,
                out EquipmentInstanceState seal
            ),
            "正式世界唯一reserve应提供玉玺原实例。"
        );
        if (seal == null)
            return;
        _test.True(
            member.equipment_state.SetEquippedEntry(
                "special_trinket",
                SealItemId,
                new StringName[] { "special_trinket" },
                seal
            ),
            "主角应能装备世界唯一玉玺实例。"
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
            "玉玺装备态应写入GameSession。"
        );
        _test.Eq(
            (Error)fixture.Session.CommitRuntimeState(
                "ancient_emperor_seal_fixture"
            ),
            Error.Ok,
            "玉玺战前基线应先独立落盘。"
        );
        fixture.Runtime = new GameRuntimeFacade();
        fixture.Runtime.Setup(fixture.Session);
    }

    private void StartBattleAndSpendSeal(IsolatedFixture fixture)
    {
        BattleRuntimeModule battleRuntime = fixture.Runtime.GetBattleRuntime();
        PartyState party = fixture.Runtime.GetPartyState();
        StringName memberId = party.GetResolvedMainCharacterMemberId();
        BattleUnitState holder = battleRuntime._unit_factory
            .BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == memberId);
        PrimeHolder(holder, new Vector2I(1, 3));
        BattleUnitState ally = BuildAlly(
            "seal_heal_target",
            new Vector2I(2, 3),
            hp: 100,
            maxHp: 400
        );
        BattleUnitState enemy = BuildEnemy("seal_daily_enemy");
        BattleState state = BuildBattleState(
            "ancient_emperor_seal_persistence",
            new[] { holder, ally },
            enemy,
            BattleWorldStep
        );
        state.seed = 83;
        state.world_coord = fixture.Session.GetPlayerCoord();
        state.encounter_anchor_id = "ancient_emperor_seal_persistence_encounter";
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());

        fixture.Session.SetBattleSaveLock(true);
        fixture.Runtime.PrepareBattleStart(
            new EncounterAnchorData
            {
                entity_id = state.encounter_anchor_id,
                display_name = "玉玺共享日额度持久化测试",
                world_coord = state.world_coord,
            }
        );
        battleRuntime.SetupStateForTests(state);
        fixture.Runtime.SetRuntimeBattleState(state);
        fixture.BattleState = state;

        foreach (StringName skillId in SealSkillIds())
        {
            BattleAvailableSkillEntry entry = FindEquipmentSkill(
                fixture.Session,
                holder,
                state,
                skillId
            );
            _test.True(
                entry?.IsSelectable == true,
                $"只装备玉玺时应授予生产入口 {skillId}。"
            );
            if (entry == null)
                continue;
            PreviewAllowed(battleRuntime, holder, holder, entry, skillId, "自身");
            PreviewAllowed(battleRuntime, holder, ally, entry, skillId, "友方");
        }
        _test.Eq(
            holder.EquipmentTemporalState.CommandSupportPreparations.Count,
            0,
            "三项正式预览不得写入真实准备状态。"
        );

        ResetActivation(holder, state);
        BattleAvailableSkillEntry heal = FindEquipmentSkill(
            fixture.Session,
            holder,
            state,
            HealSkillId
        );
        BattleCommand command = WeaponAbilityCommandTestSupport
            .BuildUnitSkillCommand(holder, ally, heal, HealSkillId);
        using (BattleEventBatch batch = battleRuntime.IssueCommand(command))
            _test.True(batch != null, "赈济应通过正式 IssueCommand 提交。");
        BattleTestFixture.DisposeBattleCommand(command);
        _test.Eq(
            ally.GetCurrentHp(),
            200,
            "赈济应恢复目标最大生命400的25%，即100点。"
        );
        AssertBattleUsage(state, BattleWorldStep, 1, "赈济正式提交后");
        ResetActivation(holder, state);
        AssertAllEntriesSelectable(
            fixture.Session,
            holder,
            state,
            expected: false,
            "赈济提交后共享组"
        );

        state.PhaseKind = BattlePhaseKind.BattleEnded;
        BattleObjectiveTestFactory.SetEliminationDecision(state, "player");
    }

    private void PreviewAllowed(
        BattleRuntimeModule runtime,
        BattleUnitState source,
        BattleUnitState target,
        BattleAvailableSkillEntry entry,
        StringName skillId,
        string targetLabel
    )
    {
        BattleCommand command = WeaponAbilityCommandTestSupport
            .BuildUnitSkillCommand(source, target, entry, skillId);
        BattlePreview preview = runtime.PreviewCommand(command);
        try
        {
            _test.True(
                preview?.allowed == true,
                $"{skillId} 应允许指定存活{targetLabel}。"
            );
            BattleEquipmentCommandSupportPreview[] commandSupport = preview
                ?.EquipmentAbilityPreviewTyped.Actions
                .SelectMany(action =>
                    action.CommandSupportPreparations
                    ?? Array.Empty<BattleEquipmentCommandSupportPreview>()
                )
                .ToArray()
                ?? Array.Empty<BattleEquipmentCommandSupportPreview>();
            if (skillId == GuardSkillId || skillId == AssaultSkillId)
            {
                _test.Eq(
                    commandSupport.Length,
                    1,
                    $"{skillId} 生产预览应暴露一条typed命令准备。"
                );
                if (commandSupport.Length == 1)
                {
                    EquipmentCommandSupportKind expectedKind = skillId == GuardSkillId
                        ? EquipmentCommandSupportKind.Guard
                        : EquipmentCommandSupportKind.Pursuit;
                    _test.Eq(
                        commandSupport[0].TargetUnitId,
                        target.unit_id,
                        $"{skillId} typed准备应指向所选{targetLabel}。"
                    );
                    _test.Eq(
                        commandSupport[0].Kind,
                        expectedKind,
                        $"{skillId} typed准备类型应正确。"
                    );
                    _test.Eq(
                        commandSupport[0].PreviousExpiresAtTu,
                        0,
                        $"{skillId} 首次预览不应虚构旧准备。"
                    );
                    _test.Eq(
                        commandSupport[0].ExpiresAtTu,
                        checked((runtime.GetState().timeline?.current_tu ?? 0) + 120),
                        $"{skillId} typed准备应预览120 TU到期点。"
                    );
                }
                SkillDefinition skill = runtime.GetSkillDefinitionTyped(skillId);
                using var scorer = new BattleAiScoreService();
                scorer.Setup(runtime.GetDamageResolver());
                var aiContext = new BattleAiContext
                {
                    state = runtime.GetState(),
                    unit_state = source,
                    grid_service = runtime.GetGridService(),
                };
                aiContext.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
                BattleAiScoreInput score = scorer.BuildSkillScoreInput(
                    aiContext,
                    skill,
                    command,
                    preview,
                    skill?.CombatProfile?.EffectDefinitions
                        ?? Array.Empty<CombatEffectDefinition>()
                );
                _test.Eq(
                    score.estimated_status_count,
                    1,
                    $"{skillId} AI应把有效命令准备计作一项有益状态。"
                );
                _test.Eq(
                    score.ally_target_count,
                    1,
                    $"{skillId} AI应识别所选自身或友方为一个有效友方目标。"
                );
                _test.Eq(
                    score.estimated_damage,
                    0,
                    $"{skillId} AI不得把未来条件触发伪造为本次保证伤害。"
                );
                _test.Eq(
                    score.estimated_enemy_damage,
                    0,
                    $"{skillId} AI不得提前计入未来征伐或防护的敌方伤害。"
                );
            }
            else
            {
                _test.Eq(
                    commandSupport.Length,
                    0,
                    $"{skillId} 治疗预览不应伪造命令准备。"
                );
            }
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void AssertAllEntriesSelectable(
        GameSession session,
        BattleUnitState holder,
        BattleState state,
        bool expected,
        string prefix
    )
    {
        foreach (StringName skillId in SealSkillIds())
        {
            BattleAvailableSkillEntry entry = FindEquipmentSkill(
                session,
                holder,
                state,
                skillId
            );
            _test.True(entry != null, $"{prefix}应保留玉玺入口 {skillId}。");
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
            $"{prefix}，玉玺共享组账本计数应为{expected}。"
        );
    }

    private static StringName[] SealSkillIds() => new[]
    {
        HealSkillId,
        GuardSkillId,
        AssaultSkillId,
    };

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
                "玉玺持久化回归应清理本次隔离存档目录。"
            );
            _test.False(
                DirAccess.DirExistsAbsolute(
                    ProjectSettings.GlobalizePath(Options.SaveDirectory)
                ),
                "玉玺持久化回归不应遗留隔离存档目录。"
            );
            Session.Dispose();
        }
    }
}
