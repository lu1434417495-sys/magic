using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

public partial class run_ground_skill_footprint_validation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDirectionAndFootprintStayAligned();
            TestGroundEffectsPreserveDeliveryKind();
            TestCenteredWavesRejectRangeOverrides();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected ground skill validation failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Ground skill footprint validation regression"));
        }
    }

    private void TestDirectionAndFootprintStayAligned()
    {
        AssertDomainRejections("mage_01", "mage_arc_net", "requires a target-vector line",
            ("level override changes line to radius", profile => SetLevelOverride(profile, "3", "area_pattern", "radius")),
            ("explicit animation is absent", profile => profile.Remove("animation_profile_id")),
            ("line loses active damage", profile => RemoveEffect(profile, "damage")));

        AssertDomainRejections("mage_02", "mage_cone_of_cold", "requires its target-vector cone shape",
            ("wide cone replaces the narrow cone", profile => profile["area_pattern"] = "cone"),
            ("explicit animation is absent", profile => profile.Remove("animation_profile_id")),
            ("cone loses active damage", profile => RemoveEffect(profile, "damage")));

        AssertDomainRejections("warrior_01", "warrior_azure_dragon_pierce", "directional beam requires a caster target-vector line",
            ("level override changes line to radius", profile => SetLevelOverride(profile, "1", "area_pattern", "radius")),
            ("explicit animation is absent", profile => profile.Remove("animation_profile_id")),
            ("one level resolves duplicate damage", profile => DuplicateEffect(profile, "damage")),
            ("beam damage becomes a weapon attack", profile => FirstEffect(profile, "damage")["resolve_as_weapon_attack"] = true));
    }

    private void TestGroundEffectsPreserveDeliveryKind()
    {
        AssertDomainRejections("mage_01", "mage_absolute_zero", "FrostCollapse requires a radius",
            ("explicit animation is absent", profile => profile.Remove("animation_profile_id")),
            ("level override changes radius to single", profile => SetLevelOverride(profile, "0", "area_pattern", "single")),
            ("one level resolves duplicate damage", profile => DuplicateEffect(profile, "damage")),
            ("direct area damage becomes a weapon attack", profile => FirstEffect(profile, "damage")["resolve_as_weapon_attack"] = true));

        AssertDomainRejections("mage_01", "mage_comet_drop", "MeteorFall requires a radius",
            ("explicit animation is absent", profile => profile.Remove("animation_profile_id")),
            ("level override changes radius to single", profile => SetLevelOverride(profile, "3", "area_pattern", "single")),
            ("first level loses active damage", profile => RemoveEffect(profile, "damage")),
            ("direct area damage becomes a weapon attack", profile => FirstEffect(profile, "damage")["resolve_as_weapon_attack"] = true));

        AssertDomainRejections("mage_01", "mage_arcane_aegis", "requires an immediate radius of status effects",
            ("explicit animation is absent", profile => profile.Remove("animation_profile_id")),
            ("level override changes radius to single", profile => SetLevelOverride(profile, "3", "area_pattern", "single")),
            ("first level loses active status", profile => RemoveEffect(profile, "status")),
            ("radius adds a damage effect", profile => Effects(profile).Add(
                JsonNode.Parse("""{"effect_type":"damage","power":5,"damage_tag":"fire","payload":{}}"""))));

        AssertDomainRejections("mage_05", "mage_rime_burst", "requires one direct damage and at most one non-damaging field",
            ("explicit animation is absent", profile => profile.Remove("animation_profile_id")),
            ("level override changes radius to single", profile => SetLevelOverride(profile, "1", "area_pattern", "single")),
            ("first level loses active damage", profile => RemoveEffect(profile, "damage")),
            ("one level resolves overlapping terrain fields", profile => DuplicateEffect(profile, "terrain_effect")),
            ("terrain field becomes periodic damage", profile => FirstEffect(profile, "terrain_effect")["tick_effect_type"] = "damage"));
    }

    private void TestCenteredWavesRejectRangeOverrides()
    {
        AssertDomainRejections("mage_01", "mage_banshee_wail", "radial wave requires a source-centered range of zero",
            ("a later skill level can target a remote tile", profile => SetLevelOverride(profile, "1", "range_value", 2)));
        AssertDomainRejections("mage_06", "mage_terra_pulse", "TerraPulse requires a source-centered range of zero",
            ("a later skill level can target a remote tile", profile => SetLevelOverride(profile, "5", "range_value", 2)));
    }

    private void AssertDomainRejections(
        string documentName, string skillId, string diagnostic,
        params (string Description, Action<JsonObject> Change)[] cases
    )
    {
        string fileName = $"{documentName}.json";
        ContentJsonSourceText source = new GodotContentJsonSourceReader()
            .ReadUtf8Documents("res://data/configs/json/skills")
            .Single(document => document.FilePath.EndsWith($"/{fileName}", StringComparison.Ordinal));
        JsonObject root = JsonNode.Parse(source.Utf8Json).AsObject();
        JsonArray entries = root["entries"].AsArray();
        int index = Enumerable.Range(0, entries.Count)
            .Single(entry => entries[entry]["skill_id"].GetValue<string>() == skillId);

        ContentImportBatch<SkillImportModel> valid = Import(source.FilePath, root);
        _test.True(valid.Entries.Any(entry => entry.Import.SkillId.Value == skillId),
            $"The authored {skillId} control must pass import.");

        foreach (var (description, change) in cases)
        {
            JsonObject changedRoot = root.DeepClone().AsObject();
            change(changedRoot["entries"][index]["combat_profile"].AsObject());
            ContentImportBatch<SkillImportModel> rejected = Import(source.FilePath, changedRoot);
            string caseName = $"{skillId} when {description}";
            _test.True(rejected.Diagnostics.Any(error =>
                error.RuleId == SkillImportModelValidator.DomainRuleId
                && error.JsonPointer == $"/entries/{index}"
                && error.Message.Contains(diagnostic, StringComparison.Ordinal)),
                $"{caseName} must report the violated footprint/effect contract. "
                + string.Join(" | ", rejected.Diagnostics.Select(error => $"{error.RuleId}@{error.JsonPointer} {error.Message}")));
            _test.False(rejected.Entries.Any(entry => entry.Import.SkillId.Value == skillId),
                $"{caseName} must stay out of the imported catalog.");
        }
    }

    private static ContentImportBatch<SkillImportModel> Import(string path, JsonObject root) =>
        SkillContentJsonAuthoringDomain.CreateImportDescriptor(
            "res://tests/runtime/validation/ground_skill_footprints",
            new DocumentReader(new ContentJsonSourceText(path, root.ToJsonString()))
        ).Import();

    private static JsonArray Effects(JsonObject profile) => profile["effect_defs"].AsArray();

    private static JsonObject FirstEffect(JsonObject profile, string type) => Effects(profile)
        .First(effect => effect["effect_type"].GetValue<string>() == type).AsObject();

    private static void RemoveEffect(JsonObject profile, string type) =>
        Effects(profile).Remove(FirstEffect(profile, type));

    private static void DuplicateEffect(JsonObject profile, string type) =>
        Effects(profile).Add(FirstEffect(profile, type).DeepClone());

    private static void SetLevelOverride(JsonObject profile, string level, string field, JsonNode value) =>
        profile["level_overrides"][level][field] = value;

    private sealed class DocumentReader(ContentJsonSourceText source) : IContentJsonSourceReader
    {
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => new[] { source };
    }
}
