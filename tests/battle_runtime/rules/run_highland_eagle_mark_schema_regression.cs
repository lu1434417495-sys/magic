using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_highland_eagle_mark_schema_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var omitted = System.Text.Json.JsonSerializer.Deserialize("{}",
                EquipmentAbilityJsonSerializerContext.Default.EquipmentHuntProfileJsonDto);
            var defaults = EquipmentAbilityImportGraphMapper.FromDto(omitted);
            _test.Eq(defaults.retarget_policy, "next_normal_action", "Omission selects the current ordinary-hunt lifetime default.");
            _test.Eq(defaults.retarget_token_duration_tu, 0, "Ordinary-hunt tokens have no absolute lifetime field.");
            _test.False(defaults.require_personal_observation, "Ordinary hunts preserve their faction observation policy.");
            using var registry = new EquipmentAbilityContentRegistry();
            var context = new EquipmentAbilityContentValidationContext
            {
                KnownTraitIds = new HashSet<StringName> { "trait.hunt" },
                KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>
                {
                    ["skill.hunt"] = TestSkillDefinitionProjection.BuildSkill("skill.hunt", combatProfile:
                        TestSkillDefinitionProjection.BuildCombatProfile("skill.hunt")),
                },
                KnownStatusIds = new HashSet<StringName>(),
            };
            foreach (var entry in new[] { ("next_normal_action", 0, true), ("next_normal_action", 60, false),
                ("preserve_mark_expiry", 60, true), ("preserve_mark_expiry", 0, false), ("unknown", 60, false) })
            {
                var profile = new EquipmentHuntProfileImportModel
                {
                    profile_id = "hunt", logical_group_id = "group", mark_binding_id = "binding.hunt",
                    mark_state_key = "prey", designate_skill_id = "skill.hunt", mark_duration_tu = 300,
                    designate_range = 12, grant_retarget_token = true, retarget_policy = entry.Item1,
                    retarget_token_duration_tu = entry.Item2, require_personal_observation = true,
                };
                var roundTrip = EquipmentAbilityImportGraphMapper.FromDto(EquipmentAbilityImportGraphMapper.ToDto(profile));
                _test.Eq(roundTrip.retarget_policy, profile.retarget_policy, "JSON graph mapper retains lifetime policy.");
                _test.Eq(roundTrip.retarget_token_duration_tu, profile.retarget_token_duration_tu, "JSON graph mapper retains ticket duration.");
                _test.True(roundTrip.require_personal_observation, "JSON graph mapper retains personal-observation policy.");
                var pack = new EquipmentAbilityContentPackImportModel
                {
                    schema_version = 1, pack_id = "test.hunt", bindings = new[] { new EquipmentAbilityBindingImportModel
                    {
                        binding_id = "binding.hunt", trait_id = "trait.hunt", override_mode = "add",
                        allowed_source_kinds = new[] { "gear_set_threshold" }, hunt_profiles = new[] { profile },
                        granted_actions = new[] { new EquipmentGrantedActionImportModel
                        { granted_action_id = "grant.hunt", granted_kind = "skill", skill_id = "skill.hunt", skill_level = 1 } },
                    } },
                };
                var result = registry.Rebuild(new[] { pack }, context);
                _test.Eq(result.Success, entry.Item3, "Hunt lifetime validation: " + string.Join(" | ", result.Errors));
                if (!entry.Item3)
                    _test.True(result.Errors.Any(x => x.Contains("EQA_HUNT_INVALID", StringComparison.Ordinal)),
                        "Invalid lifetime policy fails in the typed hunt validator.");
                else
                {
                    var definition = registry.GetBindingDefinitionsTyped()["binding.hunt"].GetProfiles<EquipmentHuntProfileDefinition>().Single();
                    _test.Eq(definition.RetargetPolicy, entry.Item1 == "preserve_mark_expiry"
                        ? EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry : EquipmentHuntRetargetPolicyKind.NextNormalAction,
                        "Immutable projection retains the typed policy.");
                    _test.Eq(definition.RetargetTokenDurationTu, entry.Item2, "Immutable projection retains the absolute token duration.");
                    _test.True(definition.RequirePersonalObservation, "Immutable projection retains personal observation.");
                }
            }
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Highland eagle hunt lifetime content ABI regression"));
    }
}
