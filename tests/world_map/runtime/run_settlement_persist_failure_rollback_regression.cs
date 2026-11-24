using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_settlement_persist_failure_rollback_regression : LifecycleTestSceneTree
{
    private const string TestConfigPath = "test";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(RunAsync);
    }

    private async void RunAsync()
    {
        try
        {
            await TestStagecoachTravelRollbackOnPersistFailure();
            await TestStagecoachTravelRollbackPreservesPendingSaveMetadataOnPersistFailure();
            await TestShopBuyRollbackOnPersistFailure();
            await TestShopSellRollbackOnPersistFailure();
            await TestSettlementServiceRollbackOnPersistFailure();
            await TestCrossDayRestCommitsOnceAndRollsBackAsOneTransaction();
            await TestRewardConfirmationRollsBackAndRetriesAfterPersistFailure();
            await TestQuestClaimRollsBackAllRewardsAndRetriesOnce();
            await TestQuestSubmissionRollsBackItemsAndProgress();
            await TestQuestAccessRejectsWrongWorldAndRemoteClaim();
            await TestWorldOnlyServiceRollsBackQuestSideEffectsOnPersistFailure();
            await TestWarehouseSettlementServiceRollbackOnPersistFailure();
            await TestShopBuyCommitPreservesStateAcrossReopenAndLoad();
            await TestRuntimeDisposeStagesCanonicalWorldWithoutPriorSessionDirty();
            await TestPartyOnlyRollbackScopeSkipsWorldSnapshot();
        }
        catch (System.Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Settlement persist failure rollback regression"));
        }
    }

    private async Task TestStagecoachTravelRollbackOnPersistFailure()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "stagecoach",
            BuildPartyState(12, 200),
            new[]
            {
                BuildSettlementRecord("spring_village_01", "春泉村", Vector2I.Zero, BuildShopAndStagecoachServices()),
                BuildSettlementRecord("graystone_town_01", "灰石镇", new Vector2I(7, 7), new GArray()),
            }
        );
        try
        {
            GameRuntimeSettlementCommandHandler handler = fixture.Handler;
            GameRuntimeFacade runtime = fixture.Runtime;
            Vector2I settlementEntrySourceCoord = new(1, 0);
            Vector2I settlementEntryTargetCoord = Vector2I.Zero;

            runtime.SetPlayerCoord(settlementEntrySourceCoord);
            runtime.SetSelectedCoord(settlementEntryTargetCoord);
            runtime.SetSettlementEntryContext(
                settlementEntrySourceCoord,
                settlementEntryTargetCoord
            );

            RuntimeCommandResult openResult =
                handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:stagecoach",
                    new GDictionary()
                );
            _test.True(openResult.Ok, "驿站回滚测试前置：应能打开驿站路线。");
            fixture.GameSession.fail_payload_write = true;

            int goldBefore = runtime.GetPartyState().GetGold();
            Vector2I playerCoordBefore = runtime.GetPlayerCoord();
            _test.False(
                runtime._fog_system.IsExplored(new Vector2I(7, 7), "player"),
                "驿站回滚测试前置：远端目的地不应已探索。"
            );

            RuntimeCommandResult result =
                handler.CommandStagecoachTravelTyped("graystone_town_01");

            _test.False(result.Ok, "驿站持久化失败时命令应返回失败。");
            _test.Eq(runtime.GetPartyState().gold, goldBefore, "驿站失败后金币应回滚。");
            _test.Eq(runtime.GetPlayerCoord(), playerCoordBefore, "驿站失败后玩家坐标应回滚。");
            _test.False(
                runtime._fog_system.IsExplored(new Vector2I(7, 7), "player"),
                "驿站失败后应从 rollback persistent fog 重建，不能保留目的地视野。"
            );
            _test.True(
                runtime._settlement_entry_active,
                "驿站持久化失败后应恢复 settlement entry 激活状态。"
            );
            _test.Eq(
                runtime._settlement_entry_source_coord,
                settlementEntrySourceCoord,
                "驿站持久化失败后应恢复 settlement entry source coord。"
            );
            _test.Eq(
                runtime._settlement_entry_target_coord,
                settlementEntryTargetCoord,
                "驿站持久化失败后应恢复 settlement entry target coord。"
            );
            _test.False(
                runtime.IsPlayerVisibleOnWorldMap(),
                "驿站持久化失败后在 service modal 返回时世界地图不应显示玩家。"
            );
            _test.Eq(
                runtime.GetActiveModalKind(),
                RuntimeModalKind.Stagecoach,
                "驿站持久化失败后应回到 stagecoach modal。"
            );
            _test.Eq(
                result.Message,
                "存档提交失败，操作已回滚。",
                "驿站持久化失败时应返回统一回滚错误。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestStagecoachTravelRollbackPreservesPendingSaveMetadataOnPersistFailure()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "stagecoach_pending_save_metadata",
            BuildPartyState(12, 200),
            new[]
            {
                BuildSettlementRecord("spring_village_01", "春泉村", Vector2I.Zero, BuildShopAndStagecoachServices()),
                BuildSettlementRecord("graystone_town_01", "灰石镇", new Vector2I(2, 1), new GArray()),
            }
        );
        try
        {
            GameRuntimeSettlementCommandHandler handler = fixture.Handler;
            GameRuntimeFacade runtime = fixture.Runtime;

            RuntimeCommandResult openResult =
                handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:stagecoach",
                    new GDictionary()
                );
            _test.True(openResult.Ok, "pending save 回滚测试前置：应能打开驿站路线。");

            using GodotProjectionLease<GDictionary> worldDataLease = runtime.GetWorldDataLease();
            int dirtyWorldError = fixture.GameSession.SetWorldData(worldDataLease.Value);
            _test.Eq(
                dirtyWorldError,
                (int)Error.Ok,
                "pending save 回滚测试前置：标记 world dirty 应成功。"
            );
            fixture.GameSession.SetBattleSaveLock(true);
            int preexistingCommitError = fixture.GameSession.CommitRuntimeState(
                new StringName("preexisting_pending_save")
            );
            _test.Eq(
                preexistingCommitError,
                (int)Error.Busy,
                "pending save 回滚测试前置：battle save lock 应留下既有保存错误元数据。"
            );
            fixture.GameSession.SetBattleSaveLock(false);
            using GodotProjectionLease<GDictionary> runtimeStateBeforeLease =
                fixture.GameSession.CaptureRuntimeStateLease();
            GDictionary runtimeStateBefore = runtimeStateBeforeLease.Value;
            _test.True(
                fixture.GameSession.HasPendingSave(),
                "pending save 回滚测试前置：命令开始前应存在既有 dirty session 状态。"
            );

            fixture.GameSession.fail_payload_write = true;

            RuntimeCommandResult result =
                handler.CommandStagecoachTravelTyped("graystone_town_01");

            _test.False(result.Ok, "已有 pending save 时驿站持久化失败也应返回失败。");
            using GodotProjectionLease<GDictionary> runtimeStateAfterLease =
                fixture.GameSession.CaptureRuntimeStateLease();
            AssertRuntimeSaveMetadataEqual(
                runtimeStateAfterLease.Value,
                runtimeStateBefore,
                "已有 pending save 的驿站回滚后，session save metadata 应恢复到命令前状态。"
            );
            _test.Eq(
                result.Message,
                "存档提交失败，操作已回滚。",
                "已有 pending save 时也应返回统一回滚错误。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            fixture.GameSession.SetBattleSaveLock(false);
            await DisposeFixture(fixture);
        }
    }

    private async Task TestShopBuyRollbackOnPersistFailure()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "shop_buy",
            BuildPartyState(12, 200),
            new[]
            {
                BuildSettlementRecord(
                    "spring_village_01",
                    "春泉村",
                    Vector2I.Zero,
                    BuildShopAndStagecoachServices(),
                    BuildSettlementState(
                        new GArray
                        {
                            new GDictionary
                            {
                                ["item_id"] = "healing_herb",
                                ["quantity"] = 2,
                                ["unit_price"] = 12,
                                ["sold_out"] = false,
                            },
                        }
                    )
                ),
            }
        );
        try
        {
            GameRuntimeSettlementCommandHandler handler = fixture.Handler;
            GameRuntimeFacade runtime = fixture.Runtime;

            RuntimeCommandResult openResult =
                handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:basic_supply",
                    new GDictionary()
                );
            _test.True(openResult.Ok, "商店购买回滚测试前置：应能打开商店。");
            fixture.GameSession.fail_payload_write = true;

            int goldBefore = runtime.GetPartyState().GetGold();
            int herbCountBefore = fixture.WarehouseService.CountItem("healing_herb");
            WorldMapSettlementStateData settlementStateBefore =
                runtime.GetSettlementStateData("spring_village_01");
            int stockBefore = FindStockQuantity(
                settlementStateBefore,
                "village_basic_supply",
                "healing_herb"
            );

            RuntimeCommandResult result =
                handler.CommandShopBuyTyped("healing_herb", 1);

            _test.False(result.Ok, "购买持久化失败时命令应返回失败。");
            _test.Eq(runtime.GetPartyState().GetGold(), goldBefore, "购买失败后金币应回滚。");
            _test.Eq(
                fixture.WarehouseService.CountItem("healing_herb"),
                herbCountBefore,
                "购买失败后仓库物品不应增加。"
            );
            WorldMapSettlementStateData settlementStateAfter =
                runtime.GetSettlementStateData("spring_village_01");
            _test.Eq(
                FindStockQuantity(
                    settlementStateAfter,
                    "village_basic_supply",
                    "healing_herb"
                ),
                stockBefore,
                "购买持久化失败后 canonical shop stock 应回滚。"
            );
            SettlementShopStateData settlementShopAfter = settlementStateAfter?.GetShopState(
                "village_basic_supply"
            );
            _test.True(
                settlementShopAfter != null
                    && settlementShopAfter.Seed == 1L
                    && settlementShopAfter.LastRefreshStep == 0,
                "购买持久化失败后应保留具体商店的 seed 与刷新步。"
            );
            _test.Eq(
                settlementStateAfter.Cooldowns["rest_basic"],
                4,
                "购买持久化失败后无关 cooldown 应保留。"
            );
            WorldMapSettlementStateData sessionStateAfter = ReadSessionSettlementState(
                fixture.GameSession,
                "spring_village_01"
            );
            _test.Eq(
                FindStockQuantity(
                    sessionStateAfter,
                    "village_basic_supply",
                    "healing_herb"
                ),
                stockBefore,
                "购买持久化失败后 GameSession world owner 也必须回滚。"
            );
            SettlementShopStateData sessionShopAfter = sessionStateAfter?.GetShopState(
                "village_basic_supply"
            );
            _test.True(
                sessionShopAfter != null
                    && sessionShopAfter.Seed == 1L
                    && sessionShopAfter.LastRefreshStep == 0,
                "购买持久化失败后 GameSession 不得丢失具体商店的 seed 与刷新步。"
            );
            _test.Eq(
                FindWindowBuyQuantity(
                    runtime.GetShopWindowDataSnapshotPlain(),
                    "healing_herb"
                ),
                stockBefore,
                "购买持久化失败后商店窗口上下文必须恢复购买前库存。"
            );
            _test.Eq(
                result.Message,
                "存档提交失败，操作已回滚。",
                "购买持久化失败时应返回统一回滚错误。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestShopSellRollbackOnPersistFailure()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "shop_sell",
            BuildPartyState(12, 100),
            new[]
            {
                BuildSettlementRecord("spring_village_01", "春泉村", Vector2I.Zero, BuildShopAndStagecoachServices()),
            }
        );
        try
        {
            GameRuntimeSettlementCommandHandler handler = fixture.Handler;
            GameRuntimeFacade runtime = fixture.Runtime;
            fixture.WarehouseService.AddItemTyped("travel_ration", 2);

            RuntimeCommandResult openResult =
                handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:basic_supply",
                    new GDictionary()
                );
            _test.True(openResult.Ok, "商店出售回滚测试前置：应能打开商店。");
            fixture.GameSession.fail_payload_write = true;

            int goldBefore = runtime.GetPartyState().GetGold();
            int rationCountBefore = fixture.WarehouseService.CountItem("travel_ration");

            RuntimeCommandResult result =
                handler.CommandShopSellTyped("travel_ration", 1);

            _test.False(result.Ok, "出售持久化失败时命令应返回失败。");
            _test.Eq(runtime.GetPartyState().GetGold(), goldBefore, "出售失败后金币应回滚。");
            _test.Eq(
                fixture.WarehouseService.CountItem("travel_ration"),
                rationCountBefore,
                "出售失败后仓库物品不应减少。"
            );
            _test.Eq(
                result.Message,
                "存档提交失败，操作已回滚。",
                "出售持久化失败时应返回统一回滚错误。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestSettlementServiceRollbackOnPersistFailure()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "service_action",
            BuildPartyState(12, 200),
            new[]
            {
                BuildSettlementRecord("spring_village_01", "春泉村", Vector2I.Zero, BuildBasicSettlementServices(false)),
            }
        );
        try
        {
            GameRuntimeSettlementCommandHandler handler = fixture.Handler;
            GameRuntimeFacade runtime = fixture.Runtime;
            PartyMemberState hero = runtime.GetPartyState().GetMemberState("hero");
            hero.current_hp = 10;
            runtime._character_management.SetPartyState(runtime.GetPartyState());
            fixture.GameSession.fail_payload_write = true;

            int goldBefore = runtime.GetPartyState().GetGold();
            int hpBefore = hero.current_hp;
            int worldStepBefore = runtime.GetWorldStep();

            RuntimeCommandResult result =
                handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:rest_full",
                    new GDictionary()
                );

            _test.False(result.Ok, "据点服务持久化失败时命令应返回失败。");
            _test.Eq(runtime.GetPartyState().GetGold(), goldBefore, "据点服务失败后金币应回滚。");
            _test.Eq(
                runtime.GetPartyState().GetMemberState("hero").current_hp,
                hpBefore,
                "据点服务失败后成员生命应回滚。"
            );
            _test.Eq(runtime.GetWorldStep(), worldStepBefore, "据点服务失败后 world_step 应回滚。");
            _test.Eq(
                result.Message,
                "存档提交失败，操作已回滚。",
                "据点服务持久化失败时应返回统一回滚错误。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestWarehouseSettlementServiceRollbackOnPersistFailure()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "warehouse_service_action",
            BuildPartyState(12, 200),
            new[]
            {
                BuildSettlementRecord("spring_village_01", "春泉村", Vector2I.Zero, BuildBasicSettlementServices(false)),
            },
            BuildWarehouseQuestDefs()
        );
        try
        {
            GameRuntimeSettlementCommandHandler handler = fixture.Handler;
            GameRuntimeFacade runtime = fixture.Runtime;

            var warehouseQuest = new QuestState { quest_id = "contract_warehouse_visit" };
            warehouseQuest.MarkAccepted(runtime.GetWorldStep());
            runtime.GetPartyState().SetActiveQuestState(warehouseQuest);
            runtime._character_management.SetPartyState(runtime.GetPartyState());

            using GodotProjectionLease<GDictionary> runtimeStateBeforeLease =
                fixture.GameSession.CaptureRuntimeStateLease();
            GDictionary runtimeStateBefore = runtimeStateBeforeLease.Value;
            fixture.GameSession.fail_payload_write = true;

            RuntimeCommandResult result =
                handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:warehouse",
                    new GDictionary()
                );

            _test.False(result.Ok, "仓储动作持久化失败时命令应返回失败。");
            _test.False(
                runtime.GetPartyState().HasClaimableQuest("contract_warehouse_visit"),
                "仓储动作持久化失败后 quest progress 不应提交到队伍状态。"
            );
            _test.Eq(
                runtime.GetActiveModalKind(),
                RuntimeModalKind.Settlement,
                "仓储动作持久化失败后不应打开共享仓库 modal。"
            );
            _test.Eq(
                runtime.GetActiveWarehouseEntryLabel(),
                "",
                "仓储动作持久化失败后不应记录仓库入口标签。"
            );
            using GodotProjectionLease<GDictionary> runtimeStateAfterLease =
                fixture.GameSession.CaptureRuntimeStateLease();
            AssertRuntimeSaveMetadataEqual(
                runtimeStateAfterLease.Value,
                runtimeStateBefore,
                "仓储动作持久化失败后，session save metadata 应恢复到命令前状态。"
            );
            _test.Eq(
                result.Message,
                "存档提交失败，操作已回滚。",
                "仓储动作持久化失败时应返回统一回滚错误。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestCrossDayRestCommitsOnceAndRollsBackAsOneTransaction()
    {
        PartyState partyState = BuildPartyState(12, 200);
        ContentSnapshot practiceContent = GameSessionTestFactory.GetProcessSnapshot();
        using (var creation = new GDictionary
        {
            ["display_name"] = "Hero", ["race_id"] = "human", ["subrace_id"] = "common_human",
            ["origin_id"] = "human_freeman", ["versatility_pick"] = "strength",
            ["age_years"] = 18, ["biological_age_years"] = 18, ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0, ["age_profile_id"] = "human_age_profile",
            ["natural_age_stage_id"] = "young_adult", ["effective_age_stage_id"] = "young_adult",
            ["effective_age_stage_source_type"] = "", ["effective_age_stage_source_id"] = "",
            ["strength"] = 10, ["agility"] = 10, ["constitution"] = 10, ["perception"] = 10,
            ["intelligence"] = 10, ["willpower"] = 10, ["action_threshold"] = 30, ["reroll_count"] = 0,
        })
        {
            PartyMemberState hero = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "hero", creation, practiceContent.IdentityCatalog)
                ?? throw new InvalidOperationException("Cross-day rest requires a valid formal human identity.");
            partyState.SetMemberState(hero);
        }
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "cross_day_rest_atomicity",
            partyState,
            new[]
            {
                BuildSettlementRecord(
                    "spring_village_01",
                    "春泉村",
                    Vector2I.Zero,
                    BuildBasicSettlementServices(false)
                ),
            }
        );
        try
        {
            fixture.Runtime._character_management.setup(fixture.Runtime.GetPartyState(), practiceContent.Skills,
                practiceContent.Professions, practiceContent.Achievements, practiceContent.Items, practiceContent.Quests,
                true, practiceContent.Traits, fixture.GameSession.AllocateEquipmentInstanceId,
                practiceContent.IdentityCatalog, practiceContent.GearSets);
            fixture.Runtime._character_management.ConfigurePractice(practiceContent.Practice);
            _test.True(fixture.Runtime._character_management.LearnSkillTyped("hero", "basic_meditation"),
                "跨日整备前置：通过正式学习取得基础冥想和首次种子。");
            fixture.Runtime._world_map_data_context.SetWorldStep(14);
            int baselineCommitError = fixture.Runtime.FlushCanonicalRuntimeState(
                "test.cross_day_rest.baseline"
            );
            _test.Eq(
                baselineCommitError,
                (int)Error.Ok,
                "跨日整备回归前置：step 14 基线应成功写盘。"
            );

            PartyMemberState heroBefore = fixture.Runtime.GetPartyState().GetMemberState("hero");
            int goldBefore = fixture.Runtime.GetPartyState().GetGold();
            int hpBefore = heroBefore.current_hp;
            int mpBefore = heroBefore.current_mp;
            int mpMaxBefore = heroBefore.progression.unit_base_attributes.GetAttributeValue(
                "mp_max"
            );
            var workBefore = heroBefore.progression.PracticeState.Mp.InvestedWork;
            string partyBefore = PracticeSnapshotJson(fixture.Runtime.GetPartyState().BuildSaveSnapshotPlain());
            string worldBefore = PracticeSnapshotJson(fixture.Runtime._world_map_data_context.GetRootWorldDataSnapshotPlain());
            int attemptsBeforeFailure = fixture.GameSession.persist_game_state_attempt_count;
            Dictionary<string, object> diskBefore = ReadActiveSavePayload(fixture.GameSession);
            _test.Eq(
                PayloadWorldStep(diskBefore),
                14,
                "跨日整备回归前置：磁盘基线 world step 应为 14。"
            );
            _test.Eq(
                PayloadPartyGold(diskBefore),
                goldBefore,
                "跨日整备回归前置：磁盘基线应保存原始金币。"
            );

            fixture.GameSession.fail_payload_write = true;
            RuntimeCommandResult failedResult =
                fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:rest_full",
                    new GDictionary()
                );

            _test.False(failedResult.Ok, "跨日整备保存失败时命令应失败。");
            _test.Eq(
                fixture.GameSession.persist_game_state_attempt_count - attemptsBeforeFailure,
                1,
                "跨日整备失败路径只能尝试一次总事务提交。"
            );
            PartyMemberState heroAfterFailure = fixture.Runtime.GetPartyState().GetMemberState(
                "hero"
            );
            _test.Eq(fixture.Runtime.GetWorldStep(), 14, "失败后 world step 应回滚到 14。");
            _test.Eq(fixture.Runtime.GetPartyState().GetGold(), goldBefore, "失败后金币应回滚。");
            _test.Eq(heroAfterFailure.current_hp, hpBefore, "失败后整备生命恢复应回滚。");
            _test.Eq(heroAfterFailure.current_mp, mpBefore, "失败后整备与每日修炼法力恢复应回滚。");
            _test.Eq(
                heroAfterFailure.progression.unit_base_attributes.GetAttributeValue("mp_max"),
                mpMaxBefore,
                "失败后跨日修炼的法力上限成长应回滚。"
            );
            Dictionary<string, object> diskAfterFailure = ReadActiveSavePayload(
                fixture.GameSession
            );
            _test.Eq(PracticeSnapshotJson(fixture.Runtime.GetPartyState().BuildSaveSnapshotPlain()), partyBefore,
                "失败后完整party快照应还原，包括小数投入、熟练度、回复余数和时间游标。");
            _test.Eq(PracticeSnapshotJson(fixture.Runtime._world_map_data_context.GetRootWorldDataSnapshotPlain()), worldBefore,
                "失败后完整world快照应还原。");
            _test.Eq(PracticeSnapshotJson(diskAfterFailure), PracticeSnapshotJson(diskBefore),
                "失败后完整磁盘payload不得发生部分提交。");
            _test.Eq(
                PayloadWorldStep(diskAfterFailure),
                PayloadWorldStep(diskBefore),
                "失败后磁盘 world step 不得部分提交。"
            );
            _test.Eq(
                PayloadPartyGold(diskAfterFailure),
                PayloadPartyGold(diskBefore),
                "失败后磁盘 party gold 不得部分提交。"
            );

            fixture.GameSession.fail_payload_write = false;
            int attemptsBeforeSuccess = fixture.GameSession.persist_game_state_attempt_count;
            RuntimeCommandResult successResult =
                fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:rest_full",
                    new GDictionary()
                );
            _test.True(successResult.Ok, "跨日整备成功路径应完成。");
            _test.Eq(
                fixture.GameSession.persist_game_state_attempt_count - attemptsBeforeSuccess,
                1,
                "跨日整备成功路径只能提交一次完整 party + world 快照。"
            );
            _test.Eq(fixture.Runtime.GetWorldStep(), 19, "成功后旅店应从14推进5步到19。");
            _test.True(
                fixture.Runtime
                    .GetPartyState()
                    .GetMemberState("hero")
                    .progression.PracticeState.Mp.InvestedWork > workBefore,
                "成功后的5步应取得真实训练投入，小于1点的增长必须保留而非强制+1。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private static string PracticeSnapshotJson(IReadOnlyDictionary<string, object> snapshot)
    {
        using GodotProjectionLease<GDictionary> lease = RuntimePlainPayload.ProjectDictionaryLease(
            snapshot, "SettlementPracticeRollbackSnapshot", LifetimeDomain.Request,
            "SettlementPracticeRollbackSnapshot");
        return Json.Stringify(lease.Value);
    }

    private async Task TestQuestAccessRejectsWrongWorldAndRemoteClaim()
    {
        QuestDefinition ScopedQuest(string id, string world) => new(
            id, id, "地域限制测试", "npc_village_chief", Array.Empty<StringName>(),
            Array.Empty<QuestAcceptRequirementDefinition>(),
            new[] { BuildObjective("wolves", "defeat_enemy", "wolf_pack", 1) },
            new[] { BuildGoldReward(50) }, false, "npc", new StringName[] { "npc_offer" },
            "", "", "", "", listingSettlementIds: new StringName[] { "template_spring_village_01" },
            listingWorldIds: new StringName[] { world });
        QuestDefinition local = ScopedQuest("local_claim", "test");
        QuestDefinition foreign = ScopedQuest("foreign_claim", "ashen_intersection");
        var services = new GArray { new GDictionary {
            ["action_id"] = "service:chief", ["npc_name"] = "村长",
            ["interaction_script_id"] = "npc_village_chief" } };
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "quest_scope_access", BuildPartyState(12, 200),
            new[] { BuildSettlementRecord("spring_village_01", "春泉村", Vector2I.Zero, services) },
            new Dictionary<StringName, QuestDefinition> { [local.QuestId] = local, [foreign.QuestId] = foreign });
        try
        {
            _test.False(fixture.Runtime.CommandAcceptQuestTyped(foreign.QuestId, false).Ok, "直接调用网关也不能接取异界任务。");
            foreach (QuestDefinition quest in new[] { local, foreign })
            {
                var state = new QuestState { quest_id = quest.QuestId };
                state.MarkAccepted(0);
                state.MarkCompleted(1);
                fixture.Runtime.GetPartyState().SetClaimableQuestState(state);
            }
            _test.False(fixture.Runtime.CommandClaimQuestTyped(foreign.QuestId).Ok, "异界已完成任务也不能在主世界领奖。");
            _test.Eq(fixture.Runtime.GetPartyState().GetGold(), 200, "跨界领奖失败不发金币。");
            fixture.Runtime.SetPlayerCoord(new Vector2I(3, 3));
            _test.False(fixture.Runtime.CommandClaimQuestTyped(local.QuestId).Ok, "保留旧聚落ID也不能远程领奖。");
            _test.True(fixture.Runtime.GetPartyState().HasClaimableQuest(local.QuestId), "远程拒绝保留可领奖状态。");
            fixture.Runtime.SetPlayerCoord(Vector2I.Zero);
            _test.True(fixture.Runtime.CommandClaimQuestTyped(local.QuestId).Ok, "回到正确发布地点后应可领奖。");
            _test.Eq(fixture.Runtime.GetPartyState().GetGold(), 250, "正确地域只领取一次金币。");
        }
        finally
        {
            await DisposeFixture(fixture);
        }
    }

    private async Task TestQuestSubmissionRollsBackItemsAndProgress()
    {
        var quest = BuildQuestDefinition(
            "submit_atomicity", "物资交付", "测试提交保存事务", "npc_village_chief",
            new[] { BuildObjective("herbs", "submit_item", "healing_herb", 2) },
            new[] { BuildGoldReward(30) }, requiresProvider: true);
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "quest_submit_atomicity", BuildPartyState(12, 200),
            new[] { BuildSettlementRecord("spring_village_01", "春泉村", Vector2I.Zero, BuildQuestSettlementServices()) },
            new Dictionary<StringName, QuestDefinition> { [quest.QuestId] = quest });
        try
        {
            fixture.WarehouseService.AddItemTyped("healing_herb", 2);
            _test.True(fixture.Runtime.CommandAcceptQuestTyped(quest.QuestId, false).Ok, "提交前应接取任务。");
            int before = fixture.WarehouseService.CountItem("healing_herb");
            _test.True(before >= 2, "测试仓库应有足够草药。");
            fixture.GameSession.fail_payload_write = true;
            RuntimeCommandResult failed = fixture.Runtime.CommandSubmitQuestItemTyped(quest.QuestId, "herbs");
            _test.Eq(failed.Code, RuntimeCommandCode.PersistenceFailure, "交付写盘失败应返回持久化错误。");
            _test.Eq(fixture.WarehouseService.CountItem("healing_herb"), before, "失败恢复扣除的物资。");
            _test.True(fixture.Runtime.GetPartyState().HasActiveQuest(quest.QuestId), "失败恢复任务进行中状态。");
            _test.False(fixture.Runtime.GetPartyState().HasClaimableQuest(quest.QuestId), "失败不得提前开放领奖。");

            fixture.GameSession.fail_payload_write = false;
            _test.True(fixture.Runtime.CommandSubmitQuestItemTyped(quest.QuestId, "herbs").Ok, "交付应可重试。");
            _test.Eq(fixture.WarehouseService.CountItem("healing_herb"), before - 2, "重试只扣除一次物资。");
            _test.True(fixture.Runtime.GetPartyState().HasClaimableQuest(quest.QuestId), "提交成功后应可领奖。");
            _test.False(fixture.Runtime.CommandSubmitQuestItemTyped(quest.QuestId, "herbs").Ok, "已交付任务不可重复提交。");
            _test.Eq(fixture.WarehouseService.CountItem("healing_herb"), before - 2, "重复提交不得再扣物资。");
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestQuestClaimRollsBackAllRewardsAndRetriesOnce()
    {
        var quest = BuildQuestDefinition(
            "claim_atomicity", "原子领奖", "测试任务奖励提交", "npc_village_chief",
            new[] { BuildObjective("visit", "settlement_action", "service_rest_basic", 1) },
            new QuestRewardDefinition[]
            {
                BuildGoldReward(50),
                new("item", 0, "healing_herb", 2, "", System.Array.Empty<QuestPendingRewardEntryDefinition>()),
                new("pending_character_reward", 0, "", 0, "hero",
                    new[] { new QuestPendingRewardEntryDefinition("skill_unlock", "warrior_guard", 1) }),
            }, requiresProvider: true
        );
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "quest_claim_atomicity", BuildPartyState(12, 200),
            new[] { BuildSettlementRecord("spring_village_01", "春泉村", Vector2I.Zero, BuildQuestSettlementServices()) },
            new Dictionary<StringName, QuestDefinition> { [quest.QuestId] = quest }
        );
        try
        {
            var state = new QuestState { quest_id = quest.QuestId };
            state.MarkAccepted(0);
            state.MarkCompleted(1);
            fixture.Runtime.GetPartyState().SetClaimableQuestState(state);
            _test.Eq(fixture.Runtime.FlushCanonicalRuntimeState("test.quest_claim.baseline"),
                (int)Error.Ok, "领奖基线应保存。");
            int goldBefore = fixture.Runtime.GetPartyState().GetGold();
            int herbsBefore = fixture.WarehouseService.CountItem("healing_herb");
            int pendingBefore = fixture.Runtime.GetPendingRewardCount();
            fixture.GameSession.fail_payload_write = true;

            RuntimeCommandResult failed = fixture.Runtime.CommandClaimQuestTyped(quest.QuestId);
            _test.Eq(failed.Code, RuntimeCommandCode.PersistenceFailure, "领奖写盘失败必须返回持久化错误。");
            _test.Eq(fixture.Runtime.GetPartyState().GetGold(), goldBefore, "领奖失败回滚金币。");
            _test.Eq(fixture.WarehouseService.CountItem("healing_herb"), herbsBefore, "领奖失败回滚物品。");
            _test.Eq(fixture.Runtime.GetPendingRewardCount(), pendingBefore, "领奖失败回滚技能奖励队列。");
            _test.True(fixture.Runtime.GetPartyState().HasClaimableQuest(quest.QuestId), "失败后仍可领奖。");
            _test.False(fixture.Runtime.GetPartyState().HasCompletedQuest(quest.QuestId), "失败后不能开放已领奖前置。");
            _test.Eq(PayloadPartyGold(ReadActiveSavePayload(fixture.GameSession)), goldBefore, "失败不改变磁盘金币。");

            fixture.GameSession.fail_payload_write = false;
            RuntimeCommandResult retry = fixture.Runtime.CommandClaimQuestTyped(quest.QuestId);
            _test.True(retry.Ok, $"恢复后应能重试领奖：{retry.Message}");
            _test.Eq(fixture.Runtime.GetPartyState().GetGold(), goldBefore + 50, "重试只授予一次金币。");
            _test.Eq(fixture.WarehouseService.CountItem("healing_herb"), herbsBefore + 2, "重试只授予一次物品。");
            _test.Eq(fixture.Runtime.GetPendingRewardCount(), pendingBefore + 1, "重试只排入一次技能奖励。");
            _test.False(fixture.Runtime.CommandClaimQuestTyped(quest.QuestId).Ok, "重复领奖应被拒绝。");
            _test.Eq(fixture.Runtime.GetPartyState().GetGold(), goldBefore + 50, "重复领奖不得增金。");

            _test.Eq(fixture.GameSession.LoadSave(fixture.GameSession.GetActiveSaveId()), (int)Error.Ok, "领奖存档应可回读。");
            fixture.Runtime.SetPartyState(fixture.GameSession.GetPartyState());
            PartyState loaded = fixture.GameSession.GetPartyState();
            _test.True(loaded.HasCompletedQuest(quest.QuestId), "读档保留已领奖状态。");
            _test.Eq(loaded.GetGold(), goldBefore + 50, "读档保留金币。");
            _test.Eq(loaded.pending_character_rewards.Count, pendingBefore + 1, "读档保留未确认技能奖励。");
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestRewardConfirmationRollsBackAndRetriesAfterPersistFailure()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "reward_confirm_atomicity",
            BuildPartyState(12, 200),
            new[]
            {
                BuildSettlementRecord(
                    "spring_village_01",
                    "春泉村",
                    Vector2I.Zero,
                    BuildBasicSettlementServices(false)
                ),
            }
        );
        try
        {
            PendingCharacterReward reward = BuildAttributeReward(
                "reward_confirm_atomicity",
                "hero",
                "strength",
                1
            );
            fixture.Runtime.GetPartyState().EnqueuePendingCharacterReward(reward);
            int baselinePersistError = fixture.Runtime.FlushCanonicalRuntimeState(
                "test.reward_confirm.baseline"
            );
            _test.Eq(
                baselinePersistError,
                (int)Error.Ok,
                "奖励确认回归前置：含待确认奖励的基线应成功写盘。"
            );
            fixture.Runtime.SetRuntimeActiveModalKind(RuntimeModalKind.None);
            _test.True(
                fixture.Runtime.PresentPendingRewardIfReady(),
                "奖励确认回归前置：应展示队首奖励。"
            );
            int strengthBefore = fixture.Runtime
                .GetPartyState()
                .GetMemberState("hero")
                .progression.unit_base_attributes.GetAttributeValue("strength");
            Dictionary<string, object> diskBefore = ReadActiveSavePayload(fixture.GameSession);
            _test.Eq(
                PayloadPendingRewardCount(diskBefore),
                1,
                "奖励确认回归前置：磁盘基线应包含一条待确认奖励。"
            );
            _test.Eq(
                PayloadMemberAttribute(diskBefore, "hero", "strength"),
                strengthBefore,
                "奖励确认回归前置：磁盘基线应保留原始成长值。"
            );

            fixture.GameSession.fail_payload_write = true;
            RuntimeCommandResult failedResult =
                fixture.Runtime.CommandConfirmPendingRewardTyped();

            _test.False(failedResult.Ok, "奖励保存失败时确认命令应返回失败。");
            _test.Eq(
                failedResult.Code,
                RuntimeCommandCode.PersistenceFailure,
                "奖励保存失败应返回 typed PersistenceFailure。"
            );
            _test.Eq(
                fixture.Runtime.GetPendingRewardCount(),
                1,
                "奖励保存失败后队列项应完整恢复。"
            );
            _test.Eq(
                fixture.Runtime
                    .GetPartyState()
                    .GetMemberState("hero")
                    .progression.unit_base_attributes.GetAttributeValue("strength"),
                strengthBefore,
                "奖励保存失败后成长应完整回滚。"
            );
            _test.Eq(
                fixture.Runtime.GetActiveReward()?.reward_id.ToString() ?? "",
                reward.reward_id.ToString(),
                "奖励保存失败后 active reward 应保留以便重试。"
            );
            _test.False(
                ReferenceEquals(fixture.Runtime.GetActiveReward(), reward),
                "奖励保存失败后 active reward 应重新绑定到回滚后的 party queue。"
            );
            _test.Eq(
                fixture.Runtime.GetActiveModalKind(),
                RuntimeModalKind.Reward,
                "奖励保存失败后 reward modal 应保持打开。"
            );
            _test.True(
                fixture.Runtime.GetCurrentPromotionPromptSnapshotPlain().Count == 0,
                "奖励保存失败后不得残留 promotion prompt。"
            );
            Dictionary<string, object> diskAfterFailure = ReadActiveSavePayload(
                fixture.GameSession
            );
            _test.Eq(
                PayloadPendingRewardCount(diskAfterFailure),
                1,
                "奖励保存失败后磁盘队列不得提前移除。"
            );
            _test.Eq(
                PayloadMemberAttribute(diskAfterFailure, "hero", "strength"),
                strengthBefore,
                "奖励保存失败后磁盘成长不得部分提交。"
            );

            fixture.GameSession.fail_payload_write = false;
            RuntimeCommandResult retryResult =
                fixture.Runtime.CommandConfirmPendingRewardTyped();
            _test.True(retryResult.Ok, "同一奖励在保存恢复后应可重试成功。");
            _test.Eq(fixture.Runtime.GetPendingRewardCount(), 0, "重试成功后队列应只移除一次。");
            _test.Eq(
                fixture.Runtime
                    .GetPartyState()
                    .GetMemberState("hero")
                    .progression.unit_base_attributes.GetAttributeValue("strength"),
                strengthBefore + 1,
                "重试成功后成长应只应用一次。"
            );
            _test.True(
                fixture.Runtime.GetActiveReward() == null,
                "重试成功后 active reward 应清空。"
            );
            Dictionary<string, object> diskAfterSuccess = ReadActiveSavePayload(
                fixture.GameSession
            );
            _test.Eq(
                PayloadPendingRewardCount(diskAfterSuccess),
                0,
                "奖励重试成功后磁盘队列应只移除一次。"
            );
            _test.Eq(
                PayloadMemberAttribute(diskAfterSuccess, "hero", "strength"),
                strengthBefore + 1,
                "奖励重试成功后磁盘成长应只应用一次。"
            );

            RuntimeCommandResult duplicateConfirmResult =
                fixture.Runtime.CommandConfirmPendingRewardTyped();
            _test.False(duplicateConfirmResult.Ok, "奖励已确认后再次确认应返回无待确认奖励。");
            _test.Eq(
                fixture.Runtime
                    .GetPartyState()
                    .GetMemberState("hero")
                    .progression.unit_base_attributes.GetAttributeValue("strength"),
                strengthBefore + 1,
                "重复确认不得再次应用成长。"
            );

            int loadError = fixture.GameSession.LoadSave(
                fixture.GameSession.GetActiveSaveId()
            );
            _test.Eq(loadError, (int)Error.Ok, "奖励确认成功后的存档应能重新加载。");
            fixture.Runtime.SetPartyState(fixture.GameSession.GetPartyState());
            PartyState reloadedParty = fixture.GameSession.GetPartyState();
            _test.Eq(
                reloadedParty.pending_character_rewards.Count,
                0,
                "重新加载后奖励队列应保持为空。"
            );
            _test.Eq(
                reloadedParty
                    .GetMemberState("hero")
                    .progression.unit_base_attributes.GetAttributeValue("strength"),
                strengthBefore + 1,
                "重新加载后成长应保持只应用一次。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestWorldOnlyServiceRollsBackQuestSideEffectsOnPersistFailure()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "world_only_quest_side_effect",
            BuildPartyState(12, 200),
            new[]
            {
                BuildSettlementRecord(
                    "spring_village_01",
                    "春泉村",
                    Vector2I.Zero,
                    BuildRumorServices()
                ),
            },
            BuildRumorQuestDefs()
        );
        try
        {
            var rumorQuest = new QuestState { quest_id = "contract_rumor_visit" };
            rumorQuest.MarkAccepted(fixture.Runtime.GetWorldStep());
            fixture.Runtime.GetPartyState().SetActiveQuestState(rumorQuest);
            fixture.Runtime._character_management.SetPartyState(
                fixture.Runtime.GetPartyState()
            );
            fixture.GameSession.fail_payload_write = true;

            RuntimeCommandResult result =
                fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:rumor",
                    new GDictionary()
                );

            _test.False(result.Ok, "world-only rumor 持久化失败时命令应返回失败。");
            _test.False(
                fixture.Runtime.GetPartyState().HasClaimableQuest("contract_rumor_visit"),
                "world-only 服务附带的 quest side effect 必须纳入 party rollback scope。"
            );
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestPartyOnlyRollbackScopeSkipsWorldSnapshot()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "party_only_rollback_scope",
            BuildPartyState(12, 100),
            new[]
            {
                BuildSettlementRecord(
                    "spring_village_01",
                    "春泉村",
                    Vector2I.Zero,
                    BuildShopAndStagecoachServices()
                ),
            }
        );
        try
        {
            RuntimeTransactionRollbackState rollbackState =
                RuntimeTransactionRollbackState.Capture(
                    fixture.Runtime,
                    new RuntimeTransaction().MarkPartyChanged()
                );
            _test.True(
                rollbackState.CapturedPartyState,
                "party-only rollback scope 应捕获 party owner。"
            );
            _test.False(
                rollbackState.CapturedWorldData,
                "party-only rollback scope 不应复制整个 world owner。"
            );
        }
        finally
        {
            await DisposeFixture(fixture);
        }
    }

    private async Task TestShopBuyCommitPreservesStateAcrossReopenAndLoad()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "shop_buy_state_round_trip",
            BuildPartyState(12, 200),
            new[]
            {
                BuildSettlementRecord(
                    "spring_village_01",
                    "春泉村",
                    Vector2I.Zero,
                    BuildShopAndStagecoachServices(),
                    BuildSettlementState(
                        new GArray
                        {
                            new GDictionary
                            {
                                ["item_id"] = "healing_herb",
                                ["quantity"] = 2,
                                ["unit_price"] = 12,
                                ["sold_out"] = false,
                            },
                        }
                    )
                ),
            }
        );
        try
        {
            fixture.Runtime._fog_system.MarkExplored(new Vector2I(7, 7), "player");
            RuntimeCommandResult openResult =
                fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:basic_supply",
                    new GDictionary()
                );
            _test.True(openResult.Ok, "商店状态 round-trip 回归前置：应能打开商店。");
            int stockBeforeBuy = FindStockQuantity(
                fixture.Runtime.GetSettlementStateData("spring_village_01"),
                "village_basic_supply",
                "healing_herb"
            );
            _test.Eq(
                stockBeforeBuy,
                2,
                "未到刷新周期时首次打开必须沿用持久化库存。"
            );

            RuntimeCommandResult buyResult =
                fixture.Handler.CommandShopBuyTyped("healing_herb", 1);
            _test.True(buyResult.Ok, "购买应成功提交 party + world total-save。");
            _test.Eq(
                FindStockQuantity(
                    fixture.Runtime.GetSettlementStateData("spring_village_01"),
                    "village_basic_supply",
                    "healing_herb"
                ),
                stockBeforeBuy - 1,
                "购买成功后 canonical runtime shop stock 应扣减。"
            );

            fixture.Runtime.CloseShopModal();
            RuntimeCommandResult reopenResult =
                fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:basic_supply",
                    new GDictionary()
                );
            _test.True(reopenResult.Ok, "未到刷新周期时应能重新打开商店。");
            _test.Eq(
                FindStockQuantity(
                    fixture.Runtime.GetSettlementStateData("spring_village_01"),
                    "village_basic_supply",
                    "healing_herb"
                ),
                stockBeforeBuy - 1,
                "关闭并重开商店不得重建或恢复已购买库存。"
            );
            _test.Eq(
                FindWindowBuyQuantity(
                    fixture.Runtime.GetShopWindowDataSnapshotPlain(),
                    "healing_herb"
                ),
                stockBeforeBuy - 1,
                "重开后的窗口 projection 应显示持久化库存。"
            );

            WorldMapSettlementStateData persistedState = ReadSessionSettlementState(
                fixture.GameSession,
                "spring_village_01"
            );
            _test.Eq(
                FindStockQuantity(
                    persistedState,
                    "village_basic_supply",
                    "healing_herb"
                ),
                stockBeforeBuy - 1,
                "购买成功后 canonical session world 应保存扣减后的 shop stock。"
            );
            SettlementShopStateData persistedShop = persistedState?.GetShopState(
                "village_basic_supply"
            );
            _test.True(
                persistedShop != null
                    && persistedShop.Seed == 1L
                    && persistedShop.LastRefreshStep == 0,
                "购买写回应保留具体商店的 seed 与刷新步。"
            );
            _test.Eq(
                persistedState.Cooldowns["rest_basic"],
                4,
                "购买写回不能删除无关 cooldown。"
            );
            using (GodotProjectionLease<GDictionary> worldDataLease =
                fixture.GameSession.GetWorldDataLease())
            {
                GDictionary worldData = worldDataLease.Value;
                using GDictionary fogState = worldData[WorldMapFogSystem.WorldDataFogStatesKey]
                    .AsGodotDictionary();
                var restoredFog = new WorldMapFogSystem();
                restoredFog.Setup(new Vector2I(8, 8), fogState);
                _test.True(
                    restoredFog.IsExplored(new Vector2I(7, 7), "player"),
                    "商店 total-save 不得丢失尚未物化的 fog revision。"
                );
            }

            int readError = fixture.GameSession.ReadSavePayload(
                fixture.GameSession.GetActiveSavePath(),
                out Dictionary<string, object> persistedPayload,
                false
            );
            _test.Eq(
                readError,
                (int)Error.Ok,
                "购买成功后应能从磁盘读回 v15 save payload。"
            );
            _test.Eq(
                Convert.ToInt32(persistedPayload["version"]),
                SaveSchemaVersions.SaveVersion,
                "购买成功后磁盘 payload 应使用当前 save version。"
            );
            int loadError = fixture.GameSession.LoadSave(
                fixture.GameSession.GetActiveSaveId()
            );
            _test.Eq(
                loadError,
                (int)Error.Ok,
                "带非空 shop_states 的 v15 存档必须能完整 LoadSave。"
            );
            fixture.Runtime.SetPartyState(fixture.GameSession.GetPartyState());
            WorldMapSettlementStateData reloadedState = ReadSessionSettlementState(
                fixture.GameSession,
                "spring_village_01"
            );
            _test.Eq(
                FindStockQuantity(
                    reloadedState,
                    "village_basic_supply",
                    "healing_herb"
                ),
                stockBeforeBuy - 1,
                "磁盘 LoadSave 后仍应保留扣减后的 shop stock。"
            );
            _test.Eq(
                reloadedState.Cooldowns["rest_basic"],
                4,
                "磁盘 LoadSave 后仍应保留无关 cooldown。"
            );
        }
        finally
        {
            await DisposeFixture(fixture);
        }
    }

    private async Task TestRuntimeDisposeStagesCanonicalWorldWithoutPriorSessionDirty()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "dispose_total_save",
            BuildPartyState(12, 100),
            new[]
            {
                BuildSettlementRecord(
                    "spring_village_01",
                    "春泉村",
                    Vector2I.Zero,
                    BuildShopAndStagecoachServices()
                ),
            }
        );
        try
        {
            fixture.Runtime._world_map_data_context.SetWorldStep(41);
            fixture.Runtime._fog_system.MarkExplored(new Vector2I(7, 7), "player");
            fixture.Runtime.Dispose();

            using GodotProjectionLease<GDictionary> worldDataLease =
                fixture.GameSession.GetWorldDataLease();
            GDictionary worldData = worldDataLease.Value;
            _test.Eq(
                worldData["world_step"].AsInt32(),
                41,
                "runtime dispose 应无条件 staging canonical world，而非只提交 session pending。"
            );
            using GDictionary fogState = worldData[WorldMapFogSystem.WorldDataFogStatesKey]
                .AsGodotDictionary();
            var restoredFog = new WorldMapFogSystem();
            restoredFog.Setup(new Vector2I(8, 8), fogState);
            _test.True(
                restoredFog.IsExplored(new Vector2I(7, 7), "player"),
                "runtime dispose 不得丢失首次视野或未物化 fog revision。"
            );
            _test.False(
                fixture.GameSession.HasPendingSave(),
                "runtime dispose 成功写盘后不应残留 pending save。"
            );
        }
        finally
        {
            await DisposeFixture(fixture);
        }
    }

    private async Task<RuntimeFixture> BuildRuntimeFixture(
        string suffix,
        PartyState partyState,
        IReadOnlyList<GDictionary> settlements,
        IReadOnlyDictionary<StringName, QuestDefinition> questDefs = null
    )
    {
        GameSession gameSession = await InstallGameSession(
            $"SettlementPersistFailure_{suffix}",
            questDefs
        );
        GDictionary worldData = BuildWorldData(settlements);
        ConfigureSessionForRuntimeTest(
            gameSession,
            $"settlement_persist_failure_{suffix}",
            worldData,
            partyState
        );
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = gameSession.GetItemDefsTyped();

        var runtime = new GameRuntimeFacade
        {
            _generation_definition = gameSession._generation_definition,
        };
        runtime.SetupForTestFixture(
            gameSession: gameSession,
            partyState: partyState,
            playerCoord: Vector2I.Zero,
            selectedCoord: Vector2I.Zero,
            playerFactionId: "player"
        );
        runtime.SetActiveSettlementId(DictString(settlements[0], "settlement_id", ""));
        runtime.SetRuntimeActiveModalKind(RuntimeModalKind.Settlement);
        runtime._world_map_data_context.BindRootWorldData(worldData);
        GameContentCatalog content = gameSession.GetContentCatalogTyped();
        runtime._world_map_data_context.ConfigureEncounterChallenges(new EncounterChallengeCatalog(
            content.GetBattleEncounterDefinitions(),
            content.GetEncounterRosterDefinitions(),
            content.GetEnemyTemplateDefinitions()
        ));
        runtime._world_map_data_context.SyncActiveWorldContext(
            gameSession._generation_definition,
            runtime._grid_system,
            Vector2I.Zero,
            Vector2I.Zero
        );
        runtime._fog_system.Setup(new Vector2I(8, 8));
        MakeVisible(runtime, Vector2I.Zero);
        runtime._character_management.setup(
            partyState,
            gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            gameSession.GetProfessionDefsTyped(),
            gameSession.GetAchievementDefsTyped(),
            itemDefs,
            gameSession.GetQuestDefsTyped(),
            true,
            content.GetTraitDefsTyped(),
            gameSession.AllocateEquipmentInstanceId,
            gameSession.GetProgressionIdentityCatalogTyped(),
            content.GetGearSetDefinitionsTyped()
        );
        runtime._party_warehouse_service.Setup(partyState, itemDefs, gameSession.AllocateEquipmentInstanceId);
        runtime._party_item_use_service.Setup(
            partyState,
            itemDefs,
            gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            runtime._party_warehouse_service,
            runtime._character_management
        );
        runtime._party_equipment_service.Setup(
            partyState,
            itemDefs,
            runtime._party_warehouse_service,
            gameSession.AllocateEquipmentInstanceId
        );
        runtime._settlement_command_handler.SetupRuntime(runtime);
        runtime._warehouse_handler.Setup(runtime);
        runtime._quest_command_handler.Setup(runtime);
        runtime._reward_flow_handler.Setup(runtime);

        return new RuntimeFixture(
            runtime,
            gameSession,
            runtime._settlement_command_handler,
            runtime._party_warehouse_service
        );
    }

    private static void ConfigureSessionForRuntimeTest(
        GameSession gameSession,
        string saveId,
        GDictionary worldData,
        PartyState partyState
    )
    {
        gameSession.ConfigureRuntimeWorldForTests(
            saveId,
            TestConfigPath,
            worldData,
            partyState,
            "settlement_persist_failure_test",
            "Settlement Persist Failure Test",
            new Vector2I(8, 8),
            TestWorldGenerationDefinitionFactory.Load(TestConfigPath)
        );
    }

    private async Task<GameSession> InstallGameSession(
        string nodeName,
        IReadOnlyDictionary<StringName, QuestDefinition> questDefs = null
    )
    {
        foreach (Node child in Root.GetChildren())
        {
            if (child.Name == nodeName)
                child.QueueFree();
        }
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        GameSession gameSession = questDefs == null
            ? GameSessionTestFactory.CreateBorrowingProcessSnapshot(nodeName)
            : GameSessionTestFactory.CreateSyntheticFromProcessSnapshot(
                seed => seed.Quests = questDefs
            );
        gameSession.Name = nodeName;
        Root.AddChild(gameSession);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        return gameSession;
    }

    private async Task DisposeFixture(RuntimeFixture fixture)
    {
        fixture.Runtime?.Dispose();
        await DisposeGameSession(fixture.GameSession);
    }

    private async Task DisposeGameSession(GameSession gameSession)
    {
        if (gameSession == null)
            return;
        int clearError = gameSession.ClearPersistedGame();
        _test.Eq(clearError, (int)Error.Ok, "清理 persist failure 回归存档应成功。");
        gameSession.QueueFree();
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static GDictionary BuildWorldData(IReadOnlyList<GDictionary> settlements)
    {
        var settlementArray = new GArray();
        foreach (GDictionary settlement in settlements)
            settlementArray.Add(settlement);
        return new GDictionary
        {
            ["map_seed"] = 1,
            ["world_step"] = 0,
            ["next_equipment_instance_serial"] = 1,
            ["active_submap_id"] = "",
            ["submap_return_stack"] = new GArray(),
            ["settlements"] = settlementArray,
            ["world_events"] = new GArray(),
            ["encounter_anchors"] = new GArray(),
            ["resource_nodes"] = new GArray(),
            ["mounted_submaps"] = new GDictionary(),
            ["world_npcs"] = new GArray(),
            ["player_start_coord"] = Vector2I.Zero,
            ["player_start_settlement_id"] = DictString(settlements[0], "settlement_id", ""),
            ["player_start_settlement_name"] = DictString(settlements[0], "display_name", ""),
            ["fog_states"] = new GDictionary
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion,
                ["factions"] = new GDictionary(),
            },
        };
    }

    private static GDictionary BuildSettlementRecord(
        string settlementId,
        string displayName,
        Vector2I origin,
        GArray services,
        GDictionary settlementState = null
    )
    {
        return new GDictionary
        {
            ["entity_id"] = $"settlement_{settlementId}",
            ["template_id"] = $"template_{settlementId}",
            ["settlement_id"] = settlementId,
            ["display_name"] = displayName,
            ["tier"] = 1,
            ["tier_name"] = "村镇",
            ["faction_id"] = "neutral",
            ["country_id"] = "",
            ["origin"] = origin,
            ["footprint_size"] = Vector2I.One,
            ["facilities"] = new GArray(),
            ["service_npcs"] = new GArray(),
            ["available_services"] = services,
            ["is_player_start"] = origin == Vector2I.Zero,
            ["settlement_state"] = settlementState?.Duplicate(true) ?? BuildSettlementState(),
        };
    }

    private static GDictionary BuildSettlementState(GArray currentInventory = null)
    {
        currentInventory ??= new GArray();
        return new GDictionary
        {
            ["visited"] = true,
            ["reputation"] = 0,
            ["active_conditions"] = new GArray(),
            ["cooldowns"] = new GDictionary { ["rest_basic"] = 4 },
            ["shop_states"] = new GDictionary
            {
                ["village_basic_supply"] = new GDictionary
                {
                    ["shop_id"] = "village_basic_supply",
                    ["current_inventory"] = currentInventory,
                    ["seed"] = 1,
                    ["last_refresh_step"] = 0,
                },
            },
        };
    }

    private static WorldMapSettlementStateData ReadSessionSettlementState(
        GameSession gameSession,
        string settlementId
    )
    {
        if (gameSession == null)
            return null;
        using GodotProjectionLease<GDictionary> worldDataLease =
            gameSession.GetWorldDataLease();
        WorldRuntimeData worldData = WorldRuntimeData.FromDictionary(worldDataLease.Value);
        return worldData?.GetSettlementStateData(settlementId);
    }

    private static int FindStockQuantity(
        WorldMapSettlementStateData settlementState,
        string shopId,
        string itemId
    )
    {
        SettlementShopStateData shopState = settlementState?.GetShopState(shopId);
        if (shopState == null)
            return -1;
        foreach (SettlementShopStockEntryData entry in shopState.CurrentInventory)
        {
            if (string.Equals(entry.ItemId, itemId, StringComparison.Ordinal))
                return entry.Quantity;
        }
        return -1;
    }

    private static int FindWindowBuyQuantity(
        IReadOnlyDictionary<string, object> windowData,
        string itemId
    )
    {
        if (windowData == null
            || !windowData.TryGetValue("entries", out object rawEntries)
            || rawEntries is not IReadOnlyList<object> entries)
        {
            return -1;
        }
        foreach (object rawEntry in entries)
        {
            if (rawEntry is not IReadOnlyDictionary<string, object> entry)
                continue;
            if (!string.Equals(
                    GameRuntimeSettlementCommandHandler.ReadPlainString(entry, "shop_action"),
                    "buy",
                    StringComparison.Ordinal
                ))
            {
                continue;
            }
            if (!string.Equals(
                    GameRuntimeSettlementCommandHandler.ReadPlainString(entry, "item_id"),
                    itemId,
                    StringComparison.Ordinal
                ))
            {
                continue;
            }
            return GameRuntimeSettlementCommandHandler.ReadPlainInt(entry, "quantity", -1);
        }
        return -1;
    }

    private static GArray BuildQuestSettlementServices() => new()
    {
        new GDictionary { ["action_id"] = "service:chief", ["npc_name"] = "村长",
            ["interaction_script_id"] = "npc_village_chief" },
    };

    private static GArray BuildBasicSettlementServices(bool includeStagecoach)
    {
        var services = new GArray
        {
            new GDictionary { ["action_id"] = "service:warehouse", ["facility_name"] = "据点服务台", ["npc_name"] = "军需官", ["service_type"] = "仓储", ["interaction_script_id"] = "party_warehouse" },
            new GDictionary { ["action_id"] = "service:training", ["facility_name"] = "训练场", ["npc_name"] = "教官", ["service_type"] = "训练", ["interaction_script_id"] = "training_service" },
            new GDictionary { ["action_id"] = "service:rest_full", ["facility_name"] = "旅店", ["npc_name"] = "店主", ["service_type"] = "整备", ["interaction_script_id"] = "service_rest_full" },
        };
        if (includeStagecoach)
        {
            services.Add(new GDictionary { ["action_id"] = "service:stagecoach", ["facility_name"] = "驿站", ["npc_name"] = "驿夫", ["service_type"] = "驿站", ["interaction_script_id"] = "service_stagecoach" });
        }
        return services;
    }

    private static GArray BuildShopAndStagecoachServices()
    {
        return new GArray
        {
            new GDictionary { ["action_id"] = "service:basic_supply", ["facility_name"] = "补给铺", ["npc_name"] = "行商", ["service_type"] = "补给", ["interaction_script_id"] = "service_basic_supply" },
            new GDictionary { ["action_id"] = "service:stagecoach", ["facility_name"] = "驿站", ["npc_name"] = "驿夫", ["service_type"] = "驿站", ["interaction_script_id"] = "service_stagecoach" },
        };
    }

    private static GArray BuildRumorServices() =>
        new()
        {
            new GDictionary
            {
                ["action_id"] = "service:rumor",
                ["facility_name"] = "酒馆",
                ["npc_name"] = "说书人",
                ["service_type"] = "传闻",
                ["interaction_script_id"] = "service_village_rumor",
            },
        };

    private static IReadOnlyDictionary<StringName, QuestDefinition> BuildWarehouseQuestDefs()
    {
        var questDefinitions = new Dictionary<StringName, QuestDefinition>();
        AddQuestDefinition(
            questDefinitions,
            BuildQuestDefinition(
                "contract_warehouse_visit",
                "仓储访问追踪",
                "据点仓储动作进度测试。",
                "service_contract_board",
                new QuestObjectiveDefinition[]
                {
                    BuildObjective(
                        "warehouse_visit",
                        "settlement_action",
                        "service:warehouse",
                        1
                    ),
                },
                new QuestRewardDefinition[] { BuildGoldReward(1) }
            )
        );
        return questDefinitions;
    }

    private static IReadOnlyDictionary<StringName, QuestDefinition> BuildRumorQuestDefs()
    {
        var questDefinitions = new Dictionary<StringName, QuestDefinition>();
        AddQuestDefinition(
            questDefinitions,
            BuildQuestDefinition(
                "contract_rumor_visit",
                "传闻追踪",
                "据点 world-only 服务进度回滚测试。",
                "service_contract_board",
                new QuestObjectiveDefinition[]
                {
                    BuildObjective(
                        "rumor_visit",
                        "settlement_action",
                        "service:rumor",
                        1
                    ),
                },
                new QuestRewardDefinition[] { BuildGoldReward(1) }
            )
        );
        return questDefinitions;
    }

    private static PartyState BuildPartyState(int storageSpace, int gold)
    {
        var partyState = new PartyState
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
            gold = gold,
        };
        var hero = new PartyMemberState
        {
            member_id = "hero",
            display_name = "Hero",
            current_hp = 20,
            current_mp = 4,
        };
        var progression = new UnitProgress
        {
            unit_id = "hero",
            display_name = "Hero",
            unit_base_attributes = new UnitBaseAttributes(),
        };
        progression.unit_base_attributes.custom_stats["storage_space"] = storageSpace;
        progression.unit_base_attributes.custom_stats["hp_max"] = 40;
        progression.unit_base_attributes.custom_stats["mp_max"] = 12;
        hero.progression = progression;
        partyState.SetMemberState(hero);
        return partyState;
    }

    private static PendingCharacterReward BuildAttributeReward(
        StringName rewardId,
        StringName memberId,
        StringName attributeId,
        int amount
    ) =>
        new()
        {
            reward_id = rewardId,
            member_id = memberId,
            member_name = "Hero",
            source_type = "test_reward",
            source_id = rewardId,
            source_label = "测试奖励",
            summary_text = "测试属性奖励",
            entries = new List<PendingCharacterRewardEntry>
            {
                new()
                {
                    entry_type = "attribute_delta",
                    target_id = attributeId,
                    target_label = attributeId,
                    amount = amount,
                    reason_text = "测试奖励回滚",
                },
            },
        };

    private static void MakeVisible(GameRuntimeFacade runtime, Vector2I center)
    {
        runtime._fog_system.RebuildVisibilityForFaction(
            "player",
            new[] { new VisionSourceData("settlement_persist_failure_visibility", center, 6, "player") }
        );
    }

    private static string DictString(GDictionary dictionary, string key, string fallback)
    {
        if (dictionary == null)
            return fallback;
        if (dictionary.ContainsKey(key) && dictionary[key].VariantType == Variant.Type.String)
            return dictionary[key].AsString();
        StringName stringNameKey = new(key);
        return dictionary.ContainsKey(stringNameKey)
            && dictionary[stringNameKey].VariantType == Variant.Type.String
            ? dictionary[stringNameKey].AsString()
            : fallback;
    }

    private Dictionary<string, object> ReadActiveSavePayload(GameSession gameSession)
    {
        int readError = gameSession.ReadSavePayload(
            gameSession.GetActiveSavePath(),
            out Dictionary<string, object> payload,
            false
        );
        _test.Eq(readError, (int)Error.Ok, "应能读取当前 active save payload。");
        return readError == (int)Error.Ok
            ? payload
            : new Dictionary<string, object>(StringComparer.Ordinal);
    }

    private static int PayloadWorldStep(IReadOnlyDictionary<string, object> payload)
    {
        IReadOnlyDictionary<string, object> worldState = PlainDictionary(payload, "world_state");
        IReadOnlyDictionary<string, object> worldData = PlainDictionary(worldState, "world_data");
        return worldData.TryGetValue("world_step", out object value)
            ? Convert.ToInt32(value)
            : -1;
    }

    private static int PayloadPartyGold(IReadOnlyDictionary<string, object> payload)
    {
        IReadOnlyDictionary<string, object> partyState = PlainDictionary(payload, "party_state");
        return partyState.TryGetValue("gold", out object value) ? Convert.ToInt32(value) : -1;
    }

    private static int PayloadPendingRewardCount(
        IReadOnlyDictionary<string, object> payload
    )
    {
        IReadOnlyDictionary<string, object> partyState = PlainDictionary(payload, "party_state");
        return PlainList(partyState, "pending_character_rewards").Count;
    }

    private static int PayloadMemberAttribute(
        IReadOnlyDictionary<string, object> payload,
        string memberId,
        string attributeId
    )
    {
        IReadOnlyDictionary<string, object> partyState = PlainDictionary(payload, "party_state");
        IReadOnlyDictionary<string, object> memberStates = PlainDictionary(
            partyState,
            "member_states"
        );
        IReadOnlyDictionary<string, object> memberState = PlainDictionary(memberStates, memberId);
        IReadOnlyDictionary<string, object> progression = PlainDictionary(
            memberState,
            "progression"
        );
        IReadOnlyDictionary<string, object> attributes = PlainDictionary(
            progression,
            "unit_base_attributes"
        );
        return attributes.TryGetValue(attributeId, out object value)
            ? Convert.ToInt32(value)
            : -1;
    }

    private static IReadOnlyDictionary<string, object> PlainDictionary(
        IReadOnlyDictionary<string, object> values,
        string key
    ) =>
        values != null
        && values.TryGetValue(key, out object value)
        && value is IReadOnlyDictionary<string, object> dictionary
            ? dictionary
            : new Dictionary<string, object>(StringComparer.Ordinal);

    private static IReadOnlyList<object> PlainList(
        IReadOnlyDictionary<string, object> values,
        string key
    ) =>
        values != null
        && values.TryGetValue(key, out object value)
        && value is IReadOnlyList<object> list
            ? list
            : Array.Empty<object>();

    private void AssertRuntimeSaveMetadataEqual(
        GDictionary actual,
        GDictionary expected,
        string messagePrefix
    )
    {
        _test.Eq(
            DictBool(actual, "battle_save_lock_enabled", false),
            DictBool(expected, "battle_save_lock_enabled", false),
            $"{messagePrefix} battle_save_lock_enabled 不一致。"
        );
        _test.Eq(
            DictBool(actual, "battle_save_dirty", false),
            DictBool(expected, "battle_save_dirty", false),
            $"{messagePrefix} battle_save_dirty 不一致。"
        );
        _test.Eq(
            DictBool(actual, "runtime_save_dirty", false),
            DictBool(expected, "runtime_save_dirty", false),
            $"{messagePrefix} runtime_save_dirty 不一致。"
        );
        _test.Eq(
            DictInt(actual, "last_save_error", (int)Error.Ok),
            DictInt(expected, "last_save_error", (int)Error.Ok),
            $"{messagePrefix} last_save_error 不一致。"
        );
        _test.Eq(
            DictString(actual, "last_save_error_reason", ""),
            DictString(expected, "last_save_error_reason", ""),
            $"{messagePrefix} last_save_error_reason 不一致。"
        );
        _test.Eq(
            DictBool(actual, "post_decode_save_pending", false),
            DictBool(expected, "post_decode_save_pending", false),
            $"{messagePrefix} post_decode_save_pending 不一致。"
        );
        _test.Eq(
            StringifyVariantArray(DictArray(actual, "runtime_save_dirty_scopes")),
            StringifyVariantArray(DictArray(expected, "runtime_save_dirty_scopes")),
            $"{messagePrefix} runtime_save_dirty_scopes 不一致。"
        );
        _test.Eq(
            StringifyVariantArray(DictArray(actual, "post_decode_save_reasons")),
            StringifyVariantArray(DictArray(expected, "post_decode_save_reasons")),
            $"{messagePrefix} post_decode_save_reasons 不一致。"
        );
    }

    private static bool DictBool(GDictionary dictionary, string key, bool fallback)
    {
        if (dictionary == null)
            return fallback;
        if (dictionary.ContainsKey(key) && dictionary[key].VariantType == Variant.Type.Bool)
            return dictionary[key].AsBool();
        StringName stringNameKey = new(key);
        return dictionary.ContainsKey(stringNameKey)
            && dictionary[stringNameKey].VariantType == Variant.Type.Bool
            ? dictionary[stringNameKey].AsBool()
            : fallback;
    }

    private static int DictInt(GDictionary dictionary, string key, int fallback)
    {
        if (dictionary == null)
            return fallback;
        if (dictionary.ContainsKey(key) && dictionary[key].VariantType == Variant.Type.Int)
            return dictionary[key].AsInt32();
        StringName stringNameKey = new(key);
        return dictionary.ContainsKey(stringNameKey)
            && dictionary[stringNameKey].VariantType == Variant.Type.Int
            ? dictionary[stringNameKey].AsInt32()
            : fallback;
    }

    private static GArray DictArray(GDictionary dictionary, string key)
    {
        if (dictionary == null)
            return new GArray();
        if (dictionary.ContainsKey(key) && dictionary[key].VariantType == Variant.Type.Array)
            return dictionary[key].AsGodotArray();
        StringName stringNameKey = new(key);
        return dictionary.ContainsKey(stringNameKey)
            && dictionary[stringNameKey].VariantType == Variant.Type.Array
            ? dictionary[stringNameKey].AsGodotArray()
            : new GArray();
    }

    private static string StringifyVariantArray(GArray values)
    {
        List<string> entries = new();
        if (values != null)
        {
            foreach (Variant value in values)
                entries.Add(value.ToString());
        }
        return string.Join("|", entries);
    }

    private static void AddQuestDefinition(
        Dictionary<StringName, QuestDefinition> questDefinitions,
        QuestDefinition questDefinition
    )
    {
        questDefinitions[questDefinition.QuestId] = questDefinition;
    }

    private static QuestDefinition BuildQuestDefinition(
        string questId,
        string displayName,
        string description,
        string providerInteractionId,
        IReadOnlyList<QuestObjectiveDefinition> objectives,
        IReadOnlyList<QuestRewardDefinition> rewards,
        bool isRepeatable = false,
        bool requiresProvider = false
    )
    {
        return new QuestDefinition(
            questId,
            displayName,
            description,
            providerInteractionId,
            System.Array.Empty<StringName>(),
            System.Array.Empty<QuestAcceptRequirementDefinition>(),
            objectives,
            rewards,
            isRepeatable,
            requiresProvider ? "npc" : "service_contract_board",
            requiresProvider ? new StringName[] { "npc_offer" } : new StringName[] { "contract_board" },
            "",
            "",
            "",
            ""
        );
    }

    private static QuestObjectiveDefinition BuildObjective(
        string objectiveId,
        string objectiveType,
        string targetId,
        int targetValue
    ) => new(objectiveId, objectiveType, targetId, targetValue);

    private static QuestRewardDefinition BuildGoldReward(int amount) =>
        new(
            "gold",
            amount,
            "",
            0,
            "",
            System.Array.Empty<QuestPendingRewardEntryDefinition>()
        );

    private sealed class RuntimeFixture
    {
        public GameRuntimeFacade Runtime { get; }
        public GameSession GameSession { get; }
        public GameRuntimeSettlementCommandHandler Handler { get; }
        public PartyWarehouseService WarehouseService { get; }

        public RuntimeFixture(
            GameRuntimeFacade runtime,
            GameSession gameSession,
            GameRuntimeSettlementCommandHandler handler,
            PartyWarehouseService warehouseService
        )
        {
            Runtime = runtime;
            GameSession = gameSession;
            Handler = handler;
            WarehouseService = warehouseService;
        }
    }
}
