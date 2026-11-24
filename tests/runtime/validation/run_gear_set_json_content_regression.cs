#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

public partial class run_gear_set_json_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestRandomAcquisitionDefaults();
            ContentImportBatch<GearSetImportModel> production =
                GearSetContentJsonAuthoringDomain.CreateImportDescriptor(
                    GearSetContentJsonAuthoringDomain.ProductionDirectory,
                    new GodotContentJsonSourceReader()
                ).Import();
            _test.False(production.HasErrors, "production gear-set JSON imports without diagnostics");
            _test.Eq(
                production.Entries.Count,
                ContentJsonSourceEntryCounter.CountEntries(GearSetContentJsonAuthoringDomain.ProductionDirectory),
                "production gear-set JSON keeps every authored set"
            );

            GearSetImportModel import = production.Entries
                .Single(entry => entry.Import.GearSetId == "phoenix_rebirth_set")
                .Import;
            GearSetDefinition definition = GearSetDefinitionProjector.Project(import);
            _test.Eq(definition.MemberItemIds.Count, 10, "gear-set projector preserves ten members");
            _test.Eq(definition.Thresholds.Count, 4, "gear-set projector preserves four thresholds");
            _test.Eq(definition.Thresholds[1].AttributeModifiers[0].Value, 20, "gear-set projector preserves threshold modifiers");
            _test.Eq(
                definition.MinimumMainCharacterHighestProfessionRank,
                0,
                "omitted acquisition gate defaults to no rank requirement"
            );

            string canonical = GearSetImportCanonicalJson.WriteDocument(
                new ContentCanonicalJsonWriter(),
                "canonical_probe",
                new[] { import }
            );
            ContentImportBatch<GearSetImportModel> roundTrip =
                GearSetContentJsonAuthoringDomain.CreateImportDescriptor(
                    "res://virtual/gear_sets",
                    new FakeSourceReader(new ContentJsonSourceText("canonical.json", canonical))
                ).Import();
            _test.False(roundTrip.HasErrors, "canonical gear-set JSON reimports cleanly");
            _test.Eq(roundTrip.Entries[0].Import.Thresholds.Count, 4, "canonical round-trip retains thresholds");
            _test.False(
                canonical.Contains("minimum_main_character_highest_profession_rank", StringComparison.Ordinal),
                "canonical JSON omits the default no-gate value"
            );

            GearSetImportModel gatedImport = production.Entries
                .Single(entry => entry.Import.GearSetId == "earth_warden_set")
                .Import;
            GearSetDefinition gatedDefinition = GearSetDefinitionProjector.Project(gatedImport);
            _test.Eq(
                gatedDefinition.MinimumMainCharacterHighestProfessionRank,
                12,
                "explicit rank-12 acquisition gate projects cleanly"
            );
            string gatedCanonical = GearSetImportCanonicalJson.WriteDocument(
                new ContentCanonicalJsonWriter(),
                "canonical_gated_probe",
                new[] { gatedImport }
            );
            _test.True(
                gatedCanonical.Contains("\"minimum_main_character_highest_profession_rank\": 12", StringComparison.Ordinal),
                "canonical JSON emits explicit non-zero acquisition rank gates"
            );

            ContentImportBatch<GearSetImportModel> invalidGate = ImportSingle(
                "{\"gear_set_id\":\"bad_gate_set\",\"display_name\":\"Bad Gate\",\"description\":\"\"," +
                "\"member_item_ids\":[\"item_a\",\"item_b\"],\"usage_anchor_item_id\":\"item_a\"," +
                "\"minimum_main_character_highest_profession_rank\":-1,\"thresholds\":[" +
                "{\"threshold_id\":\"two\",\"required_piece_count\":2,\"display_name\":\"Two\",\"description\":\"\",\"mandatory_member_item_ids\":[],\"attribute_modifiers\":[],\"granted_trait_ids\":[]}" +
                "]}"
            );
            _test.True(
                invalidGate.Diagnostics.Any(value =>
                    value.RuleId == GearSetJsonRules.MinimumMainCharacterHighestProfessionRank),
                "negative acquisition rank is rejected by a stable rule"
            );

            ContentImportBatch<GearSetImportModel> invalid = ImportSingle(
                "{\"gear_set_id\":\"bad_set\",\"display_name\":\"Bad\",\"description\":\"\"," +
                "\"member_item_ids\":[\"item_a\",\"item_b\"],\"usage_anchor_item_id\":\"missing\"," +
                "\"thresholds\":[" +
                "{\"threshold_id\":\"two\",\"required_piece_count\":2,\"display_name\":\"\",\"description\":\"\",\"mandatory_member_item_ids\":[],\"attribute_modifiers\":[],\"granted_trait_ids\":[]}," +
                "{\"threshold_id\":\"one\",\"required_piece_count\":1,\"display_name\":\"\",\"description\":\"\",\"mandatory_member_item_ids\":[],\"attribute_modifiers\":[],\"granted_trait_ids\":[]}" +
                "]}"
            );
            _test.True(invalid.HasErrors, "invalid gear set is rejected");
            _test.True(invalid.Diagnostics.Any(value => value.RuleId == GearSetJsonRules.UsageAnchor), "usage-anchor rule is stable");
            _test.True(invalid.Diagnostics.Any(value => value.RuleId == GearSetJsonRules.ThresholdOrder), "threshold-order rule is stable");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected gear-set JSON content exception: {exception}");
        }

        RequestTestExit(_test.Finish("Gear-set JSON content regression"));
    }

    private void TestRandomAcquisitionDefaults()
    {
        const string entryStart =
            "{\"gear_set_id\":\"random_policy_set\",\"display_name\":\"Random Policy\",\"description\":\"\"," +
            "\"member_item_ids\":[\"item_a\",\"item_b\"],\"usage_anchor_item_id\":\"item_a\",";
        const string entryEnd =
            "\"thresholds\":[{\"threshold_id\":\"two\",\"required_piece_count\":2," +
            "\"display_name\":\"Two\",\"description\":\"\"}]}";

        ContentImportBatch<GearSetImportModel> omitted = ImportSingle(entryStart + entryEnd);
        _test.False(omitted.HasErrors, "omitted random-acquisition policy imports cleanly");
        if (!omitted.HasErrors)
        {
            GearSetDefinition definition = GearSetDefinitionProjector.Project(omitted.Entries.Single().Import);
            _test.True(definition.AllowRandomAcquisition,
                "omitted random-acquisition policy projects true instead of the CLR bool default");
        }

        ContentImportBatch<GearSetImportModel> disabled = ImportSingle(
            entryStart + "\"allow_random_acquisition\":false," + entryEnd);
        _test.False(disabled.HasErrors, "explicit false random-acquisition policy imports cleanly");
        if (!disabled.HasErrors)
        {
            GearSetDefinition definition = GearSetDefinitionProjector.Project(disabled.Entries.Single().Import);
            _test.False(definition.AllowRandomAcquisition,
                "explicit false random-acquisition policy survives typed projection");
        }

        ContentImportBatch<GearSetImportModel> explicitNull = ImportSingle(
            entryStart + "\"allow_random_acquisition\":null," + entryEnd);
        _test.True(explicitNull.Diagnostics.Any(value =>
                value.RuleId == ContentJsonTemplateMerger.NullNotAllowedRule),
            "explicit null random-acquisition policy is rejected by the strict authoring boundary");
        _test.Eq(explicitNull.Entries.Count, 0, "explicit null does not publish an import entry");
    }

    private static ContentImportBatch<GearSetImportModel> ImportSingle(string entryJson)
    {
        string document =
            "{\"schema\":1,\"domain\":\"gear_sets\",\"family\":\"invalid\",\"templates\":{},\"entries\":["
            + entryJson
            + "]}";
        return GearSetContentJsonAuthoringDomain.CreateImportDescriptor(
            "res://virtual/gear_sets",
            new FakeSourceReader(new ContentJsonSourceText("invalid.json", document))
        ).Import();
    }

    private sealed class FakeSourceReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;
        internal FakeSourceReader(params ContentJsonSourceText[] sources) => _sources = sources;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => _sources;
    }
}
