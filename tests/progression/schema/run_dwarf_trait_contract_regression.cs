#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_dwarf_trait_contract_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            AssertOptionalDefaults();
            AssertTypedRoundTrip();
            AssertNegativeValuesAreRejected();
            AssertIdentityModifierBoundary();
            AssertProductionDwarfTraits();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected dwarf trait contract exception: {exception}");
        }

        RequestTestExit(_test.Finish("Dwarf trait contract regression"));
    }

    private void AssertOptionalDefaults()
    {
        TraitImportModel import = ImportSingle(
            """
            {
              "schema": 1,
              "domain": "traits",
              "family": "dwarf_contract_default",
              "templates": {},
              "entries": [
                {
                  "trait_id": "dwarf_contract_default",
                  "display_name": "Dwarf Contract Default",
                  "description": "Optional typed values default to zero.",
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
                }
              ]
            }
            """,
            "default.json"
        );

        _test.Eq(import.ForcedMoveDistanceReduction, 0, "omitted forced movement reduction defaults to zero");
        _test.Eq(import.EquippedBodyArmorAcBonus, 0, "omitted equipped body armor AC bonus defaults to zero");

        TraitDefinition definition = TraitDefinitionProjector.Project(import);
        _test.Eq(definition.ForcedMoveDistanceReduction, 0, "projected forced movement reduction keeps the zero default");
        _test.Eq(definition.EquippedBodyArmorAcBonus, 0, "projected equipped body armor AC bonus keeps the zero default");

        string canonical = TraitImportCanonicalJson.WriteDocument(
            new ContentCanonicalJsonWriter(),
            "dwarf_contract_default",
            new[] { import }
        );
        _test.False(canonical.Contains("forced_move_distance_reduction", StringComparison.Ordinal), "canonical JSON omits the zero forced movement default");
        _test.False(canonical.Contains("equipped_body_armor_ac_bonus", StringComparison.Ordinal), "canonical JSON omits the zero equipped body armor AC default");
    }

    private void AssertTypedRoundTrip()
    {
        TraitImportModel import = MakeImport(
            "dwarf_contract_round_trip",
            new[]
            {
                new TraitAttributeModifierImportModel(
                    "hp_max",
                    "percent",
                    20,
                    0,
                    "trait_identity",
                    "dwarf_contract_round_trip"
                ),
            },
            forcedMoveDistanceReduction: 2,
            equippedBodyArmorAcBonus: 3
        );
        IReadOnlyList<ContentJsonDiagnostic> diagnostics = Validate(import);
        _test.Eq(diagnostics.Count, 0, $"valid typed dwarf fields pass validation: {Format(diagnostics)}");

        TraitDefinition definition = TraitDefinitionProjector.Project(import);
        _test.Eq(definition.ForcedMoveDistanceReduction, 2, "definition preserves forced movement reduction");
        _test.Eq(definition.EquippedBodyArmorAcBonus, 3, "definition preserves equipped body armor AC bonus");

        TraitImportModel projectedBack = TraitDefinitionProjector.ToImport(definition);
        _test.Eq(projectedBack.ForcedMoveDistanceReduction, 2, "definition-to-import preserves forced movement reduction");
        _test.Eq(projectedBack.EquippedBodyArmorAcBonus, 3, "definition-to-import preserves equipped body armor AC bonus");

        string canonical = TraitImportCanonicalJson.WriteDocument(
            new ContentCanonicalJsonWriter(),
            "dwarf_contract_round_trip",
            new[] { projectedBack }
        );
        _test.True(canonical.Contains("\"forced_move_distance_reduction\": 2", StringComparison.Ordinal), "canonical JSON writes nonzero forced movement reduction");
        _test.True(canonical.Contains("\"equipped_body_armor_ac_bonus\": 3", StringComparison.Ordinal), "canonical JSON writes nonzero equipped body armor AC bonus");

        TraitImportModel reimported = ImportSingle(canonical, "round_trip.json");
        _test.Eq(reimported.ForcedMoveDistanceReduction, 2, "canonical reimport preserves forced movement reduction");
        _test.Eq(reimported.EquippedBodyArmorAcBonus, 3, "canonical reimport preserves equipped body armor AC bonus");
        _test.Eq(reimported.AttributeModifiers.Single().AttributeId, "hp_max", "canonical reimport preserves identity hp_max modifier");
        _test.Eq(reimported.AttributeModifiers.Single().Mode, "percent", "canonical reimport preserves identity hp_max modifier mode");
        _test.Eq(reimported.AttributeModifiers.Single().Value, 20, "canonical reimport preserves identity hp_max modifier value");
    }

    private void AssertNegativeValuesAreRejected()
    {
        TraitImportModel import = MakeImport(
            "dwarf_contract_negative",
            Array.Empty<TraitAttributeModifierImportModel>(),
            forcedMoveDistanceReduction: -1,
            equippedBodyArmorAcBonus: -2
        );
        IReadOnlyList<ContentJsonDiagnostic> diagnostics = Validate(import);
        _test.True(
            diagnostics.Any(value => value.RuleId == TraitValidationRules.ForcedMoveDistanceReduction && value.JsonPointer.EndsWith("/forced_move_distance_reduction", StringComparison.Ordinal)),
            "negative forced movement reduction is rejected at its typed pointer"
        );
        _test.True(
            diagnostics.Any(value => value.RuleId == TraitValidationRules.EquippedBodyArmorAcBonus && value.JsonPointer.EndsWith("/equipped_body_armor_ac_bonus", StringComparison.Ordinal)),
            "negative equipped body armor AC bonus is rejected at its typed pointer"
        );
    }

    private void AssertIdentityModifierBoundary()
    {
        TraitImportModel hitPointModifier = MakeImport(
            "identity_hp_modifier",
            new[]
            {
                new TraitAttributeModifierImportModel("hp_max", "percent", 20, 0, "trait_identity", "identity_hp_modifier"),
            }
        );
        _test.False(
            Validate(hitPointModifier).Any(value => value.RuleId == TraitValidationRules.IdentityModifier),
            "identity traits may project non-base hp_max modifiers"
        );

        TraitImportModel baseAttributeModifier = MakeImport(
            "identity_strength_modifier",
            new[]
            {
                new TraitAttributeModifierImportModel("strength", "flat", 1, 0, "trait_identity", "identity_strength_modifier"),
            }
        );
        _test.True(
            Validate(baseAttributeModifier).Any(value => value.RuleId == TraitValidationRules.IdentityModifier),
            "identity traits still reject base-attribute modifiers"
        );

        TraitImportModel unknownAttribute = MakeImport(
            "identity_unknown_modifier",
            new[]
            {
                new TraitAttributeModifierImportModel("not_an_attribute", "flat", 1, 0, "trait_identity", "identity_unknown_modifier"),
            }
        );
        _test.True(
            Validate(unknownAttribute).Any(value => value.RuleId == TraitValidationRules.ModifierAttributeKnown),
            "identity modifier relaxation does not permit unknown attribute IDs"
        );

        TraitImportModel invalidMode = MakeImport(
            "identity_invalid_mode",
            new[]
            {
                new TraitAttributeModifierImportModel("hp_max", "multiply", 20, 0, "trait_identity", "identity_invalid_mode"),
            }
        );
        _test.True(
            Validate(invalidMode).Any(value => value.RuleId == TraitValidationRules.ModifierModeKnown),
            "identity modifier relaxation does not permit unknown modifier modes"
        );
    }

    private void AssertProductionDwarfTraits()
    {
        using var registry = new TraitContentRegistry();
        IReadOnlyList<string> errors = registry.Validate();
        _test.Eq(errors.Count, 0, $"production dwarf traits load through the strict registry: {string.Join(" | ", errors)}");
        IReadOnlyDictionary<StringName, TraitDefinition> definitions = registry.GetTraitDefsTyped();

        TraitDefinition steadfast = definitions[new StringName("dwarf_steadfast")];
        _test.True(steadfast.AllowedSourceKinds.Contains(new StringName("identity")), "dwarf steadfast allows identity sources");
        _test.Eq(steadfast.TriggerType, new StringName("passive"), "dwarf steadfast is passive");
        _test.Eq(steadfast.ForcedMoveDistanceReduction, 1, "dwarf steadfast reduces each supported forced movement request by one cell");
        _test.Eq(steadfast.EquippedBodyArmorAcBonus, 0, "dwarf steadfast does not grant armor AC");

        TraitDefinition toughness = definitions[new StringName("dwarven_toughness")];
        AttributeModifierDefinition hitPointModifier = toughness.AttributeModifiers.Single();
        _test.Eq(hitPointModifier.AttributeId, new StringName("hp_max"), "dwarven toughness modifies hp_max");
        _test.Eq(hitPointModifier.Mode, new StringName("percent"), "dwarven toughness uses the ordinary percent modifier mode");
        _test.Eq(hitPointModifier.Value, 20, "dwarven toughness grants twenty percent maximum HP");
        _test.True(toughness.Description.Contains("20%", StringComparison.Ordinal), "dwarven toughness description states its real modifier");

        TraitDefinition armorTraining = definitions[new StringName("shield_dwarf_armor_training")];
        _test.Eq(armorTraining.EquippedBodyArmorAcBonus, 1, "shield dwarf armor training grants one conditional body-armor AC");
        _test.True(armorTraining.Description.Contains("护甲AC", StringComparison.Ordinal), "shield dwarf armor training description states the conditional AC benefit");

        TraitDefinition resilience = definitions[new StringName("dwarven_resilience")];
        _test.Eq(resilience.DamageResistanceEntries.Count, 0, "dwarven resilience does not duplicate poison resistance projected from race identity");
        _test.Eq(resilience.SaveAdvantageTags.Count, 0, "dwarven resilience does not duplicate poison save advantage projected from race identity");

        TraitDefinition duergarResilience = definitions[new StringName("duergar_resilience")];
        _test.Eq(duergarResilience.DamageResistanceEntries.Count, 0, "duergar resilience does not duplicate psychic resistance projected from subrace identity");
        _test.True(duergarResilience.Description.Contains("魅惑", StringComparison.Ordinal), "duergar resilience description states its mental defense");
    }

    private static TraitImportModel MakeImport(
        string traitId,
        IReadOnlyList<TraitAttributeModifierImportModel> modifiers,
        int forcedMoveDistanceReduction = 0,
        int equippedBodyArmorAcBonus = 0
    ) => new(
        traitId,
        traitId,
        "Dwarf trait contract fixture.",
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
        modifiers,
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<TraitDamageResistanceEntryImportModel>(),
        Array.Empty<TraitSaveBonusEntryImportModel>(),
        Array.Empty<TraitSaveTagBonusEntryImportModel>(),
        Array.Empty<TraitPassiveStatusEffectImportModel>(),
        Array.Empty<TraitRollValueSchemaEntryImportModel>(),
        masteryGainMultiplier: 1,
        forcedMoveDistanceReduction: forcedMoveDistanceReduction,
        equippedBodyArmorAcBonus: equippedBodyArmorAcBonus
    );

    private static IReadOnlyList<ContentJsonDiagnostic> Validate(TraitImportModel import) =>
        new TraitImportModelValidator().ValidateDomainLocal(
            new JsonContentEntryContext("traits", import.TraitId, "dwarf_trait_contract.json#fixture", "/entries/0"),
            import
        );

    private TraitImportModel ImportSingle(string json, string sourceLabel)
    {
        ContentImportBatch<TraitImportModel> batch =
            TraitContentJsonAuthoringDomain.CreateImportDescriptor(
                "memory://dwarf-trait-contract",
                new SingleSourceReader(new ContentJsonSourceText(sourceLabel, json))
            ).Import();
        _test.Eq(batch.Diagnostics.Count, 0, $"{sourceLabel} imports cleanly: {Format(batch.Diagnostics)}");
        _test.Eq(batch.Entries.Count, 1, $"{sourceLabel} contains one valid trait");
        if (batch.Entries.Count != 1)
            throw new InvalidOperationException($"Expected one imported trait from {sourceLabel}; got {batch.Entries.Count}.");
        return batch.Entries[0].Import;
    }

    private static string Format(IEnumerable<ContentJsonDiagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Select(value => $"{value.RuleId}@{value.JsonPointer}: {value.Message}"));

    private sealed class SingleSourceReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;

        internal SingleSourceReader(ContentJsonSourceText source) => _sources = new[] { source };

        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => _sources;
    }
}
