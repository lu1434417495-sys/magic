using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_defense_profile_ownership_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => Run();
    private void Run()
    {
        try { TestActivationSkillOwnership(); TestLowHpRecoveryUsageLedger(); }
        catch (Exception exception) { _test.Fail($"Unhandled exception: {exception}"); }
        RequestTestExit(_test.Finish("Equipment defense profile ownership regression"));
    }
    private void TestActivationSkillOwnership()
    {
        Assert(Validate(Binding(new[] { Grant() }, new EquipmentDefenseProfileImportModel[] { Guard() })), "EQA_DEFENSE_ACTIVATION_SKILL_NOT_GRANTED", false, "An activated defense may use its binding's grant.");
        Assert(Validate(Binding(null, new EquipmentDefenseProfileImportModel[] { Guard() })), "EQA_DEFENSE_ACTIVATION_SKILL_NOT_GRANTED", true, "An activated defense cannot borrow a grant from another binding.");
        Assert(Validate(Binding(new[] { Grant("skill.other") }, new EquipmentDefenseProfileImportModel[] { Guard() })), "EQA_DEFENSE_ACTIVATION_SKILL_NOT_GRANTED", true, "A different local grant does not satisfy activation ownership.");
    }
    private void TestLowHpRecoveryUsageLedger()
    {
        Assert(Validate(Binding(null, new EquipmentDefenseProfileImportModel[] { LowHp() })), "EQA_DEFENSE_LOW_HP_RECOVERY_INVALID", false, "Low-HP recovery accepts its daily external-damage ledger.");
        Assert(Validate(Binding(null, new EquipmentDefenseProfileImportModel[] { LowHp(), LowHp("low_hp_2") })), "EQA_DEFENSE_USAGE_KEY_DUPLICATE", true, "Low-HP recoveries cannot share one usage ledger key.");
        Assert(Validate(Binding(null, new EquipmentDefenseProfileImportModel[] { LowHp(period: "per_battle") })), "EQA_DEFENSE_LOW_HP_RECOVERY_INVALID", true, "Low-HP recovery remains daily rather than battle-scoped.");
    }
    private void Assert(IReadOnlyList<string> errors, string code, bool expected, string message) => _test.Eq(errors.Any(error => error.StartsWith(code, StringComparison.Ordinal)), expected, $"{message} errors={string.Join(" | ", errors)}");
    private static IReadOnlyList<string> Validate(EquipmentAbilityBindingImportModel binding)
    {
        var errors = new List<string>();
        new EquipmentAbilityBindingValidator(EquipmentAbilityBuiltInHandlerSpecs.BuildConditionSpecs(), EquipmentAbilityBuiltInHandlerSpecs.BuildActionSpecs(), EquipmentAbilityBuiltInHandlerSpecs.BuildTriggerTimingSpecs()).ValidateBinding(binding, Context(), new Dictionary<StringName, EquipmentAbilityBindingDefinition>(), errors);
        return errors;
    }
    private static EquipmentAbilityContentValidationContext Context() => new() { KnownTraitIds = new HashSet<StringName> { "trait.test" }, KnownStatusIds = new HashSet<StringName>(), KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition> { ["skill.defense"] = TestSkillDefinitionProjection.BuildSkill("skill.defense"), ["skill.other"] = TestSkillDefinitionProjection.BuildSkill("skill.other") }, WindupSkillIds = new HashSet<StringName>() };
    private static EquipmentAbilityBindingImportModel Binding(IReadOnlyList<EquipmentGrantedActionImportModel> grants, IReadOnlyList<EquipmentDefenseProfileImportModel> defenses) => new() { binding_id = "binding.defense", trait_id = "trait.test", override_mode = "add", allowed_source_kinds = new[] { "equipment_fixed" }, granted_actions = grants ?? Array.Empty<EquipmentGrantedActionImportModel>(), defense_profiles = defenses ?? Array.Empty<EquipmentDefenseProfileImportModel>() };
    private static EquipmentGrantedActionImportModel Grant(string skill = "skill.defense") => new() { granted_action_id = "defense.action", granted_kind = "skill", skill_id = skill, skill_level = 1 };
    private static EquipmentPreparedGuardDefenseImportModel Guard() => new() { profile_id = "guard", replacement_group_id = "group", replacement_priority = 1, activation_skill_id = "skill.defense", self_reduction_basis_points = 100, opportunity_group_id = "guard" };
    private static EquipmentLowHpRecoveryDefenseImportModel LowHp(string id = "low_hp", string period = "per_world_day") => new() { profile_id = id, replacement_group_id = "group", threshold_percent = 50, recovery_dice = new DiceExpressionImportModel { terms = new[] { new DiceExpressionTermImportModel { dice_count = 1, dice_sides = 6 } } }, usage_period_kind = period, max_uses_per_period = 1, usage_key = "low_hp", external_positive_damage_only = true, require_surviving = true };
}
