using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentDirectEffectActionResolver
{
    private BattleDamageResolver _damageResolver;
    private BattleGridService _gridService;
    private BattleEquipmentTargetMarkResolver _targetMarkResolver;
    private BattleEquipmentAbilityConditionEvaluator _conditionEvaluator;
    private BattleEquipmentAbilityStateResolver _abilityStateResolver;
    private BattleEquipmentTargetMarkResolver.RollGatePasses _rollGatePasses;
    private BattleEquipmentTargetMarkResolver.CooldownPasses _cooldownPasses;
    private BattleEquipmentTargetMarkResolver.CommitCooldown _commitCooldown;
    private Action<BattleUnitState, IReadOnlyList<StringName>> _markAppliedStatusesForTurnTiming;
    private Func<EquipmentAbilityEquipmentTargetRef, EquipmentDurabilityDamageActionPayloadDefinition, bool>
        _equipmentTargetMatchesRequirements;
    private Func<BattleUnitState, BattleEventBatch, IReadOnlyList<StringName>>
        _refreshEquipmentProjectionAfterDurabilityDestruction;

    internal void Setup(
        BattleDamageResolver damageResolver,
        BattleGridService gridService,
        BattleEquipmentTargetMarkResolver targetMarkResolver,
        BattleEquipmentAbilityConditionEvaluator conditionEvaluator,
        BattleEquipmentAbilityStateResolver abilityStateResolver,
        BattleEquipmentTargetMarkResolver.RollGatePasses rollGatePasses,
        BattleEquipmentTargetMarkResolver.CooldownPasses cooldownPasses,
        BattleEquipmentTargetMarkResolver.CommitCooldown commitCooldown,
        Action<BattleUnitState, IReadOnlyList<StringName>> markAppliedStatusesForTurnTiming,
        Func<EquipmentAbilityEquipmentTargetRef, EquipmentDurabilityDamageActionPayloadDefinition, bool>
            equipmentTargetMatchesRequirements,
        Func<BattleUnitState, BattleEventBatch, IReadOnlyList<StringName>>
            refreshEquipmentProjectionAfterDurabilityDestruction
    )
    {
        _damageResolver = damageResolver;
        _gridService = gridService;
        _targetMarkResolver = targetMarkResolver;
        _conditionEvaluator = conditionEvaluator;
        _abilityStateResolver = abilityStateResolver;
        _rollGatePasses = rollGatePasses;
        _cooldownPasses = cooldownPasses;
        _commitCooldown = commitCooldown;
        _markAppliedStatusesForTurnTiming = markAppliedStatusesForTurnTiming;
        _equipmentTargetMatchesRequirements = equipmentTargetMatchesRequirements;
        _refreshEquipmentProjectionAfterDurabilityDestruction = refreshEquipmentProjectionAfterDurabilityDestruction;
    }

    internal void DisposeRuntime()
    {
        _damageResolver = null;
        _gridService = null;
        _targetMarkResolver = null;
        _conditionEvaluator = null;
        _abilityStateResolver = null;
        _rollGatePasses = null;
        _cooldownPasses = null;
        _commitCooldown = null;
        _markAppliedStatusesForTurnTiming = null;
        _equipmentTargetMatchesRequirements = null;
        _refreshEquipmentProjectionAfterDurabilityDestruction = null;
    }

    // The caller resolves the target lookup state separately: legacy null action state
    // may look up marks in the live battle while damage still receives the original null.
    internal void ResolveDealDamageAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        DealDamageActionPayloadDefinition payload,
        BattleEquipmentAbilityAfterHitContext context,
        BattleState actionTargetState
    )
    {
        ResolveDealDamageAction(
            activeBinding,
            binding,
            payload,
            context?.SourceUnit,
            context?.TargetUnit,
            context?.BattleState,
            actionTargetState,
            context?.Batch
        );
    }

    internal BattleUnitState ResolveDealDamageAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        DealDamageActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleState battleState,
        BattleState actionTargetState,
        BattleEventBatch batch = null
    )
    {
        if (_damageResolver == null || payload?.Dice == null || sourceUnit == null)
            return null;
        BattleUnitState resolvedTarget = _targetMarkResolver.ResolveActionTarget(
            payload.TargetSelector,
            sourceUnit,
            targetUnit,
            activeBinding,
            binding,
            "",
            "",
            actionTargetState
        );
        if (resolvedTarget?.IsAlive() != true)
            return null;
        IReadOnlyList<CombatEffectDefinition> effects = BuildDamageEffects(payload);
        if (effects.Count == 0)
            return null;
        _damageResolver.ResolveEffects(
            sourceUnit,
            resolvedTarget,
            effects,
            DamageResolutionContext
                .Empty()
                .WithBattleState(battleState)
                .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
                .WithDamageApplicationHookContext(
                    batch,
                    BattleEffectOrigin.EquipmentDirectReaction()
                )
        );
        return resolvedTarget;
    }

    internal BattleUnitState ResolveHealAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        HealActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleState battleState,
        BattleState actionTargetState
    )
    {
        if (_damageResolver == null || payload == null || sourceUnit == null)
            return null;
        if (
            payload.Dice == null
            && ProgressionDataUtils.to_string_name(payload.AttributeModifierId) == ""
        )
        {
            return null;
        }
        BattleUnitState resolvedTarget = _targetMarkResolver.ResolveActionTarget(
            payload.TargetSelector,
            sourceUnit,
            targetUnit,
            activeBinding,
            binding,
            "",
            "",
            actionTargetState
        );
        if (resolvedTarget == null)
            return null;
        IReadOnlyList<CombatEffectDefinition> effects = BuildHealEffects(
            payload,
            ResolveHealAttributeBonus(payload, sourceUnit)
        );
        if (effects.Count == 0)
            return null;
        int previousHp = resolvedTarget.GetCurrentHp();
        bool previousAlive = resolvedTarget.IsAlive();
        _damageResolver.ResolveEffects(
            sourceUnit,
            resolvedTarget,
            effects,
            DamageResolutionContext
                .Empty()
                .WithBattleState(battleState)
                .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
        );
        if (resolvedTarget.GetCurrentHp() == previousHp && resolvedTarget.IsAlive() == previousAlive)
            return null;
        return resolvedTarget;
    }

    internal BattleUnitState ResolveExpectedHealAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        HealActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleState battleState,
        BattleState actionTargetState
    )
    {
        if (payload == null || sourceUnit == null)
            return null;
        if (
            payload.Dice == null
            && ProgressionDataUtils.to_string_name(payload.AttributeModifierId) == ""
        )
        {
            return null;
        }
        BattleUnitState resolvedTarget = _targetMarkResolver.ResolveActionTarget(
            payload.TargetSelector,
            sourceUnit,
            targetUnit,
            activeBinding,
            binding,
            "",
            "",
            actionTargetState
        );
        if (resolvedTarget?.IsAlive() != true)
            return null;

        int expectedHeal = ExpectedDiceValue(payload.Dice);
        expectedHeal += ResolveHealAttributeBonus(payload, sourceUnit);
        expectedHeal = BattleStatusModifierRules.ApplyHealMultiplier(
            resolvedTarget,
            expectedHeal,
            BattleHealingOriginKind.EquipmentReaction
        );
        int maxHp = Math.Max(
            resolvedTarget.attribute_snapshot?.GetValue(AttributeService.HP_MAX) ?? 1,
            1
        );
        int previousHp = resolvedTarget.GetCurrentHp();
        int nextHp = Math.Min(previousHp + expectedHeal, maxHp);
        if (expectedHeal <= 0 || nextHp <= previousHp)
            return null;
        resolvedTarget.SetCurrentHp(nextHp);
        return resolvedTarget;
    }

    private static int ExpectedDiceValue(DiceExpressionDefinition dice)
    {
        if (dice == null)
            return 0;
        long doubledTotal = Math.Max(dice.FlatBonus, 0) * 2L;
        foreach (
            DiceExpressionTermDefinition term
            in dice.Terms ?? Array.Empty<DiceExpressionTermDefinition>()
        )
        {
            if (term == null || term.DiceCount <= 0 || term.DiceSides <= 0)
                continue;
            doubledTotal += (long)term.DiceCount * (term.DiceSides + 1L);
        }
        return (int)Math.Min((doubledTotal + 1L) / 2L, int.MaxValue);
    }

    internal BattleUnitState ResolveHealFromFactAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        HealFromFactActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleState battleState,
        EquipmentAbilityFactContext factContext,
        BattleState actionTargetState
    )
    {
        if (payload == null || sourceUnit == null)
            return null;
        if (
            !_conditionEvaluator.TryResolveFactInt(
                payload.AmountFact,
                sourceUnit,
                targetUnit,
                factContext,
                activeBinding,
                out int factAmount,
                fallbackBattleState: actionTargetState
            )
        )
        {
            return null;
        }

        int multiplier = Math.Max(payload.MultiplierPercent, 0);
        int healAmount = (int)Math.Max((long)Math.Max(factAmount, 0) * multiplier / 100L, 0L);
        if (payload.MaxAmount > 0)
            healAmount = Math.Min(healAmount, payload.MaxAmount);
        if (healAmount <= 0)
            return null;

        BattleUnitState resolvedTarget = _targetMarkResolver.ResolveActionTarget(
            payload.TargetSelector,
            sourceUnit,
            targetUnit,
            activeBinding,
            binding,
            "",
            "",
            actionTargetState
        );
        if (resolvedTarget?.IsAlive() != true)
            return null;
        healAmount = Math.Min(healAmount, EquipmentHealingCapRules.ResolveCap(
            payload.CapKind, payload.MaxAmount, payload.MaxHpPercentBasisPoints,
            payload.MinimumCap, resolvedTarget.attribute_snapshot?.GetValue(AttributeService.HP_MAX) ?? 0));
        healAmount = BattleStatusModifierRules.ApplyHealMultiplier(resolvedTarget, healAmount, BattleHealingOriginKind.EquipmentReaction);
        if (healAmount <= 0)
            return null;

        int maxHp = Math.Max(
            resolvedTarget.attribute_snapshot?.GetValue(AttributeService.HP_MAX) ?? 0,
            1
        );
        int healed = resolvedTarget.ApplyHealing(healAmount, maxHp);
        return healed > 0 ? resolvedTarget : null;
    }

    private static IReadOnlyList<CombatEffectDefinition> BuildDamageEffects(
        DealDamageActionPayloadDefinition payload
    )
    {
        if (payload?.Dice == null || payload.DamageType == "")
            return Array.Empty<CombatEffectDefinition>();

        var result = new List<CombatEffectDefinition>();
        bool usedFlatBonus = false;
        int flatBonus = Math.Max(payload.Dice.FlatBonus, 0);
        foreach (DiceExpressionTermDefinition term in payload.Dice.Terms ?? Array.Empty<DiceExpressionTermDefinition>())
        {
            if (term == null || term.DiceCount <= 0 || term.DiceSides <= 0)
                continue;
            result.Add(
                BattleRuntimeEffectDefinitions.Damage(
                    payload.DamageType,
                    term.DiceCount,
                    term.DiceSides,
                    usedFlatBonus ? 0 : flatBonus,
                    payload.DamageTags,
                    payload.MitigationBypassDamageTags,
                    payload.MitigationBypassTiers
                )
            );
            usedFlatBonus = true;
        }
        if (result.Count == 0 && flatBonus > 0)
        {
            result.Add(
                BattleRuntimeEffectDefinitions.Damage(
                    payload.DamageType,
                    0,
                    0,
                    0,
                    payload.DamageTags,
                    payload.MitigationBypassDamageTags,
                    payload.MitigationBypassTiers,
                    power: flatBonus
                )
            );
        }
        return result;
    }

    // §6.3 heal 属性修正值：源单位的 attribute_modifier_id 修正值加入治疗量；
    // clamp_attribute_bonus_at_zero 为 true 时负修正按 0 计。
    private static int ResolveHealAttributeBonus(
        HealActionPayloadDefinition payload,
        BattleUnitState sourceUnit
    )
    {
        StringName attributeModifierId = ProgressionDataUtils.to_string_name(
            payload?.AttributeModifierId ?? new StringName("")
        );
        if (attributeModifierId == "" || sourceUnit?.attribute_snapshot == null)
        {
            return 0;
        }
        int bonus = sourceUnit.attribute_snapshot.GetValue(attributeModifierId);
        return payload.ClampAttributeBonusAtZero ? Math.Max(bonus, 0) : bonus;
    }

    private static IReadOnlyList<CombatEffectDefinition> BuildHealEffects(
        HealActionPayloadDefinition payload,
        int attributeBonus
    )
    {
        if (payload == null)
            return Array.Empty<CombatEffectDefinition>();

        var result = new List<CombatEffectDefinition>();
        bool usedFlatBonus = false;
        int flatBonus = Math.Max(payload.Dice?.FlatBonus ?? 0, 0) + attributeBonus;
        foreach (DiceExpressionTermDefinition term in payload.Dice?.Terms ?? Array.Empty<DiceExpressionTermDefinition>())
        {
            if (term == null || term.DiceCount <= 0 || term.DiceSides <= 0)
                continue;
            result.Add(
                BattleRuntimeEffectDefinitions.Heal(
                    term.DiceCount,
                    term.DiceSides,
                    usedFlatBonus ? 0 : flatBonus
                )
            );
            usedFlatBonus = true;
        }
        if (result.Count == 0 && flatBonus > 0)
        {
            result.Add(BattleRuntimeEffectDefinitions.Heal(0, 0, 0, flatBonus));
        }
        return result;
    }

    internal BattleUnitState ResolveModifyActionPointsAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        ModifyActionPointsActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    )
    {
        BattleUnitState target = BattleEquipmentAbilityRuntimeService.ResolveSubject(
            payload?.TargetSelector ?? "",
            sourceUnit,
            targetUnit
        );
        if (payload == null || sourceUnit == null || target == null)
            return null;

        StringName mode = ProgressionDataUtils.to_string_name(payload.Mode);
        if (mode == "add_base_action_points")
        {
            int amount = payload.Amount > 0
                ? payload.Amount
                : Math.Max(target.attribute_snapshot?.GetValue(AttributeService.ACTION_POINTS) ?? 1, 1);
            target.SetCurrentAp(target.GetCurrentAp() + amount);
            return target;
        }
        if (mode == "subtract_current_action_points")
        {
            int amount = payload.Amount > 0 ? payload.Amount : 1;
            target.SetCurrentAp(Math.Max(target.GetCurrentAp() - amount, 0));
            return target;
        }
        if (mode == "restore_current_action_points_capped")
        {
            int amount = Math.Max(payload.Amount, 0);
            int actionPointCap = Math.Max(
                target.attribute_snapshot?.GetValue(AttributeService.ACTION_POINTS) ?? 0,
                0
            );
            int nextActionPoints = Math.Min(
                target.GetCurrentAp() + amount,
                Math.Max(actionPointCap, target.GetCurrentAp())
            );
            if (nextActionPoints <= target.GetCurrentAp())
                return null;
            target.SetCurrentAp(nextActionPoints);
            return target;
        }
        if (mode == "set_next_turn_ap_to_zero")
        {
            StringName statusId = ProgressionDataUtils.to_string_name(payload.StatusId);
            if (statusId == "")
                statusId = BattleStatusSemanticTable.STATUS_TEMPORAL_AP_STOLEN;
            CombatEffectDefinition statusEffect = BattleRuntimeEffectDefinitions.Status(
                statusId,
                1,
                -1,
                stackBehavior: "refresh",
                stackLimit: 1,
                displayName: payload.DisplayLabel
            );
            BattleStatusEffectState statusEntry = BattleStatusSemanticTable.MergeStatus(
                statusEffect,
                sourceUnit.unit_id,
                target.GetStatusEffect(statusId),
                statusId,
                progressionEligibility: SkillProgressionEligibility.Ineligible
            );
            if (statusEntry == null)
                return null;
            target.SetStatusEffect(statusEntry);
            _markAppliedStatusesForTurnTiming?.Invoke(
                target,
                new[] { statusId }
            );
            return target;
        }
        return null;
    }

    internal void CollectBonusDamageDiceActions(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityReactionDefinition reaction,
        BattleEquipmentAbilityBonusDamageDiceContext context,
        List<BattleEquipmentAbilityBonusDamageDiceResult> result,
        BattleState fallbackBattleState = null
    )
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        bool resolvedLinkedStateActions = false;
        foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
        {
            if (
                action == null
                || action.Kind != EquipmentAbilityActionKind.AddDamageDice
                || action.PayloadDefinition is not AddDamageDiceActionPayloadDefinition dicePayload
                || dicePayload.Ambush != null
                || (dicePayload.RequirePrimaryAttackSegment && context.AttackAction?.SegmentRole != BattleAttackSegmentRole.Primary)
                || (dicePayload.RequireWeaponDamage && !context.IncludesWeaponDamage)
                || dicePayload.RequireActiveCommand
                || !BonusDamageTargetInReach(dicePayload, context.BattleState, context.SourceUnit, context.TargetUnit)
                || dicePayload.RequiredTargetStatusAtCommandStart != ""
                || (dicePayload.OncePerCommandTarget
                    && (context.SourceUnit == context.TargetUnit
                        || context.SourceUnit.faction_id == ""
                        || context.TargetUnit.faction_id == ""
                        || context.SourceUnit.faction_id == context.TargetUnit.faction_id))
                || !_conditionEvaluator.ConditionGroupPasses(
                    action.ConditionGroup,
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
                    action.RollGate,
                    binding.BindingId,
                    reaction.ReactionId,
                    action.ActionId,
                    forcedRollValue: 0,
                    new BattleEquipmentAbilityAfterHitResult()
                )
            )
            {
                continue;
            }
            if (
                !BattleEquipmentAbilityStateResolver.TryConsumeOnceScope(
                    activeBinding.Source,
                    binding,
                    reaction,
                    action,
                    context.SourceUnit
                )
            )
            {
                continue;
            }
            int cooldownCurrentTu = Math.Max(
                EquipmentAbilityFactContext.FromBonusDamageDice(context).CurrentTu,
                0
            );
            if (
                !_cooldownPasses(
                    activeBinding,
                    binding,
                    reaction,
                    action,
                    context.SourceUnit,
                    cooldownCurrentTu
                )
            )
            {
                continue;
            }
            AppendBonusDamageDiceResult(
                activeBinding,
                binding,
                action,
                dicePayload,
                context.SourceUnit,
                context.TargetUnit,
                EquipmentAbilityFactContext.FromBonusDamageDice(context),
                result,
                fallbackBattleState
            );
            _commitCooldown(
                activeBinding,
                binding,
                reaction,
                action,
                context.SourceUnit,
                cooldownCurrentTu
            );
            if (!resolvedLinkedStateActions)
            {
                ResolveBonusDamageLinkedSetStateActions(activeBinding, reaction, context, fallbackBattleState);
                resolvedLinkedStateActions = true;
            }
        }
    }

    // §8.4 per-main-direct-effect 收集：与 on_hit 旧路径的关键区别是不消费 once scope、
    // 不写 linked set state（query 纯读取），跨段重复进入时自然重复产出。
    // require_weapon_damage 沿用同一 payload 字段语义：为 true 且本段不含武器伤害时跳过。
    internal void CollectBonusDamageDiceForEffectActions(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityReactionDefinition reaction,
        BattleEquipmentAbilityDirectDamageContext context,
        EquipmentAbilityFactContext factContext,
        List<BattleEquipmentAbilityBonusDamageDiceResult> result,
        BattleState fallbackBattleState = null
    )
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
        {
            if (
                action == null
                || action.Kind != EquipmentAbilityActionKind.AddDamageDice
                || action.PayloadDefinition is not AddDamageDiceActionPayloadDefinition dicePayload
                || dicePayload.Ambush != null
                || (dicePayload.RequirePrimaryAttackSegment && context.AttackAction?.SegmentRole != BattleAttackSegmentRole.Primary)
                || (dicePayload.RequireWeaponDamage && !context.IncludesWeaponDamage)
                || (dicePayload.MeleeOnly
                    && context.DeliveryKind != BattleAttackDeliveryKind.MeleeWeapon)
                || !BonusDamageTargetInReach(dicePayload, context.BattleState, context.SourceUnit, context.TargetUnit)
                || (dicePayload.RequireActiveCommand
                    && (((context.AttackAction != null || !context.IsPreview)
                            && context.AttackAction?.Origin?.OriginKind != "player_command")
                        || context.SourceUnit.EquipmentSpellCast?.IsEquipmentTriggered == true
                        || context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect))
                || (dicePayload.RequiredTargetStatusAtCommandStart != ""
                    && context.DamageCommandState?.TargetHadStatus(
                        context.TargetUnit.unit_id, dicePayload.RequiredTargetStatusAtCommandStart) != true)
                || (dicePayload.OncePerCommandTarget
                    && (context.SourceUnit == context.TargetUnit
                        || context.SourceUnit.faction_id == ""
                        || context.TargetUnit.faction_id == ""
                        || context.SourceUnit.faction_id == context.TargetUnit.faction_id))
                || (dicePayload.RequireChargeOpportunity
                    && !string.Equals(
                        context.ChargeOpportunitySourceKey,
                        BattleEquipmentAbilityRuntimeService.ChargeSourceKey(activeBinding),
                        StringComparison.Ordinal
                    ))
                || !_conditionEvaluator.ConditionGroupPasses(
                    action.ConditionGroup,
                    context.SourceUnit,
                    context.TargetUnit,
                    factContext,
                    activeBinding,
                    fallbackBattleState
                )
                || (context.DamageOriginKind == BattleDamageOriginKind.EquipmentTriggeredSkill
                    && !dicePayload.AllowEquipmentTriggeredSkill)
            )
            {
                continue;
            }
            if (
                !_rollGatePasses(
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
            AppendBonusDamageDiceResult(
                activeBinding,
                binding,
                action,
                dicePayload,
                context.SourceUnit,
                context.TargetUnit,
                factContext,
                result,
                fallbackBattleState
            );
        }
    }

    private bool BonusDamageTargetInReach(AddDamageDiceActionPayloadDefinition payload,
        BattleState state, BattleUnitState source, BattleUnitState target)
    {
        if (payload.TargetRadius <= 0) return true;
        if (source == null || target == null
            || BattleGridDistanceService.GetDistanceBetweenUnits(source, target) > payload.TargetRadius)
            return false;
        return !payload.RequireTargetLineOfSight
            || BattleEquipmentDefenseRules.InReach(state, _gridService, source, target, payload.TargetRadius);
    }

    private void ResolveBonusDamageLinkedSetStateActions(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityReactionDefinition reaction,
        BattleEquipmentAbilityBonusDamageDiceContext context,
        BattleState fallbackBattleState
    )
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        foreach (EquipmentAbilityActionDefinition action in reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
        {
            if (
                action == null
                || action.Kind != EquipmentAbilityActionKind.ModifyAbilityState
                || action.PayloadDefinition is not ModifyAbilityStateActionPayloadDefinition statePayload
                || ProgressionDataUtils.to_string_name(statePayload.Operation) != "set"
                || !_conditionEvaluator.ConditionGroupPasses(
                    action.ConditionGroup,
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
                    action.RollGate,
                    binding.BindingId,
                    reaction.ReactionId,
                    action.ActionId,
                    forcedRollValue: 0,
                    new BattleEquipmentAbilityAfterHitResult()
                )
            )
            {
                continue;
            }
            _abilityStateResolver.ResolveModifyAbilityStateAction(
                activeBinding,
                binding,
                statePayload,
                context.SourceUnit,
                context.TargetUnit
            );
        }
    }

    internal void ResolveEquipmentDurabilityAction(
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        EquipmentDurabilityDamageActionPayloadDefinition payload,
        BattleEquipmentAbilityAfterHitContext context,
        BattleEquipmentAbilityAfterHitResult result
    )
    {
        if (_damageResolver == null || payload == null)
            return;
        BattleDamageResolver.EquipmentDurabilitySelectionResult selectionResult =
            _damageResolver.SelectEquipmentForDurabilityDamage(
                new BattleDamageResolver.EquipmentDurabilitySelectionQuery
                {
                    TargetUnit = context.TargetUnit,
                    TargetSlots = payload.TargetSlots,
                    SlotWeights = payload.SlotWeights,
                    ConsumeRandom = true,
                }
            );
        if (!selectionResult.HasSelection)
            return;
        EquipmentAbilityEquipmentTargetRef target = selectionResult.SelectedTarget;
        if (!_equipmentTargetMatchesRequirements(target, payload))
            return;

        EquipmentDurabilityCommitResult commit =
            _damageResolver.ApplyEquipmentDurabilityDamageToSelection(
                new EquipmentDurabilityDirectCommitRequest
                {
                    SourceUnit = context.SourceUnit,
                    TargetUnit = context.TargetUnit,
                    TargetEquipment = target,
                    DurabilityLoss = payload.DurabilityLoss,
                    SourceKey = binding.BindingId,
                    ActionId = action.ActionId,
                }
            );
        if (commit.Destroyed)
        {
            _refreshEquipmentProjectionAfterDurabilityDestruction(
                context.TargetUnit,
                context.Batch
            );
        }
        if (commit.Resolved)
        {
            result.AddDurabilityResult(
                new BattleEquipmentAbilityDurabilityResult
                {
                    BindingId = binding.BindingId,
                    ActionId = action.ActionId,
                    CommitResult = commit,
                }
            );
        }
    }

    internal void ResolveAddDamageDiceAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action,
        AddDamageDiceActionPayloadDefinition payload,
        BattleEquipmentAbilityAfterHitContext context,
        BattleEquipmentAbilityAfterHitResult result,
        BattleState fallbackBattleState = null
    )
    {
        if (payload?.Dice == null)
            return;
        // Commit lane: the hit chain leaves once_scope to this executor, which consumes it
        // after the chain's condition and gate, as the damage query lane does.
        if (
            !BattleEquipmentAbilityStateResolver.TryConsumeOnceScope(
                activeBinding.Source,
                binding,
                reaction,
                action,
                context?.SourceUnit
            )
        )
        {
            return;
        }
        AppendBonusDamageDiceResult(
            activeBinding,
            binding,
            action,
            payload,
            context?.SourceUnit,
            context?.TargetUnit,
            EquipmentAbilityFactContext.FromAfterHit(context),
            result,
            fallbackBattleState
        );
    }

    private void AppendBonusDamageDiceResult(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        AddDamageDiceActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext,
        BattleEquipmentAbilityAfterHitResult result,
        BattleState fallbackBattleState
    )
    {
        if (result == null)
            return;
        var candidateBundle = new List<BattleEquipmentAbilityBonusDamageDiceResult>(
            BuildBonusDamageDiceResults(
                activeBinding,
                binding,
                action,
                payload,
                sourceUnit,
                targetUnit,
                factContext,
                fallbackBattleState
            )
        );
        result.AddBonusDamageDiceBundle(candidateBundle);
    }

    private void AppendBonusDamageDiceResult(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        AddDamageDiceActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext,
        List<BattleEquipmentAbilityBonusDamageDiceResult> result,
        BattleState fallbackBattleState
    )
    {
        if (result == null)
            return;
        BattleEquipmentAbilityBonusDamageReplacementRules.AddCandidateBundle(
            result,
            new List<BattleEquipmentAbilityBonusDamageDiceResult>(
                BuildBonusDamageDiceResults(
                    activeBinding,
                    binding,
                    action,
                    payload,
                    sourceUnit,
                    targetUnit,
                    factContext,
                    fallbackBattleState
                )
            )
        );
    }

    private IEnumerable<BattleEquipmentAbilityBonusDamageDiceResult> BuildBonusDamageDiceResults(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        AddDamageDiceActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        EquipmentAbilityFactContext factContext,
        BattleState fallbackBattleState
    )
    {
        if (payload?.Dice == null)
            yield break;
        bool emittedTerm = false;
        foreach (DiceExpressionTermDefinition term in payload.Dice.Terms ?? Array.Empty<DiceExpressionTermDefinition>())
        {
            if (term == null || term.DiceSides <= 0)
                continue;
            int diceCount = Math.Max(term.DiceCount, 0);
            if (
                term.CountBonusFact != null
                && _conditionEvaluator.TryResolveFactInt(
                    term.CountBonusFact,
                    sourceUnit,
                    targetUnit,
                    factContext,
                    activeBinding,
                    out int factBonus,
                    fallbackBattleState
                )
            )
            {
                diceCount += Mathf.FloorToInt(
                    Math.Max(factBonus, 0) * Math.Max(term.CountBonusMultiplier, 0f)
                );
            }
            if (term.MaxDiceCount > 0)
                diceCount = Math.Min(diceCount, term.MaxDiceCount);
            if (diceCount <= 0)
                continue;
            emittedTerm = true;
            yield return new BattleEquipmentAbilityBonusDamageDiceResult
            {
                SourceKey = BattleEquipmentAbilityRuntimeService.ChargeSourceKey(activeBinding),
                DamageSourceGroup = payload.DamageSourceGroup,
                BindingId = binding.BindingId,
                ActionId = action.ActionId,
                ReplacementGroupId = payload.ReplacementGroupId,
                ReplacementPriority = payload.ReplacementPriority,
                OncePerCommandTarget = payload.OncePerCommandTarget,
                RequiresChargeOpportunity = payload.RequireChargeOpportunity,
                DiceCount = diceCount,
                DiceSides = term.DiceSides,
                FlatBonus = Math.Max(payload.Dice.FlatBonus, 0),
                Subtract = payload.Subtract,
                DamageType = payload.DamageType,
                DamageTags = CopyStringNames(payload.DamageTags),
                MitigationBypassDamageTags = CopyStringNames(payload.MitigationBypassDamageTags),
                MitigationBypassTiers = CopyStringNames(payload.MitigationBypassTiers),
            };
        }
        if (!emittedTerm && payload.Dice.FlatBonus > 0)
        {
            yield return new BattleEquipmentAbilityBonusDamageDiceResult
            {
                SourceKey = BattleEquipmentAbilityRuntimeService.ChargeSourceKey(activeBinding),
                DamageSourceGroup = payload.DamageSourceGroup,
                BindingId = binding.BindingId,
                ActionId = action.ActionId,
                ReplacementGroupId = payload.ReplacementGroupId,
                ReplacementPriority = payload.ReplacementPriority,
                OncePerCommandTarget = payload.OncePerCommandTarget,
                RequiresChargeOpportunity = payload.RequireChargeOpportunity,
                DiceCount = 0,
                DiceSides = 0,
                FlatBonus = payload.Dice.FlatBonus,
                Subtract = payload.Subtract,
                DamageType = payload.DamageType,
                DamageTags = CopyStringNames(payload.DamageTags),
                MitigationBypassDamageTags = CopyStringNames(payload.MitigationBypassDamageTags),
                MitigationBypassTiers = CopyStringNames(payload.MitigationBypassTiers),
            };
        }
    }

    private static IReadOnlyList<StringName> CopyStringNames(IReadOnlyList<StringName> values)
    {
        if (values == null || values.Count == 0)
            return Array.Empty<StringName>();
        StringName[] result = new StringName[values.Count];
        for (int index = 0; index < values.Count; index++)
            result[index] = ProgressionDataUtils.to_string_name(values[index]);
        return result;
    }

    internal static bool HasAddDamageDiceAction(EquipmentAbilityReactionDefinition reaction)
    {
        foreach (EquipmentAbilityActionDefinition action in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
        {
            if (
                action?.Kind == EquipmentAbilityActionKind.AddDamageDice
                && action.PayloadDefinition is AddDamageDiceActionPayloadDefinition payload
                && payload.Ambush == null
            )
            {
                return true;
            }
        }
        return false;
    }
}
