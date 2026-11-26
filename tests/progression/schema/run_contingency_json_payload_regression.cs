using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

public partial class run_contingency_json_payload_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestTriggerAndResolverPayloads();
            TestClosedPayloadDiagnostics();
            TestRequiredCollections();
            TestProjectionRejectsInvalidRuntimeFields();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected contingency import exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Contingency JSON payload regression"));
        }
    }

    private void TestTriggerAndResolverPayloads()
    {
        const string damage = """{"subject":"owner","damage_percent":30,"damage_basis":"max_hp","damage_amount_mode":"single_hit","timing":"before_damage_resolved"}""";
        const string radius = """{"center":"owner","radius":3,"radius_metric":"chebyshev","source_team":"enemy","timing":"after_position_changed"}""";
        const string status = """{"subject":"owner","status_tags":["control","mental"],"application_match":"any","timing":"after_status_applied"}""";
        const string spell = """{"subject":"owner","source_team":"enemy","spell_match":"any","timing":"before_spell_effect_resolved"}""";
        var damageDefinition = Project(Fixture("incoming_damage_percent", damage, "trigger_source"));
        _test.Eq(damageDefinition.Trigger.TriggerKind, ContingencyTriggerKind.IncomingDamagePercent, "Damage threshold projects to the typed trigger");
        _test.Eq(damageDefinition.Trigger.DamagePercent, 30, "Damage threshold is preserved");
        _test.Eq(damageDefinition.Trigger.DamageBasis.ToString(), "max_hp", "Damage threshold keeps its authored basis");
        _test.Eq(damageDefinition.StoredSpells.Single().TargetResolver.ResolverKind,
            ContingencyTargetResolverKind.TriggerSource, "A damage reaction can target the event source");

        var radiusDefinition = Project(Fixture("enemy_enter_radius", radius, "empty_cell_near_owner",
            """{"preference":"safe_cell","max_distance":4}"""));
        _test.Eq(radiusDefinition.Trigger.TriggerKind, ContingencyTriggerKind.EnemyEnterRadius, "Radius trigger projects to its typed kind");
        _test.Eq(radiusDefinition.Trigger.Radius, 3, "Radius uses the authored distance");
        _test.Eq(radiusDefinition.Trigger.SourceTeam.ToString(), "enemy", "Radius trigger preserves its team filter");
        var emptyCell = radiusDefinition.StoredSpells.Single().TargetResolver;
        _test.Eq(emptyCell.ResolverKind, ContingencyTargetResolverKind.EmptyCellNearOwner, "Retreat destination uses a typed cell resolver");
        _test.Eq(emptyCell.MaxDistance, 4, "Empty-cell resolver preserves search distance");
        _test.Eq(emptyCell.Preference.ToString(), "safe_cell", "Empty-cell resolver preserves the selection preference");

        var statusDefinition = Project(Fixture("status_applied", status, "trigger_target"));
        _test.Eq(statusDefinition.Trigger.TriggerKind, ContingencyTriggerKind.StatusApplied, "Status trigger projects to its typed kind");
        _test.True(statusDefinition.Trigger.StatusTags.Select(tag => tag.ToString()).SequenceEqual(new[] { "control", "mental" }),
            "The status filter preserves both tags");
        _test.Eq(statusDefinition.StoredSpells.Single().TargetResolver.ResolverKind,
            ContingencyTargetResolverKind.TriggerTarget, "The status reaction can target the affected unit");

        JsonObject spellEntry = Fixture("affected_by_spell", spell, "attacker_cell");
        Spell(spellEntry)["parameter_bindings"] = JsonNode.Parse("""{"enabled":true,"repeat":false,"limit":3,"ratio":0.25,"mode":"strict","labels":["one","two"]}""");
        Spell(spellEntry)["fallback_policy"] = "abort_remaining_if_invalid";
        var spellDefinition = Project(spellEntry);
        _test.Eq(spellDefinition.Trigger.TriggerKind, ContingencyTriggerKind.AffectedBySpell, "Spell trigger projects to its typed kind");
        _test.Eq(spellDefinition.Trigger.TimingKind, ContingencyTimingKind.BeforeSpellEffectResolved, "Spell reaction runs before spell effects");
        var stored = spellDefinition.StoredSpells.Single();
        _test.Eq(stored.TargetResolver.ResolverKind, ContingencyTargetResolverKind.AttackerCell, "The targeted cell follows the attacker");
        _test.Eq(stored.FallbackPolicyKind, ContingencyFallbackPolicyKind.AbortRemainingIfInvalid, "Fallback policy survives projection");
        _test.Eq(stored.ParameterBindings["limit"], 3L, "Integer bindings retain integer representation");
        _test.Eq(stored.ParameterBindings["ratio"], 0.25, "Fractional bindings retain fractional representation");
        _test.Eq(stored.ParameterBindings["enabled"], true, "True binding survives projection");
        _test.Eq(stored.ParameterBindings["repeat"], false, "False binding survives projection");
        _test.Eq(stored.ParameterBindings["mode"], "strict", "Text binding survives projection");
        _test.True(((IReadOnlyList<object>)stored.ParameterBindings["labels"]).SequenceEqual(new object[] { "one", "two" }),
            "String-array binding preserves order and contents");
    }

    private void TestClosedPayloadDiagnostics()
    {
        foreach (string kind in new[] { "combat_started", "hp_below_percent", "incoming_damage_percent", "enemy_enter_radius", "status_applied", "affected_by_spell" })
            AssertRejected(Fixture(kind, "{}"), ContingencyJsonRules.InvalidPayload, "/trigger/payload");

        AssertRejected(Fixture("unregistered", "{}"), ContingencyJsonRules.UnknownKind, "/trigger/kind");
        AssertRejected(Fixture("owner_turn_started", "[]"), ContingencyJsonRules.InvalidPayload, "/trigger/payload");
        AssertRejected(Fixture(resolver: "unregistered"), ContingencyJsonRules.UnknownKind, "/stored_spells/0/target_resolver/kind");
        AssertRejected(Fixture(resolver: "self", resolverPayload: """{"max_distance":3}"""),
            ContingencyJsonRules.InvalidPayload, "/stored_spells/0/target_resolver/payload");
        AssertRejected(Fixture(resolver: "empty_cell_near_owner"),
            ContingencyJsonRules.InvalidPayload, "/stored_spells/0/target_resolver/payload");
        AssertRejected(Fixture(resolverPayload: "false"),
            ContingencyJsonRules.InvalidPayload, "/stored_spells/0/target_resolver/payload");

        JsonObject entry = Fixture();
        Spell(entry)["parameter_bindings"] = JsonNode.Parse("""{"bad_array":["one",2],"object":{"value":1},"":true}""");
        AssertRejected(entry, ContingencyJsonRules.InvalidPayload, "/stored_spells/0/parameter_bindings/bad_array");
        AssertRejected(entry, ContingencyJsonRules.InvalidPayload, "/stored_spells/0/parameter_bindings/object");
    }

    private void TestRequiredCollections()
    {
        JsonObject entry = Fixture();
        entry["stored_spells"] = new JsonArray();
        entry["charge_material_costs"] = new JsonArray();
        entry["reserved_mp_per_matrix_load"] = 0;
        AssertRejected(entry, ContingencyJsonRules.CollectionRequired, "/stored_spells");
        AssertRejected(entry, ContingencyJsonRules.CollectionRequired, "/charge_material_costs");
        AssertRejected(entry, ContingencyJsonRules.CollectionRequired, "/reserved_mp_per_matrix_load");

        entry = Fixture();
        entry["charge_material_costs"] = JsonNode.Parse("""[{"item_id":"","quantity":1},{"item_id":"gem","quantity":0}]""");
        AssertRejected(entry, ContingencyJsonRules.CollectionRequired, "/charge_material_costs/0");
        AssertRejected(entry, ContingencyJsonRules.CollectionRequired, "/charge_material_costs/1");
    }

    private void TestProjectionRejectsInvalidRuntimeFields()
    {
        AssertProjectionRejected(Fixture(triggerPayload: """{"subject":"owner","timing":"later"}"""), ".trigger.payload.timing");

        JsonObject entry = Fixture();
        entry["matrix_load"] = 0;
        AssertProjectionRejected(entry, ".matrix_load");

        entry = Fixture();
        Spell(entry)["max_cast_level"] = 0;
        AssertProjectionRejected(entry, ".stored_spells[0].max_cast_level");

        entry = Fixture();
        Spell(entry)["fallback_policy"] = "continue_somewhere";
        AssertProjectionRejected(entry, ".stored_spells[0].fallback_policy");
    }

    private void AssertRejected(JsonObject entry, string rule, string pointerSuffix)
    {
        var batch = Import(entry);
        _test.Eq(batch.Entries.Count, 0, "Rejected payload does not produce a published import entry");
        _test.True(batch.Diagnostics.Any(diagnostic => diagnostic.RuleId == rule
            && diagnostic.JsonPointer.StartsWith("/entries/0" + pointerSuffix, StringComparison.Ordinal)),
            $"Expected {rule} at {pointerSuffix}: {string.Join(" | ", batch.Diagnostics)}");
    }

    private void AssertProjectionRejected(JsonObject entry, string fieldPath)
    {
        try
        {
            Project(entry);
            _test.Fail($"Typed projection accepted invalid {fieldPath}");
        }
        catch (InvalidDataException exception)
        {
            _test.True(exception.Message.Contains(fieldPath, StringComparison.Ordinal),
                $"Projection diagnostic identifies {fieldPath}: {exception.Message}");
        }
    }

    private static ContingencySetupTemplateDefinition Project(JsonObject entry)
    {
        var batch = Import(entry);
        if (batch.HasErrors)
            throw new InvalidOperationException($"Fixture failed import: {string.Join(" | ", batch.Diagnostics)}");
        var imported = batch.Entries.Single();
        return ContingencySetupTemplateDefinition.FromImport(imported.Import, imported.Context.SourceLabel);
    }

    private static ContentImportBatch<ContingencyTemplateImportModel> Import(JsonObject entry)
    {
        string document = $$"""
            {"schema":1,"domain":"contingency_templates","family":"probe","templates":{},"entries":[{{entry.ToJsonString()}}]}
            """;
        return ContingencyJsonContentDomain.CreateDescriptor("res://virtual", new SourceReader(document)).Import();
    }

    private static JsonObject Fixture(
        string trigger = "owner_turn_started",
        string triggerPayload = """{"subject":"owner","timing":"owner_turn_started"}""",
        string resolver = "self",
        string resolverPayload = "{}"
    ) => JsonNode.Parse($$"""
        {
          "template_id":"trigger_probe", "display_name":"Trigger Probe", "source_skill_id":"contingency",
          "matrix_load":2, "reserved_mp_per_matrix_load":3, "release_mode":"burst_release",
          "charge_material_costs":[{"item_id":"gem","quantity":1}],
          "trigger":{"kind":"{{trigger}}","payload":{{triggerPayload}}},
          "stored_spells":[{
            "stored_skill_id":"reaction_spell", "max_cast_level":2, "order":1,
            "fallback_policy":"skip_if_invalid", "parameter_bindings":{},
            "target_resolver":{"kind":"{{resolver}}","payload":{{resolverPayload}}}
          }]
        }
        """).AsObject();

    private static JsonNode Spell(JsonObject entry) => entry["stored_spells"][0];

    private sealed class SourceReader(string document) : IContentJsonSourceReader
    {
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            new[] { new ContentJsonSourceText("contingency_probe.json", document) };
    }
}
