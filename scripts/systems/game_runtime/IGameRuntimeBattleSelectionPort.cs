using System.Collections.Generic;
using Godot;

internal interface IGameRuntimeBattleSelectionPort
{
    Vector2I GetBattleSelectedCoord();
    BattleUnitState GetManualBattleUnit();
    BattleUnitState GetRuntimeBattleActiveUnit();
    BattleUnitState GetRuntimeBattleUnitAtCoord(Vector2I coord);
    BattleUnitState GetRuntimeBattleUnitById(StringName unitId);
    BattleState GetBattleState();
    BattleGridService GetBattleGridService();
    ISkillCatalog GetSkillCatalog();
    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
        GetEquipmentAbilityBindings();
    IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions();
    int GetBattleWorldStep();
    IReadOnlyList<BattleEquipmentInsightTargetOption> QueryEquipmentInsightTargets(BattleUnitState unit,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects) => System.Array.Empty<BattleEquipmentInsightTargetOption>();
    StringName GetSelectedEquipmentInsightTargetId() => "";
    void SetSelectedEquipmentInsightTargetId(StringName targetId) { }
    BattleEquipmentSpellOptionSnapshot QueryEquipmentSpellOption(
        BattleUnitState unit,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects
    );
    IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot> QueryEquipmentRangedAugmentOptions(
        BattleUnitState unit,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleUnitState anchor
    );
    IReadOnlyList<BattleEquipmentMeleeOptionSnapshot> QueryEquipmentMeleeOptions(
        BattleUnitState unit
    ) => System.Array.Empty<BattleEquipmentMeleeOptionSnapshot>();
    bool CanSelectEquipmentRangedScatterAdditionalTarget(
        BattleUnitState source,
        BattleUnitState anchor,
        BattleUnitState candidate,
        IReadOnlyCollection<StringName> selectedIds,
        int radius
    );
    BattlePreview PreviewBattleCommand(BattleCommand command);
    string GetBattleSkillCastBlockMessage(BattleUnitState activeUnit, StringName skillId);
    string GetBattleSkillSelectionBlockMessage(BattleUnitState activeUnit, StringName skillId) =>
        GetBattleSkillCastBlockMessage(activeUnit, skillId);
    BattleRefreshMode IssueBattleCommand(BattleCommand command);
    void RefreshBattleSelectionState();
    void UpdateStatus(string message);
    string FormatCoord(Vector2I coord);
    bool IsBattleActive();

    StringName GetSelectedSkillId();
    StringName GetSelectedSkillEntryId();
    void SetSelectedSkillEntryId(StringName skillEntryId);
    void SetSelectedSkillId(StringName skillId);
    StringName GetSelectedSkillVariantId();
    void SetSelectedSkillVariantId(StringName variantId);
    StringName GetSelectedEquipmentSpellModifierId();
    void SetSelectedEquipmentSpellModifierId(StringName modifierId);
    StringName GetSelectedPreparedSpellModifierId() => new StringName("");
    void SetSelectedPreparedSpellModifierId(StringName modifierId) { }
    StringName GetSelectedEquipmentDischargePoolId() => new StringName("");
    void SetSelectedEquipmentDischargePoolId(StringName poolId) { }
    StringName GetSelectedEquipmentMeleeBurstModifierId() => new StringName("");
    void SetSelectedEquipmentMeleeBurstModifierId(StringName modifierId) { }
    int GetSelectedEquipmentMeleeBurstSegments() => 0;
    void SetSelectedEquipmentMeleeBurstSegments(int segments) { }
    StringName GetSelectedEquipmentRangedAugmentModifierId();
    void SetSelectedEquipmentRangedAugmentModifierId(StringName modifierId);
    BattleEquipmentRangedAugmentMode GetSelectedEquipmentRangedAugmentMode();
    void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode mode);
    StringName GetSelectedEquipmentRangedAugmentAnchorUnitId();
    void SetSelectedEquipmentRangedAugmentAnchorUnitId(StringName unitId);
    IReadOnlyList<StringName> GetSelectedEquipmentRangedAugmentTargetUnitIds();
    void SetSelectedEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> targetUnitIds);
    Vector2I GetQueuedSourceRetreatDirection();
    void SetQueuedSourceRetreatDirection(Vector2I direction);
    Vector2I GetQueuedForcedMoveDestinationCoord();
    void SetQueuedForcedMoveDestinationCoord(Vector2I coord);
    int GetSelectedWindupTier();
    void SetSelectedWindupTier(int tier);
    GameRuntimeBattleSelectionStage GetSelectionStage();
    void SetSelectionStage(GameRuntimeBattleSelectionStage stage);
    StringName GetLastManualUnitId();
    void SetLastManualUnitId(StringName unitId);
    IReadOnlyList<Vector2I> GetTargetCoords();
    void SetTargetCoords(IEnumerable<Vector2I> targetCoords);
    IReadOnlyList<StringName> GetTargetUnitIds();
    void SetTargetUnitIds(IEnumerable<StringName> targetUnitIds);
    void SetBattleSelectedCoord(Vector2I coord);

    BattleHuntCaptureQuote GetSelectedHuntCaptureQuote() => null;
    void SetSelectedHuntCaptureQuote(BattleHuntCaptureQuote quote) { }
    StringName GetHuntCaptureOwnerId() => new StringName("");
    void SetHuntCaptureOwnerId(StringName ownerId) { }
    StringName GetHuntCaptureSkillEntryId() => new StringName("");
    void SetHuntCaptureSkillEntryId(StringName skillEntryId) { }
    StringName GetHuntCaptureVariantId() => new StringName("");
    void SetHuntCaptureVariantId(StringName variantId) { }
    void ClearHuntCaptureSelection() { }
}

internal readonly struct BattleSelectionCommandResult
{
    private BattleSelectionCommandResult(bool ok, string message)
    {
        Ok = ok;
        Message = message ?? "";
    }

    public bool Ok { get; }
    public string Message { get; }

    public static BattleSelectionCommandResult Success() => new(true, "");

    public static BattleSelectionCommandResult Failure(string message) => new(false, message);
}
