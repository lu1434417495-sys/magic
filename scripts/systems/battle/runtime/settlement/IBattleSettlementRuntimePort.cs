using System.Collections.Generic;
using Godot;

internal interface IBattleSettlementRuntimePort
{
    void AssertRuntimeAvailable();
    BattleState GetState();
    BattleMetricsState GetBattleMetrics();
    void SetBattleMetrics(BattleMetricsState metrics);
    BattleEffectOrigin GetCurrentEffectOriginForReporting();
    BattleRatingSystem GetBattleRatingSystem();
    BattleMetricsCollector GetMetricsCollector();
    Dictionary<StringName, BattleRatingMemberStats> GetBattleRatingStatsTyped();
    List<PendingCharacterReward> GetPendingPostBattleCharacterRewards();
    IBattleRatingCharacterGateway GetCharacterGatewayTyped();
}
