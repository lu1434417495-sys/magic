using System.Collections.Generic;
using Godot;

public sealed partial class GameRuntimeFacade : IGameRuntimeRewardFlowPort
{
    RuntimeModalKind IGameRuntimeRewardFlowPort.GetActiveModalKind() => _active_modal_kind;

    void IGameRuntimeRewardFlowPort.SetActiveModalKind(RuntimeModalKind modalKind) =>
        SetRuntimeActiveModalKind(modalKind);

    bool IGameRuntimeRewardFlowPort.IsBattleActive() => IsBattleActive();

    void IGameRuntimeRewardFlowPort.UpdateStatus(string message) =>
        UpdateStatus(message, WorldNotificationKind.Reward);

    void IGameRuntimeRewardFlowPort.CloseDismissibleModal(RuntimeModalKind modalKind)
    {
        switch (modalKind)
        {
            case RuntimeModalKind.Settlement:
                CloseSettlementModal();
                break;
            case RuntimeModalKind.ContractBoard:
                CloseContractBoardModal();
                break;
            case RuntimeModalKind.BountyBoard:
                CloseBountyBoardModal();
                break;
            case RuntimeModalKind.NpcQuestOffer:
                CloseNpcQuestOfferModal();
                break;
            case RuntimeModalKind.Shop:
                CloseShopModal();
                break;
            case RuntimeModalKind.Forge:
                CloseForgeModal();
                break;
            case RuntimeModalKind.Stagecoach:
                CloseStagecoachModal();
                break;
            case RuntimeModalKind.Party:
                ClosePartyManagementModal();
                break;
            case RuntimeModalKind.QuestJournal:
                SetRuntimeActiveModalKind(RuntimeModalKind.None);
                UpdateStatusInternal(
                    "已收起任务日志，返回大地图。",
                    WorldNotificationKind.Info,
                    enqueueToast: false
                );
                break;
            case RuntimeModalKind.Warehouse:
                ClosePartyWarehouseModal();
                break;
            case RuntimeModalKind.SubmapConfirm:
                CommandCancelSubmapEntryTyped();
                break;
        }
    }

    void IGameRuntimeRewardFlowPort.ClearActiveCharacterInfoContext() =>
        ClearActiveCharacterInfoContext();

    GameRuntimePromotionPromptContext IGameRuntimeRewardFlowPort.GetCurrentPromotionPrompt() =>
        !_pending_promotion_prompt.IsEmpty
            ? _pending_promotion_prompt
            : _pending_world_promotion_prompt;

    GameRuntimePromotionPromptContext
        IGameRuntimeRewardFlowPort.GetPendingBattlePromotionPrompt() =>
        _pending_promotion_prompt;

    GameRuntimePromotionPromptContext
        IGameRuntimeRewardFlowPort.GetPendingWorldPromotionPrompt() =>
        _pending_world_promotion_prompt;

    void IGameRuntimeRewardFlowPort.SetPendingWorldPromotionPrompt(
        GameRuntimePromotionPromptContext prompt
    ) => SetPendingWorldPromotionPromptState(prompt);

    void IGameRuntimeRewardFlowPort.ClearPendingBattlePromotionPrompt() =>
        ClearPendingPromotionPrompt();

    void IGameRuntimeRewardFlowPort.DeferBattlePromotionChoice() =>
        _battle_runtime?.DeferPromotion();

    void IGameRuntimeRewardFlowPort.ClearPendingWorldPromotionPrompt() =>
        ClearPendingWorldPromotionPromptState();

    GameRuntimePromotionPromptContext IGameRuntimeRewardFlowPort.BuildPromotionPrompt(
        CharacterProgressionDelta delta,
        string selectionHint
    ) => _battle_session_facade.BuildPromotionPrompt(delta, selectionHint);

    BattleEventBatch IGameRuntimeRewardFlowPort.SubmitBattlePromotionChoice(
        StringName memberId,
        StringName professionId,
        PromotionCommitRequest selection
    ) => SubmitBattlePromotionChoice(memberId, professionId, selection);

    void IGameRuntimeRewardFlowPort.ApplyBattleBatch(BattleEventBatch batch) =>
        ApplyBattleBatch(batch);

    CharacterProgressionDelta IGameRuntimeRewardFlowPort.PromoteProfession(
        StringName memberId,
        StringName professionId,
        PromotionCommitRequest selection
    ) => PromoteProfession(memberId, professionId, selection);

    void IGameRuntimeRewardFlowPort.SyncPartyStateFromCharacterManagement() =>
        SyncPartyStateFromCharacterManagement();

    Error IGameRuntimeRewardFlowPort.PersistPartyState() => (Error)PersistPartyState();

    RuntimeTransactionRollbackState IGameRuntimeRewardFlowPort.CaptureRewardRollbackState() =>
        RuntimeTransactionRollbackState.Capture(
            this,
            new RuntimeTransaction().MarkPartyChanged()
        );

    void IGameRuntimeRewardFlowPort.RollbackRewardState(
        RuntimeTransactionRollbackState rollbackState
    ) =>
        new RuntimeTransaction()
            .MarkPartyChanged()
            .Rollback(this, rollbackState);

    string IGameRuntimeRewardFlowPort.GetMemberDisplayName(StringName memberId) =>
        GetMemberDisplayName(memberId);

    PendingCharacterReward IGameRuntimeRewardFlowPort.GetActiveReward() => _active_reward;

    bool IGameRuntimeRewardFlowPort.HasPendingBattleLoot() =>
        _party_state?.HasPendingBattleLoot ?? false;

    PendingCharacterReward IGameRuntimeRewardFlowPort.GetNextPendingReward() =>
        _party_state?.GetNextPendingCharacterReward();

    void IGameRuntimeRewardFlowPort.SetActiveReward(PendingCharacterReward reward) =>
        _active_reward = reward;

    void IGameRuntimeRewardFlowPort.ClearActiveReward() => _active_reward = null;

    CharacterProgressionDelta IGameRuntimeRewardFlowPort.ApplyPendingCharacterReward(
        PendingCharacterReward reward
    ) => ApplyPendingCharacterRewardToParty(reward);

    void IGameRuntimeRewardFlowPort.EnqueueCharacterRewards(
        IEnumerable<PendingCharacterReward> rewards
    ) => EnqueueCharacterRewardsTyped(rewards);
}
