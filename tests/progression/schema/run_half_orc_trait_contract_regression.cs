#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_half_orc_trait_contract_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            AssertOptionalDefaultsAndRoundTrip();
            AssertNegativeValuesAreRejected();
            AssertProductionTraits();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected half-orc trait contract exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Half-orc trait contract regression"));
        }
    }

    private void AssertOptionalDefaultsAndRoundTrip()
    {
        TraitImportModel defaults = ImportSingle(
            """
            {
              "schema": 1,
              "domain": "traits",
              "family": "half_orc_contract_default",
              "templates": {},
              "entries": [{
                "trait_id": "half_orc_contract_default",
                "display_name": "Half-orc Contract Default",
                "description": "Optional half-orc values default to zero.",
                "categories": [],
                "allowed_source_kinds": ["identity"],
                "effect_type": "generic",
                "trigger_type": "passive",
                "stack_policy": "unique_by_trait",
                "charge_scope": "none",
                "charge_reset_timing": "none",
                "highest_roll_compare_key": "",
                "vision_range": 0,
                "proficiency_choice_count": 0,
                "attribute_modifiers": [],
                "save_advantage_tags": [],
                "save_disadvantage_tags": [],
                "save_immunity_tags": [],
                "damage_resistance_entries": [],
                "save_bonus_entries": [],
                "passive_status_effects": [],
                "roll_value_schema": []
              }]
            }
            """,
            "default.json"
        );

        foreach ((string label, int value) in Values(defaults))
            _test.Eq(value, 0, $"omitted {label} defaults to zero");

        TraitImportModel authored = MakeImport(
            jumpDistanceBonus: 2,
            jumpArcHeightBonus: 1,
            fallDamageLayerReduction: 2,
            knockbackDistanceBonus: 1,
            nearbyAllyMeleeAttackBonus: 2,
            directionalAcPenaltyReduction: 1
        );
        _test.Eq(Validate(authored).Count, 0, "all six non-negative half-orc fields pass validation");

        TraitDefinition definition = TraitDefinitionProjector.Project(authored);
        TraitImportModel projectedBack = TraitDefinitionProjector.ToImport(definition);
        _test.True(
            Values(projectedBack).Select(value => value.Value)
                .SequenceEqual(new[] { 2, 1, 2, 1, 2, 1 }),
            "definition round-trip preserves all six typed half-orc values"
        );

        string canonical = TraitImportCanonicalJson.WriteDocument(
            new ContentCanonicalJsonWriter(),
            "half_orc_contract_round_trip",
            new[] { projectedBack }
        );
        TraitImportModel reimported = ImportSingle(canonical, "round_trip.json");
        _test.True(
            Values(reimported).Select(value => value.Value)
                .SequenceEqual(new[] { 2, 1, 2, 1, 2, 1 }),
            "canonical JSON reimport preserves all six typed half-orc values"
        );
    }

    private void AssertNegativeValuesAreRejected()
    {
        TraitImportModel import = MakeImport(-1, -1, -1, -1, -1, -1);
        IReadOnlyList<ContentJsonDiagnostic> diagnostics = Validate(import);
        string[] expectedRules =
        {
            TraitValidationRules.JumpDistanceBonus,
            TraitValidationRules.JumpArcHeightBonus,
            TraitValidationRules.FallDamageLayerReduction,
            TraitValidationRules.KnockbackDistanceBonus,
            TraitValidationRules.NearbyAllyMeleeAttackBonus,
            TraitValidationRules.DirectionalAcPenaltyReduction,
        };
        foreach (string rule in expectedRules)
            _test.True(diagnostics.Any(value => value.RuleId == rule),
                $"negative value is rejected by {rule}");
    }

    private void AssertProductionTraits()
    {
        using var registry = new TraitContentRegistry();
        IReadOnlyList<string> errors = registry.Validate();
        _test.Eq(errors.Count, 0,
            $"production half-orc traits load through the strict registry: {string.Join(" | ", errors)}");
        IReadOnlyDictionary<StringName, TraitDefinition> definitions = registry.GetTraitDefsTyped();

        TraitDefinition rabbit = definitions[new StringName("rabbit_powerful_hindlegs")];
        _test.Eq(rabbit.JumpDistanceBonus, 2, "rabbit jump distance bonus is two");
        _test.Eq(rabbit.JumpArcHeightBonus, 1, "rabbit jump arc height bonus is one");

        _test.Eq(definitions[new StringName("cat_light_landing")].FallDamageLayerReduction, 2,
            "cat fall damage layer reduction is two");
        _test.Eq(definitions[new StringName("bull_powerful_shove")].KnockbackDistanceBonus, 1,
            "bull knockback distance bonus is one");
        _test.Eq(definitions[new StringName("wolf_pack_tactics")].NearbyAllyMeleeAttackBonus, 2,
            "wolf nearby ally melee attack bonus is two");
        _test.Eq(definitions[new StringName("fox_agile_guard")].DirectionalAcPenaltyReduction, 1,
            "fox directional AC penalty reduction is one");

        TraitDefinition bear = definitions[new StringName("bear_thick_build")];
        _test.Eq(bear.ForcedMoveDistanceReduction, 1,
            "bear forced movement distance reduction is one");
        AttributeModifierDefinition hp = bear.AttributeModifiers.Single();
        _test.Eq(hp.AttributeId, new StringName("hp_max"), "bear modifies ordinary hp_max");
        _test.Eq(hp.Mode, new StringName("percent"), "bear hp modifier is percent mode");
        _test.Eq(hp.Value, 20, "bear hp modifier is twenty percent");

        foreach (TraitDefinition trait in new[] { rabbit, definitions[new StringName("cat_light_landing")],
                     definitions[new StringName("bull_powerful_shove")], definitions[new StringName("wolf_pack_tactics")],
                     definitions[new StringName("fox_agile_guard")], bear })
        {
            _test.Eq(trait.EffectType, new StringName("generic"), $"{trait.TraitId} is generic");
            _test.Eq(trait.TriggerType, new StringName("passive"), $"{trait.TraitId} is passive");
            _test.Eq(trait.StackPolicy, new StringName("unique_by_trait"), $"{trait.TraitId} is unique");
            _test.True(trait.AllowedSourceKinds.Contains(new StringName("identity")),
                $"{trait.TraitId} allows identity sources");
        }
    }

    private static IEnumerable<(string Label, int Value)> Values(TraitImportModel value)
    {
        yield return ("jump_distance_bonus", value.JumpDistanceBonus);
        yield return ("jump_arc_height_bonus", value.JumpArcHeightBonus);
        yield return ("fall_damage_layer_reduction", value.FallDamageLayerReduction);
        yield return ("knockback_distance_bonus", value.KnockbackDistanceBonus);
        yield return ("nearby_ally_melee_attack_bonus", value.NearbyAllyMeleeAttackBonus);
        yield return ("directional_ac_penalty_reduction", value.DirectionalAcPenaltyReduction);
    }

    private static TraitImportModel MakeImport(
        int jumpDistanceBonus = 0,
        int jumpArcHeightBonus = 0,
        int fallDamageLayerReduction = 0,
        int knockbackDistanceBonus = 0,
        int nearbyAllyMeleeAttackBonus = 0,
        int directionalAcPenaltyReduction = 0
    ) => new(
        "half_orc_contract_fixture",
        "Half-orc Contract Fixture",
        "Half-orc typed trait contract fixture.",
        Array.Empty<string>(),
        new[] { "identity" },
        "generic",
        "passive",
        "unique_by_trait",
        "none",
        "none",
        "",
        0,
        0,
        Array.Empty<TraitAttributeModifierImportModel>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<TraitDamageResistanceEntryImportModel>(),
        Array.Empty<TraitSaveBonusEntryImportModel>(),
        Array.Empty<TraitSaveTagBonusEntryImportModel>(),
        Array.Empty<TraitPassiveStatusEffectImportModel>(),
        Array.Empty<TraitRollValueSchemaEntryImportModel>(),
        jumpDistanceBonus: jumpDistanceBonus,
        jumpArcHeightBonus: jumpArcHeightBonus,
        fallDamageLayerReduction: fallDamageLayerReduction,
        knockbackDistanceBonus: knockbackDistanceBonus,
        nearbyAllyMeleeAttackBonus: nearbyAllyMeleeAttackBonus,
        directionalAcPenaltyReduction: directionalAcPenaltyReduction
    );

    private static IReadOnlyList<ContentJsonDiagnostic> Validate(TraitImportModel import) =>
        new TraitImportModelValidator().ValidateDomainLocal(
            new JsonContentEntryContext("traits", import.TraitId,
                "half_orc_trait_contract.json#fixture", "/entries/0"),
            import
        );

    private TraitImportModel ImportSingle(string json, string sourceLabel)
    {
        ContentImportBatch<TraitImportModel> batch =
            TraitContentJsonAuthoringDomain.CreateImportDescriptor(
                "memory://half-orc-trait-contract",
                new SingleSourceReader(new ContentJsonSourceText(sourceLabel, json))
            ).Import();
        _test.Eq(batch.Diagnostics.Count, 0,
            $"{sourceLabel} imports cleanly: {string.Join(" | ", batch.Diagnostics.Select(value => value.Message))}");
        _test.Eq(batch.Entries.Count, 1, $"{sourceLabel} contains one valid trait");
        if (batch.Entries.Count != 1)
            throw new InvalidOperationException($"Expected one imported trait from {sourceLabel}; got {batch.Entries.Count}.");
        return batch.Entries[0].Import;
    }

    private sealed class SingleSourceReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;

        internal SingleSourceReader(ContentJsonSourceText source) => _sources = new[] { source };

        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => _sources;
    }
}
