using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_dragonborn_identity_regression : LifecycleTestSceneTree
{
    private static readonly (
        StringName SubraceId,
        int Strength,
        int Agility,
        int Constitution,
        int Perception,
        int Intelligence,
        int Willpower,
        int BirthHp,
        int Stamina,
        StringName TraitId,
        StringName BreathSkillId,
        StringName ResistanceTag
    )[] Branches =
    {
        ("black_dragonborn", 11, 11, 12, 10, 10, 10, 20, 106,
            "dragonborn_black_thick_scales", "dragon_breath_acid_line", "acid"),
        ("blue_dragonborn", 10, 10, 11, 11, 12, 11, 18, 99,
            "dragonborn_blue_energy_reserve", "dragon_breath_lightning_line", "lightning"),
        ("brass_dragonborn", 10, 11, 11, 10, 11, 12, 18, 100,
            "dragonborn_brass_guarded_mind", "dragon_breath_fire_line", "fire"),
        ("bronze_dragonborn", 12, 10, 12, 11, 10, 10, 20, 106,
            "dragonborn_bronze_steadfast_body", "dragon_breath_lightning_line", "lightning"),
        ("copper_dragonborn", 10, 12, 11, 10, 11, 10, 18, 101,
            "dragonborn_copper_agile_steps", "dragon_breath_acid_line", "acid"),
        ("gold_dragonborn", 11, 10, 11, 10, 11, 13, 18, 100,
            "dragonborn_gold_draconic_composure", "dragon_breath_fire_cone", "fire"),
        ("green_dragonborn", 10, 11, 11, 11, 12, 10, 18, 100,
            "dragonborn_green_illusion_insight", "dragon_breath_poison_cone", "poison"),
        ("red_dragonborn", 13, 10, 12, 10, 10, 10, 20, 117,
            "dragonborn_red_burning_endurance", "dragon_breath_fire_cone", "fire"),
        ("silver_dragonborn", 10, 10, 12, 11, 10, 12, 22, 104,
            "dragonborn_silver_frostscale_resilience", "dragon_breath_freeze_cone", "freeze"),
        ("white_dragonborn", 12, 10, 12, 10, 10, 10, 20, 106,
            "dragonborn_white_tundra_hunter", "dragon_breath_freeze_cone", "freeze"),
    };

    private static readonly (
        StringName SkillId,
        StringName DamageTag,
        StringName AreaPattern
    )[] BreathSkills =
    {
        ("dragon_breath_acid_line", "acid", "line"),
        ("dragon_breath_lightning_line", "lightning", "line"),
        ("dragon_breath_fire_line", "fire", "line"),
        ("dragon_breath_fire_cone", "fire", "cone"),
        ("dragon_breath_poison_cone", "poison", "cone"),
        ("dragon_breath_freeze_cone", "freeze", "cone"),
    };

    private readonly TestHarness _test = new();
    private ContentSnapshot _content;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            TestProductionDefinitionsAndTenColorCreation();
            TestResourceTraitsAndRefreshDoNotRefill();
            TestDefenseComponentsAndSaveAdvantages();
            TestBronzeForcedMoveReduction();
            TestWhiteMovementAcrossRealTurns();
            TestDragonBreathDefinitionsAndRuntimeUse();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Dragonborn identity regression"));
        }
    }

    private void TestProductionDefinitionsAndTenColorCreation()
    {
        ProgressionIdentityCatalogData catalog = _content.IdentityCatalog;
        _test.True(catalog.RaceDefs.TryGetValue("dragonborn", out RaceDefinition race),
            "生产快照应发布dragonborn种族定义。" );
        if (race == null)
            return;

        _test.Eq(race.HitDieSides, 12, "龙裔应使用d12种族生命骰。" );
        _test.Eq(race.AttributeModifiers.Count, 0,
            "龙裔主种族不得重复携带十色各自的六维修正。" );
        _test.Eq(race.RacialGrowthProfileId, new StringName("dragonborn_growth"),
            "龙裔主种族应绑定dragonborn_growth。" );

        AgeProfileDefinition ageProfile = catalog.AgeProfileDefs["dragonborn_age_profile"];
        _test.Eq(ageProfile.CreationStageIds.Count, 1,
            "龙裔建卡年龄配置应只有一个可选阶段。" );
        _test.Eq(ageProfile.CreationStageIds[0], new StringName("adult"),
            "龙裔唯一建卡阶段应为adult。" );
        _test.Eq(ageProfile.DefaultAgeByStage["adult"], 18,
            "龙裔adult建卡年龄应固定为18岁。" );

        _test.True(catalog.RacialGrowthProfileDefs.TryGetValue(
                "dragonborn_growth", out RacialGrowthProfileDefinition growth),
            "生产快照应发布dragonborn_growth。" );
        if (growth != null)
        {
            _test.Eq(growth.RaceId, new StringName("dragonborn"),
                "dragonborn_growth应严格归属dragonborn。" );
            _test.Eq(growth.InitialPoints, 15, "龙裔初始G应为15。" );
            _test.Eq(growth.Cap, 15, "龙裔G上限应为15。" );
            _test.True(growth.Stages.Select(stage => stage.MinimumPoints)
                    .SequenceEqual(new[] { 0, 15 }),
                "龙裔成长配置应只发布G0/G15两个档位。" );
            _test.True(growth.Stages.All(stage => stage.AttributeModifiers.Count == 0),
                "龙裔G0/G15均不得重复发放属性。" );
        }

        foreach (var branch in Branches)
        {
            SubraceDefinition subrace = catalog.SubraceDefs[branch.SubraceId];
            _test.Eq(subrace.ParentRaceId, new StringName("dragonborn"),
                $"{branch.SubraceId}应严格归属dragonborn。" );
            _test.True(subrace.TraitIds.Contains(branch.TraitId),
                $"{branch.SubraceId}应声明独立专长{branch.TraitId}。" );
            _test.Eq(subrace.DamageResistances[branch.ResistanceTag], new StringName("half"),
                $"{branch.SubraceId}应保留{branch.ResistanceTag}半伤。" );
            _test.Eq(subrace.RacialGrantedSkills.Count, 1,
                $"{branch.SubraceId}应且仅应授予一项龙息。" );
            RacialGrantedSkillDefinition grant = subrace.RacialGrantedSkills.Single();
            _test.Eq(grant.SkillId, branch.BreathSkillId,
                $"{branch.SubraceId}应授予对应龙息。" );
            _test.Eq(grant.MinimumSkillLevel, 1,
                $"{branch.SubraceId}龙息起始等级应为1。" );
            _test.Eq(grant.ChargeKind, new StringName("per_battle"),
                $"{branch.SubraceId}龙息应使用每战次数。" );
            _test.Eq(grant.Charges, 1,
                $"{branch.SubraceId}龙息每战应只有1次。" );

            int[] expectedScores =
            {
                branch.Strength,
                branch.Agility,
                branch.Constitution,
                branch.Perception,
                branch.Intelligence,
                branch.Willpower,
            };
            StringName[] baseAttributeIds = UnitBaseAttributes.GetBaseAttributeIdsTyped().ToArray();
            _test.Eq(subrace.AttributeModifiers.Count,
                expectedScores.Count(value => value != 10),
                $"{branch.SubraceId}不得携带遗漏或额外的六维修正。" );
            for (int index = 0; index < baseAttributeIds.Length; index++)
            {
                if (expectedScores[index] == 10)
                    continue;
                _test.True(HasModifier(subrace.AttributeModifiers, baseAttributeIds[index],
                        "flat", expectedScores[index] - 10),
                    $"{branch.SubraceId}应配置{baseAttributeIds[index]}净修正。" );
            }

            PartyMemberState member = CreateMember(branch.SubraceId, 37);
            _test.True(member != null, $"{branch.SubraceId}应可从生产快照正式创建。" );
            if (member == null)
                continue;

            AttributeSnapshot snapshot = Snapshot(member);
            for (int index = 0; index < baseAttributeIds.Length; index++)
            {
                _test.Eq(member.progression.unit_base_attributes
                        .GetAttributeValue(baseAttributeIds[index]), 10,
                    $"{branch.SubraceId}不得把身份加值烘焙进原始{baseAttributeIds[index]}骰点。" );
                _test.Eq(snapshot.GetValue(baseAttributeIds[index]), expectedScores[index],
                    $"{branch.SubraceId}的{baseAttributeIds[index]}最终值不符。" );
            }
            _test.Eq(member.age_years, 18, $"{branch.SubraceId}叙事年龄应为18。" );
            _test.Eq(member.biological_age_years, 18,
                $"{branch.SubraceId}生理年龄应为18。" );
            _test.Eq(member.natural_age_stage_id, new StringName("adult"),
                $"{branch.SubraceId}的18岁自然阶段应为adult。" );
            _test.Eq(member.racial_growth_profile_id, new StringName("dragonborn_growth"),
                $"{branch.SubraceId}应保存dragonborn_growth。" );
            _test.Eq(member.racial_growth_points, 15,
                $"{branch.SubraceId}建卡G应为15。" );
            _test.Eq(member.racial_growth_year_boundary_world_step, 37,
                $"{branch.SubraceId}应保存建卡成长年度游标。" );
            _test.Eq(member.GetCurrentHp(), branch.BirthHp,
                $"{branch.SubraceId}应按最终体质与d12初始化出生HP。" );
            _test.Eq(snapshot.GetValue("hp_max"), branch.BirthHp,
                $"{branch.SubraceId}出生HP上限不符。" );
            _test.Eq(snapshot.GetValue("stamina_max"), branch.Stamina,
                $"{branch.SubraceId}体力上限不符。" );

            UnitSkillProgress progress = member.progression.GetSkillProgress(branch.BreathSkillId);
            _test.True(progress?.is_learned == true,
                $"{branch.SubraceId}应通过正式建卡真实学会龙息。" );
            _test.Eq(progress?.skill_level ?? -1, 1,
                $"{branch.SubraceId}龙息应以1级授予。" );
            _test.Eq(progress?.granted_source_type ?? new StringName(""),
                UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Subrace),
                $"{branch.SubraceId}龙息来源应为subrace。" );
            _test.Eq(progress?.granted_source_id ?? new StringName(""), branch.SubraceId,
                $"{branch.SubraceId}龙息应保留具体亚种来源。" );
        }

        using GDictionary ageBypass = BuildCreationPayload("black_dragonborn");
        ageBypass["age_years"] = 16;
        ageBypass["biological_age_years"] = 16;
        _test.True(CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "dragonborn_age_16_rejected", ageBypass, catalog) == null,
            "龙裔不得用旧16岁输入绕过固定18岁建卡年龄。" );
    }

    private void TestResourceTraitsAndRefreshDoNotRefill()
    {
        PartyMemberState blue = CreateMember("blue_dragonborn", 0);
        PartyMemberState red = CreateMember("red_dragonborn", 0);
        PartyMemberState silver = CreateMember("silver_dragonborn", 0);
        if (blue == null || red == null || silver == null)
        {
            _test.Fail("龙裔资源专长回归前置：蓝、红、银龙裔应正式建卡成功。" );
            return;
        }

        using (CharacterManagementModule blueManager = BuildManager(BuildParty(blue)))
        {
            _test.False(blue.progression.HasCombatResourceUnlocked("mp"),
                "蓝龙裔的MP上限百分比不得自动解锁MP。" );
            _test.Eq(blueManager.GetMemberAttributeSnapshot(blue.member_id).GetValue("mp_max"), 0,
                "蓝龙裔MP未解锁时上限应保持0。" );
            blue.progression.UnlockCombatResource("mp");
            blue.progression.unit_base_attributes.SetAttributeValue("mp_max", 20);
            blue.SetCurrentMp(7);
            _test.Eq(blueManager.GetMemberAttributeSnapshot(blue.member_id).GetValue("mp_max"), 22,
                "蓝龙裔已解锁的20点基础MP应增至22。" );
            _test.Eq(blue.GetCurrentMp(), 7,
                "读取蓝龙裔身份属性不得补满已消耗MP。" );
        }

        PartyState party = BuildParty(blue, red, silver);
        using CharacterManagementModule manager = BuildManager(party);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items,
                trait_defs: _content.Traits);
            IReadOnlyList<BattleUnitState> units = runtime._unit_factory.BuildAllyUnits(
                party, new GDictionary());
            BattleUnitState blueUnit = units.Single(unit => unit.source_member_id == blue.member_id);
            BattleUnitState redUnit = units.Single(unit => unit.source_member_id == red.member_id);
            BattleUnitState silverUnit = units.Single(unit => unit.source_member_id == silver.member_id);

            _test.Eq(blueUnit.attribute_snapshot.GetValue("mp_max"), 22,
                "战斗工厂应投影蓝龙裔22点MP上限。" );
            blueUnit.SetCurrentMp(3);
            runtime._unit_factory.RefreshEquipmentProjection(blueUnit);
            _test.Eq(blueUnit.attribute_snapshot.GetValue("mp_max"), 22,
                "刷新不得重复叠加蓝龙裔MP百分比。" );
            _test.Eq(blueUnit.GetCurrentMp(), 3,
                "刷新不得返还蓝龙裔已消耗MP。" );

            _test.Eq(redUnit.attribute_snapshot.GetValue("stamina_max"), 117,
                "战斗工厂应投影红龙裔派生体力与固定+10。" );
            redUnit.SetCurrentStamina(4);
            runtime._unit_factory.RefreshEquipmentProjection(redUnit);
            _test.Eq(redUnit.attribute_snapshot.GetValue("stamina_max"), 117,
                "刷新不得重复叠加红龙裔体力+10。" );
            _test.Eq(redUnit.GetCurrentStamina(), 4,
                "刷新不得返还红龙裔已消耗体力。" );

            _test.Eq(silverUnit.attribute_snapshot.GetValue("hp_max"), 22,
                "银龙裔20点基础出生HP应由普通百分比池向下取整为22。" );
            silverUnit.SetCurrentHp(4);
            runtime._unit_factory.RefreshEquipmentProjection(silverUnit);
            runtime._unit_factory.RefreshEquipmentProjection(silverUnit);
            _test.Eq(silverUnit.attribute_snapshot.GetValue("hp_max"), 22,
                "重复刷新不得把银龙裔HP百分比再次叠加。" );
            _test.Eq(silverUnit.GetCurrentHp(), 4,
                "刷新不得返还银龙裔已损失HP。" );
        }
        finally
        {
            runtime.Dispose();
        }
    }

    private void TestDefenseComponentsAndSaveAdvantages()
    {
        PartyMemberState black = CreateMember("black_dragonborn", 0);
        PartyMemberState copper = CreateMember("copper_dragonborn", 0);
        PartyMemberState brass = CreateMember("brass_dragonborn", 0);
        PartyMemberState gold = CreateMember("gold_dragonborn", 0);
        PartyMemberState green = CreateMember("green_dragonborn", 0);
        if (new[] { black, copper, brass, gold, green }.Any(member => member == null))
        {
            _test.Fail("龙裔防御与豁免回归前置：黑、铜、黄铜、金、绿龙裔应正式建卡成功。" );
            return;
        }

        PartyState party = BuildParty(black, copper, brass, gold, green);
        using CharacterManagementModule manager = BuildManager(party);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items,
                trait_defs: _content.Traits);
            IReadOnlyList<BattleUnitState> units = runtime._unit_factory.BuildAllyUnits(
                party, new GDictionary());
            BattleUnitState blackUnit = FindUnit(units, black);
            BattleUnitState copperUnit = FindUnit(units, copper);
            BattleUnitState brassUnit = FindUnit(units, brass);
            BattleUnitState goldUnit = FindUnit(units, gold);
            BattleUnitState greenUnit = FindUnit(units, green);

            _test.Eq(blackUnit.attribute_snapshot.GetValue(
                    AttributeContentRules.NaturalArmorAcBonus), 1,
                "黑龙裔应投影自然护甲AC+1。" );
            _test.Eq(blackUnit.attribute_snapshot.GetValue(AttributeContentRules.DodgeBonus), 0,
                "黑龙裔不得取得铜龙裔闪避AC。" );
            _test.Eq(copperUnit.attribute_snapshot.GetValue(
                    AttributeContentRules.NaturalArmorAcBonus), 0,
                "铜龙裔不得取得黑龙裔自然护甲。" );
            _test.Eq(copperUnit.attribute_snapshot.GetValue(AttributeContentRules.DodgeBonus), 1,
                "铜龙裔应投影闪避AC+1。" );

            using var resolver = new BattleHitResolver();
            BattleUnitState source = BattleTestFixture.BuildUnit(
                "dragonborn_defense_source", "enemy", Vector2I.Zero);
            try
            {
                source.SetFacing(BattleFacing.East);
                blackUnit.SetAnchorCoord(new Vector2I(2, 0));
                blackUnit.SetFacing(BattleFacing.West);
                copperUnit.SetAnchorCoord(new Vector2I(2, 0));
                copperUnit.SetFacing(BattleFacing.West);
                // AttributeService uses the project-wide base AC of 8.
                _test.Eq(TargetAc(resolver, source, blackUnit, "normal"), 9,
                    "黑龙裔普通AC应保留自然护甲+1。" );
                _test.Eq(TargetAc(resolver, source, blackUnit, "touch"), 8,
                    "黑龙裔接触AC应忽略自然护甲。" );
                _test.Eq(TargetAc(resolver, source, blackUnit, "flat_footed"), 9,
                    "黑龙裔措手不及AC应保留自然护甲。" );
                _test.Eq(TargetAc(resolver, source, copperUnit, "normal"), 10,
                    "铜龙裔普通AC应保留敏捷与闪避。" );
                _test.Eq(TargetAc(resolver, source, copperUnit, "touch"), 10,
                    "铜龙裔接触AC应保留闪避。" );
                _test.Eq(TargetAc(resolver, source, copperUnit, "flat_footed"), 8,
                    "铜龙裔措手不及AC应移除正敏捷与闪避。" );
            }
            finally
            {
                BattleTestFixture.DisposeBattleUnit(source);
            }

            AssertActualSaveAdvantage(brassUnit, "charm", "黄铜龙裔");
            AssertActualSaveAdvantage(goldUnit, "frightened", "金龙裔普通恐惧");
            AssertActualSaveAdvantage(goldUnit, "dragon_frightful_presence", "金龙裔龙威");
            AssertActualSaveAdvantage(greenUnit, "illusion", "绿龙裔");
        }
        finally
        {
            runtime.Dispose();
        }
    }

    private void TestBronzeForcedMoveReduction()
    {
        SkillDefinition windSkill = _content.Skills["mage_gust_of_wind"];
        CombatEffectDefinition oneCellWind = windSkill.CombatProfile.EffectDefinitions
            .Single(effect => effect.ForcedMoveModeKind == BattleForcedMoveMode.WindPush
                && effect.IsUnlockedAtSkillLevel(0));
        BattleUnitState bronze = BuildProjectedUnit("bronze_dragonborn", out var manager,
            out var projectionRuntime);
        if (bronze == null)
        {
            _test.Fail("青铜龙裔强制位移回归前置：正式战斗投影应成功。" );
            manager?.Dispose();
            projectionRuntime?.Dispose();
            return;
        }
        bronze.SetAnchorCoord(new Vector2I(3, 2));
        _test.Eq(BattleForcedMoveResistanceRules.GetReduction(bronze), 1,
            "青铜龙裔正式战斗投影应生成1格强制位移减免。" );
        BattleUnitState windSource = BattleTestFixture.BuildUnit(
            "bronze_wind_source", "enemy", new Vector2I(1, 2));
        using (BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "bronze_wind_reduction", new Vector2I(8, 5), new[] { bronze }, new[] { windSource }))
        {
            using var batch = new BattleEventBatch();
            int moved = fixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
                windSource,
                bronze,
                oneCellWind,
                batch,
                BattleForcedMoveContext.FromDirection(Vector2I.Right),
                BattleSaveContext.WithSaveRollOverride(1, windSkill.SkillId)
            );
            _test.Eq(moved, 0,
                "青铜龙裔应把正式强风术1格推动降至0格。" );
            _test.Eq(bronze.GetAnchorCoord(), new Vector2I(3, 2),
                "减至0格后青铜龙裔应保持原位。" );
        }
        projectionRuntime.Dispose();
        manager.Dispose();

        SkillDefinition pullSkill = _content.Skills["mage_voltage_hook"];
        CombatEffectDefinition twoCellPull = pullSkill.CombatProfile.EffectDefinitions
            .Single(effect => effect.ForcedMoveModeKind == BattleForcedMoveMode.AirbornePull
                && effect.IsUnlockedAtSkillLevel(5));
        BattleUnitState friendlyBronze = BuildProjectedUnit("bronze_dragonborn",
            out manager, out projectionRuntime);
        if (friendlyBronze == null)
        {
            _test.Fail("青铜龙裔友方牵引回归前置：正式战斗投影应成功。" );
            manager?.Dispose();
            projectionRuntime?.Dispose();
            return;
        }
        friendlyBronze.SetAnchorCoord(new Vector2I(4, 2));
        BattleUnitState pullSource = BattleTestFixture.BuildUnit(
            "bronze_friendly_pull_source", "player", new Vector2I(0, 2));
        friendlyBronze.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "shocked",
            stacks = 1,
            duration = 30,
            source_unit_id = pullSource.unit_id,
        });
        using (BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "bronze_friendly_pull", new Vector2I(8, 5),
            new[] { pullSource, friendlyBronze }, Array.Empty<BattleUnitState>()))
        {
            using var batch = new BattleEventBatch();
            int moved = fixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
                pullSource,
                friendlyBronze,
                twoCellPull,
                batch,
                BattleForcedMoveContext.FromDestination(new Vector2I(3, 2))
            );
            _test.Eq(moved, 1,
                "青铜龙裔应把正式2格空中牵引减为1格，且友方来源同样生效。" );
            _test.Eq(friendlyBronze.GetAnchorCoord(), new Vector2I(3, 2),
                "友方牵引后青铜龙裔应只向施法者接近1格。" );
        }
        projectionRuntime.Dispose();
        manager.Dispose();
    }

    private void TestWhiteMovementAcrossRealTurns()
    {
        BattleUnitState white = BuildProjectedUnit("white_dragonborn", out var manager,
            out var projectionRuntime);
        if (white == null)
        {
            _test.Fail("白龙裔移动回归前置：正式战斗投影应成功。" );
            manager?.Dispose();
            projectionRuntime?.Dispose();
            return;
        }

        white.SetAnchorCoord(new Vector2I(1, 1));
        BattleUnitState enemy = BattleTestFixture.BuildUnit(
            "white_movement_enemy", "enemy", new Vector2I(6, 2));
        using (BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "white_movement_turn", new Vector2I(8, 4), new[] { white }, new[] { enemy }))
        {
            _test.Eq(white.GetMovePointCapacity(), 3,
                "白龙裔战斗移动容量应为3。" );
            _test.Eq(white.GetCurrentMovePoints(), 3,
                "白龙裔建战初始移动点应填充到3。" );

            Vector2I destination = new(4, 1);
            BattleMovePathResult path = fixture.Runtime._movement_service
                .ResolveMovePathResultTyped(white, destination);
            _test.True(path.Allowed,
                "白龙裔应可通过正式寻路到达3格外的空地。" );
            _test.Eq(path.Cost, 3,
                "白龙裔的直线3格正式路径应消耗3点移动力。" );
            IssueMove(fixture, white, destination);
            _test.Eq(white.GetCurrentMovePoints(), 0,
                "白龙裔应能以3格真实路径完整消费3点移动力。" );

            projectionRuntime._unit_factory.RefreshEquipmentProjection(white);
            _test.Eq(white.GetMovePointCapacity(), 3,
                "刷新后白龙裔移动容量应保持3。" );
            _test.Eq(white.GetCurrentMovePoints(), 0,
                "刷新不得返还白龙裔本回合已消耗的移动力。" );

            EndManualTurn(fixture, white);
            ActivateReadyUnitThroughTimeline(fixture, white);
            _test.Eq(white.GetCurrentMovePoints(), 3,
                "白龙裔下一回合应通过正式timeline恢复到容量3。" );
        }
        projectionRuntime.Dispose();
        manager.Dispose();
    }

    private void TestDragonBreathDefinitionsAndRuntimeUse()
    {
        foreach (var spec in BreathSkills)
        {
            _test.True(_content.Skills.TryGetValue(spec.SkillId, out SkillDefinition skill),
                $"生产快照应发布龙息{spec.SkillId}。" );
            if (skill?.CombatProfile == null)
                continue;
            _test.Eq(skill.LearnSource, new StringName("subrace"),
                $"{spec.SkillId}应由亚种授予。" );
            _test.Eq(skill.CombatProfile.ApCost, 1,
                $"{spec.SkillId}应消耗1 AP。" );
            _test.Eq(skill.CombatProfile.MpCost, 0,
                $"{spec.SkillId}应消耗0 MP。" );
            _test.Eq(skill.CombatProfile.CooldownTu, 0,
                $"{spec.SkillId}应保持0冷却。" );
            _test.Eq(skill.CombatProfile.AreaPattern, spec.AreaPattern,
                $"{spec.SkillId}应保留正式范围形状。" );
            CombatEffectDefinition damage = skill.CombatProfile.EffectDefinitions
                .Single(effect => effect.EffectKind == BattleEffectKind.Damage);
            _test.Eq(damage.Power, 12, $"{spec.SkillId}基础伤害应为12。" );
            _test.Eq(damage.DamageTag, spec.DamageTag,
                $"{spec.SkillId}伤害标签不符。" );
            _test.Eq(damage.SaveDc, 12, $"{spec.SkillId}应使用固定DC12。" );
            _test.Eq(damage.SaveAbility, new StringName("constitution"),
                $"{spec.SkillId}应使用体质豁免。" );
            _test.True(damage.SavePartialOnSuccess,
                $"{spec.SkillId}豁免成功应承受一半伤害。" );
        }

        foreach (var spec in BreathSkills)
        {
            StringName subraceId = Branches.First(branch => branch.BreathSkillId == spec.SkillId)
                .SubraceId;
            AssertDragonBreathRuntimeUse(subraceId, spec.SkillId);
        }
    }

    private void AssertDragonBreathRuntimeUse(StringName subraceId, StringName skillId)
    {
        BattleUnitState caster = BuildProjectedUnit(subraceId, out var manager,
            out var projectionRuntime);
        if (caster == null)
        {
            _test.Fail($"{subraceId}龙息运行时回归前置：正式战斗投影应成功。" );
            manager?.Dispose();
            projectionRuntime?.Dispose();
            return;
        }
        caster.SetAnchorCoord(new Vector2I(1, 2));
        caster.SetCurrentAp(2);
        BattleUnitState target = BattleTestFixture.BuildUnit(
            $"{subraceId}_breath_target", "enemy", new Vector2I(2, 2), currentHp: 50);

        using (BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            $"{subraceId}_breath", new Vector2I(7, 5), new[] { caster }, new[] { target }))
        {
            fixture.Runtime.setup(null, _content.Skills);
            fixture.Runtime.SetupStateForTests(fixture.State);
            fixture.State.active_unit_id = caster.unit_id;
            StringName chargeKey = new($"racial_skill_{skillId}");
            _test.Eq(caster.GetKnownSkillLevelTyped(skillId, -1), 1,
                $"{subraceId}战斗投影应保留1级龙息。" );
            _test.Eq(caster.GetPerBattleChargeTyped(chargeKey, -1), 1,
                $"{subraceId}开战时应初始化1次龙息。" );

            BattleCommand command = BuildGroundSkillCommand(
                caster.unit_id, skillId, target.GetAnchorCoord());
            try
            {
                BattlePreview preview = fixture.Runtime.PreviewCommand(command);
                _test.True(preview?.allowed == true,
                    $"{subraceId}剩余1次时应可正常预览龙息。" );
                BattleTestFixture.DisposeBattlePreview(preview);

                int hpBefore = target.GetCurrentHp();
                int mpBefore = caster.GetCurrentMp();
                using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
                _test.True(target.GetCurrentHp() < hpBefore,
                    $"{subraceId}龙息应通过正式地面技能路径造成伤害。" );
                _test.Eq(caster.GetCurrentAp(), 1,
                    $"{subraceId}龙息应实际消耗1 AP。" );
                _test.Eq(caster.GetCurrentMp(), mpBefore,
                    $"{subraceId}龙息MP0不得改变当前MP。" );
                _test.Eq(caster.GetPerBattleChargeTyped(chargeKey, -1), 0,
                    $"{subraceId}龙息施放后应耗尽每战次数。" );

                projectionRuntime._unit_factory.RefreshEquipmentProjection(caster);
                _test.Eq(caster.GetPerBattleChargeTyped(chargeKey, -1), 0,
                    $"{subraceId}普通投影刷新不得补回龙息次数。" );
                _test.Eq(caster.GetCurrentAp(), 1,
                    $"{subraceId}普通投影刷新不得补回AP。" );

                fixture.State.phase = "unit_acting";
                fixture.State.active_unit_id = caster.unit_id;
                BattlePreview depleted = fixture.Runtime.PreviewCommand(command);
                _test.True(depleted != null && !depleted.allowed,
                    $"{subraceId}龙息用尽后应在正式预览拒绝第二次施放。" );
                BattleTestFixture.DisposeBattlePreview(depleted);
                _test.Eq(fixture.Runtime.GetSkillCastBlockReason(
                        caster, _content.Skills[skillId]),
                    BattleSkillCastBlockReasonKind.RacialSkillPerBattleChargeDepleted,
                    $"{subraceId}龙息用尽应返回稳定的次数耗尽原因。" );
            }
            finally
            {
                BattleTestFixture.DisposeBattleCommand(command);
            }
        }
        projectionRuntime.Dispose();
        manager.Dispose();
    }

    private void AssertActualSaveAdvantage(
        BattleUnitState unit,
        StringName saveTag,
        string label
    )
    {
        CombatEffectDefinition effect = _content.Skills.Values
            .Where(skill => skill.CombatProfile != null)
            .SelectMany(skill => skill.CombatProfile.EffectDefinitions)
            .FirstOrDefault(candidate => candidate.SaveTag == saveTag
                && BattleSaveResolver.ResolveSaveDc(unit, candidate) > 0);
        _test.True(effect != null, $"{label}应能找到正式{saveTag}豁免效果。" );
        if (effect == null)
            return;

        _test.True(unit.HasSaveAdvantageTag(saveTag),
            $"{label}应投影{saveTag}豁免优势。" );
        BattleSaveResult advantage = BattleSaveResolver.ResolveSaveResult(
            unit, unit, effect, BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 }));
        _test.False(advantage.Immune,
            $"{label}优势应正常投骰，不能变成免疫。" );
        _test.Eq(advantage.AdvantageState, new StringName("advantage"),
            $"{label}应由正式豁免结算识别为优势。" );
        _test.Eq(advantage.NaturalRoll, 17,
            $"{label}优势应从受控3/17中取17。" );

        unit.AddSaveDisadvantageTagTyped(saveTag);
        BattleSaveResult cancelled = BattleSaveResolver.ResolveSaveResult(
            unit, unit, effect, BattleSaveContext.WithSaveRollOverrides(new[] { 3, 17 }));
        _test.Eq(cancelled.AdvantageState, new StringName("normal"),
            $"{label}的同标签优势与劣势应抵消。" );
        _test.Eq(cancelled.NaturalRoll, 3,
            $"{label}优劣势抵消后应使用首骰。" );
    }

    private int TargetAc(
        BattleHitResolver resolver,
        BattleUnitState source,
        BattleUnitState target,
        StringName mode
    )
    {
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
            $"dragonborn_defense_{mode}",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                $"dragonborn_defense_{mode}", attackDefenseMode: mode));
        AttackCheckInput check = resolver.BuildSkillDefinitionAttackCheck(
            source, target, skill, 0, 0);
        _test.Eq(check.AttackSide, BattleAttackSide.Front,
            $"{mode}防御探针必须从目标正面攻击。" );
        _test.Eq(check.FacingArmorClassPenalty, 0,
            $"{mode}防御探针不得混入侧面或背面AC惩罚。" );
        return check.TargetArmorClass;
    }

    private void IssueMove(
        BattleTestFixture fixture,
        BattleUnitState unit,
        Vector2I destination
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = unit.unit_id,
            target_coord = destination,
        };
        try
        {
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.Eq(unit.GetAnchorCoord(), destination,
                "白龙裔真实移动命令应到达3格路径终点。" );
            _test.True(batch != null
                    && batch.Presentations<BattleMovementPresentation>().Count > 0,
                "白龙裔真实移动命令应发布移动事实。" );
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void EndManualTurn(BattleTestFixture fixture, BattleUnitState unit)
    {
        var waitCommand = new BattleCommand
        {
            CommandKind = BattleCommandKind.Wait,
            unit_id = unit.unit_id,
        };
        try
        {
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(waitCommand);
            _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.ChoosingFacing,
                "白龙裔等待命令应进入结束面向阶段。" );
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(waitCommand);
        }

        var confirmCommand = new BattleCommand
        {
            CommandKind = BattleCommandKind.ConfirmFacing,
            unit_id = unit.unit_id,
            Facing = unit.Facing,
        };
        try
        {
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(confirmCommand);
            _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.TimelineRunning,
                "白龙裔确认面向后应回到timeline。" );
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(confirmCommand);
        }
    }

    private void ActivateReadyUnitThroughTimeline(
        BattleTestFixture fixture,
        BattleUnitState unit
    )
    {
        fixture.State.timeline.ready_unit_ids.Clear();
        fixture.State.timeline.ready_unit_ids.Add(unit.unit_id);
        using BattleEventBatch batch = fixture.Runtime.advance(0);
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.UnitActing,
            "白龙裔ready单位应由timeline进入正式行动回合。" );
        _test.Eq(fixture.State.active_unit_id, unit.unit_id,
            "timeline应激活指定白龙裔单位。" );
    }

    private BattleUnitState BuildProjectedUnit(
        StringName subraceId,
        out CharacterManagementModule manager,
        out BattleRuntimeModule runtime
    )
    {
        PartyMemberState member = CreateMember(subraceId, 0);
        if (member == null)
        {
            manager = null;
            runtime = null;
            return null;
        }
        manager = BuildManager(BuildParty(member));
        runtime = new BattleRuntimeModule();
        runtime.setup(manager, _content.Skills, item_defs: _content.Items,
            trait_defs: _content.Traits);
        return runtime._unit_factory.BuildAllyUnits(
            manager.GetPartyState(), new GDictionary()).Single();
    }

    private PartyMemberState CreateMember(StringName subraceId, int worldStep)
    {
        PartyMemberState member =
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"dragonborn_{subraceId}_{worldStep}",
            BuildCreationPayload(subraceId),
            _content.IdentityCatalog,
            creationWorldStep: worldStep
        );
        if (member != null)
        {
            _test.True(RacialSkillGrantService.BackfillMember(
                    member,
                    _content.IdentityCatalog,
                    _content.Skills,
                    _content.Professions),
                $"{subraceId}应通过生产RacialSkillGrantService补授身份技能。" );
        }
        return member;
    }

    private GDictionary BuildCreationPayload(StringName subraceId) => new()
    {
        ["display_name"] = "Dragonborn Identity Test",
        ["race_id"] = "dragonborn",
        ["subrace_id"] = subraceId,
        ["age_years"] = 18,
        ["biological_age_years"] = 18,
        ["astral_memory_years"] = 0,
        ["birth_at_world_step"] = 0,
        ["age_profile_id"] = "dragonborn_age_profile",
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

    private static BattleUnitState FindUnit(
        IReadOnlyList<BattleUnitState> units,
        PartyMemberState member
    ) => units.Single(unit => unit.source_member_id == member.member_id);

    private static BattleCommand BuildGroundSkillCommand(
        StringName unitId,
        StringName skillId,
        Vector2I targetCoord
    ) => new()
    {
        command_type = BattleTypedNames.ToStringName(BattleCommandKind.Skill),
        unit_id = unitId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
        skill_id = skillId,
        target_coord = targetCoord,
    };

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
