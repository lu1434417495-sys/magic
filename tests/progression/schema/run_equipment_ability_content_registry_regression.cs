#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;

public partial class run_equipment_ability_content_registry_regression : LifecycleTestSceneTree
{
    private const string TraitId = "trait.weapon.flame";
    private const string SkillId = "skill.triggered";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestBuiltInHandlerInventoryIsClosedAndResourceFree();
            TestJsonRebuildProjectsStableIds();
            TestIncompleteContextFailsClosed();
            TestFailedRebuildKeepsLastSuccessfulSnapshot();
            TestRuntimeVocabularyFailsClosed();
            TestFailedSaveRerollModifierProjectsAndValidates();
            TestCheckAuraAndTemporaryHpContractsFailClosed();
            TestWindupSkillContextSurvivesStatusExpansion();
            TestImmediateWeaponAttackRequiresWeaponDefinitionAfterJsonImport();
            TestDefinitionsDetachFromMutableImportCollections();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected equipment ability registry exception: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment ability content registry regression"));
    }

    private void TestBuiltInHandlerInventoryIsClosedAndResourceFree()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        IReadOnlyDictionary<StringName, EquipmentAbilityHandlerSpec> conditions =
            registry.GetConditionHandlerSpecsTyped();
        IReadOnlyDictionary<StringName, EquipmentAbilityHandlerSpec> actions =
            registry.GetActionHandlerSpecsTyped();

        _test.Eq(conditions.Count, 3, "registry exposes the three closed condition handlers");
        _test.Eq(actions.Count, EquipmentAbilityPayloadKindCatalog.Actions.Count,
            "registry exposes exactly one executable handler per declared action kind");
        _test.False(actions.ContainsKey("grant_skill"), "grant_skill has no runtime handler");
        _test.True(conditions.ContainsKey("compare_fact"), "compare_fact remains registered");
        _test.True(actions.ContainsKey("trigger_skill"), "trigger_skill remains registered");
        _test.True(actions.ContainsKey("apply_status"), "apply_status remains registered");
        _test.True(
            typeof(EquipmentAbilityHandlerSpec).GetProperty(
                "PayloadResourceType",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
            ) == null,
            "handler metadata no longer retains a Resource payload type"
        );

        foreach ((string kind, EquipmentAbilityPayloadKindSpec payload) in EquipmentAbilityPayloadKindCatalog.Conditions)
        {
            _test.True(conditions.ContainsKey(kind), $"condition handler covers JSON kind {kind}");
            _test.Eq(conditions[kind].PayloadJsonDtoType, payload.JsonDtoType, $"condition DTO matches {kind}");
            _test.Eq(conditions[kind].PayloadImportModelType, payload.ImportModelType, $"condition import matches {kind}");
        }
        foreach ((string kind, EquipmentAbilityPayloadKindSpec payload) in EquipmentAbilityPayloadKindCatalog.Actions)
        {
            _test.True(actions.ContainsKey(kind), $"action handler covers JSON kind {kind}");
            _test.Eq(actions[kind].PayloadJsonDtoType, payload.JsonDtoType, $"action DTO matches {kind}");
            _test.Eq(actions[kind].PayloadImportModelType, payload.ImportModelType, $"action import matches {kind}");
        }

        _test.False(
            Enum.GetNames<EquipmentAbilityTriggerKind>().Contains("OnBattleEnd", StringComparer.Ordinal),
            "ghost OnBattleEnd trigger is absent"
        );
    }

    private void TestJsonRebuildProjectsStableIds()
    {
        EquipmentAbilityContentPackImportModel pack = BuildPack();
        string json = EquipmentAbilityImportCanonicalJson.WriteDocument("registry-test", new[] { pack });
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = registry.RebuildFromJson(
            "memory://equipment-abilities",
            new FakeSourceReader(new ContentJsonSourceText("pack.json", json)),
            BuildValidationContext()
        );

        _test.True(result.Success, $"plain JSON rebuild succeeds: {Format(result.Errors)}");
        _test.Eq(registry.GetPackDefinitionsTyped().Count, 1, "JSON rebuild publishes one pack");
        _test.Eq(registry.GetBindingDefinitionsTyped().Count, 1, "JSON rebuild publishes one binding");
        EquipmentAbilityBindingDefinition definition =
            registry.GetBindingDefinitionsTyped()["binding.weapon.flame"];
        _test.Eq(definition.BindingId.ToString(), "binding.weapon.flame", "binding id survives JSON projection");
        _test.Eq(definition.TraitId.ToString(), TraitId, "trait id survives JSON projection");
        _test.Eq(definition.Reactions.Count, 1, "reaction survives JSON projection");
        _test.Eq(definition.Reactions[0].Trigger, EquipmentAbilityTriggerKind.OnHit, "trigger projects to typed enum");
        _test.Eq(definition.Reactions[0].Timing, EquipmentAbilityTimingKind.AfterHit, "timing projects to typed enum");
        _test.True(
            definition.Reactions[0].Actions[0].PayloadDefinition
                is AddDamageDiceActionPayloadDefinition,
            "JSON payload projects to the immutable runtime definition"
        );
    }

    private void TestIncompleteContextFailsClosed()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = registry.Rebuild(
            Array.Empty<EquipmentAbilityContentPackImportModel>(),
            new EquipmentAbilityContentValidationContext()
        );
        _test.False(result.Success, "missing catalogs fail closed even for an empty import batch");
        AssertError(result.Errors, "EQA_VALIDATION_CONTEXT_INCOMPLETE", "equipment_ability.validation_context");
    }

    private void TestFailedRebuildKeepsLastSuccessfulSnapshot()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult first = registry.Rebuild(
            new[] { BuildPack() },
            BuildValidationContext()
        );
        _test.True(first.Success, $"baseline plain-import rebuild succeeds: {Format(first.Errors)}");
        EquipmentAbilityBindingDefinition snapshot =
            registry.GetBindingDefinitionsTyped()["binding.weapon.flame"];

        EquipmentAbilityRegistryBuildResult invalid = registry.Rebuild(
            new[] { BuildPack(traitId: "trait.missing") },
            BuildValidationContext()
        );
        _test.False(invalid.Success, "unknown trait rejects the replacement batch");
        AssertError(invalid.Errors, "EQA_REFERENCE_MISSING_TRAIT", "binding.weapon.flame");
        _test.Eq(registry.GetBindingDefinitionsTyped().Count, 1, "failed rebuild preserves binding count");
        _test.True(
            ReferenceEquals(registry.GetBindingDefinitionsTyped()["binding.weapon.flame"], snapshot),
            "failed rebuild preserves the last immutable snapshot"
        );
    }

    private void TestRuntimeVocabularyFailsClosed()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult trigger = registry.Rebuild(
            new[] { BuildPack(trigger: "on_future_event") },
            BuildValidationContext()
        );
        _test.False(trigger.Success, "unknown trigger fails closed");
        AssertError(trigger.Errors, "EQA_TRIGGER_UNKNOWN_ID", ".trigger");

        EquipmentAbilityRegistryBuildResult kind = registry.Rebuild(
            new[] { BuildPack(actionKind: "future_handler") },
            BuildValidationContext()
        );
        _test.False(kind.Success, "unknown action kind fails closed");
        AssertError(kind.Errors, "EQA_HANDLER_UNKNOWN_ID", "action.damage");

        EquipmentAbilityConditionGroupImportModel unknownFact = new()
        {
            mode = "all",
            conditions = new[]
            {
                new EquipmentAbilityConditionImportModel
                {
                    condition_id = "condition.future_fact",
                    kind = "compare_fact",
                    payload = new CompareFactConditionPayloadImportModel
                    {
                        left = new EquipmentAbilityFactQueryImportModel
                        {
                            query_kind = "fact",
                            fact_id = "future_fact",
                            subject = "target",
                            value_kind = "int",
                        },
                        compare = "greater_than",
                        right = new EquipmentAbilityFactQueryImportModel
                        {
                            query_kind = "literal",
                            value_kind = "int",
                            int_literal = 0,
                        },
                    },
                },
            },
        };
        EquipmentAbilityRegistryBuildResult fact = registry.Rebuild(
            new[] { BuildPack(conditionGroup: unknownFact) },
            BuildValidationContext()
        );
        _test.False(fact.Success, "unknown fact id fails closed");
        AssertError(fact.Errors, "EQA_FACT_ID_UNKNOWN", ".fact_id");
    }

    private void TestFailedSaveRerollModifierProjectsAndValidates()
    {
        var reroll = new EquipmentSaveModifierImportModel
        {
            modifier_id = "oath_review",
            source_team_filter = "any",
            reroll_on_failure = true,
            priority = 100,
            usage_period = "per_battle",
            max_uses = 1,
        };
        string json = EquipmentAbilityImportCanonicalJson.WriteDocument(
            "save-reroll-test",
            new[] { BuildPack(saveModifier: reroll) }
        );
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = registry.RebuildFromJson(
            "memory://save-reroll-test",
            new FakeSourceReader(new ContentJsonSourceText("save-reroll.json", json)),
            BuildValidationContext()
        );
        _test.True(result.Success, $"failed-save reroll JSON should rebuild: {Format(result.Errors)}");
        EquipmentSaveModifierDefinition definition = registry
            .GetBindingDefinitionsTyped()["binding.weapon.flame"]
            .GetProfiles<EquipmentSaveModifierDefinition>().Single();
        _test.True(definition.RerollOnFailure, "reroll_on_failure should reach the immutable definition.");
        _test.False(definition.GrantAdvantage, "Failed-save reroll should remain distinct from pre-roll advantage.");
        _test.Eq(definition.Priority, 100, "Reroll priority should survive JSON projection.");
        _test.Eq(definition.UsagePeriod, EquipmentAbilityUsagePeriodKind.PerBattle, "Reroll usage should remain per battle.");
        _test.Eq(definition.MaxUses, 1, "Reroll should retain its single use.");

        EquipmentAbilityRegistryBuildResult conflicting = registry.Rebuild(
            new[]
            {
                BuildPack(saveModifier: new EquipmentSaveModifierImportModel
                {
                    modifier_id = "conflicting_save_modifier",
                    source_team_filter = "any",
                    grant_advantage = true,
                    reroll_on_failure = true,
                    usage_period = "per_battle",
                    max_uses = 1,
                }),
            },
            BuildValidationContext()
        );
        _test.False(conflicting.Success, "A save modifier cannot grant advantage and reroll the same save.");
        AssertError(conflicting.Errors, "EQA_CHARGE_PROFILE_INVALID", "save_modifiers");

        EquipmentAbilityRegistryBuildResult unlimited = registry.Rebuild(
            new[]
            {
                BuildPack(saveModifier: new EquipmentSaveModifierImportModel
                {
                    modifier_id = "unlimited_save_reroll",
                    source_team_filter = "any",
                    reroll_on_failure = true,
                    usage_period = "",
                    max_uses = 0,
                }),
            },
            BuildValidationContext()
        );
        _test.False(unlimited.Success, "An automatic failed-save reroll must have a limited usage period.");
        AssertError(unlimited.Errors, "EQA_CHARGE_PROFILE_INVALID", "save_modifiers");
    }

    private void TestWindupSkillContextSurvivesStatusExpansion()
    {
        EquipmentAbilityActionImportModel action = new()
        {
            action_id = "action.trigger_skill",
            kind = "trigger_skill",
            payload = new TriggerSkillActionPayloadImportModel
            {
                skill_id = SkillId,
                skill_level = 1,
                target_selector = "target",
            },
        };
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = registry.Rebuild(
            new[] { BuildPack(action: action) },
            BuildValidationContext(windupSkill: true)
        );
        _test.False(result.Success, "automatic trigger_skill rejects a known windup skill");
        AssertError(result.Errors, "EQA_REFERENCE_WINDUP_SKILL_UNSUPPORTED", ".payload.skill_id");
    }

    private void TestImmediateWeaponAttackRequiresWeaponDefinitionAfterJsonImport()
    {
        var action = new EquipmentAbilityActionImportModel
        {
            action_id = "action.immediate",
            kind = "immediate_weapon_attack",
            payload = new ImmediateWeaponAttackActionPayloadImportModel
            {
                anchor_selector = "defeated",
                target_team_filter = "enemy",
                radius = 1,
                max_attacks = 1,
                skill_id = SkillId,
            },
        };
        string json = EquipmentAbilityImportCanonicalJson.WriteDocument(
            "immediate-weapon-test", new[] { BuildPack(trigger: "on_kill", timing: "after_kill", action: action) }
        );
        foreach (bool hasWeaponDamage in new[] { false, true })
        {
            SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
                SkillId,
                combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                    SkillId,
                    new[] { TestSkillDefinitionProjection.BuildEffect("damage", addWeaponDice: hasWeaponDamage) }
                )
            );
            var context = new EquipmentAbilityContentValidationContext
            {
                KnownTraitIds = new HashSet<StringName> { TraitId },
                KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition> { [SkillId] = skill },
                KnownStatusIds = new HashSet<StringName>(),
            };
            using var registry = new EquipmentAbilityContentRegistry();
            EquipmentAbilityRegistryBuildResult result = registry.RebuildFromJson(
                "memory://immediate-weapon-test",
                new FakeSourceReader(new ContentJsonSourceText("immediate.json", json)),
                context
            );
            _test.Eq(result.Success, hasWeaponDamage, $"immediate attack weapon requirement survives JSON import: {Format(result.Errors)}");
            if (!hasWeaponDamage)
                AssertError(result.Errors, "EQA_IMMEDIATE_WEAPON_ATTACK_REQUIRES_WEAPON_DAMAGE", ".payload.skill_id");
        }
    }

    private void TestCheckAuraAndTemporaryHpContractsFailClosed()
    {
        var auraCases = new (EquipmentCheckAuraImportModel Value, bool Valid)[]
        {
            (new() { aura_id = "aura", replacement_group_id = "blessing", radius = 2, attack_bonus = 1 }, true),
            (new() { aura_id = "aura", replacement_group_id = "blessing", radius = -1, attack_bonus = 1 }, false),
            (new() { aura_id = "aura", replacement_group_id = "", radius = 2, attack_bonus = 1 }, false),
            (new() { aura_id = "aura", replacement_group_id = "blessing", radius = 2 }, false),
            (new() { aura_id = "aura", replacement_group_id = "blessing", radius = 2, attack_bonus = 1, self_only = true }, false),
            (new() { aura_id = "aura", replacement_group_id = "blessing", radius = 2, attack_bonus = 1, save_tags = new[] { "frightened" } }, false),
            (new() { aura_id = "aura", replacement_group_id = "blessing", radius = 2, attack_bonus = 1, attack_target_creature_tags = new[] { "undead", "undead" } }, false),
        };
        using var registry = new EquipmentAbilityContentRegistry();
        foreach (var entry in auraCases)
        {
            var result = registry.Rebuild(new[] { BuildPack(aura: entry.Value) }, BuildValidationContext());
            _test.Eq(result.Success, entry.Valid, $"Aura validation: {Format(result.Errors)}");
            if (!entry.Valid) AssertError(result.Errors, "EQA_CHECK_AURA_INVALID", ".check_auras");
        }
        foreach (string fault in new[] { "valid", "zero_threshold", "negative_radius", "zero_targets", "reverse_clamp", "bad_trigger", "wrong_period_scope" })
        {
            var profile = new EquipmentTemporaryHitPointImportModel
            {
                profile_id = "rescue", trigger = fault == "bad_trigger" ? "future_trigger" : "damage_threshold",
                replacement_group_id = "rescue", radius = fault == "negative_radius" ? -1 : 2,
                max_targets = fault == "zero_targets" ? 0 : 4,
                threshold_percent = fault == "zero_threshold" ? 0 : 40, target_max_hp_percent = 20,
                minimum = 40, maximum = fault == "reverse_clamp" ? 20 : 120, duration_tu = 180,
                usage_key = "rescue", usage_period = "per_world_day", max_uses = 1,
                per_battle_scope_id = fault == "wrong_period_scope" ? "set_scope" : "",
            };
            var result = registry.Rebuild(new[] { BuildPack(temporaryHp: profile) }, BuildValidationContext());
            _test.Eq(result.Success, fault == "valid", $"Temporary HP validation {fault}: {Format(result.Errors)}");
            if (fault != "valid") AssertError(result.Errors, "EQA_TEMPORARY_HP_INVALID", ".temporary_hit_points");
        }
    }

    private static EquipmentAbilityContentPackImportModel BuildPack(
        string traitId = TraitId,
        string trigger = "on_hit",
        string timing = "after_hit",
        string actionKind = "add_damage_dice",
        EquipmentAbilityActionImportModel? action = null,
        EquipmentAbilityConditionGroupImportModel? conditionGroup = null,
        EquipmentSaveModifierImportModel? saveModifier = null,
        EquipmentCheckAuraImportModel? aura = null,
        EquipmentTemporaryHitPointImportModel? temporaryHp = null
    )
    {
        EquipmentAbilityActionImportModel resolvedAction = action
            ?? new EquipmentAbilityActionImportModel
        {
            action_id = "action.damage",
            kind = actionKind,
            payload = new AddDamageDiceActionPayloadImportModel
            {
                target_selector = "attack_target",
                damage_type = "physical_slash",
                require_weapon_damage = true,
                dice = new DiceExpressionImportModel
                {
                    terms = new[]
                    {
                        new DiceExpressionTermImportModel
                        {
                            dice_count = 1,
                            dice_sides = 6,
                        },
                    },
                },
            },
        };

        return new EquipmentAbilityContentPackImportModel
        {
            pack_id = "pack.core",
            schema_version = 1,
            load_order = 10,
            bindings = new[]
            {
                new EquipmentAbilityBindingImportModel
                {
                    binding_id = "binding.weapon.flame",
                    trait_id = traitId,
                    override_mode = "add",
                    allowed_source_kinds = new[] { "equipment_fixed" },
                    required_trait_categories = new[] { "weapon_feat" },
                    required_item_tags = new[] { "blade" },
                    supported_equipment_type_ids = new[] { "weapon" },
                    check_auras = aura == null ? Array.Empty<EquipmentCheckAuraImportModel>() : new[] { aura },
                    temporary_hit_points = temporaryHp == null ? Array.Empty<EquipmentTemporaryHitPointImportModel>() : new[] { temporaryHp },
                    save_modifiers = saveModifier == null
                        ? Array.Empty<EquipmentSaveModifierImportModel>()
                        : new[] { saveModifier },
                    reactions = new[]
                    {
                        new EquipmentAbilityReactionImportModel
                        {
                            reaction_id = "reaction.on_hit",
                            trigger = trigger,
                            timing = timing,
                            condition_group = conditionGroup!,
                            actions = new[] { resolvedAction },
                        },
                    },
                },
            },
        };
    }

    private static EquipmentAbilityContentValidationContext BuildValidationContext(
        bool windupSkill = false
    ) => new()
    {
        KnownTraitIds = new HashSet<StringName> { TraitId },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition> { [SkillId] = TestSkillDefinitionProjection.BuildSkill(SkillId) },
        WindupSkillIds = windupSkill
            ? new HashSet<StringName> { SkillId }
            : new HashSet<StringName>(),
        KnownStatusIds = new HashSet<StringName>(),
    };

    private void AssertError(IReadOnlyList<string> errors, string code, string pathFragment)
    {
        _test.True(
            errors.Any(error =>
                error.Contains(code, StringComparison.Ordinal)
                && error.Contains(pathFragment, StringComparison.Ordinal)
            ),
            $"errors contain {code} at *{pathFragment}: {Format(errors)}"
        );
    }

    private static string Format(IReadOnlyList<string> errors) => string.Join(" | ", errors);

    private sealed class FakeSourceReader : IContentJsonSourceReader
    {
        private readonly IReadOnlyList<ContentJsonSourceText> _sources;
        internal FakeSourceReader(params ContentJsonSourceText[] sources) => _sources = sources;
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => _sources;
    }
}
