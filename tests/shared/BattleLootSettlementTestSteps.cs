using Godot;

// 战后掉落的正式两段流程：先铸造进暂存并整理为待领取批次，再按结算窗口的默认选择确认入库。
// 默认选择按待领取顺序装满剩余空位，未拿取的唯一原实例退回唯一池，其余放弃。
internal static class BattleLootSettlementTestSteps
{
    internal static GameRuntimeBattleLootCommitService.BattleLootCommitResult StageAndConfirmDefault(
        GameRuntimeFacade facade,
        BattleResolutionResult resolutionResult,
        out RuntimeCommandResult confirmResult
    )
    {
        GameRuntimeBattleLootCommitService.BattleLootCommitResult commitResult =
            facade.StageBattleLootForSettlementTyped(resolutionResult);
        confirmResult = null;
        if (!commitResult.Ok)
        {
            facade.TakeStagedBattleLoot();
            return commitResult;
        }
        string stageError = facade.StagePendingBattleLoot(
            "测试战斗",
            BattleOutcomeKind.PlayerSuccess,
            null
        );
        confirmResult = stageError == ""
            ? facade.CommandConfirmBattleLootDefaultTyped()
            : RuntimeCommandResult.Failure(stageError, RuntimeCommandCode.InvalidState);
        return commitResult;
    }
}
