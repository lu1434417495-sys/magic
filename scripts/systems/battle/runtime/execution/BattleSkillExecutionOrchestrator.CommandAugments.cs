using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal interface IBattleCommandAugmentHandler
{
    int Order { get; }

    bool TryBeginPrePolicyExecution(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        BattleAvailableSkillEntry entry,
        BattleEventBatch batch,
        out IDisposable scope
    )
    {
        scope = null;
        return true;
    }

    bool TryBeginPostPolicyExecution(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        BattleSkillResolutionPolicy policy,
        BattleAvailableSkillEntry entry,
        BattleEventBatch batch,
        out IDisposable scope,
        out bool handledCommand
    )
    {
        scope = null;
        handledCommand = false;
        return true;
    }

    IDisposable ResumePendingCast(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        BattlePendingCastState pendingCast,
        BattleEventBatch batch
    ) => null;

    void OnRebindEffects(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effects
    ) { }

    CombatEffectDefinition BeforeUnitAttackEffects(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState attacker,
        SkillDefinition skill,
        AttackCheckInput attackCheck,
        BattleAttackActionContext action
    ) => null;

    AttackEffectResolutionResult AfterUnitAttackEffects(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState attacker,
        BattleUnitState target,
        SkillDefinition skill,
        BattleAttackActionContext action,
        BattleEventBatch batch,
        CombatEffectDefinition preparation,
        AttackEffectResolutionResult result
    ) => result;

    void OnSkillResolutionCompleted(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        bool markCastCompleted,
        bool completeSpell
    ) { }
}

internal sealed class BattleCommandAugmentPipeline
{
    private readonly List<IBattleCommandAugmentHandler> _handlers = new();

    public IReadOnlyList<IBattleCommandAugmentHandler> Handlers => _handlers;

    public BattleCommandAugmentPipeline(IEnumerable<IBattleCommandAugmentHandler> handlers)
    {
        if (handlers != null)
        {
            foreach (IBattleCommandAugmentHandler handler in handlers)
            {
                if (handler != null)
                {
                    _handlers.Add(handler);
                }
            }
        }
        _handlers.Sort((left, right) => left.Order.CompareTo(right.Order));
    }

    public void Register(IBattleCommandAugmentHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handlers.Add(handler);
        _handlers.Sort((left, right) => left.Order.CompareTo(right.Order));
    }

    public bool TryBeginPrePolicyExecution(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        BattleAvailableSkillEntry entry,
        BattleEventBatch batch,
        out IDisposable compositeScope
    )
    {
        var scopes = new List<IDisposable>();
        compositeScope = new CompositeScope(scopes);
        for (int index = 0; index < _handlers.Count; index++)
        {
            if (
                !_handlers[index].TryBeginPrePolicyExecution(
                    orchestrator,
                    activeUnit,
                    command,
                    skillDefinition,
                    entry,
                    batch,
                    out IDisposable scope
                )
            )
            {
                if (scope != null)
                {
                    scopes.Add(scope);
                }
                return false;
            }
            if (scope != null)
            {
                scopes.Add(scope);
            }
        }
        return true;
    }

    public bool TryBeginPostPolicyExecution(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        BattleCommand command,
        SkillDefinition skillDefinition,
        BattleSkillResolutionPolicy policy,
        BattleAvailableSkillEntry entry,
        BattleEventBatch batch,
        out IDisposable compositeScope,
        out bool handledCommand
    )
    {
        var scopes = new List<IDisposable>();
        compositeScope = new CompositeScope(scopes);
        handledCommand = false;
        for (int index = 0; index < _handlers.Count; index++)
        {
            if (
                !_handlers[index].TryBeginPostPolicyExecution(
                    orchestrator,
                    activeUnit,
                    command,
                    skillDefinition,
                    policy,
                    entry,
                    batch,
                    out IDisposable scope,
                    out bool stageHandled
                )
            )
            {
                if (scope != null)
                {
                    scopes.Add(scope);
                }
                return false;
            }
            if (scope != null)
            {
                scopes.Add(scope);
            }
            if (stageHandled)
            {
                handledCommand = true;
                return true;
            }
        }
        return true;
    }

    public IDisposable ResumePendingCast(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        BattlePendingCastState pendingCast,
        BattleEventBatch batch
    )
    {
        var scopes = new List<IDisposable>();
        for (int index = 0; index < _handlers.Count; index++)
        {
            IDisposable scope = _handlers[index].ResumePendingCast(
                orchestrator,
                activeUnit,
                pendingCast,
                batch
            );
            if (scope != null)
            {
                scopes.Add(scope);
            }
        }
        return new CompositeScope(scopes);
    }

    public void OnRebindEffects(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        for (int index = 0; index < _handlers.Count; index++)
        {
            _handlers[index].OnRebindEffects(
                orchestrator,
                activeUnit,
                skillDefinition,
                effects
            );
        }
    }

    public CombatEffectDefinition BeforeUnitAttackEffects(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState attacker,
        SkillDefinition skill,
        AttackCheckInput attackCheck,
        BattleAttackActionContext action
    )
    {
        CombatEffectDefinition preparation = null;
        for (int index = 0; index < _handlers.Count; index++)
        {
            CombatEffectDefinition candidate = _handlers[index].BeforeUnitAttackEffects(
                orchestrator,
                attacker,
                skill,
                attackCheck,
                action
            );
            if (candidate != null)
            {
                preparation = candidate;
            }
        }
        return preparation;
    }

    public AttackEffectResolutionResult AfterUnitAttackEffects(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState attacker,
        BattleUnitState target,
        SkillDefinition skill,
        BattleAttackActionContext action,
        BattleEventBatch batch,
        CombatEffectDefinition preparation,
        AttackEffectResolutionResult result
    )
    {
        AttackEffectResolutionResult current = result;
        for (int index = 0; index < _handlers.Count; index++)
        {
            current = _handlers[index].AfterUnitAttackEffects(
                orchestrator,
                attacker,
                target,
                skill,
                action,
                batch,
                preparation,
                current
            );
        }
        return current;
    }

    public void OnSkillResolutionCompleted(
        BattleSkillExecutionOrchestrator orchestrator,
        BattleUnitState activeUnit,
        bool markCastCompleted,
        bool completeSpell
    )
    {
        for (int index = 0; index < _handlers.Count; index++)
        {
            _handlers[index].OnSkillResolutionCompleted(
                orchestrator,
                activeUnit,
                markCastCompleted,
                completeSpell
            );
        }
    }

    private sealed class CompositeScope : IDisposable
    {
        private List<IDisposable> _scopes;

        public CompositeScope(List<IDisposable> scopes)
        {
            _scopes = scopes;
        }

        public void Dispose()
        {
            List<IDisposable> scopes = _scopes;
            _scopes = null;
            if (scopes == null)
            {
                return;
            }
            for (int index = scopes.Count - 1; index >= 0; index--)
            {
                scopes[index]?.Dispose();
            }
        }
    }
}

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private readonly BattleCommandAugmentPipeline _commandAugmentPipeline =
        CreateDefaultCommandAugmentPipeline();

    internal IReadOnlyList<IBattleCommandAugmentHandler> CommandAugmentHandlers =>
        _commandAugmentPipeline.Handlers;

    internal void RegisterCommandAugmentHandler(IBattleCommandAugmentHandler handler) =>
        _commandAugmentPipeline.Register(handler);

    private static BattleCommandAugmentPipeline CreateDefaultCommandAugmentPipeline() =>
        new(
            new IBattleCommandAugmentHandler[]
            {
                new BattleHuntCommandAugmentHandler(),
                new BattleResourceCommandAugmentHandler(),
                new BattleTemporarySkillCommandAugmentHandler(),
                new BattleEquipmentSpellAndInsightAugmentHandler(),
                new BattleMovementFollowupCommandAugmentHandler(),
                new BattleEquipmentRangedCommandAugmentHandler(),
                new BattleRitualCommandAugmentHandler(),
                new BattleStealthAndAmbushCommandAugmentHandler(),
            }
        );

    private sealed class BattleHuntCommandAugmentHandler : IBattleCommandAugmentHandler
    {
        public int Order => 200;

        public bool TryBeginPrePolicyExecution(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattleCommand command,
            SkillDefinition skillDefinition,
            BattleAvailableSkillEntry entry,
            BattleEventBatch batch,
            out IDisposable scope
        )
        {
            scope = new HuntCommandScope(orchestrator, command);
            return orchestrator.ValidateHuntCost(activeUnit, skillDefinition, batch);
        }

        public IDisposable ResumePendingCast(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattlePendingCastState pendingCast,
            BattleEventBatch batch
        )
        {
            orchestrator.RestoreHuntRoot(pendingCast.CostTransaction);
            return null;
        }
    }

    private sealed class BattleResourceCommandAugmentHandler : IBattleCommandAugmentHandler
    {
        public int Order => 250;

        public bool TryBeginPrePolicyExecution(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattleCommand command,
            SkillDefinition skillDefinition,
            BattleAvailableSkillEntry entry,
            BattleEventBatch batch,
            out IDisposable scope
        )
        {
            var resourceScope = new ResourceCommandScope(
                orchestrator,
                activeUnit,
                command,
                entry
            );
            scope = resourceScope;
            if (!resourceScope.Allowed)
            {
                batch?.AddLogLine(resourceScope.Reason);
                return false;
            }
            return true;
        }
    }

    private sealed class BattleTemporarySkillCommandAugmentHandler
        : IBattleCommandAugmentHandler
    {
        public int Order => 275;

        public bool TryBeginPrePolicyExecution(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattleCommand command,
            SkillDefinition skillDefinition,
            BattleAvailableSkillEntry entry,
            BattleEventBatch batch,
            out IDisposable scope
        )
        {
            scope = new TemporaryCommandScope(orchestrator, activeUnit, entry);
            return true;
        }
    }

    private sealed class BattleEquipmentSpellAndInsightAugmentHandler
        : IBattleCommandAugmentHandler
    {
        public int Order => 300;

        public bool TryBeginPostPolicyExecution(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattleCommand command,
            SkillDefinition skillDefinition,
            BattleSkillResolutionPolicy policy,
            BattleAvailableSkillEntry entry,
            BattleEventBatch batch,
            out IDisposable scope,
            out bool handledCommand
        )
        {
            handledCommand = false;
            scope = orchestrator.BeginEquipmentSpell(
                activeUnit,
                command,
                skillDefinition,
                policy
            );
            if (
                !BattleEquipmentSpellRules.OptionalAvailable(
                    activeUnit.EquipmentSpellCast,
                    activeUnit,
                    orchestrator.RtState()?.GetEnvironmentSnapshot()?.WorldStep ?? -1,
                    orchestrator.RtState()
                )
            )
            {
                batch?.AddLogLine("本次法术强化不可用或每日次数已用尽。");
                return false;
            }
            string optionBlockReason = policy?.OptionErrorMessage ?? "技能或目标无效。";
            if (!string.IsNullOrEmpty(optionBlockReason))
            {
                batch?.AddLogLine(optionBlockReason);
                return false;
            }
            string blockReason = orchestrator._get_skill_command_block_reason(
                activeUnit,
                skillDefinition,
                policy?.CommandCastVariantDefinition
            );
            if (!string.IsNullOrEmpty(blockReason))
            {
                batch?.AddLogLine(blockReason);
                return false;
            }
            return true;
        }

        public IDisposable ResumePendingCast(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattlePendingCastState pendingCast,
            BattleEventBatch batch
        ) =>
            new EquipmentSpellScope(
                activeUnit,
                pendingCast.CostTransaction?.EquipmentSpellCast?.Clone()
            );

        public void OnRebindEffects(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            SkillDefinition skillDefinition,
            IReadOnlyList<CombatEffectDefinition> effects
        )
        {
            BattleEquipmentInsightRules.RebindEffects(
                activeUnit.EquipmentSpellCast,
                skillDefinition,
                effects
            );
        }

        public void OnSkillResolutionCompleted(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            bool markCastCompleted,
            bool completeSpell
        )
        {
            if (markCastCompleted && activeUnit?.EquipmentSpellCast != null)
            {
                activeUnit.EquipmentSpellCast.ResolutionCompleted = true;
            }
            if (completeSpell)
            {
                orchestrator.CompleteEquipmentSpell(activeUnit);
            }
        }
    }

    private sealed class BattleMovementFollowupCommandAugmentHandler
        : IBattleCommandAugmentHandler
    {
        public int Order => 325;

        public bool TryBeginPostPolicyExecution(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattleCommand command,
            SkillDefinition skillDefinition,
            BattleSkillResolutionPolicy policy,
            BattleAvailableSkillEntry entry,
            BattleEventBatch batch,
            out IDisposable scope,
            out bool handledCommand
        )
        {
            scope = null;
            handledCommand = orchestrator.TryHandleMovementFollowupCommand(
                activeUnit,
                command,
                skillDefinition,
                entry,
                batch
            );
            return true;
        }

        public IDisposable ResumePendingCast(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattlePendingCastState pendingCast,
            BattleEventBatch batch
        )
        {
            orchestrator.Runtime.GetAttackActionCoordinator().CurrentRootDamageState
                ?.RegisterMovementAttackPlan(
                    activeUnit.unit_id,
                    pendingCast.CostTransaction?.MovementAttackPlan
                );
            return null;
        }
    }

    private sealed class BattleEquipmentRangedCommandAugmentHandler
        : IBattleCommandAugmentHandler
    {
        public int Order => 350;

        public bool TryBeginPostPolicyExecution(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattleCommand command,
            SkillDefinition skillDefinition,
            BattleSkillResolutionPolicy policy,
            BattleAvailableSkillEntry entry,
            BattleEventBatch batch,
            out IDisposable scope,
            out bool handledCommand
        )
        {
            handledCommand = false;
            EquipmentRangedCommandScope rangedScope = orchestrator.BeginEquipmentRangedCommand(
                activeUnit,
                command,
                skillDefinition,
                policy?.EffectDefinitions,
                batch
            );
            scope = rangedScope;
            if (!rangedScope.Allowed)
            {
                batch?.AddLogLine("本次远程装备强化选择无效或次数已耗尽。");
                return false;
            }
            return true;
        }

        public IDisposable ResumePendingCast(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattlePendingCastState pendingCast,
            BattleEventBatch batch
        ) =>
            orchestrator.ResumeEquipmentRangedCommand(
                activeUnit,
                pendingCast.CostTransaction,
                batch
            );
    }

    private sealed class BattleRitualCommandAugmentHandler : IBattleCommandAugmentHandler
    {
        public int Order => 400;

        public CombatEffectDefinition BeforeUnitAttackEffects(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState attacker,
            SkillDefinition skill,
            AttackCheckInput attackCheck,
            BattleAttackActionContext action
        ) =>
            orchestrator.CommitRitualPreparation(
                attacker,
                skill,
                attackCheck,
                action
            );

        public AttackEffectResolutionResult AfterUnitAttackEffects(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState attacker,
            BattleUnitState target,
            SkillDefinition skill,
            BattleAttackActionContext action,
            BattleEventBatch batch,
            CombatEffectDefinition preparation,
            AttackEffectResolutionResult result
        ) =>
            orchestrator.ResolveRitualAttackRiders(
                attacker,
                target,
                skill,
                action,
                batch,
                preparation,
                result
            );
    }

    private sealed class BattleStealthAndAmbushCommandAugmentHandler
        : IBattleCommandAugmentHandler
    {
        public int Order => 450;

        public IDisposable ResumePendingCast(
            BattleSkillExecutionOrchestrator orchestrator,
            BattleUnitState activeUnit,
            BattlePendingCastState pendingCast,
            BattleEventBatch batch
        )
        {
            orchestrator.Runtime.GetAttackActionCoordinator().CurrentRootDamageState
                ?.RegisterAmbushPlan(
                    activeUnit.unit_id,
                    pendingCast.CostTransaction?.AmbushPlan
                );
            return null;
        }
    }
}
