using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static EquipmentAbilityContentPackDefinition ProjectPack(
        EquipmentAbilityContentPackImportModel source,
        IReadOnlyList<EquipmentAbilityBindingDefinition> bindings
    )
    {
        return new EquipmentAbilityContentPackDefinition
        {
            PackId = source.pack_id,
            SchemaVersion = source.schema_version,
            LoadOrder = source.load_order,
            Dependencies = CopyStringNames(source.dependencies),
            Bindings = new ReadOnlyCollection<EquipmentAbilityBindingDefinition>(
                new List<EquipmentAbilityBindingDefinition>(bindings)
            ),
        };
    }

    internal static EquipmentAbilityBindingDefinition ProjectBinding(EquipmentAbilityBindingImportModel source)
    {
        return new EquipmentAbilityBindingDefinition
        {
            HuntProfiles = ProjectHuntProfiles(source.hunt_profiles),
            IlluminationAuras = ProjectIlluminationAuras(source.illumination_auras),
            MovingAreas = ProjectMovingAreas(source.moving_areas),
            SpatialProfiles = ProjectSpatialProfiles(source.spatial_profiles),
            GrantedResourceRecoveries = ProjectGrantedResourceRecoveries(source.granted_resource_recoveries),
            TemporarySkillProfiles = ProjectTemporarySkillProfiles(source.temporary_skill_profiles),
            MindReadProfiles = ProjectMindReadProfiles(source.mind_read_profiles),
            SpellAbsorptionProfiles = ProjectSpellAbsorptionProfiles(source.spell_absorption_profiles),
            PredeterminedRollProfiles = ProjectPredeterminedRollProfiles(
                source.predetermined_roll_profiles
            ),
            ImmunityRecoveries = ProjectImmunityRecoveries(source.immunity_recoveries),
            BindingId = source.binding_id,
            Retaliations = ProjectRetaliations(source.retaliations),
            AttackAttemptRetaliations = ProjectAttackAttemptRetaliations(source.attack_attempt_retaliations),
            TraitId = source.trait_id,
            OverrideMode = TryParseOverrideMode(source.override_mode, out var mode)
                ? mode
                : EquipmentAbilityBindingOverrideMode.Add,
            ReplacesBindingId = source.replaces_binding_id,
            AllowedSourceKinds = ProjectSourceKinds(source.allowed_source_kinds),
            RequiredTraitCategories = CopyStringNameSet(source.required_trait_categories),
            RequiredEffectiveTraitIds = CopyStringNameSet(source.required_effective_trait_ids),
            ExcludedEffectiveTraitIds = CopyStringNameSet(source.excluded_effective_trait_ids),
            RequiredItemTags = CopyStringNameSet(source.required_item_tags),
            SupportedEquipmentTypeIds = CopyStringNameSet(source.supported_equipment_type_ids),
            ActivationStatusId = source.activation_status_id,
            ChargeRangeBonus = Math.Max(source.charge_range_bonus, 0),
            ChargeProfiles = ProjectChargeProfiles(source.charge_profiles),
            BattleResourceProfiles = ProjectBattleResourceProfiles(source.battle_resource_profiles),
            NormalWeaponHitBonuses = ProjectNormalWeaponHitBonuses(source.normal_weapon_hit_bonuses),
            MeleeBursts = ProjectMeleeBursts(source.melee_bursts),
            DamageResonances = ProjectDamageResonances(source.damage_resonances),
            TemporalProfiles = ProjectTemporalProfiles(source.temporal_profiles),
            StealthProfiles = ProjectStealthProfiles(source.stealth_profiles),
            ExplorationModifiers = ProjectExplorationModifiers(source.exploration_modifiers),
            SaveModifiers = ProjectSaveModifiers(source.save_modifiers),
            CheckAuras = ProjectCheckAuras(source.check_auras),
            TemporaryHitPoints = ProjectTemporaryHitPoints(source.temporary_hit_points),
            DefenseProfiles = ProjectDefenseProfiles(source.defense_profiles),
            StateSchemas = ProjectStateSchemas(source.state_schemas),
            Reactions = ProjectReactions(source.reactions),
            FatalIntercepts = ProjectFatalIntercepts(source.fatal_intercepts),
            MitigationAuras = ProjectMitigationAuras(source.mitigation_auras),
            RescueRelocations = ProjectRescueRelocations(source.rescue_relocations),
            SpellModifiers = ProjectSpellModifiers(source.spell_modifiers),
            RangedModifiers = ProjectRangedModifiers(source.ranged_modifiers),
            EnvironmentalModifiers = ProjectEnvironmentalModifiers(source.environmental_modifiers),
            IncomingDamageConversions = ProjectIncomingDamageConversions(source.incoming_damage_conversions),
            MovementCostAuras = ProjectMovementCostAuras(source.movement_cost_auras),
            IgnoredTerrainMoveCostSurcharges = CopyStringNameSet(
                source.ignored_terrain_move_cost_surcharges
            ),
            MovementTrails = ProjectMovementTrails(source.movement_trails),
            GrantedActions = ProjectGrantedActions(source.granted_actions),
            TemporalProgressModifiers = ProjectTemporalProgressModifiers(
                source.binding_id,
                source.temporal_progress_modifiers
            ),
            CognitionCeilingModifiers =
                ProjectCognitionCeilingModifiers(
                    source.binding_id,
                    source.cognition_ceiling_modifiers
                ),
            WeaponProfileOverlays = ProjectWeaponProfileOverlays(source.weapon_profile_overlays),
            WorldEffects = ProjectWorldEffects(source.world_effects),
        };
    }

    private static IReadOnlyList<EquipmentFatalInterceptDefinition> ProjectFatalIntercepts(
        IReadOnlyList<EquipmentFatalInterceptImportModel> values
    )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentFatalInterceptDefinition>();

        var result = new List<EquipmentFatalInterceptDefinition>();
        foreach (EquipmentFatalInterceptImportModel value in values)
        {
            if (value == null)
                continue;
            EquipmentAbilityUsagePeriodKinds.TryParse(
                value.usage_period_kind,
                out EquipmentAbilityUsagePeriodKind usagePeriodKind
            );
            result.Add(
                new EquipmentFatalInterceptDefinition
                {
                    InterceptId = value.intercept_id,
                    ResolutionOrder = value.resolution_order,
                    ProtectionPriority = value.protection_priority,
                    UsagePeriodKind = usagePeriodKind,
                    MaxAttemptsPerPeriod = value.max_attempts_per_period,
                    ConsumeOnAttempt = value.consume_on_attempt,
                    RollGate = ProjectRollGate(value.roll_gate),
                    RecoveryKind = TryParseFatalInterceptRecoveryKind(
                        value.recovery_kind,
                        out EquipmentFatalInterceptRecoveryKind recoveryKind
                    )
                        ? recoveryKind
                        : EquipmentFatalInterceptRecoveryKind.HpDice,
                    RecoveryDice = ProjectDice(value.recovery_dice),
                    RecoveryMinimumHp = value.recovery_minimum_hp,
                    UpgradeTraitId = value.upgrade_trait_id,
                    UpgradedRecoveryMinimumHp = value.upgraded_recovery_minimum_hp,
                    UpgradedSafeTeleportRadius = value.upgraded_safe_teleport_radius,
                    OriginBurstSkillId = value.origin_burst_skill_id,
                    RecoveryPercentBasisPoints = value.recovery_percent_basis_points,
                    SuccessActions = ProjectActions(value.success_actions),
                }
            );
        }
        return result.Count > 0
            ? new ReadOnlyCollection<EquipmentFatalInterceptDefinition>(result)
            : Array.Empty<EquipmentFatalInterceptDefinition>();
    }

    private static IReadOnlyList<EquipmentMitigationAuraDefinition> ProjectMitigationAuras(
        IReadOnlyList<EquipmentMitigationAuraImportModel> values
    )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentMitigationAuraDefinition>();
        var result = new List<EquipmentMitigationAuraDefinition>();
        foreach (EquipmentMitigationAuraImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentMitigationAuraDefinition
                {
                    AuraId = value.aura_id,
                    Radius = Math.Max(value.radius, 0),
                    TargetTeamFilter = value.target_team_filter,
                    DamageTag = value.damage_tag,
                    MitigationTier = value.mitigation_tier,
                    Label = value.label ?? "",
                    RequireLineOfSight = value.require_line_of_sight,
                }
            );
        }
        return result.Count == 0
            ? Array.Empty<EquipmentMitigationAuraDefinition>()
            : new ReadOnlyCollection<EquipmentMitigationAuraDefinition>(result);
    }

    private static IReadOnlyList<EquipmentMovementTrailDefinition> ProjectMovementTrails(
        IReadOnlyList<EquipmentMovementTrailImportModel> values
    )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentMovementTrailDefinition>();
        var result = new List<EquipmentMovementTrailDefinition>();
        foreach (EquipmentMovementTrailImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentMovementTrailDefinition
                {
                    TrailId = value.trail_id,
                    ReplacementGroupId = value.replacement_group_id,
                    Priority = value.priority,
                    RequiredSkillId = value.required_skill_id,
                    DurationTu = value.duration_tu,
                    TargetTeamFilter = value.target_team_filter,
                    DamageDice = ProjectDice(value.damage_dice),
                    DamageTag = value.damage_tag,
                    DamageTags = CopyStringNames(value.damage_tags),
                    DisplayName = value.display_name ?? "",
                }
            );
        }
        return result.Count == 0
            ? Array.Empty<EquipmentMovementTrailDefinition>()
            : new ReadOnlyCollection<EquipmentMovementTrailDefinition>(result);
    }

    private static IReadOnlyList<EquipmentMovementCostAuraDefinition> ProjectMovementCostAuras(
        IReadOnlyList<EquipmentMovementCostAuraImportModel> values
    )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentMovementCostAuraDefinition>();
        var result = new List<EquipmentMovementCostAuraDefinition>();
        foreach (EquipmentMovementCostAuraImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentMovementCostAuraDefinition
                {
                    AuraId = value.aura_id,
                    Radius = Math.Max(value.radius, 0),
                    TargetTeamFilter = value.target_team_filter,
                    MoveCostDelta = value.move_cost_delta,
                    DoesNotStackWithStatusIds = CopyStringNames(
                        value.does_not_stack_with_status_ids
                    ),
                    Label = value.label ?? "",
                }
            );
        }
        return result.Count == 0
            ? Array.Empty<EquipmentMovementCostAuraDefinition>()
            : new ReadOnlyCollection<EquipmentMovementCostAuraDefinition>(result);
    }

    private static IReadOnlyList<EquipmentTemporalProgressModifierDefinition> ProjectTemporalProgressModifiers(
        StringName bindingId,
        IReadOnlyList<EquipmentTemporalProgressModifierImportModel> values
    )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentTemporalProgressModifierDefinition>();
        var result = new List<EquipmentTemporalProgressModifierDefinition>();
        foreach (EquipmentTemporalProgressModifierImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentTemporalProgressModifierDefinition
                {
                    ModifierId = value.modifier_id,
                    BindingId = bindingId,
                    AppliesToActionProgress = value.applies_to_action_progress,
                    AppliesToCastProgress = value.applies_to_cast_progress,
                    SaveDc = Math.Max(value.save_dc, 0),
                    AttributeModifierId = value.attribute_modifier_id,
                    SuccessRatePercent = Math.Max(value.success_rate_percent, 0),
                    FailureRatePercent = Math.Max(value.failure_rate_percent, 0),
                    Label = value.label ?? "",
                }
            );
        }
        return result.Count > 0
            ? new ReadOnlyCollection<EquipmentTemporalProgressModifierDefinition>(result)
            : Array.Empty<EquipmentTemporalProgressModifierDefinition>();
    }

    private static
        IReadOnlyList<EquipmentCognitionCeilingModifierDefinition>
            ProjectCognitionCeilingModifiers(
                StringName bindingId,
                IReadOnlyList<
                    EquipmentCognitionCeilingModifierImportModel
                > values
            )
    {
        if (values == null || values.Count == 0)
        {
            return Array.Empty<
                EquipmentCognitionCeilingModifierDefinition
            >();
        }
        var result =
            new List<
                EquipmentCognitionCeilingModifierDefinition
            >();
        foreach (
            EquipmentCognitionCeilingModifierImportModel value in values
        )
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentCognitionCeilingModifierDefinition
                {
                    ModifierId = value.modifier_id,
                    BindingId = bindingId,
                    CognitionCeiling =
                        BattleCognitionContentRules.ToKind(
                            value.cognition_ceiling
                        ),
                }
            );
        }
        return new ReadOnlyCollection<
            EquipmentCognitionCeilingModifierDefinition
        >(result);
    }

    private static IReadOnlySet<StringName> ProjectSourceKinds(
        IReadOnlyList<string> values
    )
    {
        var result = new HashSet<StringName>();
        foreach (string value in values)
        {
            TraitSourceKind kind = TraitContentRules.ToSourceKind(value);
            if (
                kind == TraitSourceKind.EquipmentFixed
                || kind == TraitSourceKind.EquipmentRoll
                || kind == TraitSourceKind.GearSetThreshold
            )
                result.Add(TraitContentRules.ToStringName(kind));
        }
        return EquipmentAbilityReadOnlySet<StringName>.From(result);
    }

    private static IReadOnlyList<EquipmentAbilityStateSchemaDefinition> ProjectStateSchemas(
        IReadOnlyList<EquipmentAbilityStateSchemaImportModel> values
    )
    {
        var result = new List<EquipmentAbilityStateSchemaDefinition>();
        foreach (EquipmentAbilityStateSchemaImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentAbilityStateSchemaDefinition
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
                }
            );
        }
        return new ReadOnlyCollection<EquipmentAbilityStateSchemaDefinition>(result);
    }

    private static IReadOnlyList<EquipmentAbilityReactionDefinition> ProjectReactions(
        IReadOnlyList<EquipmentAbilityReactionImportModel> values
    )
    {
        var result = new List<EquipmentAbilityReactionDefinition>();
        foreach (EquipmentAbilityReactionImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentAbilityReactionDefinition
                {
                    ReactionId = value.reaction_id,
                    Trigger = TryParseTrigger(value.trigger, out var trigger)
                        ? trigger
                        : EquipmentAbilityTriggerKind.OnHit,
                    Timing = TryParseTiming(value.timing, out var timing)
                        ? timing
                        : EquipmentAbilityTimingKind.AfterHit,
                    Priority = value.priority,
                    OnceScope = value.once_scope,
                    CooldownTu = Math.Max(value.cooldown_tu, 0),
                    Radius = Math.Max(value.radius, 0),
                    TargetTeamFilter = ProgressionDataUtils.to_string_name(
                        value.target_team_filter ?? ""
                    ),
                    RequiresPlayerConfirmation = value.requires_player_confirmation,
                    ConditionGroup = ProjectConditionGroup(value.condition_group),
                    RollGate = ProjectRollGate(value.roll_gate),
                    OutcomeTable = ProjectOutcomeTable(value.outcome_table),
                    ProjectedEffectCategories = CopyStringNames(value.projected_effect_categories),
                    Actions = ProjectActions(value.actions),
                }
            );
        }
        return new ReadOnlyCollection<EquipmentAbilityReactionDefinition>(result);
    }

    private static EquipmentConditionGroupDefinition ProjectConditionGroup(
        EquipmentAbilityConditionGroupImportModel value
    )
    {
        if (value == null)
            return null;
        var conditions = new List<EquipmentAbilityConditionDefinition>();
        foreach (EquipmentAbilityConditionImportModel condition in value.conditions)
        {
            if (condition == null)
                continue;
            conditions.Add(
                new EquipmentAbilityConditionDefinition
                {
                    ConditionId = condition.condition_id,
                    Kind = ParseConditionKind(condition.kind),
                    PayloadDefinition = ProjectConditionPayload(condition.payload),
                }
            );
        }
        var groups = new List<EquipmentConditionGroupDefinition>();
        foreach (EquipmentAbilityConditionGroupImportModel group in value.groups)
        {
            if (group == null)
                continue;
            EquipmentConditionGroupDefinition projected = ProjectConditionGroup(group);
            if (projected != null)
                groups.Add(projected);
        }
        return new EquipmentConditionGroupDefinition
        {
            Mode = value.mode,
            Negate = value.negate,
            Conditions = new ReadOnlyCollection<EquipmentAbilityConditionDefinition>(conditions),
            Groups = new ReadOnlyCollection<EquipmentConditionGroupDefinition>(groups),
        };
    }

    // Kind routing and the field-by-field payload projections are generated from the contract
    // manifest; the named field conversions it references stay here.
    private static StringName ProjectDamageTypeMode(string value) =>
        EquipmentAbilityDamageTypeModeContentRules.ToStringName(
            EquipmentAbilityDamageTypeModeContentRules.ToKind(value)
        );

    private static EquipmentHealingCapKind ProjectHealingCapKind(string value) =>
        EquipmentHealingCapContentRules.TryParse(value, out var capKind) ? capKind : throw new InvalidOperationException("Invalid healing cap kind");

    private static int? ClampMirrorStatusHealMultiplierPercent(int? value) =>
        value.HasValue ? Math.Clamp(value.Value, 0, 100) : null;

    private static IReadOnlyList<EquipmentAbilityActionDefinition> ProjectActions(
        IReadOnlyList<EquipmentAbilityActionImportModel> values
    )
    {
        var result = new List<EquipmentAbilityActionDefinition>();
        foreach (EquipmentAbilityActionImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentAbilityActionDefinition
                {
                    ActionId = value.action_id,
                    Kind = ParseActionKind(value.kind),
                    PayloadDefinition = ProjectActionPayload(value.payload),
                    ConditionGroup = ProjectConditionGroup(value.condition_group),
                    RollGate = ProjectRollGate(value.roll_gate),
                }
            );
        }
        return new ReadOnlyCollection<EquipmentAbilityActionDefinition>(result);
    }

    private static IReadOnlyList<EquipmentAcComponentMultiplierDefinition> ProjectAcComponentMultipliers(
        IReadOnlyList<EquipmentAcComponentMultiplierImportModel> values
    )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentAcComponentMultiplierDefinition>();
        var result = new List<EquipmentAcComponentMultiplierDefinition>();
        foreach (EquipmentAcComponentMultiplierImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentAcComponentMultiplierDefinition
                {
                    AcComponentId = value.ac_component_id,
                    MultiplierPercent = value.multiplier_percent,
                    StackMode = value.stack_mode,
                }
            );
        }
        return result.Count > 0
            ? new ReadOnlyCollection<EquipmentAcComponentMultiplierDefinition>(result)
            : Array.Empty<EquipmentAcComponentMultiplierDefinition>();
    }

    private static DiceExpressionDefinition ProjectDice(DiceExpressionImportModel value)
    {
        if (value == null)
            return null;
        var terms = new List<DiceExpressionTermDefinition>();
        foreach (DiceExpressionTermImportModel term in value.terms)
        {
            if (term == null)
                continue;
            terms.Add(
                new DiceExpressionTermDefinition
                {
                    DiceCount = term.dice_count,
                    DiceSides = term.dice_sides,
                    CountBonusFact = ProjectFactQuery(term.count_bonus_fact),
                    CountBonusMultiplier = term.count_bonus_multiplier,
                    MaxDiceCount = term.max_dice_count,
                }
            );
        }
        return new DiceExpressionDefinition
        {
            Terms = new ReadOnlyCollection<DiceExpressionTermDefinition>(terms),
            FlatBonus = value.flat_bonus,
            PreviewPolicy = value.preview_policy,
        };
    }

    private static EquipmentAbilityFactQueryDefinition ProjectFactQuery(EquipmentAbilityFactQueryImportModel value)
    {
        if (value == null)
            return null;
        return new EquipmentAbilityFactQueryDefinition
        {
            QueryKind = value.query_kind,
            FactId = ParseFactKind(value.query_kind, value.fact_id),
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

    private static EquipmentRollGateDefinition ProjectRollGate(EquipmentRollGateImportModel value)
    {
        return value == null
            ? null
            : new EquipmentRollGateDefinition
            {
                RngStream = value.rng_stream,
                Roll = ProjectDice(value.roll),
                Compare = value.compare,
                Threshold = value.threshold,
            };
    }

    private static EquipmentOutcomeTableDefinition ProjectOutcomeTable(EquipmentOutcomeTableImportModel value)
    {
        if (value == null)
            return null;
        var entries = new List<EquipmentOutcomeEntryDefinition>();
        foreach (EquipmentOutcomeEntryImportModel entry in value.entries)
        {
            if (entry == null)
                continue;
            entries.Add(
                new EquipmentOutcomeEntryDefinition
                {
                    MinRoll = entry.min_roll,
                    MaxRoll = entry.max_roll,
                    Actions = ProjectActions(entry.actions),
                }
            );
        }
        return new EquipmentOutcomeTableDefinition
        {
            TableId = value.table_id,
            Roll = ProjectDice(value.roll),
            Entries = new ReadOnlyCollection<EquipmentOutcomeEntryDefinition>(entries),
        };
    }

    private static IReadOnlyList<EquipmentGrantedActionDefinition> ProjectGrantedActions(
        IReadOnlyList<EquipmentGrantedActionImportModel> values
    )
    {
        var result = new List<EquipmentGrantedActionDefinition>();
        foreach (EquipmentGrantedActionImportModel value in values)
        {
            if (value == null)
                continue;
            EquipmentAbilityUsagePeriodKinds.TryParse(
                value.usage_period_kind,
                out EquipmentAbilityUsagePeriodKind usagePeriodKind
            );
            result.Add(
                new EquipmentGrantedActionDefinition
                {
                    GrantedActionId = value.granted_action_id,
                    GrantedKind = TryParseGrantedKind(value.granted_kind, out var grantedKind)
                        ? grantedKind
                        : EquipmentGrantedActionKind.Skill,
                    SkillId = value.skill_id,
                    SkillLevel = value.skill_level,
                    UsagePeriodKind = usagePeriodKind,
                    MaxUsesPerPeriod = value.max_uses_per_period,
                    FirstUseApDiscount = value.first_use_ap_discount,
                    UsageGroupId = value.usage_group_id,
                    UsageOwnerKind = EquipmentAbilityUsageOwnerKinds.TryParse(value.usage_owner_kind, out var usageOwner)
                        ? usageOwner : throw new InvalidOperationException("Invalid equipment usage owner kind."),
                    DisplayCategory = value.display_category,
                    DisplayPriority = value.display_priority,
                    AvailabilityConditions = ProjectConditionGroup(value.availability_conditions),
                }
            );
        }
        return new ReadOnlyCollection<EquipmentGrantedActionDefinition>(result);
    }

    private static IReadOnlyList<EquipmentWeaponProfileOverlayDefinition> ProjectWeaponProfileOverlays(
        IReadOnlyList<EquipmentWeaponProfileOverlayImportModel> values
    )
    {
        var result = new List<EquipmentWeaponProfileOverlayDefinition>();
        foreach (EquipmentWeaponProfileOverlayImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentWeaponProfileOverlayDefinition
                {
                    OverlayId = value.overlay_id,
                    Priority = value.priority,
                    ConditionGroup = ProjectConditionGroup(value.condition_group),
                    RequireEquippedWeapon = value.require_equipped_weapon,
                    RequiredWeaponFamilies = CopyStringNameSet(value.required_weapon_families),
                    RequiredWeaponTypeIds = CopyStringNameSet(value.required_weapon_type_ids),
                    AttackRangeDelta = value.attack_range_delta,
                    MinAttackRange = value.min_attack_range,
                    MaxAttackRange = value.max_attack_range,
                    OneHandedDiceOverlay = ProjectWeaponDiceOverlay(value.one_handed_dice_overlay),
                    TwoHandedDiceOverlay = ProjectWeaponDiceOverlay(value.two_handed_dice_overlay),
                    PhysicalDamageTagOverride = value.physical_damage_tag_override,
                    MaterialOverride = WeaponMaterialContentRules.Parse(value.material_override),
                    GripOverride = value.grip_override,
                    UsesTwoHandsOverride = value.uses_two_hands_override,
                    IsVersatileOverride = value.is_versatile_override,
                }
            );
        }
        return new ReadOnlyCollection<EquipmentWeaponProfileOverlayDefinition>(result);
    }

    private static EquipmentWeaponDiceOverlayDefinition ProjectWeaponDiceOverlay(
        EquipmentWeaponDiceOverlayImportModel value
    )
    {
        return value == null
            ? null
            : new EquipmentWeaponDiceOverlayDefinition
            {
                Mode = TryParseWeaponDiceOverlayMode(value.mode, out var mode)
                    ? mode
                    : EquipmentWeaponDiceOverlayModeKind.None,
                DiceCountDelta = value.dice_count_delta,
                DiceSidesOverride = value.dice_sides_override,
                FlatBonusDelta = value.flat_bonus_delta,
                DiceOverride = ProjectDice(value.dice_override),
            };
    }

    internal static bool TryParseWeaponDiceOverlayMode(
        StringName value,
        out EquipmentWeaponDiceOverlayModeKind mode
    )
    {
        if (value == "" || value == "none")
        {
            mode = EquipmentWeaponDiceOverlayModeKind.None;
            return true;
        }
        if (value == "add")
        {
            mode = EquipmentWeaponDiceOverlayModeKind.Add;
            return true;
        }
        if (value == "override")
        {
            mode = EquipmentWeaponDiceOverlayModeKind.Override;
            return true;
        }
        mode = EquipmentWeaponDiceOverlayModeKind.None;
        return false;
    }

    private static IReadOnlyList<EquipmentWorldEffectDefinition> ProjectWorldEffects(
        IReadOnlyList<EquipmentWorldEffectImportModel> values
    )
    {
        var result = new List<EquipmentWorldEffectDefinition>();
        foreach (EquipmentWorldEffectImportModel value in values)
        {
            if (value == null)
                continue;
            result.Add(
                new EquipmentWorldEffectDefinition
                {
                    WorldEffectId = value.world_effect_id,
                    Trigger = TryParseTrigger(value.trigger, out var trigger)
                        ? trigger
                        : EquipmentAbilityTriggerKind.OnHit,
                    Timing = TryParseTiming(value.timing, out var timing)
                        ? timing
                        : EquipmentAbilityTimingKind.AfterHit,
                    ConditionGroup = ProjectConditionGroup(value.condition_group),
                    Actions = ProjectActions(value.actions),
                }
            );
        }
        return new ReadOnlyCollection<EquipmentWorldEffectDefinition>(result);
    }

    private static IReadOnlyList<StringName> CopyStringNames(
        IReadOnlyList<string> values
    )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<StringName>();
        var result = new List<StringName>();
        foreach (string value in values)
        {
            if (value != "")
                result.Add(value);
        }
        return result.Count > 0 ? new ReadOnlyCollection<StringName>(result) : Array.Empty<StringName>();
    }

    private static IReadOnlyList<EquipmentSlotWeightDefinition> ProjectSlotWeights(
        IReadOnlyList<EquipmentSlotWeightImportModel> values
    )
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentSlotWeightDefinition>();
        var result = new List<EquipmentSlotWeightDefinition>();
        HashSet<StringName> seen = new();
        foreach (EquipmentSlotWeightImportModel value in values)
        {
            if (
                value == null
                || value.slot_id == ""
                || value.weight <= 0
                || !seen.Add(value.slot_id)
            )
            {
                continue;
            }
            result.Add(
                new EquipmentSlotWeightDefinition
                {
                    SlotId = value.slot_id,
                    Weight = value.weight,
                }
            );
        }
        return result.Count > 0
            ? new ReadOnlyCollection<EquipmentSlotWeightDefinition>(result)
            : Array.Empty<EquipmentSlotWeightDefinition>();
    }

    private static IReadOnlySet<StringName> CopyStringNameSet(
        IReadOnlyList<string> values
    )
    {
        var result = new HashSet<StringName>();
        if (values == null)
            return EquipmentAbilityReadOnlySet<StringName>.Empty;
        foreach (string value in values)
        {
            if (value != "")
                result.Add(value);
        }
        return EquipmentAbilityReadOnlySet<StringName>.From(result);
    }

    internal static bool TryParseOverrideMode(
        StringName value,
        out EquipmentAbilityBindingOverrideMode mode
    )
    {
        if (value == "" || value == "add")
        {
            mode = EquipmentAbilityBindingOverrideMode.Add;
            return true;
        }
        if (value == "replace_binding")
        {
            mode = EquipmentAbilityBindingOverrideMode.ReplaceBinding;
            return true;
        }
        mode = EquipmentAbilityBindingOverrideMode.Add;
        return false;
    }

    internal static bool TryParseTrigger(StringName value, out EquipmentAbilityTriggerKind trigger)
    {
        if (value == "on_hit")
        {
            trigger = EquipmentAbilityTriggerKind.OnHit;
            return true;
        }
        if (value == "on_attack_hit")
        {
            trigger = EquipmentAbilityTriggerKind.OnAttackHit;
            return true;
        }
        if (value == "on_kill")
        {
            trigger = EquipmentAbilityTriggerKind.OnKill;
            return true;
        }
        if (value == "on_granted_skill_used")
        {
            trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed;
            return true;
        }
        if (value == "on_turn_end")
        {
            trigger = EquipmentAbilityTriggerKind.OnTurnEnd;
            return true;
        }
        if (value == "on_damage_roll")
        {
            trigger = EquipmentAbilityTriggerKind.OnDamageRoll;
            return true;
        }
        if (value == "on_damage_applied")
        {
            trigger = EquipmentAbilityTriggerKind.OnDamageApplied;
            return true;
        }
        if (value == "on_damage_taken_finalized")
        {
            trigger = EquipmentAbilityTriggerKind.OnDamageTakenFinalized;
            return true;
        }
        if (value == "on_qualified_command_damage")
        {
            trigger = EquipmentAbilityTriggerKind.OnQualifiedCommandDamage;
            return true;
        }
        if (value == "on_hit_received")
        {
            trigger = EquipmentAbilityTriggerKind.OnHitReceived;
            return true;
        }
        if (value == "on_attack_check")
        {
            trigger = EquipmentAbilityTriggerKind.OnAttackCheck;
            return true;
        }
        if (value == "on_target_mark_expired")
        {
            trigger = EquipmentAbilityTriggerKind.OnTargetMarkExpired;
            return true;
        }
        if (value == "on_unit_enter_radius")
        {
            trigger = EquipmentAbilityTriggerKind.OnUnitEnterRadius;
            return true;
        }
        trigger = EquipmentAbilityTriggerKind.OnHit;
        return false;
    }

    internal static bool TryParseTiming(StringName value, out EquipmentAbilityTimingKind timing)
    {
        if (value == "before_hit")
        {
            timing = EquipmentAbilityTimingKind.BeforeHit;
            return true;
        }
        if (value == "" || value == "after_hit")
        {
            timing = EquipmentAbilityTimingKind.AfterHit;
            return true;
        }
        if (value == "after_kill")
        {
            timing = EquipmentAbilityTimingKind.AfterKill;
            return true;
        }
        if (value == "after_skill")
        {
            timing = EquipmentAbilityTimingKind.AfterSkill;
            return true;
        }
        if (value == "after_root_settled")
        {
            timing = EquipmentAbilityTimingKind.AfterRootSettled;
            return true;
        }
        if (value == "after_turn")
        {
            timing = EquipmentAbilityTimingKind.AfterTurn;
            return true;
        }
        if (value == "before_damage")
        {
            timing = EquipmentAbilityTimingKind.BeforeDamage;
            return true;
        }
        if (value == "after_damage")
        {
            timing = EquipmentAbilityTimingKind.AfterDamage;
            return true;
        }
        if (value == "after_hit_received")
        {
            timing = EquipmentAbilityTimingKind.AfterHitReceived;
            return true;
        }
        if (value == "after_attack_check")
        {
            timing = EquipmentAbilityTimingKind.AfterAttackCheck;
            return true;
        }
        if (value == "after_status_expired")
        {
            timing = EquipmentAbilityTimingKind.AfterStatusExpired;
            return true;
        }
        if (value == "after_unit_enter")
        {
            timing = EquipmentAbilityTimingKind.AfterUnitEnter;
            return true;
        }
        timing = EquipmentAbilityTimingKind.AfterHit;
        return false;
    }

    internal static bool TryParseGrantedKind(
        StringName value,
        out EquipmentGrantedActionKind grantedKind
    )
    {
        if (value == "skill")
        {
            grantedKind = EquipmentGrantedActionKind.Skill;
            return true;
        }
        grantedKind = EquipmentGrantedActionKind.Skill;
        return false;
    }

    internal static bool TryParseFatalInterceptRecoveryKind(
        StringName value,
        out EquipmentFatalInterceptRecoveryKind recoveryKind
    )
    {
        StringName normalized = ProgressionDataUtils.to_string_name(value);
        if (normalized == "hp_dice")
        {
            recoveryKind = EquipmentFatalInterceptRecoveryKind.HpDice;
            return true;
        }
        if (normalized == "max_hp_percent")
        {
            recoveryKind = EquipmentFatalInterceptRecoveryKind.MaxHpPercent;
            return true;
        }
        recoveryKind = EquipmentFatalInterceptRecoveryKind.HpDice;
        return false;
    }
}
