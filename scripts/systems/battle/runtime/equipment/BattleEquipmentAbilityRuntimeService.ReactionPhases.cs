using System.Collections.Generic;
using Godot;

// Phase adapters own event-specific actions and result reporting. The runner
// controls gates and ordering, and common mutations share a dispatch.
internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    /// <summary>
    /// AttackCheck and TurnEnd. modify_ability_state reports a change even when the
    /// resolver changes nothing; consume_status_stacks only when a unit was affected.
    /// </summary>
    private struct AbilityStatePhase : IEquipmentReactionPhase
    {
        private readonly BattleEquipmentAbilityRuntimeService _service;
        private readonly BattleUnitState _sourceUnit;
        private readonly BattleUnitState _targetUnit;
        private readonly BattleState _battleState;

        internal AbilityStatePhase(
            BattleEquipmentAbilityRuntimeService service,
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            BattleState battleState
        )
        {
            _service = service;
            _sourceUnit = sourceUnit;
            _targetUnit = targetUnit;
            _battleState = battleState;
            Changed = false;
        }

        internal bool Changed { get; private set; }

        public bool AcceptsReaction(EquipmentAbilityReactionDefinition reaction) => true;

        public void HandleAction(in EquipmentReactionActionInvocation invocation)
        {
            if (
                _service.TryExecuteSharedReactionAction(
                    invocation,
                    ReactionActionPhaseKind.AbilityState,
                    _sourceUnit,
                    _targetUnit,
                    _battleState,
                    out SharedReactionActionResult result
                )
            )
            {
                Changed |= result.Applied;
            }
        }
    }

    /// <summary>on_hit, on_attack_hit and on_hit_received.</summary>
    private readonly struct HitPhase : IEquipmentReactionPhase
    {
        private readonly BattleEquipmentAbilityRuntimeService _service;
        private readonly BattleEquipmentAbilityAfterHitContext _context;
        private readonly BattleEquipmentAbilityAfterHitResult _result;

        internal HitPhase(
            BattleEquipmentAbilityRuntimeService service,
            BattleEquipmentAbilityAfterHitContext context,
            BattleEquipmentAbilityAfterHitResult result
        )
        {
            _service = service;
            _context = context;
            _result = result;
        }

        public bool AcceptsReaction(EquipmentAbilityReactionDefinition reaction) => true;

        public void HandleAction(in EquipmentReactionActionInvocation invocation) =>
            _service.HandleHitAction(invocation, _context, _result);
    }

    /// <summary>
    /// on_unit_enter_radius: the hit action dispatch with the entered unit as target.
    /// Only a step from outside to inside the radius of a matching team filter counts.
    /// </summary>
    private readonly struct UnitEnterRadiusPhase : IEquipmentReactionPhase
    {
        private readonly BattleEquipmentAbilityRuntimeService _service;
        private readonly BattleEquipmentAbilityAfterHitContext _context;
        private readonly BattleEquipmentAbilityAfterHitResult _result;
        private readonly Vector2I _previousAnchor;

        internal UnitEnterRadiusPhase(
            BattleEquipmentAbilityRuntimeService service,
            BattleEquipmentAbilityAfterHitContext context,
            BattleEquipmentAbilityAfterHitResult result,
            Vector2I previousAnchor
        )
        {
            _service = service;
            _context = context;
            _result = result;
            _previousAnchor = previousAnchor;
        }

        public bool AcceptsReaction(EquipmentAbilityReactionDefinition reaction)
        {
            BattleUnitState sourceUnit = _context.SourceUnit;
            BattleUnitState enteredUnit = _context.TargetUnit;
            StringName teamFilter = ProgressionDataUtils.to_string_name(
                reaction.TargetTeamFilter ?? new StringName("")
            );
            return reaction.Radius > 0
                && (teamFilter == "enemy" || teamFilter == "ally")
                && BattleTargetTeamRules.IsUnitValidForFilter(sourceUnit, enteredUnit, teamFilter)
                && BattleGridDistanceService.GetDistanceFromUnitToFootprintAtAnchor(
                    sourceUnit,
                    _previousAnchor,
                    enteredUnit.GetFootprintSize()
                ) > reaction.Radius
                && BattleGridDistanceService.GetDistanceBetweenUnits(sourceUnit, enteredUnit)
                    <= reaction.Radius;
        }

        public void HandleAction(in EquipmentReactionActionInvocation invocation) =>
            _service.HandleHitAction(invocation, _context, _result);
    }

    private readonly struct OnKillPhase : IEquipmentReactionPhase
    {
        private readonly BattleEquipmentAbilityRuntimeService _service;
        private readonly BattleEquipmentAbilityOnKillContext _context;
        private readonly BattleEquipmentAbilityOnKillResult _result;

        internal OnKillPhase(
            BattleEquipmentAbilityRuntimeService service,
            BattleEquipmentAbilityOnKillContext context,
            BattleEquipmentAbilityOnKillResult result
        )
        {
            _service = service;
            _context = context;
            _result = result;
        }

        public bool AcceptsReaction(EquipmentAbilityReactionDefinition reaction) => true;

        public void HandleAction(in EquipmentReactionActionInvocation invocation) =>
            _service.HandleOnKillAction(invocation, _context, _result);
    }

    private struct FinalizedDamagePhase : IEquipmentReactionPhase
    {
        private readonly BattleEquipmentAbilityRuntimeService _service;
        private readonly BattleEquipmentAbilityDamageAppliedContext _context;
        private readonly EquipmentAbilityFactContext _factContext;

        internal FinalizedDamagePhase(
            BattleEquipmentAbilityRuntimeService service,
            BattleEquipmentAbilityDamageAppliedContext context,
            EquipmentAbilityFactContext factContext
        )
        {
            _service = service;
            _context = context;
            _factContext = factContext;
            Changed = false;
        }

        internal bool Changed { get; private set; }

        public bool AcceptsReaction(EquipmentAbilityReactionDefinition reaction) => true;

        public void HandleAction(in EquipmentReactionActionInvocation invocation) =>
            Changed = _service.HandleFinalizedDamageAction(invocation, _context, _factContext) || Changed;
    }

    private struct GrantedSkillPhase : IEquipmentReactionPhase
    {
        private readonly BattleEquipmentAbilityRuntimeService _service;
        private readonly BattleEquipmentAbilityGrantedSkillUsedContext _context;
        private readonly EquipmentAbilityFactContext _factContext;

        internal GrantedSkillPhase(
            BattleEquipmentAbilityRuntimeService service,
            BattleEquipmentAbilityGrantedSkillUsedContext context,
            EquipmentAbilityFactContext factContext
        )
        {
            _service = service;
            _context = context;
            _factContext = factContext;
            Changed = false;
        }

        internal bool Changed { get; private set; }

        public bool AcceptsReaction(EquipmentAbilityReactionDefinition reaction) => true;

        public void HandleAction(in EquipmentReactionActionInvocation invocation) =>
            Changed = _service.HandleGrantedSkillAction(invocation, _context, _factContext) || Changed;
    }

    private enum ReactionActionPhaseKind
    {
        AbilityState,
        Hit,
        OnKill,
        FinalizedDamage,
        GrantedSkill,
    }

    private readonly record struct SharedReactionActionResult(
        bool Applied,
        BattleUnitState ChangedUnit = null,
        List<StringName> ConsumedUnitIds = null,
        bool UnsupportedAbilityStatePreview = false
    );

    private bool TryExecuteSharedReactionAction(
        in EquipmentReactionActionInvocation invocation,
        ReactionActionPhaseKind phase,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        BattleState battleState,
        out SharedReactionActionResult result,
        bool allowAbilityStateMutation = true
    )
    {
        EquipmentAbilityActionDefinition action = invocation.Action;
        switch (action.Kind)
        {
            case EquipmentAbilityActionKind.ModifyAbilityState
                when action.PayloadDefinition is ModifyAbilityStateActionPayloadDefinition statePayload:
                if (!allowAbilityStateMutation)
                {
                    result = new(Applied: false, UnsupportedAbilityStatePreview: true);
                    return true;
                }
                _abilityStateResolver.ResolveModifyAbilityStateAction(
                    invocation.ActiveBinding,
                    invocation.Binding,
                    statePayload,
                    sourceUnit,
                    targetUnit
                );
                // The existing reaction result reports this invocation as applied.
                result = new(Applied: true);
                return true;
            case EquipmentAbilityActionKind.ConsumeStatusStacks
                when action.PayloadDefinition is ConsumeStatusStacksActionPayloadDefinition consumePayload:
                List<StringName> consumed = _statusActionResolver.ResolveConsumeStatusStacksAction(
                    consumePayload, sourceUnit, targetUnit, battleState ?? _runtime?.GetState()
                );
                result = new(Applied: consumed?.Count > 0, ConsumedUnitIds: consumed);
                return true;
            case EquipmentAbilityActionKind.ModifyActionPoints
                when (phase is ReactionActionPhaseKind.Hit or ReactionActionPhaseKind.OnKill
                    or ReactionActionPhaseKind.GrantedSkill)
                    && action.PayloadDefinition is ModifyActionPointsActionPayloadDefinition pointsPayload:
                BattleUnitState changedUnit = _directEffectActionResolver.ResolveModifyActionPointsAction(
                    invocation.ActiveBinding,
                    invocation.Binding,
                    action,
                    pointsPayload,
                    sourceUnit,
                    targetUnit
                );
                result = new(Applied: changedUnit != null, ChangedUnit: changedUnit);
                return true;
            case EquipmentAbilityActionKind.ClearStatus
                when (phase is ReactionActionPhaseKind.Hit or ReactionActionPhaseKind.FinalizedDamage
                    or ReactionActionPhaseKind.GrantedSkill)
                    && action.PayloadDefinition is ClearStatusActionPayloadDefinition clearPayload:
                // The granted-skill batch needs the target before the clear can remove its mark.
                BattleUnitState clearTarget = phase == ReactionActionPhaseKind.GrantedSkill
                    ? ResolveEquipmentActionTarget(
                        clearPayload.TargetSelector,
                        sourceUnit,
                        targetUnit,
                        invocation.ActiveBinding,
                        invocation.Binding,
                        clearPayload.MarkBindingId,
                        clearPayload.MarkStateKey,
                        battleState
                    )
                    : null;
                bool cleared = _statusActionResolver.ResolveClearStatusAction(
                    invocation.ActiveBinding, invocation.Binding, clearPayload, sourceUnit, targetUnit,
                    battleState ?? _runtime?.GetState()
                );
                result = new(Applied: cleared, ChangedUnit: cleared ? clearTarget : null);
                return true;
            default:
                result = default;
                return false;
        }
    }

    private void HandleHitAction(
        in EquipmentReactionActionInvocation invocation,
        BattleEquipmentAbilityAfterHitContext context,
        BattleEquipmentAbilityAfterHitResult result
    )
    {
        if (
            TryExecuteSharedReactionAction(
                invocation, ReactionActionPhaseKind.Hit, context.SourceUnit, context.TargetUnit,
                context.BattleState, out _
            )
        )
            return;

        ActiveEquipmentAbilityBinding activeBinding = invocation.ActiveBinding;
        EquipmentAbilityBindingDefinition binding = invocation.Binding;
        EquipmentAbilityReactionDefinition reaction = invocation.Reaction;
        EquipmentAbilityActionDefinition action = invocation.Action;
        if (
            action.Kind == EquipmentAbilityActionKind.EquipmentDurabilityDamage
            && action.PayloadDefinition is EquipmentDurabilityDamageActionPayloadDefinition durabilityPayload
        )
        {
            _directEffectActionResolver.ResolveEquipmentDurabilityAction(binding, action, durabilityPayload, context, result);
        }
        else if (
            context.ApplyDamageDiceActions
            &&
            action.Kind == EquipmentAbilityActionKind.AddDamageDice
            && action.PayloadDefinition is AddDamageDiceActionPayloadDefinition dicePayload
        )
        {
            _directEffectActionResolver.ResolveAddDamageDiceAction(
                activeBinding,
                binding,
                reaction,
                action,
                dicePayload,
                context,
                result,
                fallbackBattleState: context?.BattleState ?? _runtime?.GetState()
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.DealDamage
            && action.PayloadDefinition is DealDamageActionPayloadDefinition dealDamagePayload
        )
        {
            _directEffectActionResolver.ResolveDealDamageAction(
                activeBinding,
                binding,
                dealDamagePayload,
                context,
                context?.BattleState ?? _runtime?.GetState()
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.Heal
            && action.PayloadDefinition is HealActionPayloadDefinition healPayload
        )
        {
            _directEffectActionResolver.ResolveHealAction(
                activeBinding,
                binding,
                healPayload,
                context?.SourceUnit,
                context?.TargetUnit,
                context?.BattleState,
                context?.BattleState ?? _runtime?.GetState()
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.HealFromFact
            && action.PayloadDefinition is HealFromFactActionPayloadDefinition healFromFactPayload
        )
        {
            BattleUnitState healedUnit = _directEffectActionResolver.ResolveHealFromFactAction(
                activeBinding,
                binding,
                healFromFactPayload,
                context.SourceUnit,
                context.TargetUnit,
                context.BattleState,
                EquipmentAbilityFactContext.FromAfterHit(context),
                context.BattleState ?? _runtime?.GetState()
            );
            if (healedUnit != null)
                context.Batch?.AddChangedUnitId(healedUnit.unit_id);
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.MarkTarget
            && action.PayloadDefinition is MarkTargetActionPayloadDefinition markPayload
        )
        {
            _targetMarkResolver.ResolveMarkTargetAction(
                activeBinding,
                binding,
                action,
                markPayload,
                context.SourceUnit,
                context.TargetUnit,
                context.BattleState ?? _runtime?.GetState(),
                context.Batch
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ApplyStatus
            && action.PayloadDefinition is ApplyStatusActionPayloadDefinition statusPayload
        )
        {
            BattleState hitSaveState = context.BattleState ?? _runtime?.GetState();
            BattleEventBatch hitRerollBatch =
                context.BattleState != null && !ReferenceEquals(context.BattleState, _runtime?.GetState())
                    ? null
                    : _runtime?.GetAttackActionCoordinator()?.CurrentRootBatch;
            _statusActionResolver.ResolveApplyStatusAction(
                activeBinding.Source, binding, action, statusPayload, context, result,
                hitSaveState, hitRerollBatch
            );
        }
        else if (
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
                context.BattleState ?? _runtime?.GetState(),
                context.Batch,
                context.SaveContext,
                triggeredResult => result?.AddTriggeredSkillResult(triggeredResult)
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ApplyBattleTerrainEffectAfterCheck
            && action.PayloadDefinition is ApplyBattleTerrainEffectAfterCheckActionPayloadDefinition terrainPayload
        )
        {
            _areaActionResolver.ResolveApplyBattleTerrainEffectAfterCheckAction(
                binding,
                reaction,
                action,
                terrainPayload,
                context,
                context.BattleState ?? _runtime?.GetState(),
                result
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ApplyEdgeFeature
            && action.PayloadDefinition is ApplyEdgeFeatureActionPayloadDefinition edgePayload
        )
        {
            _areaActionResolver.ResolveApplyEdgeFeatureAction(
                activeBinding,
                binding,
                reaction,
                action,
                edgePayload,
                context,
                context.BattleState ?? _runtime?.GetState()
            );
        }
    }

    private void HandleOnKillAction(
        in EquipmentReactionActionInvocation invocation,
        BattleEquipmentAbilityOnKillContext context,
        BattleEquipmentAbilityOnKillResult result
    )
    {
        if (
            TryExecuteSharedReactionAction(
                invocation, ReactionActionPhaseKind.OnKill, context.SourceUnit, context.DefeatedUnit,
                context.BattleState, out SharedReactionActionResult sharedAction
            )
        )
        {
            if (sharedAction.ChangedUnit != null)
                context.Batch?.AddChangedUnitId(sharedAction.ChangedUnit.unit_id);
            return;
        }

        ActiveEquipmentAbilityBinding activeBinding = invocation.ActiveBinding;
        EquipmentAbilityBindingDefinition binding = invocation.Binding;
        EquipmentAbilityActionDefinition action = invocation.Action;
        if (
            action.Kind == EquipmentAbilityActionKind.LootQuantityMultiplier
            && action.PayloadDefinition is LootQuantityMultiplierActionPayloadDefinition lootPayload
        )
        {
            result.AddLootMultiplier(
                new BattleEquipmentAbilityLootQuantityMultiplierResult
                {
                    BindingId = binding.BindingId,
                    ActionId = action.ActionId,
                    Payload = lootPayload,
                }
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ApplyStatus
            && action.PayloadDefinition is ApplyStatusActionPayloadDefinition statusPayload
        )
        {
            BattleState killState = context.BattleState ?? _runtime?.GetState();
            BattleEventBatch killRerollBatch =
                context.BattleState != null && !ReferenceEquals(context.BattleState, _runtime?.GetState())
                    ? null
                    : _runtime?.GetAttackActionCoordinator()?.CurrentRootBatch;
            _statusActionResolver.ResolveApplyStatusAction(
                activeBinding.Source, binding, action, statusPayload, context, result,
                killState, killState,
                killRerollBatch
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ScheduleAreaEffect
            && action.PayloadDefinition is ScheduleAreaEffectActionPayloadDefinition areaPayload
        )
        {
            _areaActionResolver.ResolveScheduleAreaEffectAction(binding, action, areaPayload, context);
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.SummonUnits
            && action.PayloadDefinition is SummonUnitsActionPayloadDefinition summonPayload
        )
        {
            _summonResolver.ResolveSummonUnitsAction(
                context?.BattleState ?? _runtime?.GetState(),
                activeBinding,
                binding,
                action,
                summonPayload,
                context,
                result
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ImmediateWeaponAttack
            && action.PayloadDefinition is ImmediateWeaponAttackActionPayloadDefinition attackPayload
        )
        {
            ResolveImmediateWeaponAttackAction(
                activeBinding,
                binding,
                action,
                attackPayload,
                context,
                result
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.TriggerSkill
            && action.PayloadDefinition is TriggerSkillActionPayloadDefinition triggerSkillPayload
        )
        {
            _skillTriggerActionResolver.ResolveTriggerSkillAction(
                binding,
                action,
                triggerSkillPayload,
                context.SourceUnit,
                context.DefeatedUnit,
                context.BattleState ?? _runtime?.GetState(),
                context.Batch,
                context.SaveContext,
                triggeredResult => result?.AddTriggeredSkillResult(triggeredResult)
            );
        }
    }

    /// <summary>
    /// Returns whether the action changed battle state. In preview, conditional
    /// actions only report their probability and unsupported kinds their reason.
    /// </summary>
    private bool HandleFinalizedDamageAction(
        in EquipmentReactionActionInvocation invocation,
        BattleEquipmentAbilityDamageAppliedContext context,
        EquipmentAbilityFactContext factContext
    )
    {
        ActiveEquipmentAbilityBinding activeBinding = invocation.ActiveBinding;
        EquipmentAbilityBindingDefinition binding = invocation.Binding;
        EquipmentAbilityActionDefinition action = invocation.Action;
        int actionPreviewProbabilityBasisPoints = invocation.ProbabilityBasisPoints;
        if (context.IsPreview && action.Kind == EquipmentAbilityActionKind.ApplyStatus
            && action.PayloadDefinition is ApplyStatusActionPayloadDefinition previewStatus)
        {
            foreach (BattleUnitState actionTarget in ResolveApplyStatusTargets(previewStatus.TargetSelector,
                context.SourceUnit, context.TargetUnit, context.BattleState))
                context.PreviewActionSink?.Invoke(_statusActionResolver.PreviewApplyStatusAction(
                    activeBinding.Source, binding, action, previewStatus, context.SourceUnit,
                    actionTarget, context.BattleState, context.SaveContext, actionPreviewProbabilityBasisPoints));
            return false;
        }
        if (context.IsPreview && actionPreviewProbabilityBasisPoints < 10000)
        {
            if (
                action.Kind == EquipmentAbilityActionKind.TriggerSkill
                && action.PayloadDefinition
                    is TriggerSkillActionPayloadDefinition conditionalSkillPayload
            )
            {
                context.PreviewActionSink?.Invoke(
                    _skillTriggerActionResolver.PreviewTriggerSkillAction(
                        binding,
                        action,
                        conditionalSkillPayload,
                        context.SourceUnit,
                        context.TargetUnit,
                        context.BattleState,
                        actionPreviewProbabilityBasisPoints
                    )
                );
            }
            else
            {
                bool supportedConditionalAction =
                    action.Kind == EquipmentAbilityActionKind.ApplyStatus
                    || action.Kind == EquipmentAbilityActionKind.HealFromFact
                    || action.Kind == EquipmentAbilityActionKind.Heal
                    || action.Kind == EquipmentAbilityActionKind.ConsumeStatusStacks
                    || action.Kind == EquipmentAbilityActionKind.ClearStatus;
                context.PreviewActionSink?.Invoke(
                    new BattleEquipmentAbilityActionPreviewResult
                    {
                        BindingId = binding.BindingId,
                        ActionId = action.ActionId,
                        ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                        TriggerProbabilityBasisPoints =
                            actionPreviewProbabilityBasisPoints,
                        Guaranteed = false,
                        Applied = false,
                        Conditional = true,
                        Supported = supportedConditionalAction,
                        UnsupportedReason = supportedConditionalAction
                            ? ""
                            : action.Kind == EquipmentAbilityActionKind.ModifyAbilityState
                                ? "finalized_modify_ability_state_preview_not_projected"
                                : "finalized_action_kind_preview_not_supported",
                    }
                );
            }
            return false;
        }

        bool actionApplied = false;
        if (
            TryExecuteSharedReactionAction(
                invocation, ReactionActionPhaseKind.FinalizedDamage, context.SourceUnit, context.TargetUnit,
                context.BattleState, out SharedReactionActionResult sharedAction,
                allowAbilityStateMutation: !context.IsPreview || context.IsBranchLocalProjection
            )
        )
        {
            if (sharedAction.UnsupportedAbilityStatePreview)
            {
                context.PreviewActionSink?.Invoke(
                    new BattleEquipmentAbilityActionPreviewResult
                    {
                        BindingId = binding.BindingId,
                        ActionId = action.ActionId,
                        ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                        TriggerProbabilityBasisPoints =
                            actionPreviewProbabilityBasisPoints,
                        Guaranteed = actionPreviewProbabilityBasisPoints >= 10000,
                        Applied = false,
                        Supported = false,
                        UnsupportedReason =
                            "finalized_modify_ability_state_preview_not_projected",
                    }
                );
                return false;
            }
            actionApplied = sharedAction.Applied;
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ApplyStatus
            && action.PayloadDefinition is ApplyStatusActionPayloadDefinition statusPayload
        )
        {
            foreach (
                BattleUnitState actionTarget in ResolveApplyStatusTargets(
                    statusPayload.TargetSelector,
                    context.SourceUnit,
                    context.TargetUnit,
                    context.BattleState
                )
            )
            {
                BattleState finalizedSaveState = context.BattleState ?? _runtime?.GetState();
                BattleEventBatch finalizedRerollBatch =
                    context.IsPreview
                    || context.IsBranchLocalProjection
                    || (context.BattleState != null && !ReferenceEquals(context.BattleState, _runtime?.GetState()))
                        ? null
                        : _runtime?.GetAttackActionCoordinator()?.CurrentRootBatch;
                _statusActionResolver.ResolveApplyStatusAction(
                    activeBinding.Source,
                    binding,
                    action,
                    statusPayload,
                    context.SourceUnit,
                    actionTarget,
                    context.SaveContext,
                    null,
                    finalizedSaveState,
                    finalizedRerollBatch
                );
                actionApplied = true;
            }
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.TriggerSkill
            && action.PayloadDefinition
                is TriggerSkillActionPayloadDefinition triggerSkillPayload
        )
        {
            if (context.IsPreview)
            {
                context.PreviewActionSink?.Invoke(
                    _skillTriggerActionResolver.PreviewTriggerSkillAction(
                        binding,
                        action,
                        triggerSkillPayload,
                        context.SourceUnit,
                        context.TargetUnit,
                        context.BattleState,
                        actionPreviewProbabilityBasisPoints
                    )
                );
                return false;
            }
            actionApplied = _skillTriggerActionResolver.ResolveTriggerSkillAction(
                binding,
                action,
                triggerSkillPayload,
                context.SourceUnit,
                context.TargetUnit,
                context.BattleState ?? _runtime?.GetState(),
                context.Batch,
                context.SaveContext,
                addResult: null
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.HealFromFact
            && action.PayloadDefinition is HealFromFactActionPayloadDefinition healFromFactPayload
        )
        {
            BattleUnitState changedUnit = _directEffectActionResolver.ResolveHealFromFactAction(
                activeBinding,
                binding,
                healFromFactPayload,
                context.SourceUnit,
                context.TargetUnit,
                context.BattleState,
                factContext,
                context.BattleState ?? _runtime?.GetState()
            );
            actionApplied = changedUnit != null;
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.Heal
            && action.PayloadDefinition is HealActionPayloadDefinition healPayload
        )
        {
            BattleUnitState changedUnit = context.IsPreview
                ? _directEffectActionResolver.ResolveExpectedHealAction(
                    activeBinding,
                    binding,
                    healPayload,
                    context.SourceUnit,
                    context.TargetUnit,
                    context.BattleState,
                    context.BattleState ?? _runtime?.GetState()
                )
                : _directEffectActionResolver.ResolveHealAction(
                    activeBinding,
                    binding,
                    healPayload,
                    context.SourceUnit,
                    context.TargetUnit,
                    context.BattleState,
                    context.BattleState ?? _runtime?.GetState()
                );
            actionApplied = changedUnit != null;
        }
        if (context.IsPreview)
        {
            context.PreviewActionSink?.Invoke(
                new BattleEquipmentAbilityActionPreviewResult
                {
                    BindingId = binding.BindingId,
                    ActionId = action.ActionId,
                    ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                    TriggerProbabilityBasisPoints =
                        actionPreviewProbabilityBasisPoints,
                    Guaranteed = actionPreviewProbabilityBasisPoints >= 10000,
                    Applied = actionApplied,
                    Supported = true,
                }
            );
        }
        return actionApplied;
    }

    /// <summary>
    /// Returns whether the action changed battle state; changed units are written to
    /// the caller batch. Preview reports each action as guaranteed.
    /// </summary>
    private bool HandleGrantedSkillAction(
        in EquipmentReactionActionInvocation invocation,
        BattleEquipmentAbilityGrantedSkillUsedContext context,
        EquipmentAbilityFactContext factContext
    )
    {
        ActiveEquipmentAbilityBinding activeBinding = invocation.ActiveBinding;
        EquipmentAbilityBindingDefinition binding = invocation.Binding;
        EquipmentAbilityActionDefinition action = invocation.Action;
        BattleState battleState = context.BattleState ?? _runtime?.GetState();
        bool actionApplied = false;
        if (
            TryExecuteSharedReactionAction(
                invocation, ReactionActionPhaseKind.GrantedSkill, context.SourceUnit, context.TargetUnit,
                battleState, out SharedReactionActionResult sharedAction
            )
        )
        {
            actionApplied = sharedAction.Applied;
            if (sharedAction.ChangedUnit != null)
                context.Batch?.AddChangedUnitId(sharedAction.ChangedUnit.unit_id);
            if (sharedAction.ConsumedUnitIds != null)
                foreach (StringName consumedUnitId in sharedAction.ConsumedUnitIds)
                    context.Batch?.AddChangedUnitId(consumedUnitId);
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.MarkTarget
            && action.PayloadDefinition is MarkTargetActionPayloadDefinition markPayload
        )
        {
            actionApplied = _targetMarkResolver.ResolveMarkTargetAction(
                    activeBinding,
                    binding,
                    action,
                    markPayload,
                    context.SourceUnit,
                    context.TargetUnit,
                    battleState,
                    context.Batch
                );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.CommandSummonedUnits
            && action.PayloadDefinition is CommandSummonedUnitsActionPayloadDefinition commandPayload
        )
        {
            actionApplied = _summonResolver.ResolveCommandSummonedUnitsAction(
                battleState,
                activeBinding,
                binding,
                commandPayload,
                context
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.SummonUnits
            && action.PayloadDefinition is SummonUnitsActionPayloadDefinition summonPayload
        )
        {
            actionApplied = _summonResolver.ResolveSummonUnitsAction(
                    battleState,
                    activeBinding,
                    binding,
                    action,
                    summonPayload,
                    context
                );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ConsumeSummonedUnits
            && action.PayloadDefinition is ConsumeSummonedUnitsActionPayloadDefinition consumePayload
        )
        {
            actionApplied = _summonResolver.ResolveConsumeSummonedUnitsAction(
                    battleState,
                    activeBinding,
                    binding,
                    consumePayload,
                    context
                );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.DealDamage
            && action.PayloadDefinition is DealDamageActionPayloadDefinition dealDamagePayload
        )
        {
            if (context.IsPreview)
            {
                context.PreviewActionSink?.Invoke(
                    new BattleEquipmentAbilityActionPreviewResult
                    {
                        BindingId = binding.BindingId,
                        ActionId = action.ActionId,
                        ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                        TriggerProbabilityBasisPoints = 10000,
                        Guaranteed = true,
                        Applied = false,
                        Supported = false,
                        UnsupportedReason =
                            "granted_skill_deal_damage_requires_effect_preview",
                    }
                );
                return false;
            }
            BattleUnitState changedUnit = _directEffectActionResolver.ResolveDealDamageAction(
                activeBinding,
                binding,
                dealDamagePayload,
                context.SourceUnit,
                context.TargetUnit,
                battleState,
                battleState ?? _runtime?.GetState()
            );
            if (changedUnit != null)
            {
                context.Batch?.AddChangedUnitId(changedUnit.unit_id);
                actionApplied = true;
            }
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.Heal
            && action.PayloadDefinition is HealActionPayloadDefinition healPayload
        )
        {
            BattleUnitState changedUnit = context.IsPreview
                ? _directEffectActionResolver.ResolveExpectedHealAction(
                    activeBinding,
                    binding,
                    healPayload,
                    context.SourceUnit,
                    context.TargetUnit,
                    battleState,
                    battleState ?? _runtime?.GetState()
                )
                : _directEffectActionResolver.ResolveHealAction(
                    activeBinding,
                    binding,
                    healPayload,
                    context.SourceUnit,
                    context.TargetUnit,
                    battleState,
                    battleState ?? _runtime?.GetState()
                );
            if (changedUnit != null)
            {
                context.Batch?.AddChangedUnitId(changedUnit.unit_id);
                actionApplied = true;
            }
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.HealFromFact
            && action.PayloadDefinition is HealFromFactActionPayloadDefinition healFromFactPayload
        )
        {
            if (context.IsPreview)
            {
                if (!context.PreviewSkillOutcomeSupported)
                {
                    context.PreviewActionSink?.Invoke(
                        new BattleEquipmentAbilityActionPreviewResult
                        {
                            BindingId = binding.BindingId,
                            ActionId = action.ActionId,
                            ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                            TriggerProbabilityBasisPoints = 10000,
                            Guaranteed = true,
                            Applied = false,
                            Supported = false,
                            UnsupportedReason =
                                context.PreviewSkillOutcomeUnsupportedReason,
                        }
                    );
                    return false;
                }
                if (!context.IsDetachedPreview)
                {
                    context.PreviewActionSink?.Invoke(
                        new BattleEquipmentAbilityActionPreviewResult
                        {
                            BindingId = binding.BindingId,
                            ActionId = action.ActionId,
                            ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                            TriggerProbabilityBasisPoints = 10000,
                            Guaranteed = true,
                            Applied = false,
                            Supported = false,
                            UnsupportedReason =
                                "granted_skill_heal_from_fact_requires_detached_preview",
                        }
                    );
                    return false;
                }
                BattleUnitState previewTarget = ResolveEquipmentActionTarget(
                    healFromFactPayload.TargetSelector,
                    context.SourceUnit,
                    context.TargetUnit,
                    activeBinding,
                    binding,
                    "",
                    "",
                    battleState
                );
                int hpBefore = previewTarget?.GetCurrentHp() ?? 0;
                BattleUnitState changedPreviewUnit =
                    _directEffectActionResolver.ResolveHealFromFactAction(
                        activeBinding,
                        binding,
                        healFromFactPayload,
                        context.SourceUnit,
                        context.TargetUnit,
                        battleState,
                        factContext,
                        battleState ?? _runtime?.GetState()
                    );
                int healed = changedPreviewUnit == null
                    ? 0
                    : System.Math.Max(changedPreviewUnit.GetCurrentHp() - hpBefore, 0);
                context.PreviewActionSink?.Invoke(
                    new BattleEquipmentAbilityActionPreviewResult
                    {
                        BindingId = binding.BindingId,
                        ActionId = action.ActionId,
                        ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                        TriggerProbabilityBasisPoints = 10000,
                        Guaranteed = true,
                        Applied = healed > 0,
                        Supported = true,
                        HealingGrants = healed > 0
                            ? new[]
                            {
                                new BattleEquipmentHealingGrantPreview(
                                    changedPreviewUnit.unit_id,
                                    healed,
                                    healed
                                ),
                            }
                            : System.Array.Empty<BattleEquipmentHealingGrantPreview>(),
                    }
                );
                return healed > 0;
            }
            BattleUnitState changedUnit = _directEffectActionResolver.ResolveHealFromFactAction(
                activeBinding,
                binding,
                healFromFactPayload,
                context.SourceUnit,
                context.TargetUnit,
                battleState,
                factContext,
                battleState ?? _runtime?.GetState()
            );
            if (changedUnit != null)
            {
                context.Batch?.AddChangedUnitId(changedUnit.unit_id);
                actionApplied = true;
            }
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.ApplyStatus
            && action.PayloadDefinition is ApplyStatusActionPayloadDefinition statusPayload
        )
        {
            foreach (
                BattleUnitState actionTarget in ResolveApplyStatusTargets(
                    statusPayload.TargetSelector,
                    context.SourceUnit,
                    context.TargetUnit,
                    battleState
                )
            )
            {
                BattleEventBatch grantedRerollBatch =
                    context.IsPreview
                    || context.IsDetachedPreview
                    || (battleState != null && !ReferenceEquals(battleState, _runtime?.GetState()))
                        ? null
                        : _runtime?.GetAttackActionCoordinator()?.CurrentRootBatch;
                _statusActionResolver.ResolveApplyStatusAction(
                    activeBinding.Source,
                    binding,
                    action,
                    statusPayload,
                    context.SourceUnit,
                    actionTarget,
                    BattleSaveContext.Empty,
                    null,
                    battleState,
                    grantedRerollBatch
                );
                context.Batch?.AddChangedUnitId(actionTarget?.unit_id ?? "");
                actionApplied = true;
            }
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.CoordinatedWeaponAttacks
            && action.PayloadDefinition
                is CoordinatedWeaponAttacksActionPayloadDefinition coordinatedPayload
        )
        {
            return ResolveCoordinatedWeaponAttacksAction(
                activeBinding,
                binding,
                action,
                coordinatedPayload,
                context
            );
        }
        else if (
            action.Kind == EquipmentAbilityActionKind.PrepareCommandSupport
            && action.PayloadDefinition
                is PrepareCommandSupportActionPayloadDefinition preparePayload
        )
        {
            return ResolvePrepareCommandSupportAction(
                activeBinding,
                binding,
                action,
                preparePayload,
                context
            );
        }
        else if (action.Kind == EquipmentAbilityActionKind.PrepareTargetedMovement
            && action.PayloadDefinition is PrepareTargetedMovementActionPayloadDefinition movementPayload)
        {
            return ResolvePrepareTargetedMovementAction(activeBinding, binding, action, movementPayload, context);
        }
        if (context.IsPreview)
        {
            context.PreviewActionSink?.Invoke(
                new BattleEquipmentAbilityActionPreviewResult
                {
                    BindingId = binding.BindingId,
                    ActionId = action.ActionId,
                    ActionKind = EquipmentAbilityKindWire.ToWireId(action.Kind),
                    TriggerProbabilityBasisPoints = 10000,
                    Guaranteed = true,
                    Applied = actionApplied,
                    Supported = true,
                }
            );
        }
        return actionApplied;
    }
}
