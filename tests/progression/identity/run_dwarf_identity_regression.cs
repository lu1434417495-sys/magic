using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_dwarf_identity_regression : LifecycleTestSceneTree
{
    private static readonly (
        StringName SubraceId,
        StringName GrowthProfileId,
        StringName GrowthAttribute,
        int ExpectedBirthHp
    )[] DwarfBranches =
    {
        ("gold_dwarf", "gold_dwarf_growth", "perception", 21),
        ("shield_dwarf", "shield_dwarf_growth", "strength", 18),
        ("duergar", "duergar_growth", "intelligence", 18),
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
            TestAllBranchesCreateFromRawTens();
            TestGrowthStagesReplaceInsteadOfAccumulate();
            TestNaturalAgeRemainsIndependentFromGrowth();
            TestDuergarBattleProtectionProjection();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Dwarf identity regression"));
        }
    }

    private void TestProductionDefinitionsAndCreationBoundary()
    {
        ProgressionIdentityCatalogData catalog = _content.IdentityCatalog;
        _test.True(catalog.RaceDefs.TryGetValue("dwarf", out RaceDefinition race),
            "生产快照应发布 dwarf 种族定义。" );
        if (race == null)
            return;

        _test.Eq(race.BodySizeCategory, new StringName("medium"), "矮人应保留中型体型。" );
        _test.Eq(race.BaseSpeed, 5, "矮人应保留基础速度5。" );
        _test.Eq(race.HitDieSides, 10, "矮人应保留d10种族生命骰。" );
        _test.True(HasModifier(race.AttributeModifiers, "constitution", "flat", 2),
            "矮人主种族应常驻体质+2。" );
        _test.True(race.TraitIds.Contains(new StringName("dwarf_steadfast")),
            "矮人主种族应携带稳如磐石trait。" );
        _test.Eq(race.RacialGrowthProfileId, new StringName("gold_dwarf_growth"),
            "矮人默认成长配置应与默认黄金矮人一致。" );

        AgeProfileDefinition ageProfile = catalog.AgeProfileDefs["dwarf_age_profile"];
        _test.Eq(ageProfile.CreationStageIds.Count, 1,
            "矮人建卡年龄配置应只有一个可选阶段。" );
        _test.Eq(ageProfile.CreationStageIds[0], new StringName("child"),
            "矮人唯一建卡阶段应为child。" );
        _test.Eq(ageProfile.DefaultAgeByStage["child"], 18,
            "矮人建卡年龄应固定为18岁。" );
        _test.True(
            ageProfile.StageRules.Select(stage => stage.StageId).SequenceEqual(
                new StringName[] { "child", "teen", "young_adult", "adult", "middle_age", "old", "venerable" }
            ),
            "矮人年龄配置应发布完整自然阶段序列。"
        );
        _test.True(HasModifier(
                ageProfile.StageRules.Single(stage => stage.StageId == new StringName("old")).AttributeModifiers,
                "constitution", "flat", -2),
            "250岁old阶段应应用体质-2。" );
        _test.True(HasModifier(
                ageProfile.StageRules.Single(stage => stage.StageId == new StringName("venerable")).AttributeModifiers,
                "constitution", "flat", -3),
            "320岁venerable阶段应以体质-3替换老年档。" );

        foreach (var (subraceId, growthProfileId, _, _) in DwarfBranches)
        {
            SubraceDefinition subrace = catalog.SubraceDefs[subraceId];
            RacialGrowthProfileDefinition growth = catalog.RacialGrowthProfileDefs[growthProfileId];
            _test.Eq(subrace.ParentRaceId, new StringName("dwarf"),
                $"{subraceId} 应严格归属 dwarf。" );
            _test.Eq(subrace.RacialGrowthProfileIdOverride, growthProfileId,
                $"{subraceId} 应显式绑定自己的成长配置。" );
            _test.Eq(RacialGrowthRules.ResolveGrowthProfile(catalog, "dwarf", subraceId)?.ProfileId,
                growthProfileId, $"{subraceId} 应解析到 {growthProfileId}。" );
            _test.Eq(growth.InitialPoints, 18, $"{growthProfileId} 初始G应为18。" );
            _test.Eq(growth.Cap, 50, $"{growthProfileId} 上限应为50。" );
            _test.True(growth.Stages.Select(stage => stage.MinimumPoints).SequenceEqual(new[] { 0, 35, 50 }),
                $"{growthProfileId} 应只在G35与G50切换成熟档。" );
        }

        SubraceDefinition duergar = catalog.SubraceDefs["duergar"];
        _test.False(duergar.TraitIds.Contains(new StringName("duergar_magic")),
            "灰矮人有效身份清单不得继续携带未实现的duergar_magic。" );
        _test.Eq(duergar.DamageResistances["psychic"], new StringName("half"),
            "灰矮人应正式配置心灵伤害减半。" );

        using GDictionary ageBypass = BuildCreationPayload("gold_dwarf");
        ageBypass["age_years"] = 35;
        ageBypass["biological_age_years"] = 35;
        ageBypass["natural_age_stage_id"] = "young_adult";
        ageBypass["effective_age_stage_id"] = "young_adult";
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "dwarf_age_bypass",
                ageBypass,
                catalog
            ) == null,
            "矮人不得通过提交35岁阶段绕过18岁唯一建卡年龄。"
        );
    }

    private void TestAllBranchesCreateFromRawTens()
    {
        foreach (var (subraceId, growthProfileId, _, expectedBirthHp) in DwarfBranches)
        {
            PartyMemberState member = CreateMember(subraceId, 37);
            _test.True(member != null, $"{subraceId} 应可从生产快照正式创建。" );
            if (member == null)
                continue;

            foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
                _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(attributeId), 10,
                    $"{subraceId} 不得把种族或成长加值烘焙进原始 {attributeId} 骰点。" );

            AttributeSnapshot snapshot = Snapshot(member);
            _test.Eq(snapshot.GetValue("constitution"), 12,
                $"{subraceId} 应恰好取得一次主种族体质+2。" );
            _test.Eq(snapshot.GetValue("stamina_max"), 104,
                $"{subraceId} 的全10原始属性与体质+2应得到104体力。" );
            _test.Eq(member.GetCurrentHp(), expectedBirthHp,
                $"{subraceId} 应以最终有效身份来源初始化出生生命。" );
            _test.Eq(snapshot.GetValue("hp_max"), expectedBirthHp,
                $"{subraceId} 的出生当前生命与生命上限应一致。" );
            _test.Eq(member.age_years, 18, $"{subraceId} 建卡叙事年龄应为18。" );
            _test.Eq(member.biological_age_years, 18, $"{subraceId} 建卡生理年龄应为18。" );
            _test.Eq(member.natural_age_stage_id, new StringName("child"),
                $"{subraceId} 的18岁自然阶段应为child。" );
            _test.Eq(member.racial_growth_profile_id, growthProfileId,
                $"{subraceId} 应保存正式解析出的成长配置。" );
            _test.Eq(member.racial_growth_points, 18, $"{subraceId} 建卡G应为18。" );
            _test.Eq(member.racial_growth_year_boundary_world_step, 37,
                $"{subraceId} 应保存建卡时的成长年度游标。" );
        }
    }

    private void TestGrowthStagesReplaceInsteadOfAccumulate()
    {
        foreach (var (subraceId, growthProfileId, growthAttribute, _) in DwarfBranches)
        {
            PartyMemberState member = CreateMember(subraceId, 91);
            if (member == null)
            {
                _test.Fail($"{subraceId} 成长回归前置：正式建卡应成功。" );
                continue;
            }

            foreach ((int points, int expectedGrowth) in new[]
            {
                (0, 0),
                (34, 0),
                (35, 1),
                (49, 1),
                (50, 2),
            })
            {
                _test.True(member.SetRacialGrowth(growthProfileId, points, 91),
                    $"{subraceId} 应接受范围内G={points}。" );
                _test.Eq(Snapshot(member).GetValue(growthAttribute), 10 + expectedGrowth,
                    $"{subraceId} 在G={points}应只应用当前成熟档，不能累计先前档位。" );
                _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(growthAttribute), 10,
                    $"{subraceId} 的成熟刷新不得修改原始 {growthAttribute} 骰点。" );
            }

            _test.True(member.SetRacialGrowth(growthProfileId, 50, 91),
                $"{subraceId} 重复设置同一合法成熟状态应保持幂等。" );
            _test.Eq(Snapshot(member).GetValue(growthAttribute), 12,
                $"{subraceId} 重读G50不得把第二属性重复累计成13或14。" );
            _test.Eq(member.biological_age_years, 18,
                $"{subraceId} 的独立G变化不得改写实际生理年龄。" );
        }
    }

    private void TestNaturalAgeRemainsIndependentFromGrowth()
    {
        PartyMemberState member = CreateMember("gold_dwarf", 123);
        if (member == null)
        {
            _test.Fail("矮人衰老回归前置：黄金矮人建卡应成功。" );
            return;
        }
        member.SetRacialGrowth("gold_dwarf_growth", 50, 123);

        SetAge(member, 249);
        AttributeSnapshot beforeOld = Snapshot(member);
        _test.Eq(beforeOld.GetValue("perception"), 12,
            "G50感知+2应与249岁实际年龄独立存在。" );
        _test.Eq(beforeOld.GetValue("constitution"), 12,
            "250岁前不应提前应用衰老体质惩罚。" );

        SetAge(member, 250);
        AttributeSnapshot old = Snapshot(member);
        _test.Eq(old.GetValue("strength"), 8, "250岁old阶段应应用力量-2。" );
        _test.Eq(old.GetValue("agility"), 9, "250岁old阶段应应用敏捷-1。" );
        _test.Eq(old.GetValue("constitution"), 10,
            "250岁old阶段应在共同体质+2之外应用体质-2。" );
        _test.Eq(old.GetValue("perception"), 12,
            "250岁衰老不得删除已经取得的G50感知+2。" );

        SetAge(member, 320);
        AttributeSnapshot venerable = Snapshot(member);
        _test.Eq(venerable.GetValue("strength"), 7,
            "320岁venerable阶段应以力量-3替换old档。" );
        _test.Eq(venerable.GetValue("agility"), 8,
            "320岁venerable阶段应以敏捷-2替换old档。" );
        _test.Eq(venerable.GetValue("constitution"), 9,
            "320岁venerable阶段应以体质-3替换old档。" );
        _test.Eq(venerable.GetValue("perception"), 12,
            "320岁衰老仍应保留同一份G50成熟感知。" );
        _test.Eq(member.racial_growth_points, 50,
            "自然年龄投影不得反推或重复修改G。" );
        _test.Eq(member.racial_growth_year_boundary_world_step, 123,
            "自然年龄投影不得重置成熟年度游标。" );
    }

    private void TestDuergarBattleProtectionProjection()
    {
        PartyMemberState member = CreateMember("duergar", 0);
        if (member == null)
        {
            _test.Fail("灰矮人战斗投影回归前置：正式建卡应成功。" );
            return;
        }

        PartyState party = BuildParty(member);
        using var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items, trait_defs: _content.Traits);
            BattleUnitState unit = runtime._unit_factory.BuildAllyUnits(
                party,
                new GDictionary()
            ).Single();

            _test.Eq(unit.GetDamageResistanceTyped("poison"), new StringName("half"),
                "灰矮人应继承主种族毒素半伤。" );
            _test.Eq(unit.GetDamageResistanceTyped("psychic"), new StringName("half"),
                "灰矮人应投影心灵伤害减半。" );
            foreach (StringName tag in new StringName[] { "charm", "paralysis", "illusion" })
                _test.True(unit.HasSaveAdvantageTag(tag),
                    $"灰矮人应保留 {tag} 豁免优势。" );
            _test.False(unit.HasSaveAdvantageTag("magic"),
                "灰矮人精神防护不得扩展为全魔法豁免优势。" );
            _test.False(unit.HasEffectiveTrait("duergar_magic"),
                "灰矮人战斗有效trait不得残留未实现的duergar_magic。" );
            _test.Eq(member.progression.SkillsTyped.Count, 0,
                "移除duergar_magic后不得用免费技能补出灰矮人天生魔法。" );
            _test.Eq(BattleForcedMoveResistanceRules.GetReduction(unit), 1,
                "正式矮人身份应通过战斗工厂投影一格推拉抵抗。" );

            foreach (StringName tag in new StringName[] { "poison", "charm", "paralysis", "illusion" })
                AssertActualSaveAdvantage(unit, tag);

            using var damage = new BattleDamageResolver();
            var source = BattleTestFixture.BuildUnit("dwarf_damage_source", "enemy", Vector2I.Zero);
            try
            {
                var mixed = damage.ResolveEffects(source, unit, new[]
                {
                    TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 8),
                    TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "psychic", power: 9),
                });
                _test.Eq(mixed.HpDamage, 12,
                    "灰矮人物理8+心灵9应实际扣12HP，仅心灵段减半并向下取整。" );

                unit.SetCurrentHp(18);
                var poison = damage.ResolveEffects(source, unit, new[]
                {
                    TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "poison", power: 9),
                });
                _test.Eq(poison.HpDamage, 4, "主种族毒素半伤应使9点毒伤实际扣4HP。" );

                unit.SetCurrentHp(18);
                var fire = damage.ResolveEffects(source, unit, new[]
                {
                    TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: 9),
                });
                _test.Eq(fire.HpDamage, 9, "灰矮人精神防护不得减少无关的9点火伤。" );
            }
            finally
            {
                BattleTestFixture.DisposeBattleUnit(source);
            }
        }
        finally
        {
            runtime.dispose();
        }
    }

    private void AssertActualSaveAdvantage(BattleUnitState unit, StringName tag)
    {
        CombatEffectDefinition effect = _content.Skills.Values
            .Where(skill => skill.CombatProfile != null)
            .SelectMany(skill => skill.CombatProfile.EffectDefinitions)
            .FirstOrDefault(candidate => candidate.SaveTag == tag
                && BattleSaveResolver.ResolveSaveDc(unit, candidate) > 0);
        // Current production skills have no poison-tagged save effect; probe the
        // real save resolver with an explicit diagnostic effect for this tag.
        if (tag == "poison")
            effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 9,
                damageTag: "poison", saveTag: "poison", saveAbility: "constitution",
                saveDc: 15, saveDcMode: "fixed", savePartialOnSuccess: true);
        _test.True(effect != null, $"{tag} 应有带有效DC的豁免效果。" );
        if (effect == null)
            return;
        BattleSaveResult advantage = BattleSaveResolver.ResolveSaveResult(unit, unit, effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 }));
        _test.False(advantage.Immune, $"{tag} 优势应正常投骰，不能变成免疫。" );
        _test.Eq(advantage.AdvantageState, new StringName("advantage"),
            $"{tag} 应由正式豁免结算识别为优势。" );
        _test.Eq(advantage.NaturalRoll, 17, $"{tag} 优势应从3/17取17。" );
        unit.AddSaveDisadvantageTagTyped(tag);
        BattleSaveResult cancelled = BattleSaveResolver.ResolveSaveResult(unit, unit, effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 }));
        _test.Eq(cancelled.AdvantageState, new StringName("normal"),
            $"{tag} 优劣势应抵消。" );
        _test.Eq(cancelled.NaturalRoll, 3, $"{tag} 优劣势抵消后应使用首骰。" );
    }

    private PartyMemberState CreateMember(StringName subraceId, int worldStep) =>
        CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"dwarf_{subraceId}_{worldStep}",
            BuildCreationPayload(subraceId),
            _content.IdentityCatalog,
            creationWorldStep: worldStep
        );

    private GDictionary BuildCreationPayload(StringName subraceId)
    {
        AgeProfileDefinition profile = RacialGrowthRules.ResolveAgeProfile(
            _content.IdentityCatalog,
            "dwarf",
            subraceId
        );
        return new GDictionary
        {
            ["display_name"] = "Dwarf Identity Test",
            ["race_id"] = "dwarf",
            ["subrace_id"] = subraceId,
            ["age_years"] = 18,
            ["biological_age_years"] = 18,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = profile?.ProfileId ?? new StringName(""),
            ["natural_age_stage_id"] = "child",
            ["effective_age_stage_id"] = "child",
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

    private static bool HasModifier(
        IReadOnlyList<AttributeModifierDefinition> modifiers,
        StringName attributeId,
        StringName mode,
        int value
    ) => modifiers.Any(modifier =>
        modifier.AttributeId == attributeId
        && modifier.Mode == mode
        && modifier.Value == value
    );
}
