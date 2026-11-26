using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_recovery_validation_coverage_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => Run();
    private void Run()
    {
        try { TestGrantedRecoveryLinkage(); TestPredeterminedRollSourceOwnership(); }
        catch (Exception exception) { _test.Fail($"Unhandled exception: {exception}"); }
        RequestTestExit(_test.Finish("Equipment recovery validation regression"));
    }
    private void TestGrantedRecoveryLinkage()
    {
        AssertGrantedRecovery(Binding(grants: new[] { Grant() }, recoveries: new[] { Recovery() }), false, "A bounded self grant can back a resource recovery.");
        AssertGrantedRecovery(Binding(grants: new[] { Grant(uses: 0) }, recoveries: new[] { Recovery() }), true, "An unlimited grant cannot back a recovery.");
        AssertGrantedRecovery(Binding(grants: new[] { Grant("skill.target") }, recoveries: new[] { Recovery() }), true, "A non-self grant cannot back a recovery.");
    }
    private void TestPredeterminedRollSourceOwnership()
    {
        AssertCode(Validate(Binding("gear_set_threshold", rolls: new[] { Pool() })), "EQA_PREDETERMINED_ROLL_", false, "A gear-set binding can publish a pool roll profile.");
        AssertCode(Validate(Binding("equipment_fixed", rolls: new[] { Pool() })), "EQA_PREDETERMINED_ROLL_SOURCE_KIND_UNSUPPORTED", true, "An equipment-fixed binding cannot publish a pool roll profile.");
    }
    private void AssertGrantedRecovery(EquipmentAbilityBindingImportModel binding, bool invalid, string message)
    {
        var errors = new List<string>(); EquipmentAbilityBindingValidator.ValidateGrantedResourceRecoveries(binding, Context(), errors);
        AssertCode(errors, "EQA_GRANTED_RESOURCE_RECOVERY_INVALID", invalid, message);
    }
    private void AssertCode(IReadOnlyList<string> errors, string code, bool expected, string message) => _test.Eq(errors.Any(error => error.StartsWith(code, StringComparison.Ordinal)), expected, $"{message} errors={string.Join(" | ", errors)}");
    private static IReadOnlyList<string> Validate(EquipmentAbilityBindingImportModel binding)
    {
        var errors = new List<string>(); new EquipmentAbilityBindingValidator(EquipmentAbilityBuiltInHandlerSpecs.BuildConditionSpecs(), EquipmentAbilityBuiltInHandlerSpecs.BuildActionSpecs(), EquipmentAbilityBuiltInHandlerSpecs.BuildTriggerTimingSpecs()).ValidateBinding(binding, Context(), new Dictionary<StringName, EquipmentAbilityBindingDefinition>(), errors); return errors;
    }
    private static EquipmentAbilityContentValidationContext Context() => new() { KnownTraitIds = new HashSet<StringName> { "trait.test" }, KnownStatusIds = new HashSet<StringName>(), KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition> { ["skill.self"] = TestSkillDefinitionProjection.BuildSkill("skill.self", combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("skill.self", targetSelectionMode: "self")), ["skill.target"] = TestSkillDefinitionProjection.BuildSkill("skill.target", combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("skill.target")) }, WindupSkillIds = new HashSet<StringName>() };
    private static EquipmentAbilityBindingImportModel Binding(string sourceKind = "equipment_fixed", IReadOnlyList<EquipmentGrantedActionImportModel> grants = null, IReadOnlyList<EquipmentGrantedResourceRecoveryImportModel> recoveries = null, IReadOnlyList<EquipmentPredeterminedRollProfileImportModel> rolls = null) => new() { binding_id = "binding.test", trait_id = "trait.test", override_mode = "add", allowed_source_kinds = new[] { sourceKind }, granted_actions = grants ?? Array.Empty<EquipmentGrantedActionImportModel>(), granted_resource_recoveries = recoveries ?? Array.Empty<EquipmentGrantedResourceRecoveryImportModel>(), predetermined_roll_profiles = rolls ?? Array.Empty<EquipmentPredeterminedRollProfileImportModel>() };
    private static EquipmentGrantedActionImportModel Grant(string skillId = "skill.self", int uses = 1) => new() { granted_action_id = "action.test", granted_kind = "skill", skill_id = skillId, skill_level = 1, max_uses_per_period = uses };
    private static EquipmentGrantedResourceRecoveryImportModel Recovery() => new() { granted_action_id = "action.test", mp_amount = 10 };
    private static EquipmentPredeterminedRollProfileImportModel Pool() => new() { kind = "pool", profile_id = "pool", pool_id = "pool", display_name = "Pool", range = 1, duration_tu = 5, slots = new[] { new EquipmentPredeterminedRollSlotImportModel { slot_id = "slot", natural_roll = 20 } } };
}
