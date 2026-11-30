using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_damage_healing_payload_contract_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => Run();

    private void Run()
    {
        try
        {
            TestAddDamageDiceCommandScope();
            TestDamageTypeAndMitigationPairs();
            TestHealingFormulaAlternatives();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Equipment damage and healing payload contract regression"));
    }

    private void TestAddDamageDiceCommandScope()
    {
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(), Context(), "payload.damage", errors),
            "EQA_", false, "A basic explicit damage-dice payload is accepted.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(mode: "inherit_primary", damageType: "", tags: Array.Empty<string>()), Context(), "payload.damage", errors),
            "EQA_", false, "Inherited primary damage intentionally has no explicit damage type or tags.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(radius: -1), Context(), "payload.damage", errors),
            "EQA_DAMAGE_TARGET_RADIUS_INVALID", true, "Damage target radius is bounded.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(radius: 0, requiresLos: true), Context(), "payload.damage", errors),
            "EQA_DAMAGE_TARGET_RADIUS_INVALID", true, "A line-of-sight gate needs a positive radius.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(status: "status.test", active: false), Context(), "payload.damage", errors),
            "EQA_COMMAND_STATUS_GATE_INVALID", true, "Command-start status gates require an active command.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(mode: "unknown"), Context(), "payload.damage", errors),
            "EQA_DAMAGE_TYPE_MODE_INVALID", true, "Damage-type mode is closed.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(mode: "inherit_primary"), Context(), "payload.damage", errors),
            "EQA_DAMAGE_TYPE_MODE_INHERIT_CONFLICT", true, "Inherited primary damage rejects explicit type facts.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(priority: 1), Context(), "payload.damage", errors),
            "EQA_DAMAGE_REPLACEMENT_GROUP_REQUIRED", true, "Replacement priority has an explicit group owner.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(once: true), Context(), "payload.damage", errors),
            "EQA_DAMAGE_COMMAND_TARGET_GROUP_REQUIRED", true, "Per-command targeting has an explicit group owner.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(charge: true), Context(), "payload.damage", errors),
            "EQA_DAMAGE_CHARGE_OPPORTUNITY_SCOPE_INVALID", true, "Charge opportunity is constrained to melee per-command damage.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateAddDamageDicePayload(AddDamage(dice: Dice(new DiceExpressionTermImportModel { dice_count = 0, dice_sides = 6 })), Context(), "payload.damage", errors),
            "EQA_DICE_INVALID", true, "Damage dice terms are positive.");
    }

    private void TestDamageTypeAndMitigationPairs()
    {
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateDealDamagePayload(Deal(tags: new[] { "fire" }, bypassTags: new[] { "fire" }, bypassTiers: new[] { "half" }), Context(), "payload.deal", errors),
            "EQA_", false, "Damage tags and mitigation-bypass tags/tier pairs are accepted together.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateDealDamagePayload(Deal(damageType: "unknown"), Context(), "payload.deal", errors),
            "EQA_REFERENCE_UNKNOWN_DAMAGE_TYPE", true, "Primary damage type must be known.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateDealDamagePayload(Deal(tags: new[] { "" }), Context(), "payload.deal", errors),
            "EQA_REFERENCE_UNKNOWN_DAMAGE_TYPE", true, "Damage-tag arrays reject empty entries.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateDealDamagePayload(Deal(bypassTags: new[] { "fire" }), Context(), "payload.deal", errors),
            "EQA_MITIGATION_BYPASS_INCOMPLETE", true, "Mitigation bypass requires both arrays.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateDealDamagePayload(Deal(bypassTiers: new[] { "quarter" }), Context(), "payload.deal", errors),
            "EQA_MITIGATION_BYPASS_INCOMPLETE", true, "A bypass tier cannot exist without a damage tag.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateDealDamagePayload(Deal(bypassTags: new[] { "unknown" }, bypassTiers: new[] { "half" }), Context(), "payload.deal", errors),
            "EQA_REFERENCE_UNKNOWN_DAMAGE_TYPE", true, "Bypass damage tags are validated independently.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateDealDamagePayload(Deal(bypassTags: new[] { "fire" }, bypassTiers: new[] { "unknown" }), Context(), "payload.deal", errors),
            "EQA_MITIGATION_BYPASS_TIER_INVALID", true, "Bypass tiers are closed values.");
    }

    private void TestHealingFormulaAlternatives()
    {
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateHealPayload(Heal(), "payload.heal", errors), "EQA_", false,
            "Healing accepts a positive dice formula.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateHealPayload(Heal(useDefaultDice: false, attribute: "wisdom"), "payload.heal", errors), "EQA_", false,
            "Healing also accepts an attribute-based formula without dice.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateHealPayload(Heal(target: ""), "payload.heal", errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", true,
            "Healing requires a typed target selector.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateHealPayload(Heal(useDefaultDice: false), "payload.heal", errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", true,
            "Healing needs dice, flat bonus, or an attribute formula.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateHealPayload(Heal(dice: new DiceExpressionImportModel()), "payload.heal", errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", true,
            "An empty healing dice expression is not a formula.");
        Assert(errors => EquipmentAbilityPayloadValidators.ValidateHealPayload(Heal(dice: Dice(new DiceExpressionTermImportModel { dice_count = 1, dice_sides = 0 })), "payload.heal", errors), "EQA_DICE_INVALID", true,
            "Healing dice terms are positive.");
    }

    private void Assert(Action<List<string>> validation, string code, bool expected, string message)
    {
        var errors = new List<string>();
        validation(errors);
        bool actual = errors.Any(error => error.StartsWith(code, StringComparison.Ordinal));
        _test.Eq(actual, expected, $"{message} expected={code}:{expected} errors={string.Join(" | ", errors)}");
    }

    private static EquipmentAbilityContentValidationContext Context() => new()
    {
        KnownTraitIds = new HashSet<StringName>(), KnownStatusIds = new HashSet<StringName> { "status.test" },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(), WindupSkillIds = new HashSet<StringName>(),
    };

    private static AddDamageDiceActionPayloadImportModel AddDamage(int radius = 0, bool requiresLos = false, string status = "", bool active = false,
        string mode = "explicit", string damageType = "fire", IReadOnlyList<string> tags = null, int priority = 0, bool once = false,
        bool charge = false, DiceExpressionImportModel dice = null) => new()
    { target_selector = "target", target_radius = radius, require_target_line_of_sight = requiresLos, required_target_status_at_command_start = status, require_active_command = active, damage_type_mode = mode, damage_type = damageType, damage_tags = tags ?? Array.Empty<string>(), replacement_priority = priority, once_per_command_target = once, require_charge_opportunity = charge, dice = dice ?? Dice(new DiceExpressionTermImportModel { dice_count = 1, dice_sides = 6 }) };
    private static DealDamageActionPayloadImportModel Deal(string damageType = "fire", IReadOnlyList<string> tags = null, IReadOnlyList<string> bypassTags = null, IReadOnlyList<string> bypassTiers = null) => new()
    { target_selector = "target", damage_type = damageType, dice = Dice(new DiceExpressionTermImportModel { dice_count = 1, dice_sides = 6 }), damage_tags = tags ?? Array.Empty<string>(), mitigation_bypass_damage_tags = bypassTags ?? Array.Empty<string>(), mitigation_bypass_tiers = bypassTiers ?? Array.Empty<string>() };
    private static HealActionPayloadImportModel Heal(string target = "self", DiceExpressionImportModel dice = null, bool useDefaultDice = true, string attribute = "") => new()
    { target_selector = target, dice = dice ?? (useDefaultDice ? Dice(new DiceExpressionTermImportModel { dice_count = 1, dice_sides = 6 }) : null), attribute_modifier_id = attribute };
    private static DiceExpressionImportModel Dice(params DiceExpressionTermImportModel[] terms) => new() { terms = terms };
}
