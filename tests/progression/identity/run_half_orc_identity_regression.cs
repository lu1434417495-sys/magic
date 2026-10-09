#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_half_orc_identity_regression : LifecycleTestSceneTree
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
        StringName TraitId
    )[] Branches =
    {
        ("rabbit_half_orc", 12, 12, 10, 10, 8, 10, 16, "rabbit_powerful_hindlegs"),
        ("cat_half_orc", 10, 14, 10, 10, 8, 10, 16, "cat_light_landing"),
        ("wolf_half_orc", 12, 10, 10, 12, 8, 10, 16, "wolf_pack_tactics"),
        ("fox_half_orc", 10, 12, 10, 12, 8, 10, 16, "fox_agile_guard"),
        ("tiger_half_orc", 13, 12, 10, 10, 8, 10, 16, "savage_attacks"),
        ("bear_half_orc", 11, 10, 13, 10, 8, 10, 21, "bear_thick_build"),
        ("bull_half_orc", 14, 10, 11, 10, 8, 10, 16, "bull_powerful_shove"),
        ("boar_half_orc", 10, 10, 13, 10, 8, 12, 18, "relentless_endurance"),
    };

    private readonly TestHarness _test = new();
    private ContentSnapshot _content = null!;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            AssertProductionIdentityContract();
            AssertEightBranchesCreateWithoutMutatingRolls();
            AssertRabbitSkillGrant();
            AssertRabbitAndCatBattleProjectionIsIdempotent();
            AssertRetiredIdentityAndSaveVersion();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected half-orc identity exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Half-orc identity regression"));
        }
    }

    private void AssertProductionIdentityContract()
    {
        ProgressionIdentityCatalogData catalog = _content.IdentityCatalog;
        _test.True(catalog.RaceDefs.TryGetValue("half_orc", out RaceDefinition? race),
            "production snapshot publishes the half-orc race");
        if (race == null)
            return;

        _test.Eq(race.DefaultSubraceId, new StringName("rabbit_half_orc"),
            "rabbit half-orc is the default branch");
        _test.Eq(race.SubraceIds.Count, 8, "half-orc publishes exactly eight branches");
        _test.Eq(race.SubraceIds.Distinct().Count(), 8,
            "half-orc branch IDs contain no duplicates");
        _test.False(race.SubraceIds.Contains(new StringName("standard_half_orc")),
            "retired standard_half_orc is absent from the race contract");
        _test.True(race.TraitIds.SequenceEqual(
                new[] { new StringName("darkvision"), new StringName("menacing") }),
            "half-orc parent keeps only darkvision and menacing");
        _test.Eq(race.AttributeModifiers.Count, 1,
            "half-orc parent owns only the shared intelligence penalty");
        _test.True(HasModifier(race.AttributeModifiers, "intelligence", "flat", -2,
                "race", "half_orc"),
            "half-orc parent applies intelligence minus two from the race source");
        _test.Eq(race.RacialGrowthProfileId, new StringName(""),
            "half-orc does not add a zero-yield racial growth binding");
        _test.Eq(race.HitDieSides, 10, "half-orc keeps its d10 racial hit die");

        AgeProfileDefinition age = catalog.AgeProfileDefs["half_orc_age_profile"];
        _test.True(age.CreationStageIds.SequenceEqual(new[] { new StringName("adult") }),
            "half-orc creation keeps adult as its sole stage");
        _test.Eq(age.DefaultAgeByStage["adult"], 18,
            "half-orc adult creation age remains eighteen");
    }

    private void AssertEightBranchesCreateWithoutMutatingRolls()
    {
        ProgressionIdentityCatalogData catalog = _content.IdentityCatalog;
        StringName[] attributes = UnitBaseAttributes.GetBaseAttributeIdsTyped().ToArray();

        foreach (var branch in Branches)
        {
            _test.True(catalog.SubraceDefs.TryGetValue(branch.SubraceId,
                    out SubraceDefinition? subrace),
                $"production snapshot publishes {branch.SubraceId}");
            if (subrace == null)
                continue;

            _test.Eq(subrace.ParentRaceId, new StringName("half_orc"),
                $"{branch.SubraceId} belongs to half_orc");
            _test.True(subrace.TraitIds.SequenceEqual(new[] { branch.TraitId }),
                $"{branch.SubraceId} has exactly its approved branch trait");
            _test.Eq(subrace.TraitIds.Concat(catalog.RaceDefs["half_orc"].TraitIds)
                    .Distinct().Count(),
                subrace.TraitIds.Count + catalog.RaceDefs["half_orc"].TraitIds.Count,
                $"{branch.SubraceId} does not duplicate a parent trait");
            _test.Eq(subrace.RacialGrowthProfileIdOverride, new StringName(""),
                $"{branch.SubraceId} does not add a zero-yield growth override");

            PartyMemberState? member = CreateMember(branch.SubraceId);
            _test.True(member != null, $"{branch.SubraceId} creates from production content");
            if (member == null)
                continue;

            int[] expected =
            {
                branch.Strength,
                branch.Agility,
                branch.Constitution,
                branch.Perception,
                branch.Intelligence,
                branch.Willpower,
            };
            AttributeSnapshot snapshot = Snapshot(member);
            for (int index = 0; index < attributes.Length; index++)
            {
                _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(attributes[index]),
                    10, $"{branch.SubraceId} keeps the original {attributes[index]} roll");
                _test.Eq(snapshot.GetValue(attributes[index]), expected[index],
                    $"{branch.SubraceId} final {attributes[index]} matches race plus subrace sources");
            }

            _test.Eq(member.age_years, 18, $"{branch.SubraceId} narrative age remains eighteen");
            _test.Eq(member.biological_age_years, 18,
                $"{branch.SubraceId} biological age remains eighteen");
            _test.Eq(member.natural_age_stage_id, new StringName("adult"),
                $"{branch.SubraceId} starts as adult");
            _test.Eq(member.racial_growth_profile_id, new StringName(""),
                $"{branch.SubraceId} stores no racial growth profile");
            _test.Eq(member.GetCurrentHp(), branch.BirthHp,
                $"{branch.SubraceId} initializes the approved birth HP");
            _test.Eq(snapshot.GetValue("hp_max"), branch.BirthHp,
                $"{branch.SubraceId} effective birth HP is stable");
        }
    }

    private void AssertRabbitSkillGrant()
    {
        SubraceDefinition rabbit = _content.IdentityCatalog.SubraceDefs["rabbit_half_orc"];
        _test.Eq(rabbit.RacialGrantedSkills.Count, 1,
            "rabbit half-orc declares exactly one racial skill grant");
        RacialGrantedSkillDefinition grant = rabbit.RacialGrantedSkills.Single();
        _test.Eq(grant.SkillId, new StringName("racial_rabbit_leap"),
            "rabbit half-orc grants racial_rabbit_leap");
        _test.Eq(grant.MinimumSkillLevel, 1, "rabbit leap is granted at level one");
        _test.Eq(grant.ChargeKind, new StringName("at_will"), "rabbit leap is at-will");
        _test.Eq(grant.Charges, 0, "at-will rabbit leap has no charge pool");

        PartyMemberState? rabbitMember = CreateMember("rabbit_half_orc");
        if (rabbitMember == null)
            return;
        UnitSkillProgress progress = rabbitMember.progression.GetSkillProgress("racial_rabbit_leap");
        _test.True(progress?.is_learned == true,
            "rabbit half-orc learns racial_rabbit_leap through the real grant service");
        _test.Eq(progress?.skill_level ?? -1, 1, "rabbit leap stays at level one");
        _test.Eq(progress?.granted_source_type ?? new StringName(""),
            UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Subrace),
            "rabbit leap records a subrace grant source");
        _test.Eq(progress?.granted_source_id ?? new StringName(""),
            new StringName("rabbit_half_orc"),
            "rabbit leap records the concrete rabbit branch source");
    }

    private void AssertRabbitAndCatBattleProjectionIsIdempotent()
    {
        PartyMemberState? rabbit = CreateMember("rabbit_half_orc");
        PartyMemberState? cat = CreateMember("cat_half_orc");
        if (rabbit == null || cat == null)
        {
            _test.Fail("rabbit and cat battle projection prerequisites create successfully");
            return;
        }

        PartyState party = BuildParty(rabbit, cat);
        using CharacterManagementModule manager = BuildManager(party);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items,
                trait_defs: _content.Traits);
            IReadOnlyList<BattleUnitState> units = runtime._unit_factory.BuildAllyUnits(
                party, new GDictionary());
            BattleUnitState rabbitUnit = units.Single(unit => unit.source_member_id == rabbit.member_id);
            BattleUnitState catUnit = units.Single(unit => unit.source_member_id == cat.member_id);

            AssertRabbitBattleValues(rabbitUnit, "initial projection");
            _test.Eq(BattleInnateTraitRules.GetFallDamageLayerReduction(catUnit), 2,
                "initial cat projection exposes two fall-damage layers of reduction");

            runtime._unit_factory.RefreshEquipmentProjection(rabbitUnit);
            runtime._unit_factory.RefreshEquipmentProjection(catUnit);
            runtime._unit_factory.RefreshEquipmentProjection(rabbitUnit);
            runtime._unit_factory.RefreshEquipmentProjection(catUnit);

            AssertRabbitBattleValues(rabbitUnit, "repeated refresh");
            _test.Eq(BattleInnateTraitRules.GetFallDamageLayerReduction(catUnit), 2,
                "repeated refresh keeps cat fall reduction at two without accumulation");
            _test.Eq(rabbitUnit.GetStatusEffect(BattleInnateTraitRules.JumpDistanceStatusId).stacks, 1,
                "rabbit jump-distance status stays a single projected instance");
            _test.Eq(catUnit.GetStatusEffect(BattleInnateTraitRules.FallDamageLayerStatusId).stacks, 1,
                "cat fall-reduction status stays a single projected instance");
        }
        finally
        {
            runtime.Dispose();
        }
    }

    private void AssertRabbitBattleValues(BattleUnitState unit, string phase)
    {
        _test.True(unit.HasAtWillIdentitySkillTyped("racial_rabbit_leap"),
            $"{phase} projects the rabbit identity grant as at-will");
        _test.Eq(BattleInnateTraitRules.GetJumpDistanceBonus(unit), 2,
            $"{phase} exposes rabbit jump distance plus two");
        _test.Eq(BattleInnateTraitRules.GetJumpArcHeightBonus(unit), 1,
            $"{phase} exposes rabbit jump arc height plus one");
    }

    private void AssertRetiredIdentityAndSaveVersion()
    {
        _test.False(_content.IdentityCatalog.SubraceDefs.ContainsKey("standard_half_orc"),
            "retired standard_half_orc is absent from the published identity catalog");
        _test.True(
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                "retired_standard_half_orc", BuildCreationPayload("standard_half_orc"),
                _content.IdentityCatalog) == null,
            "retired standard_half_orc payload is rejected instead of aliased"
        );
        _test.True(SaveSchemaVersions.SaveVersion >= 28,
            "save schema is newer than the last pre-eight-branch half-orc schema");
    }

    private PartyMemberState? CreateMember(StringName subraceId)
    {
        PartyMemberState? member =
            CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
                $"half_orc_{subraceId}",
                BuildCreationPayload(subraceId),
                _content.IdentityCatalog
            );
        if (member != null)
        {
            bool granted = RacialSkillGrantService.BackfillMember(
                member, _content.IdentityCatalog, _content.Skills, _content.Professions);
            _test.Eq(granted, subraceId == "rabbit_half_orc",
                $"{subraceId} only reports a change when a racial active skill is granted");
            _test.False(RacialSkillGrantService.BackfillMember(
                    member, _content.IdentityCatalog, _content.Skills, _content.Professions),
                $"{subraceId} repeated racial grants do not add a second skill");
        }
        return member;
    }

    private static GDictionary BuildCreationPayload(StringName subraceId) => new()
    {
        ["display_name"] = "Half-orc Identity Test",
        ["race_id"] = "half_orc",
        ["subrace_id"] = subraceId,
        ["age_years"] = 18,
        ["biological_age_years"] = 18,
        ["astral_memory_years"] = 0,
        ["birth_at_world_step"] = 0,
        ["age_profile_id"] = "half_orc_age_profile",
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
        party.leader_member_id = members[0].member_id;
        party.main_character_member_id = members[0].member_id;
        return party;
    }

    private static bool HasModifier(
        IReadOnlyList<AttributeModifierDefinition> modifiers,
        StringName attributeId,
        StringName mode,
        int value,
        StringName sourceType,
        StringName sourceId
    ) => modifiers.Any(modifier =>
        modifier.AttributeId == attributeId
        && modifier.Mode == mode
        && modifier.Value == value
        && modifier.SourceType == sourceType
        && modifier.SourceId == sourceId);
}
