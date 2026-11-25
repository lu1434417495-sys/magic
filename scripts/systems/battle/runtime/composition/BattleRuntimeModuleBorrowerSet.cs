using System;
using System.Collections.Generic;

internal readonly record struct BattleRuntimeModuleBorrowerTopologySnapshot(
    string Signature,
    int RegisteredCount,
    int BoundCount,
    int ActiveDependencyCount
);

internal abstract class BattleRuntimeModuleBorrower
{
    private WeakReference<BattleRuntimeModule> _runtimeRef;

    protected BattleRuntimeModule _runtime =>
        _runtimeRef != null
        && _runtimeRef.TryGetTarget(out BattleRuntimeModule runtime)
            ? runtime
            : null;

    internal void Setup(BattleRuntimeModule runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        if (IsBoundTo(runtime))
            return;
        _runtimeRef = new WeakReference<BattleRuntimeModule>(runtime);
    }

    internal bool IsBoundTo(BattleRuntimeModule runtime) =>
        runtime != null && ReferenceEquals(_runtime, runtime);

    internal int ActiveDependencyCount => _runtime != null ? 1 : 0;

    internal virtual void DisposeRuntime()
    {
        _runtimeRef = null;
    }
}

internal sealed class BattleRuntimeModuleBorrowerSet
{
    private readonly BattleRuntimeModuleBorrower[] _borrowers;
    private readonly string _topologySignature;

    internal BattleSpawnPlacementBridgeService SpawnPlacementBridge { get; } = new();
    internal BattleUnitFactoryBridgeService UnitFactoryBridge { get; } = new();
    internal BattleShieldBridgeService ShieldBridge { get; } = new();
    internal BattleBarrierBridgeService BarrierBridge { get; } = new();
    internal BattleSettlementBridgeService SettlementBridge { get; } = new();
    internal BattleLootBridgeService LootBridge { get; } = new();
    internal BattleSkillTargetValidationBridgeService SkillTargetValidationBridge { get; } = new();
    internal BattleSkillOutcomeCommitBridgeService SkillOutcomeCommitBridge { get; } = new();
    internal BattleSpecialSkillBridgeService SpecialSkillBridge { get; } = new();
    internal BattleRepeatAttackBridgeService RepeatAttackBridge { get; } = new();
    internal BattleMeteorSwarmBridgeService MeteorSwarmBridge { get; } = new();
    internal BattleChangeEquipmentBridgeService ChangeEquipmentBridge { get; } = new();
    internal BattleEquipmentAbilityBridgeService EquipmentAbilityBridge { get; } = new();
    internal BattleEquipmentRangedBridgeService EquipmentRangedBridge { get; } = new();
    internal BattleSkillExecutionBridgeService SkillExecutionBridge { get; } = new();
    internal BattleMovementBridgeService MovementBridge { get; } = new();
    internal BattleDelayedAreaEffectBridgeService DelayedAreaEffectBridge { get; } = new();
    internal BattleCastingTimeBridgeService CastingTimeBridge { get; } = new();
    internal BattleSkillTurnBridgeService SkillTurnBridge { get; } = new();
    internal BattleContingencyBridgeService ContingencyBridge { get; } = new();
    internal BattleTimelineBridgeService TimelineBridge { get; } = new();
    internal BattleChargeBridgeService ChargeBridge { get; } = new();
    internal BattleSkillPreviewBridgeService SkillPreviewBridge { get; } = new();
    internal BattleGroundEffectBridgeService GroundEffectBridge { get; } = new();
    internal BattleCommandPreviewBridgeService CommandPreviewBridge { get; } = new();
    internal BattleAiPreviewPortBridgeService AiPreviewPortBridge { get; } = new();
    internal BattleAiDecisionBindingBridgeService AiDecisionBindingBridge { get; } = new();
    internal BattleWeaponAttackOutcomeCommitBridgeService
        WeaponAttackOutcomeCommitBridge { get; } = new();
    internal BattleRuntimeCounterattackWeaponAttackDefinitionProvider
        CounterattackWeaponAttackDefinitionProvider { get; } = new();
    internal BattleImmediateWeaponAttackBridgeService
        ImmediateWeaponAttackBridge { get; } = new();
    internal BattleCounterattackBridgeService
        CounterattackBridge { get; } = new();

    internal BattleRuntimeModuleBorrowerSet()
    {
        // Forward order is dependency-first. Teardown runs this list in reverse,
        // so the AI borrower releases its preview/movement dependencies first.
        _borrowers =
        [
            SpawnPlacementBridge,
            UnitFactoryBridge,
            ShieldBridge,
            BarrierBridge,
            SettlementBridge,
            LootBridge,
            SkillTargetValidationBridge,
            SkillOutcomeCommitBridge,
            SpecialSkillBridge,
            RepeatAttackBridge,
            MeteorSwarmBridge,
            ChangeEquipmentBridge,
            EquipmentAbilityBridge,
            EquipmentRangedBridge,
            SkillExecutionBridge,
            MovementBridge,
            DelayedAreaEffectBridge,
            CastingTimeBridge,
            SkillTurnBridge,
            WeaponAttackOutcomeCommitBridge,
            CounterattackWeaponAttackDefinitionProvider,
            ImmediateWeaponAttackBridge,
            CounterattackBridge,
            ContingencyBridge,
            TimelineBridge,
            ChargeBridge,
            SkillPreviewBridge,
            GroundEffectBridge,
            CommandPreviewBridge,
            AiPreviewPortBridge,
            AiDecisionBindingBridge,
        ];
        var typeNames = new string[_borrowers.Length];
        for (int index = 0; index < _borrowers.Length; index++)
            typeNames[index] = _borrowers[index].GetType().Name;
        _topologySignature = string.Join(">", typeNames);
    }

    internal void Setup(BattleRuntimeModule runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        int setupCount = 0;
        try
        {
            for (; setupCount < _borrowers.Length; setupCount++)
                _borrowers[setupCount].Setup(runtime);
        }
        catch
        {
            Exception cleanupFailure = null;
            for (int index = setupCount - 1; index >= 0; index--)
            {
                BattleRuntimeModule.RunTeardownStep(
                    ref cleanupFailure,
                    _borrowers[index].DisposeRuntime
                );
            }
            throw;
        }
    }

    internal void DisposeRuntime(ref Exception accumulatedFailure)
    {
        for (int index = _borrowers.Length - 1; index >= 0; index--)
        {
            BattleRuntimeModule.RunTeardownStep(
                ref accumulatedFailure,
                _borrowers[index].DisposeRuntime
            );
        }
    }

    internal BattleRuntimeModuleBorrowerTopologySnapshot CaptureTopology(
        BattleRuntimeModule runtime
    )
    {
        int boundCount = 0;
        int activeDependencyCount = 0;
        foreach (BattleRuntimeModuleBorrower borrower in _borrowers)
        {
            if (borrower.IsBoundTo(runtime))
                boundCount++;
            activeDependencyCount += borrower.ActiveDependencyCount;
        }
        return new BattleRuntimeModuleBorrowerTopologySnapshot(
            _topologySignature,
            _borrowers.Length,
            boundCount,
            activeDependencyCount
        );
    }
}
