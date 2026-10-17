using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_elf_creation_regression : LifecycleTestSceneTree
{
    private static readonly (StringName RaceId, StringName SubraceId)[] ElfLineagePairs =
    {
        ("elf", "high_elf"),
        ("elf", "gold_elf"),
        ("elf", "wood_elf"),
        ("drow", "lolth_sworn_drow"),
        ("drow", "seldarine_drow"),
    };

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            ProgressionIdentityCatalogData catalog = session.GetProgressionIdentityCatalogTyped();
            TestFiveElfLineagePairsPreserveRollsAndInitializeBirthState(catalog);
            TestCreationRejectsGrowthAndAgeProfileTampering(catalog);
            TestHighElfManaRequiresFormalSkillSupport(session, catalog);
            TestGoldElfManaPercentStagesRequireAnUnlockedBasePool(catalog);
        }
        catch (Exception exception)
        {
            _test.True(false, $"精灵建卡回归出现未处理异常：{exception}");
        }
        finally
        {
            session.Dispose();
            RequestTestExit(_test.Finish("Elf creation regression"));
        }
    }

    private void TestFiveElfLineagePairsPreserveRollsAndInitializeBirthState(
        ProgressionIdentityCatalogData catalog
    )
    {
        foreach ((StringName raceId, StringName subraceId) in ElfLineagePairs)
        {
            PartyMemberState member = CreateMember(catalog, raceId, subraceId, 37);
            _test.True(member != null, $"{raceId}/{subraceId}固定骰点 payload 应可创建角色。");
            if (member == null)
                continue;

            UnitBaseAttributes raw = member.progression.unit_base_attributes;
            foreach ((StringName attributeId, int expected) in FixedRolls())
            {
                _test.Eq(
                    raw.GetAttributeValue(attributeId),
                    expected,
                    $"{raceId}/{subraceId}不得把种族、亚种或成熟阶段加值烘焙进原始{attributeId}骰点。"
                );
            }

            RacialGrowthProfileDefinition growthProfile = RacialGrowthRules.ResolveGrowthProfile(
                catalog,
                raceId,
                subraceId
            );
            AgeProfileDefinition ageProfile = RacialGrowthRules.ResolveAgeProfile(
                catalog,
                raceId,
                subraceId
            );
            _test.True(growthProfile != null, $"{raceId}/{subraceId}应解析到成熟度配置。" );
            _test.True(ageProfile != null, $"{raceId}/{subraceId}应解析到年龄配置。" );
            if (growthProfile == null || ageProfile == null)
                continue;

            _test.Eq(member.age_years, 18, $"{raceId}/{subraceId}建卡叙事年龄应为18。" );
            _test.Eq(member.biological_age_years, 18, $"{raceId}/{subraceId}建卡生理年龄应为18。" );
            _test.Eq(member.racial_growth_points, 18, $"{raceId}/{subraceId}建卡成熟点应为18。" );
            _test.Eq(member.racial_growth_profile_id, growthProfile.ProfileId,
                $"{raceId}/{subraceId}应保存 resolver 选择的成熟配置。" );
            _test.Eq(member.racial_growth_year_boundary_world_step, 37,
                $"{raceId}/{subraceId}成熟年边界应从当前世界步初始化。" );
            _test.Eq(member.age_profile_id, ageProfile.ProfileId,
                $"{raceId}/{subraceId}应保存 resolver 选择的年龄配置。" );
            _test.Eq(member.natural_age_stage_id, new StringName("child"),
                $"{raceId}/{subraceId}的18岁自然年龄阶段应为child。" );

            AttributeService attributes = BuildAttributes(member, catalog);
            int effectiveConstitution = attributes.GetTotalValue("constitution");
            int expectedHp = CharacterCreationService.CalculateInitialHpMax(
                1,
                catalog.RaceDefs[raceId].HitDieSides,
                effectiveConstitution
            );
            _test.Eq(member.GetCurrentHp(), expectedHp,
                $"{raceId}/{subraceId}出生HP应使用正式种族/成熟/年龄属性源。" );
            _test.Eq(attributes.GetTotalValue("hp_max"), expectedHp,
                $"{raceId}/{subraceId}出生hp_max与当前HP应一致。" );
        }
    }

    private void TestCreationRejectsGrowthAndAgeProfileTampering(
        ProgressionIdentityCatalogData catalog
    )
    {
        GDictionary growthTamper = BuildCreationPayload(catalog, "elf", "high_elf");
        growthTamper["racial_growth_points"] = 100;
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "growth_tamper",
                growthTamper,
                catalog
            ) == null,
            "建卡 payload 不得直接提交或篡改成熟点。"
        );

        GDictionary growthProfileTamper = BuildCreationPayload(catalog, "elf", "high_elf");
        growthProfileTamper["racial_growth_profile_id"] = "gold_elf_growth";
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "growth_profile_tamper",
                growthProfileTamper,
                catalog
            ) == null,
            "建卡 payload 不得直接提交或篡改成熟配置。"
        );

        GDictionary growthBoundaryTamper = BuildCreationPayload(catalog, "elf", "high_elf");
        growthBoundaryTamper["racial_growth_year_boundary_world_step"] = 999;
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "growth_boundary_tamper",
                growthBoundaryTamper,
                catalog
            ) == null,
            "建卡 payload 不得伪造成熟年度边界。"
        );

        GDictionary profileTamper = BuildCreationPayload(catalog, "elf", "gold_elf");
        profileTamper["age_profile_id"] = "elf_age_profile";
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "profile_tamper",
                profileTamper,
                catalog
            ) == null,
            "金精灵不得用普通精灵年龄配置绕过 resolver override。"
        );

        GDictionary biologicalAgeTamper = BuildCreationPayload(catalog, "elf", "high_elf");
        biologicalAgeTamper["biological_age_years"] = 19;
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "age_tamper",
                biologicalAgeTamper,
                catalog
            ) == null,
            "建卡生理年龄必须与选定叙事年龄一致，不能单独篡改。"
        );

        GDictionary defaultAgeTamper = BuildCreationPayload(catalog, "elf", "high_elf");
        defaultAgeTamper["age_years"] = 19;
        defaultAgeTamper["biological_age_years"] = 19;
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "default_age_tamper",
                defaultAgeTamper,
                catalog
            ) == null,
            "成长绑定身份必须使用年龄配置中该创建阶段的正式默认年龄18。"
        );
    }

    private void TestHighElfManaRequiresFormalSkillSupport(
        GameSession session,
        ProgressionIdentityCatalogData catalog
    )
    {
        PartyMemberState member = CreateMember(catalog, "elf", "high_elf", 0);
        _test.True(member != null, "高精灵MP回归前置：应能创建角色。" );
        if (member == null)
            return;

        AttributeService attributes = BuildAttributes(member, catalog);
        _test.Eq(attributes.GetTotalValue("intelligence"), 12,
            "固定10点智力应只在快照中取得高精灵+2。" );
        _test.False(member.progression.HasCombatResourceUnlocked("mp"),
            "高精灵智力与MP百分比不得自动解锁MP机制。" );
        _test.Eq(member.progression.unit_base_attributes.GetAttributeValue("mp_max"), 0,
            "未获正式耗蓝技能前base MP应保持0。" );
        _test.Eq(attributes.GetTotalValue("mp_max"), 0,
            "高精灵10% MP修正作用于0基础池时仍应为0。" );

        SkillDefinition spell = session.GetContentCatalogTyped()
            .GetSkillDefinitionsTyped()["mage_arcane_missile"];
        member.progression.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = spell.SkillId,
            is_learned = true,
            skill_level = 0,
            granted_source_type = UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Player),
        });
        var support = new RandomStartingSkillResourceSupportService(
            session.GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            new FixedManaPoolRoller(20)
        );
        int effectiveMp = support.ApplyManaSupport(
            member,
            spell,
            CharacterCreationService.BuildCreationAttributeContext(member, catalog)
        );

        _test.True(member.progression.HasCombatResourceUnlocked("mp"),
            "耗蓝随机起始技能应通过正式support服务解锁MP。" );
        _test.True(member.progression.GetSkillProgress("basic_meditation")?.is_learned == true,
            "耗蓝随机起始技能应伴随授予基础冥想。" );
        _test.Eq(member.progression.unit_base_attributes.GetAttributeValue("mp_max"), 20,
            "随机法力骰应写入20点基础池，不把百分比烘焙进base。" );
        _test.Eq(effectiveMp, 22, "高精灵10%应把已解锁的20基础MP池修正为22。" );
        _test.Eq(member.GetCurrentMp(), 22, "正式support后当前MP应充满到修正后的22。" );
    }

    private void TestGoldElfManaPercentStagesRequireAnUnlockedBasePool(
        ProgressionIdentityCatalogData catalog
    )
    {
        PartyMemberState member = CreateMember(catalog, "elf", "gold_elf", 0);
        _test.True(member != null, "金精灵成长MP回归前置：应能创建角色。" );
        if (member == null)
            return;
        _test.Eq(member.age_profile_id, new StringName("gold_elf_age_profile"),
            "金精灵应使用亚种年龄配置 override。" );
        _test.Eq(member.racial_growth_profile_id, new StringName("gold_elf_growth"),
            "金精灵应使用亚种成熟配置 override。" );
        _test.False(member.progression.HasCombatResourceUnlocked("mp"),
            "金精灵成熟阶段不得自动解锁MP。" );

        foreach ((int points, int expectedPercent, int expectedMp) in new[]
        {
            (18, 0, 0),
            (150, 10, 0),
            (300, 20, 0),
            (600, 30, 0),
        })
        {
            _test.True(member.SetRacialGrowth("gold_elf_growth", points, 0),
                $"金精灵{points}成熟点应可写入合法状态。" );
            AttributeService attributes = BuildAttributes(member, catalog);
            _test.Eq(attributes.GetTotalValue("mp_max"), expectedMp,
                $"金精灵{expectedPercent}%修正不得从0基础池凭空产生MP。" );
            _test.False(member.progression.HasCombatResourceUnlocked("mp"),
                $"金精灵{points}成熟点仍不得自动解锁MP。" );
        }

        member.progression.UnlockCombatResource("mp");
        member.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
        foreach ((int points, int expectedMp) in new[]
        {
            (18, 20),
            (150, 22),
            (300, 24),
            (600, 26),
        })
        {
            member.SetRacialGrowth("gold_elf_growth", points, 0);
            _test.Eq(BuildAttributes(member, catalog).GetTotalValue("mp_max"), expectedMp,
                $"金精灵{points}成熟点应只按阶段百分比修正正式20点基础MP池。" );
        }
    }

    private static PartyMemberState CreateMember(
        ProgressionIdentityCatalogData catalog,
        StringName raceId,
        StringName subraceId,
        int worldStep
    ) => CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
        $"{raceId}_{subraceId}_creation_test",
        BuildCreationPayload(catalog, raceId, subraceId),
        catalog,
        creationWorldStep: worldStep
    );

    private static GDictionary BuildCreationPayload(
        ProgressionIdentityCatalogData catalog,
        StringName raceId,
        StringName subraceId
    )
    {
        AgeProfileDefinition ageProfile = RacialGrowthRules.ResolveAgeProfile(
            catalog,
            raceId,
            subraceId
        );
        return new GDictionary
        {
            ["display_name"] = "Elf Creation Test",
            ["race_id"] = raceId,
            ["subrace_id"] = subraceId,
            ["age_years"] = 18,
            ["biological_age_years"] = 18,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = ageProfile?.ProfileId ?? new StringName(),
            ["natural_age_stage_id"] = "child",
            ["effective_age_stage_id"] = "child",
            ["effective_age_stage_source_type"] = "",
            ["effective_age_stage_source_id"] = "",
            ["strength"] = 10,
            ["agility"] = 10,
            ["constitution"] = 14,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
            ["action_threshold"] = 30,
            ["reroll_count"] = 0,
        };
    }

    private static IReadOnlyList<(StringName AttributeId, int Value)> FixedRolls() =>
        new (StringName, int)[]
        {
            ("strength", 10),
            ("agility", 10),
            ("constitution", 14),
            ("perception", 10),
            ("intelligence", 10),
            ("willpower", 10),
        };

    private static AttributeService BuildAttributes(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog
    )
    {
        var service = new AttributeService();
        service.SetupContext(CharacterCreationService.BuildCreationAttributeContext(member, catalog));
        return service;
    }

    private sealed class FixedManaPoolRoller : IRandomStartingManaPoolRoller
    {
        private readonly int _value;

        internal FixedManaPoolRoller(int value)
        {
            _value = value;
        }

        public int Roll() => _value;
    }
}
