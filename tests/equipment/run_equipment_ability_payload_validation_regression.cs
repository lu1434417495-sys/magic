using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_ability_payload_validation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => Run();

    private void Run()
    {
        try
        {
            TestAttackDefenseModifiers();
            TestApplyStatusPayloads();
            TestSummonPayloads();
            TestScheduledAreaPayloads();
            TestEdgeFeaturePayloads();
            TestDurabilityPayloads();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Equipment ability payload validation regression"));
    }

    private void TestAttackDefenseModifiers()
    {
        AssertValid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(ignored: new[] { "armor_ac_bonus" }), "payload.attack_defense.valid", errors),
            "A registered ignored AC component is accepted.");
        AssertValid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(multipliers: new EquipmentAcComponentMultiplierImportModel[]
            {
                null,
                AcMultiplier("shield_ac_bonus", 50, "min"),
            }), "payload.attack_defense.multiplier", errors),
            "A bounded multiplier is accepted and null optional entries are ignored.");

        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(modifierId: "", ignored: Array.Empty<string>()), "payload.attack_defense.id", errors),
            "EQA_ACTION_REQUIRED_FIELD_MISSING", "Missing modifier identity is rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(ignored: Array.Empty<string>()), "payload.attack_defense.adjustment", errors),
            "EQA_ACTION_REQUIRED_FIELD_MISSING", "A modifier without an AC adjustment is rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(ignored: new[] { "unknown_ac" }), "payload.attack_defense.ignored", errors),
            "EQA_ATTACK_DEFENSE_AC_COMPONENT_UNKNOWN", "Unknown ignored AC components are rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(multipliers: new[] { AcMultiplier("unknown_ac", 50, "min") }),
            "payload.attack_defense.multiplier_component", errors),
            "EQA_ATTACK_DEFENSE_AC_COMPONENT_UNKNOWN", "Unknown multiplied AC components are rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(ignored: new[] { "armor_ac_bonus" }, multipliers: new[] { AcMultiplier("armor_ac_bonus", 50, "min") }),
            "payload.attack_defense.conflict", errors),
            "EQA_ATTACK_DEFENSE_AC_COMPONENT_CONFLICT", "An AC component cannot be ignored and multiplied.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(multipliers: new[] { AcMultiplier("armor_ac_bonus", -1, "min") }),
            "payload.attack_defense.multiplier_low", errors),
            "EQA_ATTACK_DEFENSE_MULTIPLIER_INVALID", "Negative AC multipliers are rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(multipliers: new[] { AcMultiplier("armor_ac_bonus", 101, "min") }),
            "payload.attack_defense.multiplier_high", errors),
            "EQA_ATTACK_DEFENSE_MULTIPLIER_INVALID", "AC multipliers above 100 percent are rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(multipliers: new[] { AcMultiplier("armor_ac_bonus", 50, "max") }),
            "payload.attack_defense.stack", errors),
            "EQA_ATTACK_DEFENSE_STACK_MODE_UNSUPPORTED", "Unknown multiplier stack modes are rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(ignored: new[] { "armor_ac_bonus" }, itemTags: new[] { "heavy" }),
            "payload.attack_defense.filter", errors),
            "EQA_ACTION_REQUIRED_FIELD_MISSING", "Equipment filters require a selector.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(ignored: new[] { "armor_ac_bonus" }, equipmentSelector: "weapon"),
            "payload.attack_defense.selector", errors),
            "EQA_ATTACK_DEFENSE_TARGET_EQUIPMENT_SELECTOR_UNSUPPORTED", "Unknown equipment selectors are rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(ignored: new[] { "armor_ac_bonus" }, coverPolicy: "ignore"),
            "payload.attack_defense.cover", errors),
            "EQA_ATTACK_DEFENSE_COVER_POLICY_UNSUPPORTED", "Unknown cover policies are rejected.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateAttackDefenseModifierPayload(
            AttackDefense(ignored: new[] { "armor_ac_bonus" }, projectilePolicy: "ignore"),
            "payload.attack_defense.projectile", errors),
            "EQA_ATTACK_DEFENSE_PROJECTILE_POLICY_UNSUPPORTED", "Unknown projectile policies are rejected.");
    }

    private void TestApplyStatusPayloads()
    {
        AssertValid(errors => ValidateStatus(Status(), "payload.status.valid", errors),
            "A minimal declared status payload is accepted.");
        AssertValid(errors => ValidateStatus(Status(saveBonuses: new Dictionary<string, int> { ["poison"] = 2 }),
            "payload.status.save_bonus", errors), "A known bounded save-tag bonus is accepted.");

        AssertInvalid(errors => ValidateStatus(Status(target: ""), "payload.status.target", errors),
            "EQA_ACTION_REQUIRED_FIELD_MISSING", "Missing status target is rejected.");
        AssertInvalid(errors => ValidateStatus(Status(statusId: ""), "payload.status.id", errors),
            "EQA_ACTION_REQUIRED_FIELD_MISSING", "Missing status id is rejected.");
        AssertInvalid(errors => ValidateStatus(Status(saveBonuses: new Dictionary<string, int> { ["unknown"] = 1 }),
            "payload.status.save_tag", errors), "EQA_STATUS_SAVE_BONUS_BY_TAG_INVALID", "Unknown save tags are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(saveBonuses: new Dictionary<string, int> { ["poison"] = 0 }),
            "payload.status.save_bonus_low", errors), "EQA_STATUS_SAVE_BONUS_BY_TAG_INVALID", "Zero save bonuses are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(saveBonuses: new Dictionary<string, int> { ["poison"] = 3 }),
            "payload.status.save_bonus_high", errors), "EQA_STATUS_SAVE_BONUS_BY_TAG_INVALID", "Oversized save bonuses are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(damageTag: "unknown"), "payload.status.damage_tag", errors),
            "EQA_REFERENCE_UNKNOWN_DAMAGE_TYPE", "Unknown status mitigation damage tags are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(damageTags: new[] { "unknown" }), "payload.status.damage_tags", errors),
            "EQA_REFERENCE_UNKNOWN_DAMAGE_TYPE", "Unknown mitigation damage tag arrays are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(mitigationTier: "quarter", damageTag: "fire"),
            "payload.status.tier", errors), "EQA_STATUS_MITIGATION_TIER_INVALID", "Unknown mitigation tiers are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(mitigationTier: "immune"), "payload.status.tier_tag", errors),
            "EQA_STATUS_MITIGATION_DAMAGE_TAG_REQUIRED", "Mitigation tiers require a damage tag.");
        AssertInvalid(errors => ValidateStatus(Status(minPenaltyStacks: 0), "payload.status.penalty_stacks", errors),
            "EQA_STATUS_SOURCE_BOUND_MIN_STACKS_INVALID", "Source-bound penalties require a positive stack threshold.");
        AssertInvalid(errors => ValidateStatus(Status(minIncomingBonusStacks: 0), "payload.status.bonus_stacks", errors),
            "EQA_STATUS_SOURCE_BOUND_MIN_STACKS_INVALID", "Source-bound incoming bonuses require a positive stack threshold.");
        AssertInvalid(errors => ValidateStatus(Status(healMultiplier: -1), "payload.status.heal_low", errors),
            "EQA_STATUS_HEAL_MULTIPLIER_INVALID", "Negative heal multipliers are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(healMultiplier: 101), "payload.status.heal_high", errors),
            "EQA_STATUS_HEAL_MULTIPLIER_INVALID", "Heal multipliers above 100 are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(attackBonus: -1), "payload.status.attack_bonus", errors),
            "EQA_STATUS_BONUS_INVALID", "Negative attack bonuses are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(saveBonus: -1), "payload.status.save_bonus_negative", errors),
            "EQA_STATUS_BONUS_INVALID", "Negative save bonuses are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(armorClassPerStack: -1), "payload.status.ac", errors),
            "EQA_STATUS_ARMOR_CLASS_BONUS_INVALID", "Negative per-stack AC is rejected.");
        AssertInvalid(errors => ValidateStatus(Status(saveDcMode: "unknown"), "payload.status.dc_mode", errors),
            "EQA_STATUS_SAVE_DC_INVALID", "Unknown save DC modes are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(saveDcMode: "caster_spell", saveDcSourceAbility: "unknown"),
            "payload.status.dc_source", errors), "EQA_STATUS_SAVE_DC_INVALID", "Caster DC requires a known source ability.");
        AssertInvalid(errors => ValidateStatus(Status(saveDcSourceAbility: "willpower"), "payload.status.static_source", errors),
            "EQA_STATUS_SAVE_DC_INVALID", "Static DC cannot carry a source ability.");
        AssertInvalid(errors => ValidateStatus(Status(saveDcBonus: 1), "payload.status.static_bonus", errors),
            "EQA_STATUS_SAVE_DC_INVALID", "Static DC cannot carry a caster bonus.");
        AssertInvalid(errors => ValidateStatus(Status(saveDc: 12), "payload.status.save_gate", errors),
            "EQA_ACTION_REQUIRED_FIELD_MISSING", "A positive save DC requires ability and tag.");
        AssertInvalid(errors => ValidateStatus(Status(tickInterval: -1), "payload.status.tick", errors),
            "EQA_STATUS_TICK_INVALID", "Negative tick intervals are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(timelineCount: -1), "payload.status.timeline_count", errors),
            "EQA_STATUS_TIMELINE_DAMAGE_DICE_INVALID", "Negative timeline dice count is rejected.");
        AssertInvalid(errors => ValidateStatus(Status(timelineSides: -1), "payload.status.timeline_sides", errors),
            "EQA_STATUS_TIMELINE_DAMAGE_DICE_INVALID", "Negative timeline dice sides are rejected.");
        AssertInvalid(errors => ValidateStatus(Status(timelineFlat: -1), "payload.status.timeline_flat", errors),
            "EQA_STATUS_TIMELINE_DAMAGE_DICE_INVALID", "Negative timeline flat damage is rejected.");
        AssertInvalid(errors => ValidateStatus(Status(timelineCount: 1, timelineSides: 4), "payload.status.timeline_tick", errors),
            "EQA_STATUS_TICK_INVALID", "Timeline damage requires a positive tick interval.");
        AssertInvalid(errors => ValidateStatus(Status(tickInterval: 5, timelineSides: 4), "payload.status.timeline_pair", errors),
            "EQA_STATUS_TIMELINE_DAMAGE_DICE_INVALID", "Timeline damage requires both count and sides.");
    }

    private void TestSummonPayloads()
    {
        AssertValid(errors => EquipmentAbilityPayloadValidators.ValidateSummonUnitsPayload(
            Summon(), Context(), "payload.summon.valid", errors), "A minimal bounded summon is accepted.");
        AssertInvalid(errors => EquipmentAbilityPayloadValidators.ValidateSummonUnitsPayload(
            null, Context(), "payload.summon.null", errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Null summon payloads are rejected.");
        AssertInvalid(errors => ValidateSummon(Summon(stateKey: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Summons require state keys.");
        AssertInvalid(errors => ValidateSummon(Summon(useDefaultCountDice: false), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Summons require count dice.");
        AssertInvalid(errors => ValidateSummon(Summon(countDice: Dice()), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Summons require at least one count term.");
        AssertInvalid(errors => ValidateSummon(Summon(maxLiving: 0), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Summons require a positive living cap.");
        AssertInvalid(errors => ValidateSummon(Summon(displayName: " "), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Summons require a display name.");
        AssertInvalid(errors => ValidateSummon(Summon(hpMax: 0), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Summons require positive HP.");
        AssertInvalid(errors => ValidateSummon(Summon(armorClass: 0), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Summons require positive armor class.");
        AssertInvalid(errors => ValidateSummon(Summon(spawnRadius: -1), errors), "EQA_SUMMON_SPAWN_RADIUS_INVALID", "Negative spawn radius is rejected.");
        AssertInvalid(errors => ValidateSummon(Summon(cognition: "unknown"), errors), "EQA_SUMMON_COGNITION_INVALID", "Unknown cognition is rejected.");
        AssertInvalid(errors => ValidateSummon(Summon(skills: new[] { "" }), errors), "EQA_SUMMON_KNOWN_SKILL_ID_EMPTY", "Empty summon skill ids are rejected.");
        AssertInvalid(errors => ValidateSummon(Summon(skills: new[] { "skill.missing" }), errors), "EQA_REFERENCE_UNKNOWN_SKILL", "Unknown summon skills are rejected.");
        AssertValid(errors => ValidateSummon(Summon(naturalProfile: "claw", naturalTag: "physical_slash",
            naturalRange: 1, naturalDice: Dice(Term(1, 6)), naturalFamily: "natural"), errors),
            "A complete natural weapon is accepted.");
        AssertInvalid(errors => ValidateSummon(Summon(naturalFamily: "natural"), errors),
            "EQA_SUMMON_NATURAL_WEAPON_INVALID", "Partial natural weapons are rejected.");
        AssertInvalid(errors => ValidateSummon(Summon(naturalProfile: "claw", naturalTag: "unknown", naturalRange: 1,
            naturalDice: Dice(Term(1, 6)), naturalFamily: "natural"), errors),
            "EQA_REFERENCE_UNKNOWN_DAMAGE_TYPE", "Unknown natural weapon damage tags are rejected.");
        AssertInvalid(errors => ValidateSummon(Summon(countDice: Dice((DiceExpressionTermImportModel)null)), errors),
            "EQA_DICE_INVALID", "Null count-dice terms are rejected.");
        AssertInvalid(errors => ValidateSummon(Summon(countDice: Dice(Term(0, 1))), errors),
            "EQA_DICE_INVALID", "Nonpositive count dice are rejected.");
        AssertInvalid(errors => ValidateSummon(Summon(countDice: Dice(Term(1, 0))), errors),
            "EQA_DICE_INVALID", "Nonpositive count die sides are rejected.");
    }

    private void TestScheduledAreaPayloads()
    {
        AssertValid(errors => ValidateSchedule(Schedule(), errors), "A minimal scheduled area is accepted.");
        AssertInvalid(errors => ValidateSchedule(Schedule(anchor: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Scheduled areas require anchors.");
        AssertInvalid(errors => ValidateSchedule(Schedule(delay: 0), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Scheduled areas require positive delay.");
        AssertInvalid(errors => ValidateSchedule(Schedule(terrainId: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Scheduled areas require terrain ids.");
        AssertInvalid(errors => ValidateSchedule(Schedule(pattern: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Scheduled areas require patterns.");
        AssertInvalid(errors => ValidateSchedule(Schedule(lifetime: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Scheduled areas require lifetime policy.");
        AssertInvalid(errors => ValidateSchedule(Schedule(effectType: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Scheduled areas require effect type.");
        AssertInvalid(errors => ValidateSchedule(Schedule(delay: 6), errors), "EQA_TU_GRANULARITY_INVALID", "Scheduled delay must use TU granularity.");
        AssertInvalid(errors => ValidateSchedule(Schedule(areaValue: -1), errors), "EQA_AREA_VALUE_INVALID", "Negative scheduled area size is rejected.");
        AssertInvalid(errors => ValidateSchedule(Schedule(team: "unknown"), errors), "EQA_TARGET_TEAM_FILTER_INVALID", "Unknown scheduled target teams are rejected.");

        AssertValid(errors => ValidateSchedule(Schedule(contactStatus: "status.test", contactDuration: 10,
            contactSaveDc: 12, contactSaveAbility: "constitution", contactSaveTag: "poison",
            contactTick: 5, timelineCount: 1, timelineSides: 4), errors),
            "A complete contact status is accepted.");
        AssertInvalid(errors => ValidateSchedule(Schedule(contactStatus: "status.test"), errors),
            "EQA_ACTION_REQUIRED_FIELD_MISSING", "Contact status requires positive duration.");
        AssertInvalid(errors => ValidateSchedule(Schedule(contactStatus: "status.test", contactDuration: 10, contactSaveDc: 12), errors),
            "EQA_ACTION_REQUIRED_FIELD_MISSING", "Contact save gates require ability and tag.");
        AssertInvalid(errors => ValidateSchedule(Schedule(contactStatus: "status.test", contactDuration: 10, contactTick: -1), errors),
            "EQA_STATUS_TICK_INVALID", "Negative contact ticks are rejected.");
        AssertInvalid(errors => ValidateSchedule(Schedule(contactStatus: "status.test", contactDuration: 10, contactTick: 6), errors),
            "EQA_TU_GRANULARITY_INVALID", "Contact ticks must use TU granularity.");
        AssertInvalid(errors => ValidateSchedule(Schedule(contactStatus: "status.test", contactDuration: 10, timelineCount: -1), errors),
            "EQA_STATUS_TIMELINE_DAMAGE_DICE_INVALID", "Negative contact dice are rejected.");
        AssertInvalid(errors => ValidateSchedule(Schedule(contactStatus: "status.test", contactDuration: 10, timelineFlat: 1), errors),
            "EQA_STATUS_TICK_INVALID", "Contact timeline damage requires a tick.");
        AssertInvalid(errors => ValidateSchedule(Schedule(contactStatus: "status.test", contactDuration: 10,
            contactTick: 5, timelineSides: 4), errors),
            "EQA_STATUS_TIMELINE_DAMAGE_DICE_INVALID", "Contact timeline damage requires count and sides.");
    }

    private void TestEdgeFeaturePayloads()
    {
        AssertValid(errors => ValidateEdge(Edge(), errors), "A complete temporary edge is accepted.");
        AssertValid(errors => ValidateEdge(Edge(from: "owner", to: "attack_target"), errors), "Owner-to-attack-target selectors are accepted.");
        AssertValid(errors => ValidateEdge(Edge(from: "attacker"), errors), "Attacker source selectors are accepted.");
        AssertValid(errors => ValidateEdge(Edge(from: "source_attacker"), errors), "Source-attacker selectors are accepted.");
        AssertInvalid(errors => ValidateEdge(Edge(from: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Edges require from selectors.");
        AssertInvalid(errors => ValidateEdge(Edge(to: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Edges require to selectors.");
        AssertInvalid(errors => ValidateEdge(Edge(duration: 0), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Edges require positive duration.");
        AssertInvalid(errors => ValidateEdge(Edge(feature: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Edges require feature kinds.");
        AssertInvalid(errors => ValidateEdge(Edge(render: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Edges require render kinds.");
        AssertInvalid(errors => ValidateEdge(Edge(interaction: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Edges require interaction kinds.");
        AssertInvalid(errors => ValidateEdge(Edge(stateTag: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Edges require state tags.");
        AssertInvalid(errors => ValidateEdge(Edge(duration: 6), errors), "EQA_TU_GRANULARITY_INVALID", "Edge duration must use TU granularity.");
        AssertInvalid(errors => ValidateEdge(Edge(maxEdges: -1), errors), "EQA_ACTION_INVALID_VALUE", "Negative active-edge limits are rejected.");
        AssertInvalid(errors => ValidateEdge(Edge(renderLayers: -1), errors), "EQA_ACTION_INVALID_VALUE", "Negative render layers are rejected.");
        AssertInvalid(errors => ValidateEdge(Edge(blocksLos: true), errors), "EQA_ACTION_INVALID_VALUE", "Unsupported LOS blocking is rejected.");
        AssertInvalid(errors => ValidateEdge(Edge(from: "target"), errors), "EQA_ACTION_INVALID_VALUE", "Target cannot be an edge source selector.");
        AssertInvalid(errors => ValidateEdge(Edge(to: "defender"), errors), "EQA_ACTION_INVALID_VALUE", "Unknown edge target selectors are rejected.");
        AssertInvalid(errors => ValidateEdge(Edge(feature: "unknown"), errors), "EQA_ACTION_INVALID_VALUE", "Unknown edge feature kinds are rejected.");
        AssertInvalid(errors => ValidateEdge(Edge(render: "unknown"), errors), "EQA_ACTION_INVALID_VALUE", "Unknown edge render kinds are rejected.");
        AssertInvalid(errors => ValidateEdge(Edge(interaction: "unknown"), errors), "EQA_ACTION_INVALID_VALUE", "Unknown edge interaction kinds are rejected.");
    }

    private void TestDurabilityPayloads()
    {
        AssertValid(errors => ValidateDurability(Durability(), errors), "A bounded durability payload is accepted.");
        AssertValid(errors => ValidateDurability(Durability(rarity: 0), errors), "A registered concrete rarity is accepted.");
        AssertInvalid(errors => ValidateDurability(Durability(target: ""), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Durability damage requires a target.");
        AssertInvalid(errors => ValidateDurability(Durability(loss: 0), errors), "EQA_ACTION_REQUIRED_FIELD_MISSING", "Durability loss must be positive.");
        AssertInvalid(errors => ValidateDurability(Durability(maxItems: 2), errors),
            "EQA_DURABILITY_MAX_DAMAGED_ITEMS_UNSUPPORTED", "Only one damaged item is supported.");
        AssertInvalid(errors => ValidateDurability(Durability(rarity: -2), errors),
            "EQA_DURABILITY_TARGET_RARITY_INVALID", "Rarity below the any-rarity sentinel is rejected.");
        AssertInvalid(errors => ValidateDurability(Durability(rarity: 999), errors),
            "EQA_DURABILITY_TARGET_RARITY_INVALID", "Unknown rarity tiers are rejected.");
        AssertInvalid(errors => ValidateDurability(Durability(slots: new[] { "unknown" }), errors),
            "EQA_REFERENCE_UNKNOWN_SLOT", "Unknown durability slots are rejected.");
        AssertValid(errors => ValidateDurability(Durability(weights: null), errors), "Omitted slot weights are accepted.");
        AssertInvalid(errors => ValidateDurability(Durability(weights: new EquipmentSlotWeightImportModel[] { null }), errors),
            "EQA_SLOT_WEIGHT_INVALID", "Null slot weights are rejected.");
        AssertInvalid(errors => ValidateDurability(Durability(weights: new[] { SlotWeight("", 1) }), errors),
            "EQA_SLOT_WEIGHT_INVALID", "Slot weights require ids.");
        AssertInvalid(errors => ValidateDurability(Durability(weights: new[] { SlotWeight("head", 0) }), errors),
            "EQA_SLOT_WEIGHT_INVALID", "Slot weights must be positive.");
        AssertInvalid(errors => ValidateDurability(Durability(weights: new[] { SlotWeight("head", 1), SlotWeight("head", 2) }), errors),
            "EQA_SLOT_WEIGHT_DUPLICATE", "Duplicate weighted slots are rejected.");
        AssertInvalid(errors => ValidateDurability(Durability(weights: new[] { SlotWeight("unknown", 1) }), errors),
            "EQA_REFERENCE_UNKNOWN_SLOT", "Unknown weighted slots are rejected.");
    }

    private void ValidateStatus(ApplyStatusActionPayloadImportModel payload, string path, List<string> errors) =>
        EquipmentAbilityPayloadValidators.ValidateApplyStatusPayload(payload, Context(), path, errors);

    private void ValidateSummon(SummonUnitsActionPayloadImportModel payload, List<string> errors) =>
        EquipmentAbilityPayloadValidators.ValidateSummonUnitsPayload(payload, Context(), "payload.summon", errors);

    private void ValidateSchedule(ScheduleAreaEffectActionPayloadImportModel payload, List<string> errors) =>
        EquipmentAbilityPayloadValidators.ValidateScheduleAreaEffectPayload(payload, Context(), "payload.schedule", errors);

    private static void ValidateEdge(ApplyEdgeFeatureActionPayloadImportModel payload, List<string> errors) =>
        EquipmentAbilityPayloadValidators.ValidateApplyEdgeFeaturePayload(payload, "payload.edge", errors);

    private void ValidateDurability(EquipmentDurabilityDamageActionPayloadImportModel payload, List<string> errors) =>
        EquipmentAbilityPayloadValidators.ValidateDurabilityPayload(payload, Context(), "payload.durability", errors);

    private void AssertValid(Action<List<string>> validate, string message)
    {
        var errors = new List<string>();
        validate(errors);
        _test.Eq(errors.Count, 0, $"{message} errors={string.Join(" | ", errors)}");
    }

    private void AssertInvalid(Action<List<string>> validate, string code, string message)
    {
        var errors = new List<string>();
        validate(errors);
        _test.True(errors.Any(error => error.StartsWith(code + " ", StringComparison.Ordinal)),
            $"{message} expected={code} errors={string.Join(" | ", errors)}");
    }

    private static EquipmentAbilityContentValidationContext Context() => new()
    {
        KnownTraitIds = new HashSet<StringName> { "trait.test" },
        KnownStatusIds = new HashSet<StringName> { "status.test" },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
        WindupSkillIds = new HashSet<StringName>(),
    };

    private static EquipmentAttackDefenseModifierImportModel AttackDefense(
        string modifierId = "modifier.test",
        IReadOnlyList<string> ignored = null,
        IReadOnlyList<EquipmentAcComponentMultiplierImportModel> multipliers = null,
        string equipmentSelector = "",
        IReadOnlyList<string> itemTags = null,
        string coverPolicy = "",
        string projectilePolicy = "") => new()
    {
        modifier_id = modifierId,
        ignored_ac_components = ignored ?? Array.Empty<string>(),
        ac_component_multipliers = multipliers ?? Array.Empty<EquipmentAcComponentMultiplierImportModel>(),
        required_target_equipment_selector = equipmentSelector,
        required_target_item_tags = itemTags ?? Array.Empty<string>(),
        cover_policy = coverPolicy,
        projectile_obstacle_policy = projectilePolicy,
    };

    private static EquipmentAcComponentMultiplierImportModel AcMultiplier(string id, int percent, string mode) => new()
    {
        ac_component_id = id,
        multiplier_percent = percent,
        stack_mode = mode,
    };

    private static ApplyStatusActionPayloadImportModel Status(
        string target = "self", string statusId = "status.test",
        IReadOnlyDictionary<string, int> saveBonuses = null,
        string damageTag = "", IReadOnlyList<string> damageTags = null, string mitigationTier = "",
        int minPenaltyStacks = 1, int minIncomingBonusStacks = 1, int healMultiplier = 0,
        int attackBonus = 0, int saveBonus = 0, int armorClassPerStack = 0,
        string saveDcMode = "static", string saveDcSourceAbility = "", int saveDcBonus = 0,
        int saveDc = 0, int tickInterval = 0, int timelineCount = 0, int timelineSides = 0, int timelineFlat = 0) => new()
    {
        target_selector = target,
        status_id = statusId,
        save_bonus_by_tag = saveBonuses ?? new Dictionary<string, int>(),
        damage_tag = damageTag,
        damage_tags = damageTags ?? Array.Empty<string>(),
        mitigation_tier = mitigationTier,
        source_bound_attack_roll_penalty_min_stacks = minPenaltyStacks,
        source_bound_incoming_attack_roll_bonus_min_stacks = minIncomingBonusStacks,
        heal_multiplier_percent = healMultiplier,
        attack_roll_bonus = attackBonus,
        save_bonus = saveBonus,
        armor_class_bonus_per_stack = armorClassPerStack,
        save_dc_mode = saveDcMode,
        save_dc_source_ability = saveDcSourceAbility,
        save_dc_bonus = saveDcBonus,
        save_dc = saveDc,
        tick_interval_tu = tickInterval,
        timeline_damage_dice_count = timelineCount,
        timeline_damage_dice_sides = timelineSides,
        timeline_damage_flat_bonus = timelineFlat,
    };

    private static SummonUnitsActionPayloadImportModel Summon(
        string stateKey = "summon.test", DiceExpressionImportModel countDice = null, bool useDefaultCountDice = true, int maxLiving = 1,
        string displayName = "Test summon", int hpMax = 10, int armorClass = 10, int spawnRadius = 0,
        string cognition = "mindless", IReadOnlyList<string> skills = null,
        string naturalProfile = "", string naturalTag = "", int naturalRange = 0,
        DiceExpressionImportModel naturalDice = null, string naturalFamily = "") => new()
    {
        state_key = stateKey,
        count_dice = countDice ?? (useDefaultCountDice ? Dice(Term(1, 1)) : null),
        max_living_units = maxLiving,
        unit_display_name = displayName,
        hp_max = hpMax,
        armor_class = armorClass,
        spawn_radius = spawnRadius,
        cognition_kind = cognition,
        known_active_skill_ids = skills ?? Array.Empty<string>(),
        natural_weapon_profile_type_id = naturalProfile,
        natural_weapon_damage_tag = naturalTag,
        natural_weapon_attack_range = naturalRange,
        natural_weapon_damage_dice = naturalDice,
        natural_weapon_family = naturalFamily,
    };

    private static DiceExpressionImportModel Dice(params DiceExpressionTermImportModel[] terms) => new()
    {
        terms = terms ?? Array.Empty<DiceExpressionTermImportModel>(),
    };

    private static DiceExpressionTermImportModel Term(int count, int sides) => new()
    {
        dice_count = count,
        dice_sides = sides,
    };

    private static ScheduleAreaEffectActionPayloadImportModel Schedule(
        string anchor = "target", int delay = 5, string terrainId = "terrain.test", string pattern = "diamond",
        int areaValue = 1, string lifetime = "battle", string effectType = "none", string team = "any",
        string contactStatus = "", int contactDuration = 0,
        int contactSaveDc = 0, string contactSaveAbility = "", string contactSaveTag = "",
        int contactTick = 0, int timelineCount = 0, int timelineSides = 0, int timelineFlat = 0) => new()
    {
        anchor_selector = anchor,
        delay_tu = delay,
        terrain_effect_id = terrainId,
        area_pattern = pattern,
        area_value = areaValue,
        lifetime_policy = lifetime,
        effect_type = effectType,
        target_team_filter = team,
        contact_status_id = contactStatus,
        contact_status_duration_tu = contactDuration,
        contact_save_dc = contactSaveDc,
        contact_save_ability = contactSaveAbility,
        contact_save_tag = contactSaveTag,
        contact_tick_interval_tu = contactTick,
        contact_timeline_damage_dice_count = timelineCount,
        contact_timeline_damage_dice_sides = timelineSides,
        contact_timeline_damage_flat_bonus = timelineFlat,
    };

    private static ApplyEdgeFeatureActionPayloadImportModel Edge(
        string from = "source", string to = "target", int duration = 5, int maxEdges = 1,
        string feature = "wall", string render = "wall", int renderLayers = 1,
        bool blocksLos = false, string interaction = "none", string stateTag = "edge.test") => new()
    {
        from_selector = from,
        to_selector = to,
        duration_tu = duration,
        max_active_edges = maxEdges,
        feature_kind = feature,
        render_kind = render,
        render_layers = renderLayers,
        blocks_los = blocksLos,
        interaction_kind = interaction,
        state_tag = stateTag,
    };

    private static EquipmentDurabilityDamageActionPayloadImportModel Durability(
        string target = "target", int loss = 1, int maxItems = 1, int rarity = -1,
        IReadOnlyList<string> slots = null, IReadOnlyList<EquipmentSlotWeightImportModel> weights = null) => new()
    {
        target_selector = target,
        durability_loss = loss,
        max_damaged_items = maxItems,
        max_target_rarity = rarity,
        target_slots = slots ?? new[] { "head" },
        slot_weights = weights,
    };

    private static EquipmentSlotWeightImportModel SlotWeight(string id, int weight) => new()
    {
        slot_id = id,
        weight = weight,
    };
}
