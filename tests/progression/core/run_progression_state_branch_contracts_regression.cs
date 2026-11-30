using System;
using Godot;

public partial class run_progression_state_branch_contracts_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestActiveCoreProjection();
            TestProgressionNestedCollectionPayloadEdges();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected progression state contract failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Progression state branch contracts regression"));
        }
    }

    private void TestActiveCoreProjection()
    {
        UnitProgress progress = new();
        progress.SetSkillProgress(new UnitSkillProgress { skill_id = "core", is_learned = true, is_core = true });
        progress.SetSkillProgress(new UnitSkillProgress { skill_id = "ordinary", is_learned = true, is_core = false });
        progress.SetSkillProgress(new UnitSkillProgress { skill_id = "unlearned", is_learned = false, is_core = true });
        _test.Eq(progress.ActiveCoreSkillIdsTyped.Count, 1, "Only learned core skills belong to the active-core projection.");
        _test.Eq(progress.ActiveCoreSkillIdsTyped[0], (StringName)"core", "The learned core skill is the only projected identity.");

        progress.RemoveSkillProgress("core");
        _test.Eq(progress.ActiveCoreSkillIdsTyped.Count, 0, "Removing a core skill must refresh the active-core projection.");
    }

    private void TestProgressionNestedCollectionPayloadEdges()
    {
        using Godot.Collections.Dictionary canonical = BuildNestedPayloadSubject().ToDictionary();
        _test.True(UnitProgress.FromDictionary(canonical) != null,
            "Nested collection boundary cases require a valid current-schema control payload.");

        AssertMismatchedKey(canonical, "skills", "spark");
        AssertMismatchedKey(canonical, "professions", "warrior");
        AssertMismatchedKey(canonical, "achievement_progress", "first_win");
    }

    private void AssertMismatchedKey(Godot.Collections.Dictionary canonical, string section, string recordId)
    {
        using var candidate = canonical.Duplicate(true);
        using var records = (Godot.Collections.Dictionary)candidate[section];
        // Preserve a valid record and change only its enclosing identity.
        records["other"] = records[recordId];
        records.Remove(recordId);
        _test.True(UnitProgress.FromDictionary(candidate) == null,
            $"The save loader must reject a {section} record whose key disagrees with its identity.");
    }

    private static UnitProgress BuildNestedPayloadSubject()
    {
        UnitProgress progress = new() { unit_id = "hero", display_name = "Hero" };
        progress.SetSkillProgress(new UnitSkillProgress { skill_id = "spark", is_learned = true });
        progress.SetProfessionProgress(new UnitProfessionProgress { profession_id = "warrior", rank = 0 });
        progress.SetAchievementProgressState(new AchievementProgressState { achievement_id = "first_win", current_value = 1 });
        return progress;
    }
}
