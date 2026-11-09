using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_age_identity_without_growth_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        Run();
    }

    private void Run()
    {
        try
        {
            ProgressionIdentityCatalogData catalog = MakeCatalog();
            TestNoGrowthCreationUsesResolvedAgeIdentity(catalog);
            TestInvalidNoGrowthAgeDoesNotMutateMember(catalog);
            TestPersistedNoGrowthAgeUsesBiologicalStage(catalog);
            TestNoGrowthAttributeProjectionIncludesAge(catalog);
            TestNoGrowthAttributeProjectionUsesEffectiveStageOwner(catalog);
            TestGrowthBoundCreationRemainsInitialized(catalog);
        }
        catch (Exception exception)
        {
            _test.Fail($"No-growth age identity regression threw an unexpected exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Age identity without growth regression"));
        }
    }

    private void TestNoGrowthCreationUsesResolvedAgeIdentity(
        ProgressionIdentityCatalogData catalog
    )
    {
        PartyMemberState member = CreateMember(catalog, "no_growth", "no_growth_sub");
        _test.True(member != null, "A no-growth race should create at its declared default age.");
        if (member == null)
            return;

        _test.Eq(member.age_years, 18, "Creation should retain the selected narrative age.");
        _test.Eq(member.biological_age_years, 18, "Creation should project biological age from the selected default age.");
        _test.Eq(member.age_profile_id, new StringName("no_growth_age"), "Creation should resolve the race age profile.");
        _test.Eq(member.natural_age_stage_id, new StringName("adult"), "Age 18 should resolve to the adult natural stage.");
        _test.Eq(member.effective_age_stage_id, new StringName("adult"), "Creation should initialize the effective stage from the natural stage.");
        _test.Eq(member.racial_growth_profile_id, new StringName(""), "A no-growth race should not receive an empty stand-in growth profile.");
        _test.Eq(member.racial_growth_points, 0, "A no-growth race should retain zero growth points.");
        _test.Eq(member.racial_growth_year_boundary_world_step, 0, "A no-growth race should not initialize a growth year boundary.");
    }

    private void TestInvalidNoGrowthAgeDoesNotMutateMember(
        ProgressionIdentityCatalogData catalog
    )
    {
        PartyMemberState member = CreateMember(catalog, "no_growth", "no_growth_sub");
        _test.True(member != null, "No-mutation fixture should create successfully.");
        if (member == null)
            return;

        string before = FormatCreationSurface(member);
        GDictionary invalid = BuildCreationPayload("no_growth", "no_growth_sub");
        invalid["display_name"] = "Must Not Apply";
        invalid["age_years"] = 19;
        invalid["biological_age_years"] = 19;

        bool applied = CharacterCreationService.ApplyCharacterCreationPayloadToMemberForIdentityCatalog(
            member,
            invalid,
            catalog
        );

        _test.False(applied, "A no-growth race should reject an age that is not the selected stage default.");
        _test.Eq(FormatCreationSurface(member), before, "Rejected age payloads must not mutate member identity, age, growth, name, or attributes.");
    }

    private void TestPersistedNoGrowthAgeUsesBiologicalStage(
        ProgressionIdentityCatalogData catalog
    )
    {
        PartyMemberState member = CreateMember(catalog, "no_growth", "no_growth_sub");
        _test.True(member != null, "Persisted-age fixture should create successfully.");
        if (member == null)
            return;

        member.SetAgeProjection(45, 45, 0, 0);
        member.SetAgeStageProjection("no_growth_age", "old", "old", "", "");
        IReadOnlyList<string> validErrors =
            IdentityPayloadValidator.ValidateMemberIdentityForContentSource(member, catalog);
        _test.Eq(validErrors.Count, 0, $"A persisted no-growth identity may retain a non-creation age when its profile and natural stage match biological age: {string.Join(" | ", validErrors)}");

        member.SetAgeStageProjection("no_growth_age", "adult", "adult", "", "");
        IReadOnlyList<string> invalidErrors =
            IdentityPayloadValidator.ValidateMemberIdentityForContentSource(member, catalog);
        _test.True(
            ContainsError(invalidErrors, "natural_age_stage_id adult does not match biological age stage old"),
            $"Persisted validation should reject a natural stage that disagrees with biological age: {string.Join(" | ", invalidErrors)}"
        );

        member.SetAgeStageProjection("with_growth_age", "old", "old", "", "");
        IReadOnlyList<string> wrongProfileErrors =
            IdentityPayloadValidator.ValidateMemberIdentityForContentSource(member, catalog);
        _test.True(
            ContainsError(
                wrongProfileErrors,
                "age_profile_id with_growth_age does not match resolved profile no_growth_age"
            ),
            $"Persisted validation should reject an age profile that disagrees with race identity: {string.Join(" | ", wrongProfileErrors)}"
        );
    }

    private void TestNoGrowthAttributeProjectionIncludesAge(
        ProgressionIdentityCatalogData catalog
    )
    {
        PartyMemberState member = CreateMember(catalog, "no_growth", "no_growth_sub");
        _test.True(member != null, "Attribute projection fixture should create successfully.");
        if (member == null)
            return;

        member.SetAgeProjection(45, 45, 0, 0);
        member.SetAgeStageProjection("no_growth_age", "old", "old", "", "");
        AttributeSourceContext context =
            CharacterCreationService.BuildCreationAttributeContext(member, catalog);

        _test.True(
            context.age_stage_rule != null && context.age_stage_rule.StageId == "old",
            "Age-stage attribute projection should run even when the race has no growth profile."
        );
        _test.Eq(context.racial_growth_profile_id, new StringName(""), "Age projection should not synthesize a growth profile.");
        var attributes = new AttributeService();
        attributes.SetupContext(context);
        _test.Eq(attributes.GetTotalValue("constitution"), 8, "The no-growth old-age modifier should participate in the effective attribute snapshot.");
    }

    private void TestGrowthBoundCreationRemainsInitialized(
        ProgressionIdentityCatalogData catalog
    )
    {
        PartyMemberState member = CreateMember(catalog, "with_growth", "with_growth_sub");
        _test.True(member != null, "A growth-bound race should still create successfully.");
        if (member == null)
            return;

        _test.Eq(member.age_profile_id, new StringName("with_growth_age"), "Growth-bound creation should retain resolved age projection.");
        _test.Eq(member.natural_age_stage_id, new StringName("adult"), "Growth-bound age 18 should remain adult.");
        _test.Eq(member.racial_growth_profile_id, new StringName("with_growth_profile"), "Growth-bound creation should retain its configured growth profile.");
        _test.Eq(member.racial_growth_points, 18, "Growth-bound creation should retain configured initial points.");
        _test.Eq(member.racial_growth_year_boundary_world_step, 27, "Growth-bound creation should retain the creation world-step boundary.");
    }

    private void TestNoGrowthAttributeProjectionUsesEffectiveStageOwner(
        ProgressionIdentityCatalogData catalog
    )
    {
        PartyMemberState member = CreateMember(catalog, "no_growth", "no_growth_sub");
        _test.True(member != null, "Effective-stage owner fixture should create successfully.");
        if (member == null)
            return;

        var party = new PartyState();
        party.SetMemberState(member);
        party.active_member_ids = new Godot.Collections.Array<StringName> { member.member_id };
        party.leader_member_id = member.member_id;
        party.main_character_member_id = member.member_id;

        using var manager = new CharacterManagementModule();
        manager.setup(
            party,
            new Dictionary<StringName, SkillDefinition>(),
            new Dictionary<StringName, ProfessionDefinition>(),
            new Dictionary<StringName, AchievementDefinition>(),
            new Dictionary<StringName, ItemDefinition>(),
            new Dictionary<StringName, QuestDefinition>(),
            null,
            catalog
        );
        _test.True(
            manager.AddStageAdvancementModifier(member.member_id, "age_boon"),
            "The real stage-advancement owner should accept the no-growth age modifier."
        );
        _test.Eq(member.natural_age_stage_id, new StringName("adult"), "Stage advancement should not rewrite the biological natural stage.");
        _test.Eq(member.effective_age_stage_id, new StringName("old"), "Stage advancement should project the effective stage independently of natural age.");
        _test.Eq(member.effective_age_stage_source_type, new StringName("stage_advancement"), "The effective stage should retain its typed source.");
        _test.Eq(member.effective_age_stage_source_id, new StringName("age_boon"), "The effective stage should retain its source definition id.");

        AttributeSourceContext context = manager.build_attribute_source_context(member.member_id);
        _test.True(
            context.age_stage_rule != null && context.age_stage_rule.StageId == "old",
            "No-growth attribute projection should resolve the persisted effective stage from the canonical age profile."
        );
        _test.Eq(context.age_stage_source_type, new StringName("stage_advancement"), "Attribute projection should retain the effective-stage source type.");
        _test.Eq(context.age_stage_source_id, new StringName("age_boon"), "Attribute projection should retain the effective-stage source id.");
        var attributes = new AttributeService();
        attributes.SetupContext(context);
        _test.Eq(attributes.GetTotalValue("constitution"), 8, "The effective old-stage modifier should apply while biological age remains adult.");

        _test.True(manager.AdvanceNaturalProgressionToWorldStep(5427), "A complete year advances a no-growth member.");
        _test.Eq(member.age_years, 19, "Annual advancement updates actual age.");
        _test.Eq(member.natural_age_stage_id, new StringName("adult"), "Annual advancement resolves the natural stage from biological age.");
        _test.Eq(member.effective_age_stage_id, new StringName("old"), "Annual refresh preserves the effective stage modifier.");
        _test.Eq(member.effective_age_stage_source_id, new StringName("age_boon"), "Annual refresh preserves the modifier source.");
    }

    private static PartyMemberState CreateMember(
        ProgressionIdentityCatalogData catalog,
        StringName raceId,
        StringName subraceId
    ) =>
        CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"{raceId}_member",
            BuildCreationPayload(raceId, subraceId),
            catalog,
            creationWorldStep: 27
        );

    private static GDictionary BuildCreationPayload(StringName raceId, StringName subraceId)
    {
        StringName ageProfileId = raceId == "with_growth" ? "with_growth_age" : "no_growth_age";
        return new GDictionary
        {
            ["display_name"] = "Age Identity Test",
            ["race_id"] = raceId,
            ["subrace_id"] = subraceId,
            ["age_years"] = 18,
            ["biological_age_years"] = 18,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = ageProfileId,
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
    }

    private static ProgressionIdentityCatalogData MakeCatalog()
    {
        RaceDefinition noGrowthRace = MakeRace(
            "no_growth",
            "no_growth_sub",
            "no_growth_age",
            ""
        );
        RaceDefinition withGrowthRace = MakeRace(
            "with_growth",
            "with_growth_sub",
            "with_growth_age",
            "with_growth_profile"
        );
        AgeProfileDefinition noGrowthAge = MakeAgeProfile("no_growth_age", "no_growth");
        AgeProfileDefinition withGrowthAge = MakeAgeProfile("with_growth_age", "with_growth");
        var growthProfile = new RacialGrowthProfileDefinition(
            "with_growth_profile",
            "with_growth",
            65,
            new[]
            {
                new RacialGrowthStageDefinition(
                    "initial",
                    "Initial",
                    0,
                    Array.Empty<AttributeModifierDefinition>()
                ),
            },
            18
        );

        return new ProgressionIdentityCatalogData(
            new Dictionary<StringName, RaceDefinition>
            {
                [noGrowthRace.RaceId] = noGrowthRace,
                [withGrowthRace.RaceId] = withGrowthRace,
            },
            new Dictionary<StringName, SubraceDefinition>
            {
                ["no_growth_sub"] = MakeSubrace("no_growth_sub", "no_growth"),
                ["with_growth_sub"] = MakeSubrace("with_growth_sub", "with_growth"),
            },
            new Dictionary<StringName, AgeProfileDefinition>
            {
                [noGrowthAge.ProfileId] = noGrowthAge,
                [withGrowthAge.ProfileId] = withGrowthAge,
            },
            new Dictionary<StringName, BloodlineDefinition>(),
            new Dictionary<StringName, BloodlineStageDefinition>(),
            new Dictionary<StringName, AscensionDefinition>(),
            new Dictionary<StringName, AscensionStageDefinition>(),
            new Dictionary<StringName, StageAdvancementDefinition>
            {
                ["age_boon"] = new StageAdvancementDefinition(
                    "age_boon",
                    "Age Boon",
                    "full",
                    2,
                    "old",
                    new[] { new StringName("no_growth") },
                    Array.Empty<StringName>(),
                    Array.Empty<StringName>(),
                    Array.Empty<StringName>(),
                    true,
                    false,
                    false
                ),
            },
            racialGrowthProfileDefs: new Dictionary<StringName, RacialGrowthProfileDefinition>
            {
                [growthProfile.ProfileId] = growthProfile,
            }
        );
    }

    private static RaceDefinition MakeRace(
        StringName raceId,
        StringName subraceId,
        StringName ageProfileId,
        StringName growthProfileId
    ) =>
        new(
            raceId,
            raceId.ToString(),
            "Fixture race.",
            ageProfileId,
            subraceId,
            new[] { subraceId },
            "medium",
            6,
            8,
            Array.Empty<AttributeModifierDefinition>(),
            Array.Empty<StringName>(),
            Array.Empty<RacialGrantedSkillDefinition>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            new Dictionary<StringName, StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<string>(),
            growthProfileId
        );

    private static SubraceDefinition MakeSubrace(StringName subraceId, StringName raceId) =>
        new(
            subraceId,
            raceId,
            subraceId.ToString(),
            "Fixture subrace.",
            "",
            0,
            Array.Empty<AttributeModifierDefinition>(),
            Array.Empty<StringName>(),
            Array.Empty<RacialGrantedSkillDefinition>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            new Dictionary<StringName, StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<string>()
        );

    private static AgeProfileDefinition MakeAgeProfile(StringName profileId, StringName raceId) =>
        new(
            profileId,
            raceId,
            0,
            8,
            12,
            15,
            30,
            45,
            55,
            65,
            new[]
            {
                MakeAgeRule("child"),
                MakeAgeRule("teen"),
                MakeAgeRule("young_adult"),
                MakeAgeRule("adult", selectable: true),
                MakeAgeRule("middle_age"),
                MakeAgeRule(
                    "old",
                    new AttributeModifierDefinition(
                        "constitution",
                        AttributeModifier.ToStringName(AttributeModifierMode.Flat),
                        -2,
                        0,
                        "age",
                        profileId
                    )
                ),
                MakeAgeRule("venerable"),
            },
            new[] { new StringName("adult") },
            new Dictionary<StringName, int> { ["adult"] = 18 }
        );

    private static AgeStageRuleDefinition MakeAgeRule(
        StringName stageId,
        AttributeModifierDefinition modifier = null,
        bool selectable = false
    ) =>
        new(
            stageId,
            stageId.ToString(),
            "Fixture age stage.",
            modifier != null
                ? new[] { modifier }
                : Array.Empty<AttributeModifierDefinition>(),
            Array.Empty<StringName>(),
            Array.Empty<string>(),
            selectable,
            true
        );

    private static bool ContainsError(IReadOnlyList<string> errors, string fragment)
    {
        foreach (string error in errors)
            if (error.Contains(fragment, StringComparison.Ordinal))
                return true;
        return false;
    }

    private static string FormatCreationSurface(PartyMemberState member)
    {
        UnitBaseAttributes attributes = member.progression?.unit_base_attributes;
        return string.Join(
            "|",
            member.display_name,
            member.race_id,
            member.subrace_id,
            member.age_years,
            member.biological_age_years,
            member.age_profile_id,
            member.natural_age_stage_id,
            member.effective_age_stage_id,
            member.racial_growth_profile_id,
            member.racial_growth_points,
            member.racial_growth_year_boundary_world_step,
            attributes?.GetAttributeValue("strength") ?? -1
        );
    }
}
