using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;
using GArray = Godot.Collections.Array;
using Variant = Godot.Variant;

// 战斗状态效果数据 bag。
// 翻译自 battle_status_effect_state.gd（2026-05-24，数据层 C# 迁移）。
// 契约：docs/design/battle/skill_runtime.md
public partial class BattleStatusEffectState
{
    private static readonly string[] RequiredSchemaFields =
    {
        "status_id",
        "source_unit_id",
        "power",
        "params",
        "stacks",
        "skill_progression_eligibility",
        "skill_progression_remaining_tu",
    };

    private static readonly string[] OptionalSchemaFields =
    {
        "duration",
        "display_label",
        "tick_interval_tu",
        "next_tick_at_tu",
        "source_contributions",
        "periodic_healing",
        "periodic_healing_suppressions",
        "mitigation_bypass_weapon_material",
        "timeline_damage_dice_count",
        "timeline_damage_dice_sides",
        "timeline_damage_flat_bonus",
        "skip_next_turn_end_decay",
        "counts_as_debuff_override",
        "counts_as_debuff",
        "lock_counterattack",
        "lock_guard",
        "command_lock_category",
        "lock_dodge_bonus",
        "incoming_attack_roll_disadvantage",
        "lock_crit",
        "main_skill_lock_other_debuff_count",
        "completion_activation_key",
        "completion_due_tu",
        "completion_claimed",
        "completion_heal_dice_count",
        "completion_heal_dice_sides",
        "completion_heal_flat_bonus",
    };

    private static readonly string[] FormalParamKeys =
    {
        "stack_behavior",
        "stack_limit",
        "incoming_damage_multiplier",
        "outgoing_damage_multiplier",
        "source",
        "layer_id",
        "source_skill_id",
        "death_prevention_priority",
        "heal_multiplier_percent",
        "shield_gain_multiplier_percent",
        "attack_roll_penalty",
        "armor_class_bonus_per_stack",
        "source_bound_attack_roll_penalty",
        "source_bound_attack_roll_penalty_min_stacks",
        "source_bound_incoming_attack_roll_bonus_per_stack",
        "source_bound_incoming_attack_roll_bonus_min_stacks",
        "source_bound_weapon_bonus_damage_dice_count",
        "source_bound_weapon_bonus_damage_dice_sides",
        "source_bound_weapon_bonus_damage_dice_bonus",
        "attack_roll_bonus",
        "melee_combo_stack_gain_bonus",
        "combo_attack_bonus_status_id",
        "combo_attack_bonus_stack_divisor",
        "upkeep_resource",
        "upkeep_interval_tu",
        "upkeep_base_cost",
        "upkeep_escalation_interval_tu",
        "upkeep_cost_multiplier",
        "upkeep_elapsed_tu",
        "break_on_hard_control",
        "termination_status_id",
        "termination_status_duration_tu",
        "termination_attack_roll_penalty",
        "termination_cooldown_tu",
        "attack_roll_advantage",
        "consume_on_next_attack_check",
        "consume_on_next_save",
        "move_point_capacity_delta",
        "undispellable",
        "dispellable_magic",
        "dispellable_harmful_magic",
        "dispellable_beneficial_magic",
        "damage_tag",
        "damage_tags",
        "damage_category",
        "mitigation_tier",
        "dr_bypass_tag",
        "body_size_category_override",
        "previous_body_size_category",
        "self_save_before_timeline_tick",
        "timeline_equipment_generated",
        "timeline_ignore_half_resistance",
        "timeline_spell_damage_percent_bonus",
        "self_save_dc",
        "self_save_ability",
        "self_save_tag",
        "self_save_roll_override",
        "skill_level",
        "save_bonus",
        "control_save_bonus",
        "passive_reduction",
        "content_dr",
        "guard_block",
        "range_bonus",
        "save_advantage_tags",
        "save_disadvantage_tags",
        "save_immunity_tags",
        "status_tags",
        "save_bonus_by_tag",
        "skip_turn",
        "lock_facing",
        "break_on_positive_damage",
        "on_removed_status_id",
        "on_removed_status_duration_tu",
        "on_removed_status_natural_expire_only",
        "on_removed_status_save_immunity_tags",
        "on_removed_status_undispellable",
        "on_removed_status_consume_after_normal_turn",
        "consume_after_normal_turn",
        "forced_weapon_confusion",
        "forced_weapon_confusion_activation_damage_dice_count",
        "forced_weapon_confusion_activation_damage_dice_sides",
        "forced_weapon_confusion_activation_damage_max_triggers",
        "forced_weapon_confusion_activation_damage_trigger_count",
        "grants_nonlethal_defeat_eligibility",
    };

    public StringName status_id { get; set; } = "";
    public StringName source_unit_id { get; set; } = "";
    public StringName source_profile_id { get; set; } = "";
    public StringName source_layer_id { get; set; } = "";
    public StringName source_skill_id { get; set; } = "";
    public SkillProgressionEligibility ProgressionEligibility { get; set; }
    public int ProgressionEligibleRemainingTu { get; set; } = -1;
    internal bool HasEligibleProgression => duration != 0 && ProgressionEligibleRemainingTu != 0;
    private readonly List<BattleStatusSourceContributionState> _sourceContributions = new();
    public StringName stack_behavior { get; set; } = "";
    public int stack_limit { get; set; }
    public int power { get; set; }
    private readonly Dictionary<string, object> _params = new(System.StringComparer.Ordinal);
    internal GDictionary @params
    {
        set => ReplaceParams(value);
    }

    internal IReadOnlyDictionary<string, object> ParamsSnapshotPlain =>
        RuntimePlainPayload.CloneDictionary(_params);
    public double? incoming_damage_multiplier { get; set; }
    public double? outgoing_damage_multiplier { get; set; }
    public int? heal_multiplier_percent { get; set; }
    public WeaponMaterialKind? MitigationBypassWeaponMaterial { get; set; }
    public int? shield_gain_multiplier_percent { get; set; }
    public int attack_roll_penalty { get; set; } = -1;
    public int armor_class_bonus_per_stack { get; set; }
    public int source_bound_attack_roll_penalty { get; set; }
    public int source_bound_attack_roll_penalty_min_stacks { get; set; } = 1;
    public int source_bound_incoming_attack_roll_bonus_per_stack { get; set; }
    public int source_bound_incoming_attack_roll_bonus_min_stacks { get; set; } = 1;
    public int source_bound_weapon_bonus_damage_dice_count { get; set; }
    public int source_bound_weapon_bonus_damage_dice_sides { get; set; }
    public int source_bound_weapon_bonus_damage_dice_bonus { get; set; }
    public int attack_roll_bonus { get; set; }
    public int melee_combo_stack_gain_bonus { get; set; }
    public StringName combo_attack_bonus_status_id { get; set; } = "";
    public int combo_attack_bonus_stack_divisor { get; set; }
    public StringName upkeep_resource { get; set; } = "";
    public int upkeep_interval_tu { get; set; }
    public int upkeep_base_cost { get; set; }
    public int upkeep_escalation_interval_tu { get; set; }
    public int upkeep_cost_multiplier { get; set; } = 1;
    public int upkeep_elapsed_tu { get; set; }
    public bool break_on_hard_control { get; set; }
    public StringName termination_status_id { get; set; } = "";
    public int termination_status_duration_tu { get; set; }
    public int termination_attack_roll_penalty { get; set; }
    public int termination_cooldown_tu { get; set; }
    public bool attack_roll_advantage { get; set; }
    public bool consume_on_next_attack_check { get; set; }
    public bool consume_on_next_save { get; set; }
    public int move_point_capacity_delta { get; set; }
    public bool undispellable { get; set; }
    public bool dispellable_magic { get; set; }
    public bool dispellable_harmful_magic { get; set; }
    public bool dispellable_beneficial_magic { get; set; }
    public StringName damage_tag { get; set; } = "";
    public List<StringName> damage_tags { get; set; } = new();
    public StringName damage_category { get; set; } = "";
    public StringName mitigation_tier { get; set; } = "";
    public StringName dr_bypass_tag { get; set; } = "";
    public StringName body_size_category_override { get; set; } = "";
    public StringName previous_body_size_category { get; set; } = "";
    public bool self_save_before_timeline_tick { get; set; }
    public bool timeline_equipment_generated { get; set; }
    public bool timeline_ignore_half_resistance { get; set; }
    public int timeline_spell_damage_percent_bonus { get; set; }
    public int self_save_dc { get; set; }
    public StringName self_save_ability { get; set; } = "";
    public StringName self_save_tag { get; set; } = "";
    public int? self_save_roll_override { get; set; }
    public int? source_skill_level { get; set; }
    public int death_prevention_priority { get; set; }
    public int stacks { get; set; }
    public int duration { get; set; } = -1;
    public string display_label { get; set; } = "";
    public int tick_interval_tu { get; set; }
    public int next_tick_at_tu { get; set; }
    public int timeline_damage_dice_count { get; set; }
    public int timeline_damage_dice_sides { get; set; }
    public int timeline_damage_flat_bonus { get; set; }
    public bool skip_next_turn_end_decay { get; set; }
    public bool forced_move_immune { get; set; }
    public bool counts_as_debuff_override { get; set; }
    public bool counts_as_debuff { get; set; }
    public bool lock_counterattack { get; set; }
    public bool lock_guard { get; set; }
    public BattleCommandCategory CommandLockCategory { get; set; }
    public bool lock_dodge_bonus { get; set; }
    public bool incoming_attack_roll_disadvantage { get; set; }
    public bool lock_crit { get; set; }
    public bool skip_turn { get; set; }
    public bool lock_facing { get; set; }
    public bool break_on_positive_damage { get; set; }
    public StringName on_removed_status_id { get; set; } = "";
    public int on_removed_status_duration_tu { get; set; }
    public bool on_removed_status_natural_expire_only { get; set; }
    public List<StringName> on_removed_status_save_immunity_tags { get; set; } = new();
    public bool on_removed_status_undispellable { get; set; }
    public bool on_removed_status_consume_after_normal_turn { get; set; }
    public bool consume_after_normal_turn { get; set; }
    public bool forced_weapon_confusion { get; set; }
    public int forced_weapon_confusion_activation_damage_dice_count { get; set; }
    public int forced_weapon_confusion_activation_damage_dice_sides { get; set; }
    public int forced_weapon_confusion_activation_damage_max_triggers { get; set; }
    public int forced_weapon_confusion_activation_damage_trigger_count { get; set; }
    public bool grants_nonlethal_defeat_eligibility { get; set; }
    public int save_bonus { get; set; }
    public int control_save_bonus { get; set; }
    public int passive_reduction { get; set; }
    public int content_dr { get; set; }
    public int guard_block { get; set; }
    public int range_bonus { get; set; }
    public int main_skill_lock_other_debuff_count { get; set; }
    public string completion_activation_key { get; set; } = "";
    public int completion_due_tu { get; set; } = -1;
    public bool completion_claimed { get; set; }
    public int completion_heal_dice_count { get; set; }
    public int completion_heal_dice_sides { get; set; }
    public int completion_heal_flat_bonus { get; set; }
    public List<StringName> save_advantage_tags { get; set; } = new();
    public List<StringName> save_disadvantage_tags { get; set; } = new();
    public List<StringName> save_immunity_tags { get; set; } = new();
    public List<StringName> status_tags { get; set; } = new();
    public Dictionary<StringName, int> save_bonus_by_tag { get; set; } = new();

    // §8.7 opt-in source-bound buff 清除：apply_status 装备动作在投影状态时记录
    // typed provenance（battle-local，不进入字典 codec / 世界存档）。
    // remove_on_source_deactivated 为 authoring 显式 opt-in；provenance 精确匹配
    // 失效 source（kind + effective key + binding）时才允许清理。
    public bool remove_on_source_deactivated { get; set; }
    public StringName source_provenance_unit_id { get; set; } = "";
    public StringName source_provenance_source_kind { get; set; } = "";
    public StringName source_provenance_effective_key { get; set; } = "";
    public StringName source_provenance_binding_id { get; set; } = "";
    public StringName source_provenance_action_id { get; set; } = "";

    public bool IsEmpty()
    {
        return status_id?.IsEmpty == true;
    }

    public bool HasDuration()
    {
        return duration >= 0;
    }

    internal bool TryGetHealMultiplierPercentTyped(out int value)
    {
        if (heal_multiplier_percent.HasValue)
        {
            value = heal_multiplier_percent.Value;
            return true;
        }
        value = 0;
        return false;
    }

    internal bool TryGetShieldGainMultiplierPercentTyped(out int value)
    {
        if (shield_gain_multiplier_percent.HasValue)
        {
            value = shield_gain_multiplier_percent.Value;
            return true;
        }
        value = 0;
        return false;
    }

    internal bool TryGetAttackRollPenaltyTyped(out int value)
    {
        if (attack_roll_penalty >= 0)
        {
            value = attack_roll_penalty;
            return true;
        }
        value = 0;
        return false;
    }

    internal Dictionary<string, object> GetParamsTyped()
    {
        return BuildParamsPlainProjection();
    }

    internal static BattleStatusEffectState CreateOrDuplicate(BattleStatusEffectState existingEntry)
    {
        return existingEntry?.DuplicateState() ?? new BattleStatusEffectState();
    }

    internal bool HasSourceContributionsTyped() => _sourceContributions.Count > 0;

    internal IReadOnlyList<BattleStatusSourceContributionState> GetSourceContributionsTyped() =>
        _sourceContributions;

    internal BattleStatusSourceContributionState GetSourceContributionTyped(
        BattleStatusSourceIdentity identity
    )
    {
        if (!identity.IsValid)
            return null;
        foreach (BattleStatusSourceContributionState contribution in _sourceContributions)
        {
            if (contribution?.Identity == identity)
                return contribution;
        }
        return null;
    }

    internal int GetSourceContributionStacksTyped(BattleStatusSourceIdentity identity) =>
        System.Math.Max(GetSourceContributionTyped(identity)?.Stacks ?? 0, 0);

    internal int GetSourceContributionStacksForUnitTyped(StringName sourceUnitId)
    {
        StringName normalizedSourceUnitId = ProgressionDataUtils.to_string_name(sourceUnitId);
        int total = 0;
        foreach (BattleStatusSourceContributionState contribution in _sourceContributions)
        {
            if (
                contribution?.IsValid != true
                || contribution.Identity.SourceUnitId != normalizedSourceUnitId
            )
            {
                continue;
            }
            total = total > int.MaxValue - contribution.Stacks
                ? int.MaxValue
                : total + contribution.Stacks;
        }
        return total;
    }

    internal void SetSourceContributionTyped(
        BattleStatusSourceContributionState contribution
    )
    {
        if (contribution?.IsValid != true)
            throw new System.ArgumentException("A valid source contribution is required.");
        for (int index = 0; index < _sourceContributions.Count; index++)
        {
            if (_sourceContributions[index].Identity != contribution.Identity)
                continue;
            _sourceContributions[index] = contribution;
            SortSourceContributions();
            return;
        }
        _sourceContributions.Add(contribution);
        SortSourceContributions();
    }

    internal bool RemoveSourceContributionTyped(BattleStatusSourceIdentity identity)
    {
        for (int index = 0; index < _sourceContributions.Count; index++)
        {
            if (_sourceContributions[index].Identity != identity)
                continue;
            _sourceContributions.RemoveAt(index);
            return true;
        }
        return false;
    }

    internal void ReplaceSourceContributionsTyped(
        IEnumerable<BattleStatusSourceContributionState> contributions
    )
    {
        _sourceContributions.Clear();
        var identities = new HashSet<BattleStatusSourceIdentity>();
        foreach (
            BattleStatusSourceContributionState contribution in contributions
                ?? System.Array.Empty<BattleStatusSourceContributionState>()
        )
        {
            if (contribution?.IsValid != true || !identities.Add(contribution.Identity))
                throw new System.ArgumentException("Source contributions must be valid and unique.");
            _sourceContributions.Add(contribution.Duplicate());
        }
        SortSourceContributions();
    }

    internal List<Dictionary<string, object>> BuildSourceContributionSnapshotsPlain()
    {
        var result = new List<Dictionary<string, object>>(_sourceContributions.Count);
        foreach (BattleStatusSourceContributionState contribution in _sourceContributions)
        {
            if (contribution?.IsValid == true)
                result.Add(contribution.BuildSnapshotPlain());
        }
        return result;
    }

    internal void RebuildSourceContributionAggregateTyped()
    {
        if (_sourceContributions.Count == 0)
        {
            ProgressionEligibility = SkillProgressionEligibility.Ineligible;
            ProgressionEligibleRemainingTu = 0;
            power = 0;
            stacks = 0;
            duration = 0;
            tick_interval_tu = 0;
            next_tick_at_tu = 0;
            timeline_damage_dice_count = 0;
            timeline_damage_dice_sides = 0;
            timeline_damage_flat_bonus = 0;
            source_unit_id = "";
            source_skill_id = "";
            damage_tag = "";
            return;
        }

        int aggregateEligibleRemaining = 0;
        bool indefiniteEligibility = false;
        bool hasOrdinarySource = false;
        int aggregatePower = 0;
        int aggregateStacks = 0;
        int aggregateDuration = 0;
        bool indefiniteDuration = false;
        int aggregateTickInterval = 0;
        int aggregateNextTick = 0;
        StringName commonSourceUnitId = _sourceContributions[0].Identity.SourceUnitId;
        StringName commonSkillId =
            _sourceContributions[0].Identity.Kind == BattleStatusSourceKind.Skill
                ? _sourceContributions[0].Identity.SourceDefinitionId
                : new StringName("");
        StringName commonDamageTag = _sourceContributions[0].DamageTag;
        foreach (BattleStatusSourceContributionState contribution in _sourceContributions)
        {
            hasOrdinarySource |= contribution.ProgressionEligibility == SkillProgressionEligibility.Eligible;
            indefiniteEligibility |= contribution.ProgressionEligibleRemainingTu < 0;
            aggregateEligibleRemaining = System.Math.Max(aggregateEligibleRemaining, contribution.ProgressionEligibleRemainingTu);
            aggregatePower = System.Math.Max(aggregatePower, contribution.Power);
            aggregateStacks = aggregateStacks > int.MaxValue - contribution.Stacks
                ? int.MaxValue
                : aggregateStacks + contribution.Stacks;
            if (contribution.DurationTu < 0)
                indefiniteDuration = true;
            else
                aggregateDuration = System.Math.Max(aggregateDuration, contribution.DurationTu);
            if (
                contribution.TickIntervalTu > 0
                && (aggregateTickInterval <= 0 || contribution.TickIntervalTu < aggregateTickInterval)
            )
            {
                aggregateTickInterval = contribution.TickIntervalTu;
            }
            if (
                contribution.NextTickAtTu > 0
                && (aggregateNextTick <= 0 || contribution.NextTickAtTu < aggregateNextTick)
            )
            {
                aggregateNextTick = contribution.NextTickAtTu;
            }
            if (contribution.Identity.SourceUnitId != commonSourceUnitId)
                commonSourceUnitId = "";
            if (
                contribution.Identity.Kind != BattleStatusSourceKind.Skill
                || contribution.Identity.SourceDefinitionId != commonSkillId
            )
            {
                commonSkillId = "";
            }
            if (contribution.DamageTag != commonDamageTag)
                commonDamageTag = "";
        }

        ProgressionEligibility = hasOrdinarySource ? SkillProgressionEligibility.Eligible : SkillProgressionEligibility.Ineligible;
        ProgressionEligibleRemainingTu = indefiniteEligibility ? -1 : aggregateEligibleRemaining;
        power = aggregatePower;
        stacks = aggregateStacks;
        duration = indefiniteDuration ? -1 : aggregateDuration;
        tick_interval_tu = aggregateTickInterval;
        next_tick_at_tu = aggregateNextTick;
        source_unit_id = commonSourceUnitId;
        source_skill_id = commonSkillId;
        damage_tag = commonDamageTag;
        if (_sourceContributions.Count == 1)
        {
            BattleStatusSourceContributionState only = _sourceContributions[0];
            timeline_damage_dice_count = only.TimelineDamageDiceCount;
            timeline_damage_dice_sides = only.TimelineDamageDiceSides;
            timeline_damage_flat_bonus = only.TimelineDamageFlatBonus;
        }
        else
        {
            timeline_damage_dice_count = 0;
            timeline_damage_dice_sides = 0;
            timeline_damage_flat_bonus = 0;
        }
    }

    private void SortSourceContributions()
    {
        _sourceContributions.Sort(
            (left, right) => System.StringComparer.Ordinal.Compare(
                left.Identity.StableKey,
                right.Identity.StableKey
            )
        );
    }

    public BattleStatusEffectState DuplicateState()
    {
        var duplicate = new BattleStatusEffectState
        {
            status_id = status_id,
            source_unit_id = source_unit_id,
            source_profile_id = source_profile_id,
            source_layer_id = source_layer_id,
            source_skill_id = source_skill_id,
            ProgressionEligibility = ProgressionEligibility,
            ProgressionEligibleRemainingTu = ProgressionEligibleRemainingTu,
            stack_behavior = stack_behavior,
            stack_limit = stack_limit,
            power = power,
            incoming_damage_multiplier = incoming_damage_multiplier,
            outgoing_damage_multiplier = outgoing_damage_multiplier,
            heal_multiplier_percent = heal_multiplier_percent,
            MitigationBypassWeaponMaterial = MitigationBypassWeaponMaterial,
            shield_gain_multiplier_percent = shield_gain_multiplier_percent,
            attack_roll_penalty = attack_roll_penalty,
            armor_class_bonus_per_stack = armor_class_bonus_per_stack,
            source_bound_attack_roll_penalty = source_bound_attack_roll_penalty,
            source_bound_attack_roll_penalty_min_stacks =
                source_bound_attack_roll_penalty_min_stacks,
            source_bound_incoming_attack_roll_bonus_per_stack =
                source_bound_incoming_attack_roll_bonus_per_stack,
            source_bound_incoming_attack_roll_bonus_min_stacks =
                source_bound_incoming_attack_roll_bonus_min_stacks,
            source_bound_weapon_bonus_damage_dice_count =
                source_bound_weapon_bonus_damage_dice_count,
            source_bound_weapon_bonus_damage_dice_sides =
                source_bound_weapon_bonus_damage_dice_sides,
            source_bound_weapon_bonus_damage_dice_bonus =
                source_bound_weapon_bonus_damage_dice_bonus,
            attack_roll_bonus = attack_roll_bonus,
            melee_combo_stack_gain_bonus = melee_combo_stack_gain_bonus,
            combo_attack_bonus_status_id = combo_attack_bonus_status_id,
            combo_attack_bonus_stack_divisor = combo_attack_bonus_stack_divisor,
            upkeep_resource = upkeep_resource,
            upkeep_interval_tu = upkeep_interval_tu,
            upkeep_base_cost = upkeep_base_cost,
            upkeep_escalation_interval_tu = upkeep_escalation_interval_tu,
            upkeep_cost_multiplier = upkeep_cost_multiplier,
            upkeep_elapsed_tu = upkeep_elapsed_tu,
            break_on_hard_control = break_on_hard_control,
            termination_status_id = termination_status_id,
            termination_status_duration_tu = termination_status_duration_tu,
            termination_attack_roll_penalty = termination_attack_roll_penalty,
            termination_cooldown_tu = termination_cooldown_tu,
            attack_roll_advantage = attack_roll_advantage,
            consume_on_next_attack_check = consume_on_next_attack_check,
            consume_on_next_save = consume_on_next_save,
            move_point_capacity_delta = move_point_capacity_delta,
            undispellable = undispellable,
            dispellable_magic = dispellable_magic,
            dispellable_harmful_magic = dispellable_harmful_magic,
            dispellable_beneficial_magic = dispellable_beneficial_magic,
            damage_tag = damage_tag,
            damage_tags = BuildStringNameList(damage_tags),
            damage_category = damage_category,
            mitigation_tier = mitigation_tier,
            dr_bypass_tag = dr_bypass_tag,
            body_size_category_override = body_size_category_override,
            previous_body_size_category = previous_body_size_category,
            self_save_before_timeline_tick = self_save_before_timeline_tick,
            timeline_equipment_generated = timeline_equipment_generated,
            timeline_ignore_half_resistance = timeline_ignore_half_resistance,
            timeline_spell_damage_percent_bonus = timeline_spell_damage_percent_bonus,
            self_save_dc = self_save_dc,
            self_save_ability = self_save_ability,
            self_save_tag = self_save_tag,
            self_save_roll_override = self_save_roll_override,
            source_skill_level = source_skill_level,
            death_prevention_priority = death_prevention_priority,
            stacks = stacks,
            duration = duration,
            display_label = display_label,
            tick_interval_tu = tick_interval_tu,
            next_tick_at_tu = next_tick_at_tu,
            timeline_damage_dice_count = timeline_damage_dice_count,
            timeline_damage_dice_sides = timeline_damage_dice_sides,
            timeline_damage_flat_bonus = timeline_damage_flat_bonus,
            skip_next_turn_end_decay = skip_next_turn_end_decay,
            forced_move_immune = forced_move_immune,
            counts_as_debuff_override = counts_as_debuff_override,
            counts_as_debuff = counts_as_debuff,
            lock_counterattack = lock_counterattack,
            lock_guard = lock_guard,
            CommandLockCategory = CommandLockCategory,
            lock_dodge_bonus = lock_dodge_bonus,
            incoming_attack_roll_disadvantage = incoming_attack_roll_disadvantage,
            lock_crit = lock_crit,
            skip_turn = skip_turn,
            lock_facing = lock_facing,
            break_on_positive_damage = break_on_positive_damage,
            on_removed_status_id = on_removed_status_id,
            on_removed_status_duration_tu = on_removed_status_duration_tu,
            on_removed_status_natural_expire_only =
                on_removed_status_natural_expire_only,
            on_removed_status_save_immunity_tags = BuildStringNameList(
                on_removed_status_save_immunity_tags
            ),
            on_removed_status_undispellable = on_removed_status_undispellable,
            on_removed_status_consume_after_normal_turn =
                on_removed_status_consume_after_normal_turn,
            consume_after_normal_turn = consume_after_normal_turn,
            forced_weapon_confusion = forced_weapon_confusion,
            forced_weapon_confusion_activation_damage_dice_count =
                forced_weapon_confusion_activation_damage_dice_count,
            forced_weapon_confusion_activation_damage_dice_sides =
                forced_weapon_confusion_activation_damage_dice_sides,
            forced_weapon_confusion_activation_damage_max_triggers =
                forced_weapon_confusion_activation_damage_max_triggers,
            forced_weapon_confusion_activation_damage_trigger_count =
                forced_weapon_confusion_activation_damage_trigger_count,
            grants_nonlethal_defeat_eligibility =
                grants_nonlethal_defeat_eligibility,
            save_bonus = save_bonus,
            control_save_bonus = control_save_bonus,
            passive_reduction = passive_reduction,
            content_dr = content_dr,
            guard_block = guard_block,
            range_bonus = range_bonus,
            main_skill_lock_other_debuff_count = main_skill_lock_other_debuff_count,
            completion_activation_key = completion_activation_key,
            completion_due_tu = completion_due_tu,
            completion_claimed = completion_claimed,
            completion_heal_dice_count = completion_heal_dice_count,
            completion_heal_dice_sides = completion_heal_dice_sides,
            completion_heal_flat_bonus = completion_heal_flat_bonus,
            save_advantage_tags = BuildStringNameList(save_advantage_tags),
            save_disadvantage_tags = BuildStringNameList(save_disadvantage_tags),
            save_immunity_tags = BuildStringNameList(save_immunity_tags),
            status_tags = BuildStringNameList(status_tags),
            save_bonus_by_tag = BuildStringNameIntMap(save_bonus_by_tag),
            remove_on_source_deactivated = remove_on_source_deactivated,
            source_provenance_unit_id = source_provenance_unit_id,
            source_provenance_source_kind = source_provenance_source_kind,
            source_provenance_effective_key = source_provenance_effective_key,
            source_provenance_binding_id = source_provenance_binding_id,
            source_provenance_action_id = source_provenance_action_id,
        };
        duplicate.SetParamsTyped(_params);
        duplicate.ReplaceSourceContributionsTyped(_sourceContributions);
        CopyHealingStateTo(duplicate);
        return duplicate;
    }

    internal BattleStatusEffectState DuplicateForMutationSnapshotExact()
    {
        BattleStatusEffectState duplicate = DuplicateState();
        duplicate.display_label = display_label;
        duplicate.damage_tags = DuplicateNullableStringNameListExact(damage_tags);
        duplicate.save_advantage_tags =
            DuplicateNullableStringNameListExact(save_advantage_tags);
        duplicate.save_disadvantage_tags =
            DuplicateNullableStringNameListExact(save_disadvantage_tags);
        duplicate.save_immunity_tags =
            DuplicateNullableStringNameListExact(save_immunity_tags);
        duplicate.on_removed_status_save_immunity_tags =
            DuplicateNullableStringNameListExact(
                on_removed_status_save_immunity_tags
            );
        duplicate.status_tags = DuplicateNullableStringNameListExact(status_tags);
        duplicate.save_bonus_by_tag =
            DuplicateNullableStringNameIntMapExact(save_bonus_by_tag);
        return duplicate;
    }

    internal Dictionary<string, object> BuildSnapshotPlain()
    {
        var payload = new Dictionary<string, object>(System.StringComparer.Ordinal);
        WriteSnapshot(new StatusSnapshotOutput(payload, null));
        return payload;
    }

    internal void AppendPreviewSignature(BattlePreviewSignatureWriter writer)
    {
        writer.BeginSequence();
        WriteSnapshot(new StatusSnapshotOutput(null, writer));
        writer.EndSequence();
    }

    private void WriteSnapshot(StatusSnapshotOutput output)
    {
        output.Write("status_id", status_id);
        output.Write("source_unit_id", source_unit_id);
        output.Write("power", power);
        output.Write("params", BuildParamsPlainProjection(output.IsSignature));
        output.Write("stacks", stacks);
        output.Write("skill_progression_eligibility", (int)ProgressionEligibility);
        output.Write("skill_progression_remaining_tu", ProgressionEligibleRemainingTu);
        if (HasDuration())
        {
            output.Write("duration", duration);
        }
        if (!string.IsNullOrWhiteSpace(display_label))
        {
            output.Write("display_label", display_label);
        }
        if (tick_interval_tu > 0)
        {
            output.Write("tick_interval_tu", tick_interval_tu);
        }
        if (next_tick_at_tu > 0)
        {
            output.Write("next_tick_at_tu", next_tick_at_tu);
        }
        if (_sourceContributions.Count > 0)
        {
            output.Write("source_contributions", BuildSourceContributionSnapshotsPlain());
        }
        if (timeline_damage_dice_count > 0 || timeline_damage_dice_sides > 0)
        {
            output.Write("timeline_damage_dice_count", timeline_damage_dice_count);
            output.Write("timeline_damage_dice_sides", timeline_damage_dice_sides);
        }
        if (timeline_damage_flat_bonus > 0)
        {
            output.Write("timeline_damage_flat_bonus", timeline_damage_flat_bonus);
        }
        if (skip_next_turn_end_decay)
        {
            output.Write("skip_next_turn_end_decay", true);
        }
        if (counts_as_debuff_override)
        {
            output.Write("counts_as_debuff_override", true);
            output.Write("counts_as_debuff", counts_as_debuff);
        }
        if (lock_counterattack)
        {
            output.Write("lock_counterattack", true);
        }
        if (lock_guard)
        {
            output.Write("lock_guard", true);
        }
        if (CommandLockCategory != BattleCommandCategory.None)
            output.Write("command_lock_category", BattleCommandCategoryContentRules.ToWire(CommandLockCategory));
        if (lock_dodge_bonus)
        {
            output.Write("lock_dodge_bonus", true);
        }
        if (incoming_attack_roll_disadvantage)
        {
            output.Write("incoming_attack_roll_disadvantage", true);
        }
        if (lock_crit)
        {
            output.Write("lock_crit", true);
        }
        if (main_skill_lock_other_debuff_count > 0)
        {
            output.Write("main_skill_lock_other_debuff_count", main_skill_lock_other_debuff_count);
        }
        if (!string.IsNullOrWhiteSpace(completion_activation_key))
        {
            output.Write("completion_activation_key", completion_activation_key);
        }
        if (completion_due_tu >= 0)
        {
            output.Write("completion_due_tu", completion_due_tu);
        }
        if (completion_claimed)
        {
            output.Write("completion_claimed", true);
        }
        if (completion_heal_dice_count > 0 || completion_heal_dice_sides > 0)
        {
            output.Write("completion_heal_dice_count", completion_heal_dice_count);
            output.Write("completion_heal_dice_sides", completion_heal_dice_sides);
        }
        if (completion_heal_flat_bonus > 0)
        {
            output.Write("completion_heal_flat_bonus", completion_heal_flat_bonus);
        }
        if (PeriodicHealing.HasValue || _periodicHealingSuppressions.Count > 0)
            foreach (var entry in BuildHealingSnapshotPlain())
                output.Write(entry.Key, entry.Value);
        if (MitigationBypassWeaponMaterial.HasValue)
            output.Write("mitigation_bypass_weapon_material", WeaponMaterialContentRules.ToStringName(MitigationBypassWeaponMaterial.Value));
    }

    private readonly struct StatusSnapshotOutput(
        Dictionary<string, object> payload,
        BattlePreviewSignatureWriter writer
    )
    {
        internal bool IsSignature => writer != null;

        internal void Write(string key, StringName value)
        {
            if (writer == null) payload[key] = value.ToString();
            else { writer.Append(key); writer.Append(value); }
        }

        internal void Write(string key, int value)
        {
            if (writer == null) payload[key] = value;
            else { writer.Append(key); writer.Append(value); }
        }

        internal void Write(string key, bool value)
        {
            if (writer == null) payload[key] = value;
            else { writer.Append(key); writer.Append(value); }
        }

        internal void Write(string key, string value)
        {
            if (writer == null) payload[key] = value;
            else { writer.Append(key); writer.Append(value); }
        }

        internal void Write(string key, object value)
        {
            if (writer == null) payload[key] = value;
            else { writer.Append(key); writer.AppendValue(value); }
        }
    }

    internal GodotProjectionLease<GDictionary> ToDictionaryLease() =>
        RuntimePlainPayload.ProjectDictionaryLease(
            BuildSnapshotPlain(),
            "BattleStatusEffectState.ToDictionary",
            LifetimeDomain.Request,
            "BattleStatusEffectState.ToDictionary"
        );

    internal static BattleStatusEffectState FromDictionary(GDictionary effectDict)
    {
        if (effectDict == null)
            return null;
        if (!HasCurrentSchemaFields(effectDict))
        {
            return null;
        }

        if (!TryGetStringLike(effectDict, "status_id", out string statusId)
            || string.IsNullOrEmpty(statusId))
        {
            return null;
        }
        if (!TryGetStringLike(effectDict, "source_unit_id", out string sourceUnitId))
        {
            return null;
        }
        if (!TryGetStrictInt(effectDict, "power", out int power))
        {
            return null;
        }
        if (!TryGetDictionary(effectDict, "params", out GDictionary parameters))
        {
            return null;
        }
        if ((parameters.ContainsKey("lock_facing") && !IsFieldType(parameters, "lock_facing", "Bool"))
            || (parameters.ContainsKey("consume_after_normal_turn") && !IsFieldType(parameters, "consume_after_normal_turn", "Bool")))
            return null;
        if (!TryGetStrictInt(effectDict, "stacks", out int stacks) || stacks < 0)
        {
            return null;
        }

        if (!TryGetStrictInt(effectDict, "skill_progression_eligibility", out int progressionEligibility)
            || !System.Enum.IsDefined(typeof(SkillProgressionEligibility), progressionEligibility)
            || !TryGetStrictInt(effectDict, "skill_progression_remaining_tu", out int progressionRemaining)
            || progressionRemaining < -1)
            return null;

        int durationValue = -1;
        if (effectDict.ContainsKey("duration"))
        {
            if (!TryGetStrictInt(effectDict, "duration", out durationValue) || durationValue < 0)
            {
                return null;
            }
        }

        string displayLabelValue = "";
        if (effectDict.ContainsKey("display_label"))
        {
            if (
                !TryGetStringLike(effectDict, "display_label", out displayLabelValue)
                || string.IsNullOrWhiteSpace(displayLabelValue)
            )
            {
                return null;
            }
        }

        int tickIntervalValue = 0;
        if (effectDict.ContainsKey("tick_interval_tu"))
        {
            if (
                !TryGetStrictInt(effectDict, "tick_interval_tu", out tickIntervalValue)
                || tickIntervalValue <= 0
            )
            {
                return null;
            }
        }

        int nextTickAtValue = 0;
        if (effectDict.ContainsKey("next_tick_at_tu"))
        {
            if (
                !TryGetStrictInt(effectDict, "next_tick_at_tu", out nextTickAtValue)
                || nextTickAtValue <= 0
            )
            {
                return null;
            }
        }

        var sourceContributions = new List<BattleStatusSourceContributionState>();
        if (effectDict.ContainsKey("source_contributions"))
        {
            Variant rawContributions = effectDict["source_contributions"];
            if (rawContributions.VariantType != Variant.Type.Array)
                return null;
            GArray contributionPayloads = rawContributions.AsGodotArray();
            if (contributionPayloads.Count == 0)
                return null;
            var identities = new HashSet<BattleStatusSourceIdentity>();
            foreach (Variant rawContribution in contributionPayloads)
            {
                if (
                    rawContribution.VariantType != Variant.Type.Dictionary
                    || !BattleStatusSourceContributionState.TryFromDictionary(
                        rawContribution.AsGodotDictionary(),
                        out BattleStatusSourceContributionState contribution
                    )
                    || !identities.Add(contribution.Identity)
                )
                {
                    return null;
                }
                sourceContributions.Add(contribution);
            }
        }

        int timelineDamageDiceCountValue = 0;
        int timelineDamageDiceSidesValue = 0;
        int timelineDamageFlatBonusValue = 0;
        bool hasTimelineDamageDiceCount = effectDict.ContainsKey("timeline_damage_dice_count");
        bool hasTimelineDamageDiceSides = effectDict.ContainsKey("timeline_damage_dice_sides");
        bool hasTimelineDamageFlatBonus = effectDict.ContainsKey("timeline_damage_flat_bonus");
        if (hasTimelineDamageDiceCount != hasTimelineDamageDiceSides)
        {
            return null;
        }
        if (hasTimelineDamageDiceCount)
        {
            if (
                !TryGetStrictInt(
                    effectDict,
                    "timeline_damage_dice_count",
                    out timelineDamageDiceCountValue
                )
                || timelineDamageDiceCountValue <= 0
                || !TryGetStrictInt(
                    effectDict,
                    "timeline_damage_dice_sides",
                    out timelineDamageDiceSidesValue
                )
                || timelineDamageDiceSidesValue <= 0
            )
            {
                return null;
            }
        }
        if (hasTimelineDamageFlatBonus)
        {
            if (
                !TryGetStrictInt(
                    effectDict,
                    "timeline_damage_flat_bonus",
                    out timelineDamageFlatBonusValue
                )
                || timelineDamageFlatBonusValue <= 0
            )
            {
                return null;
            }
        }

        bool skipDecayValue = false;
        if (effectDict.ContainsKey("skip_next_turn_end_decay"))
        {
            if (!TryReadBoolField(effectDict, "skip_next_turn_end_decay", out skipDecayValue)
                || !skipDecayValue)
            {
                return null;
            }
        }

        bool countsAsDebuffOverrideValue = false;
        if (effectDict.ContainsKey("counts_as_debuff_override"))
        {
            if (
                !TryReadBoolField(
                    effectDict,
                    "counts_as_debuff_override",
                    out countsAsDebuffOverrideValue
                )
                || !countsAsDebuffOverrideValue
            )
            {
                return null;
            }
        }

        bool countsAsDebuffValue = false;
        if (effectDict.ContainsKey("counts_as_debuff"))
        {
            if (
                !countsAsDebuffOverrideValue
                || !TryReadBoolField(effectDict, "counts_as_debuff", out countsAsDebuffValue)
            )
            {
                return null;
            }
        }
        else if (countsAsDebuffOverrideValue)
        {
            return null;
        }

        bool lockCounterattackValue = false;
        if (effectDict.ContainsKey("lock_counterattack"))
        {
            if (
                !TryReadBoolField(effectDict, "lock_counterattack", out lockCounterattackValue)
                || !lockCounterattackValue
            )
            {
                return null;
            }
        }

        bool lockGuardValue = false;
        BattleCommandCategory commandLockCategory = BattleCommandCategory.None;
        if (effectDict.ContainsKey("command_lock_category")
            && (!TryGetStringLike(effectDict, "command_lock_category", out string categoryText)
                || !BattleCommandCategoryContentRules.TryParse(categoryText, out commandLockCategory)
                || commandLockCategory == BattleCommandCategory.None))
            return null;
        if (effectDict.ContainsKey("lock_guard"))
        {
            if (!TryReadBoolField(effectDict, "lock_guard", out lockGuardValue) || !lockGuardValue)
            {
                return null;
            }
        }

        bool lockCritValue = false;
        if (effectDict.ContainsKey("lock_crit"))
        {
            if (
                !TryReadBoolField(effectDict, "lock_crit", out lockCritValue)
                || !lockCritValue
            )
            {
                return null;
            }
        }

        bool lockDodgeBonusValue = false;
        if (effectDict.ContainsKey("lock_dodge_bonus"))
        {
            if (
                !TryReadBoolField(effectDict, "lock_dodge_bonus", out lockDodgeBonusValue)
                || !lockDodgeBonusValue
            )
            {
                return null;
            }
        }

        bool incomingAttackRollDisadvantageValue = false;
        if (effectDict.ContainsKey("incoming_attack_roll_disadvantage")
            && (!TryReadBoolField(effectDict, "incoming_attack_roll_disadvantage", out incomingAttackRollDisadvantageValue)
                || !incomingAttackRollDisadvantageValue))
        {
            return null;
        }

        int mainSkillLockOtherDebuffCountValue = 0;
        if (effectDict.ContainsKey("main_skill_lock_other_debuff_count"))
        {
            if (
                !TryGetStrictInt(
                    effectDict,
                    "main_skill_lock_other_debuff_count",
                    out mainSkillLockOtherDebuffCountValue
                )
                || mainSkillLockOtherDebuffCountValue <= 0
            )
            {
                return null;
            }
        }

        string completionActivationKeyValue = "";
        if (
            effectDict.ContainsKey("completion_activation_key")
            && (
                !TryGetStringLike(
                    effectDict,
                    "completion_activation_key",
                    out completionActivationKeyValue
                )
                || string.IsNullOrWhiteSpace(completionActivationKeyValue)
            )
        )
        {
            return null;
        }
        int completionDueTuValue = -1;
        if (
            effectDict.ContainsKey("completion_due_tu")
            && (
                !TryGetStrictInt(effectDict, "completion_due_tu", out completionDueTuValue)
                || completionDueTuValue < 0
            )
        )
        {
            return null;
        }
        bool completionClaimedValue = false;
        if (
            effectDict.ContainsKey("completion_claimed")
            && (
                !TryReadBoolField(effectDict, "completion_claimed", out completionClaimedValue)
                || !completionClaimedValue
            )
        )
        {
            return null;
        }
        int completionHealDiceCountValue = 0;
        int completionHealDiceSidesValue = 0;
        int completionHealFlatBonusValue = 0;
        bool hasCompletionHealDiceCount = effectDict.ContainsKey("completion_heal_dice_count");
        bool hasCompletionHealDiceSides = effectDict.ContainsKey("completion_heal_dice_sides");
        if (hasCompletionHealDiceCount != hasCompletionHealDiceSides)
            return null;
        if (
            hasCompletionHealDiceCount
            && (
                !TryGetStrictInt(
                    effectDict,
                    "completion_heal_dice_count",
                    out completionHealDiceCountValue
                )
                || completionHealDiceCountValue <= 0
                || !TryGetStrictInt(
                    effectDict,
                    "completion_heal_dice_sides",
                    out completionHealDiceSidesValue
                )
                || completionHealDiceSidesValue <= 0
            )
        )
        {
            return null;
        }
        if (
            effectDict.ContainsKey("completion_heal_flat_bonus")
            && (
                !hasCompletionHealDiceCount
                || !TryGetStrictInt(
                    effectDict,
                    "completion_heal_flat_bonus",
                    out completionHealFlatBonusValue
                )
                || completionHealFlatBonusValue <= 0
            )
        )
        {
            return null;
        }
        bool hasCompletionRuntimeState =
            !string.IsNullOrWhiteSpace(completionActivationKeyValue)
            || completionDueTuValue >= 0
            || completionClaimedValue;
        if (
            hasCompletionRuntimeState != hasCompletionHealDiceCount
            || (
                hasCompletionHealDiceCount
                && (
                    string.IsNullOrWhiteSpace(completionActivationKeyValue)
                    || completionDueTuValue < 0
                )
            )
        )
        {
            return null;
        }

        var state = new BattleStatusEffectState
        {
            status_id = new StringName(statusId),
            ProgressionEligibility = (SkillProgressionEligibility)progressionEligibility,
            ProgressionEligibleRemainingTu = progressionRemaining,
            source_unit_id = new StringName(sourceUnitId),
            power = power,
            incoming_damage_multiplier = ReadOptionalDoubleParam(parameters, "incoming_damage_multiplier"),
            outgoing_damage_multiplier = ReadOptionalDoubleParam(parameters, "outgoing_damage_multiplier"),
            source_profile_id = ReadOptionalStringNameParam(parameters, "source"),
            source_layer_id = ReadOptionalStringNameParam(parameters, "layer_id"),
            source_skill_id = ReadOptionalStringNameParam(parameters, "source_skill_id"),
            stack_behavior = ReadOptionalStringNameParam(parameters, "stack_behavior"),
            stack_limit = ReadOptionalIntParam(parameters, "stack_limit") ?? 0,
            heal_multiplier_percent = ReadOptionalIntParam(parameters, "heal_multiplier_percent"),
            shield_gain_multiplier_percent = ReadOptionalIntParam(
                parameters,
                "shield_gain_multiplier_percent"
            ),
            attack_roll_penalty = ReadOptionalIntParam(parameters, "attack_roll_penalty") ?? -1,
            armor_class_bonus_per_stack =
                ReadOptionalIntParam(parameters, "armor_class_bonus_per_stack") ?? 0,
            source_bound_attack_roll_penalty =
                ReadOptionalIntParam(parameters, "source_bound_attack_roll_penalty") ?? 0,
            source_bound_attack_roll_penalty_min_stacks =
                ReadOptionalIntParam(parameters, "source_bound_attack_roll_penalty_min_stacks") ?? 1,
            source_bound_incoming_attack_roll_bonus_per_stack =
                ReadOptionalIntParam(parameters, "source_bound_incoming_attack_roll_bonus_per_stack") ?? 0,
            source_bound_incoming_attack_roll_bonus_min_stacks =
                ReadOptionalIntParam(parameters, "source_bound_incoming_attack_roll_bonus_min_stacks") ?? 1,
            source_bound_weapon_bonus_damage_dice_count =
                ReadOptionalIntParam(parameters, "source_bound_weapon_bonus_damage_dice_count") ?? 0,
            source_bound_weapon_bonus_damage_dice_sides =
                ReadOptionalIntParam(parameters, "source_bound_weapon_bonus_damage_dice_sides") ?? 0,
            source_bound_weapon_bonus_damage_dice_bonus =
                ReadOptionalIntParam(parameters, "source_bound_weapon_bonus_damage_dice_bonus") ?? 0,
            attack_roll_bonus = ReadOptionalIntParam(parameters, "attack_roll_bonus") ?? 0,
            melee_combo_stack_gain_bonus =
                ReadOptionalIntParam(parameters, "melee_combo_stack_gain_bonus") ?? 0,
            combo_attack_bonus_status_id =
                ReadOptionalStringNameParam(parameters, "combo_attack_bonus_status_id"),
            combo_attack_bonus_stack_divisor =
                ReadOptionalIntParam(parameters, "combo_attack_bonus_stack_divisor") ?? 0,
            upkeep_resource = ReadOptionalStringNameParam(parameters, "upkeep_resource"),
            upkeep_interval_tu = ReadOptionalIntParam(parameters, "upkeep_interval_tu") ?? 0,
            upkeep_base_cost = ReadOptionalIntParam(parameters, "upkeep_base_cost") ?? 0,
            upkeep_escalation_interval_tu =
                ReadOptionalIntParam(parameters, "upkeep_escalation_interval_tu") ?? 0,
            upkeep_cost_multiplier =
                ReadOptionalIntParam(parameters, "upkeep_cost_multiplier") ?? 1,
            upkeep_elapsed_tu = ReadOptionalIntParam(parameters, "upkeep_elapsed_tu") ?? 0,
            break_on_hard_control =
                ReadOptionalBoolParam(parameters, "break_on_hard_control"),
            termination_status_id =
                ReadOptionalStringNameParam(parameters, "termination_status_id"),
            termination_status_duration_tu =
                ReadOptionalIntParam(parameters, "termination_status_duration_tu") ?? 0,
            termination_attack_roll_penalty =
                ReadOptionalIntParam(parameters, "termination_attack_roll_penalty") ?? 0,
            termination_cooldown_tu =
                ReadOptionalIntParam(parameters, "termination_cooldown_tu") ?? 0,
            attack_roll_advantage = ReadOptionalBoolParam(parameters, "attack_roll_advantage"),
            consume_on_next_attack_check = ReadOptionalBoolParam(
                parameters,
                "consume_on_next_attack_check"
            ),
            consume_on_next_save = ReadOptionalBoolParam(parameters, "consume_on_next_save"),
            move_point_capacity_delta =
                ReadOptionalIntParam(parameters, "move_point_capacity_delta") ?? 0,
            undispellable = ReadOptionalBoolParam(parameters, "undispellable"),
            dispellable_magic = ReadOptionalBoolParam(parameters, "dispellable_magic"),
            dispellable_harmful_magic = ReadOptionalBoolParam(parameters, "dispellable_harmful_magic"),
            dispellable_beneficial_magic = ReadOptionalBoolParam(parameters, "dispellable_beneficial_magic"),
            damage_tag = ReadOptionalStringNameParam(parameters, "damage_tag"),
            damage_tags = ReadStringNameListParam(parameters, "damage_tags"),
            damage_category = ReadOptionalStringNameParam(parameters, "damage_category"),
            mitigation_tier = ReadOptionalStringNameParam(parameters, "mitigation_tier"),
            dr_bypass_tag = ReadOptionalStringNameParam(parameters, "dr_bypass_tag"),
            body_size_category_override = ReadOptionalStringNameParam(
                parameters,
                "body_size_category_override"
            ),
            previous_body_size_category = ReadOptionalStringNameParam(
                parameters,
                "previous_body_size_category"
            ),
            self_save_before_timeline_tick = ReadOptionalBoolParam(parameters, "self_save_before_timeline_tick"),
            timeline_equipment_generated = ReadOptionalBoolParam(parameters, "timeline_equipment_generated"),
            timeline_ignore_half_resistance = ReadOptionalBoolParam(parameters, "timeline_ignore_half_resistance"),
            timeline_spell_damage_percent_bonus = ReadOptionalIntParam(parameters, "timeline_spell_damage_percent_bonus") ?? 0,
            self_save_dc = ReadOptionalIntParam(parameters, "self_save_dc") ?? 0,
            self_save_ability = ReadOptionalStringNameParam(parameters, "self_save_ability"),
            self_save_tag = ReadOptionalStringNameParam(parameters, "self_save_tag"),
            self_save_roll_override = ReadOptionalIntParam(parameters, "self_save_roll_override"),
            source_skill_level = ReadOptionalIntParam(parameters, "skill_level"),
            death_prevention_priority = ReadOptionalIntParam(parameters, "death_prevention_priority") ?? 0,
            save_bonus = ReadOptionalIntParam(parameters, "save_bonus") ?? 0,
            control_save_bonus = ReadOptionalIntParam(parameters, "control_save_bonus") ?? 0,
            passive_reduction = ReadOptionalIntParam(parameters, "passive_reduction") ?? 0,
            content_dr = ReadOptionalIntParam(parameters, "content_dr") ?? 0,
            guard_block = ReadOptionalIntParam(parameters, "guard_block") ?? 0,
            range_bonus = ReadOptionalIntParam(parameters, "range_bonus") ?? 0,
            save_advantage_tags = ReadStringNameListParam(parameters, "save_advantage_tags"),
            save_disadvantage_tags = ReadStringNameListParam(parameters, "save_disadvantage_tags"),
            save_immunity_tags = ReadStringNameListParam(parameters, "save_immunity_tags"),
            status_tags = ReadStringNameListParam(parameters, "status_tags"),
            save_bonus_by_tag = ReadStringNameIntMapParam(parameters, "save_bonus_by_tag"),
            stacks = stacks,
            duration = durationValue,
            display_label = displayLabelValue,
            tick_interval_tu = tickIntervalValue,
            next_tick_at_tu = nextTickAtValue,
            timeline_damage_dice_count = timelineDamageDiceCountValue,
            timeline_damage_dice_sides = timelineDamageDiceSidesValue,
            timeline_damage_flat_bonus = timelineDamageFlatBonusValue,
            skip_next_turn_end_decay = skipDecayValue,
            counts_as_debuff_override = countsAsDebuffOverrideValue,
            counts_as_debuff = countsAsDebuffValue,
            lock_counterattack = lockCounterattackValue,
            lock_guard = lockGuardValue,
            CommandLockCategory = commandLockCategory,
            lock_dodge_bonus = lockDodgeBonusValue,
            incoming_attack_roll_disadvantage = incomingAttackRollDisadvantageValue,
            lock_crit = lockCritValue,
            skip_turn = ReadOptionalBoolParam(parameters, "skip_turn"),
            lock_facing = ReadOptionalBoolParam(parameters, "lock_facing"),
            break_on_positive_damage = ReadOptionalBoolParam(
                parameters,
                "break_on_positive_damage"
            ),
            on_removed_status_id = ReadOptionalStringNameParam(
                parameters,
                "on_removed_status_id"
            ),
            on_removed_status_duration_tu = ReadOptionalIntParam(
                parameters,
                "on_removed_status_duration_tu"
            ) ?? 0,
            on_removed_status_natural_expire_only = ReadOptionalBoolParam(
                parameters,
                "on_removed_status_natural_expire_only"
            ),
            on_removed_status_save_immunity_tags = ReadStringNameListParam(
                parameters,
                "on_removed_status_save_immunity_tags"
            ),
            on_removed_status_undispellable = ReadOptionalBoolParam(
                parameters,
                "on_removed_status_undispellable"
            ),
            on_removed_status_consume_after_normal_turn = ReadOptionalBoolParam(
                parameters,
                "on_removed_status_consume_after_normal_turn"
            ),
            consume_after_normal_turn = ReadOptionalBoolParam(
                parameters,
                "consume_after_normal_turn"
            ),
            forced_weapon_confusion = ReadOptionalBoolParam(
                parameters,
                "forced_weapon_confusion"
            ),
            forced_weapon_confusion_activation_damage_dice_count = ReadOptionalIntParam(
                parameters,
                "forced_weapon_confusion_activation_damage_dice_count"
            ) ?? 0,
            forced_weapon_confusion_activation_damage_dice_sides = ReadOptionalIntParam(
                parameters,
                "forced_weapon_confusion_activation_damage_dice_sides"
            ) ?? 0,
            forced_weapon_confusion_activation_damage_max_triggers = ReadOptionalIntParam(
                parameters,
                "forced_weapon_confusion_activation_damage_max_triggers"
            ) ?? 0,
            forced_weapon_confusion_activation_damage_trigger_count = ReadOptionalIntParam(
                parameters,
                "forced_weapon_confusion_activation_damage_trigger_count"
            ) ?? 0,
            grants_nonlethal_defeat_eligibility = ReadOptionalBoolParam(
                parameters,
                "grants_nonlethal_defeat_eligibility"
            ),
            main_skill_lock_other_debuff_count = mainSkillLockOtherDebuffCountValue,
            completion_activation_key = completionActivationKeyValue,
            completion_due_tu = completionDueTuValue,
            completion_claimed = completionClaimedValue,
            completion_heal_dice_count = completionHealDiceCountValue,
            completion_heal_dice_sides = completionHealDiceSidesValue,
            completion_heal_flat_bonus = completionHealFlatBonusValue,
        };
        state.SetParamsTyped(CopyResidualParamsPlain(parameters));
        if (sourceContributions.Count > 0)
        {
            state.ReplaceSourceContributionsTyped(sourceContributions);
            state.RebuildSourceContributionAggregateTyped();
            if (
                state.source_unit_id != new StringName(sourceUnitId)
                || state.power != power
                || state.stacks != stacks
                || state.duration != durationValue
                || state.tick_interval_tu != tickIntervalValue
                || state.next_tick_at_tu != nextTickAtValue
                || state.timeline_damage_dice_count != timelineDamageDiceCountValue
                || state.timeline_damage_dice_sides != timelineDamageDiceSidesValue
                || state.timeline_damage_flat_bonus != timelineDamageFlatBonusValue
            )
            {
                return null;
            }
        }
        if (!TryReadHealingState(effectDict, state))
            return null;
        if (effectDict.ContainsKey("mitigation_bypass_weapon_material"))
        {
            if (!TryGetStringLike(effectDict, "mitigation_bypass_weapon_material", out string material)
                || !WeaponMaterialContentRules.TryParse(material, out var kind) || kind == WeaponMaterialKind.Unspecified
                || state.damage_category != "physical" || (state.mitigation_tier != "half" && state.mitigation_tier != "immune"))
                return null;
            state.MitigationBypassWeaponMaterial = kind;
        }
        return state;
    }

    private Dictionary<string, object> BuildParamsProjection()
    {
        Dictionary<string, object> projected = RuntimePlainPayload.CloneDictionary(_params);
        if (incoming_damage_multiplier.HasValue)
        {
            projected["incoming_damage_multiplier"] = incoming_damage_multiplier.Value;
        }
        if (outgoing_damage_multiplier.HasValue)
        {
            projected["outgoing_damage_multiplier"] = outgoing_damage_multiplier.Value;
        }
        if (source_profile_id != "")
        {
            projected["source"] = source_profile_id;
        }
        if (source_layer_id != "")
        {
            projected["layer_id"] = source_layer_id;
        }
        if (source_skill_id != "")
        {
            projected["source_skill_id"] = source_skill_id;
        }
        if (stack_behavior != "")
        {
            projected["stack_behavior"] = stack_behavior;
        }
        if (stack_limit > 0)
        {
            projected["stack_limit"] = stack_limit;
        }
        if (heal_multiplier_percent.HasValue)
        {
            projected["heal_multiplier_percent"] = heal_multiplier_percent.Value;
        }
        if (shield_gain_multiplier_percent.HasValue)
        {
            projected["shield_gain_multiplier_percent"] = shield_gain_multiplier_percent.Value;
        }
        if (attack_roll_penalty >= 0)
        {
            projected["attack_roll_penalty"] = attack_roll_penalty;
        }
        if (armor_class_bonus_per_stack > 0)
        {
            projected["armor_class_bonus_per_stack"] = armor_class_bonus_per_stack;
        }
        if (source_bound_attack_roll_penalty > 0)
        {
            projected["source_bound_attack_roll_penalty"] = source_bound_attack_roll_penalty;
            projected["source_bound_attack_roll_penalty_min_stacks"] =
                Mathf.Max(source_bound_attack_roll_penalty_min_stacks, 1);
        }
        if (source_bound_incoming_attack_roll_bonus_per_stack > 0)
        {
            projected["source_bound_incoming_attack_roll_bonus_per_stack"] =
                source_bound_incoming_attack_roll_bonus_per_stack;
            projected["source_bound_incoming_attack_roll_bonus_min_stacks"] =
                Mathf.Max(source_bound_incoming_attack_roll_bonus_min_stacks, 1);
        }
        if (source_bound_weapon_bonus_damage_dice_count > 0)
        {
            projected["source_bound_weapon_bonus_damage_dice_count"] =
                source_bound_weapon_bonus_damage_dice_count;
            projected["source_bound_weapon_bonus_damage_dice_sides"] =
                source_bound_weapon_bonus_damage_dice_sides;
            if (source_bound_weapon_bonus_damage_dice_bonus != 0)
            {
                projected["source_bound_weapon_bonus_damage_dice_bonus"] =
                    source_bound_weapon_bonus_damage_dice_bonus;
            }
        }
        if (attack_roll_bonus != 0)
        {
            projected["attack_roll_bonus"] = attack_roll_bonus;
        }
        var maintainedParams = new StatusParamProjection(projected, borrow: false);
        AppendMaintainedStatusParams(ref maintainedParams);
        if (attack_roll_advantage)
        {
            projected["attack_roll_advantage"] = true;
        }
        if (consume_on_next_attack_check)
        {
            projected["consume_on_next_attack_check"] = true;
        }
        if (consume_on_next_save)
        {
            projected["consume_on_next_save"] = true;
        }
        if (move_point_capacity_delta != 0)
        {
            projected["move_point_capacity_delta"] = move_point_capacity_delta;
        }
        if (undispellable)
        {
            projected["undispellable"] = true;
        }
        if (dispellable_magic)
        {
            projected["dispellable_magic"] = true;
        }
        if (dispellable_harmful_magic)
        {
            projected["dispellable_harmful_magic"] = true;
        }
        if (dispellable_beneficial_magic)
        {
            projected["dispellable_beneficial_magic"] = true;
        }
        if (damage_tag != "")
        {
            projected["damage_tag"] = damage_tag;
        }
        if ((damage_tags?.Count ?? 0) > 0)
        {
            projected["damage_tags"] =
                ProgressionDataUtils.string_name_array_to_string_array(damage_tags);
        }
        if (damage_category != "")
        {
            projected["damage_category"] = damage_category;
        }
        if (body_size_category_override != "")
        {
            projected["body_size_category_override"] = body_size_category_override;
        }
        if (previous_body_size_category != "")
        {
            projected["previous_body_size_category"] = previous_body_size_category;
        }
        if (self_save_before_timeline_tick) projected["self_save_before_timeline_tick"] = true;
        if (timeline_equipment_generated) projected["timeline_equipment_generated"] = true;
        if (timeline_ignore_half_resistance) projected["timeline_ignore_half_resistance"] = true;
        if (timeline_spell_damage_percent_bonus > 0) projected["timeline_spell_damage_percent_bonus"] = timeline_spell_damage_percent_bonus;
        if (self_save_dc > 0)
        {
            projected["self_save_dc"] = self_save_dc;
        }
        if (self_save_ability != "")
        {
            projected["self_save_ability"] = self_save_ability;
        }
        if (self_save_tag != "")
        {
            projected["self_save_tag"] = self_save_tag;
        }
        if (self_save_roll_override.HasValue)
        {
            projected["self_save_roll_override"] = self_save_roll_override.Value;
        }
        if (source_skill_level.HasValue)
        {
            projected["skill_level"] = source_skill_level.Value;
        }
        if (death_prevention_priority > 0)
        {
            projected["death_prevention_priority"] = death_prevention_priority;
        }
        if (mitigation_tier != "")
        {
            projected["mitigation_tier"] = mitigation_tier;
        }
        if (dr_bypass_tag != "")
        {
            projected["dr_bypass_tag"] = dr_bypass_tag;
        }
        if (save_bonus != 0)
        {
            projected["save_bonus"] = save_bonus;
        }
        if (control_save_bonus != 0)
        {
            projected["control_save_bonus"] = control_save_bonus;
        }
        if (passive_reduction != 0)
        {
            projected["passive_reduction"] = passive_reduction;
        }
        if (content_dr != 0)
        {
            projected["content_dr"] = content_dr;
        }
        if (guard_block != 0)
        {
            projected["guard_block"] = guard_block;
        }
        if (range_bonus != 0)
        {
            projected["range_bonus"] = range_bonus;
        }
        if ((save_advantage_tags?.Count ?? 0) > 0)
        {
            projected["save_advantage_tags"] =
                ProgressionDataUtils.string_name_array_to_string_array(save_advantage_tags);
        }
        if ((save_disadvantage_tags?.Count ?? 0) > 0)
        {
            projected["save_disadvantage_tags"] =
                ProgressionDataUtils.string_name_array_to_string_array(save_disadvantage_tags);
        }
        if ((save_immunity_tags?.Count ?? 0) > 0)
        {
            projected["save_immunity_tags"] =
                ProgressionDataUtils.string_name_array_to_string_array(save_immunity_tags);
        }
        if ((status_tags?.Count ?? 0) > 0)
        {
            projected["status_tags"] =
                ProgressionDataUtils.string_name_array_to_string_array(status_tags);
        }
        if ((save_bonus_by_tag?.Count ?? 0) > 0)
        {
            GDictionary projectedBonusByTag = new();
            foreach (KeyValuePair<StringName, int> entry in save_bonus_by_tag)
            {
                projectedBonusByTag[entry.Key] = entry.Value;
            }
            projected["save_bonus_by_tag"] = projectedBonusByTag;
        }
        return projected;
    }

    private Dictionary<string, object> BuildParamsPlainProjection(bool forSignature = false)
    {
        var projected = new StatusParamProjection(
            forSignature ? _params : RuntimePlainPayload.CloneDictionary(_params),
            borrow: forSignature
        );
        if (incoming_damage_multiplier.HasValue)
            projected["incoming_damage_multiplier"] = incoming_damage_multiplier.Value;
        if (outgoing_damage_multiplier.HasValue)
            projected["outgoing_damage_multiplier"] = outgoing_damage_multiplier.Value;
        if (source_profile_id?.IsEmpty != true)
            projected["source"] = source_profile_id;
        if (source_layer_id?.IsEmpty != true)
            projected["layer_id"] = source_layer_id;
        if (source_skill_id?.IsEmpty != true)
            projected["source_skill_id"] = source_skill_id;
        if (stack_behavior?.IsEmpty != true)
            projected["stack_behavior"] = stack_behavior;
        if (stack_limit > 0)
            projected["stack_limit"] = stack_limit;
        if (heal_multiplier_percent.HasValue)
            projected["heal_multiplier_percent"] = heal_multiplier_percent.Value;
        if (shield_gain_multiplier_percent.HasValue)
            projected["shield_gain_multiplier_percent"] = shield_gain_multiplier_percent.Value;
        if (attack_roll_penalty >= 0)
            projected["attack_roll_penalty"] = attack_roll_penalty;
        if (armor_class_bonus_per_stack > 0)
            projected["armor_class_bonus_per_stack"] = armor_class_bonus_per_stack;
        if (source_bound_attack_roll_penalty > 0)
        {
            projected["source_bound_attack_roll_penalty"] = source_bound_attack_roll_penalty;
            projected["source_bound_attack_roll_penalty_min_stacks"] =
                Mathf.Max(source_bound_attack_roll_penalty_min_stacks, 1);
        }
        if (source_bound_incoming_attack_roll_bonus_per_stack > 0)
        {
            projected["source_bound_incoming_attack_roll_bonus_per_stack"] =
                source_bound_incoming_attack_roll_bonus_per_stack;
            projected["source_bound_incoming_attack_roll_bonus_min_stacks"] =
                Mathf.Max(source_bound_incoming_attack_roll_bonus_min_stacks, 1);
        }
        if (source_bound_weapon_bonus_damage_dice_count > 0)
        {
            projected["source_bound_weapon_bonus_damage_dice_count"] =
                source_bound_weapon_bonus_damage_dice_count;
            projected["source_bound_weapon_bonus_damage_dice_sides"] =
                source_bound_weapon_bonus_damage_dice_sides;
            if (source_bound_weapon_bonus_damage_dice_bonus != 0)
            {
                projected["source_bound_weapon_bonus_damage_dice_bonus"] =
                    source_bound_weapon_bonus_damage_dice_bonus;
            }
        }
        if (attack_roll_bonus != 0)
            projected["attack_roll_bonus"] = attack_roll_bonus;
        AppendMaintainedStatusParams(ref projected);
        if (attack_roll_advantage)
            projected["attack_roll_advantage"] = true;
        if (consume_on_next_attack_check)
            projected["consume_on_next_attack_check"] = true;
        if (consume_on_next_save)
            projected["consume_on_next_save"] = true;
        if (move_point_capacity_delta != 0)
            projected["move_point_capacity_delta"] = move_point_capacity_delta;
        if (undispellable)
            projected["undispellable"] = true;
        if (dispellable_magic)
            projected["dispellable_magic"] = true;
        if (dispellable_harmful_magic)
            projected["dispellable_harmful_magic"] = true;
        if (dispellable_beneficial_magic)
            projected["dispellable_beneficial_magic"] = true;
        if (damage_tag?.IsEmpty != true)
            projected["damage_tag"] = damage_tag;
        if ((damage_tags?.Count ?? 0) > 0)
            projected["damage_tags"] = BuildPlainStringList(damage_tags);
        if (damage_category?.IsEmpty != true)
            projected["damage_category"] = damage_category;
        if (body_size_category_override?.IsEmpty != true)
            projected["body_size_category_override"] = body_size_category_override;
        if (previous_body_size_category?.IsEmpty != true)
            projected["previous_body_size_category"] = previous_body_size_category;
        if (self_save_before_timeline_tick) projected["self_save_before_timeline_tick"] = true;
        if (timeline_equipment_generated) projected["timeline_equipment_generated"] = true;
        if (timeline_ignore_half_resistance) projected["timeline_ignore_half_resistance"] = true;
        if (timeline_spell_damage_percent_bonus > 0) projected["timeline_spell_damage_percent_bonus"] = timeline_spell_damage_percent_bonus;
        if (self_save_dc > 0)
            projected["self_save_dc"] = self_save_dc;
        if (self_save_ability?.IsEmpty != true)
            projected["self_save_ability"] = self_save_ability;
        if (self_save_tag?.IsEmpty != true)
            projected["self_save_tag"] = self_save_tag;
        if (self_save_roll_override.HasValue)
            projected["self_save_roll_override"] = self_save_roll_override.Value;
        if (source_skill_level.HasValue)
            projected["skill_level"] = source_skill_level.Value;
        if (death_prevention_priority > 0)
            projected["death_prevention_priority"] = death_prevention_priority;
        if (mitigation_tier?.IsEmpty != true)
            projected["mitigation_tier"] = mitigation_tier;
        if (dr_bypass_tag?.IsEmpty != true)
            projected["dr_bypass_tag"] = dr_bypass_tag;
        if (save_bonus != 0)
            projected["save_bonus"] = save_bonus;
        if (control_save_bonus != 0)
            projected["control_save_bonus"] = control_save_bonus;
        if (passive_reduction != 0)
            projected["passive_reduction"] = passive_reduction;
        if (content_dr != 0)
            projected["content_dr"] = content_dr;
        if (guard_block != 0)
            projected["guard_block"] = guard_block;
        if (range_bonus != 0)
            projected["range_bonus"] = range_bonus;
        if ((save_advantage_tags?.Count ?? 0) > 0)
            projected["save_advantage_tags"] = BuildPlainStringList(save_advantage_tags);
        if ((save_disadvantage_tags?.Count ?? 0) > 0)
            projected["save_disadvantage_tags"] = BuildPlainStringList(save_disadvantage_tags);
        if ((save_immunity_tags?.Count ?? 0) > 0)
            projected["save_immunity_tags"] = BuildPlainStringList(save_immunity_tags);
        if ((status_tags?.Count ?? 0) > 0)
            projected["status_tags"] = BuildPlainStringList(status_tags);
        if (skip_turn)
            projected["skip_turn"] = true;
        if (lock_facing)
            projected["lock_facing"] = true;
        if (break_on_positive_damage)
            projected["break_on_positive_damage"] = true;
        if (on_removed_status_id?.IsEmpty != true)
            projected["on_removed_status_id"] = on_removed_status_id;
        if (on_removed_status_duration_tu > 0)
            projected["on_removed_status_duration_tu"] = on_removed_status_duration_tu;
        if (on_removed_status_natural_expire_only)
            projected["on_removed_status_natural_expire_only"] = true;
        if ((on_removed_status_save_immunity_tags?.Count ?? 0) > 0)
        {
            projected["on_removed_status_save_immunity_tags"] =
                BuildPlainStringList(on_removed_status_save_immunity_tags);
        }
        if (on_removed_status_undispellable)
            projected["on_removed_status_undispellable"] = true;
        if (on_removed_status_consume_after_normal_turn)
            projected["on_removed_status_consume_after_normal_turn"] = true;
        if (consume_after_normal_turn)
            projected["consume_after_normal_turn"] = true;
        if (forced_weapon_confusion)
            projected["forced_weapon_confusion"] = true;
        if (forced_weapon_confusion_activation_damage_dice_count > 0)
            projected["forced_weapon_confusion_activation_damage_dice_count"] =
                forced_weapon_confusion_activation_damage_dice_count;
        if (forced_weapon_confusion_activation_damage_dice_sides > 0)
            projected["forced_weapon_confusion_activation_damage_dice_sides"] =
                forced_weapon_confusion_activation_damage_dice_sides;
        if (forced_weapon_confusion_activation_damage_max_triggers > 0)
            projected["forced_weapon_confusion_activation_damage_max_triggers"] =
                forced_weapon_confusion_activation_damage_max_triggers;
        if (forced_weapon_confusion_activation_damage_trigger_count > 0)
            projected["forced_weapon_confusion_activation_damage_trigger_count"] =
                forced_weapon_confusion_activation_damage_trigger_count;
        if (grants_nonlethal_defeat_eligibility)
            projected["grants_nonlethal_defeat_eligibility"] = true;
        if ((save_bonus_by_tag?.Count ?? 0) > 0)
        {
            var projectedBonusByTag = new Dictionary<StringName, int>();
            foreach ((StringName key, int value) in save_bonus_by_tag)
                projectedBonusByTag[key] = value;
            projected["save_bonus_by_tag"] = projectedBonusByTag;
        }
        return projected.Values;
    }

    // The signature reads these facts synchronously. Keep the existing value
    // graph borrowed until a typed field has to override a residual parameter.
    private struct StatusParamProjection
    {
        private readonly Dictionary<string, object> _values;
        private Dictionary<string, object> _projected;

        internal StatusParamProjection(Dictionary<string, object> values, bool borrow)
        {
            _values = values;
            _projected = borrow ? null : values;
        }

        internal readonly Dictionary<string, object> Values => _projected ?? _values;

        internal object this[string key]
        {
            set => (_projected ??= new(_values, System.StringComparer.Ordinal))[key] = value;
        }
    }

    private void AppendMaintainedStatusParams(ref StatusParamProjection projected)
    {
        if (melee_combo_stack_gain_bonus > 0)
            projected["melee_combo_stack_gain_bonus"] = melee_combo_stack_gain_bonus;
        if (combo_attack_bonus_status_id?.IsEmpty != true)
            projected["combo_attack_bonus_status_id"] = combo_attack_bonus_status_id;
        if (combo_attack_bonus_stack_divisor > 0)
            projected["combo_attack_bonus_stack_divisor"] = combo_attack_bonus_stack_divisor;
        if (upkeep_resource?.IsEmpty != true)
            projected["upkeep_resource"] = upkeep_resource;
        if (upkeep_interval_tu > 0)
            projected["upkeep_interval_tu"] = upkeep_interval_tu;
        if (upkeep_base_cost > 0)
            projected["upkeep_base_cost"] = upkeep_base_cost;
        if (upkeep_escalation_interval_tu > 0)
            projected["upkeep_escalation_interval_tu"] = upkeep_escalation_interval_tu;
        if (upkeep_cost_multiplier > 1)
            projected["upkeep_cost_multiplier"] = upkeep_cost_multiplier;
        if (upkeep_elapsed_tu > 0)
            projected["upkeep_elapsed_tu"] = upkeep_elapsed_tu;
        if (break_on_hard_control)
            projected["break_on_hard_control"] = true;
        if (termination_status_id?.IsEmpty != true)
            projected["termination_status_id"] = termination_status_id;
        if (termination_status_duration_tu > 0)
            projected["termination_status_duration_tu"] = termination_status_duration_tu;
        if (termination_attack_roll_penalty > 0)
            projected["termination_attack_roll_penalty"] = termination_attack_roll_penalty;
        if (termination_cooldown_tu > 0)
            projected["termination_cooldown_tu"] = termination_cooldown_tu;
    }

    private static List<object> BuildPlainStringList(IEnumerable<StringName> values)
    {
        var result = new List<object>();
        foreach (StringName value in values ?? System.Array.Empty<StringName>())
            result.Add(value.ToString());
        return result;
    }

    private void ReplaceParams(GDictionary values)
    {
        _params.Clear();
        foreach (
            KeyValuePair<string, object> entry in RuntimePlainPayload.NormalizeDictionary(
                values ?? new GDictionary(),
                "BattleStatusEffectState.@params"
            )
        )
        {
            if (!string.IsNullOrEmpty(entry.Key))
                _params[entry.Key] = entry.Value;
        }
    }

    internal void SetParamsTyped(IReadOnlyDictionary<string, object> values)
    {
        _params.Clear();
        foreach (
            KeyValuePair<string, object> entry in RuntimePlainPayload.CloneDictionary(values)
        )
        {
            _params[entry.Key] = entry.Value;
        }
    }

    internal static Dictionary<string, object> CopyResidualParamsPlain(GDictionary parameters)
    {
        Dictionary<string, object> residual = RuntimePlainPayload.NormalizeDictionary(
            parameters ?? new GDictionary(),
            "BattleStatusEffectState.CopyResidualParams"
        );
        foreach (string key in FormalParamKeys)
        {
            residual.Remove(key);
        }
        return residual;
    }

    internal static Dictionary<string, object> CopyResidualParamsPlain(
        IReadOnlyDictionary<string, object> parameters
    )
    {
        Dictionary<string, object> residual = RuntimePlainPayload.CloneDictionary(parameters);
        foreach (string key in FormalParamKeys)
        {
            residual.Remove(key);
        }
        return residual;
    }

    private static bool HasCurrentSchemaFields(GDictionary effectDict)
    {
        foreach (string field in RequiredSchemaFields)
        {
            if (!effectDict.ContainsKey(field))
            {
                return false;
            }
        }
        foreach (var keyValue in effectDict.Keys)
        {
            string key = keyValue.ToString();
            if (!HasString(RequiredSchemaFields, key) && !HasString(OptionalSchemaFields, key))
            {
                return false;
            }
        }
        return true;
    }

    private static bool TryGetStringLike(GDictionary data, string key, out string value)
    {
        if (data != null && data.ContainsKey(key) && IsStringLikeField(data, key))
        {
            value = data[key].ToString();
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryGetStrictInt(GDictionary data, string key, out int value)
    {
        if (data != null && data.ContainsKey(key) && IsFieldType(data, key, "Int"))
        {
            value = data[key].AsInt32();
            return true;
        }
        value = 0;
        return false;
    }

    private static bool TryGetDictionary(GDictionary data, string key, out GDictionary value)
    {
        if (data != null && data.ContainsKey(key) && IsFieldType(data, key, "Dictionary"))
        {
            value = data[key].AsGodotDictionary();
            return true;
        }
        value = new GDictionary();
        return false;
    }

    private static bool TryReadBoolField(GDictionary data, string key, out bool value)
    {
        if (data != null && data.ContainsKey(key) && IsFieldType(data, key, "Bool"))
        {
            value = data[key].AsBool();
            return true;
        }
        value = false;
        return false;
    }

    private static int? ReadOptionalIntParam(GDictionary parameters, string key)
    {
        if (parameters != null && parameters.ContainsKey(key) && IsFieldType(parameters, key, "Int"))
        {
            return parameters[key].AsInt32();
        }
        return null;
    }

    private static double? ReadOptionalDoubleParam(GDictionary parameters, string key)
    {
        if (parameters != null && parameters.ContainsKey(key))
        {
            Variant value = parameters[key];
            if (value.VariantType == Variant.Type.Float)
            {
                return value.AsDouble();
            }
            if (value.VariantType == Variant.Type.Int)
            {
                return value.AsInt32();
            }
        }
        return null;
    }

    private static bool ReadOptionalBoolParam(GDictionary parameters, string key)
    {
        if (parameters != null && parameters.ContainsKey(key) && IsFieldType(parameters, key, "Bool"))
        {
            return parameters[key].AsBool();
        }
        return false;
    }

    private static StringName ReadOptionalStringNameParam(GDictionary parameters, string key)
    {
        if (parameters != null && parameters.ContainsKey(key) && IsStringLikeField(parameters, key))
        {
            return ProgressionDataUtils.to_string_name(parameters[key]);
        }
        return "";
    }

    private static List<StringName> ReadStringNameListParam(GDictionary parameters, string key)
    {
        if (!TryReadArray(parameters, key, out GArray values))
        {
            return new List<StringName>();
        }
        return BuildStringNameList(ProgressionDataUtils.to_string_name_array(values));
    }

    private static Dictionary<StringName, int> ReadStringNameIntMapParam(
        GDictionary parameters,
        string key
    )
    {
        var result = new Dictionary<StringName, int>();
        if (
            parameters == null
            || string.IsNullOrEmpty(key)
            || !parameters.ContainsKey(key)
            || !IsFieldType(parameters, key, "Dictionary")
        )
        {
            return result;
        }
        GDictionary mapValue = parameters[key].AsGodotDictionary();
        foreach (Variant rawKey in mapValue.Keys)
        {
            if (rawKey.VariantType != Variant.Type.StringName)
            {
                continue;
            }
            StringName tag = rawKey.AsStringName();
            Variant rawValue = mapValue[rawKey];
            if (tag == "" || rawValue.VariantType != Variant.Type.Int)
            {
                continue;
            }
            result[tag] = rawValue.AsInt32();
        }
        return result;
    }

    private static bool TryReadArray(GDictionary parameters, string key, out GArray result)
    {
        result = new GArray();
        if (
            parameters == null
            || string.IsNullOrEmpty(key)
            || !parameters.ContainsKey(key)
            || !IsFieldType(parameters, key, "Array")
        )
        {
            return false;
        }
        result = parameters[key].AsGodotArray();
        return true;
    }

    private static bool IsStringLikeField(GDictionary data, string key)
    {
        string typeName = data[key].VariantType.ToString();
        return typeName == "String" || typeName == "StringName";
    }

    private static bool IsFieldType(GDictionary data, string key, string expectedTypeName)
    {
        return data[key].VariantType.ToString() == expectedTypeName;
    }

    private static bool HasString(string[] values, string value)
    {
        foreach (string entry in values)
        {
            if (entry == value)
            {
                return true;
            }
        }
        return false;
    }

    private static List<StringName> BuildStringNameList(IEnumerable<StringName> values)
    {
        var result = new List<StringName>();
        if (values == null)
        {
            return result;
        }
        foreach (StringName value in values)
        {
            if (value != "")
            {
                result.Add(value);
            }
        }
        return result;
    }

    private static List<StringName> DuplicateNullableStringNameListExact(
        IEnumerable<StringName> values
    )
    {
        if (values == null)
            return null;
        return new List<StringName>(values);
    }

    private static Dictionary<StringName, int> DuplicateNullableStringNameIntMapExact(
        IReadOnlyDictionary<StringName, int> values
    )
    {
        if (values == null)
            return null;
        return new Dictionary<StringName, int>(values);
    }

    private static Dictionary<StringName, int> BuildStringNameIntMap(
        IReadOnlyDictionary<StringName, int> values
    )
    {
        var result = new Dictionary<StringName, int>();
        if (values == null)
        {
            return result;
        }
        foreach (KeyValuePair<StringName, int> entry in values)
        {
            if (entry.Key != "")
            {
                result[entry.Key] = entry.Value;
            }
        }
        return result;
    }

    internal bool HasStatusTag(StringName tag)
    {
        if (tag == "")
        {
            return false;
        }
        foreach (StringName statusTag in status_tags)
        {
            if (statusTag == tag)
            {
                return true;
            }
        }
        return false;
    }

}
