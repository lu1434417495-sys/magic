using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_half_elf_identity_regression : LifecycleTestSceneTree
{
    private static readonly (StringName SubraceId, StringName GrowthProfileId, StringName GrowthAttribute)[]
        HalfElfBranches =
        {
            ("high_half_elf", "high_half_elf_growth", "intelligence"),
            ("wood_half_elf", "wood_half_elf_growth", "perception"),
            ("drow_half_elf", "drow_half_elf_growth", "willpower"),
        };

    private readonly TestHarness _test = new();
    private ContentSnapshot _content;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            TestProductionDefinitionsAndCreationBoundary();
            TestGrowthThresholdsPreserveRawRollsAndReplaceStages();
            TestAgePenaltiesRemainIndependentFromGrowth();
            TestManaAndMasteryContracts();
            TestBattleFactoryMovementAndSaveAdvantages();
            TestGrowthStateCopySaveAndStrictValidation();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Half-elf identity regression"));
        }
    }

    private void TestProductionDefinitionsAndCreationBoundary()
    {
        ProgressionIdentityCatalogData catalog = _content.IdentityCatalog;
        _test.True(catalog.RaceDefs.TryGetValue("half_elf", out RaceDefinition race),
            "生产快照应发布 half_elf 种族定义。" );
        if (race == null)
            return;

        _test.Eq(race.DefaultSubraceId, new StringName("high_half_elf"),
            "半精灵默认亚种应为高等半精灵。" );
        _test.Eq(race.SubraceIds.Count, 3, "半精灵应只发布三个正式亚种。" );
        _test.Eq(race.RacialGrowthProfileId, new StringName("high_half_elf_growth"),
            "种族默认成长曲线应为高等半精灵曲线。" );
        _test.False(race.TraitIds.Contains(new StringName("human_versatility")),
            "半精灵不得继承人类熟练度翻倍 trait。" );
        _test.Eq(race.RacialGrantedSkills.Count, 0, "半精灵种族不得免费授予技能。" );
        _test.True(race.SaveAdvantageTags.Contains(new StringName("charm")),
            "半精灵应保留魅惑豁免优势。" );
        _test.True(race.SaveAdvantageTags.Contains(new StringName("sleep")),
            "半精灵应保留睡眠豁免优势。" );
        _test.False(race.SaveImmunityTags.Contains(new StringName("sleep")),
            "半精灵的睡眠防护应是优势而非免疫。" );

        AgeProfileDefinition ageProfile = catalog.AgeProfileDefs["half_elf_age_profile"];
        _test.Eq(ageProfile.CreationStageIds.Count, 1,
            "半精灵建卡年龄配置应只有一个可选阶段。" );
        _test.Eq(ageProfile.CreationStageIds[0], new StringName("young_adult"),
            "半精灵唯一建卡阶段应为青年。" );
        _test.Eq(ageProfile.DefaultAgeByStage["young_adult"], 18,
            "半精灵青年建卡年龄应固定为18岁。" );

        foreach (var (subraceId, growthProfileId, _) in HalfElfBranches)
        {
            _test.True(catalog.SubraceDefs.TryGetValue(subraceId, out SubraceDefinition subrace),
                $"生产快照应发布半精灵亚种 {subraceId}。" );
            _test.True(catalog.RacialGrowthProfileDefs.TryGetValue(
                    growthProfileId,
                    out RacialGrowthProfileDefinition growth),
                $"生产快照应发布成长曲线 {growthProfileId}。" );
            if (subrace == null || growth == null)
                continue;
            _test.Eq(subrace.ParentRaceId, new StringName("half_elf"),
                $"{subraceId} 应严格归属 half_elf。" );
            _test.Eq(RacialGrowthRules.ResolveGrowthProfile(catalog, "half_elf", subraceId)?.ProfileId,
                growthProfileId, $"{subraceId} 应解析到自己的成长曲线。" );
            _test.Eq(growth.RaceId, new StringName("half_elf"),
                $"{growthProfileId} 应严格归属 half_elf。" );
            _test.Eq(growth.InitialPoints, 18, $"{growthProfileId} 初始G应为18。" );
            _test.Eq(growth.Cap, 20, $"{growthProfileId} 上限应为20。" );
            _test.Eq(subrace.RacialGrantedSkills.Count, 0,
                $"{subraceId} 不得免费授予技能。" );
            if (subraceId == new StringName("wood_half_elf"))
                _test.Eq(subrace.SpeedBonus, 0,
                    "木半精灵不得继续依赖未消费的 speed_bonus 旧字段。" );

            PartyMemberState created = CreateMember(subraceId, 37);
            _test.True(created != null, $"{subraceId} 应可从生产快照正式创建。" );
            if (created == null)
                continue;
            _test.Eq(created.age_years, 18, $"{subraceId} 建卡叙事年龄应为18。" );
            _test.Eq(created.biological_age_years, 18, $"{subraceId} 建卡生理年龄应为18。" );
            _test.Eq(created.natural_age_stage_id, new StringName("young_adult"),
                $"{subraceId} 的18岁自然阶段应为青年。" );
            _test.Eq(created.racial_growth_points, 18, $"{subraceId} 建卡G应为18。" );
            _test.Eq(created.racial_growth_profile_id, growthProfileId,
                $"{subraceId} 应保存正式解析出的成长曲线。" );
            _test.Eq(created.racial_growth_year_boundary_world_step, 37,
                $"{subraceId} 应保存建卡时的成长年度游标。" );
            _test.Eq(created.progression.SkillsTyped.Count, 0,
                $"{subraceId} 建卡不得因血统名称获得免费技能。" );
        }

        GDictionary ageBypass = BuildCreationPayload("high_half_elf");
        ageBypass["age_years"] = 20;
        ageBypass["biological_age_years"] = 20;
        ageBypass["natural_age_stage_id"] = "adult";
        ageBypass["effective_age_stage_id"] = "adult";
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "half_elf_age_bypass",
                ageBypass,
                catalog
            ) == null,
            "半精灵不得通过提交成年阶段绕过18岁唯一建卡年龄。"
        );

        GDictionary growthTamper = BuildCreationPayload("high_half_elf");
        growthTamper["racial_growth_profile_id"] = "wood_half_elf_growth";
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "half_elf_growth_tamper",
                growthTamper,
                catalog
            ) == null,
            "半精灵建卡不得直接提交或替换成长曲线。"
        );
    }

    private void TestGrowthThresholdsPreserveRawRollsAndReplaceStages()
    {
        foreach ((StringName subraceId, StringName growthProfileId, StringName growthAttribute)
            in HalfElfBranches)
        {
            PartyMemberState member = CreateMember(subraceId, 91);
            _test.True(member != null, $"{subraceId} 成长回归前置：正式建卡应成功。" );
            if (member == null)
                continue;

            foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
                _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(attributeId), 10,
                    $"{subraceId} 不得把身份或成长加值烘焙进原始 {attributeId} 骰点。" );

            foreach ((int points, int expectedGrowth) in new[]
            {
                (0, 0),
                (17, 0),
                (18, 1),
                (19, 1),
                (20, 2),
            })
            {
                _test.True(member.SetRacialGrowth(growthProfileId, points, 91),
                    $"{subraceId} 应接受范围内G={points}。" );
                AttributeSnapshot snapshot = Snapshot(member);
                _test.Eq(snapshot.GetValue("agility"), 11,
                    $"{subraceId} 在G={points}应恰好取得一次共同敏捷+1。" );
                _test.Eq(snapshot.GetValue("willpower"),
                    10 + 1 + (growthAttribute == new StringName("willpower") ? expectedGrowth : 0),
                    $"{subraceId} 在G={points}的意志净值应由共同项与当前成长档共同决定。" );
                if (growthAttribute != new StringName("willpower"))
                {
                    _test.Eq(snapshot.GetValue(growthAttribute), 10 + expectedGrowth,
                        $"{subraceId} 在G={points}应使用当前成长档，不能累计前一档。" );
                }
                _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(growthAttribute), 10,
                    $"{subraceId} 的成长刷新不得修改原始 {growthAttribute} 骰点。" );
            }
        }
    }

    private void TestAgePenaltiesRemainIndependentFromGrowth()
    {
        PartyMemberState member = CreateMember("high_half_elf", 123);
        if (member == null)
        {
            _test.Fail("半精灵衰老回归前置：高等半精灵建卡应成功。" );
            return;
        }
        member.SetRacialGrowth("high_half_elf_growth", 20, 123);

        SetAge(member, 18);
        AttributeSnapshot young = Snapshot(member);
        SetAge(member, 120);
        AttributeSnapshot old = Snapshot(member);
        _test.Eq(old.GetValue("strength"), young.GetValue("strength") - 2,
            "半精灵120岁应独立应用力量-2。" );
        _test.Eq(old.GetValue("agility"), young.GetValue("agility") - 1,
            "半精灵120岁应独立应用敏捷-1。" );
        _test.Eq(old.GetValue("constitution"), young.GetValue("constitution") - 2,
            "半精灵120岁应独立应用体质-2。" );
        _test.Eq(old.GetValue("intelligence"), young.GetValue("intelligence"),
            "半精灵衰老不得降低或重新发放成长智力。" );

        SetAge(member, 160);
        AttributeSnapshot venerable = Snapshot(member);
        _test.Eq(venerable.GetValue("strength"), young.GetValue("strength") - 3,
            "半精灵160岁应以暮年力量-3替换老年档。" );
        _test.Eq(venerable.GetValue("agility"), young.GetValue("agility") - 2,
            "半精灵160岁应以暮年敏捷-2替换老年档。" );
        _test.Eq(venerable.GetValue("constitution"), young.GetValue("constitution") - 3,
            "半精灵160岁应以暮年体质-3替换老年档。" );
        _test.Eq(venerable.GetValue("intelligence"), young.GetValue("intelligence"),
            "暮年仍应保留同一份已成熟智力潜力。" );
        _test.Eq(member.racial_growth_points, 20,
            "年龄投影不得反推或重复修改G。" );
        _test.Eq(member.racial_growth_year_boundary_world_step, 123,
            "年龄投影不得重置成长年度游标。" );
    }

    private void TestManaAndMasteryContracts()
    {
        PartyMemberState member = CreateMember("high_half_elf", 0);
        if (member == null)
        {
            _test.Fail("半精灵MP回归前置：高等半精灵建卡应成功。" );
            return;
        }

        _test.False(member.progression.HasCombatResourceUnlocked("mp"),
            "高等半精灵的5%上限修正不得自动解锁MP。" );
        _test.Eq(Snapshot(member).GetValue("mp_max"), 0,
            "未解锁且基础池为0时，高等半精灵5%修正仍应为0。" );
        member.progression.UnlockCombatResource("mp");
        member.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
        member.SetCurrentMp(7);
        _test.Eq(Snapshot(member).GetValue("mp_max"), 21,
            "高等半精灵应把已有20点MP基础池修正为21。" );
        _test.Eq(member.GetCurrentMp(), 7,
            "刷新MP上限不得补满已经消耗的MP。" );

        SkillDefinition skill = _content.Skills.Values.First(value =>
            value.MaxLevel > 0
            && (value.MasterySources.Count == 0
                || value.MasterySources.Contains(new StringName("training"))));
        member.progression.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = skill.SkillId,
            is_learned = true,
            skill_level = 1,
        });
        var party = BuildParty(member);
        using var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        CharacterProgressionDelta delta = manager.GrantSkillMasteryFromSource(
            member.member_id,
            skill.SkillId,
            3,
            "training"
        );
        _test.Eq(delta.MasteryChangesTyped.Count, 1,
            "半精灵合法训练应生成一条熟练度事实。" );
        if (delta.MasteryChangesTyped.Count > 0)
            _test.Eq(delta.MasteryChangesTyped[0].MasteryAmount, 3,
                "半精灵不得继承人类×2熟练度倍率。" );
    }

    private void TestBattleFactoryMovementAndSaveAdvantages()
    {
        PartyMemberState high = CreateMember("high_half_elf", 0);
        PartyMemberState wood = CreateMember("wood_half_elf", 0);
        PartyMemberState drow = CreateMember("drow_half_elf", 0);
        if (high == null || wood == null || drow == null)
        {
            _test.Fail("半精灵战斗投影回归前置：三个亚种都应可正式建卡。" );
            return;
        }

        var party = new PartyState
        {
            leader_member_id = high.member_id,
            main_character_member_id = high.member_id,
            active_member_ids = new StringNameList { high.member_id, wood.member_id, drow.member_id },
        };
        party.SetMemberState(high);
        party.SetMemberState(wood);
        party.SetMemberState(drow);
        using var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items);
            IReadOnlyList<BattleUnitState> units = runtime._unit_factory.BuildAllyUnits(
                party,
                new GDictionary()
            );
            BattleUnitState highUnit = units.Single(unit => unit.source_member_id == high.member_id);
            BattleUnitState woodUnit = units.Single(unit => unit.source_member_id == wood.member_id);
            BattleUnitState drowUnit = units.Single(unit => unit.source_member_id == drow.member_id);

            _test.Eq(woodUnit.GetMovePointCapacity(), 3,
                "正式BattleUnitFactory应把木半精灵移动容量从2投影为3。" );
            _test.Eq(woodUnit.GetCurrentMovePoints(), 3,
                "木半精灵初始移动点应填充到正式容量3。" );
            woodUnit.SetCurrentMovePoints(1);
            runtime._unit_factory.RefreshEquipmentProjection(woodUnit);
            _test.Eq(woodUnit.GetMovePointCapacity(), 3,
                "装备投影刷新后木半精灵移动容量仍应为3。" );
            _test.Eq(woodUnit.GetCurrentMovePoints(), 1,
                "装备投影刷新不得返还木半精灵已经花费的移动点。" );

            woodUnit.SetAnchorCoord(new Vector2I(1, 1));
            BattleUnitState enemy = BattleTestFixture.BuildUnit(
                "half_elf_hud_enemy",
                "enemy",
                new Vector2I(3, 1)
            );
            using (BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
                "half_elf_movement_hud",
                new Vector2I(5, 4),
                new[] { woodUnit },
                new[] { enemy }
            ))
            using (var adapter = new BattleHudAdapter())
            {
                BattleHudSnapshot hud = adapter.BuildSnapshot(
                    fixture.State,
                    woodUnit.GetAnchorCoord(),
                    "",
                    "",
                    "",
                    Array.Empty<Vector2I>(),
                    1,
                    Array.Empty<StringName>(),
                    "",
                    "",
                    null
                );
                _test.Eq(hud.FocusUnit.MoveMax, 3,
                    "HUD焦点单位应显示木半精灵正式移动容量3。" );
                _test.Eq(hud.FocusUnit.ResourceInfo.Move.Max, 3,
                    "HUD移动资源条应复用正式移动容量3。" );
            }

            _test.True(highUnit.HasSaveAdvantageTag("charm"),
                "BattleUnitFactory应把半精灵共同魅惑优势投影到单位。" );
            _test.True(highUnit.HasSaveAdvantageTag("sleep"),
                "BattleUnitFactory应把半精灵共同睡眠优势投影到单位。" );
            _test.False(highUnit.HasSaveImmunityTag("sleep"),
                "半精灵战斗单位不得把睡眠优势升级为免疫。" );
            _test.True(drowUnit.HasVisionTag("darkvision"),
                "卓尔半精灵应保留普通黑暗视觉。" );
            _test.False(drowUnit.HasVisionTag("superior_darkvision"),
                "卓尔半精灵不得升级为高级黑暗视觉。" );
            _test.True(drowUnit.HasSaveAdvantageTag("illusion"),
                "BattleUnitFactory应把卓尔半精灵幻术优势投影到单位。" );

            AssertSaveAdvantageAndCancellation(
                highUnit,
                FindSaveEffect(highUnit, "charm"),
                "魅惑"
            );
            AssertSaveAdvantageAndCancellation(
                drowUnit,
                FindSaveEffect(drowUnit, "illusion"),
                "幻术"
            );
        }
        finally
        {
            runtime.dispose();
        }
    }

    private void AssertSaveAdvantageAndCancellation(
        BattleUnitState unit,
        CombatEffectDefinition effect,
        string label
    )
    {
        _test.True(effect != null, $"{label}豁免回归应找到生产技能效果。" );
        if (effect == null)
            return;

        BattleSaveResult advantage = BattleSaveResolver.ResolveSaveResult(
            unit,
            unit,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 })
        );
        _test.False(advantage.Immune, $"半精灵{label}防护应走投骰而非免疫。" );
        _test.Eq(advantage.AdvantageState, new StringName("advantage"),
            $"半精灵{label}防护应被BattleSaveResolver识别为优势。" );
        _test.Eq(advantage.NaturalRoll, 17,
            $"半精灵{label}优势应从两次投骰中取高。" );

        unit.AddSaveDisadvantageTagTyped(effect.SaveTag);
        BattleSaveResult cancelled = BattleSaveResolver.ResolveSaveResult(
            unit,
            unit,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 })
        );
        _test.Eq(cancelled.AdvantageState, new StringName("normal"),
            $"半精灵{label}优势遇到同标签劣势后应抵消为普通投骰。" );
        _test.Eq(cancelled.NaturalRoll, 3,
            $"抵消后的{label}豁免不得继续偷偷取高。" );
    }

    private void TestGrowthStateCopySaveAndStrictValidation()
    {
        PartyMemberState member = CreateMember("wood_half_elf", 77);
        if (member == null)
        {
            _test.Fail("半精灵存档回归前置：木半精灵建卡应成功。" );
            return;
        }
        member.SetRacialGrowth("wood_half_elf_growth", 19, 5432);

        PartyMemberState copy = member.DuplicateState();
        _test.Eq(copy.racial_growth_profile_id, new StringName("wood_half_elf_growth"),
            "半精灵复制应保存成长曲线。" );
        _test.Eq(copy.racial_growth_points, 19, "半精灵复制应保存G。" );
        _test.Eq(copy.racial_growth_year_boundary_world_step, 5432,
            "半精灵复制应保存成长年度游标。" );
        _test.Eq(copy.progression.SkillsTyped.Count, member.progression.SkillsTyped.Count,
            "复制不得重复发放半精灵技能。" );
        copy.SetRacialGrowth("wood_half_elf_growth", 20, 6000);
        _test.Eq(member.racial_growth_points, 19,
            "修改复制体不得反向改变原成员G。" );
        _test.Eq(member.racial_growth_year_boundary_world_step, 5432,
            "修改复制体不得反向改变原成员成长游标。" );

        using GDictionary payload = member.ToDictionary();
        PartyMemberState decoded = PartyMemberState.FromDictionary(payload, out string failure);
        _test.True(decoded != null, $"当前半精灵成员应可严格往返：{failure}" );
        _test.Eq(decoded?.racial_growth_profile_id ?? new StringName(""),
            new StringName("wood_half_elf_growth"), "半精灵成员往返应保存成长曲线。" );
        _test.Eq(decoded?.racial_growth_points ?? -1, 19, "半精灵成员往返应保存G。" );
        _test.Eq(decoded?.racial_growth_year_boundary_world_step ?? -1, 5432,
            "半精灵成员往返应保存成长年度游标。" );
        _test.Eq(decoded?.progression.SkillsTyped.Count ?? -1, member.progression.SkillsTyped.Count,
            "存档往返不得重复发放半精灵技能。" );

        IReadOnlyList<string> validErrors = IdentityPayloadValidator
            .ValidateMemberIdentityForContentSource(member, _content.IdentityCatalog);
        _test.Eq(validErrors.Count, 0,
            $"合法半精灵成长状态应通过严格profile校验：{string.Join(" | ", validErrors)}" );

        PartyMemberState wrongProfile = member.DuplicateState();
        wrongProfile.SetRacialGrowth("high_half_elf_growth", 19, 5432);
        IReadOnlyList<string> wrongProfileErrors = IdentityPayloadValidator
            .ValidateMemberIdentityForContentSource(wrongProfile, _content.IdentityCatalog);
        _test.True(wrongProfileErrors.Any(error => error.Contains(
                "does not match resolved profile",
                StringComparison.Ordinal)),
            $"木半精灵不得携带高等半精灵成长曲线：{string.Join(" | ", wrongProfileErrors)}" );

        PartyMemberState overCap = member.DuplicateState();
        overCap.SetRacialGrowth("wood_half_elf_growth", 21, 5432);
        IReadOnlyList<string> overCapErrors = IdentityPayloadValidator
            .ValidateMemberIdentityForContentSource(overCap, _content.IdentityCatalog);
        _test.True(overCapErrors.Any(error => error.Contains("range 0..20", StringComparison.Ordinal)),
            $"半精灵G超过20应被严格profile校验拒绝：{string.Join(" | ", overCapErrors)}" );
    }

    private CombatEffectDefinition FindSaveEffect(BattleUnitState source, StringName saveTag) =>
        _content.Skills.Values
            .Where(skill => skill.CombatProfile != null)
            .SelectMany(skill => skill.CombatProfile.EffectDefinitions)
            .FirstOrDefault(effect =>
                effect.SaveTag == saveTag
                && BattleSaveResolver.ResolveSaveDc(source, effect) > 0
            );

    private PartyMemberState CreateMember(StringName subraceId, int worldStep) =>
        CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"half_elf_{subraceId}_{worldStep}",
            BuildCreationPayload(subraceId),
            _content.IdentityCatalog,
            creationWorldStep: worldStep
        );

    private GDictionary BuildCreationPayload(StringName subraceId)
    {
        AgeProfileDefinition profile = RacialGrowthRules.ResolveAgeProfile(
            _content.IdentityCatalog,
            "half_elf",
            subraceId
        );
        return new GDictionary
        {
            ["display_name"] = "Half-Elf Identity Test",
            ["race_id"] = "half_elf",
            ["subrace_id"] = subraceId,
            ["age_years"] = 18,
            ["biological_age_years"] = 18,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = profile?.ProfileId ?? new StringName(""),
            ["natural_age_stage_id"] = "young_adult",
            ["effective_age_stage_id"] = "young_adult",
            ["effective_age_stage_source_type"] = "",
            ["effective_age_stage_source_id"] = "",
            ["strength"] = 10,
            ["agility"] = 10,
            ["constitution"] = 10,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
            ["action_threshold"] = 30,
            ["reroll_count"] = 0,
        };
    }

    private AttributeSnapshot Snapshot(PartyMemberState member)
    {
        var service = new AttributeService();
        service.SetupContext(CharacterCreationService.BuildCreationAttributeContext(
            member,
            _content.IdentityCatalog
        ));
        return service.GetSnapshot();
    }

    private void SetAge(PartyMemberState member, int age)
    {
        AgeProfileDefinition profile = RacialGrowthRules.ResolveAgeProfile(
            _content.IdentityCatalog,
            member.race_id,
            member.subrace_id
        );
        StringName stage = RacialGrowthRules.ResolveNaturalAgeStage(profile, age);
        member.SetAgeProjection(age, age, 0, 0);
        member.SetAgeStageProjection(profile.ProfileId, stage, stage, "", "");
    }

    private static PartyState BuildParty(PartyMemberState member)
    {
        var party = new PartyState
        {
            leader_member_id = member.member_id,
            main_character_member_id = member.member_id,
            active_member_ids = new StringNameList { member.member_id },
        };
        party.SetMemberState(member);
        return party;
    }
}
