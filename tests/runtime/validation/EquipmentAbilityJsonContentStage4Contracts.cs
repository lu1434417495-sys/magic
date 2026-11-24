#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

/// <summary>
/// Stage 4 of docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md (EA-C09,
/// C10, C11, C13 in the test-case design): the generated registrations keep explicit-null
/// policy per container, omitted nullable wrappers equal explicit null while an empty group
/// stays distinct, three-layer values and a one-to-one correspondence with the committed manifest.
/// </summary>
public partial class run_equipment_ability_json_content_regression
{
    private const string ContractManifestPath =
        "res://tools/equipment_ability_contract_codegen/equipment_ability_contract.json";
    private const string RoundTripTraitId = "trait.roundtrip";
    private const string RoundTripSkillId = "skill.roundtrip";
    private const string RoundTripBindingId = "binding.roundtrip";

    private static readonly string[] ActionContainers =
    {
        "bindings/*/reactions/*/actions/*",
        "bindings/*/reactions/*/outcome_table/entries/*/actions/*",
        "bindings/*/fatal_intercepts/*/success_actions/*",
        "bindings/*/world_effects/*/actions/*",
    };

    // ---- EA-C09 ----

    private void AssertActionWrapperNullabilityByContainer(string productionJson)
    {
        // A shape-valid document with every action container populated; world effects are not
        // authored in production, so one is injected with non-null wrappers.
        // No explicit-null path is declared under world effects, so the copied payload holds none.
        JsonObject baseline = Parse(productionJson);
        (JsonObject reactionAction, _) = FirstAt(baseline, ActionContainers[0], value => !ContainsNull(value["payload"]));
        JsonObject worldAction = reactionAction.DeepClone().AsObject();
        worldAction["action_id"] = "action.world_effect_probe";
        worldAction["condition_group"] = EmptyGroupJson();
        worldAction["roll_gate"] = GateJson();
        JsonObject binding = FirstEntry(baseline)["bindings"]!.AsArray()[0]!.AsObject();
        binding["world_effects"] = new JsonArray(new JsonObject
        {
            ["world_effect_id"] = "world_effect.probe",
            ["trigger"] = "on_hit",
            ["timing"] = "after_hit",
            ["condition_group"] = EmptyGroupJson(),
            ["actions"] = new JsonArray(worldAction),
        });
        string baselineJson = baseline.ToJsonString();
        ContentImportBatch<EquipmentAbilityContentPackImportModel> clean = Import(baselineJson, schemaOnly: true);
        _test.False(clean.HasErrors, $"C09 baseline with all four action containers is shape-valid: {Format(clean.Diagnostics)}");

        foreach (string container in ActionContainers)
        {
            bool worldEffect = container.Contains("world_effects", StringComparison.Ordinal);
            foreach (string field in new[] { "condition_group", "roll_gate" })
            {
                JsonObject document = Parse(baselineJson);
                (JsonObject action, string pointer) = FirstAt(document, container);
                action[field] = null;
                ContentImportBatch<EquipmentAbilityContentPackImportModel> result = Import(document.ToJsonString(), schemaOnly: true);
                if (worldEffect)
                {
                    _test.True(
                        result.Diagnostics.Any(value =>
                            value.RuleId == ContentJsonTemplateMerger.NullNotAllowedRule
                            && value.JsonPointer == $"{pointer}/{field}"),
                        $"C09 {container} {field}=null is rejected at {pointer}/{field}: {Format(result.Diagnostics)}"
                    );
                }
                else
                {
                    _test.False(result.HasErrors, $"C09 {container} {field}=null is shape-valid: {Format(result.Diagnostics)}");
                }
            }
        }

        // Every expanded nullable path admits null; its parent does not unless declared too.
        var declared = new HashSet<string>(EquipmentAbilityNullabilityPaths.Paths, StringComparer.Ordinal);
        _test.True(declared.Count > 0, "C09 the generated nullability table is not empty");
        foreach (string path in EquipmentAbilityNullabilityPaths.Paths)
        {
            AssertNullPolicyAt(path, allowed: true);
            string parent = path[..path.LastIndexOf('/')];
            if (parent.Length > 0 && !declared.Contains(parent))
                AssertNullPolicyAt(parent, allowed: false);
        }
    }

    private void AssertNullPolicyAt(string schemaPointer, bool allowed)
    {
        var entry = new JsonObject { ["pack_id"] = "pack.null_probe" };
        JsonNode cursor = entry;
        string[] tokens = schemaPointer.TrimStart('/').Split('/');
        for (int index = 0; index < tokens.Length; index++)
        {
            bool last = index == tokens.Length - 1;
            bool nextIsArray = !last && tokens[index + 1] == "*";
            JsonNode? child = last ? null : nextIsArray ? new JsonArray() : new JsonObject();
            if (tokens[index] == "*")
                cursor.AsArray().Add(child);
            else
                cursor.AsObject()[tokens[index]] = child;
            if (child != null)
                cursor = child;
        }
        var document = new JsonObject
        {
            ["schema"] = EquipmentAbilityContentJsonAuthoringDomain.SchemaVersion,
            ["domain"] = EquipmentAbilityContentJsonAuthoringDomain.DomainId,
            ["family"] = "null_probe",
            ["templates"] = new JsonObject(),
            ["entries"] = new JsonArray(entry),
        };
        string sourcePointer = "/entries/0" + schemaPointer.Replace("*", "0", StringComparison.Ordinal);
        ContentImportBatch<EquipmentAbilityContentPackImportModel> result = Import(document.ToJsonString(), schemaOnly: true);
        bool rejected = result.Diagnostics.Any(value =>
            value.RuleId == ContentJsonTemplateMerger.NullNotAllowedRule && value.JsonPointer == sourcePointer);
        _test.Eq(
            rejected,
            !allowed,
            $"C09 null at {schemaPointer} is {(allowed ? "allowed" : "rejected")}: {Format(result.Diagnostics)}"
        );
    }

    // ---- EA-C10 ----

    private void AssertOmittedWrapperEqualsNullAndShapeContractsHold(string productionJson)
    {
        JsonObject omittedDocument = Parse(productionJson);
        FirstAt(omittedDocument, ActionContainers[0], HasConditionGroup).Node.Remove("condition_group");
        ContentImportBatch<EquipmentAbilityContentPackImportModel> omitted = Import(omittedDocument.ToJsonString(), schemaOnly: true);
        _test.False(omitted.HasErrors, $"C10 an omitted condition_group is shape-valid: {Format(omitted.Diagnostics)}");

        JsonObject nullDocument = Parse(productionJson);
        FirstAt(nullDocument, ActionContainers[0], HasConditionGroup).Node["condition_group"] = null;
        ContentImportBatch<EquipmentAbilityContentPackImportModel> explicitNull = Import(nullDocument.ToJsonString(), schemaOnly: true);
        _test.False(explicitNull.HasErrors, $"C10 an explicit null condition_group is shape-valid: {Format(explicitNull.Diagnostics)}");
        _test.Eq(
            WriteCanonical(omitted),
            WriteCanonical(explicitNull),
            "C10 an omitted condition_group imports the same as explicit null"
        );

        JsonObject missingIdDocument = Parse(productionJson);
        (JsonObject missingIdAction, string actionPointer) = FirstAt(missingIdDocument, ActionContainers[0]);
        missingIdAction.Remove("action_id");
        ContentImportBatch<EquipmentAbilityContentPackImportModel> missingId = Import(missingIdDocument.ToJsonString(), schemaOnly: true);
        _test.True(
            missingId.Diagnostics.Any(value => value.RuleId == EquipmentAbilityJsonImportRules.InvalidDto && value.JsonPointer == actionPointer),
            $"C10 a missing action_id is a strict-DTO error at the action {actionPointer}: {Format(missingId.Diagnostics)}"
        );

        JsonObject emptyDocument = Parse(productionJson);
        FirstAt(emptyDocument, ActionContainers[0]).Node["condition_group"] = EmptyGroupJson();
        ContentImportBatch<EquipmentAbilityContentPackImportModel> empty = Import(emptyDocument.ToJsonString(), schemaOnly: true);
        _test.False(empty.HasErrors, $"C10 a complete empty condition_group is shape-valid: {Format(empty.Diagnostics)}");

        JsonObject wrongDocument = Parse(productionJson);
        (JsonObject statusAction, string statusPointer) = FirstAt(
            wrongDocument,
            ActionContainers[0],
            value => value["kind"]?.GetValue<string>() == "apply_status"
        );
        statusAction["kind"] = "heal";
        ContentImportBatch<EquipmentAbilityContentPackImportModel> wrong = Import(wrongDocument.ToJsonString(), schemaOnly: true);
        _test.True(
            wrong.Diagnostics.Any(value => value.RuleId == EquipmentAbilityJsonImportRules.InvalidPayload && value.JsonPointer == $"{statusPointer}/payload"),
            $"C10 heal with an apply_status payload is rejected at {statusPointer}/payload: {Format(wrong.Diagnostics)}"
        );
        _test.False(
            wrong.Diagnostics.Any(value => value.RuleId == EquipmentAbilityJsonImportRules.UnknownKind),
            "C10 a known kind with the wrong payload is not reported as an unknown kind"
        );

        // Shape admits the empty group on a fatal success action; the semantic layer (EA-C03) still rejects it.
        JsonObject fatalDocument = Parse(productionJson);
        (JsonObject fatalAction, string fatalPointer) = FirstAt(fatalDocument, ActionContainers[2]);
        fatalAction["condition_group"] = EmptyGroupJson();
        string fatalJson = fatalDocument.ToJsonString();
        ContentImportBatch<EquipmentAbilityContentPackImportModel> fatalShape = Import(fatalJson, schemaOnly: true);
        _test.False(fatalShape.HasErrors, $"C10 an empty fatal success group is shape-valid: {Format(fatalShape.Diagnostics)}");
        ContentImportBatch<EquipmentAbilityContentPackImportModel> fatalDomain = Import(fatalJson, schemaOnly: false);
        _test.True(
            fatalDomain.Diagnostics.Any(value =>
                value.RuleId == EquipmentAbilityPureContractValidator.FatalSuccessConditionGroupUnsupported
                && value.JsonPointer == $"{fatalPointer}/condition_group"),
            $"C10 the semantic layer rejects the empty fatal success group: {Format(fatalDomain.Diagnostics)}"
        );
    }

    // ---- EA-C11 ----

    private void AssertThreeLayerRoundTripPreservesNestedValues()
    {
        EquipmentAbilityContentPackImportModel pack = RoundTripPack();
        string canonical = EquipmentAbilityImportCanonicalJson.WriteSingleEntry(pack);
        ContentImportBatch<EquipmentAbilityContentPackImportModel> imported = Import(canonical, schemaOnly: false);
        _test.False(imported.HasErrors, $"C11 the round-trip pack imports cleanly: {Format(imported.Diagnostics)}");
        if (imported.HasErrors || imported.Entries.Count != 1)
            return;
        EquipmentAbilityContentPackImportModel reimported = imported.Entries[0].Import;
        _test.Eq(
            EquipmentAbilityImportCanonicalJson.WriteSingleEntry(reimported),
            canonical,
            "C11 DTO → ImportModel → DTO keeps canonical bytes"
        );

        JsonObject wire = FirstEntry(Parse(canonical))["bindings"]!.AsArray()[0]!.AsObject();
        JsonArray reactions = wire["reactions"]!.AsArray();
        _test.Eq(Ids(reactions, "reaction_id"), "reaction.z,reaction.a", "C11 reactions keep authored [z, a] order");
        JsonArray actions = reactions[0]!["actions"]!.AsArray();
        _test.Eq(Ids(actions, "action_id"), "action.z,action.a", "C11 actions keep authored [z, a] order");
        _test.Eq(actions[0]!["kind"]!.GetValue<string>(), "heal", "C11 wire kind survives");
        _test.True(actions[0]!["condition_group"] == null && actions[0]!["roll_gate"] == null, "C11 null wrappers stay null on the wire");
        _test.True(actions[1]!["condition_group"] is JsonObject && actions[1]!["roll_gate"] is JsonObject, "C11 object wrappers stay objects on the wire");
        JsonArray entries = reactions[0]!["outcome_table"]!["entries"]!.AsArray();
        _test.Eq(Ids(entries[0]!["actions"]!.AsArray(), "action_id") + "|" + Ids(entries[1]!["actions"]!.AsArray(), "action_id"),
            "action.outcome.z|action.outcome.a", "C11 outcome entries keep order");
        JsonArray terms = reactions[1]!["actions"]![0]!["payload"]!["dice"]!["terms"]!.AsArray();
        _test.True(terms[0]!["count_bonus_fact"] == null, "C11 the first dice term keeps a null count bonus");
        _test.Eq(terms[1]!["count_bonus_fact"]?["fact_id"]?.GetValue<string>() ?? "", "hp_percent_bp", "C11 the second dice term keeps its fact object");
        _test.Eq(Ids(wire["fatal_intercepts"]![0]!["success_actions"]!.AsArray(), "action_id"), "action.success.z,action.success.a",
            "C11 fatal success actions keep order");

        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = registry.Rebuild(new[] { reimported }, RoundTripValidationContext());
        _test.True(result.Success, $"C11 the round-trip pack publishes: {string.Join(" | ", result.Errors)}");
        if (!result.Success)
            return;
        EquipmentAbilityBindingDefinition binding = registry.GetBindingDefinitionsTyped()[RoundTripBindingId];
        _test.Eq(string.Join(",", binding.Reactions.Select(value => value.ReactionId.ToString())), "reaction.z,reaction.a", "C11 Definition reaction order");
        EquipmentAbilityReactionDefinition hit = binding.Reactions[0];
        _test.Eq(string.Join(",", hit.Actions.Select(value => value.ActionId.ToString())), "action.z,action.a", "C11 Definition action order");
        _test.Eq(hit.Actions[0].Kind, EquipmentAbilityActionKind.Heal, "C11 Definition kind is typed");
        _test.True(hit.Actions[0].ConditionGroup == null && hit.Actions[0].RollGate == null, "C11 null wrappers project to null");
        _test.True(
            hit.Actions[1].ConditionGroup is { Conditions.Count: 0, Groups.Count: 0 } group && group.Mode == "all",
            "C11 an empty group projects to an empty group, not null"
        );
        _test.True(
            hit.Actions[1].RollGate is { Threshold: 6 } gate && gate.Compare == "lte" && gate.Roll?.Terms.Count == 1,
            "C11 roll gate values project"
        );
        _test.True(hit.RollGate != null && hit.ConditionGroup == null, "C11 reaction wrappers project");
        if (hit.Actions[0].PayloadDefinition is HealActionPayloadDefinition heal)
        {
            _test.Eq(heal.TargetSelector.ToString(), "source", "C11 heal target projects");
            _test.Eq(string.Join(",", heal.Dice.Terms.Select(term => $"{term.DiceCount}d{term.DiceSides}")), "2d6,1d4", "C11 heal dice terms keep order");
            _test.Eq(heal.Dice.FlatBonus, 3, "C11 heal flat bonus projects");
        }
        else
        {
            _test.Fail("C11 heal projects to HealActionPayloadDefinition");
        }
        _test.Eq(
            string.Join("|", hit.OutcomeTable.Entries.Select(entry => $"{entry.MinRoll}-{entry.MaxRoll}:{string.Join(",", entry.Actions.Select(value => value.ActionId.ToString()))}")),
            "1-2:action.outcome.z|3-4:action.outcome.a",
            "C11 outcome entries project with ranges and order"
        );
        if (binding.Reactions[1].Actions[0].PayloadDefinition is AddDamageDiceActionPayloadDefinition bonus)
        {
            _test.True(bonus.Dice.Terms[0].CountBonusFact == null, "C11 a null count bonus projects to null");
            _test.Eq(bonus.Dice.Terms[1].CountBonusFact?.FactId ?? EquipmentAbilityFactKind.None, EquipmentAbilityFactKind.HpPercentBp, "C11 the count bonus fact projects typed");
            _test.Eq(bonus.DamageType.ToString(), "physical_slash", "C11 add_damage_dice damage type projects");
        }
        else
        {
            _test.Fail("C11 add_damage_dice projects to AddDamageDiceActionPayloadDefinition");
        }
        _test.Eq(
            string.Join(",", binding.FatalIntercepts[0].SuccessActions.Select(value => $"{value.ActionId}:{value.Kind}")),
            "action.success.z:TriggerSkill,action.success.a:TriggerSkill",
            "C11 fatal success actions project in order"
        );

        // World effects only round-trip through the shape layer; the contract never publishes them.
        EquipmentAbilityContentPackImportModel worldPack = RoundTripPack(withWorldEffect: true);
        string worldCanonical = EquipmentAbilityImportCanonicalJson.WriteSingleEntry(worldPack);
        ContentImportBatch<EquipmentAbilityContentPackImportModel> worldShape = Import(worldCanonical, schemaOnly: true);
        _test.False(worldShape.HasErrors, $"C11 a world effect survives the shape layer: {Format(worldShape.Diagnostics)}");
        if (!worldShape.HasErrors && worldShape.Entries.Count == 1)
        {
            _test.Eq(
                EquipmentAbilityImportCanonicalJson.WriteSingleEntry(worldShape.Entries[0].Import),
                worldCanonical,
                "C11 world effect shape-only round-trip keeps canonical bytes"
            );
        }
    }

    private static string Ids(JsonArray values, string property) =>
        string.Join(",", values.Select(value => value?[property]?.GetValue<string>() ?? ""));

    private static EquipmentAbilityContentPackImportModel RoundTripPack(bool withWorldEffect = false)
    {
        // World-effect actions declare no nullable path, so their dice terms carry a literal count bonus.
        EquipmentAbilityActionImportModel Heal(
            string actionId,
            EquipmentAbilityConditionGroupImportModel? group,
            EquipmentRollGateImportModel? gate,
            bool literalTerms = false
        ) => new()
        {
            action_id = actionId,
            kind = "heal",
            payload = new HealActionPayloadImportModel
            {
                target_selector = "source",
                dice = new DiceExpressionImportModel
                {
                    terms = new[]
                    {
                        Term(2, 6, literalTerms ? LiteralCountBonus() : null),
                        Term(1, 4, literalTerms ? LiteralCountBonus() : null),
                    },
                    flat_bonus = 3,
                },
            },
            condition_group = group!,
            roll_gate = gate!,
        };
        EquipmentAbilityActionImportModel TriggerSkill(string actionId) => new()
        {
            action_id = actionId,
            kind = "trigger_skill",
            payload = new TriggerSkillActionPayloadImportModel { skill_id = RoundTripSkillId, skill_level = 1, target_selector = "target" },
        };
        var hit = new EquipmentAbilityReactionImportModel
        {
            reaction_id = "reaction.z",
            trigger = "on_hit",
            timing = "after_hit",
            roll_gate = RoundTripGate(),
            outcome_table = new EquipmentOutcomeTableImportModel
            {
                table_id = "table.roundtrip",
                roll = new DiceExpressionImportModel { terms = new[] { Term(1, 4, null) } },
                entries = new[]
                {
                    new EquipmentOutcomeEntryImportModel { min_roll = 1, max_roll = 2, actions = new[] { Heal("action.outcome.z", null, null) } },
                    new EquipmentOutcomeEntryImportModel { min_roll = 3, max_roll = 4, actions = new[] { Heal("action.outcome.a", null, RoundTripGate()) } },
                },
            },
            actions = new[]
            {
                Heal("action.z", null, null),
                Heal("action.a", new EquipmentAbilityConditionGroupImportModel { mode = "all" }, RoundTripGate()),
            },
        };
        var damageRoll = new EquipmentAbilityReactionImportModel
        {
            reaction_id = "reaction.a",
            trigger = "on_damage_roll",
            timing = "before_damage",
            actions = new[]
            {
                new EquipmentAbilityActionImportModel
                {
                    action_id = "action.bonus",
                    kind = "add_damage_dice",
                    payload = new AddDamageDiceActionPayloadImportModel
                    {
                        target_selector = "attack_target",
                        damage_type = "physical_slash",
                        dice = new DiceExpressionImportModel
                        {
                            terms = new[]
                            {
                                Term(1, 6, null),
                                Term(1, 4, new EquipmentAbilityFactQueryImportModel
                                {
                                    query_kind = "fact",
                                    fact_id = "hp_percent_bp",
                                    subject = "source",
                                    value_kind = "int",
                                }),
                            },
                        },
                    },
                },
            },
        };
        return new EquipmentAbilityContentPackImportModel
        {
            pack_id = "pack.roundtrip",
            schema_version = 1,
            load_order = 10,
            bindings = new[]
            {
                new EquipmentAbilityBindingImportModel
                {
                    binding_id = RoundTripBindingId,
                    trait_id = RoundTripTraitId,
                    override_mode = "add",
                    allowed_source_kinds = new[] { "equipment_fixed" },
                    required_trait_categories = new[] { "weapon_feat" },
                    required_item_tags = new[] { "blade" },
                    supported_equipment_type_ids = new[] { "weapon" },
                    reactions = new[] { hit, damageRoll },
                    fatal_intercepts = new[]
                    {
                        new EquipmentFatalInterceptImportModel
                        {
                            intercept_id = "fatal.roundtrip",
                            resolution_order = 0,
                            protection_priority = 1,
                            usage_period_kind = "per_battle",
                            max_attempts_per_period = 1,
                            recovery_kind = "max_hp_percent",
                            recovery_percent_basis_points = 2500,
                            success_actions = new[] { TriggerSkill("action.success.z"), TriggerSkill("action.success.a") },
                        },
                    },
                    world_effects = withWorldEffect
                        ? new[]
                        {
                            new EquipmentWorldEffectImportModel
                            {
                                world_effect_id = "world_effect.roundtrip",
                                trigger = "on_hit",
                                timing = "after_hit",
                                condition_group = new EquipmentAbilityConditionGroupImportModel { mode = "all" },
                                actions = new[]
                                {
                                    Heal("action.world", new EquipmentAbilityConditionGroupImportModel { mode = "all" }, RoundTripGate(withTermFact: true), literalTerms: true),
                                },
                            },
                        }
                        : Array.Empty<EquipmentWorldEffectImportModel>(),
                },
            },
        };
    }

    private static DiceExpressionTermImportModel Term(int count, int sides, EquipmentAbilityFactQueryImportModel? countBonus) => new()
    {
        dice_count = count,
        dice_sides = sides,
        count_bonus_fact = countBonus!,
        count_bonus_multiplier = countBonus == null ? 0.0f : 1.0f,
    };

    // World-effect actions have no nullable count-bonus path, so their gate term carries a literal.
    private static EquipmentRollGateImportModel RoundTripGate(bool withTermFact = false) => new()
    {
        rng_stream = "equipment_ability.guard_breaker",
        roll = new DiceExpressionImportModel
        {
            terms = new[]
            {
                Term(1, 20, withTermFact ? LiteralCountBonus() : null),
            },
        },
        compare = "lte",
        threshold = 6,
    };

    private static EquipmentAbilityFactQueryImportModel LiteralCountBonus() => new()
    {
        query_kind = "literal",
        value_kind = "int",
    };

    private static EquipmentAbilityContentValidationContext RoundTripValidationContext() => new()
    {
        KnownTraitIds = new HashSet<StringName> { RoundTripTraitId },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>
        {
            [RoundTripSkillId] = TestSkillDefinitionProjection.BuildSkill(RoundTripSkillId),
        },
        WindupSkillIds = new HashSet<StringName>(),
        KnownStatusIds = new HashSet<StringName>(),
    };

    // ---- EA-C13 ----

    private void AssertGeneratedRegistrationsAreBijective(
        ContentImportBatch<EquipmentAbilityContentPackImportModel> production
    )
    {
        JsonObject manifest = JsonNode.Parse(FileAccess.GetFileAsString(ContractManifestPath))?.AsObject()
            ?? throw new InvalidOperationException("Contract manifest did not parse.");
        JsonObject[] conditions = Ordered(manifest["conditions"]!.AsArray());
        JsonObject[] actions = Ordered(manifest["actions"]!.AsArray());
        JsonObject[] facts = Ordered(manifest["facts"]!.AsArray());
        JsonObject[] lanes = Ordered(manifest["lanes"]!.AsArray());

        // Kind tables, payload catalog, schema branches and handler specs name the manifest's kinds, in order.
        AssertSequence("C13 action wire ids", actions.Select(value => Text(value, "wire_id")), EquipmentAbilityKindWire.ActionWireIds);
        AssertSequence("C13 condition wire ids", conditions.Select(value => Text(value, "wire_id")), EquipmentAbilityKindWire.ConditionWireIds);
        AssertSequence("C13 catalog actions", actions.Select(value => Text(value, "wire_id")), EquipmentAbilityPayloadKindCatalog.Actions.Keys);
        AssertSequence("C13 catalog conditions", conditions.Select(value => Text(value, "wire_id")), EquipmentAbilityPayloadKindCatalog.Conditions.Keys);
        AssertSequence(
            "C13 action schema branches",
            actions.Select(value => $"{Text(value, "wire_id")}:{Text(value, "dto")}"),
            EquipmentAbilityPayloadKindCatalog.ActionSchemaBranches.Select(branch => $"{branch.Kind}:{branch.PayloadDtoType.Name}")
        );
        AssertSequence(
            "C13 condition schema branches",
            conditions.Select(value => $"{Text(value, "wire_id")}:{Text(value, "dto")}"),
            EquipmentAbilityPayloadKindCatalog.ConditionSchemaBranches.Select(branch => $"{branch.Kind}:{branch.PayloadDtoType.Name}")
        );

        using var registry = new EquipmentAbilityContentRegistry();
        AssertHandlerSpecs("condition", conditions, registry.GetConditionHandlerSpecsTyped(), action: false);
        AssertHandlerSpecs("action", actions, registry.GetActionHandlerSpecsTyped(), action: true);
        foreach (JsonObject action in actions)
        {
            string wireId = Text(action, "wire_id");
            _test.True(
                EquipmentAbilityKindWire.TryParseAction(wireId, out EquipmentAbilityActionKind kind)
                    && kind.ToString() == Text(action, "enum")
                    && EquipmentAbilityKindWire.ToWireId(kind) == wireId,
                $"C13 action {wireId} pairs with enum {Text(action, "enum")}"
            );
        }
        foreach (JsonObject condition in conditions)
        {
            string wireId = Text(condition, "wire_id");
            _test.True(
                EquipmentAbilityKindWire.TryParseCondition(wireId, out EquipmentAbilityConditionKind kind)
                    && kind.ToString() == Text(condition, "enum"),
                $"C13 condition {wireId} pairs with enum {Text(condition, "enum")}"
            );
        }
        AssertSequence(
            "C13 fact enum",
            new[] { "None" }.Concat(facts.Select(value => Text(value, "enum"))),
            Enum.GetNames<EquipmentAbilityFactKind>()
        );
        AssertSequence("C13 authorable facts", facts.Where(value => Flag(value, "wire_authorable")).Select(value => Text(value, "wire_id")), EquipmentAbilityKindWire.AuthorableFactWireIds);
        AssertSequence("C13 runtime-only facts", facts.Where(value => !Flag(value, "wire_authorable")).Select(value => Text(value, "wire_id")), EquipmentAbilitySupportContract.RuntimeOnlyFacts);
        AssertSequence("C13 aggregated facts", facts.Where(value => Flag(value, "aggregated")).Select(value => Text(value, "wire_id")), EquipmentAbilitySupportContract.AggregatedFacts);
        AssertSequence(
            "C13 fact contracts",
            facts.Where(value => Flag(value, "wire_authorable")).Select(value =>
                $"{Text(value, "wire_id")}:{Text(value, "value_type").Replace("_", "")}:{Text(value, "subject_policy")}:{Flag(value, "event_fact")}:{Flag(value, "granted_availability")}"),
            EquipmentAbilitySupportContract.Facts.Values.Select(value =>
                $"{value.FactId}:{value.ValueType.ToString().ToLowerInvariant()}:{value.SubjectPolicy.ToString().ToLowerInvariant()}:{value.IsEventFact}:{value.AvailableInGrantedAvailability}")
        );
        AssertSequence("C13 fatal success kinds", actions.Where(value => Flag(value, "fatal_success")).Select(value => Text(value, "wire_id")), EquipmentAbilitySupportContract.FatalSuccessActionKinds);
        AssertSequence(
            "C13 lanes",
            lanes.Select(value => string.Join(";",
                Text(value, "lane_id"), Text(value, "trigger"), Text(value, "timing"),
                string.Join(",", value["action_kinds"]!.AsArray().Select(kind => kind!.GetValue<string>())),
                Flag(value, "reaction_roll_gate"), Flag(value, "action_roll_gate"), Flag(value, "outcome_actions"),
                Flag(value, "once_scope"), Flag(value, "cooldown"),
                string.Join(",", value["captured_event_facts"]!.AsArray().Select(fact => fact!.GetValue<string>())),
                Flag(value, "requires_linked_bonus_damage_state"))),
            EquipmentAbilitySupportContract.Lanes.Select(lane => string.Join(";",
                lane.LaneId, lane.Trigger, lane.Timing, string.Join(",", lane.ActionKinds),
                lane.ReactionRollGate, lane.ActionRollGate, lane.OutcomeActions, lane.OnceScope, lane.Cooldown,
                string.Join(",", lane.CapturedEventFacts), lane.RequiresLinkedBonusDamageState))
        );

        // Every [JsonSerializable] root the manifest names has metadata in the generated context.
        IEnumerable<string> serializable = manifest["json_serializable_support_types"]!.AsArray().Select(value => value!.GetValue<string>())
            .Concat(conditions.Concat(actions).Select(value => Text(value, "dto")));
        foreach (string typeName in serializable)
        {
            Type? type = typeName == "System.Text.Json.JsonElement"
                ? typeof(JsonElement)
                : typeof(EquipmentAbilityJsonSerializerContext).Assembly.GetType(typeName);
            _test.True(
                type != null && EquipmentAbilityJsonSerializerContext.Default.GetTypeInfo(type) != null,
                $"C13 the serializer context registers {typeName}"
            );
        }

        AssertGeneratedFieldCopiesCoverEveryMember(conditions.Concat(actions));
        AssertVocabularyMatchesManifest(manifest["vocabulary"]!.AsObject());

        // Each kind's first production use is the behaviour fixture: parser, both mapper
        // directions and projection must agree with the manifest's type pairing.
        AssertProductionFixturePerKind(production, actions, conditions);
    }

    /// <summary>
    /// The generated field copies only move the members the manifest lists, so a member added
    /// to a DTO, ImportModel or Definition without a manifest field would be silently dropped.
    /// Each kind with fields must name exactly the JSON properties of its DTO, the members of
    /// its ImportModel and the init properties its Definition declares.
    /// </summary>
    private void AssertGeneratedFieldCopiesCoverEveryMember(IEnumerable<JsonObject> kinds)
    {
        const System.Reflection.BindingFlags Declared =
            System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.DeclaredOnly;
        System.Reflection.Assembly assembly = typeof(EquipmentAbilityJsonSerializerContext).Assembly;
        int copiedKinds = 0;
        foreach (JsonObject kind in kinds)
        {
            if (kind["fields"] is not JsonArray fields)
                continue;
            copiedKinds += 1;
            string wireId = Text(kind, "wire_id");
            string[] names = fields.Select(field => Text(field!.AsObject(), "name")).ToArray();
            Type? dto = assembly.GetType(Text(kind, "dto"));
            Type? import = assembly.GetType(Text(kind, "import_model"));
            Type? definition = assembly.GetType(Text(kind, "definition"));
            _test.True(dto != null && import != null && definition != null, $"C13 field copy types of {wireId} resolve");
            if (dto == null || import == null || definition == null)
                continue;
            AssertSequence(
                $"C13 {wireId} DTO JSON properties",
                names.OrderBy(name => name, StringComparer.Ordinal),
                dto.GetProperties(Declared)
                    .Select(property => property.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonPropertyNameAttribute), false)
                        .Cast<System.Text.Json.Serialization.JsonPropertyNameAttribute>()
                        .FirstOrDefault()?.Name)
                    .Where(name => name != null)
                    .Select(name => name!)
                    .OrderBy(name => name, StringComparer.Ordinal)
            );
            AssertSequence(
                $"C13 {wireId} ImportModel members",
                names.OrderBy(name => name, StringComparer.Ordinal),
                import.GetProperties(Declared).Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal)
            );
            AssertSequence(
                $"C13 {wireId} Definition init properties",
                names.Select(Pascal).OrderBy(name => name, StringComparer.Ordinal),
                definition.GetProperties(Declared)
                    .Where(property => property.SetMethod != null)
                    .Select(property => property.Name)
                    .OrderBy(name => name, StringComparer.Ordinal)
            );
        }
        _test.True(copiedKinds > 0, "C13 the manifest declares generated field copies");
    }

    private void AssertVocabularyMatchesManifest(JsonObject vocabulary)
    {
        JsonObject[] triggers = vocabulary["triggers"]!.AsArray().Select(value => value!.AsObject()).ToArray();
        JsonObject[] timings = vocabulary["timings"]!.AsArray().Select(value => value!.AsObject()).ToArray();
        AssertSequence("C13 vocabulary triggers", triggers.Select(value => Text(value, "wire_id")), EquipmentAbilityClosedVocabulary.TriggerValues);
        AssertSequence("C13 vocabulary timings", timings.Select(value => Text(value, "wire_id")), EquipmentAbilityClosedVocabulary.TimingValues);
        foreach ((string key, IReadOnlyList<string> generated) in new (string, IReadOnlyList<string>)[]
        {
            ("condition_group_modes", EquipmentAbilityClosedVocabulary.ConditionGroupModeValues),
            ("fact_query_kinds", EquipmentAbilityClosedVocabulary.FactQueryKindValues),
            ("fact_subjects", EquipmentAbilityClosedVocabulary.FactSubjectValues),
            ("fact_aggregations", EquipmentAbilityClosedVocabulary.FactAggregationValues),
            ("fact_value_kinds", EquipmentAbilityClosedVocabulary.FactValueKindValues),
        })
        {
            AssertSequence($"C13 vocabulary {key}", vocabulary[key]!.AsArray().Select(value => value!.GetValue<string>()), generated);
        }

        // The hand-written projection parsers and the trigger/timing enums pair with the
        // manifest's wire ids one to one.
        foreach (JsonObject trigger in triggers)
        {
            _test.True(
                EquipmentAbilityDefinitionProjection.TryParseTrigger(Text(trigger, "wire_id"), out EquipmentAbilityTriggerKind kind)
                    && kind.ToString() == Text(trigger, "enum"),
                $"C13 trigger {Text(trigger, "wire_id")} parses to {Text(trigger, "enum")}"
            );
        }
        foreach (JsonObject timing in timings)
        {
            _test.True(
                EquipmentAbilityDefinitionProjection.TryParseTiming(Text(timing, "wire_id"), out EquipmentAbilityTimingKind kind)
                    && kind.ToString() == Text(timing, "enum"),
                $"C13 timing {Text(timing, "wire_id")} parses to {Text(timing, "enum")}"
            );
        }
        AssertSequence(
            "C13 trigger enum",
            triggers.Select(value => Text(value, "enum")).OrderBy(name => name, StringComparer.Ordinal),
            Enum.GetNames<EquipmentAbilityTriggerKind>().OrderBy(name => name, StringComparer.Ordinal)
        );
        AssertSequence(
            "C13 timing enum",
            timings.Select(value => Text(value, "enum")).OrderBy(name => name, StringComparer.Ordinal),
            Enum.GetNames<EquipmentAbilityTimingKind>().OrderBy(name => name, StringComparer.Ordinal)
        );
    }

    private static string Pascal(string snake) =>
        string.Concat(snake.Split('_').Select(part => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..]));

    private void AssertHandlerSpecs(
        string label,
        JsonObject[] declared,
        IReadOnlyDictionary<StringName, EquipmentAbilityHandlerSpec> specs,
        bool action
    )
    {
        AssertSequence($"C13 {label} handler specs", declared.Select(value => Text(value, "wire_id")), specs.Keys.Select(key => key.ToString()));
        foreach (JsonObject value in declared)
        {
            string wireId = Text(value, "wire_id");
            if (!specs.TryGetValue(wireId, out EquipmentAbilityHandlerSpec? spec))
                continue;
            _test.Eq(spec.PayloadJsonDtoType.Name, Text(value, "dto"), $"C13 {wireId} DTO type");
            _test.Eq(spec.PayloadImportModelType.Name, Text(value, "import_model"), $"C13 {wireId} ImportModel type");
            _test.Eq(spec.PayloadDefinitionType.Name, Text(value, "definition"), $"C13 {wireId} Definition type");
            if (!action)
                continue;
            bool preview = spec.ConsumerSupport.Any(support => support.Consumer == EquipmentAbilityConsumerKind.Preview);
            _test.Eq(preview, Text(value, "consumer_support") == "with_preview", $"C13 {wireId} preview support");
            string stateAccess = spec.StateAccess.Writes.Count == 0
                ? "none"
                : spec.StateAccess.Writes[0].OwnerKind == EquipmentAbilityStateOwnerKind.TargetMark
                    ? "writes_declared_target_mark"
                    : "writes_declared_binding_state";
            _test.Eq(stateAccess, Text(value, "state_access"), $"C13 {wireId} state access");
        }
    }

    private void AssertProductionFixturePerKind(
        ContentImportBatch<EquipmentAbilityContentPackImportModel> production,
        JsonObject[] actions,
        JsonObject[] conditions
    )
    {
        var actionFixtures = new Dictionary<string, (EquipmentAbilityActionImportModel Action, string BindingId)>(StringComparer.Ordinal);
        var conditionFixtures = new Dictionary<string, (EquipmentAbilityConditionImportModel Condition, string BindingId)>(StringComparer.Ordinal);
        foreach (EquipmentAbilityContentPackImportModel pack in production.Entries.Select(entry => entry.Import))
        {
            foreach (EquipmentAbilityBindingImportModel binding in pack.bindings)
            {
                foreach (EquipmentAbilityActionImportModel action in BindingActions(binding))
                    actionFixtures.TryAdd(action.kind, (action, binding.binding_id));
                foreach (EquipmentAbilityConditionImportModel condition in BindingConditions(binding))
                    conditionFixtures.TryAdd(condition.kind, (condition, binding.binding_id));
            }
        }

        string canonical = EquipmentAbilityImportCanonicalJson.WriteDocument("all", production.Entries.Select(entry => entry.Import).ToArray());
        ContentImportBatch<EquipmentAbilityContentPackImportModel> roundTrip = Import(canonical, schemaOnly: false);
        string again = EquipmentAbilityImportCanonicalJson.WriteDocument("all", roundTrip.Entries.Select(entry => entry.Import).ToArray());
        JsonObject first = Parse(canonical);
        JsonObject second = Parse(again);
        ContentSnapshot snapshot = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator").ContentHost.GetSnapshot();

        foreach (JsonObject declared in actions)
        {
            string wireId = Text(declared, "wire_id");
            if (!actionFixtures.TryGetValue(wireId, out var fixture))
            {
                _test.Fail($"C13 action {wireId} has no production fixture; add a synthetic one");
                continue;
            }
            _test.Eq(fixture.Action.payload?.GetType().Name ?? "", Text(declared, "import_model"), $"C13 parser routes {wireId} to its ImportModel");
            AssertWireRoundTrip(first, second, wireId, fixture.Action.action_id);
            EquipmentAbilityActionDefinition? definition = DefinitionActions(snapshot.EquipmentAbilityBindings[fixture.BindingId])
                .FirstOrDefault(value => value.ActionId == fixture.Action.action_id);
            _test.True(
                definition != null
                    && definition.Kind.ToString() == Text(declared, "enum")
                    && definition.PayloadDefinition?.GetType().Name == Text(declared, "definition"),
                $"C13 projection routes {wireId} to {Text(declared, "definition")}"
            );
        }
        foreach (JsonObject declared in conditions)
        {
            string wireId = Text(declared, "wire_id");
            if (!conditionFixtures.TryGetValue(wireId, out var fixture))
            {
                _test.Fail($"C13 condition {wireId} has no production fixture; add a synthetic one");
                continue;
            }
            _test.Eq(fixture.Condition.payload?.GetType().Name ?? "", Text(declared, "import_model"), $"C13 parser routes {wireId} to its ImportModel");
            AssertWireRoundTrip(first, second, wireId, fixture.Condition.condition_id);
            EquipmentAbilityConditionDefinition? definition = DefinitionConditions(snapshot.EquipmentAbilityBindings[fixture.BindingId])
                .FirstOrDefault(value => value.ConditionId == fixture.Condition.condition_id);
            _test.True(
                definition != null
                    && definition.Kind.ToString() == Text(declared, "enum")
                    && definition.PayloadDefinition?.GetType().Name == Text(declared, "definition"),
                $"C13 projection routes {wireId} to {Text(declared, "definition")}"
            );
        }
    }

    private void AssertWireRoundTrip(JsonObject first, JsonObject second, string wireId, string id)
    {
        JsonNode? before = FindKindCarrier(first, wireId, id);
        JsonNode? after = FindKindCarrier(second, wireId, id);
        _test.True(
            before != null && after != null && JsonNode.DeepEquals(before, after),
            $"C13 {wireId} ({id}) survives ImportModel → DTO → ImportModel → DTO unchanged"
        );
    }

    private static JsonNode? FindKindCarrier(JsonNode node, string kind, string id)
    {
        if (node is JsonObject value)
        {
            if (value["kind"]?.GetValueKind() == JsonValueKind.String
                && value["kind"]!.GetValue<string>() == kind
                && value.ContainsKey("payload")
                && ((value["action_id"] ?? value["condition_id"])?.GetValue<string>() == id))
                return value;
            foreach ((_, JsonNode? child) in value)
            {
                if (child != null && FindKindCarrier(child, kind, id) is JsonNode found)
                    return found;
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? child in array)
            {
                if (child != null && FindKindCarrier(child, kind, id) is JsonNode found)
                    return found;
            }
        }
        return null;
    }

    private static IEnumerable<EquipmentAbilityActionImportModel> BindingActions(EquipmentAbilityBindingImportModel binding)
    {
        foreach (EquipmentAbilityReactionImportModel reaction in binding.reactions)
        {
            foreach (EquipmentAbilityActionImportModel action in reaction.actions)
                yield return action;
            foreach (EquipmentOutcomeEntryImportModel entry in reaction.outcome_table?.entries ?? Array.Empty<EquipmentOutcomeEntryImportModel>())
            {
                foreach (EquipmentAbilityActionImportModel action in entry.actions)
                    yield return action;
            }
        }
        foreach (EquipmentFatalInterceptImportModel intercept in binding.fatal_intercepts)
        {
            foreach (EquipmentAbilityActionImportModel action in intercept.success_actions)
                yield return action;
        }
    }

    private static IEnumerable<EquipmentAbilityConditionImportModel> BindingConditions(EquipmentAbilityBindingImportModel binding)
    {
        var groups = new List<EquipmentAbilityConditionGroupImportModel?>();
        foreach (EquipmentAbilityReactionImportModel reaction in binding.reactions)
        {
            groups.Add(reaction.condition_group);
            groups.AddRange(reaction.actions.Select(action => action.condition_group));
        }
        groups.AddRange(binding.granted_actions.Select(grant => grant.availability_conditions));
        groups.AddRange(binding.weapon_profile_overlays.Select(overlay => overlay.condition_group));
        foreach (EquipmentAbilityConditionGroupImportModel? group in groups)
        {
            foreach (EquipmentAbilityConditionImportModel condition in Flatten(group))
                yield return condition;
        }
    }

    private static IEnumerable<EquipmentAbilityConditionImportModel> Flatten(EquipmentAbilityConditionGroupImportModel? group)
    {
        if (group == null)
            yield break;
        foreach (EquipmentAbilityConditionImportModel condition in group.conditions)
            yield return condition;
        foreach (EquipmentAbilityConditionGroupImportModel child in group.groups)
        {
            foreach (EquipmentAbilityConditionImportModel condition in Flatten(child))
                yield return condition;
        }
    }

    private static IEnumerable<EquipmentAbilityActionDefinition> DefinitionActions(EquipmentAbilityBindingDefinition binding)
    {
        foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
        {
            foreach (EquipmentAbilityActionDefinition action in reaction.Actions)
                yield return action;
            foreach (EquipmentOutcomeEntryDefinition entry in reaction.OutcomeTable?.Entries ?? Array.Empty<EquipmentOutcomeEntryDefinition>())
            {
                foreach (EquipmentAbilityActionDefinition action in entry.Actions)
                    yield return action;
            }
        }
        foreach (EquipmentFatalInterceptDefinition intercept in binding.FatalIntercepts)
        {
            foreach (EquipmentAbilityActionDefinition action in intercept.SuccessActions)
                yield return action;
        }
    }

    private static IEnumerable<EquipmentAbilityConditionDefinition> DefinitionConditions(EquipmentAbilityBindingDefinition binding)
    {
        var groups = new List<EquipmentConditionGroupDefinition?>();
        foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
        {
            groups.Add(reaction.ConditionGroup);
            groups.AddRange(reaction.Actions.Select(action => action.ConditionGroup));
        }
        groups.AddRange(binding.GrantedActions.Select(grant => grant.AvailabilityConditions));
        groups.AddRange(binding.GetProfiles<EquipmentWeaponProfileOverlayDefinition>().Select(overlay => overlay.ConditionGroup));
        foreach (EquipmentConditionGroupDefinition? group in groups)
        {
            foreach (EquipmentAbilityConditionDefinition condition in FlattenDefinition(group))
                yield return condition;
        }
    }

    private static IEnumerable<EquipmentAbilityConditionDefinition> FlattenDefinition(EquipmentConditionGroupDefinition? group)
    {
        if (group == null)
            yield break;
        foreach (EquipmentAbilityConditionDefinition condition in group.Conditions)
            yield return condition;
        foreach (EquipmentConditionGroupDefinition child in group.Groups)
        {
            foreach (EquipmentAbilityConditionDefinition condition in FlattenDefinition(child))
                yield return condition;
        }
    }

    private void AssertSequence(string label, IEnumerable<string> expected, IEnumerable<string> actual)
    {
        string[] want = expected.ToArray();
        string[] got = actual.ToArray();
        _test.True(
            want.SequenceEqual(got, StringComparer.Ordinal),
            $"{label} match the manifest one-to-one: missing=[{string.Join(",", want.Except(got))}] extra=[{string.Join(",", got.Except(want))}] count {want.Length}/{got.Length}"
        );
    }

    private static JsonObject[] Ordered(JsonArray values) =>
        values.Select(value => value!.AsObject()).OrderBy(value => value["order"]!.GetValue<int>()).ToArray();

    private static string Text(JsonObject value, string property) => value[property]?.GetValue<string>() ?? "";

    private static bool Flag(JsonObject value, string property) => value[property]?.GetValue<bool>() ?? false;

    // ---- shared JSON helpers ----

    /// <summary>First object matching a container pattern under any entry, with its source pointer.</summary>
    private static (JsonObject Node, string Pointer) FirstAt(
        JsonObject document,
        string pattern,
        Func<JsonObject, bool>? predicate = null
    )
    {
        string[] tokens = pattern.Split('/');
        JsonArray entries = document["entries"]!.AsArray();
        for (int index = 0; index < entries.Count; index++)
        {
            if (entries[index] is JsonObject entry
                && Walk(entry, tokens, 0, $"/entries/{index}", predicate) is { } found)
                return found;
        }
        throw new InvalidOperationException($"No object matches {pattern}.");
    }

    private static (JsonObject Node, string Pointer)? Walk(
        JsonNode node,
        string[] tokens,
        int position,
        string pointer,
        Func<JsonObject, bool>? predicate
    )
    {
        if (position == tokens.Length)
            return node is JsonObject value && (predicate == null || predicate(value)) ? (value, pointer) : null;
        if (tokens[position] == "*")
        {
            if (node is not JsonArray array)
                return null;
            for (int index = 0; index < array.Count; index++)
            {
                if (array[index] is JsonNode child && Walk(child, tokens, position + 1, $"{pointer}/{index}", predicate) is { } found)
                    return found;
            }
            return null;
        }
        return node is JsonObject owner && owner[tokens[position]] is JsonNode next
            ? Walk(next, tokens, position + 1, $"{pointer}/{tokens[position]}", predicate)
            : null;
    }

    private static bool ContainsNull(JsonNode? node) =>
        node switch
        {
            null => true,
            JsonObject value => value.Any(member => ContainsNull(member.Value)),
            JsonArray array => array.Any(ContainsNull),
            _ => false,
        };

    private static bool HasConditionGroup(JsonObject action) => action["condition_group"] is JsonObject;

    private static string WriteCanonical(ContentImportBatch<EquipmentAbilityContentPackImportModel> batch) =>
        EquipmentAbilityImportCanonicalJson.WriteDocument("all", batch.Entries.Select(entry => entry.Import).ToArray());

    private static JsonObject EmptyGroupJson() => new()
    {
        ["mode"] = "all",
        ["negate"] = false,
        ["conditions"] = new JsonArray(),
        ["groups"] = new JsonArray(),
    };

    private static JsonObject GateJson() => new()
    {
        ["rng_stream"] = "equipment_ability.guard_breaker",
        ["roll"] = new JsonObject
        {
            ["terms"] = new JsonArray(new JsonObject
            {
                ["dice_count"] = 1,
                ["dice_sides"] = 20,
                ["count_bonus_fact"] = new JsonObject
                {
                    ["query_kind"] = "literal",
                    ["fact_id"] = "",
                    ["subject"] = "",
                    ["binding_id"] = "",
                    ["state_key"] = "",
                    ["status_id"] = "",
                    ["require_source_unit_match"] = false,
                    ["attribute_id"] = "",
                    ["aggregation"] = "",
                    ["value_kind"] = "int",
                    ["bool_literal"] = false,
                    ["int_literal"] = 0,
                    ["float_literal"] = 0,
                    ["string_name_literal"] = "",
                },
                ["count_bonus_multiplier"] = 0,
                ["max_dice_count"] = 0,
            }),
            ["flat_bonus"] = 0,
            ["preview_policy"] = "",
        },
        ["compare"] = "lte",
        ["threshold"] = 6,
    };
}
