using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_half_giant_identity_regression : LifecycleTestSceneTree
{
    private static readonly int[] Thresholds = { 0, 100, 160, 220, 260, 300 };
    private static readonly int[] StrengthGrowth = { 0, 1, 2, 3, 4, 5 };
    private static readonly int[] ConstitutionGrowth = { 0, 0, 1, 2, 2, 3 };
    private static readonly int[] RacialDice = { 2, 3, 4, 5, 5, 6 };

    private readonly TestHarness _test = new();
    private ContentSnapshot _content;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            TestDefinitionsAndCreation();
            TestGrowthAndAging();
            TestSaveRoundTripAndForcedMove();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Half-giant identity regression"));
        }
    }

    private void TestDefinitionsAndCreation()
    {
        ProgressionIdentityCatalogData catalog = _content.IdentityCatalog;
        _test.True(catalog.RaceDefs.TryGetValue("half_giant", out RaceDefinition race),
            "正式内容应包含半巨人种族。");
        if (race == null)
            return;
        _test.Eq(race.DefaultSubraceId, new StringName("standard_half_giant"),
            "半巨人应只有正式标准亚种。");
        _test.Eq(race.BodySizeCategory, new StringName("medium"), "出生体型应为中型。");
        _test.Eq(race.BaseSpeed, 6, "基础速度应为6。");
        _test.Eq(race.HitDieCount, 2, "出生种族生命骰应为2颗。");
        _test.Eq(race.HitDieSides, 4, "种族生命骰每颗应为d4。");
        _test.True(race.AttributeModifiers.Any(m => m.AttributeId == (StringName)"strength" && m.Value == 1),
            "父种族应提供力量+1。");
        _test.True(race.AttributeModifiers.Any(m => m.AttributeId == (StringName)"constitution" && m.Value == 1),
            "父种族应提供体质+1。");
        _test.False(race.AttributeModifiers.Any(m => m.AttributeId == (StringName)"agility"),
            "父种族不应扣敏捷。");
        _test.False(race.TraitIds.Contains(new StringName("titan")),
            "半巨人不得自动取得 titan 血脉。");
        _test.True(race.TraitIds.Contains(new StringName("half_giant_heavy_body")),
            "父种族应携带厚重身躯。");

        RacialGrowthProfileDefinition growth = catalog.RacialGrowthProfileDefs["half_giant_growth"];
        _test.Eq(growth.InitialPoints, 18, "出生G应为18。");
        _test.Eq(growth.Cap, 300, "成长上限应为G300。");
        _test.True(growth.Stages.Select(s => s.MinimumPoints).SequenceEqual(Thresholds),
            "成长阶段边界应为G0/100/160/220/260/300。");
        _test.True(growth.Stages.Select(s => s.RacialHitDieCount ?? 0).SequenceEqual(RacialDice),
            "每个阶段应发布2/3/4/5/5/6颗d4。");

        AgeProfileDefinition age = catalog.AgeProfileDefs["half_giant_age_profile"];
        _test.Eq(age.TeenAge, 60, "少年年龄边界应为60岁。");
        _test.Eq(age.YoungAdultAge, 90, "青年年龄边界应为90岁。");
        _test.Eq(age.AdultAge, 120, "成年年龄边界应为120岁。");
        _test.Eq(age.MiddleAge, 200, "中年年龄边界应为200岁。");
        _test.Eq(age.OldAge, 302, "老年年龄边界应为302岁。");
        _test.Eq(age.VenerableAge, 340, "暮年年龄边界应为340岁。");
        _test.Eq(age.MaxNaturalAge, 360, "自然寿命上限应为360岁。");
        _test.Eq(age.CreationStageIds.Count, 1, "建卡只能选择一个自然阶段。");
        _test.Eq(age.CreationStageIds[0], new StringName("child"), "建卡阶段应为child。");
        _test.Eq(age.DefaultAgeByStage["child"], 18, "建卡年龄应为18岁。");

        PartyMemberState member = CreateMember(71);
        _test.True(member != null, "半巨人应通过正式建卡服务创建。");
        if (member == null)
            return;
        foreach (StringName id in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(id), 10,
                $"身份来源不得改写原始掷骰：{id}。");
        AttributeSnapshot snapshot = Snapshot(member);
        _test.Eq(snapshot.GetValue("strength"), 11, "出生应只取得父种族力量+1。");
        _test.Eq(snapshot.GetValue("constitution"), 11, "出生应只取得父种族体质+1。");
        _test.Eq(snapshot.GetValue("agility"), 10, "敏捷应保留原始骰点。");
        _test.Eq(member.GetCurrentHp(), 14, "出生2d4最大值应得到14HP。");
        _test.Eq(snapshot.GetValue("hp_max"), 14, "出生HP上限应为14。");
        _test.Eq(member.racial_growth_points, 18, "建卡G应为18。");
        _test.Eq(member.biological_age_years, 18, "生理年龄应为18岁。");
        _test.Eq(member.natural_age_stage_id, new StringName("child"), "18岁应为child。");

        using GDictionary ageBypass = BuildCreationPayload();
        ageBypass["age_years"] = 60;
        ageBypass["biological_age_years"] = 60;
        ageBypass["natural_age_stage_id"] = "teen";
        ageBypass["effective_age_stage_id"] = "teen";
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "half_giant_age_bypass", ageBypass, catalog) == null,
            "不能通过提交60岁teen阶段绕过唯一18岁建卡年龄。"
        );
    }

    private void TestGrowthAndAging()
    {
        PartyMemberState member = CreateMember(83);
        if (member == null)
        {
            _test.Fail("半巨人成长回归前置：正式建卡应成功。");
            return;
        }
        int birthHp = member.GetCurrentHp();
        foreach ((int points, int index) in new[]
        {
            (99, 0), (100, 1), (159, 1), (160, 2), (219, 2),
            (220, 3), (259, 3), (260, 4), (299, 4), (300, 5), (100, 1),
        })
        {
            _test.True(member.SetRacialGrowth("half_giant_growth", points, 83),
                $"应接受G{points}。");
            AttributeSnapshot snapshot = Snapshot(member);
            _test.Eq(snapshot.GetValue("strength"), 11 + StrengthGrowth[index],
                $"G{points}力量应只使用当前成长档。");
            _test.Eq(snapshot.GetValue("constitution"), 11 + ConstitutionGrowth[index],
                $"G{points}体质应只使用当前成长档。");
            _test.Eq(CharacterHealthGrowthRules.ResolveContext(member, _content.IdentityCatalog).RacialHitDieCount,
                RacialDice[index], $"G{points}应解析当前种族骰数。");
            _test.Eq(member.GetCurrentHp(), birthHp,
                $"G{points}变化不得追溯增加出生生命。");
            _test.Eq(member.progression.unit_base_attributes.GetAttributeValue("strength"), 10,
                "成长不能烘焙进原始力量骰点。");
            _test.Eq(member.biological_age_years, 18, "G变化不得改变生理年龄。");
        }

        member.SetRacialGrowth("half_giant_growth", 300, 83);
        SetAge(member, 301);
        _test.Eq(Snapshot(member).GetValue("strength"), 16, "302岁前不应提前扣力量。");
        SetAge(member, 302);
        _test.Eq(Snapshot(member).GetValue("strength"), 14, "老年力量-2应叠加于G成长。");
        _test.Eq(Snapshot(member).GetValue("agility"), 9, "老年敏捷应减1。");
        SetAge(member, 340);
        _test.Eq(Snapshot(member).GetValue("strength"), 13, "暮年应以力量-3替换老年档。");
        _test.Eq(Snapshot(member).GetValue("constitution"), 11, "暮年体质-3应与父种族和G来源并存。");
        _test.Eq(member.racial_growth_points, 300, "自然衰老不得改写G。");
    }

    private void TestSaveRoundTripAndForcedMove()
    {
        PartyMemberState member = CreateMember(91);
        if (member == null)
        {
            _test.Fail("半巨人存档回归前置：正式建卡应成功。");
            return;
        }
        member.SetRacialGrowth("half_giant_growth", 220, 91);
        PartyState party = BuildParty(member);
        using (GodotProjectionLease<GDictionary> lease = party.ToDictionaryLease(
            "run_half_giant_identity_regression.round_trip"))
        {
            PartyState restored = PartyState.FromDictionary(lease.Value);
            _test.True(restored != null, "半巨人当前存档结构应可往返。");
            PartyMemberState copy = restored?.GetMemberState(member.member_id);
            _test.True(copy != null, "往返后应保留半巨人队员。");
            if (copy != null)
            {
                _test.Eq(copy.race_id, new StringName("half_giant"), "往返应保留种族。");
                _test.Eq(copy.racial_growth_points, 220, "往返应保留G220。");
                _test.Eq(copy.GetCurrentHp(), 14, "往返应保留未追溯增加的生命。");
                _test.Eq(Snapshot(copy).GetValue("strength"), 14, "往返后应重新投影当前阶段力量。");
            }
        }

        using var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items,
                trait_defs: _content.Traits);
            BattleUnitState unit = runtime._unit_factory.BuildAllyUnits(party, new GDictionary()).Single();
            _test.Eq(BattleForcedMoveResistanceRules.GetReduction(unit), 1,
                "正式战斗投影应授予1格推拉抗距。");
            foreach (BattleForcedMoveMode mode in new[]
            {
                BattleForcedMoveMode.Knockback,
                BattleForcedMoveMode.WindPush,
                BattleForcedMoveMode.AirbornePull,
            })
            {
                _test.Eq(BattleForcedMoveResistanceRules.ResolveDistance(unit, mode, 1), 0,
                    $"{mode}一格位移应被抵消。");
                _test.Eq(BattleForcedMoveResistanceRules.ResolveDistance(unit, mode, 2), 1,
                    $"{mode}两格位移应剩一格。");
            }
            SkillDefinition windSkill = _content.Skills["mage_gust_of_wind"];
            CombatEffectDefinition oneCellWind = windSkill.CombatProfile.EffectDefinitions
                .Single(effect => effect.ForcedMoveModeKind == BattleForcedMoveMode.WindPush
                    && effect.IsUnlockedAtSkillLevel(0));
            unit.SetAnchorCoord(new Vector2I(3, 2));
            BattleUnitState source = BattleTestFixture.BuildUnit(
                "half_giant_wind_source", "enemy", new Vector2I(1, 2));
            using (BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
                "half_giant_wind_reduction", new Vector2I(8, 5),
                new[] { unit }, new[] { source }))
            {
                using var batch = new BattleEventBatch();
                int moved = fixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
                    source, unit, oneCellWind, batch,
                    BattleForcedMoveContext.FromDirection(Vector2I.Right),
                    BattleSaveContext.WithSaveRollOverride(1, windSkill.SkillId));
                _test.Eq(moved, 0, "正式强风术的一格推动应被厚重身躯抵消。");
                _test.Eq(unit.GetAnchorCoord(), new Vector2I(3, 2),
                    "实际战斗位移消费者不应移动半巨人。");
            }
        }
        finally
        {
            runtime.Dispose();
        }
    }

    private PartyMemberState CreateMember(int worldStep) =>
        CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"half_giant_{worldStep}", BuildCreationPayload(), _content.IdentityCatalog,
            creationWorldStep: worldStep);

    private static GDictionary BuildCreationPayload() => new()
    {
        ["display_name"] = "Half-Giant Test", ["race_id"] = "half_giant",
        ["subrace_id"] = "standard_half_giant", ["age_years"] = 18,
        ["biological_age_years"] = 18, ["astral_memory_years"] = 0,
        ["birth_at_world_step"] = 0, ["age_profile_id"] = "half_giant_age_profile",
        ["natural_age_stage_id"] = "child", ["effective_age_stage_id"] = "child",
        ["effective_age_stage_source_type"] = "", ["effective_age_stage_source_id"] = "",
        ["strength"] = 10, ["agility"] = 10, ["constitution"] = 10,
        ["perception"] = 10, ["intelligence"] = 10, ["willpower"] = 10,
        ["action_threshold"] = 30, ["reroll_count"] = 0,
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
        AgeProfileDefinition profile = _content.IdentityCatalog.AgeProfileDefs["half_giant_age_profile"];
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
