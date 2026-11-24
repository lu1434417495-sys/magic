#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json;

internal static partial class EquipmentAbilityImportGraphMapper
{

    internal static EquipmentAbilityContentPackImportModel FromDto(
        EquipmentAbilityContentPackJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityContentPackImportModel
        {
            pack_id = value.PackId ?? "",
            schema_version = value.SchemaVersion,
            load_order = value.LoadOrder,
            dependencies = MapStringNames(value.Dependencies),
            bindings = Map(value.Bindings, (item, index) => FromDto(item, context, $"{pointer}/bindings/{index}", diagnostics)),
        };
    }

    internal static EquipmentAbilityContentPackJsonDto ToDto(EquipmentAbilityContentPackImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityContentPackJsonDto
        {
            PackId = value.pack_id,
            SchemaVersion = value.schema_version,
            LoadOrder = value.load_order,
            Dependencies = MapStringNamesToText(value.dependencies),
            Bindings = Map(value.bindings, static (item, _) => ToDto(item)),
        };
    }


    internal static EquipmentAbilityBindingImportModel FromDto(
        EquipmentAbilityBindingJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityBindingImportModel
        {
            battle_resource_profiles = Map(value.BattleResourceProfiles, static (item, _) => FromDto(item)),
            normal_weapon_hit_bonuses = Map(value.NormalWeaponHitBonuses, static (item, _) => FromDto(item)),
            movement_attack_profiles = Map(value.MovementAttackProfiles, static (item, _) => FromDto(item)),
            hunt_profiles = Map(value.HuntProfiles, static (item, _) => FromDto(item)),
            illumination_auras = Map(value.IlluminationAuras, static (item, _) => FromDto(item)),
            healing_areas = Map(value.HealingAreas, static (item, _) => FromDto(item)),
            stationary_healing = Map(value.StationaryHealing, static (item, _) => FromDto(item)),
            moving_areas = Map(value.MovingAreas, static (item, _) => FromDto(item)),
            spatial_profiles = Map(value.SpatialProfiles, static (item, _) => FromSpatialProfileDto(item)),
            granted_resource_recoveries = Map(value.GrantedResourceRecoveries, static (item, _) => FromGrantedResourceRecoveryDto(item)),
            temporary_skill_profiles = Map(value.TemporarySkillProfiles, static (item, _) => FromTemporarySkillProfileDto(item)),
            mind_read_profiles = Map(value.MindReadProfiles, static (item, _) => FromMindReadProfileDto(item)),
            spell_absorption_profiles = Map(value.SpellAbsorptionProfiles, static (item, _) => FromSpellAbsorptionProfileDto(item)),
            predetermined_roll_profiles = Map(
                value.PredeterminedRollProfiles,
                static (item, _) => FromDto(item)
            ),
            immunity_recoveries = Map(value.ImmunityRecoveries, static (item, _) => FromDto(item)),
            binding_id = value.BindingId ?? "",
            retaliations = Map(value.Retaliations, static (item, _) => FromDto(item)),
            attack_attempt_retaliations = Map(value.AttackAttemptRetaliations, static (item, _) => FromDto(item)),
            trait_id = value.TraitId ?? "",
            override_mode = value.OverrideMode ?? "",
            replaces_binding_id = value.ReplacesBindingId ?? "",
            allowed_source_kinds = MapStringNames(value.AllowedSourceKinds),
            required_trait_categories = MapStringNames(value.RequiredTraitCategories),
            required_effective_trait_ids = MapStringNames(value.RequiredEffectiveTraitIds),
            excluded_effective_trait_ids = MapStringNames(value.ExcludedEffectiveTraitIds),
            required_item_tags = MapStringNames(value.RequiredItemTags),
            supported_equipment_type_ids = MapStringNames(value.SupportedEquipmentTypeIds),
            activation_status_id = value.ActivationStatusId ?? "",
            charge_range_bonus = value.ChargeRangeBonus,
            charge_profiles = Map(value.ChargeProfiles, static (item, _) => FromDto(item)),
            melee_bursts = Map(value.MeleeBursts, static (item, _) => FromDto(item)),
            damage_resonances = Map(value.DamageResonances, static (item, _) => FromDto(item)),
            temporal_profiles = Map(value.TemporalProfiles, static (item, _) => FromDto(item)),
            stealth_profiles = Map(value.StealthProfiles, static (item, _) => FromDto(item)),
            exploration_modifiers = Map(value.ExplorationModifiers, static (item, _) => FromDto(item)),
            save_modifiers = Map(value.SaveModifiers, static (item, _) => FromDto(item)),
            check_auras = Map(value.CheckAuras, static (item, _) => FromDto(item)),
            temporary_hit_points = Map(value.TemporaryHitPoints, static (item, _) => FromDto(item)),
            defense_profiles = Map(value.DefenseProfiles, (item, index) => FromDto(item, context, $"{pointer}/defense_profiles/{index}", diagnostics)),
            state_schemas = Map(value.StateSchemas, (item, index) => FromDto(item, context, $"{pointer}/state_schemas/{index}", diagnostics)),
            reactions = Map(value.Reactions, (item, index) => FromDto(item, context, $"{pointer}/reactions/{index}", diagnostics)),
            fatal_intercepts = Map(value.FatalIntercepts, (item, index) => FromDto(item, context, $"{pointer}/fatal_intercepts/{index}", diagnostics)),
            mitigation_auras = Map(value.MitigationAuras, (item, index) => FromDto(item, context, $"{pointer}/mitigation_auras/{index}", diagnostics)),
            rescue_relocations = Map(value.RescueRelocations, static (item, _) => FromDto(item)),
            spell_modifiers = Map(value.SpellModifiers, static (item, _) => FromDto(item)),
            ranged_modifiers = Map(value.RangedModifiers, (item, index) => FromDto(item, context, $"{pointer}/ranged_modifiers/{index}", diagnostics)),
            environmental_modifiers = Map(value.EnvironmentalModifiers, static (item, _) => FromDto(item)),
            incoming_damage_conversions = Map(value.IncomingDamageConversions, static (item, _) => FromDto(item)),
            movement_cost_auras = Map(value.MovementCostAuras, static (item, _) => FromDto(item)),
            ignored_terrain_move_cost_surcharges = MapStringNames(value.IgnoredTerrainMoveCostSurcharges),
            movement_trails = Map(value.MovementTrails, (item, index) => FromDto(item, context, $"{pointer}/movement_trails/{index}", diagnostics)),
            granted_actions = Map(value.GrantedActions, (item, index) => FromDto(item, context, $"{pointer}/granted_actions/{index}", diagnostics)),
            temporal_progress_modifiers = Map(value.TemporalProgressModifiers, (item, index) => FromDto(item, context, $"{pointer}/temporal_progress_modifiers/{index}", diagnostics)),
            cognition_ceiling_modifiers = Map(value.CognitionCeilingModifiers, (item, index) => FromDto(item, context, $"{pointer}/cognition_ceiling_modifiers/{index}", diagnostics)),
            weapon_profile_overlays = Map(value.WeaponProfileOverlays, (item, index) => FromDto(item, context, $"{pointer}/weapon_profile_overlays/{index}", diagnostics)),
            world_effects = Map(value.WorldEffects, (item, index) => FromDto(item, context, $"{pointer}/world_effects/{index}", diagnostics)),
        };
    }

    internal static EquipmentAbilityBindingJsonDto ToDto(EquipmentAbilityBindingImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityBindingJsonDto
        {
            BattleResourceProfiles = Map(value.battle_resource_profiles, static (item, _) => ToDto(item)),
            NormalWeaponHitBonuses = Map(value.normal_weapon_hit_bonuses, static (item, _) => ToDto(item)),
            MovementAttackProfiles = Map(value.movement_attack_profiles, static (item, _) => ToDto(item)),
            HuntProfiles = Map(value.hunt_profiles, static (item, _) => ToDto(item)),
            IlluminationAuras = Map(value.illumination_auras, static (item, _) => ToDto(item)),
            HealingAreas = Map(value.healing_areas, static (item, _) => ToDto(item)),
            StationaryHealing = Map(value.stationary_healing, static (item, _) => ToDto(item)),
            MovingAreas = Map(value.moving_areas, static (item, _) => ToDto(item)),
            SpatialProfiles = Map(value.spatial_profiles, static (item, _) => ToSpatialProfileDto(item)),
            GrantedResourceRecoveries = Map(value.granted_resource_recoveries, static (item, _) => ToGrantedResourceRecoveryDto(item)),
            TemporarySkillProfiles = Map(value.temporary_skill_profiles, static (item, _) => ToTemporarySkillProfileDto(item)),
            MindReadProfiles = Map(value.mind_read_profiles, static (item, _) => ToMindReadProfileDto(item)),
            SpellAbsorptionProfiles = Map(value.spell_absorption_profiles, static (item, _) => ToSpellAbsorptionProfileDto(item)),
            PredeterminedRollProfiles = Map(
                value.predetermined_roll_profiles,
                static (item, _) => ToDto(item)
            ),
            ImmunityRecoveries = Map(value.immunity_recoveries, static (item, _) => ToDto(item)),
            BindingId = value.binding_id,
            Retaliations = Map(value.retaliations, static (item, _) => ToDto(item)),
            AttackAttemptRetaliations = Map(value.attack_attempt_retaliations, static (item, _) => ToDto(item)),
            TraitId = value.trait_id,
            OverrideMode = value.override_mode,
            ReplacesBindingId = value.replaces_binding_id,
            AllowedSourceKinds = MapStringNamesToText(value.allowed_source_kinds),
            RequiredTraitCategories = MapStringNamesToText(value.required_trait_categories),
            RequiredEffectiveTraitIds = MapStringNamesToText(value.required_effective_trait_ids),
            ExcludedEffectiveTraitIds = MapStringNamesToText(value.excluded_effective_trait_ids),
            RequiredItemTags = MapStringNamesToText(value.required_item_tags),
            SupportedEquipmentTypeIds = MapStringNamesToText(value.supported_equipment_type_ids),
            ActivationStatusId = value.activation_status_id,
            ChargeRangeBonus = value.charge_range_bonus,
            ChargeProfiles = Map(value.charge_profiles, static (item, _) => ToDto(item)),
            MeleeBursts = Map(value.melee_bursts, static (item, _) => ToDto(item)),
            DamageResonances = Map(value.damage_resonances, static (item, _) => ToDto(item)),
            TemporalProfiles = Map(value.temporal_profiles, static (item, _) => ToDto(item)),
            StealthProfiles = Map(value.stealth_profiles, static (item, _) => ToDto(item)),
            ExplorationModifiers = Map(value.exploration_modifiers, static (item, _) => ToDto(item)),
            SaveModifiers = Map(value.save_modifiers, static (item, _) => ToDto(item)),
            CheckAuras = Map(value.check_auras, static (item, _) => ToDto(item)),
            TemporaryHitPoints = Map(value.temporary_hit_points, static (item, _) => ToDto(item)),
            DefenseProfiles = Map(value.defense_profiles, static (item, _) => ToDto(item)),
            StateSchemas = Map(value.state_schemas, static (item, _) => ToDto(item)),
            Reactions = Map(value.reactions, static (item, _) => ToDto(item)),
            FatalIntercepts = Map(value.fatal_intercepts, static (item, _) => ToDto(item)),
            MitigationAuras = Map(value.mitigation_auras, static (item, _) => ToDto(item)),
            RescueRelocations = Map(value.rescue_relocations, static (item, _) => ToDto(item)),
            SpellModifiers = Map(value.spell_modifiers, static (item, _) => ToDto(item)),
            RangedModifiers = Map(value.ranged_modifiers, static (item, _) => ToDto(item)),
            EnvironmentalModifiers = Map(value.environmental_modifiers, static (item, _) => ToDto(item)),
            IncomingDamageConversions = Map(value.incoming_damage_conversions, static (item, _) => ToDto(item)),
            MovementCostAuras = Map(value.movement_cost_auras, static (item, _) => ToDto(item)),
            IgnoredTerrainMoveCostSurcharges = MapStringNamesToText(value.ignored_terrain_move_cost_surcharges),
            MovementTrails = Map(value.movement_trails, static (item, _) => ToDto(item)),
            GrantedActions = Map(value.granted_actions, static (item, _) => ToDto(item)),
            TemporalProgressModifiers = Map(value.temporal_progress_modifiers, static (item, _) => ToDto(item)),
            CognitionCeilingModifiers = Map(value.cognition_ceiling_modifiers, static (item, _) => ToDto(item)),
            WeaponProfileOverlays = Map(value.weapon_profile_overlays, static (item, _) => ToDto(item)),
            WorldEffects = Map(value.world_effects, static (item, _) => ToDto(item)),
        };
    }


    internal static EquipmentAbilityReactionImportModel FromDto(
        EquipmentAbilityReactionJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityReactionImportModel
        {
            reaction_id = value.ReactionId ?? "",
            trigger = value.Trigger ?? "",
            timing = value.Timing ?? "",
            priority = value.Priority,
            once_scope = value.OnceScope ?? "",
            cooldown_tu = value.CooldownTu,
            radius = value.Radius,
            target_team_filter = value.TargetTeamFilter ?? "",
            requires_player_confirmation = value.RequiresPlayerConfirmation,
            condition_group = value.ConditionGroup == null ? null! : FromDto(value.ConditionGroup, context, $"{pointer}/condition_group", diagnostics),
            roll_gate = value.RollGate == null ? null! : FromDto(value.RollGate, context, $"{pointer}/roll_gate", diagnostics),
            outcome_table = value.OutcomeTable == null ? null! : FromDto(value.OutcomeTable, context, $"{pointer}/outcome_table", diagnostics),
            projected_effect_categories = MapStringNames(value.ProjectedEffectCategories),
            actions = Map(value.Actions, (item, index) => FromDto(item, context, $"{pointer}/actions/{index}", diagnostics)),
        };
    }

    internal static EquipmentAbilityReactionJsonDto ToDto(EquipmentAbilityReactionImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityReactionJsonDto
        {
            ReactionId = value.reaction_id,
            Trigger = value.trigger,
            Timing = value.timing,
            Priority = value.priority,
            OnceScope = value.once_scope,
            CooldownTu = value.cooldown_tu,
            Radius = value.radius,
            TargetTeamFilter = value.target_team_filter ?? "",
            RequiresPlayerConfirmation = value.requires_player_confirmation,
            ConditionGroup = value.condition_group == null ? null! : ToDto(value.condition_group),
            RollGate = value.roll_gate == null ? null! : ToDto(value.roll_gate),
            OutcomeTable = value.outcome_table == null ? null! : ToDto(value.outcome_table),
            ProjectedEffectCategories = MapStringNamesToText(value.projected_effect_categories),
            Actions = Map(value.actions, static (item, _) => ToDto(item)),
        };
    }


    internal static EquipmentAbilityConditionGroupImportModel FromDto(
        EquipmentAbilityConditionGroupJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityConditionGroupImportModel
        {
            mode = value.Mode ?? "",
            negate = value.Negate,
            conditions = Map(value.Conditions, (item, index) => FromDto(item, context, $"{pointer}/conditions/{index}", diagnostics)),
            groups = Map(value.Groups, (item, index) => FromDto(item, context, $"{pointer}/groups/{index}", diagnostics)),
        };
    }

    internal static EquipmentAbilityConditionGroupJsonDto ToDto(EquipmentAbilityConditionGroupImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityConditionGroupJsonDto
        {
            Mode = value.mode,
            Negate = value.negate,
            Conditions = Map(value.conditions, static (item, _) => ToDto(item)),
            Groups = Map(value.groups, static (item, _) => ToDto(item)),
        };
    }


    internal static EquipmentAbilityConditionImportModel FromDto(
        EquipmentAbilityConditionJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityConditionImportModel
        {
            condition_id = value.ConditionId ?? "",
            kind = value.Kind ?? "",
            payload = FromDtoConditionPayload(value.Kind ?? "", value.Payload, context, $"{pointer}/payload", diagnostics),
        };
    }

    internal static EquipmentAbilityConditionJsonDto ToDto(EquipmentAbilityConditionImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityConditionJsonDto
        {
            ConditionId = value.condition_id,
            Kind = value.kind,
            Payload = ToDtoConditionPayload(value.payload),
        };
    }


    internal static EquipmentAbilityFactQueryImportModel FromDto(
        EquipmentAbilityFactQueryJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityFactQueryImportModel
        {
            query_kind = value.QueryKind ?? "",
            fact_id = value.FactId ?? "",
            subject = value.Subject ?? "",
            binding_id = value.BindingId ?? "",
            state_key = value.StateKey ?? "",
            status_id = value.StatusId ?? "",
            require_source_unit_match = value.RequireSourceUnitMatch,
            attribute_id = value.AttributeId ?? "",
            aggregation = value.Aggregation ?? "",
            value_kind = value.ValueKind ?? "",
            bool_literal = value.BoolLiteral,
            int_literal = value.IntLiteral,
            float_literal = value.FloatLiteral,
            string_name_literal = value.StringNameLiteral ?? "",
        };
    }

    internal static EquipmentAbilityFactQueryJsonDto ToDto(EquipmentAbilityFactQueryImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityFactQueryJsonDto
        {
            QueryKind = value.query_kind,
            FactId = value.fact_id,
            Subject = value.subject,
            BindingId = value.binding_id,
            StateKey = value.state_key,
            StatusId = value.status_id,
            RequireSourceUnitMatch = value.require_source_unit_match,
            AttributeId = value.attribute_id,
            Aggregation = value.aggregation,
            ValueKind = value.value_kind,
            BoolLiteral = value.bool_literal,
            IntLiteral = value.int_literal,
            FloatLiteral = value.float_literal,
            StringNameLiteral = value.string_name_literal,
        };
    }


    internal static DiceExpressionImportModel FromDto(
        DiceExpressionJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new DiceExpressionImportModel
        {
            terms = Map(value.Terms, (item, index) => FromDto(item, context, $"{pointer}/terms/{index}", diagnostics)),
            flat_bonus = value.FlatBonus,
            preview_policy = value.PreviewPolicy ?? "",
        };
    }

    internal static DiceExpressionJsonDto ToDto(DiceExpressionImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new DiceExpressionJsonDto
        {
            Terms = Map(value.terms, static (item, _) => ToDto(item)),
            FlatBonus = value.flat_bonus,
            PreviewPolicy = value.preview_policy,
        };
    }


    internal static DiceExpressionTermImportModel FromDto(
        DiceExpressionTermJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new DiceExpressionTermImportModel
        {
            dice_count = value.DiceCount,
            dice_sides = value.DiceSides,
            count_bonus_fact = value.CountBonusFact == null ? null! : FromDto(value.CountBonusFact, context, $"{pointer}/count_bonus_fact", diagnostics),
            count_bonus_multiplier = value.CountBonusMultiplier,
            max_dice_count = value.MaxDiceCount,
        };
    }

    internal static DiceExpressionTermJsonDto ToDto(DiceExpressionTermImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new DiceExpressionTermJsonDto
        {
            DiceCount = value.dice_count,
            DiceSides = value.dice_sides,
            CountBonusFact = value.count_bonus_fact == null ? null! : ToDto(value.count_bonus_fact),
            CountBonusMultiplier = value.count_bonus_multiplier,
            MaxDiceCount = value.max_dice_count,
        };
    }


    internal static EquipmentAbilityActionImportModel FromDto(
        EquipmentAbilityActionJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityActionImportModel
        {
            action_id = value.ActionId ?? "",
            kind = value.Kind ?? "",
            payload = FromDtoActionPayload(value.Kind ?? "", value.Payload, context, $"{pointer}/payload", diagnostics),
            condition_group = value.ConditionGroup == null ? null! : FromDto(value.ConditionGroup, context, $"{pointer}/condition_group", diagnostics),
            roll_gate = value.RollGate == null ? null! : FromDto(value.RollGate, context, $"{pointer}/roll_gate", diagnostics),
        };
    }

    internal static EquipmentAbilityActionJsonDto ToDto(EquipmentAbilityActionImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityActionJsonDto
        {
            ActionId = value.action_id,
            Kind = value.kind,
            Payload = ToDtoActionPayload(value.payload),
            ConditionGroup = value.condition_group == null ? null! : ToDto(value.condition_group),
            RollGate = value.roll_gate == null ? null! : ToDto(value.roll_gate),
        };
    }


    internal static EquipmentTemporalProgressModifierImportModel FromDto(
        EquipmentTemporalProgressModifierJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentTemporalProgressModifierImportModel
        {
            modifier_id = value.ModifierId ?? "",
            applies_to_action_progress = value.AppliesToActionProgress,
            applies_to_cast_progress = value.AppliesToCastProgress,
            save_dc = value.SaveDc,
            attribute_modifier_id = value.AttributeModifierId ?? "",
            success_rate_percent = value.SuccessRatePercent,
            failure_rate_percent = value.FailureRatePercent,
            label = value.Label,
        };
    }

    internal static EquipmentTemporalProgressModifierJsonDto ToDto(EquipmentTemporalProgressModifierImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentTemporalProgressModifierJsonDto
        {
            ModifierId = value.modifier_id,
            AppliesToActionProgress = value.applies_to_action_progress,
            AppliesToCastProgress = value.applies_to_cast_progress,
            SaveDc = value.save_dc,
            AttributeModifierId = value.attribute_modifier_id,
            SuccessRatePercent = value.success_rate_percent,
            FailureRatePercent = value.failure_rate_percent,
            Label = value.label,
        };
    }


    internal static EquipmentCognitionCeilingModifierImportModel FromDto(
        EquipmentCognitionCeilingModifierJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentCognitionCeilingModifierImportModel
        {
            modifier_id = value.ModifierId ?? "",
            cognition_ceiling = value.CognitionCeiling ?? "",
        };
    }

    internal static EquipmentCognitionCeilingModifierJsonDto ToDto(EquipmentCognitionCeilingModifierImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentCognitionCeilingModifierJsonDto
        {
            ModifierId = value.modifier_id,
            CognitionCeiling = value.cognition_ceiling,
        };
    }


    internal static EquipmentSlotWeightImportModel FromDto(
        EquipmentSlotWeightJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentSlotWeightImportModel
        {
            slot_id = value.SlotId ?? "",
            weight = value.Weight,
        };
    }

    internal static EquipmentSlotWeightJsonDto ToDto(EquipmentSlotWeightImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentSlotWeightJsonDto
        {
            SlotId = value.slot_id,
            Weight = value.weight,
        };
    }


    internal static EquipmentAcComponentMultiplierImportModel FromDto(
        EquipmentAcComponentMultiplierJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAcComponentMultiplierImportModel
        {
            ac_component_id = value.AcComponentId ?? "",
            multiplier_percent = value.MultiplierPercent,
            stack_mode = value.StackMode ?? "",
        };
    }

    internal static EquipmentAcComponentMultiplierJsonDto ToDto(EquipmentAcComponentMultiplierImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAcComponentMultiplierJsonDto
        {
            AcComponentId = value.ac_component_id,
            MultiplierPercent = value.multiplier_percent,
            StackMode = value.stack_mode,
        };
    }


    internal static EquipmentWeaponProfileOverlayImportModel FromDto(
        EquipmentWeaponProfileOverlayJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentWeaponProfileOverlayImportModel
        {
            overlay_id = value.OverlayId ?? "",
            priority = value.Priority,
            condition_group = value.ConditionGroup == null ? null! : FromDto(value.ConditionGroup, context, $"{pointer}/condition_group", diagnostics),
            require_equipped_weapon = value.RequireEquippedWeapon,
            required_profile_kind = value.RequiredProfileKind ?? "",
            required_weapon_families = MapStringNames(value.RequiredWeaponFamilies),
            required_weapon_type_ids = MapStringNames(value.RequiredWeaponTypeIds),
            attack_range_delta = value.AttackRangeDelta,
            min_attack_range = value.MinAttackRange,
            max_attack_range = value.MaxAttackRange,
            one_handed_dice_overlay = value.OneHandedDiceOverlay == null ? null! : FromDto(value.OneHandedDiceOverlay, context, $"{pointer}/one_handed_dice_overlay", diagnostics),
            two_handed_dice_overlay = value.TwoHandedDiceOverlay == null ? null! : FromDto(value.TwoHandedDiceOverlay, context, $"{pointer}/two_handed_dice_overlay", diagnostics),
            physical_damage_tag_override = value.PhysicalDamageTagOverride ?? "",
            material_override = value.MaterialOverride ?? "",
            grip_override = value.GripOverride ?? "",
            uses_two_hands_override = value.UsesTwoHandsOverride,
            is_versatile_override = value.IsVersatileOverride,
        };
    }

    internal static EquipmentWeaponProfileOverlayJsonDto ToDto(EquipmentWeaponProfileOverlayImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentWeaponProfileOverlayJsonDto
        {
            OverlayId = value.overlay_id,
            Priority = value.priority,
            ConditionGroup = value.condition_group == null ? null! : ToDto(value.condition_group),
            RequireEquippedWeapon = value.require_equipped_weapon,
            RequiredProfileKind = value.required_profile_kind,
            RequiredWeaponFamilies = MapStringNamesToText(value.required_weapon_families),
            RequiredWeaponTypeIds = MapStringNamesToText(value.required_weapon_type_ids),
            AttackRangeDelta = value.attack_range_delta,
            MinAttackRange = value.min_attack_range,
            MaxAttackRange = value.max_attack_range,
            OneHandedDiceOverlay = value.one_handed_dice_overlay == null ? null! : ToDto(value.one_handed_dice_overlay),
            TwoHandedDiceOverlay = value.two_handed_dice_overlay == null ? null! : ToDto(value.two_handed_dice_overlay),
            PhysicalDamageTagOverride = value.physical_damage_tag_override,
            MaterialOverride = value.material_override,
            GripOverride = value.grip_override,
            UsesTwoHandsOverride = value.uses_two_hands_override,
            IsVersatileOverride = value.is_versatile_override,
        };
    }


    internal static EquipmentWeaponDiceOverlayImportModel FromDto(
        EquipmentWeaponDiceOverlayJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentWeaponDiceOverlayImportModel
        {
            mode = value.Mode ?? "",
            dice_count_delta = value.DiceCountDelta,
            dice_sides_override = value.DiceSidesOverride,
            flat_bonus_delta = value.FlatBonusDelta,
            dice_override = value.DiceOverride == null ? null! : FromDto(value.DiceOverride, context, $"{pointer}/dice_override", diagnostics),
        };
    }

    internal static EquipmentWeaponDiceOverlayJsonDto ToDto(EquipmentWeaponDiceOverlayImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentWeaponDiceOverlayJsonDto
        {
            Mode = value.mode,
            DiceCountDelta = value.dice_count_delta,
            DiceSidesOverride = value.dice_sides_override,
            FlatBonusDelta = value.flat_bonus_delta,
            DiceOverride = value.dice_override == null ? null! : ToDto(value.dice_override),
        };
    }


    internal static EquipmentRollGateImportModel FromDto(
        EquipmentRollGateJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentRollGateImportModel
        {
            rng_stream = value.RngStream ?? "",
            roll = value.Roll == null ? null! : FromDto(value.Roll, context, $"{pointer}/roll", diagnostics),
            compare = value.Compare ?? "",
            threshold = value.Threshold,
        };
    }

    internal static EquipmentRollGateJsonDto ToDto(EquipmentRollGateImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentRollGateJsonDto
        {
            RngStream = value.rng_stream,
            Roll = value.roll == null ? null! : ToDto(value.roll),
            Compare = value.compare,
            Threshold = value.threshold,
        };
    }


    internal static EquipmentFatalInterceptImportModel FromDto(
        EquipmentFatalInterceptJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentFatalInterceptImportModel
        {
            intercept_id = value.InterceptId ?? "",
            resolution_order = value.ResolutionOrder,
            protection_priority = value.ProtectionPriority,
            usage_period_kind = value.UsagePeriodKind ?? "",
            max_attempts_per_period = value.MaxAttemptsPerPeriod,
            consume_on_attempt = value.ConsumeOnAttempt,
            roll_gate = value.RollGate == null ? null! : FromDto(value.RollGate, context, $"{pointer}/roll_gate", diagnostics),
            recovery_kind = value.RecoveryKind ?? "",
            recovery_dice = value.RecoveryDice == null ? null! : FromDto(value.RecoveryDice, context, $"{pointer}/recovery_dice", diagnostics),
            recovery_minimum_hp = value.RecoveryMinimumHp,
            upgrade_trait_id = value.UpgradeTraitId ?? "",
            upgraded_recovery_minimum_hp = value.UpgradedRecoveryMinimumHp,
            upgraded_safe_teleport_radius = value.UpgradedSafeTeleportRadius,
            origin_burst_skill_id = value.OriginBurstSkillId ?? "",
            recovery_percent_basis_points = value.RecoveryPercentBasisPoints,
            success_actions = Map(value.SuccessActions, (item, index) => FromDto(item, context, $"{pointer}/success_actions/{index}", diagnostics)),
        };
    }

    internal static EquipmentFatalInterceptJsonDto ToDto(EquipmentFatalInterceptImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentFatalInterceptJsonDto
        {
            InterceptId = value.intercept_id,
            ResolutionOrder = value.resolution_order,
            ProtectionPriority = value.protection_priority,
            UsagePeriodKind = value.usage_period_kind,
            MaxAttemptsPerPeriod = value.max_attempts_per_period,
            ConsumeOnAttempt = value.consume_on_attempt,
            RollGate = value.roll_gate == null ? null! : ToDto(value.roll_gate),
            RecoveryKind = value.recovery_kind,
            RecoveryDice = value.recovery_dice == null ? null! : ToDto(value.recovery_dice),
            RecoveryMinimumHp = value.recovery_minimum_hp,
            UpgradeTraitId = value.upgrade_trait_id,
            UpgradedRecoveryMinimumHp = value.upgraded_recovery_minimum_hp,
            UpgradedSafeTeleportRadius = value.upgraded_safe_teleport_radius,
            OriginBurstSkillId = value.origin_burst_skill_id,
            RecoveryPercentBasisPoints = value.recovery_percent_basis_points,
            SuccessActions = Map(value.success_actions, static (item, _) => ToDto(item)),
        };
    }


    internal static EquipmentMitigationAuraImportModel FromDto(
        EquipmentMitigationAuraJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentMitigationAuraImportModel
        {
            aura_id = value.AuraId ?? "",
            radius = value.Radius,
            target_team_filter = value.TargetTeamFilter ?? "",
            damage_tag = value.DamageTag ?? "",
            mitigation_tier = value.MitigationTier ?? "",
            label = value.Label,
            require_line_of_sight = value.RequireLineOfSight,
        };
    }

    internal static EquipmentMitigationAuraJsonDto ToDto(EquipmentMitigationAuraImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentMitigationAuraJsonDto
        {
            AuraId = value.aura_id,
            Radius = value.radius,
            TargetTeamFilter = value.target_team_filter,
            DamageTag = value.damage_tag,
            MitigationTier = value.mitigation_tier,
            Label = value.label,
            RequireLineOfSight = value.require_line_of_sight,
        };
    }

    internal static EquipmentMovementCostAuraImportModel FromDto(
        EquipmentMovementCostAuraJsonDto value
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentMovementCostAuraImportModel
        {
            aura_id = value.AuraId ?? "",
            radius = value.Radius,
            target_team_filter = value.TargetTeamFilter ?? "",
            move_cost_delta = value.MoveCostDelta,
            does_not_stack_with_status_ids = MapStringNames(value.DoesNotStackWithStatusIds),
            label = value.Label ?? "",
        };
    }

    internal static EquipmentMovementCostAuraJsonDto ToDto(
        EquipmentMovementCostAuraImportModel value
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentMovementCostAuraJsonDto
        {
            AuraId = value.aura_id,
            Radius = value.radius,
            TargetTeamFilter = value.target_team_filter,
            MoveCostDelta = value.move_cost_delta,
            DoesNotStackWithStatusIds = MapStringNamesToText(value.does_not_stack_with_status_ids),
            Label = value.label,
        };
    }


    internal static EquipmentMovementTrailImportModel FromDto(
        EquipmentMovementTrailJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentMovementTrailImportModel
        {
            trail_id = value.TrailId ?? "",
            replacement_group_id = value.ReplacementGroupId ?? "",
            priority = value.Priority,
            required_skill_id = value.RequiredSkillId ?? "",
            duration_tu = value.DurationTu,
            target_team_filter = value.TargetTeamFilter ?? "",
            damage_dice = value.DamageDice == null ? null! : FromDto(value.DamageDice, context, $"{pointer}/damage_dice", diagnostics),
            damage_tag = value.DamageTag ?? "",
            damage_tags = MapStringNames(value.DamageTags),
            display_name = value.DisplayName,
        };
    }

    internal static EquipmentMovementTrailJsonDto ToDto(EquipmentMovementTrailImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentMovementTrailJsonDto
        {
            TrailId = value.trail_id,
            ReplacementGroupId = value.replacement_group_id,
            Priority = value.priority,
            RequiredSkillId = value.required_skill_id,
            DurationTu = value.duration_tu,
            TargetTeamFilter = value.target_team_filter,
            DamageDice = value.damage_dice == null ? null! : ToDto(value.damage_dice),
            DamageTag = value.damage_tag,
            DamageTags = MapStringNamesToText(value.damage_tags),
            DisplayName = value.display_name,
        };
    }


    internal static EquipmentOutcomeTableImportModel FromDto(
        EquipmentOutcomeTableJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentOutcomeTableImportModel
        {
            table_id = value.TableId ?? "",
            roll = value.Roll == null ? null! : FromDto(value.Roll, context, $"{pointer}/roll", diagnostics),
            entries = Map(value.Entries, (item, index) => FromDto(item, context, $"{pointer}/entries/{index}", diagnostics)),
        };
    }

    internal static EquipmentOutcomeTableJsonDto ToDto(EquipmentOutcomeTableImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentOutcomeTableJsonDto
        {
            TableId = value.table_id,
            Roll = value.roll == null ? null! : ToDto(value.roll),
            Entries = Map(value.entries, static (item, _) => ToDto(item)),
        };
    }


    internal static EquipmentOutcomeEntryImportModel FromDto(
        EquipmentOutcomeEntryJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentOutcomeEntryImportModel
        {
            min_roll = value.MinRoll,
            max_roll = value.MaxRoll,
            actions = Map(value.Actions, (item, index) => FromDto(item, context, $"{pointer}/actions/{index}", diagnostics)),
        };
    }

    internal static EquipmentOutcomeEntryJsonDto ToDto(EquipmentOutcomeEntryImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentOutcomeEntryJsonDto
        {
            MinRoll = value.min_roll,
            MaxRoll = value.max_roll,
            Actions = Map(value.actions, static (item, _) => ToDto(item)),
        };
    }


    internal static EquipmentAbilityStateSchemaImportModel FromDto(
        EquipmentAbilityStateSchemaJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityStateSchemaImportModel
        {
            state_key = value.StateKey ?? "",
            owner_scope = value.OwnerScope ?? "",
            value_kind = value.ValueKind ?? "",
            initial_int_value = value.InitialIntValue,
            max_int_value = value.MaxIntValue,
            reset_timing = value.ResetTiming ?? "",
            persist_outside_battle = value.PersistOutsideBattle,
            visible_to_ui = value.VisibleToUi,
            sync_source_state_key = value.SyncSourceStateKey ?? "",
            sync_aggregation = value.SyncAggregation ?? "",
            sync_int_literal = value.SyncIntLiteral,
        };
    }

    internal static EquipmentAbilityStateSchemaJsonDto ToDto(EquipmentAbilityStateSchemaImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentAbilityStateSchemaJsonDto
        {
            StateKey = value.state_key,
            OwnerScope = value.owner_scope,
            ValueKind = value.value_kind,
            InitialIntValue = value.initial_int_value,
            MaxIntValue = value.max_int_value,
            ResetTiming = value.reset_timing,
            PersistOutsideBattle = value.persist_outside_battle,
            VisibleToUi = value.visible_to_ui,
            SyncSourceStateKey = value.sync_source_state_key,
            SyncAggregation = value.sync_aggregation,
            SyncIntLiteral = value.sync_int_literal,
        };
    }


    internal static EquipmentGrantedActionImportModel FromDto(
        EquipmentGrantedActionJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentGrantedActionImportModel
        {
            granted_action_id = value.GrantedActionId ?? "",
            granted_kind = value.GrantedKind ?? "",
            skill_id = value.SkillId ?? "",
            skill_level = value.SkillLevel,
            usage_period_kind = value.UsagePeriodKind ?? "",
            max_uses_per_period = value.MaxUsesPerPeriod,
            first_use_ap_discount = value.FirstUseApDiscount,
            usage_group_id = value.UsageGroupId ?? "",
            usage_owner_kind = value.UsageOwnerKind ?? "equipment_instance",
            display_category = value.DisplayCategory ?? "",
            display_priority = value.DisplayPriority,
            availability_conditions = value.AvailabilityConditions == null ? null! : FromDto(value.AvailabilityConditions, context, $"{pointer}/availability_conditions", diagnostics),
        };
    }

    internal static EquipmentGrantedActionJsonDto ToDto(EquipmentGrantedActionImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentGrantedActionJsonDto
        {
            GrantedActionId = value.granted_action_id,
            GrantedKind = value.granted_kind,
            SkillId = value.skill_id,
            SkillLevel = value.skill_level,
            UsagePeriodKind = value.usage_period_kind,
            MaxUsesPerPeriod = value.max_uses_per_period,
            FirstUseApDiscount = value.first_use_ap_discount,
            UsageGroupId = value.usage_group_id,
            UsageOwnerKind = value.usage_owner_kind,
            DisplayCategory = value.display_category,
            DisplayPriority = value.display_priority,
            AvailabilityConditions = value.availability_conditions == null ? null! : ToDto(value.availability_conditions),
        };
    }


    internal static EquipmentWorldEffectImportModel FromDto(
        EquipmentWorldEffectJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentWorldEffectImportModel
        {
            world_effect_id = value.WorldEffectId ?? "",
            trigger = value.Trigger ?? "",
            timing = value.Timing ?? "",
            condition_group = value.ConditionGroup == null ? null! : FromDto(value.ConditionGroup, context, $"{pointer}/condition_group", diagnostics),
            actions = Map(value.Actions, (item, index) => FromDto(item, context, $"{pointer}/actions/{index}", diagnostics)),
        };
    }

    internal static EquipmentWorldEffectJsonDto ToDto(EquipmentWorldEffectImportModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new EquipmentWorldEffectJsonDto
        {
            WorldEffectId = value.world_effect_id,
            Trigger = value.trigger,
            Timing = value.timing,
            ConditionGroup = value.condition_group == null ? null! : ToDto(value.condition_group),
            Actions = Map(value.actions, static (item, _) => ToDto(item)),
        };
    }

    private static IReadOnlyList<TOut> Map<TIn, TOut>(IEnumerable<TIn>? values, Func<TIn, int, TOut> map)
    {
        if (values == null)
            return Array.Empty<TOut>();
        var result = new List<TOut>();
        int index = 0;
        foreach (TIn value in values)
        {
            if (value != null)
                result.Add(map(value, index));
            index += 1;
        }
        return result.AsReadOnly();
    }


    private static IReadOnlyList<string> MapStringNames(IEnumerable<string>? values)
    {
        if (values == null)
            return Array.Empty<string>();
        var result = new List<string>();
        foreach (string value in values)
            result.Add(value ?? "");
        return result.AsReadOnly();
    }

    private static IReadOnlyList<string> MapStringNamesToText(IEnumerable<string>? values)
    {
        if (values == null)
            return Array.Empty<string>();
        return new List<string>(values).AsReadOnly();
    }



    // Kind routing (strict DTO + named conversion) is generated from the contract manifest;
    // the error policy for non-object, unknown-kind and mismatched payloads stays here.
    private static IEquipmentAbilityConditionPayloadImportModel FromDtoConditionPayload(
        string kind,
        object payload,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        if (payload is not JsonElement element || element.ValueKind != JsonValueKind.Object)
        {
            diagnostics.Add(new ContentJsonDiagnostic(EquipmentAbilityJsonImportRules.InvalidPayload, "Payload must be an object.", context.SourceLabel, pointer));
            return new HasStatusConditionPayloadImportModel();
        }
        string payloadFailureDetail = "";
        try
        {
            if (!TryFromDtoConditionPayload(kind ?? "", element, context, pointer, diagnostics, out IEquipmentAbilityConditionPayloadImportModel? import))
                diagnostics.Add(new ContentJsonDiagnostic(EquipmentAbilityJsonImportRules.UnknownKind, "Handler kind is not registered.", context.SourceLabel, pointer[..Math.Max(pointer.Length - 8, 0)] + "/kind", Actual: kind ?? ""));
            else if (import != null)
                return import;
        }
        catch (JsonException exception)
        {
            // exception.Path/Message 是唯一能指出具体是哪个属性不匹配的信息，丢掉它诊断就
            // 只剩一句"payload 不匹配"，作者无从下手。
            payloadFailureDetail = $" {exception.Path}: {exception.Message}";
        }
        diagnostics.Add(new ContentJsonDiagnostic(EquipmentAbilityJsonImportRules.InvalidPayload, "Payload does not match the strict DTO registered for its kind." + payloadFailureDetail, context.SourceLabel, pointer));
        return new HasStatusConditionPayloadImportModel();
    }

    private static IEquipmentAbilityActionPayloadImportModel FromDtoActionPayload(
        string kind,
        object payload,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        if (payload is not JsonElement element || element.ValueKind != JsonValueKind.Object)
        {
            diagnostics.Add(new ContentJsonDiagnostic(EquipmentAbilityJsonImportRules.InvalidPayload, "Payload must be an object.", context.SourceLabel, pointer));
            return new AddDamageDiceActionPayloadImportModel();
        }
        string payloadFailureDetail = "";
        try
        {
            if (!TryFromDtoActionPayload(kind ?? "", element, context, pointer, diagnostics, out IEquipmentAbilityActionPayloadImportModel? import))
                diagnostics.Add(new ContentJsonDiagnostic(EquipmentAbilityJsonImportRules.UnknownKind, "Handler kind is not registered.", context.SourceLabel, pointer[..Math.Max(pointer.Length - 8, 0)] + "/kind", Actual: kind ?? ""));
            else if (import != null)
                return import;
        }
        catch (JsonException exception)
        {
            payloadFailureDetail = $" {exception.Path}: {exception.Message}";
        }
        diagnostics.Add(new ContentJsonDiagnostic(EquipmentAbilityJsonImportRules.InvalidPayload, "Payload does not match the strict DTO registered for its kind." + payloadFailureDetail, context.SourceLabel, pointer));
        return new AddDamageDiceActionPayloadImportModel();
    }

}
