using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_elf_growth_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        TestProductionElfIdentityAndGrowthContent();
        TestElfAgeProfilesStartAtEighteenAndSeparateAging();
        TestRacialGrowthImportFailsClosed();
        TestRacialGrowthRaceMismatchFailsPhaseTwoValidation();
        RequestTestExit(_test.Finish("Elf growth content regression"));
    }

    private void TestProductionElfIdentityAndGrowthContent()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        RaceDefinition elf = snapshot.Races["elf"];
        RaceDefinition drow = snapshot.Races["drow"];
        _test.Eq(elf.RacialGrowthProfileId, new StringName("high_elf_growth"), "elf 应默认使用通系成长表。");
        _test.Eq(drow.RacialGrowthProfileId, new StringName("drow_growth"), "drow 应使用共同卓尔成长表。");
        _test.True(HasModifier(elf.AttributeModifiers, "agility", "flat", 2), "elf 应常驻敏捷 +2。");
        _test.True(HasModifier(drow.AttributeModifiers, "agility", "flat", 2), "drow 应常驻敏捷 +2。");

        SubraceDefinition high = snapshot.Subraces["high_elf"];
        SubraceDefinition wood = snapshot.Subraces["wood_elf"];
        SubraceDefinition gold = snapshot.Subraces["gold_elf"];
        _test.True(HasModifier(high.AttributeModifiers, "intelligence", "flat", 2), "通系应常驻智力 +2。");
        _test.True(HasModifier(high.AttributeModifiers, "mp_max", "percent", 10), "通系应只百分比修正已解锁 MP 池。");
        _test.True(HasModifier(wood.AttributeModifiers, "move_point_capacity_bonus", "flat", 1), "木精灵应获得正式移动容量 +1。");
        _test.Eq(wood.RacialGrowthProfileIdOverride, new StringName("wood_elf_growth"), "木精灵应覆盖成长表。");
        _test.Eq(gold.AgeProfileIdOverride, new StringName("gold_elf_age_profile"), "金精灵应覆盖年龄表。");
        _test.Eq(gold.RacialGrowthProfileIdOverride, new StringName("gold_elf_growth"), "金精灵应使用独立成长表。");
        _test.False(gold.TraitIds.Contains(new StringName("racial_spell_grant")), "金精灵不应继承通系戏法标记。");

        _test.Eq(snapshot.RacialGrowthProfiles.Values.Count(profile => profile.RaceId == new StringName("elf") || profile.RaceId == new StringName("drow")),
            4, "精灵与卓尔应保留四条成长曲线，不限制其他种族的成长内容。");
        RacialGrowthProfileDefinition highGrowth = snapshot.RacialGrowthProfiles["high_elf_growth"];
        _test.Eq(highGrowth.InitialPoints, 18, "通系开局成长度应为18。");
        _test.True(highGrowth.Stages.All(stage => stage.AttributeModifiers.Count == 0), "通系成长阶段应只记录成熟度。");

        RacialGrowthProfileDefinition goldGrowth = snapshot.RacialGrowthProfiles["gold_elf_growth"];
        _test.Eq(goldGrowth.Cap, 600, "金精灵成长度上限应为600。");
        _test.True(goldGrowth.Stages.Select(stage => stage.MinimumPoints).SequenceEqual(new[] { 0, 50, 150, 300, 600 }), "金精灵成长阈值应符合设计表。");
        _test.False(goldGrowth.Stages[0].AttributeModifiers.Any(modifier => modifier.AttributeId == new StringName("mp_max")), "金精灵未成熟阶段不应生成 MP 池。");
        _test.True(HasModifier(goldGrowth.Stages[2].AttributeModifiers, "mp_max", "percent", 10), "金精灵青年阶段应百分比修正 MP 10%。");
        _test.True(HasModifier(goldGrowth.Stages[^1].AttributeModifiers, "mp_max", "percent", 30), "金精灵完全成熟阶段应百分比修正 MP 30%。");
        _test.False(goldGrowth.Stages.SelectMany(stage => stage.AttributeModifiers).Any(modifier => modifier.AttributeId == new StringName("mp_max") && modifier.Mode != new StringName("percent")), "成长内容不得以 flat MP 绕过魔力池解锁机制。");
    }

    private void TestElfAgeProfilesStartAtEighteenAndSeparateAging()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        foreach (StringName profileId in new StringName[] { "elf_age_profile", "drow_age_profile", "gold_elf_age_profile" })
        {
            AgeProfileDefinition profile = snapshot.AgeProfiles[profileId];
            _test.Eq(profile.CreationStageIds.Count, 1, $"{profileId} 建卡应只有一个年龄阶段。");
            _test.Eq(profile.CreationStageIds[0], new StringName("child"), $"{profileId} 建卡应固定为 child。");
            _test.Eq(profile.DefaultAgeByStage[new StringName("child")], 18, $"{profileId} 建卡年龄应为18。");
            AgeStageRuleDefinition old = profile.StageRules.Single(stage => stage.StageId == new StringName("old"));
            AgeStageRuleDefinition venerable = profile.StageRules.Single(stage => stage.StageId == new StringName("venerable"));
            _test.True(HasModifier(old.AttributeModifiers, "strength", "flat", -2), $"{profileId} old 应有力量 -2。");
            _test.True(HasModifier(venerable.AttributeModifiers, "constitution", "flat", -3), $"{profileId} venerable 应有体质 -3。");
            _test.False(old.AttributeModifiers.Any(modifier => modifier.AttributeId == new StringName("intelligence") || modifier.AttributeId == new StringName("willpower")), $"{profileId} 衰老不应扣精神属性。");
        }
        _test.Eq(snapshot.AgeProfiles["gold_elf_age_profile"].OldAge, 1000, "金精灵老年阈值应为1000。");
        _test.Eq(snapshot.AgeProfiles["gold_elf_age_profile"].VenerableAge, 1300, "金精灵暮年阈值应为1300。");
        _test.Eq(snapshot.AgeProfiles["gold_elf_age_profile"].MaxNaturalAge, 1500, "金精灵自然寿命上限应为1500。");
    }

    private void TestRacialGrowthImportFailsClosed()
    {
        AssertInvalidGrowth("""
        {"schema":1,"domain":"racial_growth_profiles","family":"test","templates":{},"entries":[{
          "profile_id":"invalid","race_id":"elf","cap":100,"initial_points":18,
          "stages":[{"stage_id":"child","display_name":"Child","minimum_points":0,"attribute_modifiers":[]}],
          "unexpected":true
        }]}
        """, "unknown member");
        AssertInvalidGrowth("""
        {"schema":1,"domain":"racial_growth_profiles","family":"test","templates":{},"entries":[{
          "profile_id":"invalid","race_id":"elf","cap":100,"initial_points":18,
          "stages":[
            {"stage_id":"child","display_name":"Child","minimum_points":0,"attribute_modifiers":[]},
            {"stage_id":"teen","display_name":"Teen","minimum_points":0,"attribute_modifiers":[]},
            {"stage_id":"adult","display_name":"Adult","minimum_points":100,"attribute_modifiers":[]}
          ]
        }]}
        """, "duplicate threshold");
        AssertInvalidGrowth("""
        {"schema":1,"domain":"racial_growth_profiles","family":"test","templates":{},"entries":[{
          "profile_id":"invalid","race_id":"elf","cap":100,"initial_points":18,
          "stages":[
            {"stage_id":"child","display_name":"Child","minimum_points":1,"attribute_modifiers":[]},
            {"stage_id":"adult","display_name":"Adult","minimum_points":100,"attribute_modifiers":[]}
          ]
        }]}
        """, "nonzero first threshold");
        AssertInvalidGrowth("""
        {"schema":1,"domain":"racial_growth_profiles","family":"test","templates":{},"entries":[{
          "profile_id":"invalid","race_id":"elf","cap":100,"initial_points":18,
          "stages":[
            {"stage_id":"child","display_name":"Child","minimum_points":0,"attribute_modifiers":[]},
            {"stage_id":"adult","display_name":"Adult","minimum_points":99,"attribute_modifiers":[]}
          ]
        }]}
        """, "final threshold differs from cap");
        AssertInvalidGrowth("""
        {"schema":1,"domain":"racial_growth_profiles","family":"test","templates":{},"entries":[{
          "profile_id":"invalid","race_id":"elf","cap":100,"initial_points":101,
          "stages":[
            {"stage_id":"child","display_name":"Child","minimum_points":0,"attribute_modifiers":[]},
            {"stage_id":"adult","display_name":"Adult","minimum_points":100,"attribute_modifiers":[]}
          ]
        }]}
        """, "initial points exceed cap");
    }

    private void TestRacialGrowthRaceMismatchFailsPhaseTwoValidation()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var growth = new Dictionary<StringName, RacialGrowthProfileDefinition>(snapshot.RacialGrowthProfiles)
        {
            ["high_elf_growth"] = new RacialGrowthProfileDefinition(
                "high_elf_growth",
                "drow",
                100,
                snapshot.RacialGrowthProfiles["high_elf_growth"].Stages,
                18
            ),
        };
        using var registry = new ProgressionContentRegistry(loadDefaultContent: false);
        registry.ReplaceDefinitionsForValidation(new ProgressionDefinitionSources
        {
            SkillDefinitions = snapshot.Skills,
            ProfessionDefinitions = snapshot.Professions,
            AchievementDefinitions = snapshot.Achievements,
            QuestDefinitions = snapshot.Quests,
            ContingencyDefinitions = snapshot.ContingencyTemplates,
            RaceDefinitions = snapshot.Races,
            SubraceDefinitions = snapshot.Subraces,
            OriginDefinitions = snapshot.Origins,
            TraitDefinitions = snapshot.Traits,
            AgeProfileDefinitions = snapshot.AgeProfiles,
            BloodlineDefinitions = snapshot.Bloodlines,
            BloodlineStageDefinitions = snapshot.BloodlineStages,
            AscensionDefinitions = snapshot.Ascensions,
            AscensionStageDefinitions = snapshot.AscensionStages,
            StageAdvancementDefinitions = snapshot.StageAdvancements,
            RacialGrowthProfileDefinitions = growth,
        });
        var errors = new Godot.Collections.Array<string>();
        registry.AppendIdentityPhase2ValidationErrors(errors);
        _test.True(errors.Any(error => error.Contains("Race elf.racial_growth_profile_id must belong to race elf, got drow", StringComparison.Ordinal)), "race 与 growth profile 归属不一致时应失败。");
    }

    private void AssertInvalidGrowth(string json, string label)
    {
        ContentImportBatch<RacialGrowthProfileImportModel> batch = ProfessionIdentityJsonImport
            .CreateRacialGrowthProfileDescriptor("res://fake/racial_growth", new FakeReader(json))
            .Import();
        _test.True(batch.HasErrors, $"{label} 应被 strict growth importer 拒绝。");
    }

    private static bool HasModifier(
        IReadOnlyList<AttributeModifierDefinition> modifiers,
        StringName attributeId,
        StringName mode,
        int value
    ) => modifiers.Any(modifier => modifier.AttributeId == attributeId && modifier.Mode == mode && modifier.Value == value);

    private sealed class FakeReader : IContentJsonSourceReader
    {
        private readonly string _json;
        internal FakeReader(string json) => _json = json;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            new[] { new ContentJsonSourceText("content.json", _json) };
    }
}
