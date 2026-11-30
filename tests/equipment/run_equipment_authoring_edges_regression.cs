using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

// Exercises the canonical DTO/import-model boundary from the generated handler catalog.
// The catalog owns the payload list; this regression deliberately does not duplicate it.
public partial class run_equipment_authoring_edges_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly JsonContentEntryContext Context = new(
        "equipment_abilities",
        "authoring_edges",
        "<equipment-authoring-edges>",
        "/bindings/0"
    );

    public override void _Initialize() => Run();

    private void Run()
    {
        try
        {
            TestStrictPayloadRoutingDiagnostics();
            TestOptionalGraphNodesRoundTripBothAbsentAndPresent();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment authoring edge regression"));
    }

    private void TestStrictPayloadRoutingDiagnostics()
    {
        AssertConditionDiagnostic(
            new EquipmentAbilityConditionJsonDto { Kind = "has_status", Payload = null },
            EquipmentAbilityJsonImportRules.InvalidPayload,
            "A missing condition payload is rejected as a non-object."
        );
        AssertConditionDiagnostic(
            new EquipmentAbilityConditionJsonDto
            {
                Kind = "unknown_condition",
                Payload = JsonSerializer.SerializeToElement(new { }),
            },
            EquipmentAbilityJsonImportRules.UnknownKind,
            "An object payload with an unregistered condition kind reports the kind boundary."
        );
        AssertActionDiagnostic(
            new EquipmentAbilityActionJsonDto
            {
                Kind = "deal_damage",
                Payload = JsonSerializer.SerializeToElement(new[] { 1, 2 }),
            },
            EquipmentAbilityJsonImportRules.InvalidPayload,
            "An action payload must be a JSON object."
        );
        AssertActionDiagnostic(
            new EquipmentAbilityActionJsonDto
            {
                Kind = "unknown_action",
                Payload = JsonSerializer.SerializeToElement(new { }),
            },
            EquipmentAbilityJsonImportRules.UnknownKind,
            "An object payload with an unregistered action kind reports the kind boundary."
        );
        AssertActionDiagnostic(
            new EquipmentAbilityActionJsonDto
            {
                Kind = "deal_damage",
                Payload = JsonSerializer.SerializeToElement(new { damage_tags = 17 }),
            },
            EquipmentAbilityJsonImportRules.InvalidPayload,
            "A registered kind with the wrong strict field type reports payload mismatch."
        );

        var validDiagnostics = new List<ContentJsonDiagnostic>();
        EquipmentAbilityActionImportModel valid = EquipmentAbilityImportGraphMapper.FromDto(
            new EquipmentAbilityActionJsonDto
            {
                ActionId = "valid",
                Kind = "damage_roll_mode_override",
                Payload = JsonSerializer.SerializeToElement(
                    new DamageRollModeOverrideActionPayloadJsonDto
                    {
                        TargetSelector = "target",
                        RollMode = "maximum",
                    }
                ),
            },
            Context,
            "/action",
            validDiagnostics
        );
        _test.True(
            valid.payload is DamageRollModeOverrideActionPayloadImportModel,
            "A registered strict payload routes to its canonical import model."
        );
        _test.Eq(validDiagnostics.Count, 0, "A valid registered payload has no import diagnostics.");
    }

    private void TestOptionalGraphNodesRoundTripBothAbsentAndPresent()
    {
        var diagnostics = new List<ContentJsonDiagnostic>();
        EquipmentAbilityReactionImportModel absent = EquipmentAbilityImportGraphMapper.FromDto(
            new EquipmentAbilityReactionJsonDto
            {
                ReactionId = "absent_optional_nodes",
                Trigger = "on_hit",
                Timing = "after_hit",
                TargetTeamFilter = null,
            },
            Context,
            "/reaction",
            diagnostics
        );
        _test.Eq(absent.target_team_filter, "", "Absent optional team filter normalizes to empty text.");
        _test.True(absent.condition_group == null, "Absent condition group remains absent.");
        _test.True(absent.roll_gate == null, "Absent roll gate remains absent.");
        _test.True(absent.outcome_table == null, "Absent outcome table remains absent.");
        _test.Eq(absent.actions.Count, 0, "Absent reaction actions normalize to an empty immutable list.");

        var presentDto = new EquipmentAbilityReactionJsonDto
        {
            ReactionId = "reaction",
            Trigger = "on_hit",
            Timing = "after_hit",
            TargetTeamFilter = "enemy",
            ConditionGroup = new EquipmentAbilityConditionGroupJsonDto
            {
                Mode = "all",
                Conditions = Array.Empty<EquipmentAbilityConditionJsonDto>(),
                Groups = Array.Empty<EquipmentAbilityConditionGroupJsonDto>(),
            },
            RollGate = new EquipmentRollGateJsonDto
            {
                RngStream = "equipment",
                Compare = "gte",
                Threshold = 1,
            },
            OutcomeTable = new EquipmentOutcomeTableJsonDto
            {
                TableId = "table",
                Entries = Array.Empty<EquipmentOutcomeEntryJsonDto>(),
            },
            ProjectedEffectCategories = new[] { "damage" },
            Actions = Array.Empty<EquipmentAbilityActionJsonDto>(),
        };
        EquipmentAbilityReactionImportModel present = EquipmentAbilityImportGraphMapper.FromDto(
            presentDto,
            Context,
            "/reaction",
            diagnostics
        );
        EquipmentAbilityReactionJsonDto roundTrip = EquipmentAbilityImportGraphMapper.ToDto(present);
        _test.True(roundTrip.ConditionGroup != null, "Present condition group survives authoring projection.");
        _test.True(roundTrip.RollGate != null, "Present roll gate survives authoring projection.");
        _test.True(roundTrip.OutcomeTable != null, "Present outcome table survives authoring projection.");
        _test.Eq(roundTrip.ProjectedEffectCategories.Count, 1, "Reaction category lists survive projection.");
        _test.Eq(diagnostics.Count, 0, "Optional graph-node projection produces no diagnostics.");
    }

    private void AssertConditionDiagnostic(
        EquipmentAbilityConditionJsonDto dto,
        string expectedRule,
        string message
    )
    {
        var diagnostics = new List<ContentJsonDiagnostic>();
        EquipmentAbilityImportGraphMapper.FromDto(dto, Context, "/condition", diagnostics);
        _test.True(
            diagnostics.Any(diagnostic => diagnostic.RuleId == expectedRule),
            $"{message} diagnostics={string.Join(" | ", diagnostics.Select(d => d.RuleId))}"
        );
    }

    private void AssertActionDiagnostic(
        EquipmentAbilityActionJsonDto dto,
        string expectedRule,
        string message
    )
    {
        var diagnostics = new List<ContentJsonDiagnostic>();
        EquipmentAbilityImportGraphMapper.FromDto(dto, Context, "/action", diagnostics);
        _test.True(
            diagnostics.Any(diagnostic => diagnostic.RuleId == expectedRule),
            $"{message} diagnostics={string.Join(" | ", diagnostics.Select(d => d.RuleId))}"
        );
    }

}
