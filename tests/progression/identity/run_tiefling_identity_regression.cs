using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_tiefling_identity_regression : LifecycleTestSceneTree
{
    private static readonly (
        StringName SubraceId,
        StringName BranchAttribute,
        StringName BranchTraitId
    )[] TieflingBranches =
    {
        ("asmodeus_tiefling", "perception", ""),
        ("mephistopheles_tiefling", "intelligence", "tiefling_infernal_arcana"),
        ("zariel_tiefling", "strength", "tiefling_battle_endurance"),
    };

    private static readonly StringName[] RemovedLegacyTraits =
    {
        "infernal_legacy",
        "asmodeus_legacy",
        "mephistopheles_legacy",
        "zariel_legacy",
        "racial_spell_grant",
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
            TestSameRollAttributesAndResourceTraits();
            TestGrowthAndAgeStayModifierFree();
            TestBattleProjectionDamageSaveAndRefresh();
            TestDuplicateAndPartySaveRoundTrip();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Tiefling identity regression"));
        }
    }

    private void TestProductionDefinitionsAndCreationBoundary()
    {
        ProgressionIdentityCatalogData catalog = _content.IdentityCatalog;
        _test.True(catalog.RaceDefs.TryGetValue("tiefling", out RaceDefinition race),
            "生产快照应发布 tiefling 种族定义。" );
        if (race == null)
            return;

        _test.Eq(race.HitDieSides, 8, "提夫林应使用 d8 种族生命骰。" );
        _test.True(HasModifier(race.AttributeModifiers, "willpower", "flat", 2),
            "提夫林主种族应提供意志+2。" );
        _test.Eq(race.DamageResistances["fire"], new StringName("half"),
            "提夫林主种族应配置火焰半伤。" );
        _test.Eq(race.RacialGrowthProfileId, new StringName("tiefling_growth"),
            "提夫林应绑定共享成长配置。" );
        _test.Eq(race.RacialGrantedSkills.Count, 0,
            "提夫林主种族不得自动授予技能。" );
        _test.False(race.TraitIds.Contains(new StringName("darkvision")),
            "darkvision仅是提夫林背景视野标签，不得进入人物effective trait详情。" );
        _test.True(race.VisionTags.Contains(new StringName("darkvision")),
            "移除darkvision effective trait后仍应保留提夫林背景视野标签。" );
        foreach (StringName removed in RemovedLegacyTraits)
            _test.False(race.TraitIds.Contains(removed),
                $"提夫林主种族不得继续引用旧 trait {removed}。" );

        AgeProfileDefinition ageProfile = catalog.AgeProfileDefs["tiefling_age_profile"];
        _test.Eq(ageProfile.CreationStageIds.Count, 1,
            "提夫林建卡年龄配置应只有一个可选阶段。" );
        _test.Eq(ageProfile.CreationStageIds[0], new StringName("adult"),
            "提夫林唯一建卡阶段应为 adult。" );
        _test.Eq(ageProfile.DefaultAgeByStage["adult"], 18,
            "提夫林 adult 建卡年龄应固定为18岁。" );
        AgeStageRuleDefinition youngAdult = ageProfile.StageRules.Single(
            stage => stage.StageId == new StringName("young_adult")
        );
        _test.False(youngAdult.SelectableInCreation,
            "提夫林 young_adult 阶段不得用于建卡。" );
        _test.True(ageProfile.StageRules.All(stage => stage.AttributeModifiers.Count == 0),
            "提夫林所有自然年龄阶段都不得附带衰老属性扣点。" );

        _test.True(catalog.RacialGrowthProfileDefs.TryGetValue(
                "tiefling_growth",
                out RacialGrowthProfileDefinition growth),
            "生产快照应发布 tiefling_growth。" );
        if (growth != null)
        {
            _test.Eq(growth.RaceId, new StringName("tiefling"),
                "tiefling_growth 应严格归属 tiefling。" );
            _test.Eq(growth.InitialPoints, 18, "提夫林初始G应为18。" );
            _test.Eq(growth.Cap, 18, "提夫林G上限应为18。" );
            _test.True(growth.Stages.Select(stage => stage.MinimumPoints)
                    .SequenceEqual(new[] { 0, 18 }),
                "提夫林成长配置应只发布G0/G18两个空档位。" );
            _test.True(growth.Stages.All(stage => stage.AttributeModifiers.Count == 0),
                "提夫林G0/G18成长档均不得携带属性修正。" );
        }

        foreach (var (subraceId, branchAttribute, branchTraitId) in TieflingBranches)
        {
            SubraceDefinition subrace = catalog.SubraceDefs[subraceId];
            _test.Eq(subrace.ParentRaceId, new StringName("tiefling"),
                $"{subraceId} 应严格归属 tiefling。" );
            _test.True(HasModifier(subrace.AttributeModifiers, branchAttribute, "flat", 2),
                $"{subraceId} 应提供 {branchAttribute}+2。" );
            _test.Eq(subrace.RacialGrantedSkills.Count, 0,
                $"{subraceId} 不得自动授予技能。" );
            foreach (StringName removed in RemovedLegacyTraits)
                _test.False(subrace.TraitIds.Contains(removed),
                    $"{subraceId} 不得继续引用旧 trait {removed}。" );
            if (branchTraitId != "")
                _test.True(subrace.TraitIds.Contains(branchTraitId),
                    $"{subraceId} 应声明新身份 trait {branchTraitId}。" );
        }
        _test.True(catalog.SubraceDefs["asmodeus_tiefling"].SaveAdvantageTags
                .Contains(new StringName("charm")),
            "阿斯摩蒂尔斯提夫林应声明魅惑豁免优势。" );

        using GDictionary ageBypass = BuildCreationPayload("asmodeus_tiefling");
        ageBypass["age_years"] = 24;
        ageBypass["biological_age_years"] = 24;
        _test.True(CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "tiefling_age_24_rejected", ageBypass, catalog) == null,
            "提夫林不得把固定18岁建卡年龄改成24岁。" );

        using GDictionary stageBypass = BuildCreationPayload("asmodeus_tiefling");
        stageBypass["natural_age_stage_id"] = "young_adult";
        stageBypass["effective_age_stage_id"] = "young_adult";
        _test.True(CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "tiefling_young_adult_rejected", stageBypass, catalog) == null,
            "提夫林不得通过提交 young_adult 绕过唯一 adult 建卡阶段。" );
    }

    private void TestSameRollAttributesAndResourceTraits()
    {
        foreach (var (subraceId, branchAttribute, _) in TieflingBranches)
        {
            PartyMemberState member = CreateMember(subraceId, 37);
            _test.True(member != null, $"{subraceId} 应可从生产快照正式创建。" );
            if (member == null)
                continue;

            foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
                _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(attributeId), 10,
                    $"{subraceId} 不得把身份加值烘焙进原始 {attributeId} 骰点。" );

            AttributeSnapshot direct = Snapshot(member);
            using CharacterManagementModule manager = BuildManager(BuildParty(member));
            AttributeSnapshot managed = manager.GetMemberAttributeSnapshot(member.member_id);
            foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            {
                int expected = attributeId == new StringName("willpower")
                        || attributeId == branchAttribute
                    ? 12
                    : 10;
                _test.Eq(direct.GetValue(attributeId), expected,
                    $"{subraceId} 同一组全10骰点经AttributeService后 {attributeId} 净值应为{expected}。" );
                _test.Eq(managed.GetValue(attributeId), expected,
                    $"CharacterManagementModule 应给出相同的 {subraceId} {attributeId} 净值。" );
            }

            _test.Eq(member.age_years, 18, $"{subraceId} 建卡叙事年龄应为18。" );
            _test.Eq(member.biological_age_years, 18, $"{subraceId} 建卡生理年龄应为18。" );
            _test.Eq(member.natural_age_stage_id, new StringName("adult"),
                $"{subraceId} 的18岁自然阶段应为adult。" );
            _test.Eq(member.racial_growth_profile_id, new StringName("tiefling_growth"),
                $"{subraceId} 应保存共享提夫林成长配置。" );
            _test.Eq(member.racial_growth_points, 18, $"{subraceId} 建卡G应为18。" );
            _test.Eq(member.racial_growth_year_boundary_world_step, 37,
                $"{subraceId} 应保存建卡成长年度游标。" );
            _test.Eq(member.progression.SkillsTyped.Count, 0,
                $"{subraceId} 不得因血统或旧种族法术标记自动获得技能。" );
        }

        PartyMemberState mephistopheles = CreateMember("mephistopheles_tiefling", 0);
        PartyMemberState zariel = CreateMember("zariel_tiefling", 0);
        if (mephistopheles == null || zariel == null)
        {
            _test.Fail("提夫林资源trait回归前置：墨菲斯托费利斯与扎瑞尔分支应正式建卡成功。" );
            return;
        }

        using (CharacterManagementModule manager = BuildManager(BuildParty(mephistopheles)))
        {
            _test.False(mephistopheles.progression.HasCombatResourceUnlocked("mp"),
                "炼狱奥术的10%上限修正不得自动解锁MP。" );
            _test.Eq(manager.GetMemberAttributeSnapshot(mephistopheles.member_id).GetValue("mp_max"), 0,
                "MP未解锁且基础池为0时，10%修正结果仍应为0。" );
            mephistopheles.progression.UnlockCombatResource("mp");
            mephistopheles.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
            mephistopheles.SetCurrentMp(7);
            _test.Eq(manager.GetMemberAttributeSnapshot(mephistopheles.member_id).GetValue("mp_max"), 22,
                "炼狱奥术应把已解锁的20点基础MP池修正为22。" );
            _test.Eq(mephistopheles.GetCurrentMp(), 7,
                "重新读取身份属性不得补满已经消耗的MP。" );
        }

        using (CharacterManagementModule manager = BuildManager(BuildParty(zariel)))
        {
            AttributeSnapshot snapshot = manager.GetMemberAttributeSnapshot(zariel.member_id);
            _test.Eq(snapshot.GetValue("stamina_max"), 106,
                "扎瑞尔分支体力应为基础94、力量+2派生增加2、战斗耐力再固定增加10，共106。" );
        }
        PartyMemberState asmodeus = CreateMember("asmodeus_tiefling", 0);
        using (CharacterManagementModule manager = BuildManager(BuildParty(asmodeus)))
            _test.Eq(manager.GetMemberAttributeSnapshot(asmodeus.member_id).GetValue("stamina_max"), 94,
                "非扎瑞尔分支不得获得固定体力+10。" );
    }

    private void TestGrowthAndAgeStayModifierFree()
    {
        PartyMemberState member = CreateMember("zariel_tiefling", 91);
        if (member == null)
        {
            _test.Fail("提夫林成长年龄回归前置：扎瑞尔分支应正式建卡成功。" );
            return;
        }

        AttributeSnapshot initial = Snapshot(member);
        _test.True(member.SetRacialGrowth("tiefling_growth", 18, 91),
            "提夫林应接受上限G18。" );
        _test.True(member.SetRacialGrowth("tiefling_growth", 18, 91),
            "重复设置同一G18状态应保持幂等。" );
        AssertSixAttributesEqual(initial, Snapshot(member),
            "重复G18不得叠加任何成长属性加值");
        _test.Eq(member.racial_growth_points, 18, "重复设置后提夫林G仍应为18。" );

        SetAge(member, 40);
        AttributeSnapshot mature = Snapshot(member);
        AssertSixAttributesEqual(initial, mature,
            "提夫林进入成熟年龄阶段不得产生属性扣点");
        SetAge(member, 90);
        AttributeSnapshot venerable = Snapshot(member);
        AssertSixAttributesEqual(initial, venerable,
            "提夫林进入较大生理年龄阶段也不得产生衰老扣点");
        _test.Eq(member.racial_growth_points, 18,
            "自然年龄变化不得反推或重复修改固定G18。" );
    }

    private void TestBattleProjectionDamageSaveAndRefresh()
    {
        PartyMemberState asmodeus = CreateMember("asmodeus_tiefling", 0);
        PartyMemberState mephistopheles = CreateMember("mephistopheles_tiefling", 0);
        PartyMemberState zariel = CreateMember("zariel_tiefling", 0);
        if (asmodeus == null || mephistopheles == null || zariel == null)
        {
            _test.Fail("提夫林战斗投影回归前置：三个分支都应正式建卡成功。" );
            return;
        }
        mephistopheles.progression.UnlockCombatResource("mp");
        mephistopheles.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
        mephistopheles.SetCurrentMp(7);

        PartyState party = BuildParty(asmodeus, mephistopheles, zariel);
        using CharacterManagementModule manager = BuildManager(party);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items,
                trait_defs: _content.Traits);
            IReadOnlyList<BattleUnitState> units = runtime._unit_factory.BuildAllyUnits(
                party, new GDictionary());
            BattleUnitState asmodeusUnit = units.Single(unit => unit.source_member_id == asmodeus.member_id);
            BattleUnitState mephistophelesUnit = units.Single(unit => unit.source_member_id == mephistopheles.member_id);
            BattleUnitState zarielUnit = units.Single(unit => unit.source_member_id == zariel.member_id);

            _test.Eq(asmodeusUnit.GetDamageResistanceTyped("fire"), new StringName("half"),
                "BattleUnitFactory应把提夫林火焰半伤投影到战斗单位。" );
            _test.True(asmodeusUnit.HasSaveAdvantageTag("charm"),
                "BattleUnitFactory应把阿斯摩蒂尔斯魅惑优势投影到单位。" );
            _test.False(mephistophelesUnit.HasSaveAdvantageTag("charm"),
                "魅惑优势不得串入墨菲斯托费利斯分支。" );
            _test.False(zarielUnit.HasSaveAdvantageTag("charm"),
                "魅惑优势不得串入扎瑞尔分支。" );

            AssertEffectiveTrait(mephistophelesUnit, "tiefling_infernal_arcana",
                "mephistopheles_tiefling");
            AssertEffectiveTrait(zarielUnit, "tiefling_battle_endurance",
                "zariel_tiefling");
            AssertInfernalArcanaCharacterDetail(mephistophelesUnit);
            foreach (BattleUnitState unit in units)
            {
                _test.True(unit.HasVisionTag("darkvision"),
                    $"{unit.source_member_id} 应保留提夫林背景darkvision视野标签。" );
                _test.False(unit.HasEffectiveTrait("darkvision"),
                    $"{unit.source_member_id} 的人物effective trait详情不得宣称未实现的darkvision能力。" );
                foreach (StringName removed in RemovedLegacyTraits)
                    _test.False(unit.HasEffectiveTrait(removed),
                        $"{unit.source_member_id} 的effective trait不得残留 {removed}。" );
            }

            _test.Eq(mephistophelesUnit.attribute_snapshot.GetValue("mp_max"), 22,
                "战斗工厂应投影炼狱奥术修正后的22点MP上限。" );
            mephistophelesUnit.SetCurrentMp(3);
            runtime._unit_factory.RefreshEquipmentProjection(mephistophelesUnit);
            _test.Eq(mephistophelesUnit.attribute_snapshot.GetValue("mp_max"), 22,
                "重复战斗投影不得再次叠加炼狱奥术百分比。" );
            _test.Eq(mephistophelesUnit.GetCurrentMp(), 3,
                "战斗投影刷新不得返还已消耗的MP。" );

            _test.Eq(zarielUnit.attribute_snapshot.GetValue("stamina_max"), 106,
                "战斗工厂应投影扎瑞尔的106点体力上限。" );
            zarielUnit.SetCurrentStamina(4);
            runtime._unit_factory.RefreshEquipmentProjection(zarielUnit);
            _test.Eq(zarielUnit.attribute_snapshot.GetValue("stamina_max"), 106,
                "重复战斗投影不得叠加第二次战斗耐力。" );
            _test.Eq(zarielUnit.GetCurrentStamina(), 4,
                "战斗投影刷新不得返还已消耗的体力。" );

            using var damage = new BattleDamageResolver();
            BattleUnitState source = BattleTestFixture.BuildUnit(
                "tiefling_damage_source", "enemy", Vector2I.Zero);
            try
            {
                asmodeusUnit.SetCurrentHp(asmodeusUnit.attribute_snapshot.GetValue("hp_max"));
                AttackEffectResolutionResult fire = damage.ResolveEffects(source, asmodeusUnit, new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "damage", damageTag: "fire", power: 9),
                });
                _test.Eq(fire.HpDamage, 4,
                    "正式伤害结算应把9点火焰伤害按提夫林半伤结算为4。" );

                asmodeusUnit.SetCurrentHp(asmodeusUnit.attribute_snapshot.GetValue("hp_max"));
                AttackEffectResolutionResult physical = damage.ResolveEffects(source, asmodeusUnit, new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "damage", damageTag: "physical_slash", power: 9),
                });
                _test.Eq(physical.HpDamage, 9,
                    "提夫林火焰抗性不得减少无关的9点物理伤害。" );
            }
            finally
            {
                BattleTestFixture.DisposeBattleUnit(source);
            }

            CombatEffectDefinition charm = TestSkillDefinitionProjection.BuildEffect(
                "damage", power: 1, damageTag: "psychic", saveTag: "charm",
                saveAbility: "willpower", saveDc: 15, saveDcMode: "fixed",
                savePartialOnSuccess: true);
            BattleSaveResult advantage = BattleSaveResolver.ResolveSaveResult(
                asmodeusUnit, asmodeusUnit, charm,
                BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 }));
            _test.Eq(advantage.AdvantageState, new StringName("advantage"),
                "正式豁免结算应识别阿斯摩蒂尔斯魅惑优势。" );
            _test.Eq(advantage.NaturalRoll, 17,
                "魅惑优势应从受控3/17投骰中取17。" );
            asmodeusUnit.AddSaveDisadvantageTagTyped("charm");
            BattleSaveResult cancelled = BattleSaveResolver.ResolveSaveResult(
                asmodeusUnit, asmodeusUnit, charm,
                BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 }));
            _test.Eq(cancelled.AdvantageState, new StringName("normal"),
                "魅惑优势与同标签劣势应抵消。" );
            _test.Eq(cancelled.NaturalRoll, 3,
                "优劣势抵消后应使用首骰，不能继续取高。" );
        }
        finally
        {
            runtime.dispose();
        }
    }

    private void TestDuplicateAndPartySaveRoundTrip()
    {
        var originals = TieflingBranches
            .Select((branch, index) => CreateMember(branch.SubraceId, 700 + index))
            .ToArray();
        if (originals.Any(member => member == null))
        {
            _test.Fail("提夫林保存回归前置：三个分支都应正式建卡成功。" );
            return;
        }

        PartyState party = BuildParty(originals);
        foreach (PartyMemberState original in originals)
        {
            PartyMemberState duplicate = original.DuplicateState();
            _test.Eq(duplicate.race_id, new StringName("tiefling"),
                "DuplicateState应保留提夫林种族。" );
            _test.Eq(duplicate.subrace_id, original.subrace_id,
                "DuplicateState应保留提夫林亚种。" );
            _test.Eq(duplicate.racial_growth_profile_id, new StringName("tiefling_growth"),
                "DuplicateState应保留共享成长配置。" );
            _test.Eq(duplicate.racial_growth_points, 18,
                "DuplicateState应保留固定G18。" );
            _test.Eq(duplicate.progression.SkillsTyped.Count, 0,
                "复制不得补发或重复发放提夫林技能。" );
        }

        using GodotProjectionLease<GDictionary> lease =
            party.ToDictionaryLease("run_tiefling_identity_regression.party_round_trip");
        PartyState restored = PartyState.FromDictionary(lease.Value);
        _test.True(restored != null, "提夫林PartyState当前JSON存档应可严格往返。" );
        if (restored == null)
            return;

        using CharacterManagementModule manager = BuildManager(restored);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items,
                trait_defs: _content.Traits);
            IReadOnlyList<BattleUnitState> units = runtime._unit_factory.BuildAllyUnits(
                restored, new GDictionary());
            _test.Eq(units.Count, 3,
                "PartyState存档往返不得丢失任一提夫林分支。" );
            foreach (var (subraceId, branchAttribute, branchTraitId) in TieflingBranches)
            {
                PartyMemberState restoredMember = restored.GetMemberStates()
                    .Single(member => member.subrace_id == subraceId);
                AttributeSnapshot snapshot = manager.GetMemberAttributeSnapshot(
                    restoredMember.member_id);
                _test.Eq(snapshot.GetValue("willpower"), 12,
                    $"存档往返后{subraceId}不得丢失意志+2。" );
                _test.Eq(snapshot.GetValue(branchAttribute), 12,
                    $"存档往返后{subraceId}不得丢失{branchAttribute}+2。" );
                _test.Eq(restoredMember.racial_growth_points, 18,
                    $"存档往返后{subraceId}应保留G18。" );
                _test.Eq(restoredMember.progression.SkillsTyped.Count, 0,
                    $"存档往返后{subraceId}仍不得自动获得技能。" );

                BattleUnitState unit = units.Single(candidate =>
                    candidate.source_member_id == restoredMember.member_id);
                if (branchTraitId != "")
                {
                    int occurrences = unit.GetEffectiveTraitsReadViewTyped().Instances.Count(
                        instance => instance.TraitId == branchTraitId);
                    _test.Eq(occurrences, 1,
                        $"存档往返后{branchTraitId}应恰好保留一份，不能丢失或重复。" );
                }
            }
        }
        finally
        {
            runtime.dispose();
        }
    }

    private void AssertEffectiveTrait(
        BattleUnitState unit,
        StringName traitId,
        StringName expectedSourceId
    )
    {
        BattleEffectiveTraitInstanceReadView instance = unit.GetEffectiveTraitsReadViewTyped()
            .Instances.FirstOrDefault(candidate => candidate.TraitId == traitId);
        _test.True(instance.IsPresent, $"战斗单位应包含effective trait {traitId}。" );
        if (!instance.IsPresent)
            return;
        _test.Eq(instance.SourceType, new StringName("identity"),
            $"{traitId} 应归属身份来源。" );
        _test.Eq(instance.SourceId, expectedSourceId,
            $"{traitId} 应保留亚种来源 {expectedSourceId}。" );
    }

    private void AssertInfernalArcanaCharacterDetail(BattleUnitState unit)
    {
        IReadOnlyList<GameRuntimeCharacterInfoEntry> entries =
            CharacterTraitDisplayText.BuildEntries(
                unit.GetEffectiveTraitsReadViewTyped().Instances,
                unit.GetEquipmentView(),
                _content.IdentityCatalog,
                id => _content.Traits.TryGetValue(id, out TraitDefinition trait) ? trait : null,
                id => _content.Skills.TryGetValue(id, out SkillDefinition skill) ? skill : null,
                id => _content.Items.TryGetValue(id, out ItemDefinition item) ? item : null
            );
        GameRuntimeCharacterInfoEntry arcana = entries.Single(
            entry => entry.Label == "炼狱奥术"
        );
        _test.True(arcana.Value.Contains("若已解锁 MP 池", StringComparison.Ordinal),
            "正式人物trait详情应把炼狱奥术表述为已解锁MP池上的条件增幅。" );
        _test.True(arcana.Value.Contains("本能力不解锁 MP 池", StringComparison.Ordinal),
            "正式人物trait详情必须明确炼狱奥术本身不解锁MP池。" );
        _test.False(entries.Any(entry => entry.Label == "黑暗视觉"),
            "正式人物trait详情不得把背景darkvision标签展示成已实现能力。" );
    }

    private PartyMemberState CreateMember(StringName subraceId, int worldStep) =>
        CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"tiefling_{subraceId}_{worldStep}",
            BuildCreationPayload(subraceId),
            _content.IdentityCatalog,
            creationWorldStep: worldStep
        );

    private GDictionary BuildCreationPayload(StringName subraceId) => new()
    {
        ["display_name"] = "Tiefling Identity Test",
        ["race_id"] = "tiefling",
        ["subrace_id"] = subraceId,
        ["age_years"] = 18,
        ["biological_age_years"] = 18,
        ["astral_memory_years"] = 0,
        ["birth_at_world_step"] = 0,
        ["age_profile_id"] = "tiefling_age_profile",
        ["natural_age_stage_id"] = "adult",
        ["effective_age_stage_id"] = "adult",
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

    private AttributeSnapshot Snapshot(PartyMemberState member)
    {
        var service = new AttributeService();
        service.SetupContext(CharacterCreationService.BuildCreationAttributeContext(
            member, _content.IdentityCatalog));
        return service.GetSnapshot();
    }

    private void SetAge(PartyMemberState member, int age)
    {
        AgeProfileDefinition profile = RacialGrowthRules.ResolveAgeProfile(
            _content.IdentityCatalog, member.race_id, member.subrace_id);
        StringName stage = RacialGrowthRules.ResolveNaturalAgeStage(profile, age);
        member.SetAgeProjection(age, age, 0, 0);
        member.SetAgeStageProjection(profile.ProfileId, stage, stage, "", "");
    }

    private void AssertSixAttributesEqual(
        AttributeSnapshot expected,
        AttributeSnapshot actual,
        string label
    )
    {
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            _test.Eq(actual.GetValue(attributeId), expected.GetValue(attributeId),
                $"{label}：{attributeId}。" );
    }

    private CharacterManagementModule BuildManager(PartyState party)
    {
        var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        return manager;
    }

    private static PartyState BuildParty(params PartyMemberState[] members)
    {
        var party = new PartyState();
        foreach (PartyMemberState member in members)
        {
            party.SetMemberState(member);
            party.active_member_ids.Add(member.member_id);
        }
        if (members.Length > 0)
        {
            party.leader_member_id = members[0].member_id;
            party.main_character_member_id = members[0].member_id;
        }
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
        && modifier.Value == value);
}
