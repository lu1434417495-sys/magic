using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentTargetMarkResolver
{
    internal delegate bool RollGatePasses(
        EquipmentRollGateDefinition rollGate,
        StringName bindingId,
        StringName reactionId,
        StringName actionId,
        int forcedRollValue,
        BattleEquipmentAbilityAfterHitResult result
    );

    internal delegate bool CooldownPasses(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action,
        BattleUnitState sourceUnit,
        int currentTu
    );

    internal delegate void CommitCooldown(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action,
        BattleUnitState sourceUnit,
        int currentTu
    );

    private BattleEquipmentAbilityConditionEvaluator _conditionEvaluator;
    private BattleEquipmentSkillTriggerActionResolver _skillTriggerActionResolver;
    private BattleEquipmentAbilityStateResolver _abilityStateResolver;
    private Func<StringName, EquipmentAbilityBindingDefinition> _getBindingDefinition;
    private Func<BattleUnitState, IEnumerable<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>>
        _collectActiveBindings;
    private Func<StringName, BattleUnitState, BattleUnitState, BattleUnitState> _resolveSubject;
    private RollGatePasses _rollGatePasses;
    private CooldownPasses _cooldownPasses;
    private CommitCooldown _commitCooldown;
    private Action<BattleUnitState, IReadOnlyList<StringName>> _markAppliedStatusesForTurnTiming;

    internal void Setup(
        BattleEquipmentAbilityConditionEvaluator conditionEvaluator,
        BattleEquipmentSkillTriggerActionResolver skillTriggerActionResolver,
        BattleEquipmentAbilityStateResolver abilityStateResolver,
        Func<StringName, EquipmentAbilityBindingDefinition> getBindingDefinition,
        Func<BattleUnitState, IEnumerable<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>>
            collectActiveBindings,
        Func<StringName, BattleUnitState, BattleUnitState, BattleUnitState> resolveSubject,
        RollGatePasses rollGatePasses,
        CooldownPasses cooldownPasses,
        CommitCooldown commitCooldown,
        Action<BattleUnitState, IReadOnlyList<StringName>> markAppliedStatusesForTurnTiming
    )
    {
        _conditionEvaluator = conditionEvaluator;
        _skillTriggerActionResolver = skillTriggerActionResolver;
        _abilityStateResolver = abilityStateResolver;
        _getBindingDefinition = getBindingDefinition;
        _collectActiveBindings = collectActiveBindings;
        _resolveSubject = resolveSubject;
        _rollGatePasses = rollGatePasses;
        _cooldownPasses = cooldownPasses;
        _commitCooldown = commitCooldown;
        _markAppliedStatusesForTurnTiming = markAppliedStatusesForTurnTiming;
    }

    internal void DisposeRuntime()
    {
        _conditionEvaluator = null;
        _skillTriggerActionResolver = null;
        _abilityStateResolver = null;
        _getBindingDefinition = null;
        _collectActiveBindings = null;
        _resolveSubject = null;
        _rollGatePasses = null;
        _cooldownPasses = null;
        _commitCooldown = null;
        _markAppliedStatusesForTurnTiming = null;
    }

    internal bool ResolveMarkTargetAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        MarkTargetActionPayloadDefinition payload,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    ) => ResolveMarkTargetAction(
        activeBinding,
        binding,
        action,
        payload,
        context?.SourceUnit,
        context?.TargetUnit,
        context?.BattleState,
        context?.Batch
    );

    internal bool ResolveMarkTargetAction(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityActionDefinition action,
        MarkTargetActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState contextTargetUnit,
        BattleState contextBattleState,
        BattleEventBatch batch
    )
    {
        BattleState battleState = contextBattleState;
        BattleUnitState targetUnit = _resolveSubject?.Invoke(
            payload?.TargetSelector ?? "",
            sourceUnit,
            contextTargetUnit
        );
        if (
            battleState == null
            || sourceUnit == null
            || targetUnit == null
            || binding == null
            || payload == null
            || payload.StateKey == ""
        )
        {
            return false;
        }

        BattleEquipmentTargetMarkState nextMark = new()
        {
            SourceUnitId = sourceUnit.unit_id,
            TargetUnitId = targetUnit.unit_id,
            SourceEquipmentInstanceId = activeBinding.Source?.SourceEquipmentInstanceId ?? "",
            BindingId = binding.BindingId,
            StateKey = payload.StateKey,
            Stacks = Math.Max(payload.StackDelta, 1),
            RemainingDurationTu = payload.MirrorStatusDurationTu > 0
                ? payload.MirrorStatusDurationTu
                : -1,
            RemoveOnSourceMissing = payload.RemoveOnSourceMissing,
        };
        if (
            !battleState.SetEquipmentTargetMark(
                nextMark,
                payload.UniquePerSource,
                out BattleEquipmentTargetMarkState replaced
            )
        )
        {
            return false;
        }

        bool changed = true;
        StringName replacedTargetId = replaced != null
            ? ProgressionDataUtils.to_string_name(replaced.TargetUnitId)
            : new StringName("");
        StringName currentTargetId = ProgressionDataUtils.to_string_name(targetUnit.unit_id);
        if (replacedTargetId != "" && replacedTargetId != currentTargetId)
        {
            BattleUnitState previousTarget = battleState.GetUnit(replacedTargetId);
            if (previousTarget != null)
            {
                ReconcileTargetMarkStatusesAfterRemoval(
                    battleState,
                    previousTarget,
                    replaced,
                    binding
                );
                batch?.AddChangedUnitId(previousTarget.unit_id);
            }
        }

        if (ApplyMirrorStatus(battleState, targetUnit, payload))
        {
            batch?.AddChangedUnitId(targetUnit.unit_id);
        }
        return changed;
    }

    private static void AddUniqueStatusId(List<StringName> result, StringName statusId)
    {
        if (statusId == "" || result.Contains(statusId))
            return;
        result.Add(statusId);
    }

    private bool ApplyMirrorStatus(
        BattleState battleState,
        BattleUnitState targetUnit,
        MarkTargetActionPayloadDefinition payload
    )
    {
        if (
            battleState == null
            || targetUnit == null
            || payload == null
            || payload.MirrorStatusId == ""
            || !RefreshTargetMarkMirrorStatus(
                battleState,
                targetUnit,
                payload.MirrorStatusId
            )
        )
        {
            return false;
        }
        _markAppliedStatusesForTurnTiming?.Invoke(
            targetUnit,
            new[] { payload.MirrorStatusId }
        );
        return true;
    }

    private bool RefreshTargetMarkMirrorStatus(
        BattleState battleState,
        BattleUnitState targetUnit,
        StringName mirrorStatusId,
        bool preserveExistingDuration = false
    )
    {
        if (battleState == null || targetUnit == null || mirrorStatusId == "")
            return false;

        BattleStatusEffectState existing = targetUnit.GetStatusEffect(mirrorStatusId);
        StringName preferredSourceUnitId = ProgressionDataUtils.to_string_name(
            existing?.source_unit_id
        );
        BattleEquipmentTargetMarkState selectedMark = null;
        MarkTargetActionPayloadDefinition selectedPayload = null;
        foreach (BattleEquipmentTargetMarkState candidate in battleState.GetEquipmentTargetMarksTyped())
        {
            if (candidate?.IsValid != true || candidate.TargetUnitId != targetUnit.unit_id)
                continue;
            EquipmentAbilityBindingDefinition candidateBinding = ResolveBindingForTargetMark(
                candidate
            );
            MarkTargetActionPayloadDefinition candidatePayload = ResolveTargetMarkPayload(
                candidateBinding,
                candidate.StateKey,
                mirrorStatusId
            );
            if (
                candidatePayload == null
                || !IsPreferredMirrorMark(candidate, selectedMark, preferredSourceUnitId)
            )
            {
                continue;
            }
            selectedMark = candidate;
            selectedPayload = candidatePayload;
        }
        if (selectedMark == null || selectedPayload == null)
            return false;

        StringName stackBehavior = selectedPayload.MirrorStatusStackBehavior == ""
            ? new StringName("refresh")
            : selectedPayload.MirrorStatusStackBehavior;
        int stackLimit = Math.Max(selectedPayload.MirrorStatusStackLimit, 0);
        int stacks = Math.Max(selectedMark.Stacks, 1);
        if (stackLimit > 0)
            stacks = Math.Min(stacks, stackLimit);

        BattleStatusEffectState status = existing?.DuplicateState() ?? new BattleStatusEffectState();
        status.status_id = mirrorStatusId;
        status.source_unit_id = selectedMark.SourceUnitId;
        status.power = stacks;
        status.stacks = stacks;
        status.duration =
            preserveExistingDuration
                && existing != null
                && preferredSourceUnitId == selectedMark.SourceUnitId
                && existing.duration > 0
            ? existing.duration
            : selectedMark.RemainingDurationTu > 0
                ? selectedMark.RemainingDurationTu
                : -1;
        status.stack_behavior = stackBehavior;
        status.stack_limit = stackLimit;
        // §6.5 竞争胜出的 mark payload 携带的治疗倍率写入 mirror status；null = 不修改。
        status.heal_multiplier_percent = selectedPayload.MirrorStatusHealMultiplierPercent;
        if (!string.IsNullOrWhiteSpace(selectedPayload.MirrorStatusDisplayLabel))
            status.display_label = selectedPayload.MirrorStatusDisplayLabel;
        targetUnit.SetStatusEffect(status);
        return true;
    }

    private static bool IsPreferredMirrorMark(
        BattleEquipmentTargetMarkState candidate,
        BattleEquipmentTargetMarkState selected,
        StringName preferredSourceUnitId
    )
    {
        if (candidate?.IsValid != true)
            return false;
        if (selected?.IsValid != true)
            return true;
        int candidateDuration = candidate.RemainingDurationTu < 0
            ? int.MaxValue
            : candidate.RemainingDurationTu;
        int selectedDuration = selected.RemainingDurationTu < 0
            ? int.MaxValue
            : selected.RemainingDurationTu;
        if (candidateDuration != selectedDuration)
            return candidateDuration > selectedDuration;
        return candidate.SourceUnitId == preferredSourceUnitId
            && selected.SourceUnitId != preferredSourceUnitId;
    }

    private static MarkTargetActionPayloadDefinition ResolveTargetMarkPayload(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey,
        StringName mirrorStatusId
    )
    {
        foreach (EquipmentAbilityReactionDefinition reaction in binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
        {
            foreach (EquipmentAbilityActionDefinition action in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (
                    action?.PayloadDefinition is MarkTargetActionPayloadDefinition payload
                    && ProgressionDataUtils.to_string_name(payload.StateKey) == stateKey
                    && ProgressionDataUtils.to_string_name(payload.MirrorStatusId)
                        == mirrorStatusId
                )
                {
                    return payload;
                }
            }
        }
        return null;
    }

    internal BattleUnitState ResolveActionTarget(
        StringName targetSelector,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition fallbackBinding,
        StringName markBindingId,
        StringName markStateKey,
        BattleState battleState
    )
    {
        StringName selector = ProgressionDataUtils.to_string_name(targetSelector);
        if (selector == "marked_target" || selector == "equipment_target_mark")
        {
            return ResolveMarkedTarget(
                sourceUnit,
                activeBinding,
                fallbackBinding,
                markBindingId,
                markStateKey,
                battleState
            );
        }
        return _resolveSubject?.Invoke(selector, sourceUnit, targetUnit);
    }

    internal bool RemoveTargetMarkForClearStatus(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        ClearStatusActionPayloadDefinition payload,
        BattleUnitState sourceUnit,
        BattleUnitState resolvedTarget,
        BattleState state,
        out bool mirrorHandledByMarkRemoval
    )
    {
        mirrorHandledByMarkRemoval = false;
        if (payload?.ClearTargetMark != true || sourceUnit == null || state == null)
            return false;
        EquipmentAbilityBindingDefinition markBinding = _abilityStateResolver.ResolveStateBinding(
            activeBinding,
            binding,
            payload.MarkBindingId
        );
        if (
            markBinding == null
            || payload.MarkStateKey == ""
            || !state.TryGetEquipmentTargetMark(
                sourceUnit.unit_id,
                activeBinding.Source?.SourceEquipmentInstanceId ?? "",
                markBinding.BindingId,
                payload.MarkStateKey,
                out BattleEquipmentTargetMarkState removedMark
            )
            || !state.RemoveEquipmentTargetMark(
                sourceUnit.unit_id,
                activeBinding.Source?.SourceEquipmentInstanceId ?? "",
                markBinding.BindingId,
                payload.MarkStateKey
            )
        )
        {
            return false;
        }

        mirrorHandledByMarkRemoval = TargetMarkMirrorsStatus(
            markBinding,
            removedMark.StateKey,
            payload.StatusId
        );
        ReconcileTargetMarkStatusesAfterRemoval(state, resolvedTarget, removedMark, markBinding);
        return true;
    }

    internal BattleUnitState ResolveMarkedTarget(
        BattleUnitState sourceUnit,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition fallbackBinding,
        StringName markBindingId,
        StringName markStateKey,
        BattleState battleState
    )
    {
        if (sourceUnit == null)
            return null;
        BattleState state = battleState;
        if (state == null)
            return null;
        EquipmentAbilityBindingDefinition markBinding = _abilityStateResolver.ResolveStateBinding(
            activeBinding,
            fallbackBinding,
            markBindingId
        );
        StringName stateKey = ProgressionDataUtils.to_string_name(markStateKey);
        if (markBinding == null || markBinding.BindingId == "" || stateKey == "")
            return null;
        if (!state.TryGetEquipmentTargetMark(
            sourceUnit.unit_id,
            activeBinding.Source?.SourceEquipmentInstanceId ?? "",
            markBinding.BindingId,
            stateKey,
            out BattleEquipmentTargetMarkState mark
        ))
            return null;
        if (ClearStaleEquipmentTargetMarkIfNeeded(state, markBinding, mark))
            return null;
        return state.GetUnit(mark.TargetUnitId);
    }

    internal bool TryResolveEquipmentTargetMark(
        EquipmentAbilityFactQueryDefinition query,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleState state,
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        out BattleEquipmentTargetMarkState mark
    )
    {
        mark = null;
        if (query == null || sourceUnit == null)
            return false;
        if (state == null)
            return false;
        EquipmentAbilityBindingDefinition stateBinding = _abilityStateResolver.ResolveStateBinding(
            activeBinding,
            activeBinding.Binding,
            query.BindingId
        );
        StringName stateKey = ProgressionDataUtils.to_string_name(query.StateKey);
        if (stateBinding == null || stateBinding.BindingId == "" || stateKey == "")
            return false;
        if (!state.TryGetEquipmentTargetMark(
            sourceUnit.unit_id,
            activeBinding.Source?.SourceEquipmentInstanceId ?? "",
            stateBinding.BindingId,
            stateKey,
            out mark
        ))
        {
            return false;
        }
        if (ClearStaleEquipmentTargetMarkIfNeeded(state, stateBinding, mark))
        {
            mark = null;
            return false;
        }
        return true;
    }

    internal bool AdvanceTargetMarkDurations(
        BattleState state,
        BattleUnitState targetUnit,
        int elapsedTu,
        BattleEventBatch batch = null
    )
    {
        if (state == null || targetUnit == null || elapsedTu <= 0)
            return false;

        bool changed = false;
        foreach (BattleEquipmentTargetMarkState mark in state.GetEquipmentTargetMarksTyped())
        {
            if (
                mark?.IsValid != true
                || mark.TargetUnitId != targetUnit.unit_id
                || mark.LogicalGroupId != ""
                || mark.RemainingDurationTu <= 0
            )
            {
                continue;
            }

            int remainingDurationTu = Math.Max(mark.RemainingDurationTu - elapsedTu, 0);
            if (remainingDurationTu > 0)
            {
                if (
                    state.SetEquipmentTargetMark(
                        mark.WithRemainingDurationTu(remainingDurationTu),
                        uniquePerSource: true,
                        out _
                    )
                )
                {
                    changed = true;
                }
                continue;
            }

            EquipmentAbilityBindingDefinition markBinding = ResolveBindingForTargetMark(mark);
            ResolveExpiredTargetMark(state, targetUnit, mark, batch);
            ReconcileTargetMarkStatusesAfterRemoval(
                state,
                targetUnit,
                mark,
                markBinding,
                preserveExistingMirrorDuration: true
            );
            changed = true;
        }
        return changed;
    }

    internal bool ResolveTargetMarkExpired(
        BattleState state,
        BattleUnitState targetUnit,
        BattleStatusEffectState expiredStatus,
        BattleEventBatch batch = null
    )
    {
        if (state == null || targetUnit == null || expiredStatus == null)
            return false;
        bool changed = false;
        foreach (BattleEquipmentTargetMarkState mark in state.GetEquipmentTargetMarksTyped())
        {
            if (
                mark?.IsValid != true
                || mark.TargetUnitId != targetUnit.unit_id
                || mark.SourceUnitId
                    != ProgressionDataUtils.to_string_name(expiredStatus.source_unit_id)
            )
            {
                continue;
            }
            EquipmentAbilityBindingDefinition markBinding = ResolveBindingForTargetMark(mark);
            if (!TargetMarkMirrorsStatus(markBinding, mark.StateKey, expiredStatus.status_id))
                continue;
            changed |= ResolveExpiredTargetMark(state, targetUnit, mark, batch);
        }
        return changed;
    }

    private bool ResolveExpiredTargetMark(
        BattleState state,
        BattleUnitState targetUnit,
        BattleEquipmentTargetMarkState mark,
        BattleEventBatch batch
    )
    {
        if (state == null || targetUnit == null || mark?.IsValid != true)
            return false;

        BattleUnitState sourceUnit = state.GetUnit(mark.SourceUnitId);
        if (sourceUnit?.IsAlive() == true)
        {
            var context = new BattleEquipmentAbilityTargetMarkExpiredContext
            {
                SourceUnit = sourceUnit,
                TargetUnit = targetUnit,
                BattleState = state,
                Batch = batch,
                Mark = mark,
            };
            foreach (BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding in _collectActiveBindings(sourceUnit))
            {
                if (
                    activeBinding.Source?.SourceEquipmentInstanceId
                    != mark.SourceEquipmentInstanceId
                )
                {
                    continue;
                }
                EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
                foreach (EquipmentAbilityReactionDefinition reaction in binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
                {
                    if (
                        reaction == null
                        || reaction.Trigger != EquipmentAbilityTriggerKind.OnTargetMarkExpired
                        || reaction.Timing != EquipmentAbilityTimingKind.AfterStatusExpired
                        || !_conditionEvaluator.ConditionGroupPasses(
                            reaction.ConditionGroup,
                            sourceUnit,
                            targetUnit,
                            EquipmentAbilityFactContext.FromTargetMarkExpired(context),
                            activeBinding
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
                    ResolveTargetMarkExpiredActions(
                        activeBinding,
                        binding,
                        reaction,
                        context
                    );
                }
            }
        }

        bool removed = state.RemoveEquipmentTargetMark(
            mark.SourceUnitId,
            mark.SourceEquipmentInstanceId,
            mark.BindingId,
            mark.StateKey
        );
        if (removed)
        {
            batch?.AddChangedUnitId(mark.SourceUnitId);
            batch?.AddChangedUnitId(mark.TargetUnitId);
        }
        return removed;
    }

    private void ResolveTargetMarkExpiredActions(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        BattleEquipmentAbilityTargetMarkExpiredContext context
    )
    {
        int cooldownCurrentTu = Math.Max(
            EquipmentAbilityFactContext.FromTargetMarkExpired(context).CurrentTu,
            0
        );
        foreach (EquipmentAbilityActionDefinition action in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
        {
            if (
                action == null
                || !_cooldownPasses(
                    activeBinding,
                    binding,
                    reaction,
                    action,
                    context.SourceUnit,
                    cooldownCurrentTu
                )
                || !_conditionEvaluator.ConditionGroupPasses(
                    action.ConditionGroup,
                    context.SourceUnit,
                    context.TargetUnit,
                    EquipmentAbilityFactContext.FromTargetMarkExpired(context),
                    activeBinding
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
            _commitCooldown(
                activeBinding,
                binding,
                reaction,
                action,
                context.SourceUnit,
                cooldownCurrentTu
            );
            if (
                action.Kind == EquipmentAbilityActionKind.TriggerSkill
                && action.PayloadDefinition is TriggerSkillActionPayloadDefinition triggerSkillPayload
            )
            {
                _skillTriggerActionResolver.ResolveTriggerSkillAction(
                    binding,
                    action,
                    triggerSkillPayload,
                    context.SourceUnit,
                    context.TargetUnit,
                    context.BattleState,
                    context.Batch,
                    BattleSaveContext.Empty,
                    addResult: null
                );
            }
        }
    }

    internal static bool TargetMarkMirrorsStatus(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey,
        StringName statusId
    )
    {
        foreach (EquipmentAbilityReactionDefinition reaction in binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
        {
            foreach (EquipmentAbilityActionDefinition action in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (
                    action?.PayloadDefinition is MarkTargetActionPayloadDefinition payload
                    && ProgressionDataUtils.to_string_name(payload.StateKey) == stateKey
                    && ProgressionDataUtils.to_string_name(payload.MirrorStatusId) == statusId
                )
                {
                    return true;
                }
            }
        }
        return false;
    }

    internal IReadOnlyList<StringName> ClearTargetMarksForDefeatedUnit(
        BattleState state,
        BattleUnitState defeatedUnit
    )
    {
        var changedUnitIds = new List<StringName>();
        if (state == null || defeatedUnit == null || defeatedUnit.unit_id == "")
            return changedUnitIds;

        foreach (BattleEquipmentTargetMarkState mark in state.GetEquipmentTargetMarksTyped())
        {
            if (mark?.IsValid != true)
                continue;
            EquipmentAbilityBindingDefinition binding = ResolveBindingForTargetMark(mark);
            bool targetWasDefeated =
                mark.TargetUnitId == defeatedUnit.unit_id
                && ShouldRemoveTargetMarkOnTargetDefeated(binding, mark);
            bool sourceWasDefeated =
                mark.SourceUnitId == defeatedUnit.unit_id && mark.RemoveOnSourceMissing;
            if (!targetWasDefeated && !sourceWasDefeated)
                continue;

            BattleUnitState targetUnit = targetWasDefeated
                ? defeatedUnit
                : state.GetUnit(mark.TargetUnitId);
            if (
                state.RemoveEquipmentTargetMark(
                    mark.SourceUnitId,
                    mark.SourceEquipmentInstanceId,
                    mark.BindingId,
                    mark.StateKey
                )
            )
            {
                ReconcileTargetMarkStatusesAfterRemoval(state, targetUnit, mark, binding);
                AddUniqueUnitId(changedUnitIds, mark.SourceUnitId);
                AddUniqueUnitId(changedUnitIds, mark.TargetUnitId);
            }
        }
        return changedUnitIds;
    }

    internal IReadOnlyList<StringName> ClearTargetMarksForRemovedEquipmentSources(
        BattleState state,
        BattleUnitState sourceUnit
    )
    {
        var changedUnitIds = new List<StringName>();
        if (state == null || sourceUnit == null || sourceUnit.unit_id == "")
            return changedUnitIds;

        foreach (BattleEquipmentTargetMarkState mark in state.GetEquipmentTargetMarksTyped())
        {
            if (
                mark?.IsValid != true
                || mark.SourceUnitId != sourceUnit.unit_id
                || !mark.RemoveOnSourceMissing
                || HasProjectedEquipmentAbilitySource(sourceUnit, mark)
            )
            {
                continue;
            }

            EquipmentAbilityBindingDefinition binding = ResolveBindingForTargetMark(mark);
            BattleUnitState targetUnit = state.GetUnit(mark.TargetUnitId);
            if (
                !state.RemoveEquipmentTargetMark(
                    mark.SourceUnitId,
                    mark.SourceEquipmentInstanceId,
                    mark.BindingId,
                    mark.StateKey
                )
            )
            {
                continue;
            }

            ReconcileTargetMarkStatusesAfterRemoval(state, targetUnit, mark, binding);
            AddUniqueUnitId(changedUnitIds, mark.SourceUnitId);
            AddUniqueUnitId(changedUnitIds, mark.TargetUnitId);
        }
        return changedUnitIds;
    }

    internal bool ClearStaleEquipmentTargetMarkIfNeeded(
        BattleState state,
        EquipmentAbilityBindingDefinition binding,
        BattleEquipmentTargetMarkState mark
    )
    {
        if (state == null || binding == null || mark?.IsValid != true)
            return false;
        BattleUnitState sourceUnit = state.GetUnit(mark.SourceUnitId);
        BattleUnitState targetUnit = state.GetUnit(mark.TargetUnitId);
        bool sourceMissing =
            !IsLivingUnit(sourceUnit) || !HasProjectedEquipmentAbilitySource(sourceUnit, mark);
        bool targetMissing =
            !IsLivingUnit(targetUnit)
            && ShouldRemoveTargetMarkOnTargetDefeated(binding, mark);
        if (!targetMissing && !(mark.RemoveOnSourceMissing && sourceMissing))
            return false;

        bool removed = state.RemoveEquipmentTargetMark(
            mark.SourceUnitId,
            mark.SourceEquipmentInstanceId,
            mark.BindingId,
            mark.StateKey
        );
        if (removed)
            ReconcileTargetMarkStatusesAfterRemoval(state, targetUnit, mark, binding);
        return removed;
    }

    private static bool HasProjectedEquipmentAbilitySource(
        BattleUnitState sourceUnit,
        BattleEquipmentTargetMarkState mark
    )
    {
        if (sourceUnit == null || mark?.IsValid != true)
            return false;
        foreach (
            BattleEquipmentAbilitySourceReadView source
            in sourceUnit.GetEquipmentAbilitySourcesReadViewTyped()
        )
        {
            if (
                source != null
                && (mark.LogicalGroupId != "" || source.SourceEquipmentInstanceId == mark.SourceEquipmentInstanceId)
                && source.AbilityIds?.Contains(mark.BindingId) == true
            )
            {
                return true;
            }
        }
        return false;
    }

    private EquipmentAbilityBindingDefinition ResolveBindingForTargetMark(
        BattleEquipmentTargetMarkState mark
    )
    {
        if (mark == null || mark.BindingId == "")
            return null;
        return _getBindingDefinition?.Invoke(mark.BindingId);
    }

    private static bool IsLivingUnit(BattleUnitState unit) =>
        unit != null && unit.IsAlive() && unit.GetCurrentHp() > 0;

    private static bool ShouldRemoveTargetMarkOnTargetDefeated(
        EquipmentAbilityBindingDefinition binding,
        BattleEquipmentTargetMarkState mark
    )
    {
        if (binding == null || mark?.IsValid != true)
            return false;
        if (mark.LogicalGroupId != "") return true;
        StringName stateKey = ProgressionDataUtils.to_string_name(mark.StateKey);
        foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
        {
            foreach (EquipmentAbilityActionDefinition action in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (action?.PayloadDefinition is not MarkTargetActionPayloadDefinition payload)
                    continue;
                if (ProgressionDataUtils.to_string_name(payload.StateKey) != stateKey)
                    continue;
                if (payload.RemoveOnTargetDefeated)
                    return true;
            }
        }
        return false;
    }

    internal void ReconcileTargetMarkStatusesAfterRemoval(
        BattleState state,
        BattleUnitState targetUnit,
        BattleEquipmentTargetMarkState mark,
        EquipmentAbilityBindingDefinition binding,
        bool preserveExistingMirrorDuration = false
    )
    {
        if (targetUnit == null || mark == null || binding == null)
            return;
        List<StringName> mirrorStatusIds = BuildTargetMarkMirrorStatusIds(
            binding,
            mark.StateKey
        );
        foreach (StringName mirrorStatusId in mirrorStatusIds)
        {
            if (mirrorStatusId == "")
                continue;
            if (
                RefreshTargetMarkMirrorStatus(
                    state,
                    targetUnit,
                    mirrorStatusId,
                    preserveExistingMirrorDuration
                )
            )
                continue;
            targetUnit.EraseStatusEffect(mirrorStatusId);
        }
        foreach (StringName statusId in BuildTargetMarkClearStatusIds(binding, mark.StateKey))
        {
            if (statusId == "" || mirrorStatusIds.Contains(statusId))
                continue;
            BattleStatusEffectState status = targetUnit.GetStatusEffect(statusId);
            if (
                status == null
                || ProgressionDataUtils.to_string_name(status.source_unit_id) != mark.SourceUnitId
            )
            {
                continue;
            }
            targetUnit.EraseStatusEffect(statusId);
        }
    }

    private static List<StringName> BuildTargetMarkMirrorStatusIds(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        var result = new List<StringName>();
        foreach (EquipmentAbilityReactionDefinition reaction in binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
        {
            foreach (EquipmentAbilityActionDefinition action in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (action?.PayloadDefinition is not MarkTargetActionPayloadDefinition payload)
                    continue;
                if (ProgressionDataUtils.to_string_name(payload.StateKey) != stateKey)
                    continue;
                AddUniqueStatusId(result, payload.MirrorStatusId);
            }
        }
        return result;
    }

    private static IReadOnlyList<StringName> BuildTargetMarkClearStatusIds(
        EquipmentAbilityBindingDefinition binding,
        StringName stateKey
    )
    {
        var result = new List<StringName>();
        foreach (EquipmentAbilityReactionDefinition reaction in binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
        {
            foreach (EquipmentAbilityActionDefinition action in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
            {
                if (action?.PayloadDefinition is not MarkTargetActionPayloadDefinition payload)
                    continue;
                if (ProgressionDataUtils.to_string_name(payload.StateKey) != stateKey)
                    continue;
                AddUniqueStatusId(result, payload.MirrorStatusId);
                foreach (StringName statusId in payload.ClearStatusIdsOnReplace ?? Array.Empty<StringName>())
                    AddUniqueStatusId(result, statusId);
            }
        }
        return result;
    }

    private static void AddUniqueUnitId(List<StringName> result, StringName unitId)
    {
        if (unitId == "" || result.Contains(unitId))
            return;
        result.Add(unitId);
    }
}
