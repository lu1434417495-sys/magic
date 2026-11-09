using System;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_natural_age_progression_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try { TestHumanWorldTimeAndPersistence(); }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Natural age progression regression")); }
    }

    private void TestHumanWorldTimeAndPersistence()
    {
        var content = GameSessionTestFactory.GetProcessSnapshot();
        using var creation = new GDictionary
        {
            ["display_name"] = "Human", ["race_id"] = "human", ["subrace_id"] = "common_human",
            ["origin_id"] = "human_freeman", ["versatility_pick"] = "strength",
            ["age_years"] = 18, ["biological_age_years"] = 18, ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0, ["age_profile_id"] = "human_age_profile",
            ["natural_age_stage_id"] = "young_adult", ["effective_age_stage_id"] = "young_adult",
            ["effective_age_stage_source_type"] = "", ["effective_age_stage_source_id"] = "",
            ["strength"] = 10, ["agility"] = 10, ["constitution"] = 10,
            ["perception"] = 10, ["intelligence"] = 10, ["willpower"] = 10,
            ["action_threshold"] = 30, ["reroll_count"] = 0,
        };
        var member = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            "hero", creation, content.IdentityCatalog, creationWorldStep: 27);
        _test.True(member != null, "Human creation succeeds.");
        if (member == null) return;
        _test.Eq(member.age_year_boundary_world_step, 27, "Creation anchors the age year even without a growth profile.");
        creation["age_year_boundary_world_step"] = 999;
        _test.True(CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            "tampered", creation, content.IdentityCatalog, creationWorldStep: 27) == null,
            "Creation rejects an externally supplied age cursor.");
        creation.Remove("age_year_boundary_world_step");
        _test.False(member.SetAgeYearBoundary(-1), "Negative age year cursor is rejected.");
        _test.Eq(member.age_year_boundary_world_step, 27, "Rejected cursor leaves state unchanged.");
        member.SetAgeProjection(18, 18, 42, 11);
        member.SetCurrentHp(3);
        var party = new PartyState { leader_member_id = "hero", main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" } };
        party.SetMemberState(member);
        using var runtime = new GameRuntimeFacade();
        runtime.SetupForTestFixture(partyState: party);
        runtime._character_management.setup(party, content.Skills, content.Professions, content.Achievements,
            content.Items, content.Quests, content.Traits, null, content.IdentityCatalog);
        runtime._world_map_data_context.BindRootWorldData(WorldRuntimeData.Empty());
        runtime._world_map_data_context.SetWorldStep(27);
        runtime.AdvanceWorldTimeBySteps(5399);
        _test.Eq(member.age_years, 18, "An incomplete personal year does not age the character.");
        runtime.AdvanceWorldTimeBySteps(1);
        _test.Eq(member.age_years, 19, "Exact anniversary advances age once.");
        _test.Eq(member.biological_age_years, 19, "Exact anniversary advances biological age.");
        _test.Eq(member.age_year_boundary_world_step, 5427, "The creation offset is retained.");
        _test.False(runtime._character_management.AdvanceNaturalProgressionToWorldStep(5427), "Repeating the boundary is inert.");
        _test.False(runtime._character_management.AdvanceNaturalProgressionToWorldStep(5000), "Moving backward is inert.");
        runtime.AdvanceWorldTimeBySteps(10807);
        _test.Eq(member.age_years, 21, "Multiple complete years advance together.");
        _test.Eq(member.biological_age_years, 21, "Biological age advances by the same number of years.");
        _test.Eq(member.age_year_boundary_world_step, 16227, "A partial year remains unconsumed.");
        _test.Eq(member.natural_age_stage_id, new StringName("adult"), "Human age 20 enters adulthood.");
        _test.Eq(member.effective_age_stage_id, new StringName("adult"), "Effective age refreshes after natural advancement.");
        _test.Eq(member.astral_memory_years, 42, "Annual aging preserves astral memory.");
        _test.Eq(member.birth_at_world_step, 11, "Annual aging preserves birth world step.");
        _test.Eq(member.racial_growth_profile_id, new StringName(""), "Aging does not invent a growth profile.");
        _test.Eq(member.racial_growth_points, 0, "Aging does not invent growth points.");
        _test.Eq(member.racial_growth_year_boundary_world_step, 0, "Aging does not touch the growth cursor.");
        _test.Eq(member.GetCurrentHp(), 3, "Annual aging does not heal spent HP.");
        var copy = party.DuplicateState();
        _test.Eq(copy.GetMemberState("hero").age_year_boundary_world_step, 16227, "Party duplication retains the age cursor.");
        using (var lease = party.ToDictionaryLease())
        {
            var restored = PartyState.FromDictionary(lease.Value);
            _test.Eq(restored?.GetMemberState("hero")?.age_year_boundary_world_step ?? -1, 16227,
                "Canonical party payload retains the age cursor.");
            if (restored != null)
            {
                using var manager = new CharacterManagementModule();
                manager.setup(restored, content.Skills, content.Professions, content.Achievements,
                    content.Items, content.Quests, content.Traits, null, content.IdentityCatalog);
                _test.True(manager.AdvanceNaturalProgressionToWorldStep(21627), "Reload consumes the remaining 5393 steps at the next anniversary.");
                _test.Eq(restored.GetMemberState("hero").age_years, 22, "Reload advances exactly one year.");
                _test.False(manager.AdvanceNaturalProgressionToWorldStep(21627), "Repeating the reloaded anniversary is inert.");
                _test.True(manager.AdvanceNaturalProgressionToWorldStep(21627 + 18 * WorldTimeSystem.StepsPerYear), "Further years reach middle age.");
                var middleAged = restored.GetMemberState("hero");
                _test.Eq(middleAged.biological_age_years, 40, "The restored member reaches biological age 40.");
                _test.Eq(middleAged.natural_age_stage_id, new StringName("middle_age"), "Age 40 resolves to middle age.");
                var errors = IdentityPayloadValidator.ValidateMemberIdentityForContentSource(middleAged, content.IdentityCatalog);
                _test.Eq(errors.Count, 0, $"Naturally aged identity remains valid: {string.Join(" | ", errors)}");
            }
        }
        var plain = party.BuildSaveSnapshotPlain();
        using (var lease = RuntimePlainPayload.ProjectDictionaryLease(plain, "natural_age_save", LifetimeDomain.Request, "natural_age_save"))
        {
            var restored = PartyState.FromDictionary(lease.Value);
            _test.Eq(restored?.GetMemberState("hero")?.age_year_boundary_world_step ?? -1, 16227,
                "Plain save snapshot normalizes and retains the age cursor.");
        }
        using var payload = member.ToDictionary();
        payload.Remove("age_year_boundary_world_step");
        _test.True(PartyMemberState.FromDictionary(payload) == null, "Missing age cursor is rejected.");
        payload["age_year_boundary_world_step"] = "invalid";
        _test.True(PartyMemberState.FromDictionary(payload) == null, "Wrong-type age cursor is rejected.");
        payload["age_year_boundary_world_step"] = -1;
        _test.True(PartyMemberState.FromDictionary(payload) == null, "Negative age cursor is rejected.");
    }
}
