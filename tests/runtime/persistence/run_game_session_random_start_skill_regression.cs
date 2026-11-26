using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_game_session_random_start_skill_regression : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestStartingEquipmentMatchesSelectedRandomSkillThroughCreateNewSave();
        TestStartingBodyArmorPersistsAndAddsArmorClass();
        TestMpStartingSkillGrantsBasicMeditationAndStandardManaSeed();
        TestAuraStartingSkillBindsCultivationAndSurvivesReload();
        TestFrostBoltRandomStartTierAndAffordableLevelCost();
        TestBoneChillRandomStartTierAndAffordableLevelCost();
        TestRandomStartCandidatesRespectStandardManaSeed();
        TestRandomStartCandidatesRespectFinalActionPoints();
        TestNoEligibleRandomStartCandidateFailsBeforePersistence();

        RequestTestExit(_test.Finish("GameSession random start skill regression"));
    }

    private void TestStartingEquipmentMatchesSelectedRandomSkillThroughCreateNewSave()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            gameSession.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "随机起始装备回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
                return;

            PartyState partyState = gameSession.GetPartyState();
            PartyMemberState memberState = partyState?.GetMemberState(
                partyState.GetResolvedMainCharacterMemberId()
            );
            _test.True(memberState != null, "随机起始装备回归前置：应能取得新建主角。");
            if (memberState == null)
                return;

            _test.Eq(
                memberState.progression.GetSortedProfessionIdsTyped().Count,
                0,
                "默认角色不应预置任何职业进度。"
            );
            UnitSkillProgress starterSkillProgress = memberState.progression.GetSkillProgress(
                "warrior_heavy_strike"
            );
            _test.True(starterSkillProgress != null, "默认角色仍应保留初始重击技能。");
            if (starterSkillProgress != null)
            {
                _test.False(starterSkillProgress.is_core, "无职业角色的初始重击不应预置为职业核心技能。");
                _test.Eq(
                    starterSkillProgress.assigned_profession_id,
                    new StringName(),
                    "无职业角色的初始重击不应绑定战士职业。"
                );
                _test.Eq(
                    starterSkillProgress.granted_source_type,
                    UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Player),
                    "无职业角色的初始重击应记录为角色创建授予，而不是职业授予。"
                );
            }

            const string SelectedSkillId = "mage_arcane_missile";
            IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions = gameSession
                .GetContentCatalogTyped()
                .GetSkillDefinitionsTyped();
            SkillDefinition randomSkillDefinition = skillDefinitions[SelectedSkillId];
            UnitSkillProgress randomSkillProgress =
                memberState.progression.GetSkillProgress(SelectedSkillId);
            _test.True(
                randomSkillProgress != null && randomSkillProgress.is_learned,
                "随机起始技能应写入主角成长数据。"
            );
            if (randomSkillDefinition == null || randomSkillProgress == null)
                return;

            var learnedBookSkillIds = new List<StringName>();
            foreach (StringName skillId in memberState.progression.GetSortedSkillIdsTyped())
            {
                UnitSkillProgress progress = memberState.progression.GetSkillProgress(skillId);
                if (progress == null || !progress.is_learned)
                    continue;
                if (
                    skillDefinitions.TryGetValue(skillId, out SkillDefinition definition)
                    && definition?.LearnSourceKind == SkillLearnSourceKind.Book
                    && progress.granted_source_type
                        == UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Player)
                    && progress.granted_source_id == ""
                )
                {
                    learnedBookSkillIds.Add(skillId);
                }
            }
            _test.Eq(
                learnedBookSkillIds.Count,
                1,
                "CreateNewSave 应只授予 selector 选中的一个书籍来源技能。"
            );
            if (learnedBookSkillIds.Count == 1)
            {
                _test.Eq(
                    learnedBookSkillIds[0],
                    new StringName(SelectedSkillId),
                    "唯一授予的书籍来源技能应是 selector 指定的奥术飞弹。"
                );
            }

            int expectedInitialLevel = gameSession.ResolveRandomStartSkillInitialLevel(
                randomSkillDefinition
            );
            _test.Eq(
                randomSkillProgress.skill_level,
                expectedInitialLevel,
                "CreateNewSave 应把随机起始技能写入规则计算出的初始等级。"
            );
            _test.Eq(randomSkillProgress.current_mastery, 0, "随机起始技能不应预置当前熟练度。");
            _test.Eq(
                randomSkillProgress.total_mastery_earned,
                0,
                "随机起始技能不应伪造历史熟练度。"
            );

            _test.Eq(
                randomSkillProgress.granted_source_type,
                UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Player),
                "随机起始技能来源类型应为 player。"
            );
            _test.Eq(
                randomSkillProgress.granted_source_id,
                new StringName(),
                "随机起始技能来源 id 应为空。"
            );
            StringName equippedItemId = memberState.equipment_state.GetEquippedItemId("main_hand");
            _test.Eq(
                equippedItemId,
                new StringName("oak_quarterstaff"),
                "法师标签的奥术飞弹应通过真实 CreateNewSave 流程装备橡木长棍。"
            );
            _test.True(
                memberState.equipment_state.GetEquippedInstanceId("main_hand") != "",
                "随机起始装备应写入持久装备实例 ID。"
            );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestStartingBodyArmorPersistsAndAddsArmorClass()
    {
        foreach (string skillId in new[] { "warrior_anvil_pincer", "mage_arcane_missile" })
        {
            GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            try
            {
                gameSession.SetRandomStartingSkillSelectorForTests(_ => new StringName(skillId));
                Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
                _test.Eq(createError, Error.Ok, "初始皮甲回归应能创建新档。");
                if (createError != Error.Ok)
                    continue;

                PartyState party = gameSession.GetPartyState();
                StringName memberId = party.GetResolvedMainCharacterMemberId();
                EquipmentState equipment = party.GetMemberState(memberId).equipment_state;
                _test.Eq(equipment.GetEquippedItemId("body"), new StringName("leather_jerkin"),
                    "近战与法术开局都应自动穿上皮革短甲。");
                StringName armorInstanceId = equipment.GetEquippedInstanceId("body");
                _test.True(armorInstanceId != "", "初始皮甲必须有持久实例 ID。");
                _test.True(armorInstanceId != equipment.GetEquippedInstanceId("main_hand"),
                    "初始皮甲与武器必须是独立实例。");

                string saveId = gameSession.GetActiveSaveId();
                gameSession.UnloadActiveWorld();
                Error loadError = (Error)gameSession.LoadSave(saveId);
                _test.Eq(loadError, Error.Ok, "初始装备应能通过真实存档读取恢复。");
                if (loadError != Error.Ok)
                    continue;

                party = gameSession.GetPartyState();
                equipment = party.GetMemberState(memberId).equipment_state;
                _test.Eq(equipment.GetEquippedItemId("body"), new StringName("leather_jerkin"),
                    "读档后皮革短甲应仍在身体槽位。");
                _test.Eq(equipment.GetEquippedInstanceId("body"), armorInstanceId,
                    "读档不得重新生成初始皮甲实例。");
                _test.Eq(equipment.GetEquippedItemId("main_hand"),
                    new StringName(skillId == "mage_arcane_missile" ? "oak_quarterstaff" : "steel_longsword"),
                    "初始皮甲不得覆盖随机技能对应的武器。");
                EquipmentInstanceState armor = equipment.GetEquippedInstance("body");
                _test.True(armor != null, "读档后应存在皮甲装备实例。");
                if (armor == null)
                    continue;
                _test.Eq(armor.rarity, (int)EquipmentInstanceState.RarityTier.COMMON,
                    "初始皮甲应使用最低的普通品质。");
                _test.Eq(armor.trait_instances.Count, 0, "初始皮甲不应附赠随机词条。");
                _test.Eq(armor.current_durability,
                    EquipmentDurabilityRules.GetDefaultCurrentDurability(armor.rarity),
                    "初始皮甲应为满耐久。");

                AttributeSnapshot armored = BuildStartingMemberAttributes(party, memberId);
                equipment.ClearSlot("body");
                AttributeSnapshot unarmored = BuildStartingMemberAttributes(party, memberId);
                _test.Eq(armored.GetValue("armor_ac_bonus") - unarmored.GetValue("armor_ac_bonus"), 2,
                    "初始皮甲应通过正式装备投影增加 2 点护甲加值。");
                _test.Eq(armored.GetValue("armor_class") - unarmored.GetValue("armor_class"), 2,
                    "普通开局属性下初始皮甲应实际提高 2 点 AC。");
            }
            finally
            {
                CleanupTestSession(gameSession);
            }
        }
    }

    private static AttributeSnapshot BuildStartingMemberAttributes(PartyState party, StringName memberId)
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var manager = new CharacterManagementModule();
        try
        {
            manager.setup(party, snapshot.Skills, snapshot.Professions, snapshot.Achievements,
                snapshot.Items, snapshot.Quests, snapshot.Traits, null,
                snapshot.IdentityCatalog, snapshot.GearSets);
            return manager.GetMemberAttributeSnapshot(memberId);
        }
        finally
        {
            manager.Dispose();
        }
    }

    private void TestMpStartingSkillGrantsBasicMeditationAndStandardManaSeed()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
                gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped();
            _test.True(
                skillDefinitions.TryGetValue(
                    "mage_arcane_missile",
                    out SkillDefinition arcaneMissile
                ),
                "法力伴随授予回归前置：应加载奥术飞弹定义。"
            );
            if (arcaneMissile == null)
                return;

            CombatSkillResourceCosts startingCosts = BattleTargetSlotCostRules.Resolve(
                arcaneMissile.CombatProfile,
                0,
                1
            );
            _test.True(startingCosts.MpCost > 0, "法力伴随授予前置必须是真正消耗 MP 的技能。");

            AssertStandardManaPool(skillDefinitions, arcaneMissile);
            AssertExistingManaPoolIsPreserved(skillDefinitions, arcaneMissile);
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestFrostBoltRandomStartTierAndAffordableLevelCost()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
                gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped();
            _test.True(
                skillDefinitions.TryGetValue(
                    "mage_frost_bolt",
                    out SkillDefinition frostBolt
                ),
                "随机起始等级回归前置：应加载霜击术定义。"
            );
            if (frostBolt == null)
                return;

            _test.Eq(
                frostBolt.LearnSourceKind,
                SkillLearnSourceKind.Book,
                "霜击术应继续作为书籍来源技能参与随机起始候选。"
            );
            int initialLevel = gameSession.ResolveRandomStartSkillInitialLevel(frostBolt);
            _test.Eq(initialLevel, 3, "advanced 成长档的霜击术随机起始等级应为3级。" );
            CombatSkillResourceCosts initialCosts = BattleTargetSlotCostRules.Resolve(
                frostBolt.CombatProfile,
                initialLevel,
                1
            );
            _test.Eq(initialCosts.ApCost, 1, "随机起始霜击术应保持1 AP消耗。" );
            _test.Eq(initialCosts.MpCost, 20, "随机起始3级霜击术应采用已解锁的20 MP消耗。" );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestAuraStartingSkillBindsCultivationAndSurvivesReload()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            var definitions = gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped();
            StringName selectedSkillId = "";
            int selectedAuraCost = 0;
            gameSession.SetRandomStartingSkillSelectorForTests(candidateIds =>
            {
                foreach (StringName candidateId in candidateIds)
                {
                    SkillDefinition candidate = definitions[candidateId];
                    int level = gameSession.ResolveRandomStartSkillInitialLevel(candidate);
                    int cost = BattleTargetSlotCostRules.Resolve(candidate.CombatProfile, level, 1).AuraCost;
                    if (cost <= 0)
                        continue;
                    selectedSkillId = candidateId;
                    selectedAuraCost = cost;
                    break;
                }
                return selectedSkillId;
            });
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.True(selectedSkillId != "", "The normal candidate list includes an aura-cost skill.");
            _test.Eq(createError, Error.Ok, "A new character can roll an affordable aura skill before unlocking aura.");
            if (createError != Error.Ok)
                return;

            Error loadError = (Error)gameSession.LoadSave(gameSession.GetActiveSaveId());
            _test.Eq(loadError, Error.Ok, "The starting cultivation binding passes strict save validation.");
            if (loadError != Error.Ok)
                return;

            PartyState party = gameSession.GetPartyState();
            PartyMemberState member = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            UnitProgress progress = member.progression;
            StringName methodId = RandomStartingSkillResourceSupportService.BasicCultivationSkillId;
            _test.True(progress.GetSkillProgress(selectedSkillId)?.is_learned == true, "The selected aura skill is learned.");
            _test.Eq(progress.PracticeState.Aura.ActiveMethodId, methodId, "Basic cultivation starts as the main aura method.");
            _test.True(progress.PracticeState.MethodStates.ContainsKey(methodId), "The active method has saved practice state.");
            _test.Eq(progress.PracticeState.Aura.AttunementRemainingSteps, 0, "The first main method starts ready.");
            _test.True(progress.PracticeState.Aura.SeedGranted && progress.HasCombatResourceUnlocked("aura"), "The aura seed and unlock survive reload.");
            _test.Eq(progress.unit_base_attributes.GetAttributeValue("aura_max"), 80, "The aura skill starts with the standard base capacity.");
            _test.True(member.GetCurrentAura() >= selectedAuraCost, "The pool can pay the selected skill's starting cost.");
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestBoneChillRandomStartTierAndAffordableLevelCost()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
                gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped();
            _test.True(
                skillDefinitions.TryGetValue("mage_bone_chill", out SkillDefinition boneChill),
                "随机起始等级回归前置：应加载骨寒术定义。"
            );
            if (boneChill == null)
                return;

            int initialLevel = gameSession.ResolveRandomStartSkillInitialLevel(boneChill);
            _test.Eq(initialLevel, 0, "骨寒术在当前随机起始分档规则下应从0级开始。" );
            CombatSkillResourceCosts initialCosts = BattleTargetSlotCostRules.Resolve(
                boneChill.CombatProfile,
                initialLevel,
                1
            );
            _test.Eq(initialCosts.MpCost, 20, "随机起始0级骨寒术应采用20 MP消耗。" );
            _test.True(
                initialCosts.MpCost <= RandomStartingSkillResourceSupportService.StandardMpSeed,
                "随机起始骨寒术必须可由标准100点基础法力种子支付。"
            );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestRandomStartCandidatesRespectStandardManaSeed()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
                gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped();
            bool inspectedCandidates = false;
            gameSession.SetRandomStartingSkillSelectorForTests(
                candidateIds =>
                {
                    inspectedCandidates = true;
                    foreach (StringName candidateId in candidateIds)
                    {
                        SkillDefinition candidate = skillDefinitions[candidateId];
                        int initialLevel = gameSession.ResolveRandomStartSkillInitialLevel(
                            candidate
                        );
                        int mpCost = BattleTargetSlotCostRules.Resolve(
                            candidate.CombatProfile,
                            initialLevel,
                            1
                        ).MpCost;
                        _test.True(
                            mpCost <= RandomStartingSkillResourceSupportService.StandardMpSeed,
                            $"随机起始候选{candidateId}的起始等级MP消耗不得超过100。"
                        );
                    }
                    return new StringName("mage_bone_chill");
                }
            );

            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "选择骨寒术时应能创建测试存档。" );
            _test.True(inspectedCandidates, "随机起始选择器应收到已过滤的候选集合。" );
            if (createError != Error.Ok)
                return;
            PartyState partyState = gameSession.GetPartyState();
            PartyMemberState memberState = partyState?.GetMemberState(
                partyState.GetResolvedMainCharacterMemberId()
            );
            _test.True(
                memberState?.progression?.GetSkillProgress("mage_bone_chill")?.is_learned == true,
                "测试选择器指定的骨寒术应被授予。"
            );
            _test.True(memberState?.GetCurrentMp() >= RandomStartingSkillResourceSupportService.StandardMpSeed,
                "骨寒术开局应获得标准基础池的实际属性投影值。" );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void AssertStandardManaPool(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        SkillDefinition arcaneMissile
    )
    {
        UnitProgress progression = new()
        {
            unit_id = "mana_start_test_standard_seed",
            display_name = "Mana Start Test",
            unit_base_attributes = new UnitBaseAttributes(),
        };
        progression.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = arcaneMissile.SkillId,
                is_learned = true,
                skill_level = 0,
                granted_source_type = UnitSkillProgress.ToStringName(
                    UnitSkillGrantSourceType.Player
                ),
            }
        );
        PartyMemberState memberState = new()
        {
            member_id = progression.unit_id,
            display_name = progression.display_name,
            progression = progression,
        };

        var supportService = new RandomStartingSkillResourceSupportService(skillDefinitions);
        int resultingManaPool = supportService.ApplyManaSupport(
            memberState,
            arcaneMissile
        );
        int startingMpCost = BattleTargetSlotCostRules.Resolve(
            arcaneMissile.CombatProfile,
            0,
            1
        ).MpCost;

        UnitSkillProgress meditationProgress = progression.GetSkillProgress(
            RandomStartingSkillResourceSupportService.BasicMeditationSkillId
        );
        _test.True(meditationProgress != null, "随机获得耗蓝法术时应同时授予基础冥想法。");
        if (meditationProgress != null)
        {
            _test.True(meditationProgress.is_learned, "基础冥想法应处于已学习状态。");
            _test.Eq(meditationProgress.skill_level, 0, "基础冥想法应从最低等级 0 开始。");
            _test.False(meditationProgress.is_core, "伴随授予的基础冥想法不应预置为职业核心技能。");
            _test.Eq(
                meditationProgress.granted_source_id,
                arcaneMissile.SkillId,
                "基础冥想法应记录触发伴随授予的随机法术。"
            );
        }
        const int expectedManaPool = RandomStartingSkillResourceSupportService.StandardMpSeed;
        _test.Eq(resultingManaPool, expectedManaPool, "首次随机施法技能伴随授予应使用固定100点基础池。");
        _test.True(startingMpCost <= expectedManaPool, "标准100点种子覆盖所选技能的起始消耗。" );
        _test.Eq(
            progression.unit_base_attributes.GetAttributeValue("mp_max"),
            expectedManaPool,
            "技能费用不得扩容，固定100点基础池应写入角色法力池上限。"
        );
        _test.Eq(
            memberState.GetCurrentMp(),
            expectedManaPool,
            "新角色当前MP应等于100基础池的实际属性投影值。"
        );
        _test.True(
            progression.HasCombatResourceUnlocked(
                CombatResourceIds.ToStringName(CombatResourceIdKind.Mp)
            ),
            "随机起始耗蓝法术应正式解锁MP资源。"
        );
        _test.True(
            progression.PracticeState.Mp.SeedGranted,
            "首次标准MP support应记录 seed grant。"
        );

        memberState.SetCurrentMp(23);
        supportService.ApplyManaSupport(memberState, arcaneMissile);
        _test.Eq(
            progression.unit_base_attributes.GetAttributeValue("mp_max"),
            expectedManaPool,
            "重复support不得按技能费用改变容量。"
        );
        _test.Eq(memberState.GetCurrentMp(), 23, "重复support不得重发或补满已使用池。" );
    }

    private void AssertExistingManaPoolIsPreserved(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        SkillDefinition arcaneMissile
    )
    {
        AssertExistingManaPoolCase(skillDefinitions, arcaneMissile, 140, 29, 140);
        AssertExistingManaPoolCase(skillDefinitions, arcaneMissile, 70, 29, 100);
    }

    private void AssertExistingManaPoolCase(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        SkillDefinition arcaneMissile,
        int existingCapacity,
        int existingCurrent,
        int expectedCapacity
    )
    {
        UnitProgress progression = new()
        {
            unit_id = $"mana_start_test_existing_pool_{existingCapacity}",
            display_name = "Existing Mana Pool Test",
            unit_base_attributes = new UnitBaseAttributes(),
        };
        progression.unit_base_attributes.SetAttributeValue("mp_max", existingCapacity);
        progression.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = arcaneMissile.SkillId,
            is_learned = true,
            skill_level = 0,
            granted_source_type = UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Player),
        });
        PartyMemberState memberState = new()
        {
            member_id = progression.unit_id,
            display_name = progression.display_name,
            progression = progression,
            current_mp = existingCurrent,
        };

        var supportService = new RandomStartingSkillResourceSupportService(skillDefinitions);
        supportService.ApplyManaSupport(memberState, arcaneMissile);

        _test.Eq(progression.unit_base_attributes.GetAttributeValue("mp_max"), expectedCapacity,
            "已有正式容量取max(现有,100)。" );
        _test.Eq(memberState.GetCurrentMp(), existingCurrent,
            "已有MP池当前值不得因首次support被回满。" );
        _test.True(progression.PracticeState.Mp.SeedGranted, "首次support仍应记录seed grant。" );
    }

    private void TestRandomStartCandidatesRespectFinalActionPoints()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
                gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped();
            bool inspectedCandidates = false;
            bool foundUnaffordableBookSkill = false;
            gameSession.SetRandomStartingSkillSelectorForTests(
                candidateIds =>
                {
                    inspectedCandidates = true;
                    foreach (SkillDefinition skill in skillDefinitions.Values)
                    {
                        if (
                            skill == null
                            || skill.LearnSourceKind != SkillLearnSourceKind.Book
                            || skill.UnlockModeKind == SkillUnlockMode.CompositeUpgrade
                            || skill.LearnRequirements.Count > 0
                            || skill.KnowledgeRequirements.Count > 0
                            || skill.SkillLevelRequirements.Count > 0
                            || skill.AttributeRequirements.Count > 0
                            || skill.AchievementRequirements.Count > 0
                            || skill.CombatProfile == null
                        )
                            continue;
                        int level = gameSession.ResolveRandomStartSkillInitialLevel(skill);
                        int apCost = BattleTargetSlotCostRules.Resolve(
                            skill.CombatProfile,
                            level,
                            1
                        ).ApCost;
                        if (apCost <= 1)
                            continue;
                        foundUnaffordableBookSkill = true;
                        _test.False(
                            candidateIds.Contains(skill.SkillId),
                            $"实际只有1 AP的默认建卡不得把{skill.SkillId}（{apCost} AP）放入随机起始池。"
                        );
                    }
                    return candidateIds.Count > 0 ? candidateIds[0] : new StringName();
                }
            );

            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "有可支付候选时应能完成随机起始技能建档。");
            _test.True(inspectedCandidates, "AP候选回归应实际检查最终随机池。");
            _test.True(foundUnaffordableBookSkill, "正式技能表应至少有一个1 AP角色无法支付的书籍技能。" );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestNoEligibleRandomStartCandidateFailsBeforePersistence()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            gameSession.ClearPersistedGame();
            gameSession.SetRandomStartingSkillCandidateFilterForTests(_ => false);

            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(
                createError,
                Error.InvalidData,
                "没有任何合法随机起始技能时应明确拒绝建档。"
            );
            _test.False(gameSession.HasActiveWorld(), "随机起始技能无候选失败后不得留下部分世界。" );
            _test.Eq(
                gameSession.persist_game_state_attempt_count,
                0,
                "随机起始技能无候选应在第一次持久化尝试前失败。"
            );
            _test.Eq(gameSession.ListSaveSlotsPlain().Count, 0, "无候选失败不得创建存档槽。" );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private static void CleanupTestSession(GameSession gameSession)
    {
        if (gameSession == null)
            return;

        gameSession.UnloadActiveWorld();
        gameSession.ClearPersistedGame();
        gameSession.Dispose();
    }

}
