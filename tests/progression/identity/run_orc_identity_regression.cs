#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_orc_identity_regression : LifecycleTestSceneTree
{
    private static readonly (StringName OrcId, StringName HalfOrcId)[] Branches =
    {
        ("rabbit_orc", "rabbit_half_orc"),
        ("cat_orc", "cat_half_orc"),
        ("wolf_orc", "wolf_half_orc"),
        ("fox_orc", "fox_half_orc"),
        ("tiger_orc", "tiger_half_orc"),
        ("bear_orc", "bear_half_orc"),
        ("bull_orc", "bull_half_orc"),
        ("boar_orc", "boar_half_orc"),
    };

    private readonly TestHarness _test = new();
    private ContentSnapshot _content = null!;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            AssertProductionDefinitionsAndCreationOptions();
            Dictionary<StringName, PartyMemberState> orcs = CreateOrcBranches();
            AssertBattleProjectionMatchesHalfOrc(orcs);
            AssertPartySaveRoundTrip(orcs);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected orc identity exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Orc identity regression"));
        }
    }

    private void AssertProductionDefinitionsAndCreationOptions()
    {
        ProgressionIdentityCatalogData catalog = _content.IdentityCatalog;
        _test.True(catalog.RaceDefs.TryGetValue("orc", out RaceDefinition? orc),
            "production snapshot publishes the orc race");
        _test.True(catalog.RaceDefs.TryGetValue("half_orc", out RaceDefinition? halfOrc),
            "comparison fixture keeps the half-orc race");
        if (orc == null || halfOrc == null)
            return;

        _test.Eq(orc.DefaultSubraceId, new StringName("tiger_orc"),
            "tiger orc is the default branch");
        _test.Eq(orc.BodySizeCategory, new StringName("medium"),
            "orc uses the medium body-size category");
        _test.Eq(orc.BaseSpeed, 6, "orc base speed is six");
        _test.Eq(orc.HitDieSides, 10, "orc uses a d10 racial hit die");
        _test.True(orc.TraitIds.SequenceEqual(halfOrc.TraitIds),
            "orc parent traits match half-orc darkvision and menacing");
        _test.True(orc.TraitIds.SequenceEqual(
                new[] { new StringName("darkvision"), new StringName("menacing") }),
            "orc parent contains exactly darkvision and menacing");
        AssertGrantedSkillsEqual(orc.RacialGrantedSkills, halfOrc.RacialGrantedSkills,
            "orc parent racial grants match half-orc");
        AssertAttributeModifiersEquivalent(orc.AttributeModifiers, halfOrc.AttributeModifiers,
            "race", "orc", "orc parent attributes match half-orc with an orc source");
        _test.Eq(orc.RacialGrowthProfileId, new StringName(""),
            "orc does not bind a racial growth profile");
        _test.True(RacialGrowthRules.ResolveGrowthProfile(catalog, "orc", "tiger_orc") == null,
            "orc resolves no maturity growth profile");

        IReadOnlyList<StringName> creationRaces =
            CharacterCreationIdentityOptionService.CollectCreationRaceIds(catalog);
        _test.True(creationRaces.Contains(new StringName("orc")),
            "orc appears in production character-creation race options");
        IReadOnlyList<StringName> creationBranches =
            CharacterCreationIdentityOptionService.CollectSubraceIdsForRace(catalog, "orc");
        _test.True(creationBranches.OrderBy(id => (string)id).SequenceEqual(
                Branches.Select(branch => branch.OrcId).OrderBy(id => (string)id)),
            "character creation exposes exactly the eight orc branches");

        AgeProfileDefinition age = catalog.AgeProfileDefs["orc_age_profile"];
        _test.Eq(age.RaceId, new StringName("orc"),
            "orc age profile belongs to orc");
        _test.Eq(age.TeenAge, 10, "orc teen threshold is ten");
        _test.Eq(age.YoungAdultAge, 13, "orc young-adult threshold is thirteen");
        _test.Eq(age.AdultAge, 15, "orc adult threshold is fifteen");
        _test.Eq(age.MiddleAge, 30, "orc middle-age threshold is thirty");
        _test.Eq(age.OldAge, 45, "orc old-age threshold is forty-five");
        _test.Eq(age.VenerableAge, 55, "orc venerable threshold is fifty-five");
        _test.Eq(age.MaxNaturalAge, 65, "orc maximum natural age is sixty-five");
        _test.True(age.CreationStageIds.SequenceEqual(
                new[] { new StringName("adult") }),
            "orc creation offers adult as its sole age stage");
        _test.Eq(age.DefaultAgeByStage["adult"], 18,
            "orc adult creation age defaults to eighteen");

        foreach ((StringName orcId, StringName halfOrcId) in Branches)
        {
            _test.True(catalog.SubraceDefs.TryGetValue(orcId, out SubraceDefinition? branch),
                $"production snapshot publishes {orcId}");
            _test.True(catalog.SubraceDefs.TryGetValue(halfOrcId,
                    out SubraceDefinition? halfOrcBranch),
                $"comparison fixture keeps {halfOrcId}");
            if (branch == null || halfOrcBranch == null)
                continue;

            _test.Eq(branch.ParentRaceId, new StringName("orc"),
                $"{orcId} belongs to orc");
            _test.True(branch.TraitIds.SequenceEqual(halfOrcBranch.TraitIds),
                $"{orcId} inherits the corresponding half-orc trait set");
            AssertGrantedSkillsEqual(branch.RacialGrantedSkills,
                halfOrcBranch.RacialGrantedSkills,
                $"{orcId} inherits the corresponding half-orc racial grants");
            AssertAttributeModifiersEquivalent(branch.AttributeModifiers,
                halfOrcBranch.AttributeModifiers, "subrace", orcId,
                $"{orcId} attributes match {halfOrcId} with an orc source");
            _test.Eq(orc.TraitIds.Concat(branch.TraitIds).Distinct().Count(),
                orc.TraitIds.Count + branch.TraitIds.Count,
                $"{orcId} does not duplicate a parent trait");
            _test.Eq(orc.RacialGrantedSkills.Select(grant => grant.SkillId)
                    .Concat(branch.RacialGrantedSkills.Select(grant => grant.SkillId))
                    .Distinct().Count(),
                orc.RacialGrantedSkills.Count + branch.RacialGrantedSkills.Count,
                $"{orcId} does not duplicate a parent racial skill grant");
            _test.Eq(branch.RacialGrowthProfileIdOverride, new StringName(""),
                $"{orcId} does not override a racial growth profile");
        }
    }

    private Dictionary<StringName, PartyMemberState> CreateOrcBranches()
    {
        var members = new Dictionary<StringName, PartyMemberState>();
        foreach ((StringName orcId, StringName halfOrcId) in Branches)
        {
            PartyMemberState? member = CreateMember("orc", orcId);
            _test.True(member != null, $"{orcId} creates through the production identity catalog");
            if (member == null)
                continue;

            members[orcId] = member;
            PartyMemberState? halfOrc = CreateMember("half_orc", halfOrcId);
            _test.True(halfOrc != null,
                $"{orcId} attribute comparison half-orc creates successfully");
            AttributeSnapshot orcSnapshot = Snapshot(member);
            AttributeSnapshot? halfOrcSnapshot = halfOrc == null ? null : Snapshot(halfOrc);
            foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            {
                _test.Eq(member.progression.unit_base_attributes.GetAttributeValue(attributeId),
                    10, $"{orcId} preserves the shared raw {attributeId} roll");
                if (halfOrcSnapshot != null)
                {
                    _test.Eq(orcSnapshot.GetValue(attributeId),
                        halfOrcSnapshot.GetValue(attributeId),
                        $"{orcId} final {attributeId} matches its half-orc baseline");
                }
            }
            _test.Eq(member.age_years, 18, $"{orcId} starts at narrative age eighteen");
            _test.Eq(member.biological_age_years, 18,
                $"{orcId} starts at biological age eighteen");
            _test.Eq(member.natural_age_stage_id, new StringName("adult"),
                $"{orcId} starts in the adult age stage");
            _test.Eq(member.racial_growth_profile_id, new StringName(""),
                $"{orcId} receives no racial growth profile");
            _test.Eq(member.racial_growth_points, 0,
                $"{orcId} receives no creation or maturity growth points");

            bool changed = RacialSkillGrantService.BackfillMember(
                member, _content.IdentityCatalog, _content.Skills, _content.Professions);
            _test.Eq(changed, orcId == "rabbit_orc",
                $"{orcId} reports a grant change only when rabbit leap is added");
            _test.False(RacialSkillGrantService.BackfillMember(
                    member, _content.IdentityCatalog, _content.Skills, _content.Professions),
                $"{orcId} racial grant backfill is idempotent");
        }

        _test.Eq(members.Count, Branches.Length,
            "all eight orc branches create successfully");
        if (members.TryGetValue("rabbit_orc", out PartyMemberState? rabbit))
        {
            UnitSkillProgress? leap = rabbit.progression.GetSkillProgress("racial_rabbit_leap");
            _test.True(leap?.is_learned == true,
                "rabbit orc learns racial_rabbit_leap through the real grant service");
            _test.Eq(leap?.granted_source_type ?? new StringName(""),
                UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Subrace),
                "rabbit leap records a subrace grant source");
            _test.Eq(leap?.granted_source_id ?? new StringName(""),
                new StringName("rabbit_orc"),
                "rabbit leap records rabbit_orc as its concrete source");
            _test.Eq(rabbit.progression.GetSortedSkillIdsTyped()
                    .Count(skillId => skillId == "racial_rabbit_leap"),
                1, "rabbit leap is present exactly once after repeated backfill");
        }
        return members;
    }

    private void AssertBattleProjectionMatchesHalfOrc(
        IReadOnlyDictionary<StringName, PartyMemberState> orcs)
    {
        if (orcs.Count != Branches.Length)
            return;

        var allMembers = new List<PartyMemberState>(Branches.Length * 2);
        foreach ((StringName orcId, StringName halfOrcId) in Branches)
        {
            allMembers.Add(orcs[orcId]);
            PartyMemberState? halfOrc = CreateMember("half_orc", halfOrcId);
            _test.True(halfOrc != null, $"{halfOrcId} comparison member creates successfully");
            if (halfOrc == null)
                return;
            RacialSkillGrantService.BackfillMember(
                halfOrc, _content.IdentityCatalog, _content.Skills, _content.Professions);
            allMembers.Add(halfOrc);
        }

        PartyState party = BuildParty(allMembers);
        using CharacterManagementModule manager = BuildManager(party);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _content.Items,
                trait_defs: _content.Traits);
            IReadOnlyList<BattleUnitState> units = runtime._unit_factory.BuildAllyUnits(
                party, new GDictionary());
            _test.Eq(units.Count, Branches.Length * 2,
                "battle factory projects every orc and half-orc comparison member");

            foreach ((StringName orcId, StringName halfOrcId) in Branches)
            {
                PartyMemberState orcMember = orcs[orcId];
                PartyMemberState halfOrcMember = allMembers.Single(member =>
                    member.subrace_id == halfOrcId);
                BattleUnitState orcUnit = units.Single(unit =>
                    unit.source_member_id == orcMember.member_id);
                BattleUnitState halfOrcUnit = units.Single(unit =>
                    unit.source_member_id == halfOrcMember.member_id);

                _test.Eq(orcUnit.GetBodySizeCategory(), halfOrcUnit.GetBodySizeCategory(),
                    $"{orcId} battle body size matches {halfOrcId}");
                _test.Eq(orcUnit.HasVisionTag("darkvision"),
                    halfOrcUnit.HasVisionTag("darkvision"),
                    $"{orcId} battle darkvision matches {halfOrcId}");
                _test.True(EffectiveTraitIds(orcUnit).SequenceEqual(
                        EffectiveTraitIds(halfOrcUnit)),
                    $"{orcId} battle effective traits match {halfOrcId}");
                _test.Eq(orcUnit.HasAtWillIdentitySkillTyped("racial_rabbit_leap"),
                    halfOrcUnit.HasAtWillIdentitySkillTyped("racial_rabbit_leap"),
                    $"{orcId} battle identity-skill projection matches {halfOrcId}");
            }
        }
        finally
        {
            runtime.Dispose();
        }
    }

    private void AssertPartySaveRoundTrip(
        IReadOnlyDictionary<StringName, PartyMemberState> orcs)
    {
        if (orcs.Count != Branches.Length)
            return;

        PartyState party = BuildParty(Branches.Select(branch => orcs[branch.OrcId]));
        using GodotProjectionLease<GDictionary> lease =
            party.ToDictionaryLease("run_orc_identity_regression.party_round_trip");
        PartyState? restored = PartyState.FromDictionary(lease.Value);
        _test.True(restored != null, "orc PartyState current save payload round-trips");
        if (restored == null)
            return;

        IReadOnlyList<string> identityErrors =
            IdentityPayloadValidator.ValidatePartyIdentityForContentSource(
                restored, _content.IdentityCatalog);
        _test.Eq(identityErrors.Count, 0,
            $"restored orc party is accepted by the current identity catalog: "
            + string.Join(" | ", identityErrors));

        foreach ((StringName orcId, _) in Branches)
        {
            PartyMemberState original = orcs[orcId];
            PartyMemberState? copy = restored.GetMemberState(original.member_id);
            _test.True(copy != null, $"save round-trip keeps {orcId}");
            if (copy == null)
                continue;
            _test.Eq(copy.race_id, new StringName("orc"),
                $"save round-trip keeps {orcId} race identity");
            _test.Eq(copy.subrace_id, orcId,
                $"save round-trip keeps {orcId} subrace identity");
            _test.Eq(copy.age_profile_id, new StringName("orc_age_profile"),
                $"save round-trip keeps {orcId} age profile");
            _test.Eq(copy.age_years, 18, $"save round-trip keeps {orcId} narrative age");
            _test.Eq(copy.biological_age_years, 18,
                $"save round-trip keeps {orcId} biological age");
            _test.Eq(copy.natural_age_stage_id, new StringName("adult"),
                $"save round-trip keeps {orcId} adult stage");
            _test.Eq(copy.racial_growth_profile_id, new StringName(""),
                $"save round-trip keeps {orcId} without a growth profile");
            _test.Eq(copy.racial_growth_points, 0,
                $"save round-trip keeps {orcId} growth points at zero");
            AttributeSnapshot originalSnapshot = Snapshot(original);
            AttributeSnapshot restoredSnapshot = Snapshot(copy);
            foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            {
                _test.Eq(copy.progression.unit_base_attributes.GetAttributeValue(attributeId),
                    10, $"save round-trip keeps {orcId} raw {attributeId} roll");
                _test.Eq(restoredSnapshot.GetValue(attributeId),
                    originalSnapshot.GetValue(attributeId),
                    $"save round-trip keeps {orcId} final {attributeId}");
            }
            _test.True(copy.progression.GetSortedSkillIdsTyped().SequenceEqual(
                    original.progression.GetSortedSkillIdsTyped()),
                $"save round-trip keeps {orcId} skills without duplication");
        }

        PartyMemberState restoredRabbit = restored.GetMemberStates()
            .Single(member => member.subrace_id == "rabbit_orc");
        UnitSkillProgress? leap = restoredRabbit.progression
            .GetSkillProgress("racial_rabbit_leap");
        _test.Eq(leap?.granted_source_type ?? new StringName(""),
            UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Subrace),
            "save round-trip keeps rabbit leap source type");
        _test.Eq(leap?.granted_source_id ?? new StringName(""),
            new StringName("rabbit_orc"),
            "save round-trip keeps rabbit leap source identity");
    }

    private PartyMemberState? CreateMember(StringName raceId, StringName subraceId) =>
        CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"{raceId}_{subraceId}",
            BuildCreationPayload(raceId, subraceId),
            _content.IdentityCatalog
        );

    private static GDictionary BuildCreationPayload(StringName raceId, StringName subraceId) =>
        new()
        {
            ["display_name"] = "Orc Identity Test",
            ["race_id"] = raceId,
            ["subrace_id"] = subraceId,
            ["age_years"] = 18,
            ["biological_age_years"] = 18,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = raceId == "orc"
                ? "orc_age_profile"
                : "half_orc_age_profile",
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

    private CharacterManagementModule BuildManager(PartyState party)
    {
        var manager = new CharacterManagementModule();
        manager.setup(party, _content.Skills, _content.Professions, _content.Achievements,
            _content.Items, _content.Quests, _content.Traits, null, _content.IdentityCatalog);
        return manager;
    }

    private AttributeSnapshot Snapshot(PartyMemberState member)
    {
        var service = new AttributeService();
        service.SetupContext(CharacterCreationService.BuildCreationAttributeContext(
            member, _content.IdentityCatalog));
        return service.GetSnapshot();
    }

    private static PartyState BuildParty(IEnumerable<PartyMemberState> members)
    {
        PartyMemberState[] memberArray = members.ToArray();
        var party = new PartyState();
        foreach (PartyMemberState member in memberArray)
        {
            party.SetMemberState(member);
            party.active_member_ids.Add(member.member_id);
        }
        party.leader_member_id = memberArray[0].member_id;
        party.main_character_member_id = memberArray[0].member_id;
        return party;
    }

    private static StringName[] EffectiveTraitIds(BattleUnitState unit) =>
        unit.GetEffectiveTraitsReadViewTyped().Instances
            .Select(instance => instance.TraitId)
            .OrderBy(id => (string)id)
            .ToArray();

    private void AssertGrantedSkillsEqual(
        IReadOnlyList<RacialGrantedSkillDefinition> actual,
        IReadOnlyList<RacialGrantedSkillDefinition> expected,
        string label
    )
    {
        _test.Eq(actual.Count, expected.Count, $"{label}: grant count");
        for (int index = 0; index < Math.Min(actual.Count, expected.Count); index++)
        {
            _test.Eq(actual[index].SkillId, expected[index].SkillId,
                $"{label}: skill ID {index}");
            _test.Eq(actual[index].MinimumSkillLevel, expected[index].MinimumSkillLevel,
                $"{label}: minimum skill level {index}");
            _test.Eq(actual[index].ChargeKind, expected[index].ChargeKind,
                $"{label}: charge kind {index}");
            _test.Eq(actual[index].Charges, expected[index].Charges,
                $"{label}: charges {index}");
        }
    }

    private void AssertAttributeModifiersEquivalent(
        IReadOnlyList<AttributeModifierDefinition> actual,
        IReadOnlyList<AttributeModifierDefinition> expected,
        StringName expectedSourceType,
        StringName expectedSourceId,
        string label
    )
    {
        _test.Eq(actual.Count, expected.Count, $"{label}: modifier count");
        for (int index = 0; index < Math.Min(actual.Count, expected.Count); index++)
        {
            _test.Eq(actual[index].AttributeId, expected[index].AttributeId,
                $"{label}: attribute ID {index}");
            _test.Eq(actual[index].Mode, expected[index].Mode,
                $"{label}: mode {index}");
            _test.Eq(actual[index].Value, expected[index].Value,
                $"{label}: value {index}");
            _test.Eq(actual[index].ValuePerRank, expected[index].ValuePerRank,
                $"{label}: value per rank {index}");
            _test.Eq(actual[index].SourceType, expectedSourceType,
                $"{label}: source type {index}");
            _test.Eq(actual[index].SourceId, expectedSourceId,
                $"{label}: source ID {index}");
        }
    }
}
