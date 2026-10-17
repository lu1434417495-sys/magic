using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_racial_hit_point_growth_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDeterministicHealthFormulas();
            TestRacialHitDiceUseIndependentRolls();
            TestAttributeOnlyCreationWithoutContentIsRejectedAtomically();
            TestPromotionRejectsMissingHealthIdentityWithoutMutation();
            TestCreationUsesProductionRaceHitDice();
            TestGrowthStageOverridesFutureDiceWithoutRetroactiveHealth();
            TestManagerPromotionUsesEffectiveIdentityConstitutionAndPersistsVitals();
        }
        catch (Exception error)
        {
            _test.Fail($"Racial HP growth regression threw: {error}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Racial hit point growth regression"));
        }
    }

    private void TestAttributeOnlyCreationWithoutContentIsRejectedAtomically()
    {
        PartyMemberState member = new()
        {
            member_id = "existing_hero",
            display_name = "Existing Hero",
        };
        member.progression.unit_id = member.member_id;
        member.progression.display_name = member.display_name;
        member.progression.unit_base_attributes.SetAttributeValue("constitution", 13);
        member.progression.unit_base_attributes.SetAttributeValue("hp_max", 17);
        member.SetCurrentHp(9);
        using GDictionary beforePayload = member.ToDictionary();
        string before = Json.Stringify(beforePayload);
        using GDictionary creationPayload = new()
        {
            ["display_name"] = "Mutated Hero",
            ["strength"] = 18,
            ["agility"] = 18,
            ["constitution"] = 18,
            ["perception"] = 18,
            ["intelligence"] = 18,
            ["willpower"] = 18,
        };

        bool applied = CharacterCreationService.ApplyCharacterCreationPayloadToMemberWithoutContentSource(
            member,
            creationPayload
        );

        _test.False(applied, "Attribute-only creation requires identity content for racial HP.");
        using GDictionary afterPayload = member.ToDictionary();
        _test.Eq(
            Json.Stringify(afterPayload),
            before,
            "Rejected contentless creation leaves the existing member unchanged."
        );
    }

    private void TestDeterministicHealthFormulas()
    {
        _test.Eq(
            CharacterCreationService.CalculateInitialHpMax(1, 1, 1),
            1,
            "d1 birth HP with very low Constitution is clamped to one."
        );
        _test.Eq(
            ProgressionService.CalculateProfessionHitPointGain(1, 1, 1),
            1,
            "d1 racial and profession rolls with very low Constitution are clamped to one."
        );
        _test.Eq(
            CharacterCreationService.CalculateInitialHpMax(1, 6, 10),
            12,
            "d6 birth HP uses the racial die plus the fixed six-point base."
        );
        _test.Eq(
            CharacterCreationService.CalculateInitialHpMax(1, 12, 14),
            22,
            "d12 birth HP applies twice the Constitution modifier."
        );
        _test.Eq(
            CharacterCreationService.CalculateInitialHpMax(2, 4, 11),
            14,
            "2d4 birth HP maximizes both racial dice and applies Constitution once."
        );
        _test.Eq(
            CharacterCreationService.CalculateInitialHpMax(6, 4, 14),
            34,
            "6d4 birth HP maximizes all racial dice and applies Constitution once."
        );
        _test.Eq(
            ProgressionService.CalculateProfessionHitPointGain(6, 8, 14),
            18,
            "Promotion HP combines the racial and profession rolls before Constitution."
        );
        _test.Eq(
            ProgressionService.CalculateProfessionHitPointGain(15, 10, 14),
            29,
            "Multi-die promotion HP adds the summed racial roll and applies Constitution once."
        );
    }

    private void TestRacialHitDiceUseIndependentRolls()
    {
        AssertIndependentRacialHitDice(2, 4102);
        AssertIndependentRacialHitDice(6, 4106);
    }

    private void AssertIndependentRacialHitDice(int hitDieCount, long seed)
    {
        int expectedTotal = 0;
        int expectedFollowingRoll = 0;
        int actualTotal = 0;
        int actualFollowingRoll = 0;
        try
        {
            TrueRandomSeedService.ConfigureDeterministicForTests(seed);
            for (int dieIndex = 0; dieIndex < hitDieCount; dieIndex++)
                expectedTotal += TrueRandomSeedService.RandiRange(1, 4);
            expectedFollowingRoll = TrueRandomSeedService.RandiRange(1, 10);

            TrueRandomSeedService.ConfigureDeterministicForTests(seed);
            actualTotal = ProgressionService.RollRacialHitDice(hitDieCount, 4);
            actualFollowingRoll = TrueRandomSeedService.RandiRange(1, 10);
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
        }

        _test.Eq(
            actualTotal,
            expectedTotal,
            $"{hitDieCount}d4 racial HP uses {hitDieCount} independent samples and sums them."
        );
        _test.Eq(
            actualFollowingRoll,
            expectedFollowingRoll,
            $"{hitDieCount}d4 racial HP consumes exactly {hitDieCount} random samples."
        );
    }

    private void TestPromotionRejectsMissingHealthIdentityWithoutMutation()
    {
        var member = new PartyMemberState { member_id = "missing_health_identity" };
        member.progression.unit_id = member.member_id;
        member.progression.unit_base_attributes.SetAttributeValue("hp_max", 20);
        var party = new PartyState();
        party.SetMemberState(member);
        using var manager = new CharacterManagementModule();
        manager.setup(party, new Dictionary<StringName, SkillDefinition>(),
            new Dictionary<StringName, ProfessionDefinition>(),
            new Dictionary<StringName, AchievementDefinition>());
        using var before = member.ToDictionary();
        _test.Eq(manager.PromoteProfession(member.member_id, "unknown", null).PromotionFailure,
            PromotionFailureKind.InvalidRequest, "Malformed selection is rejected without requiring a health context.");
        var request = new PromotionCommitRequest("trigger", 1,
            new StringName[] { "trigger" }, Array.Empty<StringName>());
        _test.Eq(manager.PromoteProfession(member.member_id, "unknown", request).PromotionFailure,
            PromotionFailureKind.InvalidRequest, "Missing racial health content returns a typed failure rather than throwing or defaulting a die.");
        using var after = member.ToDictionary();
        _test.Eq(Json.Stringify(after), Json.Stringify(before), "Rejected promotion does not change saved character state.");
    }

    private void TestCreationUsesProductionRaceHitDice()
    {
        ProgressionIdentityCatalogData catalog = GameSessionTestFactory.GetProcessSnapshot().IdentityCatalog;
        PartyMemberState elf = CreateProductionMember(catalog, "elf", 10);
        // Black dragonborn has Constitution +2; compare the racial dice at equal effective Constitution.
        PartyMemberState dragonborn = CreateProductionMember(catalog, "dragonborn", 8);

        _test.True(elf != null && dragonborn != null, "Production elf and dragonborn fixtures should create.");
        if (elf == null || dragonborn == null)
            return;
        _test.Eq(CharacterHealthGrowthRules.ResolveContext(dragonborn, catalog).ConstitutionValue,
            10, "Production dragonborn identity adds Constitution without changing the supplied roll.");
        _test.Eq(
            CharacterHealthGrowthRules.ResolveContext(elf, catalog).RacialHitDieCount,
            1,
            "Existing production races retain one racial hit die."
        );
        _test.Eq(
            CharacterHealthGrowthRules.ResolveContext(dragonborn, catalog).RacialHitDieCount,
            1,
            "Existing production dragonborn retains one racial hit die."
        );
        _test.Eq(elf.GetCurrentHp(), 12, "Production elf d6 initializes 12 HP at Constitution 10.");
        _test.Eq(dragonborn.GetCurrentHp(), 18, "Production dragonborn d12 initializes 18 HP at Constitution 10.");
        _test.Eq(
            dragonborn.GetCurrentHp() - elf.GetCurrentHp(),
            6,
            "Equal effective Constitution preserves the production racial hit-die difference."
        );
    }

    private void TestGrowthStageOverridesFutureDiceWithoutRetroactiveHealth()
    {
        ProgressionIdentityCatalogData catalog = BuildMultiDieGrowthFixtureCatalog();
        PartyMemberState member = new()
        {
            member_id = "multi_die_growth_hero",
            display_name = "Multi Die Growth Hero",
        };
        member.SetIdentity("multi_die_growth_fixture", "");
        member.progression.unit_id = member.member_id;
        member.progression.display_name = member.display_name;
        member.progression.unit_base_attributes.SetAttributeValue("constitution", 11);
        member.progression.unit_base_attributes.SetAttributeValue("hp_max", 14);
        member.SetCurrentHp(7);
        member.SetRacialGrowth("multi_die_growth_profile", 18, 0);

        CharacterHealthGrowthContext initial = CharacterHealthGrowthRules.ResolveContext(
            member,
            catalog
        );
        _test.Eq(initial.RacialHitDieCount, 2, "G18 uses the race-default 2d4 pool.");
        _test.Eq(initial.RacialHitDieSides, 4, "Growth stages do not replace racial die sides.");

        int granted = RacialGrowthService.Grant(
            member,
            catalog,
            "multi_die_growth_profile",
            282
        );
        CharacterHealthGrowthContext mature = CharacterHealthGrowthRules.ResolveContext(
            member,
            catalog
        );
        _test.Eq(granted, 282, "The fixture reaches the adopted G300 cap.");
        _test.Eq(mature.RacialHitDieCount, 6, "G300 overrides future promotion rolls to 6d4.");
        _test.Eq(mature.RacialHitDieSides, 4, "The mature stage still uses d4 sides.");
        _test.Eq(
            member.progression.unit_base_attributes.GetAttributeValue("hp_max"),
            14,
            "Crossing the growth stage does not recalculate birth or historical promotion HP."
        );
        _test.Eq(member.GetCurrentHp(), 7, "Crossing the growth stage does not refill current HP.");
    }

    private void TestManagerPromotionUsesEffectiveIdentityConstitutionAndPersistsVitals()
    {
        ProgressionIdentityCatalogData identityCatalog = BuildHealthFixtureCatalog();
        StringName triggerId = "health_growth_trigger";
        StringName professionId = "health_growth_profession";
        SkillDefinition trigger = TestSkillDefinitionProjection.BuildSkill(triggerId, maxLevel: 1);
        ProfessionDefinition profession = BuildD1Profession(professionId);
        PartyMemberState member = new()
        {
            member_id = "health_growth_hero",
            display_name = "Health Growth Hero",
        };
        member.SetIdentity("health_fixture", "");
        member.progression.unit_id = member.member_id;
        member.progression.display_name = member.display_name;
        member.progression.unit_base_attributes.SetAttributeValue("constitution", 1);
        member.progression.unit_base_attributes.SetAttributeValue("hp_max", 20);
        member.SetCurrentHp(7);
        member.progression.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = triggerId,
            is_learned = true,
            skill_level = 1,
        });
        PartyState party = new();
        party.SetMemberState(member);
        party.active_member_ids.Add(member.member_id);

        CharacterHealthGrowthContext resolved = CharacterHealthGrowthRules.ResolveContext(
            member,
            identityCatalog
        );
        _test.Eq(resolved.RacialHitDieSides, 1, "Promotion context reads the fixture race d1.");
        _test.Eq(resolved.RacialHitDieCount, 1, "A race without a growth override retains one die.");
        _test.Eq(resolved.ConstitutionValue, 21, "Promotion context includes race Constitution, not raw base Constitution.");
        _test.Eq(
            ProgressionService.CalculateProfessionHitPointGain(1, 1, 1),
            1,
            "Raw Constitution would clamp the deterministic promotion gain to one."
        );

        using CharacterManagementModule manager = new();
        manager.setup(
            party,
            new Dictionary<StringName, SkillDefinition> { [triggerId] = trigger },
            new Dictionary<StringName, ProfessionDefinition> { [professionId] = profession },
            new Dictionary<StringName, AchievementDefinition>(),
            progression_identity_catalog: identityCatalog
        );
        IReadOnlyList<PendingProfessionChoice> offers = manager.GetPromotionOffers(member.member_id);
        _test.Eq(offers.Count, 1, "The fixture exposes one formal promotion offer.");
        if (offers.Count != 1)
            return;
        PromotionCommitRequest selection = offers[0].DefaultSelection;
        CharacterProgressionDelta first = manager.PromoteProfession(
            member.member_id,
            professionId,
            selection
        );

        _test.Eq(first.PromotionFailure, PromotionFailureKind.None, "Formal manager promotion succeeds.");
        _test.Eq(
            member.progression.unit_base_attributes.GetAttributeValue("hp_max"),
            32,
            "Formal promotion uses effective Constitution 21 for deterministic d1+d1 gain 12."
        );
        _test.Eq(member.GetCurrentHp(), 7, "Increasing HP maximum does not refill current HP.");

        CharacterProgressionDelta replay = manager.PromoteProfession(
            member.member_id,
            professionId,
            selection
        );
        _test.Eq(replay.PromotionFailure, PromotionFailureKind.AlreadyUsed, "Repeated submission is rejected.");
        _test.Eq(
            member.progression.unit_base_attributes.GetAttributeValue("hp_max"),
            32,
            "Repeated submission does not add HP again."
        );

        using GDictionary savedMember = member.ToDictionary();
        PartyMemberState restored = PartyMemberState.FromDictionary(savedMember);
        _test.True(restored != null, "Promoted member save payload round trips.");
        _test.Eq(
            restored?.progression.unit_base_attributes.GetAttributeValue("hp_max") ?? -1,
            32,
            "Save/load preserves rolled HP maximum without rerolling."
        );
        _test.Eq(restored?.GetCurrentHp() ?? -1, 7, "Save/load preserves current HP independently.");
    }

    private static PartyMemberState CreateProductionMember(
        ProgressionIdentityCatalogData catalog,
        StringName raceId,
        int constitution
    )
    {
        RaceDefinition race = catalog.RaceDefs[raceId];
        StringName subraceId = race.DefaultSubraceId;
        AgeProfileDefinition ageProfile = RacialGrowthRules.ResolveAgeProfile(catalog, raceId, subraceId);
        StringName stageId = ageProfile.CreationStageIds[0];
        int age = ageProfile.DefaultAgeByStage[stageId];
        using GDictionary payload = new()
        {
            ["display_name"] = $"{raceId} HP Test",
            ["race_id"] = raceId,
            ["subrace_id"] = subraceId,
            ["age_years"] = age,
            ["biological_age_years"] = age,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = ageProfile.ProfileId,
            ["natural_age_stage_id"] = stageId,
            ["effective_age_stage_id"] = stageId,
            ["effective_age_stage_source_type"] = "",
            ["effective_age_stage_source_id"] = "",
            ["body_size_category"] = race.BodySizeCategory,
            ["strength"] = 10,
            ["agility"] = 10,
            ["constitution"] = constitution,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
            ["action_threshold"] = 30,
            ["reroll_count"] = 0,
        };
        return CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"{raceId}_hp_test",
            payload,
            catalog
        );
    }

    private static ProgressionIdentityCatalogData BuildHealthFixtureCatalog()
    {
        RaceDefinition race = new(
            "health_fixture",
            "Health Fixture",
            "Regression-only identity Constitution source.",
            "human_age_profile",
            "",
            Array.Empty<StringName>(),
            "medium",
            6,
            1,
            new[]
            {
                new AttributeModifierDefinition(
                    "constitution",
                    "flat",
                    20,
                    0,
                    "race",
                    "health_fixture"
                ),
            },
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
        return new ProgressionIdentityCatalogData(
            new Dictionary<StringName, RaceDefinition> { [race.RaceId] = race },
            new Dictionary<StringName, SubraceDefinition>(),
            new Dictionary<StringName, AgeProfileDefinition>(),
            new Dictionary<StringName, BloodlineDefinition>(),
            new Dictionary<StringName, BloodlineStageDefinition>(),
            new Dictionary<StringName, AscensionDefinition>(),
            new Dictionary<StringName, AscensionStageDefinition>(),
            new Dictionary<StringName, StageAdvancementDefinition>()
        );
    }

    private static ProgressionIdentityCatalogData BuildMultiDieGrowthFixtureCatalog()
    {
        RaceDefinition race = new(
            "multi_die_growth_fixture",
            "Multi Die Growth Fixture",
            "Regression-only staged racial hit dice.",
            "",
            "",
            Array.Empty<StringName>(),
            "medium",
            6,
            4,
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
            racialGrowthProfileId: "multi_die_growth_profile",
            hitDieCount: 2
        );
        var growth = new RacialGrowthProfileDefinition(
            "multi_die_growth_profile",
            race.RaceId,
            300,
            new[]
            {
                new RacialGrowthStageDefinition(
                    "potential",
                    "Potential",
                    0,
                    Array.Empty<AttributeModifierDefinition>()
                ),
                new RacialGrowthStageDefinition(
                    "strengthening",
                    "Strengthening",
                    100,
                    Array.Empty<AttributeModifierDefinition>(),
                    racialHitDieCount: 3
                ),
                new RacialGrowthStageDefinition(
                    "sturdy",
                    "Sturdy",
                    160,
                    Array.Empty<AttributeModifierDefinition>(),
                    racialHitDieCount: 4
                ),
                new RacialGrowthStageDefinition(
                    "manifest",
                    "Manifest",
                    220,
                    Array.Empty<AttributeModifierDefinition>(),
                    racialHitDieCount: 5
                ),
                new RacialGrowthStageDefinition(
                    "mature",
                    "Mature",
                    260,
                    Array.Empty<AttributeModifierDefinition>(),
                    racialHitDieCount: 5
                ),
                new RacialGrowthStageDefinition(
                    "complete",
                    "Complete",
                    300,
                    Array.Empty<AttributeModifierDefinition>(),
                    racialHitDieCount: 6
                ),
            },
            18
        );
        return new ProgressionIdentityCatalogData(
            new Dictionary<StringName, RaceDefinition> { [race.RaceId] = race },
            new Dictionary<StringName, SubraceDefinition>(),
            new Dictionary<StringName, AgeProfileDefinition>(),
            new Dictionary<StringName, BloodlineDefinition>(),
            new Dictionary<StringName, BloodlineStageDefinition>(),
            new Dictionary<StringName, AscensionDefinition>(),
            new Dictionary<StringName, AscensionStageDefinition>(),
            new Dictionary<StringName, StageAdvancementDefinition>(),
            racialGrowthProfileDefs: new Dictionary<StringName, RacialGrowthProfileDefinition>
            {
                [growth.ProfileId] = growth,
            }
        );
    }

    private static ProfessionDefinition BuildD1Profession(StringName professionId) =>
        new(
            professionId,
            "Health Growth Profession",
            "Regression-only d1 profession.",
            1,
            1,
            "full",
            true,
            "",
            null,
            Array.Empty<ProfessionRankRequirementDefinition>(),
            Array.Empty<ProfessionGrantedSkillDefinition>(),
            Array.Empty<AttributeModifierDefinition>(),
            Array.Empty<ProfessionActiveConditionDefinition>(),
            "auto",
            "count_when_hidden"
        );
}
