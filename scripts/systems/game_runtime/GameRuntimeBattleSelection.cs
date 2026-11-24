using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class GameRuntimeBattleSelection : IDisposable, IBattleSelectionSessionSurface
{
    internal static readonly StringName SelfSelectionMode = BattleTypedNames.TargetSelectionSelf;

    private readonly BattleBonusStepStageHandler _bonusStepHandler;
    private readonly BattleTargetSelectionStageHandler _targetHandler;
    private readonly BattleDisplacementSelectionStageHandler _displacementHandler;
    private readonly BattleRangedAugmentSelectionStageHandler _rangedAugmentHandler;
    private readonly BattlePredeterminedRollStageHandler _predeterminedRollHandler;
    private readonly BattlePreparedMovementStageHandler _preparedMovementHandler;
    private readonly IBattleSelectionStageHandler[] _stageHandlers;
    private WeakReference<IGameRuntimeBattleSelectionPort> _portRef;

    public GameRuntimeBattleSelection()
    {
        _bonusStepHandler = new BattleBonusStepStageHandler(this);
        _targetHandler = new BattleTargetSelectionStageHandler(this);
        _displacementHandler = new BattleDisplacementSelectionStageHandler(this);
        _rangedAugmentHandler = new BattleRangedAugmentSelectionStageHandler(this);
        _predeterminedRollHandler = new BattlePredeterminedRollStageHandler(this);
        _preparedMovementHandler = new BattlePreparedMovementStageHandler(this);
        _stageHandlers = new IBattleSelectionStageHandler[]
        {
            _targetHandler,
            _displacementHandler,
            _rangedAugmentHandler,
        };
    }

    internal BattleTargetSelectionStageHandler TargetHandler => _targetHandler;
    internal BattleDisplacementSelectionStageHandler DisplacementHandler => _displacementHandler;
    internal BattleRangedAugmentSelectionStageHandler RangedAugmentHandler => _rangedAugmentHandler;
    internal IGameRuntimeBattleSelectionPort ActivePort => Port;
    internal bool HasPort => Port != null;

    private IGameRuntimeBattleSelectionPort Port
    {
        get => ResolveWeakRef(_portRef);
        set =>
            _portRef =
                value != null
                    ? new WeakReference<IGameRuntimeBattleSelectionPort>(value)
                    : null;
    }

    internal void Setup(IGameRuntimeBattleSelectionPort port) => Port = port;

    public void Dispose()
    {
        // Disconnect the weak port before clearing local caches so disposal never
        // mutates facade-owned selection state (CU-06 boundary).
        Port = null;
        ClearHuntCaptureSelection();
        ClearDisplayedBattleResourceQuote();
        _targetHandler.ClearCachedVariants();
        _predeterminedRollHandler.Reset();
        _preparedMovementHandler.Reset();
    }

    internal void ResetForBattleEnd()
    {
        ClearHuntCaptureSelection();
        ClearDisplayedBattleResourceQuote();
        _targetHandler.ClearCachedVariants();
        _predeterminedRollHandler.Reset();
        _preparedMovementHandler.Reset();
    }

    internal string GetSelectedBattleSkillName() =>
        GetSelectedBattleSkillDefinition(GetManualActiveUnit())?.DisplayName ?? "";

    internal string GetSelectedBattleSkillVariantName()
    {
        BattleUnitState activeUnit = GetManualActiveUnit();
        SkillDefinition skillDefinition = GetSelectedBattleSkillDefinition(activeUnit);
        if (
            activeUnit != null
            && skillDefinition?.CombatProfile?.Windup != null
            && BattleWindupRules.TryBuildQuote(
                activeUnit,
                skillDefinition,
                GetSelectedWindupTier(),
                out BattleWindupQuote quote,
                out _,
                requireAffordable: false
            )
        )
        {
            return $"蓄力 {quote.Tier} 挡 · {quote.TotalWindupTu} TU · {quote.TotalStaminaCost} 体力 · {quote.WeaponDiceMultiplier}W";
        }
        return GetSelectedBattleSkillVariant(activeUnit)?.DisplayName ?? "";
    }

    internal BattleEquipmentSpellOptionSnapshot GetSelectedEquipmentSpellOption()
    {
        BattleUnitState activeUnit = GetManualActiveUnit();
        SkillDefinition skill = GetSelectedBattleSkillDefinition(activeUnit);
        if (activeUnit == null || skill == null)
            return BattleEquipmentSpellOptionSnapshot.None;
        if (TryResolveAvailableSkillEntry(activeUnit, GetSelectedSkillEntryId(),
                BattleSkillAvailabilityConsumer.ManualSelection, out var selectedEntry))
        {
            if (selectedEntry.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill)
                return BattleEquipmentSpellOptionSnapshot.None;
            activeUnit = activeUnit.DuplicateForPreview();
            activeUnit.SetKnownSkillLevelTyped(skill.SkillId, selectedEntry.SkillLevel);
        }
        CombatCastVariantDefinition variant = GetSelectedBattleSkillVariant(activeUnit);
        IReadOnlyList<CombatEffectDefinition> effects =
            variant?.EffectDefinitions ?? skill.CombatProfile?.EffectDefinitions;
        BattleEquipmentSpellOptionSnapshot option =
            Port?.QueryEquipmentSpellOption(activeUnit, skill, effects)
            ?? BattleEquipmentSpellOptionSnapshot.None;
        if (!option.Available && GetSelectedEquipmentSpellModifierId() != "")
            SetSelectedEquipmentSpellModifierId("");
        if (!option.Prepared.Available)
            Port?.SetSelectedPreparedSpellModifierId("");
        return option with
        {
            Prepared = option.Prepared with
            {
                Selected = option.Prepared.Available
                    && Port?.GetSelectedPreparedSpellModifierId() == option.Prepared.ModifierId
            },
            Selected = option.Available
                && GetSelectedEquipmentSpellModifierId() == option.ModifierId,
        };
    }

    internal void SetSelectedEquipmentSpellOptionEnabled(bool enabled)
    {
        BattleEquipmentSpellOptionSnapshot option = GetSelectedEquipmentSpellOption();
        SetSelectedEquipmentSpellModifierId(enabled && option.Available ? option.ModifierId : "");
        RefreshBattleSelectionState();
    }

    void IBattleSelectionSessionSurface.SetSelectedPreparedSpellOptionEnabled(bool enabled)
    {
        var option = GetSelectedEquipmentSpellOption().Prepared;
        Port?.SetSelectedPreparedSpellModifierId(
            enabled && option.Available ? option.ModifierId : new StringName("")
        );
        RefreshBattleSelectionState();
    }

    internal BattleEquipmentMeleeSelectionSnapshot GetSelectedEquipmentMeleeSelection()
    {
        BattleUnitState activeUnit = GetManualActiveUnit();
        SkillDefinition skill = GetSelectedBattleSkillDefinition(activeUnit);
        if (!IsEquipmentMeleeEligible(activeUnit, skill))
        {
            ClearSelectedEquipmentMelee();
            return BattleEquipmentMeleeSelectionSnapshot.Empty;
        }

        IReadOnlyList<BattleEquipmentMeleeOptionSnapshot> options =
            Port?.QueryEquipmentMeleeOptions(activeUnit)
            ?? Array.Empty<BattleEquipmentMeleeOptionSnapshot>();
        StringName selectedPoolId = GetSelectedEquipmentDischargePoolId();
        StringName selectedBurstId = GetSelectedEquipmentMeleeBurstModifierId();
        BattleEquipmentMeleeOptionSnapshot discharge = options.FirstOrDefault(
            option => option != null && option.PoolId != ""
                && (selectedPoolId == "" || option.PoolId == selectedPoolId)
        );
        BattleEquipmentMeleeOptionSnapshot burst = options.FirstOrDefault(
            option => option != null && option.BurstModifierId != ""
                && (selectedBurstId == "" || option.BurstModifierId == selectedBurstId)
        );

        if (selectedPoolId != ""
            && (discharge == null || discharge.PoolId != selectedPoolId
                || discharge.AvailableCharges <= 0))
        {
            SetSelectedEquipmentDischargePoolId("");
            selectedPoolId = "";
            discharge = options.FirstOrDefault(option => option != null && option.PoolId != "");
        }

        int burstSegments = GetSelectedEquipmentMeleeBurstSegments();
        int maxBurstSegments = Math.Max(burst?.BurstRemaining ?? 0, 0);
        if (selectedBurstId != ""
            && (burst == null || burst.BurstModifierId != selectedBurstId
                || burstSegments <= 0 || burstSegments > maxBurstSegments))
        {
            SetSelectedEquipmentMeleeBurstModifierId("");
            SetSelectedEquipmentMeleeBurstSegmentsState(0);
            selectedBurstId = "";
            burstSegments = 0;
            burst = options.FirstOrDefault(option => option != null && option.BurstModifierId != "");
            maxBurstSegments = Math.Max(burst?.BurstRemaining ?? 0, 0);
        }

        int availableCharges = Math.Max(discharge?.AvailableCharges ?? 0, 0);
        int pendingCharges = Math.Max(discharge?.PendingCharges ?? 0, 0);
        bool dischargeSelected = selectedPoolId != "" && selectedPoolId == discharge?.PoolId;
        int burstRemaining = Math.Max(burst?.BurstRemaining ?? 0, 0);
        return new BattleEquipmentMeleeSelectionSnapshot(
            discharge?.PoolId ?? new StringName(""),
            availableCharges,
            pendingCharges,
            dischargeSelected,
            burst?.BurstModifierId ?? new StringName(""),
            burstRemaining,
            selectedBurstId != "" && selectedBurstId == burst?.BurstModifierId ? burstSegments : 0
        )
        {
            MaxBurstSegments = maxBurstSegments,
        };
    }

    internal void SetSelectedEquipmentDischargeEnabled(bool enabled)
    {
        BattleEquipmentMeleeSelectionSnapshot selection = GetSelectedEquipmentMeleeSelection();
        SetSelectedEquipmentDischargePoolId(
            enabled && selection.HasDischarge && selection.AvailableCharges > 0
                ? selection.PoolId
                : ""
        );
        RefreshBattleSelectionState();
    }

    internal void SetSelectedEquipmentMeleeBurstSegments(int segments)
    {
        BattleEquipmentMeleeSelectionSnapshot selection = GetSelectedEquipmentMeleeSelection();
        int maxSegments = selection.MaxBurstSegments > 0
            ? Math.Min(selection.MaxBurstSegments, Math.Max(selection.BurstRemaining, 0))
            : Math.Max(selection.BurstRemaining, 0);
        int selectedSegments = selection.HasBurst
            ? Math.Clamp(segments, 0, maxSegments)
            : 0;
        SetSelectedEquipmentMeleeBurstModifierId(
            selectedSegments > 0 ? selection.BurstModifierId : ""
        );
        SetSelectedEquipmentMeleeBurstSegmentsState(selectedSegments);
        RefreshBattleSelectionState();
    }

    internal BattleEquipmentRangedAugmentSelectionSnapshot GetSelectedEquipmentRangedAugmentSelection() =>
        _rangedAugmentHandler.GetSelection();

    internal void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode mode) =>
        _rangedAugmentHandler.SetMode(mode);

    internal BattleRefreshMode ConfirmSelectedEquipmentRangedScatter() =>
        _rangedAugmentHandler.ConfirmScatter();

    internal bool HasConfirmableMultiTargetSelection()
    {
        if (!IsBattleActive())
            return false;
        BattleUnitState activeUnit = GetManualActiveUnit();
        return _targetHandler.HasConfirmableMultiUnitSelection(activeUnit);
    }

    internal BattleRefreshMode ConfirmSelectedMultiTargetSkill()
    {
        if (!IsBattleActive())
            return BattleRefreshMode.Error;
        BattleUnitState activeUnit = GetManualActiveUnit();
        if (activeUnit == null)
        {
            UpdateStatus("当前没有可手动操作的单位。");
            return BattleRefreshMode.Error;
        }
        return _targetHandler.TryConfirmSelectedMultiUnitSkill(activeUnit);
    }

    internal IReadOnlyList<Vector2I> GetSelectedBattleSkillTargetCoordsSnapshotPlain() =>
        _targetHandler.CollectSelectedBattleSkillTargetCoordsTyped();

    internal IReadOnlyList<StringName> GetSelectedBattleSkillTargetUnitIdsSnapshotPlain() =>
        GetTargetUnitIdsStateTyped();

    internal IReadOnlyList<Vector2I> GetSelectedBattleSkillValidTargetCoordsSnapshotPlain() =>
        CollectSelectedBattleSkillValidTargetCoordsTyped();

    internal int GetSelectedBattleSkillRequiredCoordCount()
    {
        BattleUnitState activeUnit = GetManualActiveUnit();
        SkillDefinition skillDefinition = GetSelectedBattleSkillDefinition(activeUnit);
        CombatCastVariantDefinition castVariant = GetSelectedBattleSkillVariant(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile != null)
        {
            BattleTargetSelectionMode selectionMode =
                GetSelectedBattleSkillTargetSelectionModeKind(activeUnit);
            if (selectionMode == BattleTargetSelectionMode.NearbyUnits)
                return 0;
            if (selectionMode == BattleTargetSelectionMode.MultiUnit)
            {
                SkillEffectiveCombatDefinition effectiveProfile = GetEffectiveCombatProfileForUnit(
                    activeUnit,
                    skillDefinition
                );
                return Math.Max(effectiveProfile.MaxTargetCount, combatProfile.MinTargetCount);
            }
            if (combatProfile.TargetModeKind == BattleTargetMode.Unit)
                return 1;
        }
        return castVariant == null ? 0 : castVariant.RequiredCoordCount;
    }

    internal BattlePreview GetSelectedBattleSkillPreview() =>
        PreviewSelectedBattleSkillAtCoord(Port?.GetBattleSelectedCoord() ?? new Vector2I(-1, -1));

    internal BattlePreview PreviewSelectedBattleSkillAtCoord(Vector2I coord)
    {
        BattleUnitState activeUnit = GetManualActiveUnit();
        BattleCommand command = BuildSelectedSkillPreviewCommand(activeUnit, coord);
        ApplySelectedHuntCapture(command);
        BattlePreview preview = command != null ? PreviewBattleCommand(command) : null;
        RememberDisplayedBattleResourceQuote(command, preview);
        return preview;
    }

    internal BattleSelectionCommandResult SelectBattleSkillSlotTyped(int index)
    {
        BattleUnitState activeUnit = GetManualActiveUnit();
        if (activeUnit == null)
        {
            UpdateStatus("当前没有可手动操作的单位。");
            return SelectionErrorTyped("当前没有可手动操作的单位。");
        }
        if (
            !TryGetAvailableSkillEntryBySlot(
                activeUnit,
                index,
                BattleSkillAvailabilityConsumer.ManualSelection,
                out BattleAvailableSkillEntry skillEntry
            )
        )
        {
            UpdateStatus("该技能栏当前没有技能。");
            return SelectionErrorTyped("该技能栏当前没有技能。");
        }

        StringName skillId = skillEntry.EntryRef.SkillId;
        StringName skillEntryId = skillEntry.EntryRef.SkillEntryId;
        SkillDefinition skillDefinition = skillEntry.SkillDefinition;
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
        {
            UpdateStatus("该技能当前不可用于战斗。");
            return SelectionErrorTyped("该技能当前不可用于战斗。");
        }

        if (GetSelectedSkillEntryId() == skillEntryId)
        {
            ClearBattleSkillSelection(true);
            return SelectionOkTyped();
        }

        var selectionUnit = activeUnit.DuplicateForPreview();
        selectionUnit.SetKnownSkillLevelTyped(skillId, skillEntry.SkillLevel);
        string blockReason = skillEntry.IsTemporaryPreparation ? "" :
            Port?.GetBattleSkillSelectionBlockMessage(selectionUnit, skillId) ?? "正式技能检查未绑定。";
        if (!string.IsNullOrEmpty(blockReason))
        {
            RefreshBattleSelectionState();
            UpdateStatus(blockReason);
            return SelectionErrorTyped(blockReason);
        }
        if (!skillEntry.IsSelectable)
        {
            RefreshBattleSelectionState();
            UpdateStatus(BattleSkillAvailabilityService.SkillEntryDisabledMessage);
            return SelectionErrorTyped(BattleSkillAvailabilityService.SkillEntryDisabledMessage);
        }

        SetSelectedSkillEntryId(skillEntryId);
        SetSelectedSkillId(skillId);
        SetSelectedSkillVariantId("");
        SetSelectedEquipmentSpellModifierId("");
        Port?.SetSelectedPreparedSpellModifierId("");
        Port?.SetSelectedEquipmentInsightTargetId("");
        ClearSelectedEquipmentMelee();
        if (!skillEntry.IsTemporaryPreparation && !string.IsNullOrEmpty(GetSkillCastBlockMessage(selectionUnit, skillDefinition)))
        {
            var prepared = Port?.QueryEquipmentSpellOption(selectionUnit, skillDefinition,
                combatProfile.EffectDefinitions)?.Prepared;
            if (prepared?.Available == true) Port?.SetSelectedPreparedSpellModifierId(prepared.ModifierId);
        }
        _rangedAugmentHandler.ClearSelection();
        SetSelectedWindupTier(1);
        ClearBattleSkillTargetSelection();

        if (_targetHandler.TryExecuteImmediateSkill(activeUnit, skillEntry, out BattleSelectionCommandResult immediateResult))
            return immediateResult;

        IReadOnlyList<CombatCastVariantDefinition> unlockedOptions = GetUnlockedCastVariants(
            activeUnit,
            skillDefinition
        );
        if (unlockedOptions.Count > 0 && unlockedOptions[0] is CombatCastVariantDefinition firstValue)
            SetSelectedSkillVariantId(firstValue.VariantId);
        RefreshBattleSelectionState();
        UpdateStatus(_targetHandler.BuildBattleSkillSelectionStatus(skillDefinition, activeUnit));
        return SelectionOkTyped();
    }

    internal void CycleSelectedBattleSkillOption(int step)
    {
        BattleUnitState activeUnit = GetManualActiveUnit();
        if (activeUnit == null)
        {
            UpdateStatus("当前没有可手动操作的单位。");
            return;
        }
        if (GetSelectedSkillId() == "")
        {
            UpdateStatus("请先点击选择一个技能。");
            return;
        }

        SkillDefinition skillDefinition = GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile?.Windup != null)
        {
            int maxTier = BattleWindupRules.GetMaxTier(activeUnit, skillDefinition);
            if (maxTier <= 0)
            {
                UpdateStatus("当前没有可选择的蓄力挡位。");
                return;
            }
            SetSelectedWindupTier(Math.Clamp(GetSelectedWindupTier() + step, 1, maxTier));
            ClearBattleSkillTargetSelection();
            RefreshBattleSelectionState();
            UpdateStatus(_targetHandler.BuildBattleSkillSelectionStatus(skillDefinition, activeUnit));
            return;
        }
        if (combatProfile == null || combatProfile.CastVariants.Count == 0)
        {
            UpdateStatus("当前技能没有可切换的施法形态。");
            return;
        }

        IReadOnlyList<CombatCastVariantDefinition> unlockedOptions = GetUnlockedCastVariants(
            activeUnit,
            skillDefinition
        );
        if (unlockedOptions.Count == 0)
        {
            UpdateStatus("当前技能等级尚未解锁任何施法形态。");
            return;
        }

        int currentIndex = 0;
        for (int optionIndex = 0; optionIndex < unlockedOptions.Count; optionIndex++)
        {
            CombatCastVariantDefinition castVariant = unlockedOptions[optionIndex];
            if (castVariant != null && castVariant.VariantId == GetSelectedSkillVariantId())
            {
                currentIndex = optionIndex;
                break;
            }
        }

        int nextIndex = PosMod(currentIndex + step, unlockedOptions.Count);
        if (unlockedOptions[nextIndex] is CombatCastVariantDefinition nextValue)
        {
            SetSelectedSkillVariantId(nextValue.VariantId);
            SetSelectedEquipmentSpellModifierId("");
            Port?.SetSelectedPreparedSpellModifierId("");
            Port?.SetSelectedEquipmentInsightTargetId("");
            ClearSelectedEquipmentMelee();
            _rangedAugmentHandler.ClearSelection();
        }
        ClearBattleSkillTargetSelection();
        RefreshBattleSelectionState();
        UpdateStatus(_targetHandler.BuildBattleSkillSelectionStatus(skillDefinition, activeUnit));
    }

    internal void ClearBattleSkillSelection(bool announce = false)
    {
        IBattleSelectionStageHandler stageHandler = GetStageHandler(GetSelectionStage());
        if (stageHandler != null && stageHandler.TryCancelStage())
        {
            if (announce)
                UpdateStatus("已返回技能目标选择。");
            return;
        }
        ResetSelectedSkillAndEquipmentState(resetWindupTier: true, resetLastManual: true);
        if (IsBattleActive())
            RefreshBattleSelectionState();
        if (announce)
            UpdateStatus("已清除当前战斗技能选择。");
    }

    internal void SyncSelectedBattleSkillState()
    {
        BattleUnitState activeUnit = GetManualActiveUnit();
        StringName activeUnitId = activeUnit?.unit_id ?? new StringName("");
        if (activeUnitId != GetLastManualUnitId())
            ResetSelectedSkillAndEquipmentState();
        SetLastManualUnitId(activeUnitId);
        if (activeUnit == null)
        {
            ResetSelectedSkillAndEquipmentState();
            return;
        }
        if (GetSelectedSkillId() == "")
        {
            if (GetSelectedSkillEntryId() != "")
            {
                SetSelectedSkillEntryId("");
                ClearBattleSkillTargetSelection();
            }
            return;
        }
        if (
            !TryResolveAvailableSkillEntry(
                activeUnit,
                GetSelectedSkillEntryId(),
                BattleSkillAvailabilityConsumer.ManualSelection,
                out BattleAvailableSkillEntry selectedEntry
            )
            || !selectedEntry.IsSelectable
        )
        {
            ResetSelectedSkillAndEquipmentState();
            return;
        }
        SetSelectedSkillId(selectedEntry.EntryRef.SkillId);

        SkillDefinition skillDefinition = selectedEntry.SkillDefinition;
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
        {
            ResetSelectedSkillAndEquipmentState();
            return;
        }
        if (combatProfile.CastVariants.Count == 0)
        {
            SetSelectedSkillVariantId("");
        }
        else
        {
            CombatCastVariantDefinition castVariant = GetSelectedBattleSkillVariant(activeUnit);
            if (castVariant == null)
            {
                ResetSelectedSkillAndEquipmentState();
                return;
            }
            SetSelectedSkillVariantId(castVariant.VariantId);
        }
        GetSelectedEquipmentRangedAugmentSelection();
    }

    internal BattleRefreshMode AttemptBattleMoveTo(Vector2I target_coord)
    {
        if (!IsBattleActive())
            return BattleRefreshMode.Full;

        SetBattleSelectedCoord(target_coord);
        BattleState battleState = GetBattleState();
        if (_bonusStepHandler.TryHandlePhaseClick(battleState, target_coord, out BattleRefreshMode phaseRefresh))
            return phaseRefresh;
        if (battleState == null || !battleState.TryGetCellTyped(target_coord, out _))
        {
            RefreshBattleSelectionState();
            UpdateStatus("该战斗格超出当前战场范围。");
            return BattleRefreshMode.Overlay;
        }

        BattleUnitState activeUnit = GetManualActiveUnit();
        if (activeUnit == null)
        {
            RefreshBattleSelectionState();
            UpdateStatus("等待当前单位进入可操作状态。");
            return BattleRefreshMode.Overlay;
        }

        return GetStageHandler(GetSelectionStage())?.HandleClick(activeUnit, target_coord)
            ?? BattleRefreshMode.Overlay;
    }

    internal BattleRefreshMode ResetBattleMovement()
    {
        if (!IsBattleActive())
            return BattleRefreshMode.Full;

        BattleUnitState activeUnit = GetRuntimeActiveUnit();
        if (activeUnit == null)
        {
            UpdateStatus("当前没有可聚焦的行动单位。");
            return BattleRefreshMode.Overlay;
        }
        if (!BattleObservationRules.IsKnownToPlayer(GetBattleState(), activeUnit))
        {
            UpdateStatus("当前行动单位的位置未知。");
            return BattleRefreshMode.Overlay;
        }
        SetBattleSelectedCoord(activeUnit.GetAnchorCoord());
        RefreshBattleSelectionState();
        UpdateStatus("已聚焦当前行动单位。");
        return BattleRefreshMode.Overlay;
    }

    internal BattleCommand BuildSelectedSkillPreviewCommand(BattleUnitState activeUnit, Vector2I coord)
    {
        GameRuntimeBattleSelectionStage stage = GetSelectionStage();
        BattleCommand command = GetStageHandler(stage)?.BuildPreviewCommand(activeUnit, coord);
        if (command == null || !_rangedAugmentHandler.HasSelectedAugment())
            return command;
        if (!_rangedAugmentHandler.CanHandle(stage))
            _rangedAugmentHandler.ApplyPreviewAugmentForBaseStage(command);
        return command;
    }

    internal BattleCommand BuildSelectedSkillPreviewCommandBase(
        BattleUnitState activeUnit,
        Vector2I coord
    )
    {
        if (activeUnit == null || GetSelectedSkillId() == "")
            return null;
        SkillDefinition skillDefinition = GetSelectedBattleSkillDefinition(activeUnit);
        if (skillDefinition?.CombatProfile == null)
            return null;
        CombatCastVariantDefinition castVariant = GetSelectedBattleSkillVariant(activeUnit);
        BattleCommand command = BuildSelectedSkillCommandBase(
            activeUnit,
            castVariant?.VariantId ?? GetSelectedSkillVariantId()
        );
        command.target_coord = coord;
        return command;
    }

    internal BattleCommand BuildSelectedSkillCommandBase(
        BattleUnitState activeUnit,
        StringName skillVariantId,
        bool includeWindupTier = true
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = activeUnit.unit_id,
            skill_entry_id = GetSelectedSkillEntryId(),
            skill_id = GetSelectedSkillId(),
            skill_variant_id = skillVariantId,
            windup_tier = includeWindupTier ? GetSelectedWindupTier() : 0,
        };
        command.SetEquipmentSpellAugment(
            GetSelectedEquipmentSpellModifierId(),
            Port?.GetSelectedPreparedSpellModifierId() ?? new StringName(""),
            Port?.GetSelectedEquipmentInsightTargetId() ?? new StringName("")
        );
        return command;
    }

    internal StringName GetDefaultUnitSkillVariantId(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null || combatProfile.CastVariants.Count == 0)
            return "";
        foreach (CombatCastVariantDefinition castVariant in GetUnlockedCastVariants(activeUnit, skillDefinition))
        {
            if (castVariant != null && castVariant.TargetModeKind == BattleTargetMode.Unit)
                return castVariant.VariantId;
        }
        return "";
    }

    internal SkillDefinition GetSelectedBattleSkillDefinition(BattleUnitState activeUnit)
    {
        if (activeUnit == null || GetSelectedSkillId() == "")
            return null;
        return TryResolveAvailableSkillEntry(
            activeUnit,
            GetSelectedSkillEntryId(),
            BattleSkillAvailabilityConsumer.ManualSelection,
            out BattleAvailableSkillEntry selectedEntry
        )
            ? selectedEntry.SkillDefinition
            : null;
    }

    internal CombatCastVariantDefinition GetSelectedBattleSkillVariant(BattleUnitState activeUnit)
    {
        SkillDefinition skillDefinition = GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
            return null;
        if (combatProfile.CastVariants.Count == 0)
        {
            return combatProfile.TargetModeKind == BattleTargetMode.Ground
                ? _targetHandler.BuildImplicitGroundCastVariant(skillDefinition)
                : null;
        }
        IReadOnlyList<CombatCastVariantDefinition> unlockedOptions = GetUnlockedCastVariants(
            activeUnit,
            skillDefinition
        );
        if (unlockedOptions.Count == 0)
            return null;
        if (GetSelectedSkillVariantId() == "")
            return unlockedOptions[0];
        foreach (CombatCastVariantDefinition castVariant in unlockedOptions)
        {
            if (castVariant != null && castVariant.VariantId == GetSelectedSkillVariantId())
                return castVariant;
        }
        return unlockedOptions[0];
    }

    internal IReadOnlyList<CombatCastVariantDefinition> GetUnlockedCastVariants(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    )
    {
        if (activeUnit == null || skillDefinition?.CombatProfile == null)
            return Array.Empty<CombatCastVariantDefinition>();
        return GetEffectiveCombatProfileForUnit(activeUnit, skillDefinition).UnlockedCastVariants;
    }

    internal static CombatCastVariantDefinition GetCastVariant(
        CombatSkillDefinition combatProfile,
        StringName variantId
    )
    {
        if (combatProfile == null || variantId == "")
            return null;
        foreach (CombatCastVariantDefinition castVariant in combatProfile.CastVariants)
        {
            if (castVariant != null && castVariant.VariantId == variantId)
                return castVariant;
        }
        return null;
    }

    internal SkillDefinition GetSkillDefinition(StringName skillId)
    {
        ISkillCatalog skillCatalog = GetSkillCatalog();
        return skillCatalog != null
            && skillCatalog.TryGetSkillDefinition(skillId, out SkillDefinition skillDefinition)
            ? skillDefinition
            : null;
    }

    internal string GetSkillCastBlockMessage(BattleUnitState activeUnit, SkillDefinition skillDefinition)
    {
        if (Port == null)
            return "正式技能检查未绑定，无法施放该技能。";
        if (activeUnit != null && GetSelectedSkillId() == skillDefinition?.SkillId
            && TryResolveAvailableSkillEntry(activeUnit, GetSelectedSkillEntryId(),
                BattleSkillAvailabilityConsumer.ManualSelection, out var selectedEntry))
        {
            activeUnit = activeUnit.DuplicateForPreview();
            activeUnit.SetKnownSkillLevelTyped(selectedEntry.EntryRef.SkillId, selectedEntry.SkillLevel);
        }
        return Port.GetBattleSkillCastBlockMessage(activeUnit, skillDefinition?.SkillId ?? "");
    }

    internal SkillEffectiveCombatDefinition GetEffectiveCombatProfileForUnit(
        BattleUnitState unitState,
        SkillDefinition skillDefinition
    )
    {
        if (skillDefinition == null)
            return SkillEffectiveCombatDefinition.BuildMissing(0);
        int skillLevel = GetUnitSkillLevel(unitState, skillDefinition.SkillId);
        ISkillCatalog skillCatalog = GetSkillCatalog();
        return skillCatalog != null
            ? skillCatalog.GetEffectiveCombatDefinition(skillDefinition.SkillId, skillLevel)
            : SkillEffectiveCombatDefinition.BuildUncached(skillDefinition, skillLevel);
    }

    internal int GetUnitSkillLevel(BattleUnitState unitState, StringName skillId)
    {
        if (unitState == null || skillId == "")
            return 0;
        int knownSkillLevel = unitState.GetKnownSkillLevelTyped(skillId, int.MinValue);
        if (knownSkillLevel != int.MinValue)
            return knownSkillLevel;
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        if (IsLevelLessSkill(skillDefinition))
            return 0;
        return unitState.KnowsActiveSkill(skillId) ? 1 : 0;
    }

    internal StringName GetSelectedBattleSkillTargetSelectionMode(BattleUnitState activeUnit)
    {
        CombatSkillDefinition combatProfile = GetSelectedBattleSkillDefinition(activeUnit)?.CombatProfile;
        if (combatProfile == null)
            return BattleTypedNames.TargetSelectionSingleUnit;
        StringName selectionMode = BattleTypedNames.ToStringName(combatProfile.TargetSelectionModeKind);
        return selectionMode == "" ? BattleTypedNames.TargetSelectionSingleUnit : selectionMode;
    }

    internal BattleTargetSelectionMode GetSelectedBattleSkillTargetSelectionModeKind(
        BattleUnitState activeUnit
    ) => BattleTypedNames.ToTargetSelectionMode(GetSelectedBattleSkillTargetSelectionMode(activeUnit));

    internal BattleUnitState GetManualActiveUnit() => Port?.GetManualBattleUnit();
    internal BattleUnitState GetRuntimeActiveUnit() => Port?.GetRuntimeBattleActiveUnit();

    internal BattleUnitState GetRuntimeUnitAtCoord(Vector2I coord)
    {
        var unit = Port?.GetRuntimeBattleUnitAtCoord(coord);
        if (BattleObservationRules.IsKnownToPlayer(GetBattleState(), unit)) return unit;
        return FindSelectedRevivalTargetAtCoord(coord);
    }

    internal BattleUnitState GetBattleUnitById(StringName unitId)
    {
        var unit = Port?.GetRuntimeBattleUnitById(unitId);
        return BattleObservationRules.IsKnownToPlayer(GetBattleState(), unit) ? unit : null;
    }

    internal BattleState GetBattleState() => Port?.GetBattleState();
    internal BattleGridService GetBattleGridService() => Port?.GetBattleGridService();
    internal ISkillCatalog GetSkillCatalog() => Port?.GetSkillCatalog();

    internal BattleSkillAvailabilityView BuildSkillAvailabilityView(
        BattleUnitState activeUnit,
        BattleSkillAvailabilityConsumer consumer
    ) => CreateSkillAvailabilityService().BuildView(BuildAvailabilityQuery(activeUnit, consumer));

    internal BattlePreview PreviewBattleCommand(BattleCommand command)
    {
        ApplySelectedEquipmentMelee(command);
        return Port?.PreviewBattleCommand(command);
    }

    internal BattleRefreshMode IssueBattleCommand(BattleCommand command)
    {
        ApplySelectedHuntCapture(command, committing: true);
        ApplyDisplayedBattleResourceQuote(command);
        ApplySelectedEquipmentMelee(command);
        BattleRefreshMode result = Port?.IssueBattleCommand(command) ?? BattleRefreshMode.Overlay;
        ClearHuntCaptureSelection();
        return result;
    }

    internal void RefreshBattleSelectionState() => Port?.RefreshBattleSelectionState();
    internal void UpdateStatus(string message) => Port?.UpdateStatus(message);
    internal string FormatCoord(Vector2I coord) => Port?.FormatCoord(coord) ?? $"({coord.X},{coord.Y})";
    internal bool IsBattleActive() => Port?.IsBattleActive() ?? false;
    internal StringName GetSelectedSkillId() => Port?.GetSelectedSkillId() ?? new StringName("");
    internal StringName GetSelectedSkillEntryId() => Port?.GetSelectedSkillEntryId() ?? new StringName("");
    internal StringName GetSelectedSkillVariantId() => Port?.GetSelectedSkillVariantId() ?? new StringName("");
    internal GameRuntimeBattleSelectionStage GetSelectionStage() =>
        Port?.GetSelectionStage() ?? GameRuntimeBattleSelectionStage.Target;
    internal void SetSelectionStage(GameRuntimeBattleSelectionStage stage) => Port?.SetSelectionStage(stage);
    internal List<Vector2I> GetTargetCoordsStateTyped() =>
        Port == null ? new List<Vector2I>() : new List<Vector2I>(Port.GetTargetCoords());
    internal void SetTargetCoordsStateTyped(IEnumerable<Vector2I> targetCoords) =>
        Port?.SetTargetCoords(targetCoords ?? Array.Empty<Vector2I>());
    internal List<StringName> GetTargetUnitIdsStateTyped() =>
        Port == null ? new List<StringName>() : new List<StringName>(Port.GetTargetUnitIds());
    internal void SetTargetUnitIdsStateTyped(IEnumerable<StringName> targetUnitIds) =>
        Port?.SetTargetUnitIds(targetUnitIds ?? Array.Empty<StringName>());
    internal void SetBattleSelectedCoord(Vector2I coord) => Port?.SetBattleSelectedCoord(coord);

    internal void ClearBattleSkillTargetSelection()
    {
        ClearHuntCaptureSelection();
        ClearDisplayedBattleResourceQuote();
        SetTargetCoordsStateTyped(Array.Empty<Vector2I>());
        SetTargetUnitIdsStateTyped(Array.Empty<StringName>());
        Port?.SetSelectedEquipmentRangedAugmentAnchorUnitId("");
        Port?.SetSelectedEquipmentRangedAugmentTargetUnitIds(Array.Empty<StringName>());
        Port?.SetQueuedSourceRetreatDirection(Vector2I.Zero);
        Port?.SetQueuedForcedMoveDestinationCoord(new Vector2I(-1, -1));
        SetSelectionStage(GameRuntimeBattleSelectionStage.Target);
    }

    internal static string BuildSkillVariantDisplayName(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        if (skillDefinition == null)
            return "技能";
        return castVariant == null || string.IsNullOrEmpty(castVariant.DisplayName)
            ? skillDefinition.DisplayName
            : $"{skillDefinition.DisplayName}·{castVariant.DisplayName}";
    }

    internal static List<Vector2I> SortCoordsTyped(IEnumerable<Vector2I> targetCoords)
    {
        var coords = new List<Vector2I>();
        if (targetCoords != null)
            coords.AddRange(targetCoords);
        coords.Sort((a, b) => a.Y == b.Y ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        return coords;
    }

    internal static Vector2IList DuplicateVector2IArray(IEnumerable<Vector2I> values) => new(values);
    internal static StringNameList DuplicateStringNameArray(IEnumerable<StringName> values) => new(values);

    private IBattleSelectionStageHandler GetStageHandler(GameRuntimeBattleSelectionStage stage)
    {
        for (int index = 0; index < _stageHandlers.Length; index++)
        {
            if (_stageHandlers[index].CanHandle(stage))
                return _stageHandlers[index];
        }
        return null;
    }

    private void ResetSelectedSkillAndEquipmentState(
        bool resetWindupTier = false,
        bool resetLastManual = false
    )
    {
        SetSelectedSkillEntryId("");
        SetSelectedSkillId("");
        SetSelectedSkillVariantId("");
        SetSelectedEquipmentSpellModifierId("");
        Port?.SetSelectedPreparedSpellModifierId("");
        Port?.SetSelectedEquipmentInsightTargetId("");
        ClearSelectedEquipmentMelee();
        _rangedAugmentHandler.ClearSelection();
        if (resetWindupTier)
            SetSelectedWindupTier(1);
        ClearBattleSkillTargetSelection();
        if (resetLastManual)
            SetLastManualUnitId("");
    }

    private List<Vector2I> CollectSelectedBattleSkillValidTargetCoordsTyped()
    {
        if (!IsBattleActive())
            return new List<Vector2I>();
        BattleUnitState activeUnit = GetManualActiveUnit();
        SkillDefinition skillDefinition = GetSelectedBattleSkillDefinition(activeUnit);
        if (activeUnit == null || skillDefinition?.CombatProfile == null)
            return new List<Vector2I>();
        if (!string.IsNullOrEmpty(GetSkillCastBlockMessage(activeUnit, skillDefinition)))
            return new List<Vector2I>();
        return GetStageHandler(GetSelectionStage())?.CollectValidTargetCoords(activeUnit)
            ?? new List<Vector2I>();
    }

    private static bool IsLevelLessSkill(SkillDefinition skillDefinition) =>
        skillDefinition != null
        && skillDefinition.MaxLevel == 0
        && skillDefinition.DynamicMaxLevelStatId == "";

    private BattleSkillAvailabilityService CreateSkillAvailabilityService() =>
        new(
            GetSkillCatalog(),
            equipmentAbilityBindings: Port?.GetEquipmentAbilityBindings(),
            itemDefinitions: Port?.GetItemDefinitions()
        );

    private BattleSkillAvailabilityQuery BuildAvailabilityQuery(
        BattleUnitState activeUnit,
        BattleSkillAvailabilityConsumer consumer
    ) => new()
    {
        User = activeUnit,
        Consumer = consumer,
        IncludeEquipmentSkills = true,
        WorldStep = GetBattleWorldStep(),
        BattleState = GetBattleState(),
    };

    private bool TryGetAvailableSkillEntryBySlot(
        BattleUnitState activeUnit,
        int index,
        BattleSkillAvailabilityConsumer consumer,
        out BattleAvailableSkillEntry entry
    ) => CreateSkillAvailabilityService().TryGetSkillEntryBySlot(
        BuildAvailabilityQuery(activeUnit, consumer),
        index,
        out entry
    );

    private bool TryResolveAvailableSkillEntry(
        BattleUnitState activeUnit,
        StringName skillEntryId,
        BattleSkillAvailabilityConsumer consumer,
        out BattleAvailableSkillEntry entry
    ) => CreateSkillAvailabilityService().TryResolveSkillEntry(
        BuildAvailabilityQuery(activeUnit, consumer),
        skillEntryId,
        out entry
    );

    private int GetBattleWorldStep() => Port?.GetBattleWorldStep() ?? -1;

    private void InvalidateSelectionQuotesIfChanged(StringName current, StringName next)
    {
        if (current != next)
        {
            ClearDisplayedBattleResourceQuote();
            ClearSelectedEquipmentMelee();
        }
    }

    private void SetSelectedSkillEntryId(StringName skillEntryId)
    {
        InvalidateSelectionQuotesIfChanged(GetSelectedSkillEntryId(), skillEntryId);
        Port?.SetSelectedSkillEntryId(skillEntryId);
    }

    private void SetSelectedSkillId(StringName skillId)
    {
        InvalidateSelectionQuotesIfChanged(GetSelectedSkillId(), skillId);
        Port?.SetSelectedSkillId(skillId);
    }

    private void SetSelectedSkillVariantId(StringName optionId)
    {
        InvalidateSelectionQuotesIfChanged(GetSelectedSkillVariantId(), optionId);
        Port?.SetSelectedSkillVariantId(optionId);
    }

    private StringName GetSelectedEquipmentSpellModifierId() =>
        Port?.GetSelectedEquipmentSpellModifierId() ?? new StringName("");

    private void SetSelectedEquipmentSpellModifierId(StringName modifierId) =>
        Port?.SetSelectedEquipmentSpellModifierId(modifierId);

    private StringName GetSelectedEquipmentDischargePoolId() =>
        Port?.GetSelectedEquipmentDischargePoolId() ?? new StringName("");

    private void SetSelectedEquipmentDischargePoolId(StringName poolId) =>
        Port?.SetSelectedEquipmentDischargePoolId(poolId);

    private StringName GetSelectedEquipmentMeleeBurstModifierId() =>
        Port?.GetSelectedEquipmentMeleeBurstModifierId() ?? new StringName("");

    private void SetSelectedEquipmentMeleeBurstModifierId(StringName modifierId) =>
        Port?.SetSelectedEquipmentMeleeBurstModifierId(modifierId);

    private int GetSelectedEquipmentMeleeBurstSegments() =>
        Port?.GetSelectedEquipmentMeleeBurstSegments() ?? 0;

    private void SetSelectedEquipmentMeleeBurstSegmentsState(int segments) =>
        Port?.SetSelectedEquipmentMeleeBurstSegments(segments);

    private void ClearSelectedEquipmentMelee()
    {
        SetSelectedEquipmentDischargePoolId("");
        SetSelectedEquipmentMeleeBurstModifierId("");
        SetSelectedEquipmentMeleeBurstSegmentsState(0);
    }

    private bool IsEquipmentMeleeEligible(BattleUnitState activeUnit, SkillDefinition skill)
    {
        if (activeUnit == null || skill?.CombatProfile == null
            || activeUnit.GetWeaponProjectionReadViewTyped().Values.RangeType == "ranged")
            return false;
        CombatCastVariantDefinition variant = GetSelectedBattleSkillVariant(activeUnit);
        IReadOnlyList<CombatEffectDefinition> effects =
            variant?.EffectDefinitions ?? skill.CombatProfile.EffectDefinitions;
        return effects?.Any(
            effect => effect?.EffectKind == BattleEffectKind.Damage && effect.AddWeaponDice
        ) == true;
    }

    private void ApplySelectedEquipmentMelee(BattleCommand command)
    {
        if (command == null || command.CommandKind != BattleCommandKind.Skill
            || command.skill_id == "" || command.skill_id != GetSelectedSkillId())
            return;
        BattleEquipmentMeleeSelectionSnapshot selection = GetSelectedEquipmentMeleeSelection();
        command.SetEquipmentMeleeAugment(
            selection.DischargeSelected ? selection.PoolId : "",
            selection.BurstSegments > 0 ? selection.BurstModifierId : "",
            selection.BurstSegments
        );
    }

    private int GetSelectedWindupTier() => Port?.GetSelectedWindupTier() ?? 1;
    private void SetSelectedWindupTier(int tier) => Port?.SetSelectedWindupTier(tier);
    private StringName GetLastManualUnitId() => Port?.GetLastManualUnitId() ?? new StringName("");
    private void SetLastManualUnitId(StringName unitId) => Port?.SetLastManualUnitId(unitId);

    string IBattleSelectionSessionSurface.GetSelectedBattleSkillName() => GetSelectedBattleSkillName();
    string IBattleSelectionSessionSurface.GetSelectedBattleSkillVariantName() => GetSelectedBattleSkillVariantName();
    IReadOnlyList<Vector2I> IBattleSelectionSessionSurface.GetSelectedBattleSkillTargetCoordsSnapshotPlain() =>
        GetSelectedBattleSkillTargetCoordsSnapshotPlain();
    IReadOnlyList<StringName> IBattleSelectionSessionSurface.GetSelectedBattleSkillTargetUnitIdsSnapshotPlain() =>
        GetSelectedBattleSkillTargetUnitIdsSnapshotPlain();
    IReadOnlyList<Vector2I> IBattleSelectionSessionSurface.GetSelectedBattleSkillValidTargetCoordsSnapshotPlain() =>
        GetSelectedBattleSkillValidTargetCoordsSnapshotPlain();
    int IBattleSelectionSessionSurface.GetSelectedBattleSkillRequiredCoordCount() =>
        GetSelectedBattleSkillRequiredCoordCount();
    BattlePreview IBattleSelectionSessionSurface.GetSelectedBattleSkillPreview() =>
        GetSelectedBattleSkillPreview();
    BattlePreview IBattleSelectionSessionSurface.PreviewSelectedBattleSkillAtCoord(Vector2I coord) =>
        PreviewSelectedBattleSkillAtCoord(coord);
    BattleSelectionCommandResult IBattleSelectionSessionSurface.SelectBattleSkillSlotTyped(int index) =>
        SelectBattleSkillSlotTyped(index);
    void IBattleSelectionSessionSurface.CycleSelectedBattleSkillOption(int step) =>
        CycleSelectedBattleSkillOption(step);
    void IBattleSelectionSessionSurface.ClearBattleSkillSelection(bool announce) =>
        ClearBattleSkillSelection(announce);
    BattleEquipmentSpellOptionSnapshot IBattleSelectionSessionSurface.GetSelectedEquipmentSpellOption() =>
        GetSelectedEquipmentSpellOption();
    void IBattleSelectionSessionSurface.SetSelectedEquipmentSpellOptionEnabled(bool enabled) =>
        SetSelectedEquipmentSpellOptionEnabled(enabled);
    BattleEquipmentMeleeSelectionSnapshot IBattleSelectionSessionSurface.GetSelectedEquipmentMeleeSelection() =>
        GetSelectedEquipmentMeleeSelection();
    void IBattleSelectionSessionSurface.SetSelectedEquipmentDischargeEnabled(bool enabled) =>
        SetSelectedEquipmentDischargeEnabled(enabled);
    void IBattleSelectionSessionSurface.SetSelectedEquipmentMeleeBurstSegments(int segments) =>
        SetSelectedEquipmentMeleeBurstSegments(segments);
    BattleEquipmentRangedAugmentSelectionSnapshot IBattleSelectionSessionSurface.GetSelectedEquipmentRangedAugmentSelection() =>
        GetSelectedEquipmentRangedAugmentSelection();
    void IBattleSelectionSessionSurface.SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode mode) =>
        SetSelectedEquipmentRangedAugmentMode(mode);
    BattleRefreshMode IBattleSelectionSessionSurface.ConfirmSelectedEquipmentRangedScatter() =>
        ConfirmSelectedEquipmentRangedScatter();
    BattleRefreshMode IBattleSelectionSessionSurface.AttemptBattleMoveTo(Vector2I targetCoord) =>
        AttemptBattleMoveTo(targetCoord);
    BattleRefreshMode IBattleSelectionSessionSurface.ResetBattleMovement() => ResetBattleMovement();
    void IBattleSelectionSessionSurface.SyncSelectedBattleSkillState() => SyncSelectedBattleSkillState();
    void IBattleSelectionSessionSurface.ResetForBattleEnd() => ResetForBattleEnd();

    private static BattleSelectionCommandResult SelectionOkTyped() => BattleSelectionCommandResult.Success();
    private static BattleSelectionCommandResult SelectionErrorTyped(string message) =>
        BattleSelectionCommandResult.Failure(message);
    private static int PosMod(int value, int modulo) => modulo <= 0 ? 0 : ((value % modulo) + modulo) % modulo;

    private static IGameRuntimeBattleSelectionPort ResolveWeakRef(
        WeakReference<IGameRuntimeBattleSelectionPort> weakRef
    ) => weakRef != null && weakRef.TryGetTarget(out IGameRuntimeBattleSelectionPort target) ? target : null;
}
