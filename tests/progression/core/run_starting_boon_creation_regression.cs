using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_starting_boon_creation_regression : LifecycleTestSceneTree
{
    private const string WorldGenerationId = "test";
    private const string RandomStartingSkillId = "mage_arcane_missile";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestNonUiAndMissingRerollUseConfiguredBirthLuck();
        TestNonHumanMainCharacterReceivesNoStartingBoon();
        TestEveryProductionRewardThroughNewGameAndReload();
        TestUnknownBoonReceiptRejectsLoadWithoutReplacingRuntime();
        TestFacadeBoundDailyGrowthRestoresStartingBoonAura();
        TestPersistFailureRetryKeepsOneDrawAndOneReward();
        TestLoadoutPreparationRetryKeepsOneDrawAndOneReward();

        RequestTestExit(_test.Finish("Starting boon creation regression"));
    }

    private void TestNonUiAndMissingRerollUseConfiguredBirthLuck()
    {
        foreach (bool useNonemptyPayload in new[] { false, true })
        {
            GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
                useNonemptyPayload ? "StartingBoonMissingReroll" : "StartingBoonNoUi"
            );
            try
            {
                session.ClearPersistedGame();
                session.SetRandomStartingSkillSelectorForTests(_ => RandomStartingSkillId);
                bool sawOnlyFortunate = false;
                session.SetStartingBoonSelectorForTests(
                    candidates =>
                    {
                        sawOnlyFortunate = candidates.All(
                            candidate => candidate.TierId == StartingBoonRules.FortunateTierId
                        );
                        return candidates.Single(
                            candidate => candidate.Id == "human_veterans_lesson"
                        );
                    }
                );
                Error createError;
                if (useNonemptyPayload)
                {
                    using Godot.Collections.Dictionary payload =
                        BuildHumanPayloadWithoutReroll();
                    createError = (Error)session.CreateNewSave(
                        WorldGenerationId,
                        "",
                        "",
                        payload
                    );
                }
                else
                {
                    createError = (Error)session.CreateNewSave(WorldGenerationId);
                }
                _test.Eq(
                    createError,
                    Error.Ok,
                    useNonemptyPayload
                        ? "非空建卡 payload 缺少 reroll_count 时应沿用配置出生幸运。"
                        : "无 UI 默认建档应使用配置出生幸运。"
                );
                _test.True(sawOnlyFortunate, "出生幸运0只能进入 fortunate 奇遇池。");
                PartyMemberState main = MainMember(session.GetPartyState());
                _test.Eq(main?.GetHiddenLuckAtBirth() ?? 99, 0, "默认出生幸运应保持0。");
                _test.Eq(
                    main?.StartingBoon?.TierId ?? new StringName(),
                    StartingBoonRules.FortunateTierId,
                    "默认建档回执应记录 fortunate 档。"
                );
            }
            finally
            {
                Cleanup(session);
            }
        }
    }

    private void TestNonHumanMainCharacterReceivesNoStartingBoon()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
            "StartingBoonNonHuman"
        );
        try
        {
            session.ClearPersistedGame();
            session.SetRandomStartingSkillSelectorForTests(_ => RandomStartingSkillId);
            int selectorCalls = 0;
            session.SetStartingBoonSelectorForTests(
                candidates =>
                {
                    selectorCalls++;
                    return candidates[0];
                }
            );
            CharacterCreationDraft draft = BuildDwarfDraft();
            var submission = new SealedNewGameSubmission();
            Error createError = (Error)session.CreateNewSaveFromDraft(
                WorldGenerationId,
                "",
                "",
                draft,
                submission
            );
            _test.Eq(createError, Error.Ok, "合法黄金矮人建档应成功。");
            _test.Eq(selectorCalls, 0, "非人类没有候选时不得调用奇遇选择器。");
            PartyMemberState main = MainMember(session.GetPartyState());
            _test.Eq(main?.race_id ?? new StringName(), new StringName("dwarf"), "主角应为矮人。");
            _test.True(main?.StartingBoon == null, "非人类主角不得获得人类开局奇遇回执。");
            _test.True(submission.Receipt == null && submission.Boon == null, "非人类 submission 不得封存人类奖励。");
        }
        finally
        {
            Cleanup(session);
        }
    }

    private void TestEveryProductionRewardThroughNewGameAndReload()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        _test.Eq(snapshot.StartingBoons.Count, 15, "集成回归应覆盖十五项正式人类开局奇遇。");

        foreach (
            StartingBoonDefinition definition in snapshot.StartingBoons.Values.OrderBy(
                value => value.Id.ToString(),
                StringComparer.Ordinal
            )
        )
        {
            TestOneReward(snapshot, definition);
        }
    }

    private void TestOneReward(ContentSnapshot snapshot, StartingBoonDefinition definition)
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
            $"StartingBoon_{definition.Id}"
        );
        try
        {
            session.ClearPersistedGame();
            session.SetRandomStartingSkillSelectorForTests(_ => RandomStartingSkillId);
            int selectorCalls = 0;
            session.SetStartingBoonSelectorForTests(
                candidates =>
                {
                    selectorCalls++;
                    return candidates.Single(candidate => candidate.Id == definition.Id);
                }
            );
            int expectedLuck = LuckForTier(definition.TierId);
            CharacterCreationDraft draft = BuildDraft(expectedLuck, definition.Id.ToString());
            var submission = new SealedNewGameSubmission();

            Error createError = (Error)session.CreateNewSaveFromDraft(
                WorldGenerationId,
                "",
                "",
                draft,
                submission
            );
            _test.Eq(createError, Error.Ok, $"{definition.Id} 应能经正式建档流程授予。");
            _test.Eq(selectorCalls, 1, $"{definition.Id} 只能抽取一次。");
            if (createError != Error.Ok)
                return;

            PartyState party = session.GetPartyState();
            PartyMemberState main = MainMember(party);
            _test.True(main != null, $"{definition.Id} 建档后应存在主角。");
            if (main == null)
                return;

            AssertReceipt(party, main, definition, expectedLuck);
            AssertReward(snapshot, session, party, main, definition);

            string drawId = main.StartingBoon.DrawId;
            int rewardCountBeforeReload = CountRewardCopies(session, party, definition);
            int persistedGold = Math.Max(party.GetGold() - 1, 0);
            party.SetGold(persistedGold);
            int persistedAura = Math.Max(main.current_aura - 1, 0);
            main.SetCurrentAura(persistedAura);
            _test.Eq((Error)session.SetPartyState(party), Error.Ok, $"{definition.Id} 变更应可暂存。");
            _test.Eq(
                (Error)session.CommitRuntimeState("starting_boon_reload_regression"),
                Error.Ok,
                $"{definition.Id} 变更应可持久化。"
            );
            string saveId = session.GetActiveSaveId();
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok, $"{definition.Id} 应可读回。");

            PartyState reloadedParty = session.GetPartyState();
            PartyMemberState reloadedMain = MainMember(reloadedParty);
            _test.Eq(
                reloadedMain?.StartingBoon?.DrawId ?? "",
                drawId,
                $"{definition.Id} 读档应保留同一回执。"
            );
            _test.Eq(reloadedParty.GetGold(), persistedGold, $"{definition.Id} 读档不得重发金币。");
            _test.Eq(
                reloadedMain?.current_aura ?? -1,
                persistedAura,
                $"{definition.Id} 读档不得补满斗气。"
            );
            _test.Eq(
                CountRewardCopies(session, reloadedParty, definition),
                rewardCountBeforeReload,
                $"{definition.Id} 读档不得补发奖励。"
            );
        }
        finally
        {
            Cleanup(session);
        }
    }

    private void AssertReceipt(
        PartyState party,
        PartyMemberState main,
        StartingBoonDefinition definition,
        int expectedLuck
    )
    {
        int receiptCount = party.GetMemberStates().Count(member => member?.StartingBoon != null);
        _test.Eq(receiptCount, 1, $"{definition.Id} 全队只能有一份开局奇遇回执。");
        _test.Eq(main.GetHiddenLuckAtBirth(), expectedLuck, $"{definition.Id} 应烘焙正确出生幸运。");
        _test.Eq(main.StartingBoon?.BoonId ?? new StringName(), definition.Id, $"{definition.Id} 回执奖励 ID。" );
        _test.Eq(main.StartingBoon?.TierId ?? new StringName(), definition.TierId, $"{definition.Id} 回执档位。" );
        _test.Eq(main.StartingBoon?.BirthLuckAtDraw ?? 99, expectedLuck, $"{definition.Id} 回执幸运。" );
    }

    private void AssertReward(
        ContentSnapshot snapshot,
        GameSession session,
        PartyState party,
        PartyMemberState main,
        StartingBoonDefinition definition
    )
    {
        switch (definition.RewardKind)
        {
            case StartingBoonRewardKind.Trait:
                _test.Eq(
                    main.trait_instances.Count(trait => trait?.trait_id == definition.RewardId),
                    1,
                    $"{definition.Id} 应授予一份人物 trait。"
                );
                AssertTraitEffect(snapshot, party, main.member_id, definition.RewardId);
                break;
            case StartingBoonRewardKind.Skill:
                UnitSkillProgress skill = main.progression.GetSkillProgress(definition.RewardId);
                _test.True(skill?.is_learned == true, $"{definition.Id} 应实际学会奖励技能。");
                if (skill != null)
                {
                    _test.Eq(skill.skill_level, 0, $"{definition.Id} 奖励技能应为0级。");
                    _test.False(skill.is_core, $"{definition.Id} 奖励技能不得预置为核心。");
                    _test.Eq(skill.current_mastery, 0, $"{definition.Id} 不应预置当前熟练度。");
                    _test.Eq(skill.total_mastery_earned, 0, $"{definition.Id} 不应伪造历史熟练度。");
                }
                UnitSkillProgress random = main.progression.GetSkillProgress(RandomStartingSkillId);
                _test.True(random?.is_learned == true, $"{definition.Id} 应保留独立随机书技能。");
                _test.True(definition.RewardId != RandomStartingSkillId, $"{definition.Id} 奖励技能应与随机书不同。");
                if (definition.InitialAura > 0)
                {
                    _test.Eq(
                        main.progression.unit_base_attributes.GetAttributeValue("aura_max"),
                        definition.InitialAura,
                        $"{definition.Id} 应建立配置斗气上限。"
                    );
                    _test.Eq(main.current_aura, definition.InitialAura, $"{definition.Id} 初始斗气应填满。");
                    _test.Eq(
                        main.equipment_state.GetEquippedItemId("main_hand"),
                        new StringName("oak_quarterstaff"),
                        $"{definition.Id} 备用短匕不得覆盖随机技能主武器。"
                    );
                    _test.Eq(
                        CountItemInstances(session, party, "iron_dagger"),
                        1,
                        $"{definition.Id} 应仅追加一把备用铁匕首。"
                    );
                }
                break;
            case StartingBoonRewardKind.Equipment:
                _test.Eq(
                    CountItemInstances(session, party, definition.RewardId),
                    1,
                    $"{definition.Id} 奖励装备连同世界唯一 reserve 总量只能为1。"
                );
                break;
            case StartingBoonRewardKind.Gold:
                _test.Eq(
                    party.GetGold(),
                    snapshot.GameplayConfiguration.NewGameParty.Gold + definition.Amount,
                    $"{definition.Id} 应只增加配置金币。"
                );
                break;
        }
    }

    private void AssertTraitEffect(
        ContentSnapshot snapshot,
        PartyState party,
        StringName memberId,
        StringName traitId
    )
    {
        (StringName attributeId, int expectedDelta) = traitId.ToString() switch
        {
            "human_brush_with_death_trait" => (new StringName("hp_max"), 6),
            "human_veterans_lesson_trait" => (new StringName("attack_bonus"), 1),
            "human_wilderness_guide_trait" =>
                (new StringName("move_point_capacity_bonus"), 1),
            "human_elusive_footwork_trait" => (new StringName("dodge_bonus"), 1),
            _ => (new StringName(), 0),
        };
        _test.True(attributeId != "", $"{traitId} 应有集成回归目标属性。");
        PartyState withoutTrait = party.DuplicateState();
        withoutTrait.GetMemberState(memberId).trait_instances.RemoveAll(
            trait => trait?.trait_id == traitId
        );
        int withValue = BuildAttributes(snapshot, party, memberId).GetValue(attributeId);
        int withoutValue = BuildAttributes(snapshot, withoutTrait, memberId).GetValue(attributeId);
        _test.Eq(withValue - withoutValue, expectedDelta, $"{traitId} 应进入真实属性聚合。");
    }

    private static AttributeSnapshot BuildAttributes(
        ContentSnapshot snapshot,
        PartyState party,
        StringName memberId
    )
    {
        using var manager = new CharacterManagementModule();
        manager.setup(
            party,
            snapshot.Skills,
            snapshot.Professions,
            snapshot.Achievements,
            snapshot.Items,
            snapshot.Quests,
            snapshot.Traits,
            null,
            snapshot.IdentityCatalog,
            snapshot.GearSets
        );
        return manager.GetMemberAttributeSnapshot(memberId);
    }

    private void TestPersistFailureRetryKeepsOneDrawAndOneReward()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
            "StartingBoonPersistRetry"
        );
        try
        {
            session.ClearPersistedGame();
            session.SetRandomStartingSkillSelectorForTests(_ => RandomStartingSkillId);
            int selectorCalls = 0;
            session.SetStartingBoonSelectorForTests(
                candidates =>
                {
                    selectorCalls++;
                    return candidates.Single(candidate => candidate.Id == "human_roadside_payment");
                }
            );
            CharacterCreationDraft draft = BuildDraft(-2, "persist_retry");
            var submission = new SealedNewGameSubmission();
            session.SetNewGamePersistFailureForTests(true);
            Error first = (Error)session.CreateNewSaveFromDraft(
                WorldGenerationId, "", "", draft, submission);
            _test.Eq(first, Error.CantCreate, "最终持久化故障应失败。");
            _test.False(session.HasActiveWorld(), "持久化失败应回滚活动世界。");
            string drawId = submission.Receipt?.DrawId ?? "";
            _test.True(drawId.Length > 0, "持久化失败后 submission 应保留已封存回执。");
            _test.Eq((Error)session.CreateNewSaveFromDraft(
                WorldGenerationId, "", "", draft, new SealedNewGameSubmission()),
                Error.AlreadyExists, "已封存草稿不能换一个提交对象重新抽奖。");

            session.SetNewGamePersistFailureForTests(false);
            Error retry = (Error)session.CreateNewSaveFromDraft(
                WorldGenerationId, "", "", draft, submission);
            _test.Eq(retry, Error.Ok, "清除持久化故障后同 submission 应可重试。");
            _test.Eq(selectorCalls, 1, "持久化重试不得再次抽取奇遇。");
            PartyState party = session.GetPartyState();
            _test.Eq(MainMember(party)?.StartingBoon?.DrawId ?? "", drawId, "重试应复用同一回执。");
            AssertSingleGoldReward(session, party);
            _test.Eq((Error)session.CreateNewSaveFromDraft(
                WorldGenerationId, "", "", BuildDraft(-2, "different_draft"), submission),
                Error.InvalidParameter, "封存提交不能接收另一个草稿。");
            _test.Eq((Error)session.CreateNewSaveFromDraft(
                WorldGenerationId, "", "", draft, new SealedNewGameSubmission()),
                Error.AlreadyExists, "已消费草稿不能被包装为一次新建档。");
            _test.Eq(selectorCalls, 1, "拒绝跨草稿或重建提交时不消耗新抽奖。");
        }
        finally
        {
            Cleanup(session);
        }
    }

    private void TestUnknownBoonReceiptRejectsLoadWithoutReplacingRuntime()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
            "StartingBoonUnknownReceipt"
        );
        try
        {
            session.ClearPersistedGame();
            session.SetRandomStartingSkillSelectorForTests(_ => RandomStartingSkillId);
            session.SetStartingBoonSelectorForTests(
                candidates => candidates.Single(
                    candidate => candidate.Id == "human_veterans_lesson"
                )
            );
            var submission = new SealedNewGameSubmission();
            Error createError = (Error)session.CreateNewSaveFromDraft(
                WorldGenerationId,
                "",
                "",
                BuildDraft(0, "unknown_receipt"),
                submission
            );
            _test.Eq(createError, Error.Ok, "未知回执回归前置：建档应成功。");
            if (createError != Error.Ok)
                return;

            PartyState party = session.GetPartyState();
            PartyMemberState main = MainMember(party);
            StartingBoonReceipt original = main?.StartingBoon;
            _test.True(original != null, "未知回执回归前置：主角应有正式回执。");
            if (main == null || original == null)
                return;

            var unknownReceipt = new StartingBoonReceipt(
                original.DrawId,
                original.TierId,
                "missing_starting_boon",
                original.BirthLuckAtDraw
            );
            main.StartingBoon = unknownReceipt;
            int persistedGold = party.GetGold();
            _test.Eq((Error)session.SetPartyState(party), Error.Ok, "结构合法的未知回执应能进入存档快照。");
            _test.Eq(
                (Error)session.CommitRuntimeState("starting_boon_unknown_receipt"),
                Error.Ok,
                "结构合法的未知回执应能写入存档，交由读档内容校验拒绝。"
            );

            string activeSaveId = session.GetActiveSaveId();
            int runtimeOnlyGold = persistedGold + 13;
            party.SetGold(runtimeOnlyGold);
            main.StartingBoon = new StartingBoonReceipt(
                original.DrawId,
                original.TierId,
                "runtime_only_starting_boon",
                original.BirthLuckAtDraw
            );
            Error loadError = (Error)session.LoadSave(activeSaveId);
            _test.Eq(loadError, Error.InvalidData, "引用不存在 BoonId 的存档应拒绝加载。");
            _test.True(session.HasActiveWorld(), "未知 BoonId 加载失败后应保留当前活动世界。");
            _test.Eq(session.GetActiveSaveId(), activeSaveId, "未知 BoonId 加载失败后应保留当前存档槽位。");
            PartyMemberState restoredMain = MainMember(session.GetPartyState());
            _test.Eq(
                session.GetPartyState().GetGold(),
                runtimeOnlyGold,
                "未知 BoonId 加载失败后应恢复加载前的未持久化运行时状态。"
            );
            _test.Eq(
                restoredMain?.StartingBoon?.BoonId ?? new StringName(),
                new StringName("runtime_only_starting_boon"),
                "未知 BoonId 加载失败不得用待加载存档替换当前运行时回执。"
            );
        }
        finally
        {
            Cleanup(session);
        }
    }

    private void TestFacadeBoundDailyGrowthRestoresStartingBoonAura()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
            "StartingBoonDailyAura"
        );
        try
        {
            session.ClearPersistedGame();
            session.SetRandomStartingSkillSelectorForTests(_ => RandomStartingSkillId);
            session.SetStartingBoonSelectorForTests(
                candidates => candidates.Single(
                    candidate => candidate.Id == "human_star_blade_legacy"
                )
            );
            var submission = new SealedNewGameSubmission();
            Error createError = (Error)session.CreateNewSaveFromDraft(
                WorldGenerationId,
                "",
                "",
                BuildDraft(1, "daily_aura"),
                submission
            );
            _test.Eq(createError, Error.Ok, "每日斗气回归前置：星刃遗授建档应成功。");
            if (createError != Error.Ok)
                return;

            using var runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            PartyMemberState main = MainMember(runtime.GetPartyState());
            _test.True(main != null, "正式 facade 绑定后应能取得主角。");
            if (main == null)
                return;
            _test.Eq(main.current_aura, 65, "星刃遗授应以65斗气开始。");

            main.SetCurrentAura(0);
            CharacterManagementModule.DailyPracticeGrowthResult result =
                runtime._character_management.ApplyDailyPracticeGrowthTyped(1);
            _test.True(result.Applied, "正式 facade 配置的世界日成长应记录斗气恢复。");
            _test.Eq(result.DaysElapsed, 1, "世界日成长应记录一天。");
            Godot.Collections.Array<StringName> changedMemberIds =
                result.ChangedMemberIds;
            _test.True(
                changedMemberIds.Contains(main.member_id),
                "斗气恢复应把主角列入日成长变更成员。"
            );
            _test.Eq(main.current_aura, 65, "星刃遗授应经正式日成长入口恢复65斗气并封顶。");
        }
        finally
        {
            Cleanup(session);
        }
    }

    private void TestLoadoutPreparationRetryKeepsOneDrawAndOneReward()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
            "StartingBoonPrepareRetry"
        );
        try
        {
            session.ClearPersistedGame();
            int selectorCalls = 0;
            session.SetStartingBoonSelectorForTests(
                candidates =>
                {
                    selectorCalls++;
                    return candidates.Single(candidate => candidate.Id == "human_roadside_payment");
                }
            );
            session.SetRandomStartingSkillCandidateFilterForTests(_ => false);
            CharacterCreationDraft draft = BuildDraft(-2, "prepare_retry");
            var submission = new SealedNewGameSubmission();
            Error first = (Error)session.CreateNewSaveFromDraft(
                WorldGenerationId, "", "", draft, submission);
            _test.Eq(first, Error.InvalidData, "无随机技能候选应在首次持久化前失败。");
            _test.Eq(session.persist_game_state_attempt_count, 0, "准备失败不得尝试持久化。");
            string drawId = submission.Receipt?.DrawId ?? "";
            _test.True(drawId.Length > 0, "准备失败后 submission 应保留回执。");

            session.SetRandomStartingSkillCandidateFilterForTests(null);
            session.SetRandomStartingSkillSelectorForTests(_ => RandomStartingSkillId);
            Error retry = (Error)session.CreateNewSaveFromDraft(
                WorldGenerationId, "", "", draft, submission);
            _test.Eq(retry, Error.Ok, "恢复候选后同 submission 应可重试。");
            _test.Eq(selectorCalls, 1, "准备失败重试不得再次抽取奇遇。");
            PartyState party = session.GetPartyState();
            _test.Eq(MainMember(party)?.StartingBoon?.DrawId ?? "", drawId, "准备重试应复用回执。");
            AssertSingleGoldReward(session, party);
        }
        finally
        {
            Cleanup(session);
        }
    }

    private void AssertSingleGoldReward(GameSession session, PartyState party)
    {
        StartingBoonDefinition gold = session.GetStartingBoonDefinitionsTyped()["human_roadside_payment"];
        int baseGold = GameSessionTestFactory.GetProcessSnapshot()
            .GameplayConfiguration.NewGameParty.Gold;
        _test.Eq(party.GetGold(), baseGold + gold.Amount, "重试后金币奇遇只能发放一次。");
        _test.Eq(
            party.GetMemberStates().Count(member => member?.StartingBoon != null),
            1,
            "重试后全队只能有一份回执。"
        );
    }

    private static CharacterCreationDraft BuildDraft(int expectedLuck, string suffix)
    {
        int rerollCount = expectedLuck switch
        {
            2 => 0,
            1 => 1,
            0 => 10,
            -1 => 100,
            -2 => 1000,
            _ => throw new ArgumentOutOfRangeException(nameof(expectedLuck)),
        };
        var draft = new CharacterCreationDraft();
        draft.Update(
            $"Boon {suffix}",
            rerollCount,
            true,
            new Dictionary<string, int>
            {
                ["strength"] = 10,
                ["agility"] = 10,
                ["constitution"] = 10,
                ["perception"] = 10,
                ["intelligence"] = 10,
                ["willpower"] = 10,
            },
            "human",
            "common_human",
            "human_freeman",
            24,
            "adult",
            "strength",
            CharacterCreationDraft.CreationPhase.IdentityOptions
        );
        return draft;
    }

    private static CharacterCreationDraft BuildDwarfDraft()
    {
        var draft = new CharacterCreationDraft();
        draft.Update(
            "Dwarf Boon Exclusion",
            10,
            true,
            RawAttributesAtTen(),
            "dwarf",
            "gold_dwarf",
            "",
            18,
            "child",
            "",
            CharacterCreationDraft.CreationPhase.IdentityOptions
        );
        return draft;
    }

    private static Godot.Collections.Dictionary BuildHumanPayloadWithoutReroll()
    {
        return new Godot.Collections.Dictionary
        {
            ["display_name"] = "Missing Reroll Human",
            ["strength"] = 10,
            ["agility"] = 10,
            ["constitution"] = 10,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
            ["race_id"] = new StringName("human"),
            ["subrace_id"] = new StringName("common_human"),
            ["origin_id"] = new StringName("human_freeman"),
            ["age_years"] = 24,
            ["versatility_pick"] = new StringName("strength"),
        };
    }

    private static IReadOnlyDictionary<string, int> RawAttributesAtTen() =>
        new Dictionary<string, int>
        {
            ["strength"] = 10,
            ["agility"] = 10,
            ["constitution"] = 10,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
        };

    private static int LuckForTier(StringName tierId) => tierId.ToString() switch
    {
        "legendary" => 2,
        "extraordinary" => 1,
        "fortunate" => 0,
        "turning_point" => -1,
        "ordinary" => -2,
        _ => throw new InvalidOperationException($"Unknown starting boon tier: {tierId}"),
    };

    private static PartyMemberState MainMember(PartyState party) =>
        party?.GetMemberState(party.GetResolvedMainCharacterMemberId());

    private int CountRewardCopies(
        GameSession session,
        PartyState party,
        StartingBoonDefinition definition
    ) => definition.RewardKind switch
    {
        StartingBoonRewardKind.Trait => MainMember(party)?.trait_instances.Count(
            trait => trait?.trait_id == definition.RewardId) ?? 0,
        StartingBoonRewardKind.Skill =>
            MainMember(party)?.progression?.GetSkillProgress(definition.RewardId)?.is_learned == true
                ? 1
                : 0,
        StartingBoonRewardKind.Equipment => CountItemInstances(session, party, definition.RewardId),
        StartingBoonRewardKind.Gold => 1,
        _ => 0,
    };

    private static int CountItemInstances(GameSession session, PartyState party, StringName itemId)
    {
        var instanceIds = new HashSet<StringName>();
        foreach (PartyMemberState member in party?.GetMemberStates() ?? new List<PartyMemberState>())
        {
            foreach (StringName slotId in member?.equipment_state?.GetEntrySlotIdsTyped()
                ?? Array.Empty<StringName>())
            {
                EquipmentInstanceState instance = member.equipment_state.GetEquippedInstance(slotId);
                if (instance?.item_id == itemId)
                    instanceIds.Add(instance.instance_id);
            }
        }
        foreach (EquipmentInstanceState instance in party?.warehouse_state?.equipment_instances
            ?? new List<EquipmentInstanceState>())
        {
            if (instance?.item_id == itemId)
                instanceIds.Add(instance.instance_id);
        }
        using GodotProjectionLease<Godot.Collections.Dictionary> worldLease =
            session.GetWorldDataLease();
        WorldUniqueEquipmentPoolState pool = WorldRuntimeData.FromDictionary(
            worldLease.Value
        )?.UniqueEquipmentPool;
        foreach (EquipmentInstanceState instance in pool?.SnapshotInstances()
            ?? Array.Empty<EquipmentInstanceState>())
        {
            if (instance?.item_id == itemId)
                instanceIds.Add(instance.instance_id);
        }
        return instanceIds.Count;
    }

    private static void Cleanup(GameSession session)
    {
        if (session == null)
            return;
        session.SetNewGamePersistFailureForTests(false);
        session.UnloadActiveWorld();
        session.ClearPersistedGame();
        session.Dispose();
    }
}
