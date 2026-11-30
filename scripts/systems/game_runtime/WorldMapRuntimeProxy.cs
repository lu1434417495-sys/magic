using System;
using System.Collections.Generic;
using Godot;
using Godot.Collections;

internal sealed class WorldMapRuntimeProxy
{
    private static readonly string RuntimeUnavailableMessage = "运行时尚未初始化。";
    private static readonly IReadOnlyDictionary<StringName, SettlementQuestBadgeKind>
        EmptySettlementQuestBadges = new System.Collections.Generic.Dictionary<
            StringName,
            SettlementQuestBadgeKind
        >();

    private GameRuntimeFacade _runtime;
    private WorldMapSystem _renderTarget;

    public void Setup(GameRuntimeFacade runtime, WorldMapSystem renderTarget = null)
    {
        _runtime = runtime;
        _renderTarget = renderTarget;
    }

    public void Dispose()
    {
        _runtime = null;
        _renderTarget = null;
    }

    public string GetStatusText()
    {
        return _runtime?.GetStatusText() ?? "";
    }

    internal string GetCurrentWorldWeatherSummaryText() =>
        _runtime?.GetCurrentWorldWeatherSummaryText() ?? "当前天气：未知";

    internal ExplorationToolSnapshot GetExplorationToolSnapshot(StringName memberId) =>
        _runtime?.GetExplorationToolSnapshot(memberId) ?? ExplorationToolSnapshot.Empty;

    internal AbilityCheckResult RunManualAbilityCheck(
        StringName memberId,
        AbilityCheckKind checkKind,
        int difficultyClass
    ) =>
        _runtime?.RunManualAbilityCheck(memberId, checkKind, difficultyClass)
        ?? AbilityCheckResult.Invalid;

    internal WorldRuntimeViewModel GetWorldRuntimeViewModel(int nearbyLimit = 8)
    {
        return _runtime?.GetWorldRuntimeViewModel(nearbyLimit)
            ?? WorldRuntimeViewModel.Empty;
    }

    internal WorldHoverCellInfo GetWorldHoverCellInfoTyped(Vector2I coord)
    {
        return _runtime?.GetWorldHoverCellInfoTyped(coord) ?? WorldHoverCellInfo.Empty;
    }

    internal long GetLatestWorldNotificationSequence() =>
        _runtime?.GetLatestWorldNotificationSequence() ?? 0;

    internal IReadOnlyList<WorldNotificationEntry> GetWorldNotificationsSince(
        long afterSequenceId
    ) =>
        _runtime?.GetWorldNotificationsSince(afterSequenceId)
        ?? System.Array.Empty<WorldNotificationEntry>();

    public string GetActiveModalId()
    {
        return _runtime?.GetActiveModalId() ?? "";
    }

    internal GodotProjectionLease<Dictionary> GetGameOverContextLease()
    {
        return _runtime?.GetGameOverContextLease()
            ?? RuntimePlainPayload.ProjectDictionaryLease(
                new System.Collections.Generic.Dictionary<string, object>(System.StringComparer.Ordinal),
                "WorldMapRuntimeProxy.game_over_context",
                LifetimeDomain.Request,
                "WorldMapRuntimeProxy.game_over_context"
            );
    }

    public string GetActiveSettlementId()
    {
        return _runtime?.GetActiveSettlementId() ?? "";
    }

    public string GetActiveMapId()
    {
        return _runtime?.GetActiveMapId() ?? "";
    }

    public string GetActiveMapDisplayName()
    {
        return _runtime?.GetActiveMapDisplayName() ?? "";
    }

    public string GetSubmapReturnHintText()
    {
        return _runtime?.GetSubmapReturnHintText() ?? "";
    }

    public Dictionary GetPendingSubmapPrompt()
    {
        return _runtime?.GetPendingSubmapPrompt() ?? new Dictionary();
    }

    internal GodotProjectionLease<Dictionary> GetPendingBattleStartPromptLease()
    {
        return _runtime?.GetPendingBattleStartPromptLease()
            ?? RuntimePlainPayload.ProjectDictionaryLease(
                new System.Collections.Generic.Dictionary<string, object>(System.StringComparer.Ordinal),
                "WorldMapRuntimeProxy.pending_battle_start_prompt",
                LifetimeDomain.Request,
                "WorldMapRuntimeProxy.pending_battle_start_prompt"
            );
    }

    public Dictionary GetPendingResourceHarvestPrompt()
    {
        return _runtime?.GetPendingResourceHarvestPrompt() ?? new Dictionary();
    }

    public System.Collections.Generic.IReadOnlyDictionary<string, object> GetLogSnapshotPlain(
        int limit = 80
    )
    {
        return _runtime?.GetLogSnapshotPlain(limit)
            ?? new System.Collections.Generic.Dictionary<string, object>(
                StringComparer.Ordinal
            );
    }

    internal System.Collections.Generic.IReadOnlyDictionary<string, object> BuildHeadlessSnapshotPlain()
    {
        return _runtime?.BuildHeadlessSnapshotPlain()
            ?? new System.Collections.Generic.Dictionary<string, object>(
                StringComparer.Ordinal
            );
    }

    internal GodotProjectionLease<Dictionary> BuildHeadlessSnapshotLease()
    {
        return _runtime != null
            ? _runtime.BuildHeadlessSnapshotLease()
            : RuntimePlainPayload.ProjectDictionaryLease(
                new System.Collections.Generic.Dictionary<string, object>(
                    StringComparer.Ordinal
                ),
                "world-map-runtime-proxy-headless-snapshot",
                LifetimeDomain.Request,
                "WorldMapRuntimeProxy.empty"
            );
    }

    public string BuildTextSnapshot()
    {
        return _runtime?.BuildTextSnapshot() ?? "";
    }

    public bool Advance(float delta)
    {
        return !IsPresentationBusy && (_runtime?.advance(delta) ?? false);
    }

    public WorldMapGridSystem GetGridSystem()
    {
        return _runtime?.GetGridSystem();
    }

    internal WorldMapFogSystem GetFogSystem()
    {
        return _runtime?.GetFogSystem();
    }

    public bool IsWorldCoordVisible(Vector2I coord, string factionId = "")
    {
        return _runtime?.IsWorldCoordVisible(coord, factionId) ?? false;
    }

    internal WorldRuntimeData GetWorldRuntimeData() =>
        _runtime?.GetActiveWorldRuntimeData() ?? WorldRuntimeData.Empty();

    public Vector2I GetPlayerCoord()
    {
        return _runtime?.GetPlayerCoord() ?? Vector2I.Zero;
    }

    public bool IsPlayerVisibleOnWorldMap()
    {
        return _runtime?.IsPlayerVisibleOnWorldMap() ?? true;
    }

    public Vector2I GetSelectedCoord()
    {
        return _runtime?.GetSelectedCoord() ?? Vector2I.Zero;
    }

    public string GetPlayerFactionId()
    {
        return _runtime?.GetPlayerFactionId() ?? "player";
    }

    public BattleState GetBattleState()
    {
        return _runtime?.GetBattleState();
    }

    public Vector2I GetBattleSelectedCoord()
    {
        return _runtime?.GetBattleSelectedCoord() ?? new Vector2I(-1, -1);
    }

    public string GetLastAdvanceBattleRefreshMode()
    {
        return _runtime?.GetLastAdvanceBattleRefreshMode() ?? "";
    }

    internal BattlePresentationDelta GetLastAdvanceBattlePresentationDelta()
    {
        return _runtime?.GetLastAdvanceBattlePresentationDelta() ?? BattlePresentationDelta.None;
    }

    internal BattlePresentationDelta GetLastCommandBattlePresentationDelta()
    {
        return _runtime?.GetLastCommandBattlePresentationDelta() ?? BattlePresentationDelta.None;
    }

    public StringName GetSelectedBattleSkillId()
    {
        return _runtime?.GetSelectedBattleSkillId() ?? new StringName("");
    }

    public StringName GetSelectedBattleSkillEntryId()
    {
        return _runtime?.GetSelectedBattleSkillEntryId() ?? new StringName("");
    }

    public string GetSelectedBattleSkillName()
    {
        return _runtime?.GetSelectedBattleSkillName() ?? "";
    }

    public string GetSelectedBattleSkillVariantName()
    {
        return _runtime?.GetSelectedBattleSkillVariantName() ?? "";
    }

    public StringName GetSelectedBattleSkillVariantId()
    {
        return _runtime?.GetSelectedBattleSkillVariantId() ?? new StringName("");
    }

    internal BattleEquipmentSpellOptionSnapshot GetSelectedEquipmentSpellOption() =>
        _runtime?.GetSelectedEquipmentSpellOption() ?? BattleEquipmentSpellOptionSnapshot.None;
    internal BattleEquipmentInsightSelection GetEquipmentInsightSelection() =>
        _runtime?.GetEquipmentInsightSelection() ?? BattleEquipmentInsightSelection.Empty;
    internal BattleHuntCaptureSelectionSnapshot GetHuntCaptureSelection() =>
        _runtime?.GetHuntCaptureSelection() ?? BattleHuntCaptureSelectionSnapshot.Empty;
    internal RuntimeCommandResult CommandBattleSetHuntCaptureMode(EquipmentHuntCaptureMode mode) =>
        RunRuntimeCommand(() => _runtime.CommandBattleSetHuntCaptureModeTyped(mode));
    internal RuntimeCommandResult CommandBattleSetInsightTarget(StringName targetId) =>
        RunRuntimeCommand(() => _runtime.CommandBattleSetInsightTargetTyped(targetId));

    internal IReadOnlyList<BattlePredeterminedRollOption> GetPredeterminedRollOptions() =>
        _runtime?.GetPredeterminedRollOptions()
        ?? System.Array.Empty<BattlePredeterminedRollOption>();

    internal IReadOnlyList<BattlePredeterminedRollAssignmentView>
        GetPredeterminedRollAssignments(StringName targetUnitId) =>
            _runtime?.GetPredeterminedRollAssignments(targetUnitId)
            ?? System.Array.Empty<BattlePredeterminedRollAssignmentView>();

    internal void SetPredeterminedRollOptions(IReadOnlyList<BattlePredeterminedRollOption> options) =>
        _runtime?.SetPredeterminedRollOptions(options);

    internal IReadOnlyList<BattlePredeterminedRollOption> GetCachedPredeterminedRollOptions() =>
        _runtime?.GetCachedPredeterminedRollOptions()
        ?? System.Array.Empty<BattlePredeterminedRollOption>();

    internal void SetPredeterminedRollDialogOverrides(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState stateOverride,
        Func<BattleCommand, BattlePreview> previewOverride = null
    ) => _runtime?.SetPredeterminedRollDialogOverrides(options, stateOverride, previewOverride);

    internal void ClearPredeterminedRollDialogOverrides() =>
        _runtime?.ClearPredeterminedRollDialogOverrides();

    internal IReadOnlyList<BattlePredeterminedRollOptionItemView> BuildPredeterminedRollOptionItems(
        out int firstAvailableItemIndex
    )
    {
        if (_runtime == null)
        {
            firstAvailableItemIndex = -1;
            return System.Array.Empty<BattlePredeterminedRollOptionItemView>();
        }
        return _runtime.BuildPredeterminedRollOptionItems(out firstAvailableItemIndex);
    }

    internal IReadOnlyList<BattlePredeterminedRollTargetItemView> BuildPredeterminedRollTargetItems(
        int optionIndex,
        PredeterminedCheckKind kind,
        StringName previousTarget,
        BattleState fallbackState,
        out int selectedIndex
    )
    {
        if (_runtime == null)
        {
            selectedIndex = -1;
            return System.Array.Empty<BattlePredeterminedRollTargetItemView>();
        }
        return _runtime.BuildPredeterminedRollTargetItems(
            optionIndex,
            kind,
            previousTarget,
            fallbackState,
            out selectedIndex
        );
    }

    internal BattlePredeterminedRollOption GetPredeterminedRollOptionAt(int optionIndex) =>
        _runtime?.GetPredeterminedRollOptionAt(optionIndex);

    internal StringName GetPredeterminedRollTargetIdAt(int targetItemIndex) =>
        _runtime?.GetPredeterminedRollTargetIdAt(targetItemIndex) ?? new StringName("");

    internal int FindPredeterminedRollTargetIndex(StringName targetUnitId) =>
        _runtime?.FindPredeterminedRollTargetIndex(targetUnitId) ?? -1;

    internal BattleCommand BuildPredeterminedRollCommand(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null
    ) => _runtime?.BuildPredeterminedRollCommand(
        optionIndex,
        checkKind,
        targetItemIndex,
        fallbackState
    );

    internal BattlePreview PreviewPredeterminedRoll(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    ) => _runtime?.PreviewPredeterminedRoll(
        optionIndex,
        checkKind,
        targetItemIndex,
        fallbackState,
        fallbackPreview
    );

    internal bool IsChoosingPreparedMovement() =>
        _runtime?.IsChoosingPreparedMovement() ?? false;

    internal void SyncPreparedMovementDock(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => _runtime?.SyncPreparedMovementDock(actorId, dockEnabled, presentationBusy);

    internal bool TogglePreparedMovementSelection(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => _runtime?.TogglePreparedMovementSelection(actorId, dockEnabled, presentationBusy) ?? false;

    internal bool CancelPreparedMovementSelection() =>
        _runtime?.CancelPreparedMovementSelection() ?? false;

    internal BattlePreparedMovementHoverPreview PreviewPreparedMovementHover(
        StringName actorId,
        Vector2I coord,
        int distance,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    ) => _runtime?.PreviewPreparedMovementHover(actorId, coord, distance, fallbackPreview);

    internal BattleEquipmentMeleeSelectionSnapshot GetSelectedEquipmentMeleeSelection() =>
        _runtime?.GetSelectedEquipmentMeleeSelection()
        ?? BattleEquipmentMeleeSelectionSnapshot.Empty;

    internal BattleEquipmentRangedAugmentSelectionSnapshot GetSelectedEquipmentRangedAugmentSelection() =>
        _runtime?.GetSelectedEquipmentRangedAugmentSelection()
        ?? BattleEquipmentRangedAugmentSelectionSnapshot.Empty;

    public System.Collections.Generic.IReadOnlyList<Vector2I> GetSelectedBattleSkillTargetCoords()
    {
        return _runtime?.GetSelectedBattleSkillTargetCoords() ?? System.Array.Empty<Vector2I>();
    }

    public System.Collections.Generic.IReadOnlyList<StringName> GetSelectedBattleSkillTargetUnitIds()
    {
        return _runtime?.GetSelectedBattleSkillTargetUnitIds() ?? System.Array.Empty<StringName>();
    }

    public System.Collections.Generic.IReadOnlyList<Vector2I> GetBattleOverlayTargetCoords()
    {
        return _runtime?.GetBattleOverlayTargetCoords() ?? System.Array.Empty<Vector2I>();
    }

    public int GetSelectedBattleSkillRequiredCoordCount()
    {
        return _runtime?.GetSelectedBattleSkillRequiredCoordCount() ?? 0;
    }

    public BattlePreview GetSelectedBattleSkillPreview()
    {
        return _runtime?.GetSelectedBattleSkillPreview();
    }

    public BattlePreview PreviewSelectedBattleSkillAtCoord(Vector2I coord)
    {
        return _runtime?.PreviewSelectedBattleSkillAtCoord(coord);
    }

    public string GetActiveBattleEncounterName()
    {
        return _runtime?.GetActiveBattleEncounterName() ?? "";
    }

    internal SettlementOverviewWindowData GetSettlementOverviewWindowData(
        string settlementId = ""
    )
    {
        return _runtime?.GetSettlementOverviewWindowData(settlementId);
    }

    public string GetSettlementFeedbackText()
    {
        return _runtime?.GetSettlementFeedbackText() ?? "";
    }

    internal SettlementServiceWindowData GetShopWindowDataTyped() =>
        _runtime?.GetShopWindowDataTyped();

    internal SettlementServiceWindowData GetContractBoardWindowDataTyped() =>
        _runtime?.GetContractBoardWindowDataTyped();

    internal QuestBoardWindowData GetQuestBoardWindowDataTyped() =>
        _runtime?.GetActiveQuestBoardWindowDataTyped() ?? QuestBoardWindowData.Empty;

    internal NpcQuestOfferWindowData GetNpcQuestOfferWindowDataTyped()
    {
        return _runtime?.GetActiveNpcQuestOfferData();
    }

    internal BountyBoardWindowData GetBountyBoardWindowDataTyped()
    {
        return _runtime?.GetActiveBountyBoardData();
    }

    internal IReadOnlyDictionary<StringName, SettlementQuestBadgeKind>
        GetSettlementQuestBadgesTyped() =>
        _runtime?.GetSettlementQuestBadgesTyped() ?? EmptySettlementQuestBadges;

    internal SettlementServiceWindowData GetForgeWindowDataTyped() =>
        _runtime?.GetForgeWindowDataTyped();

    internal SettlementServiceWindowData GetStagecoachWindowDataTyped() =>
        _runtime?.GetStagecoachWindowDataTyped();

    internal GameRuntimeCharacterInfoContext GetCharacterInfoContextTyped()
    {
        return _runtime?.GetCharacterInfoContextTyped();
    }

    public PartyState GetPartyState()
    {
        return _runtime?.GetPartyState();
    }

    public CharacterManagementModule GetCharacterManagement()
    {
        return _runtime?.GetCharacterManagement();
    }

    public StringName GetPartySelectedMemberId()
    {
        return _runtime?.GetPartySelectedMemberId() ?? new StringName("");
    }

    internal WarehouseWindowData GetWarehouseWindowDataTyped()
    {
        return _runtime?.GetWarehouseWindowDataTyped();
    }

    internal System.Collections.Generic.IReadOnlyDictionary<string, object>
        GetCurrentPromotionPromptSnapshotPlain()
    {
        return _runtime?.GetCurrentPromotionPromptSnapshotPlain()
            ?? new System.Collections.Generic.Dictionary<string, object>(
                System.StringComparer.Ordinal
            );
    }

    public PendingCharacterReward GetActiveReward()
    {
        return _runtime?.GetActiveReward();
    }

    internal BattleLootSettlementWindowData GetBattleLootSettlementWindowDataTyped()
    {
        return _runtime?.GetBattleLootSettlementWindowDataTyped() ?? BattleLootSettlementWindowData.Empty;
    }

    internal BattleLootSettlementPreviewSnapshot PreviewBattleLootSettlement(
        System.Collections.Generic.IReadOnlyCollection<StringName> takeEntryIds,
        System.Collections.Generic.IReadOnlyList<BattleLootDiscardRef> discards
    )
    {
        return _runtime?.PreviewBattleLootSettlementTyped(takeEntryIds, discards)
            ?? new BattleLootSettlementPreviewSnapshot();
    }

    public int GetPendingRewardCount()
    {
        return _runtime?.GetPendingRewardCount() ?? 0;
    }

    public bool IsBattleActive()
    {
        return _runtime?.IsBattleActive() ?? false;
    }

    public bool IsModalWindowOpen()
    {
        return _runtime?.IsModalWindowOpen() ?? false;
    }

    public bool IsSubmapActive()
    {
        return _runtime?.IsSubmapActive() ?? false;
    }

    internal RuntimeCommandResult CommandWorldMove(Vector2I direction, int count = 1)
    {
        return RunRuntimeCommand(() => _runtime.CommandWorldMoveTyped(direction, count));
    }

    internal RuntimeCommandResult CommandWorldSelect(Vector2I coord)
    {
        return RunRuntimeCommand(() => _runtime.CommandWorldSelectTyped(coord));
    }

    internal RuntimeCommandResult CommandOpenSettlement(Vector2I coord = default)
    {
        return RunRuntimeCommand(() => _runtime.CommandOpenSettlementTyped(coord));
    }

    internal RuntimeCommandResult CommandWorldInspect(Vector2I coord)
    {
        return RunRuntimeCommand(() => _runtime.CommandWorldInspectTyped(coord));
    }

    internal RuntimeCommandResult CommandTriggerWorldContextAction()
    {
        return RunRuntimeCommand(() => _runtime.CommandTriggerWorldContextActionTyped());
    }

    internal RuntimeCommandResult CommandOpenParty()
    {
        return RunRuntimeCommand(() => _runtime.CommandOpenPartyTyped());
    }

    internal RuntimeCommandResult CommandOpenQuestJournal() =>
        RunRuntimeCommand(() => _runtime.CommandOpenQuestJournalTyped());

    internal QuestJournalWindowData GetQuestJournalWindowDataTyped() =>
        _runtime?.GetQuestJournalWindowDataTyped() ?? QuestJournalWindowData.Empty;

    internal QuestJournalEntryData GetTrackedQuestEntryTyped() =>
        _runtime?.GetTrackedQuestEntryTyped();

    internal void SetTrackedQuestId(StringName questId) =>
        _runtime?.SetTrackedQuestIdTyped(questId);

    internal int GetClaimableQuestCount() =>
        _runtime?.GetClaimableQuestCountTyped() ?? 0;

    internal RuntimeCommandResult CommandAcceptQuest(StringName questId, bool allowReaccept = false)
    {
        return RunRuntimeCommand(() => _runtime.CommandAcceptQuestTyped(questId, allowReaccept));
    }

    internal RuntimeCommandResult CommandProgressQuest(
        StringName questId,
        StringName objectiveId,
        int progressDelta = 1,
        Dictionary payload = null
    ) =>
        CommandProgressQuest(
            questId,
            objectiveId,
            progressDelta,
            QuestProgressCommandPayloadData.FromDictionary(payload, _runtime?.GetWorldStep() ?? -1)
        );

    internal RuntimeCommandResult CommandProgressQuest(
        StringName questId,
        StringName objectiveId,
        int progressDelta,
        QuestProgressCommandPayloadData payload
    )
    {
        return RunRuntimeCommand(
            () =>
                _runtime.CommandProgressQuestTyped(
                    questId,
                    objectiveId,
                    progressDelta,
                    payload
                )
        );
    }

    internal RuntimeCommandResult CommandCompleteQuest(StringName questId)
    {
        return RunRuntimeCommand(() => _runtime.CommandCompleteQuestTyped(questId));
    }

    internal RuntimeCommandResult CommandAbandonQuest(StringName questId)
    {
        return RunRuntimeCommand(() => _runtime.CommandAbandonQuestTyped(questId));
    }

    internal RuntimeCommandResult CommandSelectPartyMember(StringName memberId)
    {
        return RunRuntimeCommand(
            () => _runtime.CommandSelectPartyMemberTyped(memberId),
            partySelectionOnly: true
        );
    }

    internal RuntimeCommandResult CommandSetPartyLeader(StringName memberId)
    {
        return RunRuntimeCommand(() => _runtime.CommandSetPartyLeaderTyped(memberId));
    }

    internal RuntimeCommandResult CommandMoveMemberToActive(StringName memberId)
    {
        return RunRuntimeCommand(() => _runtime.CommandMoveMemberToActiveTyped(memberId));
    }

    internal RuntimeCommandResult CommandMoveMemberToReserve(StringName memberId)
    {
        return RunRuntimeCommand(() => _runtime.CommandMoveMemberToReserveTyped(memberId));
    }

    internal RuntimeCommandResult CommandPartyEquipItem(
        StringName memberId,
        StringName itemId,
        StringName slotId = default,
        StringName instanceId = default
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandPartyEquipItemTyped(memberId, itemId, slotId, instanceId)
        );
    }

    internal RuntimeCommandResult CommandPartyUnequipItem(
        StringName memberId,
        StringName slotId
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandPartyUnequipItemTyped(memberId, slotId)
        );
    }

    internal RuntimeCommandResult CommandPartySwitchPracticeMethod(
        StringName memberId,
        PracticeGrowthResource resource,
        StringName targetMethodId
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandPartySwitchPracticeMethodTyped(memberId, resource, targetMethodId)
        );
    }

    internal RuntimeCommandResult CommandPartyConfigurePracticeSlot(
        StringName memberId,
        StringName skillId,
        int slotIndex,
        StringName affixId
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandPartyConfigurePracticeSlotTyped(memberId, skillId, slotIndex, affixId)
        );
    }

    internal RuntimeCommandResult CommandOpenPartyWarehouse()
    {
        return RunRuntimeCommand(() => _runtime.CommandOpenPartyWarehouseTyped());
    }

    internal RuntimeCommandResult CommandWarehouseDiscardOne(
        StringName itemId,
        StringName instanceId = default
    )
    {
        return RunRuntimeCommand(() => _runtime.CommandWarehouseDiscardOneTyped(itemId, instanceId));
    }

    internal RuntimeCommandResult CommandWarehouseDiscardAll(StringName itemId)
    {
        return RunRuntimeCommand(() => _runtime.CommandWarehouseDiscardAllTyped(itemId));
    }

    internal RuntimeCommandResult CommandWarehouseUseItem(
        StringName itemId,
        StringName memberId = default,
        PartyItemUseService.PartyItemUseOptions options = null
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandWarehouseUseItemTyped(itemId, memberId, options)
        );
    }

    internal RuntimeCommandResult CommandExecuteSettlementAction(
        SettlementActionRequest request
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandExecuteSettlementActionTyped(request)
        );
    }

    internal RuntimeCommandResult CommandExecuteForgeAction(ForgeActionRequest request)
    {
        return RunRuntimeCommand(
            () => _runtime.CommandExecuteForgeActionTyped(request)
        );
    }

    internal RuntimeCommandResult CommandExecuteSettlementAction(
        string actionId,
        Dictionary payload = null
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandExecuteSettlementActionTyped(actionId, payload ?? new Dictionary())
        );
    }

    internal RuntimeCommandResult CommandExecuteContractBoardAction(
        SettlementContractBoardActionRequest request
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandExecuteContractBoardActionTyped(request)
        );
    }

    internal RuntimeCommandResult CommandExecuteQuestBoardAction(
        SettlementQuestBoardActionRequest request
    )
    {
        return RunRuntimeCommand(() => _runtime.CommandExecuteQuestBoardActionTyped(request));
    }

    internal RuntimeCommandResult CancelNpcQuestOfferConfirmation()
    {
        return RunRuntimeCommand(() => _runtime.CancelNpcQuestOfferConfirmationTyped());
    }

    internal RuntimeCommandResult CommandExecuteShopAction(
        SettlementShopActionRequest request
    )
    {
        return RunRuntimeCommand(() => _runtime.CommandExecuteShopActionTyped(request));
    }

    internal RuntimeCommandResult CommandRecruitCandidate(
        SettlementRecruitmentActionRequest request
    )
    {
        return RunRuntimeCommand(() => _runtime.CommandRecruitCandidateTyped(request));
    }

    internal RuntimeCommandResult CommandShopBuy(StringName itemId, int quantity = 1)
    {
        return RunRuntimeCommand(() => _runtime.CommandShopBuyTyped(itemId, quantity));
    }

    internal RuntimeCommandResult CommandShopSell(
        StringName itemId,
        int quantity = 1,
        StringName instanceId = default
    )
    {
        return RunRuntimeCommand(() => _runtime.CommandShopSellTyped(itemId, quantity, instanceId));
    }

    internal RuntimeCommandResult CommandExecuteStagecoachAction(
        SettlementStagecoachActionRequest request
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandStagecoachTravelTyped(request.TargetSettlementId.ToString())
        );
    }

    internal RuntimeCommandResult CommandStagecoachTravel(string settlementId)
    {
        return RunRuntimeCommand(() => _runtime.CommandStagecoachTravelTyped(settlementId));
    }

    internal RuntimeCommandResult CommandBattleTick(int tickCount)
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleTickTyped(tickCount));
    }

    internal RuntimeCommandResult CommandBattleSelectSkill(int slotIndex)
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleSelectSkillTyped(slotIndex));
    }

    internal RuntimeCommandResult CommandBattleCycleVariant(int step)
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleCycleVariantTyped(step));
    }

    internal RuntimeCommandResult CommandBattleClearSkill()
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleClearSkillTyped());
    }

    internal RuntimeCommandResult CommandBattleSetEquipmentSpellOption(bool enabled) =>
        RunRuntimeCommand(() => _runtime.CommandBattleSetEquipmentSpellOptionTyped(enabled));

    internal RuntimeCommandResult CommandBattleSetPreparedSpellOption(bool enabled) =>
        RunRuntimeCommand(() => _runtime.CommandBattleSetPreparedSpellOptionTyped(enabled));

    internal RuntimeCommandResult CommandBattleSetEquipmentDischarge(bool enabled) =>
        RunRuntimeCommand(() => _runtime.CommandBattleSetEquipmentDischargeTyped(enabled));

    internal RuntimeCommandResult CommandBattleSetEquipmentMeleeBurstSegments(int segments) =>
        RunRuntimeCommand(
            () => _runtime.CommandBattleSetEquipmentMeleeBurstSegmentsTyped(segments)
        );

    internal RuntimeCommandResult CommandBattleSetEquipmentRangedAugmentMode(
        BattleEquipmentRangedAugmentMode mode
    ) => RunRuntimeCommand(
        () => _runtime.CommandBattleSetEquipmentRangedAugmentModeTyped(mode)
    );

    internal RuntimeCommandResult CommandBattleConfirmEquipmentRangedScatter() =>
        RunRuntimeCommand(
            () => _runtime.CommandBattleConfirmEquipmentRangedScatterTyped()
        );

    internal RuntimeCommandResult CommandBattleConfirmMultiTarget() =>
        RunRuntimeCommand(
            () =>
                _runtime._battle_session_facade?.CommandBattleConfirmMultiTargetTyped()
                ?? RuntimeUnavailableError()
        );

    internal RuntimeCommandResult CommandBattleMoveTo(Vector2I targetCoord)
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleMoveToTyped(targetCoord));
    }

    internal RuntimeCommandResult CommandBattlePreparedMoveTo(Vector2I destination) =>
        RunRuntimeCommand(() => _runtime.CommandBattlePreparedMoveToTyped(destination));

    internal RuntimeCommandResult CommandBattlePrepareRoll(
        string optionId,
        PredeterminedCheckKind checkKind,
        StringName targetUnitId
    ) =>
        RunRuntimeCommand(() => _runtime.CommandBattlePrepareRollTyped(optionId, checkKind, targetUnitId));

    internal RuntimeCommandResult CommandBattleBonusStepTo(Vector2I destination) =>
        RunRuntimeCommand(() => _runtime.CommandBattleBonusStepToTyped(destination));

    internal RuntimeCommandResult CommandBattleSkipBonusStep() =>
        RunRuntimeCommand(() => _runtime.CommandBattleSkipBonusStepTyped());

    internal RuntimeCommandResult CommandBattleMoveDirection(Vector2I direction)
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleMoveDirectionTyped(direction));
    }

    internal RuntimeCommandResult CommandBattleWaitOrResolve()
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleWaitOrResolveTyped());
    }

    internal RuntimeCommandResult CommandBattleCancelCast(StringName unitId = default)
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleCancelCastTyped(unitId));
    }

    internal RuntimeCommandResult CommandBattleRetreat()
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleRetreatTyped());
    }

    internal BattleReportSummary GetLastBattleReportSummary() =>
        _runtime?.GetLastBattleReportSummary() ?? BattleReportSummary.Empty;

    internal bool HasLatestSaveToLoad() => _runtime?.HasLatestSaveToLoad() == true;

    internal bool TryGetLatestSaveId(out string saveId)
    {
        saveId = "";
        return _runtime != null && _runtime.TryGetLatestSaveId(out saveId);
    }

    internal void AbandonActiveBattleForMenuExit() => _runtime?.AbandonActiveBattleForMenuExit();

    internal RuntimeCommandResult CommandBattleInspect(Vector2I coord)
    {
        return RunRuntimeCommand(() => _runtime.CommandBattleInspectTyped(coord));
    }

    public BattlePreview PreviewBattleCommand(BattleCommand command)
    {
        return _runtime != null ? _runtime.PreviewBattleCommand(command) : null;
    }

    internal RuntimeCommandResult IssueBattleCommand(BattleCommand command)
    {
        if (_runtime == null)
            return RuntimeUnavailableError();
        if (IsPresentationBusy)
            return PresentationBusyError();
        if (command == null)
            return RuntimeCommandResult.Failure(
                "战斗命令无效。",
                RuntimeCommandCode.InvalidArgument
            );
        _runtime.ResetLastCommandBattlePresentationDelta();
        var refreshMode = _runtime.IssueBattleCommand(command);
        if (refreshMode == BattleRefreshMode.None)
            refreshMode = BattleRefreshMode.Full;
        var message = _runtime.GetStatusText();
        RuntimeCommandResult result = RuntimeCommandResult.Success(
            message,
            RuntimeCommandCode.Ok,
            refreshMode
        );
        RenderRuntimeCommandResult(result);
        return result;
    }

    internal RuntimeCommandResult CommandConfirmPendingReward()
    {
        return RunRuntimeCommand(() => _runtime.CommandConfirmPendingRewardTyped());
    }

    internal RuntimeCommandResult CommandConfirmBattleLoot(
        System.Collections.Generic.IReadOnlyCollection<StringName> takeEntryIds,
        System.Collections.Generic.IReadOnlyList<BattleLootDiscardRef> discards
    )
    {
        return RunRuntimeCommand(() => _runtime.CommandConfirmBattleLootTyped(takeEntryIds, discards));
    }

    internal RuntimeCommandResult CommandChoosePromotion(StringName professionId)
    {
        return RunRuntimeCommand(() => _runtime.CommandChoosePromotionTyped(professionId));
    }

    internal int GetPromotionReadyMemberCount() => _runtime?.GetPromotionReadyMemberCount() ?? 0;
    internal string GetPromotionReminderText() => _runtime?.GetPromotionReminderText() ?? "";

    internal RuntimeCommandResult OpenPromotion(StringName memberId = default) =>
        RunRuntimeCommand(() => _runtime.CommandOpenPromotionTyped(memberId));

    internal RuntimeCommandResult CommandConfirmSubmapEntry()
    {
        return RunRuntimeCommand(() => _runtime.CommandConfirmSubmapEntryTyped());
    }

    internal RuntimeCommandResult CommandConfirmBattleStart()
    {
        return RunRuntimeCommand(() => _runtime.CommandConfirmBattleStartTyped());
    }

    internal RuntimeCommandResult CommandCancelSubmapEntry()
    {
        return RunRuntimeCommand(() => _runtime.CommandCancelSubmapEntryTyped());
    }

    internal RuntimeCommandResult CommandConfirmResourceHarvest()
    {
        return RunRuntimeCommand(() => _runtime.CommandConfirmResourceHarvestTyped());
    }

    internal RuntimeCommandResult CommandCancelResourceHarvest()
    {
        return RunRuntimeCommand(() => _runtime.CommandCancelResourceHarvestTyped());
    }

    internal RuntimeCommandResult CommandReturnFromSubmap()
    {
        return RunRuntimeCommand(() => _runtime.CommandReturnFromSubmapTyped());
    }

    internal RuntimeCommandResult CommandCloseActiveModal()
    {
        return RunRuntimeCommand(() => _runtime.CommandCloseActiveModalTyped());
    }

    internal RuntimeCommandResult ApplyPartyRoster(
        Array<StringName> activeMemberIds,
        Array<StringName> reserveMemberIds
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandApplyPartyRosterTyped(activeMemberIds, reserveMemberIds)
        );
    }

    internal RuntimeCommandResult SubmitPromotionChoice(
        StringName memberId,
        StringName professionId,
        PromotionCommitRequest selection
    )
    {
        return RunRuntimeCommand(
            () => _runtime.CommandSubmitPromotionChoiceTyped(memberId, professionId, selection)
        );
    }

    internal RuntimeCommandResult CancelPromotionChoice()
    {
        return RunRuntimeCommand(() => _runtime.CommandCancelPromotionChoiceTyped());
    }

    internal RuntimeCommandResult ConfirmActiveReward()
    {
        return RunRuntimeCommand(() => _runtime.CommandConfirmActiveRewardTyped());
    }

    internal RuntimeCommandResult ResetBattleFocus()
    {
        return RunRuntimeCommand(() => _runtime.ResetBattleFocusTyped());
    }

    internal RuntimeCommandResult SelectWorldCell(Vector2I coord)
    {
        return RunRuntimeCommand(() => _runtime.SelectWorldCellTyped(coord));
    }

    internal RuntimeCommandResult InspectWorldCell(Vector2I coord)
    {
        return RunRuntimeCommand(() => _runtime.InspectWorldCellTyped(coord));
    }

    internal RuntimeCommandResult SelectBattleCell(Vector2I coord)
    {
        return RunRuntimeCommand(() => _runtime.SelectBattleCellTyped(coord));
    }

    internal RuntimeCommandResult InspectBattleCell(Vector2I coord)
    {
        return RunRuntimeCommand(() => _runtime.InspectBattleCellTyped(coord));
    }

    internal bool SwitchBattleCharacterInfoToCoord(Vector2I coord)
    {
        if (_runtime == null || !_runtime.IsBattleActive() || IsPresentationBusy)
            return false;
        if (!_runtime.TryOpenCharacterInfoAtBattleCoord(coord))
            return false;
        _renderTarget?.RenderFromRuntime(false);
        return true;
    }

    private RuntimeCommandResult RunRuntimeCommand(
        Func<RuntimeCommandResult> command,
        bool partySelectionOnly = false
    )
    {
        if (_runtime == null)
            return RuntimeUnavailableError();
        if (IsPresentationBusy)
            return PresentationBusyError();
        // Only selection inside an already published party modal is presentation-only.
        // All other commands, including failures and state replacement, publish fresh facts.
        PartyState selectionParty = partySelectionOnly && _runtime.GetActiveModalId() == "party"
            ? _runtime.GetPartyState() : null;
        _runtime.ResetLastCommandBattlePresentationDelta();
        RuntimeCommandResult result = command?.Invoke() ?? RuntimeCommandResult.Failure("");
        RenderRuntimeCommandResult(result,
            result.Ok && selectionParty != null
            && ReferenceEquals(selectionParty, _runtime.GetPartyState())
            && _runtime.GetActiveModalId() == "party");
        return result;
    }

    private Dictionary RunRuntimeDictionaryCommand(Func<Dictionary> command)
    {
        if (_runtime == null)
            return RuntimeCommandResultProjection.Project(RuntimeUnavailableError());
        if (IsPresentationBusy)
            return RuntimeCommandResultProjection.Project(PresentationBusyError());
        _runtime.ResetLastCommandBattlePresentationDelta();
        Dictionary result = command?.Invoke() ?? new Dictionary();
        RenderCommandPayload(result);
        return result;
    }

    private void RenderRuntimeCommandResult(RuntimeCommandResult result, bool partySelectionOnly = false)
    {
        if (TryRenderLastCommandPresentationDelta())
            return;
        using Dictionary payload = RuntimeCommandResultProjection.Project(result);
        if (partySelectionOnly)
            _renderTarget?.RenderPartySelectionFromRuntime(payload);
        else
            _renderTarget?.RenderFromRuntime(true, payload);
    }

    private void RenderCommandPayload(Dictionary commandResult)
    {
        if (TryRenderLastCommandPresentationDelta())
            return;
        _renderTarget?.RenderFromRuntime(true, commandResult);
    }

    private bool TryRenderLastCommandPresentationDelta()
    {
        BattlePresentationDelta delta = GetLastCommandBattlePresentationDelta();
        if (!delta.HasChanges)
            return false;
        _renderTarget?.RenderFromRuntime(true, delta);
        return true;
    }

    internal bool IsBattlePresentationBusy =>
        _renderTarget?.IsBattlePresentationBusy == true;

    private bool IsPresentationBusy => IsBattlePresentationBusy;

    private static RuntimeCommandResult PresentationBusyError() =>
        RuntimeCommandResult.Failure("请等待动作播放完成。", RuntimeCommandCode.InvalidState);

    private static RuntimeCommandResult RuntimeUnavailableError()
    {
        return RuntimeCommandResult.Failure(
            RuntimeUnavailableMessage,
            RuntimeCommandCode.RuntimeUnavailable
        );
    }
    internal PartyManagementViewData GetPartyManagementViewDataTyped() =>
        PartyManagementViewBuilder.Capture(
            GetPartyState(),
            GetCharacterManagement(),
            _runtime?.GetWorldStep() ?? 0,
            _runtime?.GetContentCatalogTyped()?.GetEquipmentAbilityBindingDefinitionsTyped(),
            _runtime?.CapturePartyPracticeManagementContext()
        );

    internal ContingencySetupViewData GetContingencySetupViewDataTyped(
        StringName memberId,
        IReadOnlyDictionary<StringName, ContingencySetupTemplateDefinition> templates
    ) => ContingencySetupViewBuilder.Capture(
        GetPartyState()?.GetMemberState(memberId), GetCharacterManagement(), templates
    );

}
