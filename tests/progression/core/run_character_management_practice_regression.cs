using System;
using System.Collections.Generic;
using Godot;

[GlobalClass]
public partial class run_character_management_practice_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestPracticeMethodsCoexistAndFirstMethodStaysActive();
            TestPracticeLearningStillUsesDepthGate();
            TestPracticeTrackTagsFailClosedAtRuntime();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Character management practice regression"));
        }
    }

    private void TestPracticeMethodsCoexistAndFirstMethodStaysActive()
    {
        SkillDefinition first = MakePracticeSkill("practice_first", "meditation", "basic");
        SkillDefinition second = MakePracticeSkill("practice_second", "meditation", "basic");
        var progress = new UnitProgress();
        Learn(progress, first.SkillId, 2);
        PracticeGrowthService.BindLearnedMethod(progress, first);
        Learn(progress, second.SkillId, 1);
        PracticeGrowthService.BindLearnedMethod(progress, second);

        _test.True(progress.GetSkillProgress(first.SkillId)?.is_learned == true,
            "Learning another method preserves the first learned method.");
        _test.True(progress.GetSkillProgress(second.SkillId)?.is_learned == true,
            "The second learned method has independent progress.");
        _test.Eq(progress.PracticeState.Mp.ActiveMethodId, first.SkillId,
            "The first method remains the main method until explicitly switched.");
        _test.True(progress.PracticeState.MethodStates.ContainsKey(first.SkillId)
            && progress.PracticeState.MethodStates.ContainsKey(second.SkillId),
            "Every learned method owns an independent persistent slot/remainder state.");
    }

    private void TestPracticeLearningStillUsesDepthGate()
    {
        SkillDefinition basic = MakePracticeSkill("practice_basic", "cultivation", "basic");
        SkillDefinition intermediate = MakePracticeSkill("practice_intermediate", "cultivation", "intermediate");
        var progress = new UnitProgress();
        Learn(progress, basic.SkillId, 0);
        PracticeGrowthService.BindLearnedMethod(progress, basic);
        PracticeGrowthService service = BuildService(basic, intermediate);

        PracticeSkillLearnStatus blocked = service.GetSkillLearnedStatusTyped(intermediate.SkillId, progress);
        _test.False(blocked.CanLearn, "A level-zero foundation cannot skip the practice depth gate.");
        _test.Eq(blocked.ErrorCode, "insufficient_practice_depth",
            "The depth rejection keeps its stable error code.");

        progress.GetSkillProgress(basic.SkillId).skill_level = 2;
        _test.False(service.GetSkillLearnedStatusTyped(intermediate.SkillId, progress).CanLearn,
            "The immediately preceding tier requires level three.");
        progress.GetSkillProgress(basic.SkillId).skill_level = 3;
        PracticeSkillLearnStatus allowed = service.GetSkillLearnedStatusTyped(intermediate.SkillId, progress);
        _test.True(allowed.CanLearn, "A qualified foundation permits learning another method.");
        _test.False(allowed.NeedsReplacement,
            "Qualified learning no longer requests destructive same-track replacement.");
    }

    private void TestPracticeTrackTagsFailClosedAtRuntime()
    {
        SkillDefinition dual = MakePracticeSkill(
            "practice_dual",
            "meditation",
            "basic",
            new StringName[] { "meditation", "cultivation" }
        );
        SkillDefinition extra = MakePracticeSkill(
            "practice_extra",
            "meditation",
            "basic",
            new StringName[] { "meditation", "passive" }
        );
        foreach (SkillDefinition skill in new[] { dual, extra })
        {
            PracticeGrowthService service = BuildService(skill);
            _test.Eq(service.GetTrackTypeForSkill(skill.SkillId), (StringName)"",
                "A practice method with a non-exclusive track tag fails closed.");
            _test.False(service.GetSkillLearnedStatusTyped(skill.SkillId, new UnitProgress()).IsPracticeSkill,
                "Invalid track tagging is not exposed as a learnable practice method.");
        }
    }

    private static PracticeGrowthService BuildService(params SkillDefinition[] definitions)
    {
        var index = new Dictionary<StringName, SkillDefinition>();
        foreach (SkillDefinition definition in definitions)
            index[definition.SkillId] = definition;
        var service = new PracticeGrowthService();
        service.Setup(index, null);
        return service;
    }

    private static SkillDefinition MakePracticeSkill(
        StringName id,
        StringName track,
        StringName tier,
        IReadOnlyList<StringName> tags = null
    ) => TestSkillDefinitionProjection.BuildSkill(
        id,
        displayName: id.ToString(),
        maxLevel: 5,
        masteryCurve: new[] { 10, 20, 30, 40, 50 },
        tags: tags ?? new[] { track },
        practiceTier: tier
    );

    private static void Learn(UnitProgress progress, StringName skillId, int level) =>
        progress.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = skillId,
            is_learned = true,
            skill_level = level,
        });
}
