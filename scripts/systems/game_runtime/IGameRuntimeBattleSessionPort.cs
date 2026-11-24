using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal interface IBattleSelectionSessionSurface
{
    string GetSelectedBattleSkillName();
    string GetSelectedBattleSkillVariantName();
    BattleEquipmentSpellOptionSnapshot GetSelectedEquipmentSpellOption();
    void SetSelectedEquipmentSpellOptionEnabled(bool enabled);
    void SetSelectedPreparedSpellOptionEnabled(bool enabled) { }
    BattleEquipmentInsightSelection GetEquipmentInsightSelection() => BattleEquipmentInsightSelection.Empty;
    void SetEquipmentInsightTarget(StringName targetId) { }
    BattleHuntCaptureSelectionSnapshot GetHuntCaptureSelection() => BattleHuntCaptureSelectionSnapshot.Empty;
    void SetHuntCaptureMode(EquipmentHuntCaptureMode mode) { }
    BattleEquipmentMeleeSelectionSnapshot GetSelectedEquipmentMeleeSelection();
    void SetSelectedEquipmentDischargeEnabled(bool enabled);
    void SetSelectedEquipmentMeleeBurstSegments(int segments);
    BattleEquipmentRangedAugmentSelectionSnapshot GetSelectedEquipmentRangedAugmentSelection();
    void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode mode);
    BattleRefreshMode ConfirmSelectedEquipmentRangedScatter();
    IReadOnlyList<Vector2I> GetSelectedBattleSkillTargetCoordsSnapshotPlain();
    IReadOnlyList<StringName> GetSelectedBattleSkillTargetUnitIdsSnapshotPlain();
    IReadOnlyList<Vector2I> GetSelectedBattleSkillValidTargetCoordsSnapshotPlain();
    int GetSelectedBattleSkillRequiredCoordCount();
    BattlePreview GetSelectedBattleSkillPreview();
    BattlePreview PreviewSelectedBattleSkillAtCoord(Vector2I coord);
    BattleSelectionCommandResult SelectBattleSkillSlotTyped(int index);
    void CycleSelectedBattleSkillOption(int step);
    void ClearBattleSkillSelection(bool announce = false);
    BattleRefreshMode AttemptBattleMoveTo(Vector2I targetCoord);
    BattleRefreshMode ResetBattleMovement();
    void SyncSelectedBattleSkillState();
    void ResetForBattleEnd() { }
    void SetPredeterminedRollOptions(IReadOnlyList<BattlePredeterminedRollOption> options) { }
    IReadOnlyList<BattlePredeterminedRollOption> GetCachedPredeterminedRollOptions() =>
        Array.Empty<BattlePredeterminedRollOption>();
    void SetPredeterminedRollDialogOverrides(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState stateOverride,
        Func<BattleCommand, BattlePreview> previewOverride = null
    ) { }
    void ClearPredeterminedRollDialogOverrides() { }
    IReadOnlyList<BattlePredeterminedRollOptionItemView> BuildPredeterminedRollOptionItems(
        out int firstAvailableItemIndex
    )
    {
        firstAvailableItemIndex = -1;
        return Array.Empty<BattlePredeterminedRollOptionItemView>();
    }
    IReadOnlyList<BattlePredeterminedRollTargetItemView> BuildPredeterminedRollTargetItems(
        int optionIndex,
        PredeterminedCheckKind kind,
        StringName previousTarget,
        BattleState fallbackState,
        out int selectedIndex
    )
    {
        selectedIndex = -1;
        return Array.Empty<BattlePredeterminedRollTargetItemView>();
    }
    BattlePredeterminedRollOption GetPredeterminedRollOptionAt(int optionIndex) => null;
    StringName GetPredeterminedRollTargetIdAt(int targetItemIndex) => new StringName("");
    int FindPredeterminedRollTargetIndex(StringName targetUnitId) => -1;
    BattleCommand BuildPredeterminedRollCommand(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null
    ) => null;
    BattlePreview PreviewPredeterminedRoll(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    ) => null;
    bool IsChoosingPreparedMovement => false;
    void SyncPreparedMovementDock(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) { }
    bool TogglePreparedMovementSelection(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => false;
    bool CancelPreparedMovementSelection() => false;
    BattlePreparedMovementHoverPreview PreviewPreparedMovementHover(
        StringName actorId,
        Vector2I coord,
        int distance,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    ) => null;
}

internal interface IGameRuntimeBattleSessionPort
{
    IBattleSelectionSessionSurface GetBattleSelection();
    StringName GetSelectedBattleSkillId();
    IReadOnlyList<Vector2I> GetBattleMovementReachableCoords(BattleUnitState unitState);
    BattleState GetRuntimeBattleState();
    BattleState GetPublishedBattleState();
    BattleUnitState GetBattleUnitAtCoord(BattleState battleState, Vector2I coord);
    BattleEventBatch AdvanceBattle(int tickCount);
    BattlePreview PreviewBattleCommand(BattleCommand command);
    BattleEventBatch IssueBattleCommand(BattleCommand command);
    IReadOnlyList<BattlePredeterminedRollOption> GetPredeterminedRollOptions();
    IReadOnlyList<BattlePredeterminedRollAssignmentView> GetPredeterminedRollAssignments(
        StringName targetUnitId
    );
    BattleResolutionResult GetBattleResolutionResult();
    BattleResolutionResult ConsumeBattleResolutionResult();

    void CaptureLastCommandBattlePresentationDelta(BattleEventBatch batch);
    void PrepareBattleStart(EncounterAnchorData encounterAnchor);
    StringName BeginBattleStart(
        EncounterAnchorData encounterAnchor,
        int seed,
        GDictionary context
    );
    bool FinalizeBattleResolution(BattleResolutionResult battleResolutionResult);
    void RecordCommandBattleBatch(BattleEventBatch batch);

    Vector2I GetBattleSelectedCoord();
    void SetPublishedBattleState(BattleState state);
    void SetBattleSelectedCoord(Vector2I coord);
    void SetActiveModalKind(RuntimeModalKind modalKind);
    void ClearBattleSelectionTargets();
    bool IsBattleActive();

    bool HasPendingPromotionPrompt();
    void SetPendingPromotionPrompt(GameRuntimePromotionPromptContext prompt);
    string GetMemberDisplayName(StringName memberId);
    bool TryGetMemberHealthGrowthContext(
        StringName memberId,
        out CharacterHealthGrowthContext health
    );
    string GetSkillDisplayName(StringName skillId);
    bool TryGetProfessionDefinition(
        StringName professionId,
        out ProfessionDefinition professionDefinition
    );

    Vector2I GetPlayerCoord();
    int GetWorldStep();
    IReadOnlyList<StringName> GetBattleEnvironmentTags(Vector2I worldCoord) => System.Array.Empty<StringName>();
    string GetStatusText();
    RuntimeModalKind GetActiveModalKind();
    bool IsModalWindowOpen();
    void UpdateStatus(string message);
    bool TryOpenCharacterInfoAtBattleCoord(Vector2I coord);
}
