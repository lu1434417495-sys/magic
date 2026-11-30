using System;
using System.Collections.Generic;
using Godot;

internal interface IBattleLifecycleHook
{
    int Order { get; }

    void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state) { }

    void OnReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch
    ) { }

    void OnGrantedSkillUsed(
        BattleRuntimeModule runtime,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    ) { }

    void OnExpireTimedDefenseEffects(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch
    ) { }

    void OnProcessTimedEffects(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch,
        BattleConcealmentService.PositionObservationRefresh positionRefresh
    ) { }

    bool HasActiveTimedAuras(BattleRuntimeModule runtime, BattleState state) => false;

    void OnActivationStartedBeforeReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnActivationStartedAfterReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnActivationAccepted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnActivationEnded(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    ) { }

    void OnSkillCommitted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState actor,
        SkillDefinition skill,
        BattleEventBatch batch
    ) { }

    void OnPositionCommitted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        BattleConcealmentService.PositionObservationRefresh positionRefresh
    ) { }

    void OnUnitDefeatedByRuntimeEffect(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState defeatedUnit,
        BattleUnitState killerUnit
    ) { }

    void OnBeforeDefeatedUnitCleanup(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState defeatedUnit
    ) { }

    void OnUnitDefeated(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        BattleEventBatch batch
    ) { }

    void OnRootCompleted(
        BattleRuntimeModule runtime,
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    ) { }

    void OnRootSettled(
        BattleRuntimeModule runtime,
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    ) { }

    void OnBattleEnding(BattleRuntimeModule runtime, BattleState state) { }
}

internal sealed class BattleLifecycleHookPipeline
{
    private readonly List<IBattleLifecycleHook> _hooks = new();

    public IReadOnlyList<IBattleLifecycleHook> Hooks => _hooks;
    internal bool HasRegisteredHooks { get; private set; }

    public BattleLifecycleHookPipeline(IEnumerable<IBattleLifecycleHook> hooks)
    {
        if (hooks != null)
        {
            foreach (IBattleLifecycleHook hook in hooks)
            {
                if (hook != null)
                {
                    InsertOrdered(hook);
                }
            }
        }
    }

    public void Register(IBattleLifecycleHook hook)
    {
        ArgumentNullException.ThrowIfNull(hook);
        InsertOrdered(hook);
        HasRegisteredHooks = true;
    }

    private void InsertOrdered(IBattleLifecycleHook hook)
    {
        int insertIndex = _hooks.Count;
        while (insertIndex > 0 && _hooks[insertIndex - 1].Order > hook.Order)
        {
            insertIndex--;
        }
        _hooks.Insert(insertIndex, hook);
    }

    public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnBattleInitialized(runtime, state);
        }
    }

    public void OnReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnReconcile(runtime, state, batch);
        }
    }

    public void OnGrantedSkillUsed(
        BattleRuntimeModule runtime,
        BattleEquipmentAbilityGrantedSkillUsedContext context
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnGrantedSkillUsed(runtime, context);
        }
    }

    public void OnExpireTimedDefenseEffects(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnExpireTimedDefenseEffects(runtime, state, batch);
        }
    }

    public void OnProcessTimedEffects(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleEventBatch batch,
        BattleConcealmentService.PositionObservationRefresh positionRefresh
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnProcessTimedEffects(runtime, state, batch, HasRegisteredHooks ? null : positionRefresh);
        }
    }

    public bool HasActiveTimedAuras(BattleRuntimeModule runtime, BattleState state)
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            if (_hooks[index].HasActiveTimedAuras(runtime, state))
            {
                return true;
            }
        }
        return false;
    }

    public void OnActivationStartedBeforeReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnActivationStartedBeforeReconcile(runtime, state, unit);
        }
    }

    public void OnActivationStartedAfterReconcile(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnActivationStartedAfterReconcile(runtime, state, unit);
        }
    }

    public void OnActivationAccepted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnActivationAccepted(runtime, state, unit);
        }
    }

    public void OnActivationEnded(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnActivationEnded(runtime, state, unit);
        }
    }

    public void OnSkillCommitted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState actor,
        SkillDefinition skill,
        BattleEventBatch batch
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnSkillCommitted(runtime, state, actor, skill, batch);
        }
    }

    public void OnPositionCommitted(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        BattleConcealmentService.PositionObservationRefresh positionRefresh
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnPositionCommitted(runtime, state, unit, HasRegisteredHooks ? null : positionRefresh);
        }
    }

    public void OnUnitDefeatedByRuntimeEffect(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState defeatedUnit,
        BattleUnitState killerUnit
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnUnitDefeatedByRuntimeEffect(
                runtime,
                state,
                defeatedUnit,
                killerUnit
            );
        }
    }

    public void OnBeforeDefeatedUnitCleanup(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState defeatedUnit
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnBeforeDefeatedUnitCleanup(runtime, state, defeatedUnit);
        }
    }

    public void OnUnitDefeated(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        BattleEventBatch batch
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnUnitDefeated(runtime, state, unit, batch);
        }
    }

    public void OnRootCompleted(
        BattleRuntimeModule runtime,
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnRootCompleted(runtime, root, batch);
        }
    }

    public void OnRootSettled(
        BattleRuntimeModule runtime,
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    )
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnRootSettled(runtime, root, batch);
        }
    }

    public void OnBattleEnding(BattleRuntimeModule runtime, BattleState state)
    {
        for (int index = 0; index < _hooks.Count; index++)
        {
            _hooks[index].OnBattleEnding(runtime, state);
        }
    }
}
