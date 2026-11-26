using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_skill_acquisition_gate_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestCompositeUpgradeThroughProgressionService();
            TestBookAndRacialAcquisitionUseDifferentGates();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected skill acquisition exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Skill acquisition gate regression"));
        }
    }

    private void TestCompositeUpgradeThroughProgressionService()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var progress = new UnitProgress { unit_id = "sword_student" };
        var service = new ProgressionService();
        service.SetupDefinitions(progress, snapshot.Skills, snapshot.Professions);
        const string result = "saint_blade_combo";
        const string combo = "warrior_combo_strike";
        const string slash = "warrior_aura_slash";

        SetQualifiedSource(progress, slash);
        SetQualifiedSource(progress, combo);
        var achievement = new AchievementProgressState
        {
            achievement_id = "six_hit_combo",
            current_value = 6,
            is_unlocked = true,
        };
        progress.SetAchievementProgressState(achievement);
        _test.False(service.LearnSkill(result), "Composite upgrade needs the family knowledge");
        _test.True(service.LearnKnowledge("compania_family_legacy"), "Family knowledge is recorded");

        var sourceSlash = progress.GetSkillProgress(slash);
        sourceSlash.is_learned = false;
        _test.False(service.LearnSkill(result), "A stored level on an unlearned source does not qualify");
        sourceSlash.is_learned = true;
        sourceSlash.skill_level = 4;
        _test.False(service.LearnSkill(result), "A source at level four is below the authored gate");
        sourceSlash.skill_level = 5;

        achievement.is_unlocked = false;
        progress.SetAchievementProgressState(achievement);
        _test.False(service.LearnSkill(result), "Achievement progress does not count as an unlock");
        _test.True(progress.GetSkillProgress(result) == null, "Rejected attempts do not install a composite result");
        achievement.is_unlocked = true;
        progress.SetAchievementProgressState(achievement);

        _test.True(service.LearnSkill(result), "Fully qualified character can learn the composite skill");
        var learned = progress.GetSkillProgress(result);
        _test.True(learned is not null && learned.is_learned, "The composite result becomes a learned skill");
        _test.True(learned?.merged_from_skill_ids.Select(id => id.ToString()).ToHashSet().SetEquals(new[] { slash, combo }) == true,
            "The character records both source skills");
        _test.True(learned is not null && !learned.is_core && learned.assigned_profession_id == "",
            "Unassigned source skills do not give the composite an automatic profession assignment");
        foreach (string id in new[] { slash, combo })
        {
            var source = progress.GetSkillProgress(id);
            _test.True(source is not null && source.is_learned, $"The non-destructive upgrade retains source {id}");
            _test.True(progress.HasUsedGrowthTrigger(id), $"Source {id} retains its promotion history");
        }
        _test.False(service.LearnSkill(result), "Repeated learning cannot apply the composite upgrade twice");
    }

    private void TestBookAndRacialAcquisitionUseDifferentGates()
    {
        var progress = new UnitProgress { unit_id = "learner" };
        StringName strength = UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength);
        var skills = new Dictionary<StringName, SkillDefinition>
        {
            ["heavy_guard"] = TestSkillDefinitionProjection.BuildSkill("heavy_guard",
                attributeRequirements: new Dictionary<StringName, int> { [strength] = 12 }),
            ["ancestral_guard"] = TestSkillDefinitionProjection.BuildSkill("ancestral_guard", maxLevel: 2, learnSource: "race"),
        };
        var service = new ProgressionService();
        service.SetupDefinitions(progress, skills, new Dictionary<StringName, ProfessionDefinition>());
        progress.unit_base_attributes.SetAttributeValue(strength, 11);
        _test.False(service.LearnSkill("heavy_guard"), "Book learning fails below the strength requirement");
        progress.unit_base_attributes.SetAttributeValue(strength, 12);
        _test.True(service.LearnSkill("heavy_guard"), "Book learning accepts the exact attribute threshold");
        _test.False(service.LearnSkill("ancestral_guard"), "A racial skill cannot be acquired from the manual learn entry point");

        var grant = new RacialGrantedSkillDefinition("ancestral_guard", 2, "", 0);
        _test.False(service.GrantRacialSkill(grant, "book", "manual"), "Book acquisition is not a racial grant source");
        _test.False(service.GrantRacialSkill(grant, "subrace", "lineage"), "The grant source kind must match the skill definition");
        _test.False(service.GrantRacialSkill(grant, "race", ""), "The grant needs a source identity");
        _test.False(service.GrantRacialSkill(new RacialGrantedSkillDefinition("ancestral_guard", 3, "", 0), "race", "dwarf"),
            "A grant cannot exceed the skill maximum");
        _test.True(service.GrantRacialSkill(grant, "race", "dwarf"), "A matching racial grant unlocks the skill");
        _test.Eq(progress.GetSkillProgress("ancestral_guard")?.skill_level, 2, "The grant applies its minimum rank");
        _test.Eq(progress.GetSkillProgress("ancestral_guard")?.granted_source_id?.ToString(), "dwarf", "The grant retains the source identity");
        _test.False(service.GrantRacialSkill(grant, "race", "dwarf"), "An already learned racial skill cannot be granted twice");
    }

    private static void SetQualifiedSource(UnitProgress progress, StringName id)
    {
        progress.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = id,
            skill_level = 5,
            is_learned = true,
        });
        PromotionHistoryTestFixture.Record(progress, id, "warrior", level: 5);
    }
}
