using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ActiveEquipmentAbilityBinding = BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding;
using BindingCapability = BattleEquipmentAbilityRuntimeService.BindingCapability;

internal sealed partial class BattleEquipmentAttackModifierResolver
    : IBattleEquipmentAttackCheckQuery,
      IBattleEquipmentDamageQuery
{
    private static readonly StringName EmptyId = new();

    private BattleGridService _gridService;
    private BattleEquipmentAbilityConditionEvaluator _conditionEvaluator;
    private BattleEquipmentSummonResolver _summonResolver;
    private BattleEquipmentDirectEffectActionResolver _directEffectActionResolver;
    private BattleEquipmentAbilityRuntimeService.ActiveBindingQuery
        _collectActiveBindings;
    private Func<StringName, ItemDefinition> _resolveItemDef;
    private BattleEquipmentTargetMarkResolver.RollGatePasses _rollGatePasses;
    private Func<BattleUnitState, bool> _supportsIndependentDefensePreview;
    private Func<BattleState, BattleUnitState, BattleUnitState, SkillDefinition,
        IReadOnlyList<CombatEffectDefinition>, bool> _resolveDetachedPreviewBarrier;
    private Func<BattleState, BattleUnitState, IReadOnlyDictionary<StringName, bool>, bool,
        BattleAmbushCommandPlan> _captureAmbushPlan;
    private Func<BattleUnitState, SkillDefinition, BattleEquipmentSpellCast> _captureSpell;

    bool IBattleEquipmentDamageQuery.ResolveDetachedPreviewBarrier(BattleState state, BattleUnitState actor,
        BattleUnitState target, SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects) =>
        _resolveDetachedPreviewBarrier?.Invoke(state, actor, target, skill, effects) == true;

    BattleAmbushCommandPlan IBattleEquipmentDamageQuery.CaptureAmbushPlan(BattleState state, BattleUnitState actor,
        IReadOnlyDictionary<StringName, bool> unseenByFaction, bool ownNormalAction) =>
        _captureAmbushPlan?.Invoke(state, actor, unseenByFaction, ownNormalAction);

    internal void Setup(
        BattleGridService gridService,
        BattleEquipmentAbilityConditionEvaluator conditionEvaluator,
        BattleEquipmentSummonResolver summonResolver,
        BattleEquipmentDirectEffectActionResolver directEffectActionResolver,
        BattleEquipmentAbilityRuntimeService.ActiveBindingQuery collectActiveBindings,
        Func<StringName, ItemDefinition> resolveItemDef,
        BattleEquipmentTargetMarkResolver.RollGatePasses rollGatePasses,
        Func<BattleUnitState, bool> supportsIndependentDefensePreview,
        Func<BattleState, BattleUnitState, BattleUnitState, SkillDefinition,
            IReadOnlyList<CombatEffectDefinition>, bool> resolveDetachedPreviewBarrier,
        Func<BattleState, BattleUnitState, IReadOnlyDictionary<StringName, bool>, bool,
            BattleAmbushCommandPlan> captureAmbushPlan,
        Func<BattleUnitState, SkillDefinition, BattleEquipmentSpellCast> captureSpell
    )
    {
        _gridService = gridService;
        _conditionEvaluator = conditionEvaluator;
        _summonResolver = summonResolver;
        _directEffectActionResolver = directEffectActionResolver;
        _collectActiveBindings = collectActiveBindings;
        _resolveItemDef = resolveItemDef;
        _rollGatePasses = rollGatePasses;
        _supportsIndependentDefensePreview = supportsIndependentDefensePreview;
        _resolveDetachedPreviewBarrier = resolveDetachedPreviewBarrier;
        _captureAmbushPlan = captureAmbushPlan;
        _captureSpell = captureSpell;
    }

    internal void DisposeRuntime()
    {
        _gridService = null;
        _conditionEvaluator = null;
        _summonResolver = null;
        _directEffectActionResolver = null;
        _collectActiveBindings = null;
        _resolveItemDef = null;
        _rollGatePasses = null;
        _supportsIndependentDefensePreview = null;
        _resolveDetachedPreviewBarrier = null;
        _captureAmbushPlan = null;
        _captureSpell = null;
    }

    IReadOnlyList<BattleAttackRollModifierSpec>
        IBattleEquipmentAttackCheckQuery.CollectAttackRollModifierCandidates(
            BattleAttackCheckPolicyContext context
        ) => CollectAttackRollModifierCandidates(context);

    EquipmentAttackDefenseAdjustment
        IBattleEquipmentAttackCheckQuery.CollectAttackDefenseAdjustment(
            BattleAttackCheckPolicyContext context
        ) => CollectAttackDefenseAdjustment(context);

    BattleEquipmentAbilityCriticalHitOverrideResult
        IBattleEquipmentAttackCheckQuery.ResolveCriticalHitOverride(
            BattleAttackCheckPolicyContext context
        ) => ResolveCriticalHitOverride(context);

    IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult>
        IBattleEquipmentDamageQuery.CollectBonusDamageDiceOnHit(
            BattleEquipmentAbilityBonusDamageDiceContext context
        ) => CollectBonusDamageDiceOnHit(context);

    bool IBattleEquipmentDamageQuery.SupportsIndependentDefensePreview(BattleUnitState unit) =>
        _supportsIndependentDefensePreview?.Invoke(unit) == true;

    StringName IBattleEquipmentDamageQuery.ResolveDamageRollModeOverride(
        BattleEquipmentAbilityDamageRollModeContext context
    ) => ResolveDamageRollModeOverride(context);

    IReadOnlyList<BattleEquipmentAbilityDamageReductionResult>
        IBattleEquipmentDamageQuery.CollectDamageReductions(
            BattleEquipmentAbilityDamageReductionContext context
        ) => CollectDamageReductions(context);

    IReadOnlyList<BattleEquipmentAbilityMitigationAuraResult>
        IBattleEquipmentDamageQuery.CollectMitigationAuras(
            BattleEquipmentAbilityMitigationAuraContext context
        ) => CollectMitigationAuras(context);

    IReadOnlyList<BattleEquipmentAbilityMitigationTierResult>
        IBattleEquipmentDamageQuery.CollectMitigationTiers(
            BattleEquipmentAbilityMitigationTierContext context
        ) => CollectMitigationTiers(context);

    IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult>
        IBattleEquipmentDamageQuery.CollectBonusDamageDiceForEffect(
            BattleEquipmentAbilityDirectDamageContext context
        ) => CollectBonusDamageDiceForEffect(context);

    internal List<BattleAttackRollModifierSpec> CollectAttackRollModifierCandidates(
        BattleAttackCheckPolicyContext context,
        BattleState fallbackBattleState = null
    )
    {
        var result = new List<BattleAttackRollModifierSpec>();
        BattleUnitState attacker = ResolveContextAttacker(context);
        BattleUnitState target = ResolveContextTarget(context);
        if (context == null || attacker == null || target == null)
            return result;

        foreach (
            BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(attacker)
        )
        {
            CollectAttackRollBonusActions(
                context,
                activeBinding,
                attacker,
                target,
                defensiveSource: false,
                result,
                fallbackBattleState
            );
            CollectAttackRollAdvantageActions(
                context,
                activeBinding,
                attacker,
                target,
                defensiveSource: false,
                result,
                fallbackBattleState
            );
        }
        foreach (
            BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(target)
        )
        {
            CollectAttackRollBonusActions(
                context,
                activeBinding,
                target,
                attacker,
                defensiveSource: true,
                result,
                fallbackBattleState
            );
        }
        var huntGroups = new HashSet<string>(StringComparer.Ordinal);
        if (context.battle_state != null)
            foreach (var unit in context.battle_state.EnumerateUnitsReadOnly())
                foreach (var hunt in BattleEquipmentHuntRules.GetActiveProfiles(context.battle_state, unit))
                    huntGroups.Add(BattleEquipmentHuntRules.AttackGroup(hunt.Profile));
        foreach (string group in huntGroups)
        {
            int huntBonus = BattleEquipmentHuntRules.AttackBonus(context.battle_state, _gridService, attacker, target, context.attack_action, context.delivery_kind, group, !context.has_repeat_stage_spec || context.repeat_stage_spec.stage_index == 0);
            if (huntBonus > 0) result.Add(new BattleAttackRollModifierSpec
            { source_domain = "equipment_hunt", source_id = "hunt_focus", label = "猎物专注", modifier_delta = huntBonus, stack_key = group, stack_mode = "max", target_team_filter = "enemy", endpoint_mode = "target", footprint_mode = "any_cell", applies_to = "attack_roll" });
        }
        CollectRangedModifierAttackRollBonus(context, attacker, result);
        CollectPrecisionAttackRollBonus(context, attacker, target, result);
        CollectSpellAttackBonus(context, attacker, result);
        int resourceAttackBonus = BattleEquipmentResourceRules.AttackBonus(context.battle_state, attacker);
        if (resourceAttackBonus > 0) result.Add(new BattleAttackRollModifierSpec
        { source_domain = "equipment_resource", source_id = "resource_form_attack", label = "过载", modifier_delta = resourceAttackBonus,
            stack_key = "equipment_resource_form_attack", stack_mode = "max", target_team_filter = "enemy", endpoint_mode = "target", footprint_mode = "any_cell", applies_to = "attack_roll" });
        int defenseAttackBonus = BattleEquipmentDefenseRules.TimedAttackBonus(attacker, context.battle_state?.timeline?.current_tu ?? 0);
        if (defenseAttackBonus > 0) result.Add(new BattleAttackRollModifierSpec
        { source_domain = "equipment_defense", source_id = "defense_attack_bonus", label = "鼓舞与牺牲", modifier_delta = defenseAttackBonus, stack_key = "equipment_defense_attack", stack_mode = "max", target_team_filter = "enemy", endpoint_mode = "target", footprint_mode = "any_cell", applies_to = "attack_roll" });
        int environmentBonus = BattleEquipmentEnvironmentalModifierResolver.ResolveAttackRollBonus(
            context.battle_state ?? fallbackBattleState,
            _gridService,
            (context.battle_state ?? fallbackBattleState) != null
                ? (context.battle_state ?? fallbackBattleState).GetUnitView(attacker.unit_id)
                : BattleUnitReadView.FromUnitObject(attacker),
            _collectActiveBindings(attacker).Select(a => a.Binding));
        if (environmentBonus > 0) result.Add(new BattleAttackRollModifierSpec
        { source_domain = "equipment_environment", source_id = "environment_attack", label = "地形装备", modifier_delta = environmentBonus,
            stack_key = "equipment_environment_attack", stack_mode = "max", target_team_filter = "enemy", endpoint_mode = "target", footprint_mode = "any_cell", applies_to = "attack_roll" });
        CollectCheckAuraAttackBonuses(context, attacker, target, result);
        _summonResolver.CollectSummonedUnitAttackRollModifierActions(
            context?.battle_state ?? fallbackBattleState, context, attacker, target, result
        );
        return result;
    }

    internal EquipmentAttackDefenseAdjustment CollectAttackDefenseAdjustment(
        BattleAttackCheckPolicyContext context,
        BattleState fallbackBattleState = null
    )
    {
        var adjustment = new EquipmentAttackDefenseAdjustment();
        BattleUnitState attacker = ResolveContextAttacker(context);
        BattleUnitState target = ResolveContextTarget(context);
        if (context == null || attacker == null || target == null)
            return adjustment;

        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(attacker))
        {
            CollectAttackDefenseModifierActions(context, activeBinding, attacker, target, adjustment, fallbackBattleState);
        }
        if (context.delivery_kind == BattleAttackDeliveryKind.RangedWeapon)
        {
            int critReduction = 0;
            foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active in _collectActiveBindings(attacker))
                foreach (EquipmentRangedModifierDefinition modifier in active.Binding?.GetProfiles<EquipmentRangedModifierDefinition>() ?? Array.Empty<EquipmentRangedModifierDefinition>())
                    critReduction = Math.Max(critReduction, modifier?.NaturalD20CritThresholdReduction ?? 0);
            adjustment.AddNaturalD20CritThresholdReduction(critReduction);
        }
        var targetBindings = new List<EquipmentAbilityBindingDefinition>();
        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active in _collectActiveBindings(target))
            if (active.Binding != null)
                targetBindings.Add(active.Binding);
        adjustment.AddArmorClassBonus(
            BattleEquipmentEnvironmentalModifierResolver.ResolveArmorClassBonus(
                context.battle_state,
                _gridService,
                new BattleUnitReadView(target),
                targetBindings
            )
        );
        adjustment.AddArmorClassBonus(BattleEquipmentDefenseRules.ArmorClassBonus(
            context.battle_state,
            target,
            _gridService,
            context.delivery_kind
        ));
        adjustment.AddArmorClassBonus(BattleEquipmentHuntRules.ArmorClassBonus(context.battle_state, _gridService, target, attacker));
        adjustment.AddArmorClassPenalty(CollectCheckAuraArmorClassPenalty(context, target));
        adjustment.AddArmorClassBonus(BattleEquipmentResourceRules.ArmorClassBonus(context.battle_state, target));
        adjustment.AddArmorClassBonus(CollectCheckAuraArmorClassBonus(context, target));
        return adjustment;
    }

    private void CollectRangedModifierAttackRollBonus(
        BattleAttackCheckPolicyContext context,
        BattleUnitState attacker,
        List<BattleAttackRollModifierSpec> result
    )
    {
        if (context?.delivery_kind != BattleAttackDeliveryKind.RangedWeapon || attacker == null)
            return;
        int bonus = 0;
        StringName sourceId = "";
        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding active in _collectActiveBindings(attacker))
        {
            foreach (EquipmentRangedModifierDefinition modifier in active.Binding?.GetProfiles<EquipmentRangedModifierDefinition>() ?? Array.Empty<EquipmentRangedModifierDefinition>())
            {
                if (modifier == null || !BattleEquipmentHeightRules.HasMinimumHeightAdvantage(
                    context.battle_state, attacker, ResolveContextTarget(context), modifier.MinimumHeightAdvantage))
                    continue;
                int candidate = Math.Max(modifier?.AttackRollBonus ?? 0, 0);
                if (candidate > bonus)
                {
                    bonus = candidate;
                    sourceId = modifier.ModifierId;
                }
            }
        }
        if (bonus <= 0)
            return;
        result.Add(new BattleAttackRollModifierSpec
        {
            source_domain = "equipment_ranged_modifier",
            source_id = sourceId,
            label = "远程装备命中加值",
            modifier_delta = bonus,
            stack_key = "equipment_ranged_attack_bonus",
            stack_mode = "max",
            target_team_filter = "enemy",
            endpoint_mode = "target",
            footprint_mode = "any_cell",
            applies_to = "attack_roll",
        });
    }

    internal BattleEquipmentAbilityCriticalHitOverrideResult ResolveCriticalHitOverride(
        BattleAttackCheckPolicyContext context,
        BattleState fallbackBattleState = null
    )
    {
        BattleUnitState attacker = ResolveContextAttacker(context);
        BattleUnitState target = ResolveContextTarget(context);
        if (context == null || attacker == null || target == null || context.force_hit_no_crit)
            return BattleEquipmentAbilityCriticalHitOverrideResult.None;

        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(attacker))
        {
            EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
            foreach (EquipmentAbilityReactionDefinition reaction in binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
            {
                if (
                    reaction == null
                    || reaction.Trigger != EquipmentAbilityTriggerKind.OnHit
                    || reaction.Timing != EquipmentAbilityTimingKind.BeforeHit
                    || !_conditionEvaluator.ConditionGroupPasses(
                        reaction.ConditionGroup,
                        attacker,
                        target,
                        EquipmentAbilityFactContext.FromAttackCheck(context),
                        activeBinding,
                        fallbackBattleState
                    )
                )
                {
                    continue;
                }
                foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
                {
                    if (
                        action == null
                        || action.Kind != EquipmentAbilityActionKind.CriticalHitOverride
                        || action.PayloadDefinition is not CriticalHitOverrideActionPayloadDefinition payload
                        || (payload.RequireWeaponDamage && !ContextIncludesWeaponDamage(context))
                        || !AttackRollPayloadSelectorMatches(payload.TargetSelector, defensiveSource: false)
                        || !_conditionEvaluator.ConditionGroupPasses(
                            action.ConditionGroup,
                            attacker,
                            target,
                            EquipmentAbilityFactContext.FromAttackCheck(context),
                            activeBinding,
                            fallbackBattleState
                        )
                        || !_rollGatePasses(
                            action.RollGate,
                            binding.BindingId,
                            reaction.ReactionId,
                            action.ActionId,
                            forcedRollValue: 0,
                            result: null
                        )
                    )
                    {
                        continue;
                    }
                    return new BattleEquipmentAbilityCriticalHitOverrideResult
                    {
                        ForceCriticalOnHit = true,
                        SourceEquipmentInstanceId =
                            activeBinding.Source?.SourceEquipmentInstanceId ?? EmptyId,
                        BindingId = binding.BindingId,
                        ActionId = action.ActionId,
                    };
                }
            }
        }
        return BattleEquipmentAbilityCriticalHitOverrideResult.None;
    }

    private void CollectAttackRollBonusActions(
        BattleAttackCheckPolicyContext context,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        bool defensiveSource,
        List<BattleAttackRollModifierSpec> result,
        BattleState fallbackBattleState
    )
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        if (binding?.Reactions == null || result == null)
            return;
        foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
        {
            if (
                reaction == null
                || reaction.Trigger != EquipmentAbilityTriggerKind.OnHit
                || reaction.Timing != EquipmentAbilityTimingKind.BeforeHit
                || !_conditionEvaluator.ConditionGroupPasses(
                    reaction.ConditionGroup,
                    sourceUnit,
                    targetUnit,
                    EquipmentAbilityFactContext.FromAttackCheck(context),
                    activeBinding,
                    fallbackBattleState
                )
            )
            {
                continue;
            }
            foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (
                    action == null
                    || action.Kind != EquipmentAbilityActionKind.AttackRollBonus
                    || action.PayloadDefinition is not AttackRollBonusActionPayloadDefinition payload
                    || (payload.RequireWeaponDamage && !ContextIncludesWeaponDamage(context))
                    || (payload.MeleeOnly && context.delivery_kind != BattleAttackDeliveryKind.MeleeWeapon)
                    || (payload.RequireActiveCommand && !IsActiveCommandAttackCheck(context, sourceUnit, targetUnit))
                    || (payload.RequiredTargetStatusAtCommandStart?.IsEmpty == false
                        && !TargetHadStatusAtCommandStart(context, targetUnit, payload.RequiredTargetStatusAtCommandStart))
                    || !AttackRollPayloadSelectorMatches(payload.TargetSelector, defensiveSource)
                    || !_conditionEvaluator.ConditionGroupPasses(
                        action.ConditionGroup,
                        sourceUnit,
                        targetUnit,
                        EquipmentAbilityFactContext.FromAttackCheck(context),
                        activeBinding,
                        fallbackBattleState
                    )
                    || !_rollGatePasses(
                        action.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        action.ActionId,
                        forcedRollValue: 0,
                        result: null
                    )
                )
                {
                    continue;
                }
                int modifierDelta = ResolveAttackRollBonusDelta(payload, sourceUnit);
                if (modifierDelta == 0)
                {
                    continue;
                }
                result.Add(
                    new BattleAttackRollModifierSpec
                    {
                        source_domain = "equipment_ability",
                        source_id = binding.BindingId,
                        source_instance_id =
                            activeBinding.Source?.SourceEquipmentInstanceId.ToString() ?? "",
                        label = BattleEquipmentAbilityRuntimeService.ResolveActionLabel(binding, payload.Label),
                        modifier_delta = modifierDelta,
                        stack_key = action.ActionId?.IsEmpty == false
                            ? action.ActionId
                            : binding.BindingId,
                        stack_mode = payload.StackMode?.IsEmpty != false ? BattleEquipmentAbilityRuntimeService.StackModeMax : payload.StackMode,
                        target_team_filter = defensiveSource ? "any" : "enemy",
                        endpoint_mode = "target",
                        footprint_mode = "any_cell",
                        applies_to = "attack_roll",
                    }
                );
            }
        }
    }

    private static int ResolveAttackRollBonusDelta(
        AttackRollBonusActionPayloadDefinition payload,
        BattleUnitState sourceUnit
    )
    {
        if (payload == null)
            return 0;
        int result = payload.Bonus;
        StringName attributeModifierId =
            ProgressionDataUtils.to_string_name(payload.AttributeModifierId);
        if (attributeModifierId?.IsEmpty == false && sourceUnit?.attribute_snapshot != null)
        {
            result += sourceUnit.attribute_snapshot.GetValue(attributeModifierId);
        }
        return result;
    }

    private static bool IsActiveCommandAttackCheck(BattleAttackCheckPolicyContext context,
        BattleUnitState source, BattleUnitState target)
    {
        if (source == null || target == null || source.EquipmentSpellCast?.IsEquipmentTriggered == true
            || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, "enemy")) return false;
        if (context.attack_action != null)
            return context.attack_action.Origin.OriginKind == "player_command";
        // Policy previews evaluate a new active command before a logical action exists.
        return context.check_route.ToString().Contains("preview", StringComparison.Ordinal);
    }

    private static bool TargetHadStatusAtCommandStart(BattleAttackCheckPolicyContext context,
        BattleUnitState target, StringName statusId) =>
        context.attack_action != null
            ? context.attack_action.RootDamageState.TargetHadStatus(target.unit_id, statusId)
            : target?.GetStatusEffect(statusId)?.stacks > 0;

    internal static int ClampSignedModifier(int value, int maxAbsolute)
    {
        int limit = Math.Max(maxAbsolute, 0);
        if (limit == 0)
            return value;
        return Math.Clamp(value, -limit, limit);
    }

    private void CollectAttackRollAdvantageActions(
        BattleAttackCheckPolicyContext context,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        bool defensiveSource,
        List<BattleAttackRollModifierSpec> result,
        BattleState fallbackBattleState
    )
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        if (binding?.Reactions == null || result == null)
            return;
        foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
        {
            if (
                reaction == null
                || reaction.Trigger != EquipmentAbilityTriggerKind.OnHit
                || reaction.Timing != EquipmentAbilityTimingKind.BeforeHit
                || !_conditionEvaluator.ConditionGroupPasses(
                    reaction.ConditionGroup,
                    sourceUnit,
                    targetUnit,
                    EquipmentAbilityFactContext.FromAttackCheck(context),
                    activeBinding,
                    fallbackBattleState
                )
            )
            {
                continue;
            }
            foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (
                    action == null
                    || action.Kind != EquipmentAbilityActionKind.AttackRollAdvantage
                    || action.PayloadDefinition is not AttackRollAdvantageActionPayloadDefinition payload
                    || payload.Mode != "advantage"
                    || !AttackRollPayloadSelectorMatches(payload.TargetSelector, defensiveSource)
                    || !_conditionEvaluator.ConditionGroupPasses(
                        action.ConditionGroup,
                        sourceUnit,
                        targetUnit,
                        EquipmentAbilityFactContext.FromAttackCheck(context),
                        activeBinding,
                        fallbackBattleState
                    )
                )
                {
                    continue;
                }
                result.Add(
                    new BattleAttackRollModifierSpec
                    {
                        source_domain = "equipment_ability",
                        source_id = binding.BindingId,
                        source_instance_id =
                            activeBinding.Source?.SourceEquipmentInstanceId.ToString() ?? "",
                        label = BattleEquipmentAbilityRuntimeService.ResolveActionLabel(binding, payload.Label),
                        modifier_delta = 0,
                        stack_key = action.ActionId?.IsEmpty == false
                            ? action.ActionId
                            : binding.BindingId,
                        stack_mode = payload.StackMode?.IsEmpty != false ? BattleEquipmentAbilityRuntimeService.StackModeMax : payload.StackMode,
                        target_team_filter = defensiveSource ? "any" : "enemy",
                        endpoint_mode = "target",
                        footprint_mode = "any_cell",
                        applies_to = "attack_advantage",
                    }
                );
            }
        }
    }

    private void CollectAttackDefenseModifierActions(
        BattleAttackCheckPolicyContext context,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAttackDefenseAdjustment result,
        BattleState fallbackBattleState
    )
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        if (binding?.Reactions == null || result == null)
            return;
        foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
        {
            if (
                reaction == null
                || reaction.Trigger != EquipmentAbilityTriggerKind.OnHit
                || reaction.Timing != EquipmentAbilityTimingKind.BeforeHit
                || !_conditionEvaluator.ConditionGroupPasses(
                    reaction.ConditionGroup,
                    sourceUnit,
                    targetUnit,
                    EquipmentAbilityFactContext.FromAttackCheck(context),
                    activeBinding,
                    fallbackBattleState
                )
            )
            {
                continue;
            }
            foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (
                    action == null
                    || action.Kind != EquipmentAbilityActionKind.AttackDefenseModifier
                    || action.PayloadDefinition is not EquipmentAttackDefenseModifierDefinition payload
                    || !AttackDefensePayloadTargetFiltersPass(payload, targetUnit)
                    || !_conditionEvaluator.ConditionGroupPasses(
                        action.ConditionGroup,
                        sourceUnit,
                        targetUnit,
                        EquipmentAbilityFactContext.FromAttackCheck(context),
                        activeBinding,
                        fallbackBattleState
                    )
                    || !_rollGatePasses(
                        action.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        action.ActionId,
                        forcedRollValue: 0,
                        result: null
                    )
                )
                {
                    continue;
                }
                foreach (StringName componentId in payload.IgnoredAcComponents ?? Array.Empty<StringName>())
                {
                    result.AddIgnoredAcComponent(componentId);
                }
                foreach (EquipmentAcComponentMultiplierDefinition multiplier in payload.AcComponentMultipliers ?? Array.Empty<EquipmentAcComponentMultiplierDefinition>())
                {
                    if (multiplier != null)
                    {
                        result.AddComponentMultiplier(
                            multiplier.AcComponentId,
                            multiplier.MultiplierPercent
                        );
                    }
                }
                if (payload.LockDodgeBonus)
                {
                    result.AddLockDodgeBonus();
                }
            }
        }
    }

    private bool AttackDefensePayloadTargetFiltersPass(
        EquipmentAttackDefenseModifierDefinition payload,
        BattleUnitState targetUnit
    )
    {
        if (payload == null)
            return false;
        StringName selector = ProgressionDataUtils.to_string_name(
            payload.RequiredTargetEquipmentSelector
        );
        bool hasTagFilter = payload.RequiredTargetItemTags != null
            && payload.RequiredTargetItemTags.Count > 0;
        bool hasTypeFilter = payload.RequiredTargetEquipmentTypeIds != null
            && payload.RequiredTargetEquipmentTypeIds.Count > 0;
        if (!hasTagFilter && !hasTypeFilter && selector?.IsEmpty != false)
            return true;
        StringName slotId = "";
        if (selector == "target_armor")
            slotId = "body";
        else if (selector == "target_shield")
            slotId = "off_hand";
        if (slotId?.IsEmpty != false || targetUnit == null)
            return false;
        StringName itemId = ProgressionDataUtils.to_string_name(
            targetUnit.GetEquipmentView()?.GetEquippedItemId(slotId) ?? ""
        );
        ItemDefinition itemDef = _resolveItemDef(itemId);
        if (itemDef == null)
            return false;
        if (!BattleEquipmentAbilityRuntimeService.AllTagsPresent(itemDef, payload.RequiredTargetItemTags))
            return false;
        if (hasTypeFilter)
        {
            StringName equipmentTypeId = itemDef.GetEquipmentTypeIdNormalized();
            bool matched = false;
            foreach (StringName requiredType in payload.RequiredTargetEquipmentTypeIds)
            {
                if (equipmentTypeId == requiredType)
                {
                    matched = true;
                    break;
                }
            }
            if (!matched)
                return false;
        }
        return true;
    }

    private static bool AttackRollPayloadSelectorMatches(
        StringName targetSelector,
        bool defensiveSource
    )
    {
        StringName selector = ProgressionDataUtils.to_string_name(targetSelector);
        if (!defensiveSource)
            return selector?.IsEmpty != false || selector == "target" || selector == "attack_target";
        return selector == "attacker" || selector == "source_attacker";
    }

    private static bool ContextIncludesWeaponDamage(BattleAttackCheckPolicyContext context)
    {
        foreach (CombatEffectDefinition effect in context?.skill_definition?.CombatProfile?.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>())
        {
            if (effect != null && (effect.AddWeaponDice || effect.RequiresWeapon))
                return true;
        }
        return false;
    }

    internal IReadOnlyList<StringName> CollectProjectedWeaponEffectCategories(
        BattleUnitState sourceUnit,
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        SkillDefinition skillDefinition = null,
        CombatCastVariantDefinition castVariantDefinition = null
    )
    {
        IReadOnlyList<CombatEffectDefinition> normalizedEffects =
            effectDefinitions as IReadOnlyList<CombatEffectDefinition>
            ?? new List<CombatEffectDefinition>(
                effectDefinitions ?? Array.Empty<CombatEffectDefinition>()
            );
        BattleWeaponProjectionValues weaponProjection = sourceUnit != null
            ? sourceUnit.GetWeaponProjectionReadViewTyped().Values
            : BattleWeaponProjectionValues.Clear;
        bool declaredRangedWeaponDelivery =
            skillDefinition?.CombatProfile?.AttackDeliveryKind
                == BattleSpellAttackDeliveryKind.RangedWeapon
            && BattleAttackDeliveryRules.Resolve(
                skillDefinition,
                normalizedEffects,
                sourceUnit
            ) == BattleAttackDeliveryKind.RangedWeapon;
        if (
            sourceUnit == null
            || weaponProjection.ItemId?.IsEmpty != false
            || weaponProjection.RangeType != "ranged"
            || (
                !EffectsIncludeWeaponDamage(normalizedEffects)
                && !declaredRangedWeaponDelivery
            )
        )
        {
            return Array.Empty<StringName>();
        }

        ItemDefinition weaponDefinition = _resolveItemDef(weaponProjection.ItemId);
        if (
            weaponDefinition == null
            || !weaponDefinition.IsWeapon()
            || weaponDefinition.GetWeaponRangeType() != "ranged"
        )
        {
            return Array.Empty<StringName>();
        }

        var categories = new List<StringName>();
        var seen = new HashSet<StringName>();
        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(sourceUnit))
        {
            if (activeBinding.Source?.EquipmentDefId != weaponProjection.ItemId)
                continue;
            foreach (
                EquipmentAbilityReactionDefinition reaction in activeBinding.Binding?.Reactions
                    ?? Array.Empty<EquipmentAbilityReactionDefinition>()
            )
            {
                if (
                    reaction == null
                    || reaction.Trigger != EquipmentAbilityTriggerKind.OnHit
                    || reaction.Timing != EquipmentAbilityTimingKind.AfterHit
                )
                {
                    continue;
                }
                foreach (
                    StringName category in reaction.ProjectedEffectCategories
                        ?? Array.Empty<StringName>()
                )
                {
                    StringName normalized = ProgressionDataUtils.to_string_name(category);
                    if (normalized?.IsEmpty == false && seen.Add(normalized))
                        categories.Add(normalized);
                }
            }
        }

        CombatProjectileKind projectileKind =
            skillDefinition?.CombatProfile?.ProjectileKindTyped
            ?? CombatProjectileKind.CurrentWeapon;
        projectileKind = CombatProjectileContentRules.ResolveEffectiveKind(
            projectileKind,
            castVariantDefinition?.ProjectileKindOverrideTyped
                ?? CombatProjectileKind.Inherit
        );
        if (projectileKind == CombatProjectileKind.CurrentWeapon)
        {
            if (seen.Add(CombatEffectCategoryContentRules.Projectile))
                categories.Insert(0, CombatEffectCategoryContentRules.Projectile);
            if (seen.Add(CombatEffectCategoryContentRules.NonmagicalProjectile))
                categories.Add(CombatEffectCategoryContentRules.NonmagicalProjectile);
        }
        return categories.Count == 0 ? Array.Empty<StringName>() : categories;
    }

    private static bool EffectsIncludeWeaponDamage(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        if (effectDefinitions == null)
            return false;
        foreach (CombatEffectDefinition effect in effectDefinitions)
        {
            if (effect != null && (effect.AddWeaponDice || effect.RequiresWeapon))
                return true;
        }
        return false;
    }

    internal IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceOnHit(
        BattleEquipmentAbilityBonusDamageDiceContext context,
        BattleState fallbackBattleState = null
    )
    {
        var result = new List<BattleEquipmentAbilityBonusDamageDiceResult>();
        if (
            context == null
            || context.SourceUnit == null
            || context.TargetUnit == null
            || !context.AttackSucceeded
        )
        {
            return result;
        }

        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(context.SourceUnit, trigger: EquipmentAbilityTriggerKind.OnHit))
        {
            EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
            if (binding?.Reactions == null)
                continue;
            foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
            {
                if (
                    reaction == null
                    || reaction.Trigger != EquipmentAbilityTriggerKind.OnHit
                    || reaction.Timing != EquipmentAbilityTimingKind.AfterHit
                    || !BattleEquipmentDirectEffectActionResolver.HasAddDamageDiceAction(reaction)
                    || !_conditionEvaluator.ConditionGroupPasses(
                        reaction.ConditionGroup,
                        context.SourceUnit,
                        context.TargetUnit,
                        EquipmentAbilityFactContext.FromBonusDamageDice(context),
                        activeBinding,
                        fallbackBattleState
                    )
                )
                {
                    continue;
                }
                if (
                    !_rollGatePasses(
                        reaction.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        "",
                        forcedRollValue: 0,
                        new BattleEquipmentAbilityAfterHitResult()
                    )
                )
                {
                    continue;
                }
                _directEffectActionResolver.CollectBonusDamageDiceActions(activeBinding, reaction, context, result, fallbackBattleState);
            }
        }
        return result;
    }

    // §8.4：每次主直接伤害结算的通用加骰 query。只扫描 on_damage_roll/before_damage
    // reaction 中的 add_damage_dice action；on_hit/after_hit 的旧 weapon-hit query 保持原
    // 语义。origin 防递归：非 main_direct_effect（timeline/terrain/reflection/self/
    // equipment bonus/direct reaction/trigger-skill）fail-closed 返回空；
    // HasAttackCheck && !AttackSucceeded 不触发；无攻击检定的豁免型主直接伤害仍触发。
    // query 纯读取：不消费 once scope、不推进 usage、不保存任何跨段去重状态。
    internal IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> CollectBonusDamageDiceForEffect(
        BattleEquipmentAbilityDirectDamageContext context,
        BattleState fallbackBattleState = null
    )
    {
        var result = new List<BattleEquipmentAbilityBonusDamageDiceResult>();
        if (
            context == null
            || context.SourceUnit == null
            || context.TargetUnit == null
            || (
                context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect
                && context.DamageOriginKind
                    != BattleDamageOriginKind.EquipmentTriggeredSkill
            )
            || (context.HasAttackCheck && !context.AttackSucceeded)
        )
        {
            return result;
        }

        EquipmentAbilityFactContext factContext =
            EquipmentAbilityFactContext.FromDirectDamage(context);
        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(context.SourceUnit, trigger: EquipmentAbilityTriggerKind.OnDamageRoll))
        {
            EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
            if (binding?.Reactions == null)
                continue;
            foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
            {
                if (
                    reaction == null
                    || reaction.Trigger != EquipmentAbilityTriggerKind.OnDamageRoll
                    || reaction.Timing != EquipmentAbilityTimingKind.BeforeDamage
                    || !BattleEquipmentDirectEffectActionResolver.HasAddDamageDiceAction(reaction)
                    || !_conditionEvaluator.ConditionGroupPasses(
                        reaction.ConditionGroup,
                        context.SourceUnit,
                        context.TargetUnit,
                        factContext,
                        activeBinding,
                        fallbackBattleState
                    )
                )
                {
                    continue;
                }
                if (
                    !_rollGatePasses(
                        reaction.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        "",
                        forcedRollValue: 0,
                        result: null
                    )
                )
                {
                    continue;
                }
                _directEffectActionResolver.CollectBonusDamageDiceForEffectActions(
                    activeBinding,
                    reaction,
                    context,
                    factContext,
                    result,
                    fallbackBattleState
                );
            }
        }
        BattleEquipmentAmbushRules.Collect(context, result);
        BattleEquipmentMovementAttackRules.Collect(context, result);
        BattleEquipmentHuntRules.CollectBonusDamage(context, result);
        return result;
    }

    internal StringName ResolveDamageRollModeOverride(
        BattleEquipmentAbilityDamageRollModeContext context,
        BattleState fallbackBattleState = null
    )
    {
        StringName rollMode = ProgressionDataUtils.to_string_name(
            context?.CurrentRollMode ?? EmptyId
        );
        if (context == null || context.SourceUnit == null || context.TargetUnit == null)
            return rollMode;

        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(context.SourceUnit, trigger: EquipmentAbilityTriggerKind.OnDamageRoll))
        {
            EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
            if (binding?.Reactions == null)
                continue;
            foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
            {
                if (
                    reaction == null
                    || reaction.Trigger != EquipmentAbilityTriggerKind.OnDamageRoll
                    || reaction.Timing != EquipmentAbilityTimingKind.BeforeDamage
                    || !_conditionEvaluator.ConditionGroupPasses(
                        reaction.ConditionGroup,
                        context.SourceUnit,
                        context.TargetUnit,
                        EquipmentAbilityFactContext.FromDamageRollMode(context),
                        activeBinding,
                        fallbackBattleState
                    )
                    || !_rollGatePasses(
                        reaction.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        "",
                        forcedRollValue: 0,
                        result: null
                    )
                )
                {
                    continue;
                }

                foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
                {
                    if (
                        action == null
                        || action.Kind != EquipmentAbilityActionKind.DamageRollModeOverride
                        || action.PayloadDefinition is not DamageRollModeOverrideActionPayloadDefinition payload
                        || !DamageRollModePayloadSelectorMatches(payload.TargetSelector)
                        || !_conditionEvaluator.ConditionGroupPasses(
                            action.ConditionGroup,
                            context.SourceUnit,
                            context.TargetUnit,
                            EquipmentAbilityFactContext.FromDamageRollMode(context),
                            activeBinding,
                            fallbackBattleState
                        )
                        || !_rollGatePasses(
                            action.RollGate,
                            binding.BindingId,
                            reaction.ReactionId,
                            action.ActionId,
                            forcedRollValue: 0,
                            result: null
                        )
                    )
                    {
                        continue;
                    }

                    StringName nextMode = ProgressionDataUtils.to_string_name(payload.RollMode);
                    if (nextMode?.IsEmpty == false)
                        rollMode = nextMode;
                }
            }
        }
        return rollMode;
    }

    internal IReadOnlyList<BattleEquipmentAbilityDamageReductionResult> CollectDamageReductions(
        BattleEquipmentAbilityDamageReductionContext context,
        BattleState fallbackBattleState = null
    )
    {
        var result = new List<BattleEquipmentAbilityDamageReductionResult>();
        StringName damageTag = ProgressionDataUtils.to_string_name(context?.DamageTag ?? EmptyId);
        if (context == null || context.SourceUnit == null || context.TargetUnit == null || damageTag?.IsEmpty != false)
            return result;

        EquipmentAbilityFactContext factContext =
            EquipmentAbilityFactContext.FromDamageReduction(context);
        BattleUnitState holder = context.TargetUnit;
        BattleUnitState attacker = context.SourceUnit;
        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(holder, trigger: EquipmentAbilityTriggerKind.OnDamageRoll))
        {
            EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
            if (binding?.Reactions == null)
                continue;
            foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
            {
                if (
                    reaction == null
                    || reaction.Trigger != EquipmentAbilityTriggerKind.OnDamageRoll
                    || reaction.Timing != EquipmentAbilityTimingKind.BeforeDamage
                    || !_conditionEvaluator.ConditionGroupPasses(
                        reaction.ConditionGroup,
                        holder,
                        attacker,
                        factContext,
                        activeBinding,
                        fallbackBattleState
                    )
                    || !IncomingGatePasses(reaction.RollGate, activeBinding, reaction.ReactionId,
                        "", context.IncomingConversionRollSnapshot, context.IsPreview)
                )
                {
                    continue;
                }

                foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
                {
                    if (
                        action == null
                        || action.Kind != EquipmentAbilityActionKind.DamageReduction
                        || action.PayloadDefinition is not DamageReductionActionPayloadDefinition payload
                        || payload.Amount <= 0
                        || !DamageReductionPayloadSelectorMatches(payload.TargetSelector)
                        || !DamageReductionMatchesTag(payload, damageTag)
                        || !_conditionEvaluator.ConditionGroupPasses(
                            action.ConditionGroup,
                            holder,
                            attacker,
                            factContext,
                            activeBinding,
                            fallbackBattleState
                        )
                        || !IncomingGatePasses(action.RollGate, activeBinding, reaction.ReactionId,
                            action.ActionId, context.IncomingConversionRollSnapshot, context.IsPreview)
                    )
                    {
                        continue;
                    }

                    result.Add(
                        new BattleEquipmentAbilityDamageReductionResult
                        {
                            SourceKey = $"{activeBinding.Source.SourceEquipmentInstanceId}::{binding.BindingId}::{reaction.ReactionId}::{action.ActionId}",
                            BindingId = binding.BindingId,
                            ActionId = action.ActionId,
                            Amount = Math.Max(payload.Amount, 0),
                            Label = BattleEquipmentAbilityRuntimeService.ResolveActionLabel(binding, payload.Label),
                        }
                    );
                }
            }
        }
        CollectCheckAuraDamageReductions(context, result);
        return result;
    }

    internal IReadOnlyList<BattleEquipmentAbilityMitigationTierResult> CollectMitigationTiers(
        BattleEquipmentAbilityMitigationTierContext context,
        BattleState fallbackBattleState = null
    )
    {
        var result = new List<BattleEquipmentAbilityMitigationTierResult>();
        StringName damageTag = ProgressionDataUtils.to_string_name(
            context?.DamageTag ?? EmptyId
        );
        if (
            context == null
            || context.SourceUnit == null
            || context.TargetUnit == null
            || context.BattleState == null
            || damageTag?.IsEmpty != false
            || DamageTagContentRules.ToDamageTagKind(damageTag) == DamageTagKind.Unknown
        )
        {
            return result;
        }

        EquipmentAbilityFactContext factContext =
            EquipmentAbilityFactContext.FromMitigationTier(context);
        BattleUnitState holder = context.TargetUnit;
        BattleUnitState attacker = context.SourceUnit;
        foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(holder, trigger: EquipmentAbilityTriggerKind.OnDamageRoll))
        {
            EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
            if (binding?.Reactions == null)
                continue;
            foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
            {
                if (
                    reaction == null
                    || reaction.Trigger != EquipmentAbilityTriggerKind.OnDamageRoll
                    || reaction.Timing != EquipmentAbilityTimingKind.BeforeDamage
                    || !_conditionEvaluator.ConditionGroupPasses(
                        reaction.ConditionGroup,
                        holder,
                        attacker,
                        factContext,
                        activeBinding,
                        fallbackBattleState
                    )
                    || !IncomingGatePasses(reaction.RollGate, activeBinding, reaction.ReactionId,
                        "", context.IncomingConversionRollSnapshot, context.IsPreview)
                )
                {
                    continue;
                }

                foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
                {
                    if (
                        action == null
                        || action.Kind != EquipmentAbilityActionKind.GrantMitigationTier
                        || action.PayloadDefinition is not GrantMitigationTierActionPayloadDefinition payload
                        || !DamageReductionPayloadSelectorMatches(payload.TargetSelector)
                        || !DamageTagListMatches(payload.DamageTags, damageTag)
                        || DamageTagContentRules.ToMitigationTierKind(payload.MitigationTier)
                            is DamageMitigationTierKind.Unknown
                                or DamageMitigationTierKind.Normal
                        || !_conditionEvaluator.ConditionGroupPasses(
                            action.ConditionGroup,
                            holder,
                            attacker,
                            factContext,
                            activeBinding,
                            fallbackBattleState
                        )
                        || !IncomingGatePasses(action.RollGate, activeBinding, reaction.ReactionId,
                            action.ActionId, context.IncomingConversionRollSnapshot, context.IsPreview)
                    )
                    {
                        continue;
                    }

                    result.Add(
                        new BattleEquipmentAbilityMitigationTierResult
                        {
                            BindingId = binding.BindingId,
                            ActionId = action.ActionId,
                            MitigationTier = ProgressionDataUtils.to_string_name(
                                payload.MitigationTier
                            ),
                            Label = payload.Label ?? "",
                        }
                    );
                }
            }
        }
        result.Sort(CompareMitigationTierResults);
        return result;
    }

    private static int CompareMitigationTierResults(
        BattleEquipmentAbilityMitigationTierResult left,
        BattleEquipmentAbilityMitigationTierResult right
    )
    {
        int compare = string.CompareOrdinal(
            left?.BindingId.ToString() ?? "",
            right?.BindingId.ToString() ?? ""
        );
        if (compare != 0)
            return compare;
        return string.CompareOrdinal(
            left?.ActionId.ToString() ?? "",
            right?.ActionId.ToString() ?? ""
        );
    }

    internal IReadOnlyList<BattleEquipmentAbilityMitigationAuraResult> CollectMitigationAuras(
        BattleEquipmentAbilityMitigationAuraContext context
    )
    {
        var result = new List<BattleEquipmentAbilityMitigationAuraResult>();
        BattleState state = context?.BattleState;
        BattleUnitState targetUnit = context?.TargetUnit;
        StringName damageTag = ProgressionDataUtils.to_string_name(
            context?.DamageTag ?? EmptyId
        );
        if (
            _collectActiveBindings == null
            || state == null
            || targetUnit == null
            || !targetUnit.IsAlive()
            || DamageTagContentRules.ToDamageTagKind(damageTag) == DamageTagKind.Unknown
        )
        {
            return result;
        }

        var seen = new HashSet<(StringName SourceUnitId, StringName BindingId, StringName AuraId)>();
        var bindingBuffer = new List<ActiveEquipmentAbilityBinding>();
        foreach (BattleUnitState sourceUnit in state.EnumerateUnitsReadOnly(snapshotMembership: false))
        {
            if (sourceUnit?.IsAlive() != true)
                continue;
            IReadOnlyList<ActiveEquipmentAbilityBinding> activeBindings =
                _collectActiveBindings(
                    sourceUnit,
                    BindingCapability.MitigationAura,
                    trigger: null,
                    destination: bindingBuffer
                );
            foreach (ActiveEquipmentAbilityBinding activeBinding in activeBindings)
            {
                EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
                foreach (
                    EquipmentMitigationAuraDefinition aura
                        in binding?.GetProfiles<EquipmentMitigationAuraDefinition>()
                            ?? Array.Empty<EquipmentMitigationAuraDefinition>()
                )
                {
                    StringName auraDamageTag = ProgressionDataUtils.to_string_name(
                        aura?.DamageTag ?? EmptyId
                    );
                    StringName mitigationTier = ProgressionDataUtils.to_string_name(
                        aura?.MitigationTier ?? EmptyId
                    );
                    DamageMitigationTierKind mitigationTierKind =
                        DamageTagContentRules.ToMitigationTierKind(mitigationTier);
                    if (
                        aura == null
                        || aura.AuraId?.IsEmpty != false
                        || aura.Radius < 0
                        || auraDamageTag != damageTag
                        || mitigationTierKind
                            is DamageMitigationTierKind.Unknown
                                or DamageMitigationTierKind.Normal
                        || !BattleTargetTeamRules.IsUnitValidForFilter(
                            sourceUnit,
                            targetUnit,
                            aura.TargetTeamFilter
                        )
                        || BattleGridDistanceService.GetDistanceBetweenUnits(
                            sourceUnit,
                            targetUnit
                        ) > aura.Radius
                        || (aura.RequireLineOfSight
                            && sourceUnit.unit_id != targetUnit.unit_id
                            && !BattleEquipmentDefenseRules.InReach(
                                state,
                                _gridService,
                                sourceUnit,
                                targetUnit,
                                aura.Radius
                            ))
                        || !seen.Add((sourceUnit.unit_id, binding.BindingId, aura.AuraId))
                    )
                    {
                        continue;
                    }

                    result.Add(
                        new BattleEquipmentAbilityMitigationAuraResult
                        {
                            BindingId = binding.BindingId,
                            AuraId = aura.AuraId,
                            SourceUnitId = sourceUnit.unit_id,
                            MitigationTier = mitigationTier,
                            Label = string.IsNullOrWhiteSpace(aura.Label)
                                ? aura.AuraId.ToString()
                                : aura.Label,
                        }
                    );
                }
            }
        }

        result.Sort(CompareMitigationAuraResults);
        return result;
    }

    private static int CompareMitigationAuraResults(
        BattleEquipmentAbilityMitigationAuraResult left,
        BattleEquipmentAbilityMitigationAuraResult right
    )
    {
        int compare = string.CompareOrdinal(
            left?.SourceUnitId.ToString() ?? "",
            right?.SourceUnitId.ToString() ?? ""
        );
        if (compare != 0)
            return compare;
        compare = string.CompareOrdinal(
            left?.BindingId.ToString() ?? "",
            right?.BindingId.ToString() ?? ""
        );
        if (compare != 0)
            return compare;
        return string.CompareOrdinal(
            left?.AuraId.ToString() ?? "",
            right?.AuraId.ToString() ?? ""
        );
    }

    private static bool DamageReductionPayloadSelectorMatches(StringName targetSelector)
    {
        StringName selector = ProgressionDataUtils.to_string_name(targetSelector);
        return selector?.IsEmpty != false
            || selector == "self"
            || selector == "holder"
            || selector == "defender"
            || selector == "damage_target";
    }

    private static bool DamageReductionMatchesTag(
        DamageReductionActionPayloadDefinition payload,
        StringName damageTag
    ) => DamageTagListMatches(payload?.DamageTags, damageTag);

    private static bool DamageTagListMatches(
        IReadOnlyList<StringName> damageTags,
        StringName damageTag
    )
    {
        if (damageTags == null || damageTags.Count == 0 || damageTag?.IsEmpty != false)
            return false;
        foreach (StringName value in damageTags)
        {
            if (ProgressionDataUtils.to_string_name(value) == damageTag)
                return true;
        }
        return false;
    }

    private static bool DamageRollModePayloadSelectorMatches(StringName targetSelector)
    {
        StringName selector = ProgressionDataUtils.to_string_name(targetSelector);
        return selector?.IsEmpty != false || selector == "source" || selector == "attacker" || selector == "owner";
    }

    internal List<BattleLootEntry> ApplyLootQuantityMultipliers(
        IEnumerable<BattleLootEntry> lootEntries,
        BattleEquipmentAbilityOnKillResult onKillResult
    )
    {
        var result = new List<BattleLootEntry>();
        foreach (BattleLootEntry entry in lootEntries ?? Array.Empty<BattleLootEntry>())
        {
            BattleLootEntry resolvedEntry = ApplyLootQuantityMultipliers(entry, onKillResult);
            if (resolvedEntry != null)
                result.Add(resolvedEntry);
        }
        return result;
    }

    private BattleLootEntry ApplyLootQuantityMultipliers(
        BattleLootEntry entry,
        BattleEquipmentAbilityOnKillResult onKillResult
    )
    {
        if (entry == null || onKillResult == null || onKillResult.LootMultipliers.Count == 0)
            return entry?.Duplicate();
        int multiplierPercent = 100;
        foreach (BattleEquipmentAbilityLootQuantityMultiplierResult multiplier in onKillResult.LootMultipliers)
        {
            if (LootMultiplierApplies(entry, multiplier?.Payload))
                multiplierPercent = Math.Max(multiplierPercent * multiplier.Payload.MultiplierPercent / 100, 0);
        }
        if (multiplierPercent == 100)
            return entry.Duplicate();
        return entry.WithQuantity(Math.Max(entry.Quantity * multiplierPercent / 100, 1));
    }

    private bool LootMultiplierApplies(
        BattleLootEntry entry,
        LootQuantityMultiplierActionPayloadDefinition payload
    )
    {
        if (entry == null || payload == null || payload.MultiplierPercent <= 0)
            return false;
        if (payload.AffectedDropKinds != null && payload.AffectedDropKinds.Count > 0)
        {
            StringName entryDropKind = BattleLootIds.ToStringName(entry.DropKind);
            bool matchedDropKind = false;
            foreach (StringName affectedDropKind in payload.AffectedDropKinds)
            {
                if (entryDropKind == affectedDropKind)
                {
                    matchedDropKind = true;
                    break;
                }
            }
            if (!matchedDropKind)
                return false;
        }
        if (payload.AnyItemTags == null || payload.AnyItemTags.Count == 0)
            return true;
        ItemDefinition itemDef = _resolveItemDef(entry.ItemId);
        return BattleEquipmentAbilityRuntimeService.AnyTagPresent(itemDef, payload.AnyItemTags);
    }

    private static BattleUnitState ResolveContextAttacker(BattleAttackCheckPolicyContext context)
    {
        if (context == null)
            return null;
        if (context.attacker == null) context.attacker = context.attacker_view.DuplicateForPreview();
        return context.attacker;
    }

    private static BattleUnitState ResolveContextTarget(BattleAttackCheckPolicyContext context)
    {
        if (context == null)
            return null;
        if (context.target == null)
            context.target = context.target_view.UnitId == context.attacker_view.UnitId
                ? ResolveContextAttacker(context) : context.target_view.DuplicateForPreview();
        return context.target;
    }
}
