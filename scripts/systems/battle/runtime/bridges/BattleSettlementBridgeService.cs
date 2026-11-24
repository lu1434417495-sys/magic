using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleSettlementBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleSettlementRuntimePort
{
    void IBattleSettlementRuntimePort.AssertRuntimeAvailable()
    {
        if (_runtime == null)
            throw new InvalidOperationException("Battle settlement runtime port is not bound.");
        _runtime.AssertRuntimeAvailable();
    }

    BattleState IBattleSettlementRuntimePort.GetState() => _runtime?.GetState();

    BattleMetricsState IBattleSettlementRuntimePort.GetBattleMetrics() => _runtime?._battle_metrics;

    void IBattleSettlementRuntimePort.SetBattleMetrics(BattleMetricsState metrics)
    {
        if (_runtime != null)
            _runtime._battle_metrics = metrics;
    }

    BattleEffectOrigin IBattleSettlementRuntimePort.GetCurrentEffectOriginForReporting() =>
        _runtime?.EffectExecutionContext?.CurrentForReporting;

    BattleRatingSystem IBattleSettlementRuntimePort.GetBattleRatingSystem() =>
        _runtime?._battle_rating_system;

    BattleMetricsCollector IBattleSettlementRuntimePort.GetMetricsCollector() =>
        _runtime?._metrics_collector;

    Dictionary<StringName, BattleRatingMemberStats>
        IBattleSettlementRuntimePort.GetBattleRatingStatsTyped() =>
        _runtime?.GetBattleRatingStatsTyped()
        ?? new Dictionary<StringName, BattleRatingMemberStats>();

    List<PendingCharacterReward>
        IBattleSettlementRuntimePort.GetPendingPostBattleCharacterRewards() =>
        _runtime?.GetPendingPostBattleCharacterRewards()
        ?? new List<PendingCharacterReward>();

    IBattleRatingCharacterGateway IBattleSettlementRuntimePort.GetCharacterGatewayTyped() =>
        _runtime?.GetCharacterGatewayTyped();
}
