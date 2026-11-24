using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_battle_resource_schema_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { TestValidation(); TestGearSetClosure(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Equipment battle resource schema regression"));
    }

    private void TestGearSetClosure()
    {
        var binding = new EquipmentAbilityBindingDefinition
        {
            BindingId = "binding.resource", TraitId = "trait.binding",
            AllowedSourceKinds = new HashSet<StringName> { "gear_set_threshold" },
            Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { new EquipmentBattleResourceProfileDefinition { GearSetId = "set", PoolId = "pool" } }),
        };
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition> { [binding.BindingId] = binding };
        var sets = new Dictionary<StringName, GearSetDefinition>();
        _test.True(BattleEquipmentResourceContentValidator.Validate(sets, bindings).Count > 0, "Unknown gear set is rejected before snapshot publication.");
        sets["set"] = new GearSetDefinition("set", "set", "", Array.Empty<StringName>(), "", 0,
            new[] { new GearSetThresholdDefinition("threshold", 3, "", "", Array.Empty<StringName>(),
                Array.Empty<AttributeModifierDefinition>(), new StringName[] { "trait.binding" }) });
        _test.Eq(BattleEquipmentResourceContentValidator.Validate(sets, bindings).Count, 0, "Resource source bound to a threshold in the referenced set is valid.");
    }

    private void TestValidation()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        var cases = new (EquipmentBattleResourceActionImportModel Action, EquipmentGrantedActionImportModel[] Grants, bool Valid)[]
        {
            (Action("gain", 0), Grants(), true),
            (Action("unknown", 0), Grants(), false),
            (Action("gain", -1), Grants(), false),
            (Action("damage", 7), Grants(), false),
            (Action("gain", 0), Array.Empty<EquipmentGrantedActionImportModel>(), false),
            (Action("gain", 0), new[] { Grant(), Grant() }, false),
            (Action("gain", 0, "trait.missing"), Grants(), false),
            (Action("gain", 0), new[] { Grant(2) }, false),
            (Action("gain", 0), new[] { Grant(1, "skill.cast") }, false),
        };
        foreach (var value in cases)
        {
            var result = registry.Rebuild(new[] { Pack(value.Action, value.Grants) }, Context());
            _test.Eq(result.Success, value.Valid, $"Resource action validation: {string.Join(" | ", result.Errors)}");
            if (!value.Valid)
                _test.True(result.Errors.Any(error => error.Contains("EQA_BATTLE_RESOURCE_INVALID", StringComparison.Ordinal)),
                    "Invalid resource profile is rejected by its own validator.");
        }
    }

    private static EquipmentBattleResourceActionImportModel Action(string kind, int cost, string trait = "trait.form") => new()
    {
        granted_action_id = "grant.test", kind = kind, resource_cost = cost,
        gain_amount = kind == "gain" ? 2 : 0, required_trait_id = trait,
    };
    private static EquipmentGrantedActionImportModel Grant(int level = 1, string skill = "skill.test") => new()
    {
        granted_action_id = "grant.test", granted_kind = "skill", skill_id = skill, skill_level = level,
    };
    private static EquipmentGrantedActionImportModel[] Grants() => new[] { Grant() };
    private static EquipmentAbilityContentValidationContext Context() => new()
    {
        KnownTraitIds = new HashSet<StringName> { "trait.binding", "trait.form" },
        KnownStatusIds = new HashSet<StringName> { "status.form", "poisoned" },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>
        {
            ["skill.test"] = TestSkillDefinitionProjection.BuildSkill("skill.test", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("skill.test")),
            ["skill.cast"] = TestSkillDefinitionProjection.BuildSkill("skill.cast", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("skill.cast", castingTimeTu: 60)),
        },
    };
    private static EquipmentAbilityContentPackImportModel Pack(EquipmentBattleResourceActionImportModel action, EquipmentGrantedActionImportModel[] grants) => new()
    {
        pack_id = "pack.resource", schema_version = 1,
        bindings = new[] { new EquipmentAbilityBindingImportModel {
            binding_id = "binding.resource", trait_id = "trait.binding", override_mode = "add",
            allowed_source_kinds = new[] { "gear_set_threshold" }, granted_actions = grants,
            battle_resource_profiles = new[] { new EquipmentBattleResourceProfileImportModel {
                profile_id = "profile", display_name = "Resource", gear_set_id = "set", pool_id = "pool",
                capacity = 6, initial_amount = 2, gain_amount = 1, gain_cooldown_tu = 30,
                form_required_trait_id = "trait.form", form_status_id = "status.form", form_status_immunity_id = "poisoned",
                form_duration_tu = 180, cooling_duration_tu = 60, minimum_cost = 1, form_temp_hp = 40,
                actions = new[] { action },
            } },
        } },
    };
}
