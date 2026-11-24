#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAbilityContentPackJsonDto
{
    [JsonPropertyName("pack_id")]
    [JsonRequired]
    public string PackId { get; init; } = "";

    [JsonPropertyName("schema_version")]
    [JsonRequired]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("load_order")]
    [JsonRequired]
    public int LoadOrder { get; init; }

    [JsonPropertyName("dependencies")]
    public IReadOnlyList<string> Dependencies { get; set; } = Array.Empty<string>();

    [JsonPropertyName("bindings")]
    [JsonRequired]
    public IReadOnlyList<EquipmentAbilityBindingJsonDto> Bindings { get; init; } = Array.Empty<EquipmentAbilityBindingJsonDto>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAbilityBindingJsonDto
{
    [JsonPropertyName("battle_resource_profiles")]
    public IReadOnlyList<EquipmentBattleResourceProfileJsonDto> BattleResourceProfiles { get; set; } = Array.Empty<EquipmentBattleResourceProfileJsonDto>();
    [JsonPropertyName("normal_weapon_hit_bonuses")]
    public IReadOnlyList<EquipmentNormalWeaponHitBonusJsonDto> NormalWeaponHitBonuses { get; set; } = Array.Empty<EquipmentNormalWeaponHitBonusJsonDto>();
    [JsonPropertyName("movement_attack_profiles")]
    public IReadOnlyList<EquipmentMovementAttackProfileJsonDto> MovementAttackProfiles { get; init; } = Array.Empty<EquipmentMovementAttackProfileJsonDto>();
    [JsonPropertyName("hunt_profiles")]
    public IReadOnlyList<EquipmentHuntProfileJsonDto> HuntProfiles { get; init; } = Array.Empty<EquipmentHuntProfileJsonDto>();
    [JsonPropertyName("illumination_auras")]
    public IReadOnlyList<EquipmentIlluminationAuraJsonDto> IlluminationAuras { get; set; } = Array.Empty<EquipmentIlluminationAuraJsonDto>();
    [JsonPropertyName("retaliations")]
    public IReadOnlyList<EquipmentRetaliationJsonDto> Retaliations { get; init; } = Array.Empty<EquipmentRetaliationJsonDto>();
    [JsonPropertyName("attack_attempt_retaliations")]
    public IReadOnlyList<EquipmentAttackAttemptRetaliationJsonDto> AttackAttemptRetaliations { get; init; } = Array.Empty<EquipmentAttackAttemptRetaliationJsonDto>();
    [JsonPropertyName("immunity_recoveries")]
    public IReadOnlyList<EquipmentImmunityRecoveryJsonDto> ImmunityRecoveries { get; init; } = Array.Empty<EquipmentImmunityRecoveryJsonDto>();
    [JsonPropertyName("healing_areas")]
    public IReadOnlyList<EquipmentHealingAreaJsonDto> HealingAreas { get; init; } = Array.Empty<EquipmentHealingAreaJsonDto>();
    [JsonPropertyName("stationary_healing")]
    public IReadOnlyList<EquipmentStationaryHealingJsonDto> StationaryHealing { get; init; } = Array.Empty<EquipmentStationaryHealingJsonDto>();
    [JsonPropertyName("moving_areas")]
    public IReadOnlyList<EquipmentMovingAreaJsonDto> MovingAreas { get; init; } = Array.Empty<EquipmentMovingAreaJsonDto>();
    [JsonPropertyName("spatial_profiles")]
    public IReadOnlyList<EquipmentSpatialProfileJsonDto> SpatialProfiles { get; init; } = Array.Empty<EquipmentSpatialProfileJsonDto>();
    [JsonPropertyName("granted_resource_recoveries")]
    public IReadOnlyList<EquipmentGrantedResourceRecoveryJsonDto> GrantedResourceRecoveries { get; init; } = Array.Empty<EquipmentGrantedResourceRecoveryJsonDto>();
    [JsonPropertyName("temporary_skill_profiles")]
    public IReadOnlyList<EquipmentTemporarySkillProfileJsonDto> TemporarySkillProfiles { get; init; } = Array.Empty<EquipmentTemporarySkillProfileJsonDto>();
    [JsonPropertyName("mind_read_profiles")]
    public IReadOnlyList<EquipmentMindReadProfileJsonDto> MindReadProfiles { get; init; } = Array.Empty<EquipmentMindReadProfileJsonDto>();
    [JsonPropertyName("spell_absorption_profiles")]
    public IReadOnlyList<EquipmentSpellAbsorptionProfileJsonDto> SpellAbsorptionProfiles { get; init; } = Array.Empty<EquipmentSpellAbsorptionProfileJsonDto>();
    [JsonPropertyName("predetermined_roll_profiles")]
    public IReadOnlyList<EquipmentPredeterminedRollProfileJsonDto> PredeterminedRollProfiles { get; init; } =
        Array.Empty<EquipmentPredeterminedRollProfileJsonDto>();
    [JsonPropertyName("binding_id")]
    [JsonRequired]
    public string BindingId { get; init; } = "";

    [JsonPropertyName("trait_id")]
    [JsonRequired]
    public string TraitId { get; init; } = "";

    [JsonPropertyName("override_mode")]
    [JsonRequired]
    public string OverrideMode { get; init; } = "";

    [JsonPropertyName("replaces_binding_id")]
    public string ReplacesBindingId { get; set; } = "";

    [JsonPropertyName("allowed_source_kinds")]
    public IReadOnlyList<string> AllowedSourceKinds { get; set; } = Array.Empty<string>();

    [JsonPropertyName("required_trait_categories")]
    [JsonRequired]
    public IReadOnlyList<string> RequiredTraitCategories { get; init; } = Array.Empty<string>();

    [JsonPropertyName("required_effective_trait_ids")]
    public IReadOnlyList<string> RequiredEffectiveTraitIds { get; set; } = Array.Empty<string>();

    [JsonPropertyName("excluded_effective_trait_ids")]
    public IReadOnlyList<string> ExcludedEffectiveTraitIds { get; init; } = Array.Empty<string>();

    [JsonPropertyName("required_item_tags")]
    public IReadOnlyList<string> RequiredItemTags { get; set; } = Array.Empty<string>();

    [JsonPropertyName("supported_equipment_type_ids")]
    public IReadOnlyList<string> SupportedEquipmentTypeIds { get; set; } = Array.Empty<string>();

    [JsonPropertyName("activation_status_id")]
    public string ActivationStatusId { get; set; } = "";

    [JsonPropertyName("charge_range_bonus")]
    public int ChargeRangeBonus { get; init; }

    [JsonPropertyName("charge_profiles")]
    public IReadOnlyList<EquipmentChargeProfileJsonDto> ChargeProfiles { get; set; } = Array.Empty<EquipmentChargeProfileJsonDto>();

    [JsonPropertyName("melee_bursts")]
    public IReadOnlyList<EquipmentMeleeBurstJsonDto> MeleeBursts { get; set; } = Array.Empty<EquipmentMeleeBurstJsonDto>();

    [JsonPropertyName("damage_resonances")]
    public IReadOnlyList<EquipmentDamageResonanceJsonDto> DamageResonances { get; set; } = Array.Empty<EquipmentDamageResonanceJsonDto>();

    [JsonPropertyName("stealth_profiles")]
    public IReadOnlyList<EquipmentStealthProfileJsonDto> StealthProfiles { get; init; } = Array.Empty<EquipmentStealthProfileJsonDto>();
    [JsonPropertyName("temporal_profiles")]
    public IReadOnlyList<EquipmentTemporalProfileJsonDto> TemporalProfiles { get; set; } = Array.Empty<EquipmentTemporalProfileJsonDto>();

    [JsonPropertyName("exploration_modifiers")]
    public IReadOnlyList<EquipmentExplorationModifierJsonDto> ExplorationModifiers { get; set; } = Array.Empty<EquipmentExplorationModifierJsonDto>();

    [JsonPropertyName("save_modifiers")]
    public IReadOnlyList<EquipmentSaveModifierJsonDto> SaveModifiers { get; set; } = Array.Empty<EquipmentSaveModifierJsonDto>();

    [JsonPropertyName("check_auras")]
    public IReadOnlyList<EquipmentCheckAuraJsonDto> CheckAuras { get; set; } = Array.Empty<EquipmentCheckAuraJsonDto>();

    [JsonPropertyName("temporary_hit_points")]
    public IReadOnlyList<EquipmentTemporaryHitPointJsonDto> TemporaryHitPoints { get; set; } = Array.Empty<EquipmentTemporaryHitPointJsonDto>();

    [JsonPropertyName("defense_profiles")]
    public IReadOnlyList<EquipmentDefenseProfileJsonDto> DefenseProfiles { get; set; } = Array.Empty<EquipmentDefenseProfileJsonDto>();

    [JsonPropertyName("state_schemas")]
    public IReadOnlyList<EquipmentAbilityStateSchemaJsonDto> StateSchemas { get; set; } = Array.Empty<EquipmentAbilityStateSchemaJsonDto>();

    [JsonPropertyName("reactions")]
    public IReadOnlyList<EquipmentAbilityReactionJsonDto> Reactions { get; set; } = Array.Empty<EquipmentAbilityReactionJsonDto>();

    [JsonPropertyName("fatal_intercepts")]
    public IReadOnlyList<EquipmentFatalInterceptJsonDto> FatalIntercepts { get; set; } = Array.Empty<EquipmentFatalInterceptJsonDto>();

    [JsonPropertyName("mitigation_auras")]
    public IReadOnlyList<EquipmentMitigationAuraJsonDto> MitigationAuras { get; set; } = Array.Empty<EquipmentMitigationAuraJsonDto>();

    [JsonPropertyName("rescue_relocations")]
    public IReadOnlyList<EquipmentRescueRelocationJsonDto> RescueRelocations { get; set; } = Array.Empty<EquipmentRescueRelocationJsonDto>();

    [JsonPropertyName("spell_modifiers")]
    public IReadOnlyList<EquipmentSpellModifierJsonDto> SpellModifiers { get; set; } = Array.Empty<EquipmentSpellModifierJsonDto>();

    [JsonPropertyName("ranged_modifiers")]
    public IReadOnlyList<EquipmentRangedModifierJsonDto> RangedModifiers { get; set; } = Array.Empty<EquipmentRangedModifierJsonDto>();

    [JsonPropertyName("environmental_modifiers")]
    public IReadOnlyList<EquipmentEnvironmentalModifierJsonDto> EnvironmentalModifiers { get; set; } = Array.Empty<EquipmentEnvironmentalModifierJsonDto>();

    [JsonPropertyName("incoming_damage_conversions")]
    public IReadOnlyList<EquipmentIncomingDamageConversionJsonDto> IncomingDamageConversions { get; set; } = Array.Empty<EquipmentIncomingDamageConversionJsonDto>();

    [JsonPropertyName("movement_cost_auras")]
    public IReadOnlyList<EquipmentMovementCostAuraJsonDto> MovementCostAuras { get; set; } = Array.Empty<EquipmentMovementCostAuraJsonDto>();

    [JsonPropertyName("ignored_terrain_move_cost_surcharges")]
    public IReadOnlyList<string> IgnoredTerrainMoveCostSurcharges { get; set; } = Array.Empty<string>();

    [JsonPropertyName("movement_trails")]
    public IReadOnlyList<EquipmentMovementTrailJsonDto> MovementTrails { get; set; } = Array.Empty<EquipmentMovementTrailJsonDto>();

    [JsonPropertyName("granted_actions")]
    public IReadOnlyList<EquipmentGrantedActionJsonDto> GrantedActions { get; set; } = Array.Empty<EquipmentGrantedActionJsonDto>();

    [JsonPropertyName("temporal_progress_modifiers")]
    public IReadOnlyList<EquipmentTemporalProgressModifierJsonDto> TemporalProgressModifiers { get; set; } = Array.Empty<EquipmentTemporalProgressModifierJsonDto>();

    [JsonPropertyName("cognition_ceiling_modifiers")]
    public IReadOnlyList<EquipmentCognitionCeilingModifierJsonDto> CognitionCeilingModifiers { get; set; } = Array.Empty<EquipmentCognitionCeilingModifierJsonDto>();

    [JsonPropertyName("weapon_profile_overlays")]
    public IReadOnlyList<EquipmentWeaponProfileOverlayJsonDto> WeaponProfileOverlays { get; set; } = Array.Empty<EquipmentWeaponProfileOverlayJsonDto>();

    [JsonPropertyName("world_effects")]
    public IReadOnlyList<EquipmentWorldEffectJsonDto> WorldEffects { get; set; } = Array.Empty<EquipmentWorldEffectJsonDto>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAbilityReactionJsonDto
{
    [JsonPropertyName("reaction_id")]
    [JsonRequired]
    public string ReactionId { get; init; } = "";

    [JsonPropertyName("trigger")]
    [JsonRequired]
    public string Trigger { get; init; } = "";

    [JsonPropertyName("timing")]
    [JsonRequired]
    public string Timing { get; init; } = "";

    [JsonPropertyName("priority")]
    [JsonRequired]
    public int Priority { get; init; }

    [JsonPropertyName("once_scope")]
    public string OnceScope { get; set; } = "";

    [JsonPropertyName("cooldown_tu")]
    public int CooldownTu { get; init; }

    [JsonPropertyName("radius")]
    public int Radius { get; init; }

    [JsonPropertyName("target_team_filter")]
    public string TargetTeamFilter { get; set; } = "";

    [JsonPropertyName("requires_player_confirmation")]
    public bool RequiresPlayerConfirmation { get; init; }

    [JsonPropertyName("condition_group")]
    public EquipmentAbilityConditionGroupJsonDto? ConditionGroup { get; init; }

    [JsonPropertyName("roll_gate")]
    public EquipmentRollGateJsonDto? RollGate { get; init; }

    [JsonPropertyName("outcome_table")]
    public EquipmentOutcomeTableJsonDto? OutcomeTable { get; init; }

    [JsonPropertyName("projected_effect_categories")]
    public IReadOnlyList<string> ProjectedEffectCategories { get; set; } = Array.Empty<string>();

    [JsonPropertyName("actions")]
    [JsonRequired]
    public IReadOnlyList<EquipmentAbilityActionJsonDto> Actions { get; init; } = Array.Empty<EquipmentAbilityActionJsonDto>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAbilityConditionGroupJsonDto
{
    [JsonPropertyName("mode")]
    [JsonRequired]
    public string Mode { get; init; } = "";

    [JsonPropertyName("negate")]
    public bool Negate { get; init; }

    [JsonPropertyName("conditions")]
    public IReadOnlyList<EquipmentAbilityConditionJsonDto> Conditions { get; set; } = Array.Empty<EquipmentAbilityConditionJsonDto>();

    [JsonPropertyName("groups")]
    public IReadOnlyList<EquipmentAbilityConditionGroupJsonDto> Groups { get; set; } = Array.Empty<EquipmentAbilityConditionGroupJsonDto>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[ContentJsonSchemaClosedKind(typeof(EquipmentAbilityConditionClosedKindSchemaSpec))]
internal sealed class EquipmentAbilityConditionJsonDto
{
    [JsonPropertyName("condition_id")]
    [JsonRequired]
    public string ConditionId { get; init; } = "";

    [JsonPropertyName("kind")]
    [JsonRequired]
    public string Kind { get; init; } = "";

    [JsonPropertyName("payload")]
    [JsonRequired]
    public object Payload { get; init; } = null!;

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class HasStatusConditionPayloadJsonDto
{
    [JsonPropertyName("subject")]
    [JsonRequired]
    public string Subject { get; init; } = "";

    [JsonPropertyName("status_id")]
    [JsonRequired]
    public string StatusId { get; init; } = "";

    [JsonPropertyName("require_source_binding_match")]
    public bool RequireSourceBindingMatch { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class CompareFactConditionPayloadJsonDto
{
    [JsonPropertyName("left")]
    [JsonRequired]
    public EquipmentAbilityFactQueryJsonDto Left { get; init; } = null!;

    [JsonPropertyName("compare")]
    [JsonRequired]
    public string Compare { get; init; } = "";

    [JsonPropertyName("right")]
    [JsonRequired]
    public EquipmentAbilityFactQueryJsonDto Right { get; init; } = null!;

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class HasEquipmentTagConditionPayloadJsonDto
{
    [JsonPropertyName("subject")]
    [JsonRequired]
    public string Subject { get; init; } = "";

    [JsonPropertyName("equipment_selector")]
    [JsonRequired]
    public string EquipmentSelector { get; init; } = "";

    [JsonPropertyName("all_tags")]
    public IReadOnlyList<string> AllTags { get; set; } = Array.Empty<string>();

    [JsonPropertyName("any_tags")]
    public IReadOnlyList<string> AnyTags { get; set; } = Array.Empty<string>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAbilityFactQueryJsonDto
{
    [JsonPropertyName("query_kind")]
    [JsonRequired]
    public string QueryKind { get; init; } = "";

    [JsonPropertyName("fact_id")]
    public string FactId { get; set; } = "";

    [JsonPropertyName("subject")]
    public string Subject { get; set; } = "";

    [JsonPropertyName("binding_id")]
    public string BindingId { get; set; } = "";

    [JsonPropertyName("state_key")]
    public string StateKey { get; set; } = "";

    [JsonPropertyName("status_id")]
    public string StatusId { get; set; } = "";

    [JsonPropertyName("require_source_unit_match")]
    public bool RequireSourceUnitMatch { get; init; }

    [JsonPropertyName("attribute_id")]
    public string AttributeId { get; set; } = "";

    [JsonPropertyName("aggregation")]
    public string Aggregation { get; set; } = "";

    [JsonPropertyName("value_kind")]
    [JsonRequired]
    public string ValueKind { get; init; } = "";

    [JsonPropertyName("bool_literal")]
    public bool BoolLiteral { get; init; }

    [JsonPropertyName("int_literal")]
    public int IntLiteral { get; init; }

    [JsonPropertyName("float_literal")]
    public float FloatLiteral { get; init; }

    [JsonPropertyName("string_name_literal")]
    public string StringNameLiteral { get; set; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class DiceExpressionJsonDto
{
    [JsonPropertyName("terms")]
    public IReadOnlyList<DiceExpressionTermJsonDto> Terms { get; set; } = Array.Empty<DiceExpressionTermJsonDto>();

    [JsonPropertyName("flat_bonus")]
    public int FlatBonus { get; init; }

    [JsonPropertyName("preview_policy")]
    public string PreviewPolicy { get; set; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class DiceExpressionTermJsonDto
{
    [JsonPropertyName("dice_count")]
    [JsonRequired]
    public int DiceCount { get; init; }

    [JsonPropertyName("dice_sides")]
    [JsonRequired]
    public int DiceSides { get; init; }

    [JsonPropertyName("count_bonus_fact")]
    public EquipmentAbilityFactQueryJsonDto? CountBonusFact { get; init; }

    [JsonPropertyName("count_bonus_multiplier")]
    public float CountBonusMultiplier { get; init; }

    [JsonPropertyName("max_dice_count")]
    public int MaxDiceCount { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[ContentJsonSchemaClosedKind(typeof(EquipmentAbilityActionClosedKindSchemaSpec))]
internal sealed class EquipmentAbilityActionJsonDto
{
    [JsonPropertyName("action_id")]
    [JsonRequired]
    public string ActionId { get; init; } = "";

    [JsonPropertyName("kind")]
    [JsonRequired]
    public string Kind { get; init; } = "";

    [JsonPropertyName("payload")]
    [JsonRequired]
    public object Payload { get; init; } = null!;

    [JsonPropertyName("condition_group")]
    public EquipmentAbilityConditionGroupJsonDto? ConditionGroup { get; init; }

    [JsonPropertyName("roll_gate")]
    public EquipmentRollGateJsonDto? RollGate { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class AddDamageDiceActionPayloadJsonDto
{
    [JsonPropertyName("target_radius")]
    public int TargetRadius { get; init; }
    [JsonPropertyName("require_target_line_of_sight")]
    public bool RequireTargetLineOfSight { get; init; }
    [JsonPropertyName("required_target_status_at_command_start")]
    public string RequiredTargetStatusAtCommandStart { get; set; } = "";
    [JsonPropertyName("require_active_command")]
    public bool RequireActiveCommand { get; init; }
    [JsonPropertyName("require_primary_attack_segment")]
    public bool RequirePrimaryAttackSegment { get; init; }
    [JsonPropertyName("damage_source_group")]
    public string DamageSourceGroup { get; init; } = "";

    [JsonPropertyName("ambush")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EquipmentAbilityAmbushJsonDto? Ambush { get; init; }

    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("dice")]
    [JsonRequired]
    public DiceExpressionJsonDto Dice { get; init; } = null!;

    [JsonPropertyName("damage_type")]
    public string DamageType { get; set; } = "";

    [JsonPropertyName("damage_type_mode")]
    public string DamageTypeMode { get; set; } = "explicit";

    [JsonPropertyName("require_weapon_damage")]
    public bool RequireWeaponDamage { get; init; }

    [JsonPropertyName("allow_equipment_triggered_skill")]
    public bool AllowEquipmentTriggeredSkill { get; init; }

    [JsonPropertyName("once_per_command_target")]
    public bool OncePerCommandTarget { get; init; }

    [JsonPropertyName("melee_only")]
    public bool MeleeOnly { get; init; }

    [JsonPropertyName("require_charge_opportunity")]
    public bool RequireChargeOpportunity { get; init; }

    [JsonPropertyName("subtract")]
    public bool Subtract { get; init; }

    [JsonPropertyName("replacement_group_id")]
    public string ReplacementGroupId { get; set; } = "";

    [JsonPropertyName("replacement_priority")]
    public int ReplacementPriority { get; init; }

    [JsonPropertyName("damage_tags")]
    public IReadOnlyList<string> DamageTags { get; set; } = Array.Empty<string>();

    [JsonPropertyName("mitigation_bypass_damage_tags")]
    public IReadOnlyList<string> MitigationBypassDamageTags { get; set; } = Array.Empty<string>();

    [JsonPropertyName("mitigation_bypass_tiers")]
    public IReadOnlyList<string> MitigationBypassTiers { get; set; } = Array.Empty<string>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ImmediateWeaponAttackActionPayloadJsonDto
{
    [JsonPropertyName("anchor_selector")]
    [JsonRequired]
    public string AnchorSelector { get; init; } = "";

    [JsonPropertyName("target_team_filter")]
    [JsonRequired]
    public string TargetTeamFilter { get; init; } = "";

    [JsonPropertyName("radius")]
    [JsonRequired]
    public int Radius { get; init; }

    [JsonPropertyName("max_attacks")]
    [JsonRequired]
    public int MaxAttacks { get; init; }

    [JsonPropertyName("skill_id")]
    [JsonRequired]
    public string SkillId { get; init; } = "";

    [JsonPropertyName("require_weapon_range")]
    [JsonRequired]
    public bool RequireWeaponRange { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class DealDamageActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("dice")]
    [JsonRequired]
    public DiceExpressionJsonDto Dice { get; init; } = null!;

    [JsonPropertyName("damage_type")]
    [JsonRequired]
    public string DamageType { get; init; } = "";

    [JsonPropertyName("damage_tags")]
    [JsonRequired]
    public IReadOnlyList<string> DamageTags { get; init; } = Array.Empty<string>();

    [JsonPropertyName("mitigation_bypass_damage_tags")]
    public IReadOnlyList<string> MitigationBypassDamageTags { get; set; } = Array.Empty<string>();

    [JsonPropertyName("mitigation_bypass_tiers")]
    public IReadOnlyList<string> MitigationBypassTiers { get; set; } = Array.Empty<string>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class HealActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("dice")]
    public DiceExpressionJsonDto Dice { get; init; } = null!;

    [JsonPropertyName("attribute_modifier_id")]
    public string AttributeModifierId { get; set; } = "";

    [JsonPropertyName("clamp_attribute_bonus_at_zero")]
    public bool ClampAttributeBonusAtZero { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class HealFromFactActionPayloadJsonDto
{
    [JsonPropertyName("cap_kind")]
    public string CapKind { get; init; } = "fixed_amount";
    [JsonPropertyName("max_hp_percent_basis_points")]
    public int MaxHpPercentBasisPoints { get; init; }
    [JsonPropertyName("minimum_cap")]
    public int MinimumCap { get; init; }

    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("amount_fact")]
    [JsonRequired]
    public EquipmentAbilityFactQueryJsonDto AmountFact { get; init; } = null!;

    [JsonPropertyName("multiplier_percent")]
    [JsonRequired]
    public int MultiplierPercent { get; init; }

    [JsonPropertyName("max_amount")]
    public int MaxAmount { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class AttackRollBonusActionPayloadJsonDto
{
    [JsonPropertyName("required_target_status_at_command_start")]
    public string RequiredTargetStatusAtCommandStart { get; set; } = "";
    [JsonPropertyName("require_active_command")]
    public bool RequireActiveCommand { get; init; }
    [JsonPropertyName("melee_only")]
    public bool MeleeOnly { get; init; }

    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("bonus")]
    public int Bonus { get; init; }

    [JsonPropertyName("attribute_modifier_id")]
    public string AttributeModifierId { get; set; } = "";

    [JsonPropertyName("stack_mode")]
    [JsonRequired]
    public string StackMode { get; init; } = "";

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";

    [JsonPropertyName("require_weapon_damage")]
    public bool RequireWeaponDamage { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class AttackRollAdvantageActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("mode")]
    [JsonRequired]
    public string Mode { get; init; } = "";

    [JsonPropertyName("stack_mode")]
    [JsonRequired]
    public string StackMode { get; init; } = "";

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class CriticalHitOverrideActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("require_weapon_damage")]
    [JsonRequired]
    public bool RequireWeaponDamage { get; init; }

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class DamageRollModeOverrideActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("roll_mode")]
    [JsonRequired]
    public string RollMode { get; init; } = "";

    [JsonPropertyName("stack_mode")]
    [JsonRequired]
    public string StackMode { get; init; } = "";

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class DamageReductionActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("amount")]
    [JsonRequired]
    public int Amount { get; init; }

    [JsonPropertyName("damage_tags")]
    [JsonRequired]
    public IReadOnlyList<string> DamageTags { get; init; } = Array.Empty<string>();

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class GrantMitigationTierActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("mitigation_tier")]
    [JsonRequired]
    public string MitigationTier { get; init; } = "";

    [JsonPropertyName("damage_tags")]
    [JsonRequired]
    public IReadOnlyList<string> DamageTags { get; init; } = Array.Empty<string>();

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class LootQuantityMultiplierActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("multiplier_percent")]
    [JsonRequired]
    public int MultiplierPercent { get; init; }

    [JsonPropertyName("affected_drop_kinds")]
    [JsonRequired]
    public IReadOnlyList<string> AffectedDropKinds { get; init; } = Array.Empty<string>();

    [JsonPropertyName("any_item_tags")]
    [JsonRequired]
    public IReadOnlyList<string> AnyItemTags { get; init; } = Array.Empty<string>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ApplyStatusActionPayloadJsonDto
{
    [JsonPropertyName("save_dc_mode")]
    public string SaveDcMode { get; set; } = "static";
    [JsonPropertyName("save_dc_source_ability")]
    public string SaveDcSourceAbility { get; set; } = "";
    [JsonPropertyName("save_dc_bonus")]
    public int SaveDcBonus { get; init; }

    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("status_id")]
    [JsonRequired]
    public string StatusId { get; init; } = "";

    [JsonPropertyName("duration_turns")]
    public int DurationTurns { get; init; }

    [JsonPropertyName("duration_tu")]
    [JsonRequired]
    public int DurationTu { get; init; }

    [JsonPropertyName("stack_delta")]
    [JsonRequired]
    public int StackDelta { get; init; }

    [JsonPropertyName("stack_behavior")]
    [JsonRequired]
    public string StackBehavior { get; init; } = "";

    [JsonPropertyName("stack_limit")]
    [JsonRequired]
    public int StackLimit { get; init; }

    [JsonPropertyName("display_label")]
    [JsonRequired]
    public string DisplayLabel { get; init; } = "";

    [JsonPropertyName("attack_roll_penalty")]
    public int AttackRollPenalty { get; init; }

    [JsonPropertyName("attack_roll_bonus")]
    public int AttackRollBonus { get; init; }
    [JsonPropertyName("save_bonus")]
    public int SaveBonus { get; init; }
    [JsonPropertyName("save_bonus_by_tag")]
    public Dictionary<string, int> SaveBonusByTag { get; init; } = new();
    [JsonPropertyName("armor_class_bonus_per_stack")]
    public int ArmorClassBonusPerStack { get; init; }

    [JsonPropertyName("source_bound_attack_roll_penalty")]
    public int SourceBoundAttackRollPenalty { get; init; }

    [JsonPropertyName("source_bound_attack_roll_penalty_min_stacks")]
    [JsonRequired]
    public int SourceBoundAttackRollPenaltyMinStacks { get; init; }

    [JsonPropertyName("source_bound_incoming_attack_roll_bonus_per_stack")]
    public int SourceBoundIncomingAttackRollBonusPerStack { get; init; }

    [JsonPropertyName("source_bound_incoming_attack_roll_bonus_min_stacks")]
    [JsonRequired]
    public int SourceBoundIncomingAttackRollBonusMinStacks { get; init; }

    [JsonPropertyName("override_heal_multiplier_percent")]
    public bool OverrideHealMultiplierPercent { get; init; }

    [JsonPropertyName("heal_multiplier_percent")]
    [JsonRequired]
    public int HealMultiplierPercent { get; init; }

    [JsonPropertyName("move_point_capacity_delta")]
    public int MovePointCapacityDelta { get; init; }

    [JsonPropertyName("forced_move_immune")]
    public bool ForcedMoveImmune { get; init; }

    [JsonPropertyName("damage_tag")]
    public string DamageTag { get; set; } = "";

    [JsonPropertyName("damage_tags")]
    public IReadOnlyList<string> DamageTags { get; set; } = Array.Empty<string>();

    [JsonPropertyName("mitigation_tier")]
    public string MitigationTier { get; set; } = "";

    [JsonPropertyName("counts_as_debuff_override")]
    [JsonRequired]
    public bool CountsAsDebuffOverride { get; init; }

    [JsonPropertyName("counts_as_debuff")]
    public bool CountsAsDebuff { get; init; }

    [JsonPropertyName("undispellable")]
    public bool Undispellable { get; init; }

    [JsonPropertyName("dispellable_magic")]
    public bool DispellableMagic { get; init; }

    [JsonPropertyName("dispellable_harmful_magic")]
    public bool DispellableHarmfulMagic { get; init; }

    [JsonPropertyName("dispellable_beneficial_magic")]
    public bool DispellableBeneficialMagic { get; init; }

    [JsonPropertyName("lock_counterattack")]
    public bool LockCounterattack { get; init; }

    [JsonPropertyName("lock_guard")]
    public bool LockGuard { get; init; }

    [JsonPropertyName("lock_dodge_bonus")]
    public bool LockDodgeBonus { get; init; }

    [JsonPropertyName("tick_interval_tu")]
    public int TickIntervalTu { get; init; }

    [JsonPropertyName("timeline_damage_dice_count")]
    public int TimelineDamageDiceCount { get; init; }

    [JsonPropertyName("timeline_damage_dice_sides")]
    public int TimelineDamageDiceSides { get; init; }

    [JsonPropertyName("timeline_damage_flat_bonus")]
    public int TimelineDamageFlatBonus { get; init; }

    [JsonPropertyName("save_dc")]
    public int SaveDc { get; init; }

    [JsonPropertyName("save_ability")]
    public string SaveAbility { get; set; } = "";

    [JsonPropertyName("save_tag")]
    public string SaveTag { get; set; } = "";

    [JsonPropertyName("apply_on_save_failure")]
    public bool ApplyOnSaveFailure { get; init; }

    [JsonPropertyName("remove_on_source_deactivated")]
    public bool RemoveOnSourceDeactivated { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ModifyActionPointsActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("mode")]
    [JsonRequired]
    public string Mode { get; init; } = "";

    [JsonPropertyName("amount")]
    [JsonRequired]
    public int Amount { get; init; }

    [JsonPropertyName("status_id")]
    [JsonRequired]
    public string StatusId { get; init; } = "";

    [JsonPropertyName("display_label")]
    [JsonRequired]
    public string DisplayLabel { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ModifyAbilityStateActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("binding_id")]
    public string BindingId { get; set; } = "";

    [JsonPropertyName("state_key")]
    [JsonRequired]
    public string StateKey { get; init; } = "";

    [JsonPropertyName("operation")]
    [JsonRequired]
    public string Operation { get; init; } = "";

    [JsonPropertyName("int_delta")]
    [JsonRequired]
    public int IntDelta { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class MarkTargetActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("state_key")]
    [JsonRequired]
    public string StateKey { get; init; } = "";

    [JsonPropertyName("stack_delta")]
    [JsonRequired]
    public int StackDelta { get; init; }

    [JsonPropertyName("remove_on_source_missing")]
    [JsonRequired]
    public bool RemoveOnSourceMissing { get; init; }

    [JsonPropertyName("remove_on_target_defeated")]
    [JsonRequired]
    public bool RemoveOnTargetDefeated { get; init; }

    [JsonPropertyName("unique_per_source")]
    [JsonRequired]
    public bool UniquePerSource { get; init; }

    [JsonPropertyName("mirror_status_id")]
    [JsonRequired]
    public string MirrorStatusId { get; init; } = "";

    [JsonPropertyName("mirror_status_duration_tu")]
    [JsonRequired]
    public int MirrorStatusDurationTu { get; init; }

    [JsonPropertyName("mirror_status_stack_behavior")]
    [JsonRequired]
    public string MirrorStatusStackBehavior { get; init; } = "";

    [JsonPropertyName("mirror_status_stack_limit")]
    [JsonRequired]
    public int MirrorStatusStackLimit { get; init; }

    [JsonPropertyName("mirror_status_display_label")]
    [JsonRequired]
    public string MirrorStatusDisplayLabel { get; init; } = "";

    [JsonPropertyName("mirror_status_heal_multiplier_percent")]
    public int? MirrorStatusHealMultiplierPercent { get; init; }

    [JsonPropertyName("clear_status_ids_on_replace")]
    [JsonRequired]
    public IReadOnlyList<string> ClearStatusIdsOnReplace { get; init; } = Array.Empty<string>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ClearStatusActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("status_id")]
    [JsonRequired]
    public string StatusId { get; init; } = "";

    [JsonPropertyName("mark_binding_id")]
    public string MarkBindingId { get; set; } = "";

    [JsonPropertyName("mark_state_key")]
    public string MarkStateKey { get; set; } = "";

    [JsonPropertyName("require_source_unit_match")]
    public bool RequireSourceUnitMatch { get; init; }

    [JsonPropertyName("clear_target_mark")]
    public bool ClearTargetMark { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class TriggerSkillActionPayloadJsonDto
{
    [JsonPropertyName("skill_id")]
    [JsonRequired]
    public string SkillId { get; init; } = "";

    [JsonPropertyName("skill_level")]
    [JsonRequired]
    public int SkillLevel { get; init; }

    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("merge_into_parent_result")]
    public bool MergeIntoParentResult { get; init; }

    [JsonPropertyName("handle_target_defeat")]
    public bool HandleTargetDefeat { get; init; }

    [JsonPropertyName("activation_log")]
    [JsonRequired]
    public string ActivationLog { get; init; } = "";

    [JsonPropertyName("save_log_label")]
    public string SaveLogLabel { get; set; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class SummonUnitsActionPayloadJsonDto
{
    [JsonPropertyName("level_scaling")]
    public EquipmentSummonLevelScalingJsonDto? LevelScaling { get; init; }
    [JsonPropertyName("ritual_profile")]
    public EquipmentRitualProfileJsonDto? RitualProfile { get; init; }
    [JsonPropertyName("anchor_selector")]
    [JsonRequired]
    public string AnchorSelector { get; init; } = "";

    [JsonPropertyName("state_key")]
    [JsonRequired]
    public string StateKey { get; init; } = "";

    [JsonPropertyName("count_dice")]
    [JsonRequired]
    public DiceExpressionJsonDto CountDice { get; init; } = null!;

    [JsonPropertyName("max_living_units")]
    [JsonRequired]
    public int MaxLivingUnits { get; init; }

    [JsonPropertyName("duration_tu")]
    [JsonRequired]
    public int DurationTu { get; init; }

    [JsonPropertyName("spawn_radius")]
    [JsonRequired]
    public int SpawnRadius { get; init; }

    [JsonPropertyName("unit_id_prefix")]
    [JsonRequired]
    public string UnitIdPrefix { get; init; } = "";

    [JsonPropertyName("unit_display_name")]
    [JsonRequired]
    public string UnitDisplayName { get; init; } = "";

    [JsonPropertyName("body_size_category")]
    [JsonRequired]
    public string BodySizeCategory { get; init; } = "";

    [JsonPropertyName("control_mode")]
    [JsonRequired]
    public string ControlMode { get; init; } = "";

    [JsonPropertyName("ai_brain_id")]
    [JsonRequired]
    public string AiBrainId { get; init; } = "";

    [JsonPropertyName("ai_state_id")]
    [JsonRequired]
    public string AiStateId { get; init; } = "";

    [JsonPropertyName("cognition_kind")]
    [JsonRequired]
    public string CognitionKind { get; init; } = "";

    [JsonPropertyName("hp_max")]
    [JsonRequired]
    public int HpMax { get; init; }

    [JsonPropertyName("armor_class")]
    [JsonRequired]
    public int ArmorClass { get; init; }

    [JsonPropertyName("attack_bonus")]
    [JsonRequired]
    public int AttackBonus { get; init; }

    [JsonPropertyName("base_attack_bonus")]
    public int BaseAttackBonus { get; init; }

    [JsonPropertyName("action_points")]
    [JsonRequired]
    public int ActionPoints { get; init; }

    [JsonPropertyName("move_points")]
    [JsonRequired]
    public int MovePoints { get; init; }

    [JsonPropertyName("known_active_skill_ids")]
    [JsonRequired]
    public IReadOnlyList<string> KnownActiveSkillIds { get; init; } = Array.Empty<string>();

    [JsonPropertyName("natural_weapon_profile_type_id")]
    [JsonRequired]
    public string NaturalWeaponProfileTypeId { get; init; } = "";

    [JsonPropertyName("natural_weapon_damage_tag")]
    [JsonRequired]
    public string NaturalWeaponDamageTag { get; init; } = "";

    [JsonPropertyName("natural_weapon_attack_range")]
    [JsonRequired]
    public int NaturalWeaponAttackRange { get; init; }

    [JsonPropertyName("natural_weapon_damage_dice")]
    public DiceExpressionJsonDto? NaturalWeaponDamageDice { get; init; }

    [JsonPropertyName("natural_weapon_family")]
    [JsonRequired]
    public string NaturalWeaponFamily { get; init; } = "";

    [JsonPropertyName("creature_type_tags")]
    [JsonRequired]
    public IReadOnlyList<string> CreatureTypeTags { get; init; } = Array.Empty<string>();

    [JsonPropertyName("movement_tags")]
    public IReadOnlyList<string> MovementTags { get; set; } = Array.Empty<string>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ConsumeSummonedUnitsActionPayloadJsonDto
{
    [JsonPropertyName("source_binding_id")]
    [JsonRequired]
    public string SourceBindingId { get; init; } = "";

    [JsonPropertyName("state_key")]
    [JsonRequired]
    public string StateKey { get; init; } = "";

    [JsonPropertyName("count")]
    [JsonRequired]
    public int Count { get; init; }

    [JsonPropertyName("selection_mode")]
    [JsonRequired]
    public string SelectionMode { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ConsumeStatusStacksActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("status_id")]
    [JsonRequired]
    public string StatusId { get; init; } = "";

    [JsonPropertyName("count")]
    [JsonRequired]
    public int Count { get; init; }

    [JsonPropertyName("require_source_unit_match")]
    public bool RequireSourceUnitMatch { get; init; }

    [JsonPropertyName("selection_mode")]
    public string SelectionMode { get; set; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class SummonedUnitAttackRollModifierActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("source_binding_id")]
    [JsonRequired]
    public string SourceBindingId { get; init; } = "";

    [JsonPropertyName("state_key")]
    [JsonRequired]
    public string StateKey { get; init; } = "";

    [JsonPropertyName("radius")]
    [JsonRequired]
    public int Radius { get; init; }

    [JsonPropertyName("bonus_per_unit")]
    [JsonRequired]
    public int BonusPerUnit { get; init; }

    [JsonPropertyName("max_absolute_bonus")]
    [JsonRequired]
    public int MaxAbsoluteBonus { get; init; }

    [JsonPropertyName("min_units")]
    [JsonRequired]
    public int MinUnits { get; init; }

    [JsonPropertyName("stack_mode")]
    [JsonRequired]
    public string StackMode { get; init; } = "";

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentTemporalProgressModifierJsonDto
{
    [JsonPropertyName("modifier_id")]
    [JsonRequired]
    public string ModifierId { get; init; } = "";

    [JsonPropertyName("applies_to_action_progress")]
    [JsonRequired]
    public bool AppliesToActionProgress { get; init; }

    [JsonPropertyName("applies_to_cast_progress")]
    [JsonRequired]
    public bool AppliesToCastProgress { get; init; }

    [JsonPropertyName("save_dc")]
    [JsonRequired]
    public int SaveDc { get; init; }

    [JsonPropertyName("attribute_modifier_id")]
    [JsonRequired]
    public string AttributeModifierId { get; init; } = "";

    [JsonPropertyName("success_rate_percent")]
    [JsonRequired]
    public int SuccessRatePercent { get; init; }

    [JsonPropertyName("failure_rate_percent")]
    [JsonRequired]
    public int FailureRatePercent { get; init; }

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentCognitionCeilingModifierJsonDto
{
    [JsonPropertyName("modifier_id")]
    [JsonRequired]
    public string ModifierId { get; init; } = "";

    [JsonPropertyName("cognition_ceiling")]
    [JsonRequired]
    public string CognitionCeiling { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentSlotWeightJsonDto
{
    [JsonPropertyName("slot_id")]
    [JsonRequired]
    public string SlotId { get; init; } = "";

    [JsonPropertyName("weight")]
    [JsonRequired]
    public int Weight { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentDurabilityDamageActionPayloadJsonDto
{
    [JsonPropertyName("target_selector")]
    [JsonRequired]
    public string TargetSelector { get; init; } = "";

    [JsonPropertyName("target_slots")]
    [JsonRequired]
    public IReadOnlyList<string> TargetSlots { get; init; } = Array.Empty<string>();

    [JsonPropertyName("slot_weights")]
    [JsonRequired]
    public IReadOnlyList<EquipmentSlotWeightJsonDto> SlotWeights { get; init; } = Array.Empty<EquipmentSlotWeightJsonDto>();

    [JsonPropertyName("required_item_tags")]
    [JsonRequired]
    public IReadOnlyList<string> RequiredItemTags { get; init; } = Array.Empty<string>();

    [JsonPropertyName("required_equipment_type_ids")]
    [JsonRequired]
    public IReadOnlyList<string> RequiredEquipmentTypeIds { get; init; } = Array.Empty<string>();

    [JsonPropertyName("durability_loss")]
    [JsonRequired]
    public int DurabilityLoss { get; init; }

    [JsonPropertyName("save_tag")]
    [JsonRequired]
    public string SaveTag { get; init; } = "";

    [JsonPropertyName("save_dc")]
    [JsonRequired]
    public int SaveDc { get; init; }

    [JsonPropertyName("require_attack_success")]
    [JsonRequired]
    public bool RequireAttackSuccess { get; init; }

    [JsonPropertyName("max_damaged_items")]
    [JsonRequired]
    public int MaxDamagedItems { get; init; }

    [JsonPropertyName("max_target_rarity")]
    [JsonRequired]
    public int MaxTargetRarity { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAttackDefenseModifierJsonDto
{
    [JsonPropertyName("modifier_id")]
    [JsonRequired]
    public string ModifierId { get; init; } = "";

    [JsonPropertyName("ignored_ac_components")]
    [JsonRequired]
    public IReadOnlyList<string> IgnoredAcComponents { get; init; } = Array.Empty<string>();

    [JsonPropertyName("ac_component_multipliers")]
    [JsonRequired]
    public IReadOnlyList<EquipmentAcComponentMultiplierJsonDto> AcComponentMultipliers { get; init; } = Array.Empty<EquipmentAcComponentMultiplierJsonDto>();

    [JsonPropertyName("lock_dodge_bonus")]
    [JsonRequired]
    public bool LockDodgeBonus { get; init; }

    [JsonPropertyName("required_target_equipment_selector")]
    [JsonRequired]
    public string RequiredTargetEquipmentSelector { get; init; } = "";

    [JsonPropertyName("required_target_item_tags")]
    [JsonRequired]
    public IReadOnlyList<string> RequiredTargetItemTags { get; init; } = Array.Empty<string>();

    [JsonPropertyName("required_target_equipment_type_ids")]
    [JsonRequired]
    public IReadOnlyList<string> RequiredTargetEquipmentTypeIds { get; init; } = Array.Empty<string>();

    [JsonPropertyName("cover_policy")]
    [JsonRequired]
    public string CoverPolicy { get; init; } = "";

    [JsonPropertyName("projectile_obstacle_policy")]
    [JsonRequired]
    public string ProjectileObstaclePolicy { get; init; } = "";

    [JsonPropertyName("trace_label")]
    [JsonRequired]
    public string TraceLabel { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAcComponentMultiplierJsonDto
{
    [JsonPropertyName("ac_component_id")]
    [JsonRequired]
    public string AcComponentId { get; init; } = "";

    [JsonPropertyName("multiplier_percent")]
    [JsonRequired]
    public int MultiplierPercent { get; init; }

    [JsonPropertyName("stack_mode")]
    [JsonRequired]
    public string StackMode { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentWeaponProfileOverlayJsonDto
{
    [JsonPropertyName("overlay_id")]
    [JsonRequired]
    public string OverlayId { get; init; } = "";

    [JsonPropertyName("priority")]
    [JsonRequired]
    public int Priority { get; init; }

    [JsonPropertyName("condition_group")]
    [JsonRequired]
    public EquipmentAbilityConditionGroupJsonDto ConditionGroup { get; init; } = null!;

    [JsonPropertyName("require_equipped_weapon")]
    public bool RequireEquippedWeapon { get; init; }
    [JsonPropertyName("required_profile_kind")]
    public string RequiredProfileKind { get; init; } = "";

    [JsonPropertyName("required_weapon_families")]
    [JsonRequired]
    public IReadOnlyList<string> RequiredWeaponFamilies { get; init; } = Array.Empty<string>();

    [JsonPropertyName("required_weapon_type_ids")]
    [JsonRequired]
    public IReadOnlyList<string> RequiredWeaponTypeIds { get; init; } = Array.Empty<string>();

    [JsonPropertyName("attack_range_delta")]
    public int AttackRangeDelta { get; init; }

    [JsonPropertyName("min_attack_range")]
    [JsonRequired]
    public int MinAttackRange { get; init; }

    [JsonPropertyName("max_attack_range")]
    [JsonRequired]
    public int MaxAttackRange { get; init; }

    [JsonPropertyName("one_handed_dice_overlay")]
    [JsonRequired]
    public EquipmentWeaponDiceOverlayJsonDto OneHandedDiceOverlay { get; init; } = null!;

    [JsonPropertyName("two_handed_dice_overlay")]
    [JsonRequired]
    public EquipmentWeaponDiceOverlayJsonDto TwoHandedDiceOverlay { get; init; } = null!;

    [JsonPropertyName("physical_damage_tag_override")]
    public string PhysicalDamageTagOverride { get; set; } = "";
    [JsonPropertyName("material_override")]
    public string MaterialOverride { get; init; } = "";

    [JsonPropertyName("grip_override")]
    public string GripOverride { get; set; } = "";

    [JsonPropertyName("uses_two_hands_override")]
    public bool UsesTwoHandsOverride { get; init; }

    [JsonPropertyName("is_versatile_override")]
    public bool IsVersatileOverride { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentWeaponDiceOverlayJsonDto
{
    [JsonPropertyName("mode")]
    [JsonRequired]
    public string Mode { get; init; } = "";

    [JsonPropertyName("dice_count_delta")]
    public int DiceCountDelta { get; init; }

    [JsonPropertyName("dice_sides_override")]
    public int DiceSidesOverride { get; init; }

    [JsonPropertyName("flat_bonus_delta")]
    public int FlatBonusDelta { get; init; }

    [JsonPropertyName("dice_override")]
    [JsonRequired]
    public DiceExpressionJsonDto DiceOverride { get; init; } = null!;

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentRollGateJsonDto
{
    [JsonPropertyName("rng_stream")]
    [JsonRequired]
    public string RngStream { get; init; } = "";

    [JsonPropertyName("roll")]
    [JsonRequired]
    public DiceExpressionJsonDto Roll { get; init; } = null!;

    [JsonPropertyName("compare")]
    [JsonRequired]
    public string Compare { get; init; } = "";

    [JsonPropertyName("threshold")]
    [JsonRequired]
    public int Threshold { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentFatalInterceptJsonDto
{
    [JsonPropertyName("intercept_id")]
    [JsonRequired]
    public string InterceptId { get; init; } = "";

    [JsonPropertyName("resolution_order")]
    [JsonRequired]
    public int ResolutionOrder { get; init; }

    [JsonPropertyName("protection_priority")]
    [JsonRequired]
    public int ProtectionPriority { get; init; }

    [JsonPropertyName("usage_period_kind")]
    [JsonRequired]
    public string UsagePeriodKind { get; init; } = "";

    [JsonPropertyName("max_attempts_per_period")]
    [JsonRequired]
    public int MaxAttemptsPerPeriod { get; init; }

    [JsonPropertyName("consume_on_attempt")]
    public bool ConsumeOnAttempt { get; init; }

    [JsonPropertyName("roll_gate")]
    public EquipmentRollGateJsonDto? RollGate { get; init; }

    [JsonPropertyName("recovery_kind")]
    [JsonRequired]
    public string RecoveryKind { get; init; } = "";

    [JsonPropertyName("recovery_dice")]
    public DiceExpressionJsonDto? RecoveryDice { get; init; }

    [JsonPropertyName("recovery_minimum_hp")]
    public int RecoveryMinimumHp { get; init; } = 0;
    [JsonPropertyName("upgrade_trait_id")]
    public string UpgradeTraitId { get; set; } = "";
    [JsonPropertyName("upgraded_recovery_minimum_hp")]
    public int UpgradedRecoveryMinimumHp { get; init; } = 0;
    [JsonPropertyName("upgraded_safe_teleport_radius")]
    public int UpgradedSafeTeleportRadius { get; init; } = 0;
    [JsonPropertyName("origin_burst_skill_id")]
    public string OriginBurstSkillId { get; set; } = "";
    [JsonPropertyName("recovery_percent_basis_points")]
    public int RecoveryPercentBasisPoints { get; init; }

    [JsonPropertyName("success_actions")]
    public IReadOnlyList<EquipmentAbilityActionJsonDto> SuccessActions { get; set; } = Array.Empty<EquipmentAbilityActionJsonDto>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentMitigationAuraJsonDto
{
    [JsonPropertyName("aura_id")]
    [JsonRequired]
    public string AuraId { get; init; } = "";

    [JsonPropertyName("radius")]
    [JsonRequired]
    public int Radius { get; init; }

    [JsonPropertyName("target_team_filter")]
    [JsonRequired]
    public string TargetTeamFilter { get; init; } = "";

    [JsonPropertyName("damage_tag")]
    [JsonRequired]
    public string DamageTag { get; init; } = "";

    [JsonPropertyName("mitigation_tier")]
    [JsonRequired]
    public string MitigationTier { get; init; } = "";

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";

    [JsonPropertyName("require_line_of_sight")]
    public bool RequireLineOfSight { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentMovementCostAuraJsonDto
{
    [JsonPropertyName("aura_id")]
    [JsonRequired]
    public string AuraId { get; init; } = "";

    [JsonPropertyName("radius")]
    [JsonRequired]
    public int Radius { get; init; }

    [JsonPropertyName("target_team_filter")]
    [JsonRequired]
    public string TargetTeamFilter { get; init; } = "";

    [JsonPropertyName("move_cost_delta")]
    [JsonRequired]
    public int MoveCostDelta { get; init; }

    [JsonPropertyName("does_not_stack_with_status_ids")]
    [JsonRequired]
    public IReadOnlyList<string> DoesNotStackWithStatusIds { get; init; } = Array.Empty<string>();

    [JsonPropertyName("label")]
    [JsonRequired]
    public string Label { get; init; } = "";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentMovementTrailJsonDto
{
    [JsonPropertyName("trail_id")]
    [JsonRequired]
    public string TrailId { get; init; } = "";

    [JsonPropertyName("replacement_group_id")]
    [JsonRequired]
    public string ReplacementGroupId { get; init; } = "";

    [JsonPropertyName("priority")]
    [JsonRequired]
    public int Priority { get; init; }

    [JsonPropertyName("required_skill_id")]
    public string RequiredSkillId { get; set; } = "";

    [JsonPropertyName("duration_tu")]
    [JsonRequired]
    public int DurationTu { get; init; }

    [JsonPropertyName("target_team_filter")]
    [JsonRequired]
    public string TargetTeamFilter { get; init; } = "";

    [JsonPropertyName("damage_dice")]
    [JsonRequired]
    public DiceExpressionJsonDto DamageDice { get; init; } = null!;

    [JsonPropertyName("damage_tag")]
    [JsonRequired]
    public string DamageTag { get; init; } = "";

    [JsonPropertyName("damage_tags")]
    [JsonRequired]
    public IReadOnlyList<string> DamageTags { get; init; } = Array.Empty<string>();

    [JsonPropertyName("display_name")]
    [JsonRequired]
    public string DisplayName { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentOutcomeTableJsonDto
{
    [JsonPropertyName("table_id")]
    [JsonRequired]
    public string TableId { get; init; } = "";

    [JsonPropertyName("roll")]
    [JsonRequired]
    public DiceExpressionJsonDto Roll { get; init; } = null!;

    [JsonPropertyName("entries")]
    [JsonRequired]
    public IReadOnlyList<EquipmentOutcomeEntryJsonDto> Entries { get; init; } = Array.Empty<EquipmentOutcomeEntryJsonDto>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentOutcomeEntryJsonDto
{
    [JsonPropertyName("min_roll")]
    [JsonRequired]
    public int MinRoll { get; init; }

    [JsonPropertyName("max_roll")]
    [JsonRequired]
    public int MaxRoll { get; init; }

    [JsonPropertyName("actions")]
    [JsonRequired]
    public IReadOnlyList<EquipmentAbilityActionJsonDto> Actions { get; init; } = Array.Empty<EquipmentAbilityActionJsonDto>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAbilityStateSchemaJsonDto
{
    [JsonPropertyName("state_key")]
    [JsonRequired]
    public string StateKey { get; init; } = "";

    [JsonPropertyName("owner_scope")]
    [JsonRequired]
    public string OwnerScope { get; init; } = "";

    [JsonPropertyName("value_kind")]
    [JsonRequired]
    public string ValueKind { get; init; } = "";

    [JsonPropertyName("initial_int_value")]
    public int InitialIntValue { get; init; }

    [JsonPropertyName("max_int_value")]
    [JsonRequired]
    public int MaxIntValue { get; init; }

    [JsonPropertyName("reset_timing")]
    [JsonRequired]
    public string ResetTiming { get; init; } = "";

    [JsonPropertyName("persist_outside_battle")]
    public bool PersistOutsideBattle { get; init; }

    [JsonPropertyName("visible_to_ui")]
    public bool VisibleToUi { get; init; }

    [JsonPropertyName("sync_source_state_key")]
    public string SyncSourceStateKey { get; set; } = "";

    [JsonPropertyName("sync_aggregation")]
    public string SyncAggregation { get; set; } = "";

    [JsonPropertyName("sync_int_literal")]
    public int SyncIntLiteral { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentGrantedActionJsonDto
{
    [JsonPropertyName("first_use_ap_discount")]
    public int FirstUseApDiscount { get; init; }
    [JsonPropertyName("usage_owner_kind")]
    public string UsageOwnerKind { get; init; } = "equipment_instance";
    [JsonPropertyName("granted_action_id")]
    [JsonRequired]
    public string GrantedActionId { get; init; } = "";

    [JsonPropertyName("granted_kind")]
    [JsonRequired]
    public string GrantedKind { get; init; } = "";

    [JsonPropertyName("skill_id")]
    [JsonRequired]
    public string SkillId { get; init; } = "";

    [JsonPropertyName("skill_level")]
    [JsonRequired]
    public int SkillLevel { get; init; }

    [JsonPropertyName("usage_period_kind")]
    public string UsagePeriodKind { get; set; } = "";

    [JsonPropertyName("max_uses_per_period")]
    public int MaxUsesPerPeriod { get; init; }

    [JsonPropertyName("usage_group_id")]
    public string UsageGroupId { get; set; } = "";

    [JsonPropertyName("display_category")]
    [JsonRequired]
    public string DisplayCategory { get; init; } = "";

    [JsonPropertyName("display_priority")]
    [JsonRequired]
    public int DisplayPriority { get; init; }

    [JsonPropertyName("availability_conditions")]
    public EquipmentAbilityConditionGroupJsonDto? AvailabilityConditions { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentWorldEffectJsonDto
{
    [JsonPropertyName("world_effect_id")]
    [JsonRequired]
    public string WorldEffectId { get; init; } = "";

    [JsonPropertyName("trigger")]
    [JsonRequired]
    public string Trigger { get; init; } = "";

    [JsonPropertyName("timing")]
    [JsonRequired]
    public string Timing { get; init; } = "";

    [JsonPropertyName("condition_group")]
    [JsonRequired]
    public EquipmentAbilityConditionGroupJsonDto ConditionGroup { get; init; } = null!;

    [JsonPropertyName("actions")]
    [JsonRequired]
    public IReadOnlyList<EquipmentAbilityActionJsonDto> Actions { get; init; } = Array.Empty<EquipmentAbilityActionJsonDto>();

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ScheduleAreaEffectActionPayloadJsonDto
{
    [JsonPropertyName("anchor_selector")]
    [JsonRequired]
    public string AnchorSelector { get; init; } = "";

    [JsonPropertyName("delay_tu")]
    [JsonRequired]
    public int DelayTu { get; init; }

    [JsonPropertyName("terrain_effect_id")]
    [JsonRequired]
    public string TerrainEffectId { get; init; } = "";

    [JsonPropertyName("area_pattern")]
    [JsonRequired]
    public string AreaPattern { get; init; } = "";

    [JsonPropertyName("area_value")]
    [JsonRequired]
    public int AreaValue { get; init; }

    [JsonPropertyName("lifetime_policy")]
    [JsonRequired]
    public string LifetimePolicy { get; init; } = "";

    [JsonPropertyName("effect_type")]
    [JsonRequired]
    public string EffectType { get; init; } = "";

    [JsonPropertyName("target_team_filter")]
    [JsonRequired]
    public string TargetTeamFilter { get; init; } = "";

    [JsonPropertyName("stack_behavior")]
    [JsonRequired]
    public string StackBehavior { get; init; } = "";

    [JsonPropertyName("display_name")]
    [JsonRequired]
    public string DisplayName { get; init; } = "";

    [JsonPropertyName("render_overlay_id")]
    [JsonRequired]
    public string RenderOverlayId { get; init; } = "";

    [JsonPropertyName("overlay_priority")]
    [JsonRequired]
    public int OverlayPriority { get; init; }

    [JsonPropertyName("contact_status_id")]
    [JsonRequired]
    public string ContactStatusId { get; init; } = "";

    [JsonPropertyName("contact_status_duration_tu")]
    [JsonRequired]
    public int ContactStatusDurationTu { get; init; }

    [JsonPropertyName("contact_stack_behavior")]
    [JsonRequired]
    public string ContactStackBehavior { get; init; } = "";

    [JsonPropertyName("contact_stack_limit")]
    [JsonRequired]
    public int ContactStackLimit { get; init; }

    [JsonPropertyName("contact_status_display_label")]
    [JsonRequired]
    public string ContactStatusDisplayLabel { get; init; } = "";

    [JsonPropertyName("contact_counts_as_debuff_override")]
    [JsonRequired]
    public bool ContactCountsAsDebuffOverride { get; init; }

    [JsonPropertyName("contact_counts_as_debuff")]
    [JsonRequired]
    public bool ContactCountsAsDebuff { get; init; }

    [JsonPropertyName("contact_undispellable")]
    [JsonRequired]
    public bool ContactUndispellable { get; init; }

    [JsonPropertyName("contact_dispellable_magic")]
    [JsonRequired]
    public bool ContactDispellableMagic { get; init; }

    [JsonPropertyName("contact_dispellable_harmful_magic")]
    [JsonRequired]
    public bool ContactDispellableHarmfulMagic { get; init; }

    [JsonPropertyName("contact_dispellable_beneficial_magic")]
    [JsonRequired]
    public bool ContactDispellableBeneficialMagic { get; init; }

    [JsonPropertyName("contact_save_dc")]
    [JsonRequired]
    public int ContactSaveDc { get; init; }

    [JsonPropertyName("contact_save_ability")]
    [JsonRequired]
    public string ContactSaveAbility { get; init; } = "";

    [JsonPropertyName("contact_save_tag")]
    [JsonRequired]
    public string ContactSaveTag { get; init; } = "";

    [JsonPropertyName("contact_apply_on_save_failure")]
    [JsonRequired]
    public bool ContactApplyOnSaveFailure { get; init; }

    [JsonPropertyName("contact_tick_interval_tu")]
    [JsonRequired]
    public int ContactTickIntervalTu { get; init; }

    [JsonPropertyName("contact_timeline_damage_dice_count")]
    [JsonRequired]
    public int ContactTimelineDamageDiceCount { get; init; }

    [JsonPropertyName("contact_timeline_damage_dice_sides")]
    [JsonRequired]
    public int ContactTimelineDamageDiceSides { get; init; }

    [JsonPropertyName("contact_timeline_damage_flat_bonus")]
    [JsonRequired]
    public int ContactTimelineDamageFlatBonus { get; init; }

    [JsonPropertyName("contact_blocked_by_trait_id")]
    [JsonRequired]
    public string ContactBlockedByTraitId { get; init; } = "";

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ApplyBattleTerrainEffectAfterCheckActionPayloadJsonDto
{
    [JsonPropertyName("anchor_selector")]
    [JsonRequired]
    public string AnchorSelector { get; init; } = "";

    [JsonPropertyName("terrain_effect_id")]
    [JsonRequired]
    public string TerrainEffectId { get; init; } = "";

    [JsonPropertyName("move_cost_delta")]
    [JsonRequired]
    public int MoveCostDelta { get; init; }

    [JsonPropertyName("target_team_filter")]
    [JsonRequired]
    public string TargetTeamFilter { get; init; } = "";

    [JsonPropertyName("stack_behavior")]
    [JsonRequired]
    public string StackBehavior { get; init; } = "";

    [JsonPropertyName("display_name")]
    [JsonRequired]
    public string DisplayName { get; init; } = "";

    [JsonPropertyName("render_overlay_id")]
    [JsonRequired]
    public string RenderOverlayId { get; init; } = "";

    [JsonPropertyName("overlay_priority")]
    [JsonRequired]
    public int OverlayPriority { get; init; }

    [JsonPropertyName("check_attribute_modifier_id")]
    [JsonRequired]
    public string CheckAttributeModifierId { get; init; } = "";

    [JsonPropertyName("check_compare")]
    [JsonRequired]
    public string CheckCompare { get; init; } = "";

    [JsonPropertyName("check_threshold")]
    [JsonRequired]
    public int CheckThreshold { get; init; }

    [JsonPropertyName("natural_twenty_auto_success")]
    [JsonRequired]
    public bool NaturalTwentyAutoSuccess { get; init; }

    [JsonPropertyName("natural_one_auto_failure")]
    [JsonRequired]
    public bool NaturalOneAutoFailure { get; init; }

}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ApplyEdgeFeatureActionPayloadJsonDto
{
    [JsonPropertyName("from_selector")]
    [JsonRequired]
    public string FromSelector { get; init; } = "";

    [JsonPropertyName("to_selector")]
    [JsonRequired]
    public string ToSelector { get; init; } = "";

    [JsonPropertyName("duration_tu")]
    [JsonRequired]
    public int DurationTu { get; init; }

    [JsonPropertyName("max_active_edges")]
    [JsonRequired]
    public int MaxActiveEdges { get; init; }

    [JsonPropertyName("refresh_existing")]
    [JsonRequired]
    public bool RefreshExisting { get; init; }

    [JsonPropertyName("require_adjacent")]
    [JsonRequired]
    public bool RequireAdjacent { get; init; }

    [JsonPropertyName("feature_kind")]
    [JsonRequired]
    public string FeatureKind { get; init; } = "";

    [JsonPropertyName("render_kind")]
    [JsonRequired]
    public string RenderKind { get; init; } = "";

    [JsonPropertyName("render_layers")]
    [JsonRequired]
    public int RenderLayers { get; init; }

    [JsonPropertyName("blocks_move")]
    [JsonRequired]
    public bool BlocksMove { get; init; }

    [JsonPropertyName("blocks_occupancy")]
    [JsonRequired]
    public bool BlocksOccupancy { get; init; }
    [JsonPropertyName("phase_passable")]
    public bool PhasePassable { get; init; }

    [JsonPropertyName("blocks_los")]
    [JsonRequired]
    public bool BlocksLos { get; init; }

    [JsonPropertyName("interaction_kind")]
    [JsonRequired]
    public string InteractionKind { get; init; } = "";

    [JsonPropertyName("state_tag")]
    [JsonRequired]
    public string StateTag { get; init; } = "";

}
