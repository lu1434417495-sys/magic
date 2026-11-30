using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_grant_and_temporary_hp_validation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => Run();

    private void Run()
    {
        try { TestGrantedActionUsageOwnership(); TestTemporaryHitPointTriggerRouting(); }
        catch (Exception exception) { _test.Fail($"Unhandled exception: {exception}"); }
        RequestTestExit(_test.Finish("Equipment grant and temporary HP validation regression"));
    }

    private void TestGrantedActionUsageOwnership()
    {
        Assert(Validate(Binding(grants: new[] { Grant(period: "per_battle", uses: 1, group: "shared"), Grant(id: "other", period: "per_battle", uses: 2, group: "shared") })),
            "EQA_GRANTED_USAGE_GROUP_CONTRACT_MISMATCH", true, "Shared usage groups use one ledger contract.");
        Assert(Validate(Binding(source: "gear_set_threshold", grants: new[] { Grant(period: "per_battle", uses: 1, group: "set", owner: "gear_set_battle") })),
            "EQA_GRANTED_USAGE_OWNER_INVALID", false, "Gear-set battle ownership is scoped to a gear-set per-battle ledger.");
        Assert(Validate(Binding(grants: new[] { Grant(period: "per_battle", uses: 1, group: "set", owner: "gear_set_battle") })),
            "EQA_GRANTED_USAGE_OWNER_INVALID", true, "Instance bindings cannot claim a gear-set battle ledger.");
    }

    private void TestTemporaryHitPointTriggerRouting()
    {
        Assert(Validate(Binding(grants: new[] { Grant() }, temporary: new[] { Temporary(trigger: "granted_action", action: "action") })), "EQA_TEMPORARY_HP_INVALID", false,
            "A granted-action temporary HP profile references an action from the same binding.");
        Assert(Validate(Binding(temporary: new[] { Temporary(trigger: "granted_action", action: "action") })), "EQA_TEMPORARY_HP_INVALID", true,
            "Granted-action temporary HP cannot reference an absent action.");
        Assert(Validate(Binding(temporary: new[] { Temporary(trigger: "damage_threshold", threshold: 50, usage: "per_world_day", uses: 1, key: "threshold") })), "EQA_TEMPORARY_HP_INVALID", false,
            "Damage-threshold temporary HP owns a bounded daily usage contract.");
        Assert(Validate(Binding(temporary: new[] { Temporary(trigger: "damage_threshold", threshold: 0, usage: "per_world_day", uses: 1, key: "threshold") })), "EQA_TEMPORARY_HP_INVALID", true,
            "Damage-threshold temporary HP requires a positive threshold.");
        Assert(Validate(Binding(temporary: new[] { Temporary(trigger: "damage_threshold", threshold: 50, usage: "", uses: 1, key: "threshold") })), "EQA_TEMPORARY_HP_INVALID", true,
            "Damage-threshold temporary HP requires a limited usage period.");
    }

    private void Assert(IReadOnlyList<string> errors, string code, bool expected, string message) =>
        _test.Eq(errors.Any(error => error.StartsWith(code, StringComparison.Ordinal)), expected, $"{message} errors={string.Join(" | ", errors)}");

    private static IReadOnlyList<string> Validate(EquipmentAbilityBindingImportModel binding)
    {
        var validator = new EquipmentAbilityBindingValidator(EquipmentAbilityBuiltInHandlerSpecs.BuildConditionSpecs(), EquipmentAbilityBuiltInHandlerSpecs.BuildActionSpecs(), EquipmentAbilityBuiltInHandlerSpecs.BuildTriggerTimingSpecs());
        var errors = new List<string>();
        validator.ValidateBinding(binding, Context(), new Dictionary<StringName, EquipmentAbilityBindingDefinition>(), errors);
        return errors;
    }
    private static EquipmentAbilityContentValidationContext Context() => new() { KnownTraitIds = new HashSet<StringName> { "trait" }, KnownStatusIds = new HashSet<StringName>(), KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition> { ["skill"] = TestSkillDefinitionProjection.BuildSkill("skill") }, WindupSkillIds = new HashSet<StringName>() };
    private static EquipmentAbilityBindingImportModel Binding(string source = "equipment_fixed", IReadOnlyList<EquipmentGrantedActionImportModel> grants = null, IReadOnlyList<EquipmentTemporaryHitPointImportModel> temporary = null) => new() { binding_id = "binding", trait_id = "trait", override_mode = "add", allowed_source_kinds = new[] { source }, granted_actions = grants ?? Array.Empty<EquipmentGrantedActionImportModel>(), temporary_hit_points = temporary ?? Array.Empty<EquipmentTemporaryHitPointImportModel>() };
    private static EquipmentGrantedActionImportModel Grant(string id = "action", string kind = "skill", string skill = "skill", int level = 1, string period = "", int uses = 0, string group = "", string owner = "equipment_instance") => new() { granted_action_id = id, granted_kind = kind, skill_id = skill, skill_level = level, usage_period_kind = period, max_uses_per_period = uses, usage_group_id = group, usage_owner_kind = owner };
    private static EquipmentTemporaryHitPointImportModel Temporary(string trigger = "granted_action", string action = "", int threshold = 0, string usage = "", int uses = 0, string key = "", bool selected = false, int targets = 1) => new() { profile_id = "temporary", trigger = trigger, granted_action_id = action, threshold_percent = threshold, usage_period = usage, max_uses = uses, usage_key = key, radius = 1, max_targets = targets, granted_selected_target = selected, minimum = 1, maximum = 1, duration_tu = 5, replacement_group_id = "group" };
}
