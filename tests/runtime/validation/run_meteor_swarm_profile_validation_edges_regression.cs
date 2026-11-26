using System;
using System.Collections.Generic;
using System.Linq;

public partial class run_meteor_swarm_profile_validation_edges_regression : LifecycleTestSceneTree
{
    private const string Entry = "/entries/0";
    private const string Body = "/profile/payload";
    private static readonly JsonContentEntryContext Context = new(
        "battle_special_profile", "meteor_swarm", "meteor_profile_fixture.json", Entry
    );
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestManifestRequiresResolvableIdentity();
            TestProfilesRejectIncompleteOrAmbiguousExecutionData();
        }
        catch (Exception exception)
        {
            _test.Fail($"Meteor profile validation regression threw: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Meteor swarm profile validation edges regression"));
        }
    }

    private void TestManifestRequiresResolvableIdentity()
    {
        var valid = new BattleSpecialProfileManifestImportModel(
            "meteor_swarm", BattleSpecialProfileJsonDomains.SchemaVersion, new[] { "fixture_spell" },
            "meteor_swarm", "forbidden", "Meteor Swarm", "square_7x7", 3,
            Array.Empty<BattleSpecialProfileDeferredCapabilityImportModel>(), "", ""
        );
        _test.Eq(BattleSpecialProfileImportValidator.ValidateManifest(Context, valid).Count, 0,
            "A complete manifest without optional sunset dates can be published.");

        var missing = valid with
        {
            ProfileId = "",
            SchemaVersion = valid.SchemaVersion + 1,
            OwningSkillIds = Array.Empty<string>(),
            RuntimeResolverId = "",
            RuntimeReadPolicy = "optional",
            DisplayName = "",
            CoverageShapeId = "",
            Radius = 0,
        };
        AssertManifestDiagnostic(missing, BattleSpecialProfileJsonRules.IdRequired, "/profile_id");
        AssertManifestDiagnostic(missing, BattleSpecialProfileJsonRules.ValueRequired, "/owning_skill_ids");
        AssertManifestDiagnostic(missing, BattleSpecialProfileJsonRules.ValueOutOfRange, "/presentation_metadata/radius");
        AssertManifestDiagnostic(missing, BattleSpecialProfileJsonRules.ValueUnsupported, "/runtime_read_policy");

        var conflicts = valid with
        {
            OwningSkillIds = new[] { "", "fixture_spell", "fixture_spell" },
            RuntimeResolverId = "unrelated_resolver",
            DeferredCapabilities = new[] { new BattleSpecialProfileDeferredCapabilityImportModel("", "") },
            SunsetWarningDate = "2026-02-30",
            SunsetHardBlockDate = "2026-03-01",
        };
        AssertManifestDiagnostic(conflicts, BattleSpecialProfileJsonRules.DuplicateId, "/owning_skill_ids");
        AssertManifestDiagnostic(conflicts, BattleSpecialProfileJsonRules.ValueRequired, "/owning_skill_ids");
        AssertManifestDiagnostic(conflicts, BattleSpecialProfileJsonRules.ValueUnsupported, "/runtime_resolver_id");
        AssertManifestDiagnostic(conflicts, BattleSpecialProfileJsonRules.ValueUnsupported, "/sunset_warning_date");
        _test.False(BattleSpecialProfileImportValidator.ValidateManifest(Context, conflicts)
            .Any(diagnostic => diagnostic.JsonPointer == Entry + "/sunset_hard_block_date"), "A real ISO date is accepted.");
        AssertManifestDiagnostic(valid with { ProfileId = "other" }, BattleSpecialProfileJsonRules.IdMismatch, "/profile_id");
    }

    private void TestProfilesRejectIncompleteOrAmbiguousExecutionData()
    {
        var impact = new MeteorSwarmImpactComponentImportModel(
            "impact", "Impact", "fire", 5, 0, 0, 1, "", false, 1, 1, 2,
            new Dictionary<string, double> { ["1"] = 10000, ["2"] = 5000 }
        );
        var modifier = new BattleAttackRollModifierImportModel(
            "terrain", "Smoke", -1, "smoke", "max", "any", "target", 0, 4,
            "enemy", "any_cell", "attack_roll"
        );
        var terrain = new MeteorSwarmTerrainProfileImportModel(
            "smoke", 0, 3, "none", "timed", 0, "", "", "smoke_overlay", 1, 20, 5, modifier
        );
        var body = new MeteorSwarmProfileImportModel(
            "square_7x7", 3, 1, new[] { impact }, "concussed", new[] { terrain }, 10, 20, 30
        );
        var profile = new BattleSpecialProfileImportModel("meteor_swarm", BattleSpecialProfileImportKind.MeteorSwarm, body);
        _test.Eq(BattleSpecialProfileImportValidator.ValidateProfile(Context, profile).Count, 0,
            "A valid profile can combine a flat-damage ring with timed terrain.");
        AssertProfileDiagnostic(profile with { Kind = (BattleSpecialProfileImportKind)(-1) },
            BattleSpecialProfileJsonRules.ValueUnsupported, "/profile/kind");

        var incomplete = profile with { MeteorSwarm = body with
        {
            CoverageShapeId = "invalid",
            ProfileVersion = 2,
            Radius = 2,
            ConcussedStatusId = "",
            ImpactComponents = Array.Empty<MeteorSwarmImpactComponentImportModel>(),
            TerrainProfiles = Array.Empty<MeteorSwarmTerrainProfileImportModel>(),
            FriendlyFireSoftExpectedHpPercent = -1,
            FriendlyFireHardExpectedHpPercent = -2,
            FriendlyFireHardWorstCaseHpPercent = -3,
        } };
        AssertProfileDiagnostic(incomplete, BattleSpecialProfileJsonRules.ValueRequired, Body + "/terrain_profiles");
        AssertProfileDiagnostic(incomplete, BattleSpecialProfileJsonRules.ValueRequired, Body + "/impact_components");
        AssertProfileDiagnostic(incomplete, BattleSpecialProfileJsonRules.ValueOutOfRange, Body + "/friendly_fire_hard_expected_hp_percent");
        AssertProfileDiagnostic(incomplete, BattleSpecialProfileJsonRules.ValueOutOfRange, Body + "/friendly_fire_hard_worst_case_hp_percent");

        var malformed = profile with { MeteorSwarm = body with
        {
            ImpactComponents = new[]
            {
                impact with
                {
                    BasePower = -1, DiceCount = -1, RingMin = -1, RingWeight = -1,
                    SaveProfileId = "unknown",
                },
                impact with { DiceCount = 2, DiceSides = 0, RingMin = 2, RingMax = 1, MasteryWeight = -1 },
                impact with
                {
                    ComponentId = "", RingMax = 5,
                    RingDamageScaleBasisPoints = new Dictionary<string, double>
                    {
                        ["inner"] = 10000, ["0"] = 10000, ["6"] = 10000, ["2"] = -10000,
                    },
                },
            },
            TerrainProfiles = new[]
            {
                terrain with
                {
                    RingMin = -1, LifetimePolicy = "permanent", DurationTu = -1, RenderOverlayId = "",
                    AccuracyModifierSpec = modifier with
                    {
                        StackMode = "invalid", EndpointMode = "invalid", TargetTeamFilter = "invalid",
                        FootprintMode = "invalid", AppliesTo = "invalid",
                    },
                },
                terrain with { RingMin = 2, RingMax = 1, TickIntervalTu = -1, AccuracyModifierSpec = null },
                terrain with { RingMax = 4, LifetimePolicy = "battle", AccuracyModifierSpec = null },
            },
        } };
        AssertProfileDiagnostic(malformed, BattleSpecialProfileJsonRules.ValueUnsupported, Body + "/impact_components/0/save_profile_id");
        AssertProfileDiagnostic(malformed, BattleSpecialProfileJsonRules.DuplicateId, Body + "/impact_components/1/component_id");
        AssertProfileDiagnostic(malformed, BattleSpecialProfileJsonRules.ValueOutOfRange, Body + "/impact_components/1/dice_sides");
        _test.Eq(BattleSpecialProfileImportValidator.ValidateProfile(Context, malformed).Count(diagnostic =>
            diagnostic.RuleId == BattleSpecialProfileJsonRules.ValueOutOfRange
            && diagnostic.JsonPointer == Entry + Body + "/impact_components/2/ring_damage_scale_bp"), 4,
            "Each invalid scale key or negative value reports the component's scale field.");
        AssertProfileDiagnostic(malformed, BattleSpecialProfileJsonRules.ValueUnsupported, Body + "/terrain_profiles/0/lifetime_policy");
        AssertProfileDiagnostic(malformed, BattleSpecialProfileJsonRules.ValueUnsupported, Body + "/terrain_profiles/0/accuracy_modifier_spec/endpoint_mode");
        AssertProfileDiagnostic(malformed, BattleSpecialProfileJsonRules.ValueOutOfRange, Body + "/terrain_profiles/2");
    }

    private void AssertManifestDiagnostic(BattleSpecialProfileManifestImportModel value, string rule, string pointer) =>
        AssertDiagnostic(BattleSpecialProfileImportValidator.ValidateManifest(Context, value), rule, pointer);

    private void AssertProfileDiagnostic(BattleSpecialProfileImportModel value, string rule, string pointer) =>
        AssertDiagnostic(BattleSpecialProfileImportValidator.ValidateProfile(Context, value), rule, pointer);

    private void AssertDiagnostic(IReadOnlyList<ContentJsonDiagnostic> diagnostics, string rule, string pointer)
    {
        _test.True(diagnostics.Any(diagnostic => diagnostic.RuleId == rule && diagnostic.JsonPointer == Entry + pointer),
            $"Expected diagnostic {rule} at {Entry}{pointer}.");
    }
}
