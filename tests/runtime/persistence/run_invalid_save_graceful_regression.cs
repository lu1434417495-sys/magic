using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_invalid_save_graceful_regression : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";
    private static readonly StringName InvalidWorldGenerationId = "missing_generation";
    private const FileAccess.CompressionMode SaveCompressionMode = FileAccess.CompressionMode.Zstd;

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestCreateNewSaveRejectsInvalidGenerationConfigWithoutQuit();
        TestLoadSaveRejectsBadWorldDataWithoutQuit();
        TestWorldCoordinatesRequireNativeVector2I();
        TestFogCoordinatesRequireNativeVector2I();
        TestLoadSaveReturnsDoesNotExistWhenCachedPayloadDisappears();
        TestCreateNewSaveRejectsBadCreationIdentityWithoutCreatingSlot();
        TestCreateNewSaveAcceptsValidCreationIdentityPayload();
        TestHalfElfGrowthSurvivesFreshSessionLoad();
        TestDwarfGrowthSurvivesFreshSessionLoad();
        TestTieflingIdentitySurvivesFreshSessionLoad();
        TestDragonbornIdentitySurvivesFreshSessionLoad();
        TestWorldGenerationIdentityRequiresCurrentSaveSchema();
        TestSaveIndexVersionRequiresExactInt();
        RequestTestExit(_test.Finish("Invalid save graceful regression"));
    }

    private void TestCreateNewSaveRejectsInvalidGenerationConfigWithoutQuit()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        Error createError = (Error)gameSession.CreateNewSave(InvalidWorldGenerationId);
        _test.Eq(createError, Error.CantOpen, "缺失 generation ID 应通过 create_new_save() 返回错误，不应中止进程。");
        _test.False(gameSession.HasActiveWorld(), "缺失 generation ID 不应留下 active world。");
        CleanupTestSession(gameSession);
    }

    private void TestLoadSaveRejectsBadWorldDataWithoutQuit()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
        _test.Eq(createError, Error.Ok, "坏 world_data 回归前置：应能创建测试存档。");
        if (createError != Error.Ok)
        {
            CleanupTestSession(gameSession);
            return;
        }

        PartyState partyBeforeLoad = gameSession.GetPartyState();
        Vector2I coordBeforeLoad = gameSession.GetPlayerCoord() + Vector2I.Right;
        _test.Eq(
            (Error)gameSession.SetPlayerCoord(coordBeforeLoad),
            Error.Ok,
            "坏 world_data 回归前置：应能留下未提交的 session 坐标。"
        );
        gameSession.SetBattleSaveLock(true);
        bool pendingBeforeLoad = gameSession.HasPendingSave();
        _test.True(
            pendingBeforeLoad,
            "坏 world_data 回归前置：应存在可观察的 pending-save 状态。"
        );
        string activeSaveIdBeforeLoad = gameSession.GetActiveSaveId();

        Dictionary<string, object> payload;
        using (GodotProjectionLease<GDictionary> payloadLease = BuildPayloadForSession(gameSession))
        {
            payload = RuntimePlainPayload.RestoreSaveDictionary(
                payloadLease.Value,
                "invalid-save-world-data.payload"
            );
        }
        Dictionary<string, object> worldState = PlainDictionary(payload, "world_state");
        Dictionary<string, object> worldData = PlainDictionary(worldState, "world_data");
        worldData.Remove("next_equipment_instance_serial");

        using GodotProjectionLease<GDictionary> corruptPayloadLease =
            RuntimePlainPayload.ProjectDictionaryLease(
                payload,
                "invalid-save-corrupt-payload",
                LifetimeDomain.Request,
                "run_invalid_save_graceful_regression.bad_world_data",
                minimizeStrings: true
            );
        Error writeError = OverwriteActiveSavePayload(gameSession, corruptPayloadLease);
        _test.Eq(writeError, Error.Ok, "坏 world_data 回归前置：应能写入损坏存档 payload。");
        if (writeError == Error.Ok)
        {
            Error loadError = (Error)gameSession.LoadSave(gameSession.GetActiveSaveId());
            _test.Eq(loadError, Error.InvalidData, "坏 world_data 应通过 load_save() 返回 ERR_INVALID_DATA，不应中止进程。");
            _test.True(
                ReferenceEquals(partyBeforeLoad, gameSession.GetPartyState()),
                "读档解码失败不应替换或退休当前 party graph。"
            );
            _test.Eq(
                gameSession.GetActiveSaveId(),
                activeSaveIdBeforeLoad,
                "读档解码失败应保留当前 active save。"
            );
            _test.Eq(
                gameSession.GetPlayerCoord(),
                coordBeforeLoad,
                "读档解码失败应保留当前未提交坐标。"
            );
            _test.Eq(
                gameSession.HasPendingSave(),
                pendingBeforeLoad,
                "读档解码失败应保留当前 pending-save 状态。"
            );
            _test.True(
                gameSession.IsBattleSaveLocked(),
                "读档解码失败应保留当前 battle save lock。"
            );
            _test.Eq(
                (Error)gameSession.SetPartyState(partyBeforeLoad),
                Error.Ok,
                "失败读档后的原 party graph 仍应可由当前 runtime 写回。"
            );
        }
        gameSession.SetBattleSaveLock(false);
        CleanupTestSession(gameSession);
    }

    private void TestLoadSaveReturnsDoesNotExistWhenCachedPayloadDisappears()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "缺失存档回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
                return;

            string saveId = gameSession.GetActiveSaveId();
            string savePath = gameSession.GetActiveSavePath();
            _test.True(
                HasSaveId(gameSession.ListSaveSlotsPlain(), saveId),
                "缺失存档回归前置：索引缓存中应包含刚创建的槽位。"
            );

            gameSession.ResetRuntimeCache();
            Error removeError = (Error)gameSession.RemoveFileIfExists(savePath);
            _test.Eq(removeError, Error.Ok, "缺失存档回归前置：应能只删除 save payload。");
            _test.False(FileAccess.FileExists(savePath), "缺失存档回归前置：save payload 应已不存在。");

            Error loadError = Error.Failed;
            try
            {
                loadError = (Error)gameSession.LoadSave(saveId);
            }
            catch (Exception exception)
            {
                _test.Fail($"缓存槽位的 save payload 消失后 LoadSave 不应抛异常。| error={exception}");
                return;
            }

            _test.Eq(
                loadError,
                Error.DoesNotExist,
                "缓存槽位的 save payload 消失后 LoadSave 应返回 DoesNotExist。"
            );
            _test.False(gameSession.HasActiveWorld(), "缺失 save payload 的加载失败不应创建 active world。");
            _test.False(
                HasSaveId(gameSession.ListSaveSlotsPlain(), saveId),
                "确认 save payload 缺失后应从存档索引移除失效槽位。"
            );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestWorldCoordinatesRequireNativeVector2I()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "Vector2I schema 回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
                return;

            SaveSerializer serializer = gameSession._save_serializer;
            Dictionary<string, object> worldData = gameSession.CaptureWorldDataPlain();
            Vector2I expectedCoord = new(12, 8);
            worldData["player_start_coord"] = expectedCoord;

            bool acceptedNative = serializer.TryNormalizeWorldDataPlain(
                worldData,
                out Dictionary<string, object> normalized
            );
            _test.True(acceptedNative, "world_data 应接受原生 Vector2I 坐标。");
            _test.True(
                acceptedNative
                    && normalized.TryGetValue("player_start_coord", out object normalizedCoord)
                    && normalizedCoord is Vector2I typedCoord
                    && typedCoord == expectedCoord,
                "原生 Vector2I 通过规范化后应保留坐标和值类型。"
            );

            worldData["player_start_coord"] = new Dictionary<string, object>
            {
                ["x"] = expectedCoord.X,
                ["y"] = expectedCoord.Y,
            };
            _test.False(
                serializer.TryNormalizeWorldDataPlain(worldData, out _),
                "world_data 应拒绝以 {x,y} Dictionary 表示的坐标。"
            );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestCreateNewSaveRejectsBadCreationIdentityWithoutCreatingSlot()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        Error clearError = (Error)gameSession.ClearPersistedGame();
        _test.Eq(clearError, Error.Ok, "坏建卡 identity 建档回归前置：应能清理旧存档。");

        Error createError = (Error)gameSession.CreateNewSave(
            TestWorldConfig,
            "",
            "",
            BuildBadCreationIdentityPayload()
        );
        _test.Eq(createError, Error.InvalidData, "非法 race/subrace 建卡 payload 应让 create_new_save() 返回 ERR_INVALID_DATA。");
        _test.False(gameSession.HasActiveWorld(), "非法建卡 payload 被拒后 fresh session 不应留下 active world。");
        _test.Eq(gameSession.ListSaveSlotsPlain().Count, 0, "非法建卡 payload 被拒后不应创建新存档槽。");
        CleanupTestSession(gameSession);
    }

    private void TestFogCoordinatesRequireNativeVector2I()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "fog Vector2I schema 回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
                return;

            SaveSerializer serializer = gameSession._save_serializer;
            Dictionary<string, object> worldData = gameSession.CaptureWorldDataPlain();
            var fogSystem = new WorldMapFogSystem();
            fogSystem.Setup(new Vector2I(8, 8));
            fogSystem.RevealDiamond(new Vector2I(3, 3), 1, "player");
            worldData["fog_states"] = fogSystem.BuildPersistentStatePlain();
            _test.True(
                serializer.TryNormalizeWorldDataPlain(worldData, out _),
                "world_data 应接受只包含原生 Vector2I 的正式 fog_states。"
            );

            worldData["fog_states"] = new Dictionary<string, object>(
                System.StringComparer.Ordinal
            );
            _test.False(
                serializer.TryNormalizeWorldDataPlain(worldData, out _),
                "save serializer 应拒绝缺少 version/factions 的空 fog_states；无迷雾数据时应省略字段或使用正式 v2 空状态。"
            );

            worldData["fog_states"] = new Dictionary<string, object>(
                System.StringComparer.Ordinal
            )
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion,
                ["factions"] = new Dictionary<string, object>(System.StringComparer.Ordinal)
                {
                    ["player"] = new Dictionary<string, object>(
                        System.StringComparer.Ordinal
                    )
                    {
                        ["explored"] = new List<object>
                        {
                            new Dictionary<string, object>(
                                System.StringComparer.Ordinal
                            )
                            {
                                ["x"] = 3,
                                ["y"] = 3,
                            },
                        },
                        ["revealed"] = new List<object>(),
                    },
                },
            };
            _test.False(
                serializer.TryNormalizeWorldDataPlain(worldData, out _),
                "save serializer 应在进入 world runtime 前拒绝字典形式的迷雾坐标。"
            );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestCreateNewSaveAcceptsValidCreationIdentityPayload()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        Error createError = (Error)gameSession.CreateNewSave(
            TestWorldConfig,
            "",
            "",
            BuildValidCreationIdentityPayload()
        );
        _test.Eq(createError, Error.Ok, "合法建卡 identity payload 应仍可创建新存档。");
        if (createError == Error.Ok)
        {
            PartyState partyState = gameSession.GetPartyState();
            PartyMemberState member = partyState?.GetMemberState(
                partyState.GetResolvedMainCharacterMemberId()
            );
            _test.True(member != null, "合法建卡 identity payload 创建后应能取得主角。");
            if (member != null)
            {
                _test.Eq(member.race_id, new StringName("human"), "合法建卡 payload 应保留 race_id。");
                _test.Eq(member.subrace_id, new StringName("common_human"), "合法建卡 payload 应保留 subrace_id。");
                _test.Eq(member.body_size_category, new StringName("medium"), "合法建卡 payload 应从内容规则派生 body_size_category。");
            }
        }
        CleanupTestSession(gameSession);
    }

    private void TestSaveIndexVersionRequiresExactInt()
    {
        var serializer = new SaveSerializer();
        _test.True(serializer.IsSaveIndexIntValue(3), "save index version 应接受 int。");
        _test.False(serializer.IsSaveIndexFloatValue(3.0), "save index version 不应接受 float。");
        _test.False(serializer.IsSaveIndexStringValue("3"), "save index version 不应接受 string。");
        _test.False(serializer.IsSaveIndexBoolValue(true), "save index version 不应接受 bool。");
    }

    private void TestHalfElfGrowthSurvivesFreshSessionLoad()
    {
        foreach (StringName subraceId in new StringName[] { "high_half_elf", "wood_half_elf", "drow_half_elf" })
        {
            GameSession writer = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameSession reader = null;
            try
            {
                using GDictionary creation = BuildValidCreationIdentityPayload();
                creation["race_id"] = new StringName("half_elf");
                creation["subrace_id"] = subraceId;
                creation["origin_id"] = new StringName("");
                creation["versatility_pick"] = new StringName("");
                creation["age_years"] = 18;
                creation["biological_age_years"] = 18;
                creation["age_profile_id"] = new StringName("half_elf_age_profile");
                creation["natural_age_stage_id"] = new StringName("young_adult");
                creation["effective_age_stage_id"] = new StringName("young_adult");
                Error createError = (Error)writer.CreateNewSave(TestWorldConfig, "", "", creation);
                _test.Eq(createError, Error.Ok, $"{subraceId} 应能通过生产建档入口保存。");
                if (createError != Error.Ok)
                    continue;

                string saveId = writer.GetActiveSaveId();
                PartyState party = writer.GetPartyState();
                PartyMemberState member = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
                _test.True(member.SetRacialGrowth(member.racial_growth_profile_id, 19, 77),
                    "当前半精灵成长状态应可保存。");
                _test.Eq((Error)writer.SaveGameState(), Error.Ok, "半精灵成长状态应写入实际存档文件。");
                writer.Dispose();
                writer = null;

                reader = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
                Error loadError = (Error)reader.LoadSave(saveId);
                _test.Eq(loadError, Error.Ok, $"新会话应从磁盘加载 {subraceId} 的当前版本存档。");
                if (loadError != Error.Ok)
                    continue;
                PartyState restored = reader.GetPartyState();
                PartyMemberState loaded = restored.GetMemberState(restored.GetResolvedMainCharacterMemberId());
                _test.Eq(loaded.racial_growth_profile_id, new StringName($"{subraceId}_growth"),
                    "磁盘读档应保留半精灵分支成长身份。");
                _test.Eq(loaded.racial_growth_points, 19, "磁盘读档不得从年龄18重建或补发G。");
                _test.Eq(loaded.racial_growth_year_boundary_world_step, 77, "磁盘读档应保留成长年度游标。");
                _test.Eq(loaded.biological_age_years, 18, "独立G不得改写生理年龄。");
            }
            finally
            {
                CleanupTestSession(writer);
                CleanupTestSession(reader);
            }
        }
    }

    private void TestDwarfGrowthSurvivesFreshSessionLoad()
    {
        foreach (StringName subraceId in new StringName[] { "gold_dwarf", "shield_dwarf", "duergar" })
        {
            GameSession writer = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameSession reader = null;
            try
            {
                using GDictionary creation = BuildValidCreationIdentityPayload();
                creation["race_id"] = new StringName("dwarf");
                creation["subrace_id"] = subraceId;
                creation["origin_id"] = new StringName("");
                creation["versatility_pick"] = new StringName("");
                creation["age_years"] = 18;
                creation["biological_age_years"] = 18;
                creation["age_profile_id"] = new StringName("dwarf_age_profile");
                creation["natural_age_stage_id"] = new StringName("child");
                creation["effective_age_stage_id"] = new StringName("child");
                Error createError = (Error)writer.CreateNewSave(TestWorldConfig, "", "", creation);
                _test.Eq(createError, Error.Ok, $"{subraceId} 应能通过生产建档入口保存。");
                if (createError != Error.Ok)
                    continue;

                string saveId = writer.GetActiveSaveId();
                PartyState party = writer.GetPartyState();
                PartyMemberState member = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
                _test.True(member.SetRacialGrowth(member.racial_growth_profile_id, 49, 177),
                    "当前矮人成长状态应可保存。");
                _test.Eq((Error)writer.SaveGameState(), Error.Ok, "矮人成长状态应写入实际存档文件。");
                writer.Dispose();
                writer = null;

                reader = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
                Error loadError = (Error)reader.LoadSave(saveId);
                _test.Eq(loadError, Error.Ok, $"新会话应从磁盘加载 {subraceId} 的当前版本存档。");
                if (loadError != Error.Ok)
                    continue;
                PartyState restored = reader.GetPartyState();
                PartyMemberState loaded = restored.GetMemberState(restored.GetResolvedMainCharacterMemberId());
                _test.Eq(loaded.racial_growth_profile_id, new StringName($"{subraceId}_growth"),
                    "磁盘读档应保留矮人分支成长身份。");
                _test.Eq(loaded.racial_growth_points, 49, "磁盘读档不得从年龄18重建或补发矮人G。");
                _test.Eq(loaded.racial_growth_year_boundary_world_step, 177,
                    "磁盘读档应保留矮人成长年度游标。");
                _test.Eq(loaded.biological_age_years, 18, "独立矮人G不得改写生理年龄。");
            }
            finally
            {
                CleanupTestSession(writer);
                CleanupTestSession(reader);
            }
        }
    }

    private void TestTieflingIdentitySurvivesFreshSessionLoad()
    {
        foreach (StringName subraceId in new StringName[]
        {
            "asmodeus_tiefling", "mephistopheles_tiefling", "zariel_tiefling"
        })
        {
            GameSession writer = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameSession reader = null;
            try
            {
                using GDictionary creation = BuildValidCreationIdentityPayload();
                creation["race_id"] = new StringName("tiefling");
                creation["subrace_id"] = subraceId;
                creation["origin_id"] = new StringName("");
                creation["versatility_pick"] = new StringName("");
                creation["age_years"] = 18;
                creation["biological_age_years"] = 18;
                creation["age_profile_id"] = new StringName("tiefling_age_profile");
                creation["natural_age_stage_id"] = new StringName("adult");
                creation["effective_age_stage_id"] = new StringName("adult");
                Error createError = (Error)writer.CreateNewSave(TestWorldConfig, "", "", creation);
                _test.Eq(createError, Error.Ok, $"{subraceId} 应能通过生产建档入口保存。");
                if (createError != Error.Ok)
                    continue;

                string saveId = writer.GetActiveSaveId();
                PartyState party = writer.GetPartyState();
                PartyMemberState member = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
                _test.Eq(member.racial_growth_points, 18, "提夫林创建即完全成熟。");
                _test.True(member.SetRacialGrowth("tiefling_growth", 18, 277),
                    "提夫林共享成长身份与已满G状态应可保存。");
                member.SetCurrentHp(3);
                _test.Eq((Error)writer.SaveGameState(), Error.Ok, "提夫林身份应写入实际存档文件。");
                writer.Dispose();
                writer = null;

                reader = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
                Error loadError = (Error)reader.LoadSave(saveId);
                _test.Eq(loadError, Error.Ok, $"新会话应从磁盘加载 {subraceId} 的当前版本存档。");
                if (loadError != Error.Ok)
                    continue;
                PartyState restored = reader.GetPartyState();
                PartyMemberState loaded = restored.GetMemberState(restored.GetResolvedMainCharacterMemberId());
                _test.Eq(loaded.subrace_id, subraceId, "磁盘读档应保留提夫林分支。");
                _test.Eq(loaded.racial_growth_profile_id, new StringName("tiefling_growth"),
                    "三支提夫林应共用并保存同一成长身份。");
                _test.Eq(loaded.racial_growth_points, 18, "磁盘读档不得重复发放成熟属性或G。");
                _test.Eq(loaded.racial_growth_year_boundary_world_step, 277,
                    "磁盘读档应保留提夫林成长年度游标。");
                _test.Eq(loaded.biological_age_years, 18, "提夫林读档后生理年龄仍为18。");
                _test.Eq(loaded.natural_age_stage_id, new StringName("adult"),
                    "提夫林读档后应保持成年阶段。");
                _test.Eq(loaded.GetCurrentHp(), 3, "提夫林读档不得重新初始化出生生命或补满HP。");
            }
            finally
            {
                CleanupTestSession(writer);
                CleanupTestSession(reader);
            }
        }
    }

    private void TestDragonbornIdentitySurvivesFreshSessionLoad()
    {
        var branches = new (StringName SubraceId, StringName SkillId, StringName TraitId)[]
        {
            ("black_dragonborn", "dragon_breath_acid_line", "dragonborn_black_thick_scales"),
            ("blue_dragonborn", "dragon_breath_lightning_line", "dragonborn_blue_energy_reserve"),
            ("brass_dragonborn", "dragon_breath_fire_line", "dragonborn_brass_guarded_mind"),
            ("bronze_dragonborn", "dragon_breath_lightning_line", "dragonborn_bronze_steadfast_body"),
            ("copper_dragonborn", "dragon_breath_acid_line", "dragonborn_copper_agile_steps"),
            ("gold_dragonborn", "dragon_breath_fire_cone", "dragonborn_gold_draconic_composure"),
            ("green_dragonborn", "dragon_breath_poison_cone", "dragonborn_green_illusion_insight"),
            ("red_dragonborn", "dragon_breath_fire_cone", "dragonborn_red_burning_endurance"),
            ("silver_dragonborn", "dragon_breath_freeze_cone", "dragonborn_silver_frostscale_resilience"),
            ("white_dragonborn", "dragon_breath_freeze_cone", "dragonborn_white_tundra_hunter"),
        };

        foreach (var branch in branches)
        {
            GameSession writer = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameSession reader = null;
            try
            {
                using GDictionary creation = BuildValidCreationIdentityPayload();
                creation["race_id"] = new StringName("dragonborn");
                creation["subrace_id"] = branch.SubraceId;
                creation["origin_id"] = new StringName("");
                creation["versatility_pick"] = new StringName("");
                creation["age_years"] = 18;
                creation["biological_age_years"] = 18;
                creation["age_profile_id"] = new StringName("dragonborn_age_profile");
                creation["natural_age_stage_id"] = new StringName("adult");
                creation["effective_age_stage_id"] = new StringName("adult");
                Error createError = (Error)writer.CreateNewSave(TestWorldConfig, "", "", creation);
                _test.Eq(createError, Error.Ok, $"{branch.SubraceId} 应能通过正式建档入口保存。");
                if (createError != Error.Ok)
                    continue;

                string saveId = writer.GetActiveSaveId();
                PartyState party = writer.GetPartyState();
                PartyMemberState member = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
                _test.Eq(member.racial_growth_profile_id, new StringName("dragonborn_growth"),
                    $"{branch.SubraceId} 创建时应取得统一龙裔成长身份。");
                _test.Eq(member.racial_growth_points, 15,
                    $"{branch.SubraceId} 创建时应为G15/15完全成熟。");
                _test.True(member.SetRacialGrowth("dragonborn_growth", 15, 277),
                    $"{branch.SubraceId} 的已满G状态与年度游标应可保存。");

                UnitSkillProgress granted = member.progression.GetSkillProgress(branch.SkillId);
                AssertDragonbornSkillGrant(granted, branch);
                member.SetCurrentHp(3);
                member.progression.UnlockCombatResource("mp");
                member.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
                member.SetCurrentMp(7);
                _test.Eq((Error)writer.SaveGameState(), Error.Ok,
                    $"{branch.SubraceId} 身份应写入实际存档文件。");
                writer.Dispose();
                writer = null;

                reader = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
                Error loadError = (Error)reader.LoadSave(saveId);
                _test.Eq(loadError, Error.Ok,
                    $"新会话应从磁盘加载 {branch.SubraceId} 的当前版本存档。");
                if (loadError != Error.Ok)
                    continue;

                PartyState restored = reader.GetPartyState();
                PartyMemberState loaded = restored.GetMemberState(restored.GetResolvedMainCharacterMemberId());
                _test.Eq(loaded.race_id, new StringName("dragonborn"),
                    $"磁盘读档应保留 {branch.SubraceId} 的龙裔种族。");
                _test.Eq(loaded.subrace_id, branch.SubraceId,
                    $"磁盘读档应保留 {branch.SubraceId} 分支。");
                _test.Eq(loaded.racial_growth_profile_id, new StringName("dragonborn_growth"),
                    $"{branch.SubraceId} 读档后应保留统一成长身份。");
                _test.Eq(loaded.racial_growth_points, 15,
                    $"{branch.SubraceId} 读档不得重复发放成熟属性或G。");
                _test.Eq(loaded.racial_growth_year_boundary_world_step, 277,
                    $"{branch.SubraceId} 读档应保留成长年度游标。");
                _test.Eq(loaded.biological_age_years, 18,
                    $"{branch.SubraceId} 读档后生理年龄仍为18。");
                _test.Eq(loaded.natural_age_stage_id, new StringName("adult"),
                    $"{branch.SubraceId} 读档后应保持成年阶段。");
                _test.Eq(loaded.GetCurrentHp(), 3,
                    $"{branch.SubraceId} 读档不得重新初始化出生生命或补满HP。");
                _test.Eq(loaded.GetCurrentMp(), 7,
                    $"{branch.SubraceId} 读档不得按基础池或专长上限补满MP。");
                _test.True(loaded.progression.HasCombatResourceUnlocked("mp"),
                    $"{branch.SubraceId} 读档应保留已解锁的MP资源。");
                AssertDragonbornSkillGrant(loaded.progression.GetSkillProgress(branch.SkillId), branch);
                AssertDragonbornTraitProjection(restored, loaded, branch);
            }
            finally
            {
                CleanupTestSession(writer);
                CleanupTestSession(reader);
            }
        }
    }

    private void AssertDragonbornSkillGrant(
        UnitSkillProgress granted,
        (StringName SubraceId, StringName SkillId, StringName TraitId) branch
    )
    {
        _test.True(granted != null, $"{branch.SubraceId} 应恰好拥有正式龙息技能 {branch.SkillId}。");
        if (granted == null)
            return;
        _test.True(granted.is_learned, $"{branch.SkillId} 应保持已学会。");
        _test.Eq(granted.skill_level, 1, $"{branch.SkillId} 重读后不得重复授予并抬高等级。");
        _test.Eq(granted.granted_source_type,
            UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Subrace),
            $"{branch.SkillId} 应保留subrace授予来源。");
        _test.Eq(granted.granted_source_id, branch.SubraceId,
            $"{branch.SkillId} 应保留具体龙裔亚种来源。");
    }

    private void AssertDragonbornTraitProjection(
        PartyState party,
        PartyMemberState member,
        (StringName SubraceId, StringName SkillId, StringName TraitId) branch
    )
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        using var manager = new CharacterManagementModule();
        manager.setup(party, content.Skills, content.Professions, content.Achievements,
            content.Items, content.Quests, content.Traits, null, content.IdentityCatalog);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, content.Skills, item_defs: content.Items,
                trait_defs: content.Traits);
            // BuildAllyUnits owns the context wrapper through its local start scope.
            BattleUnitState unit = runtime._unit_factory.BuildAllyUnits(party, new GDictionary())
                .Single(candidate => candidate.source_member_id == member.member_id);
            IReadOnlyList<BattleEffectiveTraitInstanceReadView> instances =
                unit.GetEffectiveTraitsReadViewTyped().Instances;
            _test.Eq(instances.Count(instance => instance.TraitId == branch.TraitId), 1,
                $"{branch.SubraceId} 冷读后应恰好投影一份独立专长 {branch.TraitId}。");

            if (branch.SubraceId == (StringName)"blue_dragonborn")
            {
                IReadOnlyList<GameRuntimeCharacterInfoEntry> entries =
                    CharacterTraitDisplayText.BuildEntries(
                        instances,
                        unit.GetEquipmentView(),
                        content.IdentityCatalog,
                        id => content.Traits.TryGetValue(id, out TraitDefinition trait) ? trait : null,
                        id => content.Skills.TryGetValue(id, out SkillDefinition skill) ? skill : null,
                        id => content.Items.TryGetValue(id, out ItemDefinition item) ? item : null
                    );
                GameRuntimeCharacterInfoEntry energyReserve = entries.Single(entry => entry.Label == "蓄能");
                _test.True(energyReserve.Value.Contains("若已解锁 MP 池", StringComparison.Ordinal),
                    "蓝龙裔人物trait详情应准确说明蓄能只作用于已解锁MP池。");
                _test.True(energyReserve.Value.Contains("法力上限增加 10%", StringComparison.Ordinal),
                    "蓝龙裔人物trait详情应准确说明蓄能的MP上限增幅。");
                _test.True(energyReserve.Value.Contains("本能力不解锁 MP 池", StringComparison.Ordinal),
                    "蓝龙裔人物trait详情应明确蓄能本身不解锁MP池。");
            }
        }
        finally
        {
            runtime.dispose();
        }
    }

    private void TestWorldGenerationIdentityRequiresCurrentSaveSchema()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "world generation save schema 回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
                return;

            SaveSerializer serializer = gameSession._save_serializer;
            Dictionary<string, object> saveMeta = gameSession.CaptureActiveSaveMetaPlain();
            Dictionary<string, object> payload;
            using (GodotProjectionLease<GDictionary> payloadLease = BuildPayloadForSession(gameSession))
            {
                payload = RuntimePlainPayload.RestoreSaveDictionary(
                    payloadLease.Value,
                    "invalid-save-world-generation-schema.payload"
                );
            }

            _test.Eq(Convert.ToInt32(payload["version"]), SaveSchemaVersions.SaveVersion,
                "新存档必须写入当前身份与成长契约的版本。");
            _test.True(
                serializer.TryDecodePayload(
                    payload,
                    gameSession.GetWorldGenerationId(),
                    saveMeta,
                    out _
                ),
                "当前版本与 world_generation_id payload 应可解码。"
            );

            Dictionary<string, object> oldVersionPayload =
                RuntimePlainPayload.CloneDictionary(payload);
            oldVersionPayload["version"] = SaveSchemaVersions.SaveVersion - 1;
            _test.False(
                serializer.TryDecodePayload(
                    oldVersionPayload,
                    gameSession.GetWorldGenerationId(),
                    saveMeta,
                    out _
                ),
                "前一版本必须被精确版本门拒绝，不能隐式回填旧身份或成长状态。"
            );

            Dictionary<string, object> oldPathPayload =
                RuntimePlainPayload.CloneDictionary(payload);
            oldPathPayload.Remove("world_generation_id");
            oldPathPayload["generation_config_path"] = TestWorldConfig;
            _test.False(
                serializer.TryDecodePayload(
                    oldPathPayload,
                    gameSession.GetWorldGenerationId(),
                    saveMeta,
                    out _
                ),
                "旧 generation_config_path payload 必须被拒绝，不能作为 world_generation_id 别名。"
            );

            Dictionary<string, object> mixedIdentityPayload =
                RuntimePlainPayload.CloneDictionary(payload);
            mixedIdentityPayload["generation_config_path"] = TestWorldConfig;
            _test.False(
                serializer.TryDecodePayload(
                    mixedIdentityPayload,
                    gameSession.GetWorldGenerationId(),
                    saveMeta,
                    out _
                ),
                "同时含新旧 world identity 键的 payload 必须被精确字段门拒绝。"
            );

            Dictionary<string, object> unknownIdentityPayload =
                RuntimePlainPayload.CloneDictionary(payload);
            unknownIdentityPayload["future_world_identity"] = TestWorldConfig;
            _test.False(
                serializer.TryDecodePayload(
                    unknownIdentityPayload,
                    gameSession.GetWorldGenerationId(),
                    saveMeta,
                    out _
                ),
                "含未知 world identity 键的 payload 必须被精确字段门拒绝。"
            );

            Dictionary<string, object> oldPathMeta =
                RuntimePlainPayload.CloneDictionary(saveMeta);
            oldPathMeta.Remove("world_generation_id");
            oldPathMeta["generation_config_path"] = TestWorldConfig;
            _test.False(
                serializer.TryNormalizeSaveMetaPlain(oldPathMeta, out _),
                "旧 generation_config_path save meta 必须被精确字段门拒绝。"
            );

            Dictionary<string, object> emptyGenerationMeta =
                RuntimePlainPayload.CloneDictionary(saveMeta);
            emptyGenerationMeta["world_generation_id"] = "";
            _test.False(
                serializer.TryNormalizeSaveMetaPlain(emptyGenerationMeta, out _),
                "空 world_generation_id save meta 必须被拒绝。"
            );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private static GodotProjectionLease<GDictionary> BuildPayloadForSession(
        GameSession gameSession
    )
    {
        return gameSession._save_serializer.BuildSavePayloadLease(
            gameSession.GetActiveSaveId(),
            gameSession.GetWorldGenerationId(),
            gameSession.CaptureActiveSaveMetaPlain(),
            gameSession.CaptureWorldDataPlain(),
            gameSession.GetPlayerCoord(),
            gameSession.GetPlayerFactionId(),
            gameSession.GetPartyState(),
            (int)Time.GetUnixTimeFromSystem()
        );
    }

    private static Error OverwriteActiveSavePayload(
        GameSession gameSession,
        GodotProjectionLease<GDictionary> payload
    )
    {
        string savePath = gameSession.GetActiveSavePath();
        if (string.IsNullOrEmpty(savePath))
            return Error.InvalidParameter;
        return (Error)FileIOCoordinator.WriteCompressedVariantAtomically(
            savePath,
            payload,
            (int)SaveCompressionMode,
            "test.invalid_save",
            "invalid save fixture"
        );
    }

    private static GDictionary BuildBadCreationIdentityPayload()
    {
        GDictionary payload = BuildValidCreationIdentityPayload();
        payload["subrace_id"] = new StringName("red_dragonborn");
        payload["body_size"] = 2;
        payload["body_size_category"] = new StringName("medium");
        return payload;
    }

    private static GDictionary BuildValidCreationIdentityPayload()
    {
        return new GDictionary
        {
            ["display_name"] = "Identity Gate Hero",
            ["reroll_count"] = 0,
            ["strength"] = 10,
            ["agility"] = 10,
            ["constitution"] = 10,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
            ["race_id"] = new StringName("human"),
            ["subrace_id"] = new StringName("common_human"),
            ["age_years"] = 24,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = new StringName("human_age_profile"),
            ["natural_age_stage_id"] = new StringName("adult"),
            ["effective_age_stage_id"] = new StringName("adult"),
            ["effective_age_stage_source_type"] = new StringName(""),
            ["effective_age_stage_source_id"] = new StringName(""),
            ["body_size"] = 99,
            ["body_size_category"] = new StringName("boss"),
            ["versatility_pick"] = new StringName("strength"),
            ["origin_id"] = new StringName("human_freeman"),
            ["active_stage_advancement_modifier_ids"] = new Godot.Collections.Array<StringName>(),
            ["bloodline_id"] = new StringName(""),
            ["bloodline_stage_id"] = new StringName(""),
            ["ascension_id"] = new StringName(""),
            ["ascension_stage_id"] = new StringName(""),
            ["ascension_started_at_world_step"] = -1,
            ["original_race_id_before_ascension"] = new StringName(""),
            ["biological_age_years"] = 24,
            ["astral_memory_years"] = 0,
        };
    }

    private static void CleanupTestSession(GameSession gameSession)
    {
        if (gameSession == null)
            return;
        gameSession.ClearPersistedGame();
        gameSession.Dispose();
    }

    private static void RemoveUserFileIfExists(string path)
    {
        if (FileAccess.FileExists(path))
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
    }

    private static bool HasSaveId(
        IReadOnlyList<Dictionary<string, object>> entries,
        string expectedSaveId
    )
    {
        if (entries == null)
            return false;
        foreach (IReadOnlyDictionary<string, object> entry in entries)
        {
            if (
                entry != null
                && entry.TryGetValue("save_id", out object saveId)
                && string.Equals(saveId as string, expectedSaveId, System.StringComparison.Ordinal)
            )
            {
                return true;
            }
        }
        return false;
    }

    private static Dictionary<string, object> PlainDictionary(
        IReadOnlyDictionary<string, object> values,
        string key
    )
    {
        return values != null
            && values.TryGetValue(key, out object value)
            && value is Dictionary<string, object> dictionary
            ? dictionary
            : new Dictionary<string, object>(System.StringComparer.Ordinal);
    }
}
