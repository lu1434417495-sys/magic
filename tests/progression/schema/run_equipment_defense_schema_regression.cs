#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

public partial class run_equipment_defense_schema_regression : LifecycleTestSceneTree
{
    private const string ProductionJsonPath =
        "res://data/configs/json/equipment_abilities/iron_bulwark_set.json";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            string productionJson = FileAccess.GetFileAsString(ProductionJsonPath);
            EquipmentAbilityContentValidationContext context = BuildValidationContext(snapshot);

            AssertProductionLoaderPublishesAllKinds(snapshot, productionJson, context);
            AssertClosedPayloadShapes(productionJson);
            AssertDomainValidationFailsClosed(productionJson, context);
            AssertPlainImportProjectionIsFrozen();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected equipment defense schema exception: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment defense schema regression"));
    }

    private void AssertProductionLoaderPublishesAllKinds(
        ContentSnapshot snapshot,
        string productionJson,
        EquipmentAbilityContentValidationContext context
    )
    {
        ContentImportBatch<EquipmentAbilityContentPackImportModel> import = Import(
            productionJson,
            schemaOnly: false
        );
        _test.False(
            import.HasErrors,
            $"Iron Bulwark defense JSON imports through the production descriptor: {Format(import.Diagnostics)}"
        );

        JsonObject fixture = Parse(productionJson);
        FindBinding(fixture, "iron_bulwark_body_formation")["defense_profiles"]!.AsArray().Add(
            new JsonObject
            {
                ["profile_id"] = "fixture.ranged_ac",
                ["replacement_group_id"] = "fixture.ranged_ac.group",
                ["kind"] = EquipmentDefenseProfileKindCatalog.RangedWeaponArmorClass,
                ["payload"] = new JsonObject { ["armor_class_bonus"] = 2 },
            }
        );
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = Rebuild(registry, fixture.ToJsonString(), context);
        _test.True(
            result.Success,
            $"Iron Bulwark defense JSON validates and projects through the production registry: {Format(result.Errors)}"
        );

        EquipmentDefenseProfileKind[] expected =
            Enum.GetValues<EquipmentDefenseProfileKind>();
        _test.Eq(
            EquipmentDefenseProfileKindCatalog.SchemaBranches.Count,
            expected.Length,
            "schema discriminator exposes one branch per defense kind"
        );
        HashSet<EquipmentDefenseProfileKind> rebuiltKinds = registry
            .GetBindingDefinitionsTyped()
            .Values
            .SelectMany(binding => binding.GetProfiles<EquipmentDefenseProfileDefinition>())
            .Select(profile => profile.Kind)
            .ToHashSet();
        _test.Eq(rebuiltKinds.Count, expected.Length, "registry publishes every closed defense kind");
        _test.True(
            expected.All(rebuiltKinds.Contains),
            "registry publishes the exact defense vocabulary"
        );
        _test.True(registry.GetBindingDefinitionsTyped().Values.SelectMany(binding => binding.GetProfiles<EquipmentDefenseProfileDefinition>())
            .Any(profile => profile is EquipmentRangedWeaponArmorClassDefenseDefinition ranged
                && ranged.ProfileId == new StringName("fixture.ranged_ac") && ranged.ArmorClassBonus == 2),
            "ranged weapon armor class payload projects into its typed definition");

        EquipmentAbilityBindingDefinition[] productionBindings = snapshot.EquipmentAbilityBindings
            .Values
            .Where(binding => binding.BindingId.ToString().StartsWith("iron_bulwark_", StringComparison.Ordinal))
            .ToArray();
        HashSet<EquipmentDefenseProfileKind> snapshotKinds = snapshot.EquipmentAbilityBindings.Values
            .SelectMany(binding => binding.GetProfiles<EquipmentDefenseProfileDefinition>())
            .Select(profile => profile.Kind)
            .ToHashSet();
        _test.True(
            expected.All(snapshotKinds.Contains),
            "process ContentSnapshot contains all projected defense kinds"
        );
        _test.True(
            productionBindings.Any(binding =>
                binding.GetProfiles<EquipmentDefenseProfileDefinition>().Count > 0
                && binding.AllowedSourceKinds.Contains("equipment_fixed")
            ),
            "item-sourced bindings publish typed defense profiles"
        );
        _test.True(
            productionBindings.Any(binding =>
                binding.GetProfiles<EquipmentDefenseProfileDefinition>().Count > 0
                && binding.AllowedSourceKinds.Contains("gear_set_threshold")
            ),
            "gear-set threshold bindings publish typed defense profiles"
        );
    }

    private void AssertClosedPayloadShapes(string productionJson)
    {
        JsonObject extraField = Parse(productionJson);
        FindProfile(extraField, "bulwark.body.formation_ac")["payload"]!
            .AsObject()["future_field"] = 1;
        AssertSchemaRejects(
            extraField,
            EquipmentAbilityJsonImportRules.InvalidPayload,
            "payload rejects unknown fields"
        );

        JsonObject mixedKind = Parse(productionJson);
        FindProfile(mixedKind, "bulwark.head.critical_downgrade")["kind"] =
            EquipmentDefenseProfileKindCatalog.StationaryDefense;
        AssertSchemaRejects(
            mixedKind,
            EquipmentAbilityJsonImportRules.InvalidPayload,
            "kind cannot be combined with another kind's payload"
        );

        JsonObject missingAuraGroup = Parse(productionJson);
        FindProfile(missingAuraGroup, "bulwark.set10.fortress_form")["payload"]!
            .AsObject().Remove("aura_replacement_group_id");
        AssertSchemaRejects(
            missingAuraGroup,
            EquipmentAbilityJsonImportRules.InvalidPayload,
            "fortress aura replacement group is required"
        );

        JsonObject invalidRangedPayload = Parse(productionJson);
        JsonObject profile = FindProfile(invalidRangedPayload, "bulwark.body.formation_ac");
        profile["kind"] = EquipmentDefenseProfileKindCatalog.RangedWeaponArmorClass;
        profile["payload"] = new JsonObject { ["armor_class_bonus"] = "two" };
        AssertSchemaRejects(invalidRangedPayload, EquipmentAbilityJsonImportRules.InvalidPayload,
            "ranged armor class requires an integer payload");
    }

    private void AssertDomainValidationFailsClosed(
        string productionJson,
        EquipmentAbilityContentValidationContext context
    )
    {
        AssertRegistryRejects(
            productionJson,
            context,
            document =>
            {
                JsonObject profile = FindProfile(document, "bulwark.body.formation_ac");
                profile["kind"] = EquipmentDefenseProfileKindCatalog.RangedWeaponArmorClass;
                profile["payload"] = new JsonObject { ["armor_class_bonus"] = 0 };
            },
            "EQA_DEFENSE_RANGED_WEAPON_AC_INVALID",
            "ranged weapon armor class bonus must be positive"
        );
        AssertRegistryRejects(
            productionJson,
            context,
            document => FindProfile(document, "bulwark.head.critical_downgrade")["payload"]!
                .AsObject()["chance_basis_points"] = 10001,
            "EQA_DEFENSE_BASIS_POINTS_INVALID",
            "basis-point values above 10000 fail closed"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document => FindProfile(document, "bulwark.feet.control_immunity")["payload"]!
                .AsObject()["shove_only"] = true,
            "EQA_DEFENSE_CONTROL_IMMUNITY_INVALID",
            "shove-only immunity cannot also declare prone immunity"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document => FindProfile(document, "bulwark.set10.fortress_form")["payload"]!
                .AsObject()["aura_replacement_group_id"] = "",
            "EQA_DEFENSE_FORTRESS_FORM_INVALID",
            "fortress aura replacement groups cannot be blank"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document => FindProfile(document, "bulwark.ring_1.shield_wall")["payload"]!
                .AsObject()["duration_tu"] = 1_000_001,
            "EQA_DEFENSE_TEMPORARY_ALLY_INVALID",
            "temporary defense duration is bounded before checked runtime arithmetic"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document => FindProfile(document, "bulwark.hands.raise_guard")["payload"]!
                .AsObject()["activation_skill_id"] = "equipment_missing_guard_skill",
            "EQA_REFERENCE_UNKNOWN_SKILL",
            "activation skills are strictly cross-validated"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document =>
            {
                JsonObject term = FindProfile(
                    document,
                    "bulwark.necklace.unyielding_soul"
                )["payload"]!["recovery_dice"]!["terms"]![0]!.AsObject();
                term["count_bonus_fact"] = BuildLiteralFact();
                term["count_bonus_multiplier"] = 1;
                term["max_dice_count"] = 4;
            },
            // The publish contract rejects any count_bonus_fact outside add_damage_dice during
            // JSON import, before the defense binding validator runs.
            "equipment_ability.contract.fact.use_site_unsupported",
            "low-HP recovery rejects dynamic external-fact dice"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document => FindProfile(
                document,
                "bulwark.necklace.unyielding_soul"
            )["payload"]!["recovery_dice"]!["preview_policy"] = "maximum",
            "EQA_DEFENSE_LOW_HP_RECOVERY_INVALID",
            "low-HP recovery rejects an unsupported dice preview policy"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document =>
            {
                JsonObject binding = FindBinding(document, "iron_bulwark_body_formation");
                JsonArray profiles = binding["defense_profiles"]!.AsArray();
                profiles.Add(profiles[0]!.DeepClone());
            },
            "EQA_DEFENSE_PROFILE_ID_DUPLICATE",
            "profile IDs are unique within a binding"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document =>
            {
                JsonObject binding = FindBinding(
                    document,
                    "iron_bulwark_necklace_unyielding_soul"
                );
                JsonArray profiles = binding["defense_profiles"]!.AsArray();
                JsonObject duplicate = profiles[0]!.DeepClone().AsObject();
                duplicate["profile_id"] = "bulwark.necklace.unyielding_soul.second";
                profiles.Add(duplicate);
            },
            "EQA_DEFENSE_USAGE_KEY_DUPLICATE",
            "persistent usage keys are unique within a binding"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document =>
                FindProfile(document, "bulwark.body.formation_ac")["replacement_group_id"] = "",
            "EQA_DEFENSE_REPLACEMENT_GROUP_MISSING",
            "replacement groups are required"
        );

        AssertRegistryRejects(
            productionJson,
            context,
            document =>
                FindProfile(document, "bulwark.body.formation_ac")["replacement_priority"] = 1,
            "EQA_DEFENSE_REPLACEMENT_PRIORITY_UNUSED",
            "profiles whose groups choose the strongest value cannot author an ignored priority"
        );
    }

    private void AssertPlainImportProjectionIsFrozen()
    {
        var mutableProfiles = new List<EquipmentDefenseProfileImportModel>
        {
            new EquipmentAdjacentArmorClassDefenseImportModel
            {
                profile_id = "defense.freeze.adjacent",
                replacement_group_id = "defense.freeze.group",
                replacement_priority = 0,
                team_filter = "ally",
                radius = 1,
                min_unit_count = 1,
                max_unit_count = 2,
                bonus_per_unit = 1,
                maximum_bonus = 2,
            },
        };
        EquipmentAbilityContentPackImportModel pack = new()
        {
            pack_id = "equipment.defense.freeze",
            schema_version = 1,
            bindings = new[]
            {
                new EquipmentAbilityBindingImportModel
                {
                    binding_id = "equipment.defense.freeze.binding",
                    trait_id = "equipment.defense.freeze.trait",
                    override_mode = "add",
                    allowed_source_kinds = new[] { "equipment_fixed" },
                    defense_profiles = mutableProfiles,
                },
            },
        };
        EquipmentAbilityContentValidationContext context = new()
        {
            KnownTraitIds = new HashSet<StringName> { "equipment.defense.freeze.trait" },
            KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
            WindupSkillIds = new HashSet<StringName>(),
            KnownStatusIds = new HashSet<StringName>(),
        };

        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = registry.Rebuild(new[] { pack }, context);
        _test.True(result.Success, $"plain defense import projects: {Format(result.Errors)}");
        EquipmentAbilityBindingDefinition projected =
            registry.GetBindingDefinitionsTyped()["equipment.defense.freeze.binding"];
        mutableProfiles.Clear();
        _test.Eq(projected.GetProfiles<EquipmentDefenseProfileDefinition>().Count, 1, "published definitions do not alias mutable import lists");
        _test.True(
            projected.GetProfiles<EquipmentDefenseProfileDefinition>()[0] is EquipmentAdjacentArmorClassDefenseDefinition adjacent
            && adjacent.MaximumBonus == 2,
            "plain imports freeze into the expected typed definition"
        );
        _test.False(
            typeof(Resource).IsAssignableFrom(projected.GetProfiles<EquipmentDefenseProfileDefinition>()[0].GetType()),
            "defense definitions remain plain C# state"
        );

        bool mutationRejected = false;
        try
        {
            ((IList<EquipmentDefenseProfileDefinition>)projected.GetProfiles<EquipmentDefenseProfileDefinition>()).Clear();
        }
        catch (NotSupportedException)
        {
            mutationRejected = true;
        }
        _test.True(mutationRejected, "published defense profile collections reject mutation");
    }

    private void AssertSchemaRejects(JsonObject document, string ruleId, string label)
    {
        ContentImportBatch<EquipmentAbilityContentPackImportModel> batch = Import(
            document.ToJsonString(),
            schemaOnly: true
        );
        _test.True(
            batch.Diagnostics.Any(diagnostic => diagnostic.RuleId == ruleId),
            $"{label}: {Format(batch.Diagnostics)}"
        );
    }

    private void AssertRegistryRejects(
        string productionJson,
        EquipmentAbilityContentValidationContext context,
        Action<JsonObject> mutate,
        string code,
        string label
    )
    {
        JsonObject document = Parse(productionJson);
        mutate(document);
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = Rebuild(
            registry,
            document.ToJsonString(),
            context
        );
        _test.False(result.Success, label);
        _test.True(
            result.Errors.Any(error => error.StartsWith(code + " ", StringComparison.Ordinal)),
            $"{label} reports {code}: {Format(result.Errors)}"
        );
    }

    private static EquipmentAbilityRegistryBuildResult Rebuild(
        EquipmentAbilityContentRegistry registry,
        string json,
        EquipmentAbilityContentValidationContext context
    ) => registry.RebuildFromJson(
        "memory://equipment-defense",
        new SingleSourceReader(new ContentJsonSourceText("iron_bulwark_set.json", json)),
        context
    );

    private static ContentImportBatch<EquipmentAbilityContentPackImportModel> Import(
        string json,
        bool schemaOnly
    )
    {
        var reader = new SingleSourceReader(
            new ContentJsonSourceText("iron_bulwark_set.json", json)
        );
        return schemaOnly
            ? EquipmentAbilityContentJsonAuthoringDomain
                .CreateSchemaImportDescriptor("memory://equipment-defense", reader)
                .Import()
            : EquipmentAbilityContentJsonAuthoringDomain
                .CreateImportDescriptor("memory://equipment-defense", reader)
                .Import();
    }

    private static EquipmentAbilityContentValidationContext BuildValidationContext(
        ContentSnapshot snapshot
    ) => new()
    {
        KnownTraitIds = new HashSet<StringName>(snapshot.Traits.Keys),
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(snapshot.Skills),
        WindupSkillIds = new HashSet<StringName>(snapshot.Skills.Values
            .Where(skill => skill?.CombatProfile?.Windup != null)
            .Select(skill => skill.SkillId)),
        KnownStatusIds = EquipmentAbilityStatusDeclarationCatalog.CollectExternalStatusDeclarations(
            snapshot.Traits.Values,
            snapshot.Skills.Values
        ),
    };

    private static JsonObject Parse(string json) =>
        JsonNode.Parse(json)?.AsObject()
        ?? throw new InvalidOperationException("Equipment defense JSON did not parse.");

    private static JsonObject FindBinding(JsonObject document, string bindingId)
    {
        JsonArray bindings = document["entries"]![0]!["bindings"]!.AsArray();
        return bindings
            .Select(node => node!.AsObject())
            .Single(binding => binding["binding_id"]!.GetValue<string>() == bindingId);
    }

    private static JsonObject FindProfile(JsonObject document, string profileId)
    {
        foreach (JsonNode? bindingNode in document["entries"]![0]!["bindings"]!.AsArray())
        {
            if (bindingNode?["defense_profiles"] is not JsonArray profiles)
                continue;
            foreach (JsonNode? profileNode in profiles)
            {
                JsonObject profile = profileNode!.AsObject();
                if (profile["profile_id"]!.GetValue<string>() == profileId)
                    return profile;
            }
        }
        throw new InvalidOperationException($"Defense profile {profileId} was not found.");
    }

    private static JsonObject BuildLiteralFact() => new()
    {
        ["query_kind"] = "literal",
        ["fact_id"] = "",
        ["subject"] = "source",
        ["binding_id"] = "",
        ["state_key"] = "",
        ["status_id"] = "",
        ["require_source_unit_match"] = false,
        ["attribute_id"] = "",
        ["aggregation"] = "",
        ["value_kind"] = "int",
        ["bool_literal"] = false,
        ["int_literal"] = 1,
        ["float_literal"] = 0,
        ["string_name_literal"] = "",
    };

    private static string Format(IReadOnlyList<string> errors) =>
        string.Join(" | ", errors);

    private static string Format(IReadOnlyList<ContentJsonDiagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Select(diagnostic =>
            $"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}"));

    private sealed class SingleSourceReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;

        internal SingleSourceReader(params ContentJsonSourceText[] sources) =>
            _sources = sources;

        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            _sources;
    }
}
