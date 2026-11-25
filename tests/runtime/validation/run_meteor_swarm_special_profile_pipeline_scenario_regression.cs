#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

public partial class run_meteor_swarm_special_profile_pipeline_scenario_regression
    : LifecycleTestSceneTree
{
    private const string ProductionSkillDirectory = "res://data/configs/json/skills";
    private const string MeteorSkillId = "mage_meteor_swarm";
    private const string MeteorProfileId = "meteor_swarm";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentJsonSourceText source = ReadMeteorSwarmProductionDocument();
            TestAuthoredSpecialProfilePublishesToSnapshot(source);
            TestWindupCannotBeAddedBesideSpecialProfile(source);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected meteor-swarm content pipeline exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Meteor swarm special-profile pipeline scenario regression"));
        }
    }

    private void TestAuthoredSpecialProfilePublishesToSnapshot(ContentJsonSourceText source)
    {
        ContentImportBatch<SkillImportModel> batch = Import(source);
        _test.False(batch.HasErrors,
            $"production meteor-swarm document must pass strict import: {Format(batch.Diagnostics)}");

        ContentImportEntry<SkillImportModel>? entry = batch.Entries.SingleOrDefault(
            value => value.Import.SkillId.Value == MeteorSkillId
        );
        _test.True(entry != null, "production source must contain mage_meteor_swarm");
        if (entry == null)
            return;

        IReadOnlyList<string> domainErrors = new SkillImportModelValidator().ValidateMessages(entry.Import);
        _test.Eq(domainErrors.Count, 0,
            $"meteor swarm must satisfy the typed combat-profile validator: {string.Join(" | ", domainErrors)}");

        SkillDefinition projected = SkillDefinitionProjector.Project(entry.Import);
        _test.Eq(projected.CombatProfile?.SpecialResolutionProfileId ?? new StringName(""),
            new StringName(MeteorProfileId),
            "projection must retain the authored special-resolution profile id");
        _test.Eq(projected.CombatProfile?.BacklashMode ?? new StringName(""),
            new StringName("ground_anchor_drift"),
            "projection must retain the meteor swarm's ground-anchor backlash contract");

        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        _test.True(snapshot.Skills.TryGetValue(MeteorSkillId, out SkillDefinition? published),
            "process snapshot must publish meteor swarm by its authored id");
        _test.Eq(published?.CombatProfile?.SpecialResolutionProfileId ?? new StringName(""),
            new StringName(MeteorProfileId),
            "published skill must retain the special-resolution profile binding");
        _test.True(snapshot.BattleSpecialProfiles.TryGetMeteorSwarmProfile(
                MeteorProfileId, out MeteorSwarmProfileData _),
            "published content snapshot must expose the bound meteor special profile");
    }

    private void TestWindupCannotBeAddedBesideSpecialProfile(ContentJsonSourceText source)
    {
        ContentJsonSourceText invalidSource = AddIncompatibleWindup(source, out int entryIndex);

        ContentImportBatch<SkillImportModel> batch = Import(invalidSource);
        _test.True(batch.HasErrors,
            "a schema-valid windup added beside special resolution must fail closed during domain import");
        _test.True(batch.Diagnostics.Any(diagnostic =>
                diagnostic.RuleId == SkillImportModelValidator.DomainRuleId
                && diagnostic.JsonPointer == $"/entries/{entryIndex}"
                && diagnostic.Message.Contains("windup_profile cannot use special", StringComparison.Ordinal)),
            "rejection must retain the stable domain rule and meteor-swarm entry pointer");
        _test.False(batch.Entries.Any(entry => entry.Import.SkillId.Value == MeteorSkillId),
            "rejected meteor swarm entry must not reach the finalized import batch");
    }

    private static ContentImportBatch<SkillImportModel> Import(ContentJsonSourceText source) =>
        SkillContentJsonAuthoringDomain.CreateImportDescriptor(
            "res://tests/runtime/validation/meteor_swarm_special_profile_scenario",
            new SingleDocumentReader(source)
        ).Import();

    private static ContentJsonSourceText ReadMeteorSwarmProductionDocument()
    {
        ContentJsonSourceText? source = new GodotContentJsonSourceReader()
            .ReadUtf8Documents(ProductionSkillDirectory)
            .SingleOrDefault(document => document.FilePath.EndsWith("/mage_04.json", StringComparison.Ordinal));
        return source ?? throw new InvalidOperationException("Could not load production mage_04.json.");
    }

    private static ContentJsonSourceText AddIncompatibleWindup(
        ContentJsonSourceText source,
        out int entryIndex
    )
    {
        JsonObject document = JsonNode.Parse(source.Utf8Json)?.AsObject()
            ?? throw new InvalidOperationException("Meteor-swarm source must be a JSON object.");
        JsonArray entries = document["entries"]?.AsArray()
            ?? throw new InvalidOperationException("Meteor-swarm source must contain entries.");
        var selected = entries
            .Select((node, index) => new { Entry = node?.AsObject(), Index = index })
            .Where(value => value.Entry?["skill_id"]?.GetValue<string>() == MeteorSkillId)
            .SingleOrDefault()
            ?? throw new InvalidOperationException("Meteor-swarm source must contain exactly one authored entry.");
        JsonObject combatProfile = selected.Entry?["combat_profile"]?.AsObject()
            ?? throw new InvalidOperationException("Meteor-swarm entry must contain a combat profile.");
        if (combatProfile["special_resolution_profile_id"]?.GetValue<string>() != MeteorProfileId)
            throw new InvalidOperationException("Meteor-swarm entry must retain its authored special profile.");

        combatProfile["windup_profile"] = new JsonObject();
        entryIndex = selected.Index;
        return new ContentJsonSourceText(
            source.FilePath,
            document.ToJsonString(new JsonSerializerOptions { WriteIndented = true })
        );
    }

    private static string Format(IReadOnlyList<ContentJsonDiagnostic> diagnostics) => string.Join(
        " | ",
        diagnostics.Select(value => $"{value.RuleId}@{value.JsonPointer}:{value.Message}")
    );

    private sealed class SingleDocumentReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;

        internal SingleDocumentReader(ContentJsonSourceText source) => _sources = new[] { source };

        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => _sources;
    }
}
