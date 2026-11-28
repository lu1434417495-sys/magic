using System;
using System.Collections.Generic;
using Godot;

// Shared reaction runner: binding/reaction enumeration, the per-chain gate sequence and
// outcome-table selection. Each chain supplies a phase adapter that dispatches action
// kinds to the existing resolvers. Gate order and consume/commit points follow the
// gate-sequence contract (P2) in
// docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md.
internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    /// <summary>Gate sequence of one reaction chain.</summary>
    private enum EquipmentReactionGatePolicy
    {
        /// <summary>
        /// on_hit, on_attack_hit, on_hit_received and unit-enter-radius. Reaction:
        /// condition → RollGate with the event's forced value, recorded. The outcome
        /// table is drawn before the first action. Action: once_scope consume (skipped
        /// for kinds whose executor consumes it) → cooldown check → condition →
        /// RollGate → cooldown commit (apply_edge_feature commits after placement).
        /// </summary>
        Hit,
        /// <summary>
        /// AttackCheck, TurnEnd and OnKill. Reaction: condition → RollGate (forced 0);
        /// no outcome table. Action: cooldown check → condition → RollGate (forced 0) →
        /// cooldown commit.
        /// </summary>
        Checked,
        /// <summary>
        /// Damage applied / taken finalized. Reaction: raw-only filter → condition →
        /// RollGate, or its success probability in preview. Action: cooldown check →
        /// raw-only filter → condition → RollGate or combined probability → cooldown
        /// commit outside preview.
        /// </summary>
        FinalizedDamage,
        /// <summary>
        /// Granted skill used. Reaction: condition only. Action: cooldown check →
        /// condition → cooldown commit outside preview; no RollGate, outcome table or
        /// once_scope.
        /// </summary>
        GrantedSkill,
    }

    /// <summary>One reaction event: roles, captured facts and gate inputs.</summary>
    private readonly struct EquipmentReactionEvent
    {
        internal EquipmentAbilityTriggerKind Trigger { get; init; }
        internal EquipmentAbilityTimingKind Timing { get; init; }
        internal EquipmentReactionGatePolicy GatePolicy { get; init; }

        /// <summary>Ability owner whose bindings react; it holds the cooldown and once_scope ledgers.</summary>
        internal BattleUnitState Owner { get; init; }
        internal BattleUnitState EventTarget { get; init; }
        internal EquipmentAbilityFactContext Facts { get; init; }

        /// <summary>Hit: explicit forced gate value (0 = none) and the sink that records rolls.</summary>
        internal int ForcedRollValue { get; init; }
        internal BattleEquipmentAbilityAfterHitResult RollRecord { get; init; }

        /// <summary>FinalizedDamage and GrantedSkill: preview never commits cooldown.</summary>
        internal bool IsPreview { get; init; }

        /// <summary>FinalizedDamage: the event dealt raw damage but no HP damage.</summary>
        internal bool RawDamageOnly { get; init; }

        internal int CooldownTu => Math.Max(Facts.CurrentTu, 0);
    }

    /// <summary>An action whose gates passed, handed to the chain's phase adapter.</summary>
    private readonly struct EquipmentReactionActionInvocation
    {
        internal ActiveEquipmentAbilityBinding ActiveBinding { get; init; }
        internal EquipmentAbilityReactionDefinition Reaction { get; init; }
        internal EquipmentAbilityActionDefinition Action { get; init; }

        /// <summary>FinalizedDamage preview: chance that the reaction and action gates pass; otherwise 10000.</summary>
        internal int ProbabilityBasisPoints { get; init; }

        internal EquipmentAbilityBindingDefinition Binding => ActiveBinding.Binding;
    }

    /// <summary>Chain-specific reaction filter and action-kind dispatch.</summary>
    private interface IEquipmentReactionPhase
    {
        /// <summary>Extra reaction filter after trigger/timing and before the condition.</summary>
        bool AcceptsReaction(EquipmentAbilityReactionDefinition reaction);

        void HandleAction(in EquipmentReactionActionInvocation invocation);
    }

    /// <summary>Runs the reactions of every active binding on the event owner; returns accepted reactions.</summary>
    private int RunReactions<TPhase>(in EquipmentReactionEvent reactionEvent, ref TPhase phase)
        where TPhase : struct, IEquipmentReactionPhase
    {
        int accepted = 0;
        foreach (ActiveEquipmentAbilityBinding activeBinding in QueryActiveBindings(
            reactionEvent.Owner, trigger: reactionEvent.Trigger))
            accepted += RunBindingReactions(activeBinding, reactionEvent, ref phase);
        return accepted;
    }

    /// <summary>Runs one binding's reactions in authored order; returns accepted reactions.</summary>
    private int RunBindingReactions<TPhase>(
        ActiveEquipmentAbilityBinding activeBinding,
        in EquipmentReactionEvent reactionEvent,
        ref TPhase phase
    )
        where TPhase : struct, IEquipmentReactionPhase
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        if (binding?.Reactions == null)
            return 0;
        int accepted = 0;
        foreach (EquipmentAbilityReactionDefinition reaction in binding.Reactions)
        {
            if (
                reaction == null
                || reaction.Trigger != reactionEvent.Trigger
                || reaction.Timing != reactionEvent.Timing
                || !phase.AcceptsReaction(reaction)
                || !ReactionGatesPass(
                    activeBinding,
                    reaction,
                    reactionEvent,
                    out int reactionProbabilityBasisPoints,
                    out bool reactionReferencesRawDamage
                )
            )
            {
                continue;
            }
            if (reaction.OnceScope == "root_command"
                && !(reactionEvent.Facts.Events.AttackAction?.RootDamageState?.TryConsumeReaction(
                    activeBinding.Source?.SourceEquipmentInstanceId ?? "", binding.BindingId,
                    reaction.ReactionId) ?? false))
                continue;
            accepted++;
            RunReactionActions(
                activeBinding,
                reaction,
                reactionEvent,
                reactionProbabilityBasisPoints,
                reactionReferencesRawDamage,
                ref phase
            );
        }
        return accepted;
    }

    private bool ReactionGatesPass(
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityReactionDefinition reaction,
        in EquipmentReactionEvent reactionEvent,
        out int probabilityBasisPoints,
        out bool referencesRawDamage
    )
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        probabilityBasisPoints = 10000;
        referencesRawDamage = false;
        switch (reactionEvent.GatePolicy)
        {
            case EquipmentReactionGatePolicy.Hit:
                return ConditionPasses(reaction.ConditionGroup, activeBinding, reactionEvent)
                    && RollGatePasses(
                        reaction.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        "",
                        reactionEvent.ForcedRollValue,
                        reactionEvent.RollRecord
                    );
            case EquipmentReactionGatePolicy.Checked:
                return ConditionPasses(reaction.ConditionGroup, activeBinding, reactionEvent)
                    && RollGatePasses(
                        reaction.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        "",
                        forcedRollValue: 0,
                        result: null
                    );
            case EquipmentReactionGatePolicy.FinalizedDamage:
                referencesRawDamage = EquipmentAbilityConditionRules.GroupReferencesFact(
                    reaction.ConditionGroup,
                    EquipmentAbilityFactKind.RawDamage
                );
                if (
                    reactionEvent.RawDamageOnly
                    && !referencesRawDamage
                    && !ReactionActionsReferenceFact(
                        reaction,
                        EquipmentAbilityFactKind.RawDamage
                    )
                )
                {
                    return false;
                }
                if (!ConditionPasses(reaction.ConditionGroup, activeBinding, reactionEvent))
                    return false;
                if (reactionEvent.IsPreview)
                {
                    probabilityBasisPoints = EstimateRollGateSuccessBasisPoints(reaction.RollGate);
                    return probabilityBasisPoints > 0;
                }
                return RollGatePasses(
                    reaction.RollGate,
                    binding.BindingId,
                    reaction.ReactionId,
                    "",
                    forcedRollValue: 0,
                    result: null
                );
            case EquipmentReactionGatePolicy.GrantedSkill:
                return ConditionPasses(reaction.ConditionGroup, activeBinding, reactionEvent);
            default:
                return false;
        }
    }

    private void RunReactionActions<TPhase>(
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityReactionDefinition reaction,
        in EquipmentReactionEvent reactionEvent,
        int reactionProbabilityBasisPoints,
        bool reactionReferencesRawDamage,
        ref TPhase phase
    )
        where TPhase : struct, IEquipmentReactionPhase
    {
        IReadOnlyList<EquipmentAbilityActionDefinition> actions =
            reactionEvent.GatePolicy == EquipmentReactionGatePolicy.Hit
                ? CollectReactionActions(activeBinding.Binding, reaction, reactionEvent.RollRecord)
                : reaction.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>();
        foreach (EquipmentAbilityActionDefinition action in actions)
        {
            if (
                action == null
                || !ActionGatesPass(
                    activeBinding,
                    reaction,
                    action,
                    reactionEvent,
                    reactionProbabilityBasisPoints,
                    reactionReferencesRawDamage,
                    out int actionProbabilityBasisPoints
                )
            )
            {
                continue;
            }
            phase.HandleAction(
                new EquipmentReactionActionInvocation
                {
                    ActiveBinding = activeBinding,
                    Reaction = reaction,
                    Action = action,
                    ProbabilityBasisPoints = actionProbabilityBasisPoints,
                }
            );
        }
    }

    private bool ActionGatesPass(
        ActiveEquipmentAbilityBinding activeBinding,
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityActionDefinition action,
        in EquipmentReactionEvent reactionEvent,
        int reactionProbabilityBasisPoints,
        bool reactionReferencesRawDamage,
        out int probabilityBasisPoints
    )
    {
        EquipmentAbilityBindingDefinition binding = activeBinding.Binding;
        BattleUnitState owner = reactionEvent.Owner;
        int cooldownTu = reactionEvent.CooldownTu;
        probabilityBasisPoints = 10000;
        switch (reactionEvent.GatePolicy)
        {
            case EquipmentReactionGatePolicy.Hit:
                // once_scope is consumed before the condition, so a failing cooldown,
                // condition or gate still spends this turn's use. add_damage_dice and
                // apply_edge_feature consume it inside their executors.
                if (
                    !ActionConsumesOnceScopeItself(action)
                    && !BattleEquipmentAbilityStateResolver.TryConsumeOnceScope(
                        activeBinding.Source,
                        binding,
                        reaction,
                        action,
                        owner
                    )
                )
                {
                    return false;
                }
                if (
                    !ReactionActionCooldownPasses(activeBinding, binding, reaction, action, owner, cooldownTu)
                    || !ConditionPasses(action.ConditionGroup, activeBinding, reactionEvent)
                    || !RollGatePasses(
                        action.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        action.ActionId,
                        reactionEvent.ForcedRollValue,
                        reactionEvent.RollRecord
                    )
                )
                {
                    return false;
                }
                if (!ActionCommitsCooldownItself(action))
                    CommitReactionActionCooldown(activeBinding, binding, reaction, action, owner, cooldownTu);
                return true;
            case EquipmentReactionGatePolicy.Checked:
                if (
                    !ReactionActionCooldownPasses(activeBinding, binding, reaction, action, owner, cooldownTu)
                    || !ConditionPasses(action.ConditionGroup, activeBinding, reactionEvent)
                    || !RollGatePasses(
                        action.RollGate,
                        binding.BindingId,
                        reaction.ReactionId,
                        action.ActionId,
                        forcedRollValue: 0,
                        result: null
                    )
                )
                {
                    return false;
                }
                CommitReactionActionCooldown(activeBinding, binding, reaction, action, owner, cooldownTu);
                return true;
            case EquipmentReactionGatePolicy.FinalizedDamage:
                if (reactionEvent.IsPreview)
                {
                    probabilityBasisPoints = (int)Math.Clamp(
                        (long)reactionProbabilityBasisPoints
                            * EstimateRollGateSuccessBasisPoints(action.RollGate)
                            / 10000L,
                        0L,
                        10000L
                    );
                }
                if (
                    !ReactionActionCooldownPasses(activeBinding, binding, reaction, action, owner, cooldownTu)
                    || (reactionEvent.RawDamageOnly
                        && !reactionReferencesRawDamage
                        && !EquipmentAbilityConditionRules.GroupReferencesFact(
                            action.ConditionGroup,
                            EquipmentAbilityFactKind.RawDamage
                        ))
                    || !ConditionPasses(action.ConditionGroup, activeBinding, reactionEvent)
                    || (reactionEvent.IsPreview
                        ? probabilityBasisPoints <= 0
                        : !RollGatePasses(
                            action.RollGate,
                            binding.BindingId,
                            reaction.ReactionId,
                            action.ActionId,
                            forcedRollValue: 0,
                            result: null
                        ))
                )
                {
                    return false;
                }
                if (!reactionEvent.IsPreview)
                    CommitReactionActionCooldown(activeBinding, binding, reaction, action, owner, cooldownTu);
                return true;
            case EquipmentReactionGatePolicy.GrantedSkill:
                if (
                    !ReactionActionCooldownPasses(activeBinding, binding, reaction, action, owner, cooldownTu)
                    || !ConditionPasses(action.ConditionGroup, activeBinding, reactionEvent)
                )
                {
                    return false;
                }
                if (!reactionEvent.IsPreview)
                    CommitReactionActionCooldown(activeBinding, binding, reaction, action, owner, cooldownTu);
                return true;
            default:
                return false;
        }
    }

    private bool ConditionPasses(
        EquipmentConditionGroupDefinition group,
        ActiveEquipmentAbilityBinding activeBinding,
        in EquipmentReactionEvent reactionEvent
    ) =>
        _conditionEvaluator.ConditionGroupPasses(
            group,
            reactionEvent.Owner,
            reactionEvent.EventTarget,
            reactionEvent.Facts,
            activeBinding,
            fallbackBattleState: reactionEvent.Facts.BattleState ?? _runtime?.GetState()
        );

    private static bool ActionConsumesOnceScopeItself(EquipmentAbilityActionDefinition action) =>
        action?.Kind is EquipmentAbilityActionKind.AddDamageDice or EquipmentAbilityActionKind.ApplyEdgeFeature;

    /// <summary>
    /// apply_edge_feature re-checks cooldown after its placement checks and commits it
    /// only once the edge is placed; committing here first would block its own placement.
    /// </summary>
    private static bool ActionCommitsCooldownItself(EquipmentAbilityActionDefinition action) =>
        action?.Kind == EquipmentAbilityActionKind.ApplyEdgeFeature;

    private static bool ReactionActionsReferenceFact(
        EquipmentAbilityReactionDefinition reaction,
        EquipmentAbilityFactKind factId
    )
    {
        foreach (
            EquipmentAbilityActionDefinition action
            in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>()
        )
        {
            if (EquipmentAbilityConditionRules.GroupReferencesFact(action?.ConditionGroup, factId))
                return true;
        }
        return false;
    }

    /// <summary>Hit reactions: authored actions, then the outcome entry drawn before any action runs.</summary>
    private IReadOnlyList<EquipmentAbilityActionDefinition> CollectReactionActions(
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        BattleEquipmentAbilityAfterHitResult rollRecord
    )
    {
        var actions = new List<EquipmentAbilityActionDefinition>();
        foreach (EquipmentAbilityActionDefinition action in reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>())
        {
            if (action != null)
                actions.Add(action);
        }
        foreach (EquipmentAbilityActionDefinition action in SelectOutcomeTableActions(binding, reaction, rollRecord))
        {
            if (action != null)
                actions.Add(action);
        }
        return actions;
    }

    private IReadOnlyList<EquipmentAbilityActionDefinition> SelectOutcomeTableActions(
        EquipmentAbilityBindingDefinition binding,
        EquipmentAbilityReactionDefinition reaction,
        BattleEquipmentAbilityAfterHitResult rollRecord
    )
    {
        EquipmentOutcomeTableDefinition table = reaction?.OutcomeTable;
        if (table?.Roll == null || table.Entries == null || table.Entries.Count == 0)
            return Array.Empty<EquipmentAbilityActionDefinition>();
        int rolledValue = ResolveRollGateValue(0, table.Roll);
        EquipmentOutcomeEntryDefinition matchedEntry = null;
        foreach (EquipmentOutcomeEntryDefinition entry in table.Entries)
        {
            if (entry == null)
                continue;
            int minRoll = Math.Min(entry.MinRoll, entry.MaxRoll);
            int maxRoll = Math.Max(entry.MinRoll, entry.MaxRoll);
            if (rolledValue >= minRoll && rolledValue <= maxRoll)
            {
                matchedEntry = entry;
                break;
            }
        }
        rollRecord?.AddRoll(
            new BattleEquipmentAbilityRollResult
            {
                BindingId = binding?.BindingId ?? "",
                ReactionId = reaction?.ReactionId ?? "",
                ActionId = table.TableId,
                RolledValue = rolledValue,
                Compare = "range",
                Threshold = 0,
                Passed = matchedEntry != null,
            }
        );
        return matchedEntry?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>();
    }
}
