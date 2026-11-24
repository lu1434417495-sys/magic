using System.Linq;
using System;
using System.Collections.Generic;
using Godot;
using Godot.Collections;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;

public sealed class BattleSessionFacade : IDisposable
{
    private static readonly string RuntimeUnavailableMessage = "运行时尚未初始化。";

    private readonly IBattleSeedSource _battleSeedSource;

    private WeakReference<IGameRuntimeBattleSessionPort> _portRef;

    internal BattleSessionFacade(IBattleSeedSource battleSeedSource)
    {
        _battleSeedSource = battleSeedSource
            ?? throw new ArgumentNullException(nameof(battleSeedSource));
    }

    private IGameRuntimeBattleSessionPort Port
    {
        get => ResolveWeakRef(_portRef);
        set =>
            _portRef =
                value != null
                    ? new WeakReference<IGameRuntimeBattleSessionPort>(value)
                    : null;
    }

    internal void Setup(IGameRuntimeBattleSessionPort port)
    {
        Port = port;
    }

    public void Dispose()
    {
        Port = null;
    }

    public string GetSelectedBattleSkillName()
    {
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return "";
        return battleSelection.GetSelectedBattleSkillName();
    }

    public string GetSelectedBattleSkillVariantName()
    {
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return "";
        return battleSelection.GetSelectedBattleSkillVariantName();
    }

    internal BattleEquipmentSpellOptionSnapshot GetSelectedEquipmentSpellOption() =>
        GetBattleSelection()?.GetSelectedEquipmentSpellOption()
        ?? BattleEquipmentSpellOptionSnapshot.None;
    internal BattleEquipmentInsightSelection GetEquipmentInsightSelection() =>
        GetBattleSelection()?.GetEquipmentInsightSelection() ?? BattleEquipmentInsightSelection.Empty;
    internal BattleHuntCaptureSelectionSnapshot GetHuntCaptureSelection() =>
        GetBattleSelection()?.GetHuntCaptureSelection() ?? BattleHuntCaptureSelectionSnapshot.Empty;
    internal RuntimeCommandResult CommandBattleSetHuntCaptureModeTyped(EquipmentHuntCaptureMode mode)
    {
        if (!IsBattleReady() || !IsBattleActive()) return RuntimeUnavailableTypedResult();
        GetBattleSelection()?.SetHuntCaptureMode(mode);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }
    internal RuntimeCommandResult CommandBattleSetInsightTargetTyped(StringName targetId)
    {
        if (!IsBattleReady() || !IsBattleActive()) return RuntimeUnavailableTypedResult();
        GetBattleSelection()?.SetEquipmentInsightTarget(targetId);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal IReadOnlyList<BattlePredeterminedRollOption> GetPredeterminedRollOptions() =>
        IsBattleReady()
            ? Port.GetPredeterminedRollOptions()
            : System.Array.Empty<BattlePredeterminedRollOption>();

    internal IReadOnlyList<BattlePredeterminedRollAssignmentView>
        GetPredeterminedRollAssignments(StringName targetUnitId) =>
            IsBattleReady()
                ? Port.GetPredeterminedRollAssignments(targetUnitId)
                : System.Array.Empty<BattlePredeterminedRollAssignmentView>();

    internal void SetPredeterminedRollOptions(IReadOnlyList<BattlePredeterminedRollOption> options) =>
        GetBattleSelection()?.SetPredeterminedRollOptions(options);

    internal IReadOnlyList<BattlePredeterminedRollOption> GetCachedPredeterminedRollOptions() =>
        GetBattleSelection()?.GetCachedPredeterminedRollOptions()
        ?? System.Array.Empty<BattlePredeterminedRollOption>();

    internal void SetPredeterminedRollDialogOverrides(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        BattleState stateOverride,
        Func<BattleCommand, BattlePreview> previewOverride = null
    ) => GetBattleSelection()?.SetPredeterminedRollDialogOverrides(
        options,
        stateOverride,
        previewOverride
    );

    internal void ClearPredeterminedRollDialogOverrides() =>
        GetBattleSelection()?.ClearPredeterminedRollDialogOverrides();

    internal IReadOnlyList<BattlePredeterminedRollOptionItemView> BuildPredeterminedRollOptionItems(
        out int firstAvailableItemIndex
    )
    {
        IBattleSelectionSessionSurface selection = GetBattleSelection();
        if (selection == null)
        {
            firstAvailableItemIndex = -1;
            return System.Array.Empty<BattlePredeterminedRollOptionItemView>();
        }
        return selection.BuildPredeterminedRollOptionItems(out firstAvailableItemIndex);
    }

    internal IReadOnlyList<BattlePredeterminedRollTargetItemView> BuildPredeterminedRollTargetItems(
        int optionIndex,
        PredeterminedCheckKind kind,
        StringName previousTarget,
        BattleState fallbackState,
        out int selectedIndex
    )
    {
        IBattleSelectionSessionSurface selection = GetBattleSelection();
        if (selection == null)
        {
            selectedIndex = -1;
            return System.Array.Empty<BattlePredeterminedRollTargetItemView>();
        }
        return selection.BuildPredeterminedRollTargetItems(
            optionIndex,
            kind,
            previousTarget,
            fallbackState,
            out selectedIndex
        );
    }

    internal BattlePredeterminedRollOption GetPredeterminedRollOptionAt(int optionIndex) =>
        GetBattleSelection()?.GetPredeterminedRollOptionAt(optionIndex);

    internal StringName GetPredeterminedRollTargetIdAt(int targetItemIndex) =>
        GetBattleSelection()?.GetPredeterminedRollTargetIdAt(targetItemIndex)
        ?? new StringName("");

    internal int FindPredeterminedRollTargetIndex(StringName targetUnitId) =>
        GetBattleSelection()?.FindPredeterminedRollTargetIndex(targetUnitId) ?? -1;

    internal BattleCommand BuildPredeterminedRollCommand(
        int optionIndex,
        PredeterminedCheckKind checkKind,
        int targetItemIndex,
        BattleState fallbackState = null
    ) => GetBattleSelection()?.BuildPredeterminedRollCommand(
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
    ) => GetBattleSelection()?.PreviewPredeterminedRoll(
        optionIndex,
        checkKind,
        targetItemIndex,
        fallbackState,
        fallbackPreview
    );

    internal bool IsChoosingPreparedMovement() =>
        GetBattleSelection()?.IsChoosingPreparedMovement ?? false;

    internal void SyncPreparedMovementDock(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => GetBattleSelection()?.SyncPreparedMovementDock(actorId, dockEnabled, presentationBusy);

    internal bool TogglePreparedMovementSelection(
        StringName actorId,
        bool dockEnabled,
        bool presentationBusy
    ) => GetBattleSelection()?.TogglePreparedMovementSelection(
        actorId,
        dockEnabled,
        presentationBusy
    ) ?? false;

    internal bool CancelPreparedMovementSelection() =>
        GetBattleSelection()?.CancelPreparedMovementSelection() ?? false;

    internal BattlePreparedMovementHoverPreview PreviewPreparedMovementHover(
        StringName actorId,
        Vector2I coord,
        int distance,
        Func<BattleCommand, BattlePreview> fallbackPreview = null
    ) => GetBattleSelection()?.PreviewPreparedMovementHover(
        actorId,
        coord,
        distance,
        fallbackPreview
    );

    internal RuntimeCommandResult CommandBattleSetEquipmentSpellOptionTyped(bool enabled)
    {
        if (!IsBattleReady() || !IsBattleActive())
            return RuntimeUnavailableTypedResult();
        IBattleSelectionSessionSurface selection = GetBattleSelection();
        if (selection == null)
            return RuntimeUnavailableTypedResult();
        selection.SetSelectedEquipmentSpellOptionEnabled(enabled);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal RuntimeCommandResult CommandBattleSetPreparedSpellOptionTyped(bool enabled)
    {
        if (!IsBattleReady() || !IsBattleActive()) return RuntimeUnavailableTypedResult();
        var selection = GetBattleSelection();
        if (selection == null) return RuntimeUnavailableTypedResult();
        selection.SetSelectedPreparedSpellOptionEnabled(enabled);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal BattleEquipmentMeleeSelectionSnapshot GetSelectedEquipmentMeleeSelection() =>
        GetBattleSelection()?.GetSelectedEquipmentMeleeSelection()
        ?? BattleEquipmentMeleeSelectionSnapshot.Empty;

    internal RuntimeCommandResult CommandBattleSetEquipmentDischargeTyped(bool enabled)
    {
        if (!IsBattleReady() || !IsBattleActive())
            return RuntimeUnavailableTypedResult();
        IBattleSelectionSessionSurface selection = GetBattleSelection();
        if (selection == null)
            return RuntimeUnavailableTypedResult();
        selection.SetSelectedEquipmentDischargeEnabled(enabled);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal RuntimeCommandResult CommandBattleSetEquipmentMeleeBurstSegmentsTyped(int segments)
    {
        if (!IsBattleReady() || !IsBattleActive())
            return RuntimeUnavailableTypedResult();
        IBattleSelectionSessionSurface selection = GetBattleSelection();
        if (selection == null)
            return RuntimeUnavailableTypedResult();
        selection.SetSelectedEquipmentMeleeBurstSegments(segments);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal BattleEquipmentRangedAugmentSelectionSnapshot GetSelectedEquipmentRangedAugmentSelection() =>
        GetBattleSelection()?.GetSelectedEquipmentRangedAugmentSelection()
        ?? BattleEquipmentRangedAugmentSelectionSnapshot.Empty;

    internal RuntimeCommandResult CommandBattleSetEquipmentRangedAugmentModeTyped(
        BattleEquipmentRangedAugmentMode mode
    )
    {
        if (!IsBattleReady() || !IsBattleActive())
            return RuntimeUnavailableTypedResult();
        IBattleSelectionSessionSurface selection = GetBattleSelection();
        if (selection == null)
            return RuntimeUnavailableTypedResult();
        selection.SetSelectedEquipmentRangedAugmentMode(mode);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal RuntimeCommandResult CommandBattleConfirmEquipmentRangedScatterTyped()
    {
        if (!IsBattleReady() || !IsBattleActive())
            return RuntimeUnavailableTypedResult();
        IBattleSelectionSessionSurface selection = GetBattleSelection();
        if (selection == null)
            return RuntimeUnavailableTypedResult();
        BattleRefreshMode refreshMode = selection.ConfirmSelectedEquipmentRangedScatter();
        return CommandOkTyped("", refreshMode);
    }

    public IReadOnlyList<Vector2I> GetSelectedBattleSkillTargetCoords()
    {
        if (IsBattleInteractionBlocked())
            return EmptyVector2IArray();
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return EmptyVector2IArray();
        return DuplicateVector2IArray(
            battleSelection.GetSelectedBattleSkillTargetCoordsSnapshotPlain()
        );
    }

    public IReadOnlyList<StringName> GetSelectedBattleSkillTargetUnitIds()
    {
        if (IsBattleInteractionBlocked())
            return EmptyStringNameArray();
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return EmptyStringNameArray();
        return DuplicateStringNameArray(
            battleSelection.GetSelectedBattleSkillTargetUnitIdsSnapshotPlain()
        );
    }

    internal IReadOnlyList<Vector2I> GetSelectedBattleSkillTargetCoordsSnapshotPlain()
    {
        if (IsBattleInteractionBlocked())
            return System.Array.Empty<Vector2I>();
        IBattleSelectionSessionSurface battleSelection = GetBattleSelection();
        return battleSelection?.GetSelectedBattleSkillTargetCoordsSnapshotPlain()
            ?? System.Array.Empty<Vector2I>();
    }

    internal IReadOnlyList<StringName> GetSelectedBattleSkillTargetUnitIdsSnapshotPlain()
    {
        if (IsBattleInteractionBlocked())
            return System.Array.Empty<StringName>();
        IBattleSelectionSessionSurface battleSelection = GetBattleSelection();
        return battleSelection?.GetSelectedBattleSkillTargetUnitIdsSnapshotPlain()
            ?? System.Array.Empty<StringName>();
    }

    public IReadOnlyList<Vector2I> GetSelectedBattleSkillValidTargetCoords()
    {
        if (IsBattleInteractionBlocked())
            return EmptyVector2IArray();
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return EmptyVector2IArray();
        return DuplicateVector2IArray(
            battleSelection.GetSelectedBattleSkillValidTargetCoordsSnapshotPlain()
        );
    }

    public int GetSelectedBattleSkillRequiredCoordCount()
    {
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return 0;
        return battleSelection.GetSelectedBattleSkillRequiredCoordCount();
    }

    public BattlePreview GetSelectedBattleSkillPreview()
    {
        if (IsBattleInteractionBlocked())
            return null;
        var battleSelection = GetBattleSelection();
        return battleSelection?.GetSelectedBattleSkillPreview();
    }

    public BattlePreview PreviewSelectedBattleSkillAtCoord(Vector2I coord)
    {
        if (IsBattleInteractionBlocked())
            return null;
        var battleSelection = GetBattleSelection();
        return battleSelection?.PreviewSelectedBattleSkillAtCoord(coord);
    }

    public IReadOnlyList<Vector2I> GetBattleMovementReachableCoords()
    {
        if (!IsBattleReady() || !IsBattleActive())
            return EmptyVector2IArray();
        if (IsBattleInteractionBlocked())
            return EmptyVector2IArray();
        var activeUnit = GetManualActiveUnit();
        if (activeUnit == null)
            return EmptyVector2IArray();
        return DuplicateVector2IArray(Port.GetBattleMovementReachableCoords(activeUnit));
    }

    public IReadOnlyList<Vector2I> GetBattleBonusStepTargetCoords()
    {
        if (!IsBattleReady() || !IsBattleActive() || IsBattleInteractionBlocked())
            return EmptyVector2IArray();
        BattleState runtimeState = GetRuntimeBattleState();
        if (
            runtimeState == null
            || runtimeState.PhaseKind != BattlePhaseKind.ChoosingBonusStep
            || runtimeState.ModalStateKind != BattleModalStateKind.None
        )
            return EmptyVector2IArray();
        BattleUnitState activeUnit = GetRuntimeActiveUnit();
        if (
            activeUnit == null
            || !activeUnit.IsAlive()
            || activeUnit.ControlModeKind != BattleUnitControlMode.Manual
        )
            return EmptyVector2IArray();
        var coords = new List<Vector2I>();
        var seen = new HashSet<Vector2I>();
        foreach (BattleCommand command in BattleBonusStepRules.Candidates(runtimeState, activeUnit))
        {
            BattlePreview preview = Port.PreviewBattleCommand(command);
            try
            {
                if (preview?.allowed == true && seen.Add(command.target_coord))
                    coords.Add(command.target_coord);
            }
            finally
            {
                BattleRuntimeModule.DisposeBattlePreview(preview);
            }
        }
        return coords.Count == 0
            ? EmptyVector2IArray()
            : DuplicateVector2IArray(GameRuntimeBattleSelection.SortCoordsTyped(coords));
    }

    public IReadOnlyList<Vector2I> GetBattleOverlayTargetCoords()
    {
        if (!IsBattleReady())
            return EmptyVector2IArray();
        if (IsBattleInteractionBlocked())
            return EmptyVector2IArray();
        BattleState runtimeState = GetRuntimeBattleState();
        if (runtimeState?.PhaseKind == BattlePhaseKind.ChoosingBonusStep)
            return GetBattleBonusStepTargetCoords();
        if (Port.GetSelectedBattleSkillId() != "")
            return GetSelectedBattleSkillValidTargetCoords();
        return GetBattleMovementReachableCoords();
    }

    public string GetBattleActiveUnitName()
    {
        var activeUnit = GetBattleActiveUnit();
        if (activeUnit == null)
            return "无";
        return !string.IsNullOrEmpty(activeUnit.display_name)
            ? activeUnit.display_name
            : activeUnit.unit_id.ToString();
    }

    internal Dictionary GetBattleTerrainCounts()
    {
        var result = new Dictionary();
        foreach ((string terrainId, int count) in GetBattleTerrainCountsSnapshotTyped())
            result[terrainId] = count;
        return result;
    }

    internal IReadOnlyDictionary<string, int> GetBattleTerrainCountsSnapshotTyped()
    {
        var counts = new System.Collections.Generic.Dictionary<string, int>(
            StringComparer.Ordinal
        )
        {
            [BattleTerrainRules.ToStringName(BattleTerrainKind.Land).ToString()] = 0,
            [BattleTerrainRules.ToStringName(BattleTerrainKind.Forest).ToString()] = 0,
            [BattleTerrainRules.ToStringName(BattleTerrainKind.ShallowWater).ToString()] = 0,
            [BattleTerrainRules.ToStringName(BattleTerrainKind.FlowingWater).ToString()] = 0,
            [BattleTerrainRules.ToStringName(BattleTerrainKind.DeepWater).ToString()] = 0,
            [BattleTerrainRules.ToStringName(BattleTerrainKind.Mud).ToString()] = 0,
            [BattleTerrainRules.ToStringName(BattleTerrainKind.Spike).ToString()] = 0,
        };
        var battleState = GetBattleState();
        if (!IsBattleReady() || battleState == null)
            return counts;
        foreach (BattleCellState cellState in battleState.Cells())
        {
            if (cellState == null)
                continue;
            var terrainId = cellState.base_terrain.ToString();
            if (!counts.ContainsKey(terrainId))
                counts[terrainId] = 0;
            counts[terrainId] += 1;
        }
        return counts;
    }

    internal RuntimeCommandResult CommandBattleTickTyped(int tickCount)
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        if (tickCount <= 0)
            return CommandErrorTyped("推进 tick 必须大于 0。");
        var combinedBatch = new BattleEventBatch();
        for (int i = 0; i < Mathf.Max(tickCount, 0); i++)
        {
            if (!IsBattleActive())
                break;
            var runtimeState = GetRuntimeBattleState();
            if (runtimeState != null && runtimeState.ModalStateKind != BattleModalStateKind.None)
                break;
            BattleEventBatch batch = Port.AdvanceBattle(1);
            if (BatchHasUpdates(batch))
            {
                combinedBatch.MergeFrom(batch);
                ApplyBattleBatch(batch);
            }
        }
        if (BatchHasUpdates(combinedBatch))
            Port?.CaptureLastCommandBattlePresentationDelta(combinedBatch);
        return CommandOkTyped();
    }

    internal RuntimeCommandResult CommandBattleSelectSkillTyped(int slotIndex)
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return RuntimeUnavailableTypedResult();
        var selectResult = battleSelection.SelectBattleSkillSlotTyped(slotIndex);
        if (!selectResult.Ok)
        {
            return CommandErrorTyped(selectResult.Message);
        }
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal RuntimeCommandResult CommandBattleCycleVariantTyped(int step)
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return RuntimeUnavailableTypedResult();
        battleSelection.CycleSelectedBattleSkillOption(step);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal RuntimeCommandResult CommandBattleClearSkillTyped()
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        if (GetRuntimeBattleState()?.PhaseKind == BattlePhaseKind.ChoosingBonusStep)
            return CommandOkTyped("", IssueBattleCommand(new BattleCommand
            { CommandKind = BattleCommandKind.SkipBonusStep, unit_id = GetRuntimeBattleState().active_unit_id }));
        if (GetRuntimeBattleState()?.PhaseKind == BattlePhaseKind.ChoosingFacing)
        {
            BattleUnitState unit = GetRuntimeActiveUnit();
            if (unit == null || unit.GetCurrentAp() <= 0)
                return CommandErrorTyped("行动点已用完，请确认结束面向。");
            return CommandOkTyped("", IssueBattleCommand(new BattleCommand
            { CommandKind = BattleCommandKind.CancelFacing, unit_id = unit.unit_id }));
        }
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return RuntimeUnavailableTypedResult();
        battleSelection.ClearBattleSkillSelection(true);
        return CommandOkTyped("", BattleRefreshMode.Overlay);
    }

    internal RuntimeCommandResult CommandBattleMoveToTyped(Vector2I targetCoord)
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        if (GetRuntimeBattleState()?.PhaseKind == BattlePhaseKind.ChoosingBonusStep)
            return CommandOkTyped("", IssueBattleCommand(new BattleCommand
            { CommandKind = BattleCommandKind.BonusStep, unit_id = GetRuntimeBattleState().active_unit_id, target_coord = targetCoord }));
        if (GetRuntimeBattleState()?.PhaseKind == BattlePhaseKind.ChoosingFacing)
        {
            BattleUnitState unit = GetRuntimeActiveUnit();
            return ConfirmBattleFacing(targetCoord * 2 - BattleFacingRules.CenterTwice(unit));
        }
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return RuntimeUnavailableTypedResult();
        var battleRefreshMode = battleSelection.AttemptBattleMoveTo(targetCoord);
        if (battleRefreshMode == BattleRefreshMode.Error)
            return CommandErrorTyped(GetRuntimeStatusText("当前技能无法施放。"));
        return CommandOkTyped("", battleRefreshMode);
    }

    internal RuntimeCommandResult CommandBattlePreparedMoveToTyped(Vector2I destination)
    {
        if (!IsBattleReady()) return RuntimeUnavailableTypedResult();
        if (!IsBattleActive()) return CommandErrorTyped("当前没有进行中的战斗。");
        string blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason)) return CommandErrorTyped(blockReason);
        BattleUnitState actor = GetManualActiveUnit();
        if (actor == null) return CommandErrorTyped("登船步需要自身正常行动。");
        var command = new BattleCommand { CommandKind = BattleCommandKind.PreparedMove,
            unit_id = actor.unit_id, target_coord = destination };
        BattlePreview preview = Port.PreviewBattleCommand(command);
        if (preview?.allowed != true)
            return CommandErrorTyped("当前登船落点不可用。");
        GetBattleSelection()?.CancelPreparedMovementSelection();
        return CommandOkTyped("", IssueBattleCommand(command));
    }

    internal RuntimeCommandResult CommandBattlePrepareRollTyped(
        string optionId,
        PredeterminedCheckKind checkKind,
        StringName targetUnitId
    )
    {
        if (!IsBattleReady()) return RuntimeUnavailableTypedResult();
        if (!IsBattleActive()) return CommandErrorTyped("当前没有进行中的战斗。");
        string blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason)) return CommandErrorTyped(blockReason);
        BattleState state = GetRuntimeBattleState();
        if (state == null || state.active_unit_id == "" || string.IsNullOrEmpty(optionId) || targetUnitId == "")
            return CommandErrorTyped("请选择可用预兆槽和目标。");
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.PrepareRoll,
            unit_id = state.active_unit_id,
            target_unit_id = targetUnitId,
        };
        command.SetPredeterminedRollSelection(
            new BattlePredeterminedRollSelection(optionId, checkKind)
        );
        return CommandOkTyped("", IssueBattleCommand(command));
    }

    internal RuntimeCommandResult CommandBattleBonusStepToTyped(Vector2I destination)
    {
        if (!IsBattleReady()) return RuntimeUnavailableTypedResult();
        if (!IsBattleActive()) return CommandErrorTyped("当前没有进行中的战斗。");
        string blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason)) return CommandErrorTyped(blockReason);
        BattleState state = GetRuntimeBattleState();
        if (state == null || state.active_unit_id == "")
            return CommandErrorTyped("当前没有可执行撤步的单位。");
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.BonusStep,
            unit_id = state.active_unit_id,
            target_coord = destination,
        };
        return CommandOkTyped("", IssueBattleCommand(command));
    }

    internal RuntimeCommandResult CommandBattleSkipBonusStepTyped()
    {
        if (!IsBattleReady()) return RuntimeUnavailableTypedResult();
        if (!IsBattleActive()) return CommandErrorTyped("当前没有进行中的战斗。");
        string blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason)) return CommandErrorTyped(blockReason);
        BattleState state = GetRuntimeBattleState();
        if (state == null || state.active_unit_id == "")
            return CommandErrorTyped("当前没有可跳过撤步的单位。");
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.SkipBonusStep,
            unit_id = state.active_unit_id,
        };
        return CommandOkTyped("", IssueBattleCommand(command));
    }

    internal RuntimeCommandResult CommandBattleMoveDirectionTyped(Vector2I direction)
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        if (direction == Vector2I.Zero)
            return CommandErrorTyped("战斗移动方向不能为空。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        if (GetRuntimeBattleState()?.PhaseKind == BattlePhaseKind.ChoosingBonusStep)
        {
            var actor = GetRuntimeActiveUnit();
            return CommandOkTyped("", IssueBattleCommand(new BattleCommand
            { CommandKind = BattleCommandKind.BonusStep, unit_id = actor.unit_id, target_coord = actor.GetAnchorCoord() + direction }));
        }
        if (GetRuntimeBattleState()?.PhaseKind == BattlePhaseKind.ChoosingFacing)
            return ConfirmBattleFacing(direction);
        var battleRefreshMode = AttemptBattleMove(direction);
        if (battleRefreshMode == BattleRefreshMode.Error)
            return CommandErrorTyped(GetRuntimeStatusText("当前技能无法施放。"));
        return CommandOkTyped("", battleRefreshMode);
    }

    internal bool HasConfirmableMultiTargetSelection() =>
        IsBattleReady()
        && IsBattleActive()
        && !IsBattleInteractionBlocked()
        && GetBattleSelection() is GameRuntimeBattleSelection selection
        && selection.HasConfirmableMultiTargetSelection();

    internal RuntimeCommandResult CommandBattleConfirmMultiTargetTyped()
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        if (GetBattleSelection() is not GameRuntimeBattleSelection selection)
            return RuntimeUnavailableTypedResult();
        if (!selection.HasConfirmableMultiTargetSelection())
            return CommandErrorTyped("当前没有可确认的多目标施法。");
        BattleRefreshMode refreshMode = selection.ConfirmSelectedMultiTargetSkill();
        if (refreshMode == BattleRefreshMode.Error)
            return CommandErrorTyped(GetRuntimeStatusText("当前多目标技能无法施放。"));
        return CommandOkTyped("", refreshMode);
    }

    internal RuntimeCommandResult CommandBattleWaitOrResolveTyped()
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        return ResolveActiveBattleTyped();
    }

    internal bool CanCancelActiveUnitCast() => ResolveCancelCastCandidate("") != null;

    internal string GetActiveUnitPendingCastLabel()
    {
        BattleUnitState candidate = ResolveCancelCastCandidate("");
        if (candidate?.pending_cast == null)
            return "";
        string skillName = Port?.GetSkillDisplayName(candidate.pending_cast.SkillId) ?? "";
        return string.IsNullOrWhiteSpace(skillName) ? "取消读条" : $"取消读条：{skillName}";
    }

    internal StringName GetCancelCastTargetUnitId() =>
        ResolveCancelCastCandidate("")?.unit_id ?? new StringName("");

    internal BattleReportSummary BuildBattleReportSummary(
        bool isRetreat = false,
        string battleName = ""
    )
    {
        BattleState battleState = GetRuntimeBattleState() ?? GetBattleState();
        BattleResolutionResult resolutionResult = Port?.GetBattleResolutionResult();
        return BattleReportSummary.Build(
            battleState,
            resolutionResult,
            isRetreat: isRetreat,
            battleName: battleName
        );
    }

    internal RuntimeCommandResult CommandBattleCancelCastTyped(StringName unitId)
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        BattleUnitState unitState = ResolveCancelCastUnit(unitId);
        if (unitState == null)
            return CommandErrorTyped("未找到可取消读条的单位。");
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.CancelCast,
            unit_id = unitState.unit_id,
        };
        BattlePreview preview = Port.PreviewBattleCommand(command);
        try
        {
            if (preview == null || !preview.allowed)
                return CommandErrorTyped(FirstPreviewLogLine(preview, "当前没有可取消的读条。"));
        }
        finally
        {
            BattleRuntimeModule.DisposeBattlePreview(preview);
        }
        BattleEventBatch batch = Port.IssueBattleCommand(command);
        Port.CaptureLastCommandBattlePresentationDelta(batch);
        ApplyBattleBatch(batch);
        return CommandOkTyped("", BattleRefreshMode.Full);
    }

    internal RuntimeCommandResult CommandBattleRetreatTyped()
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        if (IsBattleFinished())
            return ResolveActiveBattleTyped();

        BattleState battleState = GetRuntimeBattleState();
        if (battleState == null || battleState.IsEmpty())
            return CommandErrorTyped("当前没有进行中的战斗。");

        BattleFinalDecision retreatDecision = BuildRetreatFinalDecision(battleState);
        BattleResolutionResult retreatResolution = BuildRetreatResolutionResult(
            battleState,
            retreatDecision
        );

        BattleObjectiveRuntimeState previousObjective =
            battleState.ObjectiveRuntimeState?.DuplicateState();
        BattleFinalDecision previousDecision = battleState.FinalDecision?.DuplicateState();
        BattlePhaseKind previousPhase = battleState.PhaseKind;
        StringName previousActiveUnitId = battleState.active_unit_id;
        BattleModalStateKind previousModalState = battleState.ModalStateKind;
        bool previousFrozen = battleState.timeline?.frozen == true;
        var previousReadyUnitIds = battleState.timeline?.ready_unit_ids != null
            ? new List<StringName>(battleState.timeline.ready_unit_ids)
            : new List<StringName>();

        if (battleState.ObjectiveRuntimeState != null && battleState.FinalDecision == null)
            battleState.TryLatchFinalDecision(retreatDecision);
        battleState.ModalStateKind = BattleModalStateKind.None;
        battleState.PhaseKind = BattlePhaseKind.BattleEnded;
        battleState.active_unit_id = "";
        if (battleState.timeline != null)
        {
            battleState.timeline.frozen = true;
            battleState.timeline.ready_unit_ids.Clear();
        }
        battleState.AppendLogEntry("己方选择撤退，退出本次战斗。");

        bool finalized = Port.FinalizeBattleResolution(retreatResolution);
        if (!finalized)
        {
            battleState.RestoreObjectiveState(previousObjective, previousDecision);
            battleState.PhaseKind = previousPhase;
            battleState.active_unit_id = previousActiveUnitId;
            battleState.ModalStateKind = previousModalState;
            if (battleState.timeline != null)
            {
                battleState.timeline.frozen = previousFrozen;
                battleState.timeline.ready_unit_ids.Clear();
                foreach (StringName readyUnitId in previousReadyUnitIds)
                    battleState.timeline.ready_unit_ids.Add(readyUnitId);
            }
            return CommandErrorTyped("撤退结算失败，已保留当前战斗状态以便重试。");
        }

        Port.ConsumeBattleResolutionResult();
        GetBattleSelection()?.ResetForBattleEnd();
        return CommandOkTyped("已从战斗中撤退。", BattleRefreshMode.Full);
    }

    internal RuntimeCommandResult CommandBattleInspectTyped(Vector2I coord)
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        if (!IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        if (TryOpenCharacterInfoAtBattleCoord(coord))
            return CommandOkTyped();
        return CommandErrorTyped("该战斗格没有可查看单位。");
    }

    private BattleUnitState ResolveCancelCastCandidate(StringName unitId)
    {
        if (!IsBattleReady() || !IsBattleActive() || IsBattleInteractionBlocked())
            return null;
        BattleState battleState = GetRuntimeBattleState();
        if (battleState == null || battleState.PhaseKind == BattlePhaseKind.BattleEnded)
            return null;
        BattleUnitState candidate = ResolveCancelCastUnit(unitId);
        if (!IsManuallyCancellableCastUnit(battleState, candidate))
            return null;
        BattlePreview preview = Port.PreviewBattleCommand(
            new BattleCommand
            {
                CommandKind = BattleCommandKind.CancelCast,
                unit_id = candidate.unit_id,
            }
        );
        try
        {
            return preview?.allowed == true ? candidate : null;
        }
        finally
        {
            BattleRuntimeModule.DisposeBattlePreview(preview);
        }
    }

    private static bool IsManuallyCancellableCastUnit(
        BattleState battleState,
        BattleUnitState unitState
    ) =>
        battleState != null
        && unitState != null
        && unitState.IsAlive()
        && unitState.HasPendingCast()
        && unitState.pending_cast?.IsWindup != true
        && unitState.ControlModeKind == BattleUnitControlMode.Manual
        && battleState.ally_unit_ids.Contains(unitState.unit_id);

    private BattleUnitState ResolveCancelCastUnit(StringName unitId)
    {
        BattleState battleState = GetRuntimeBattleState();
        if (battleState == null)
            return null;
        StringName normalizedUnitId = ProgressionDataUtils.to_string_name(unitId);
        if (normalizedUnitId != "")
        {
            battleState.TryGetUnitTyped(normalizedUnitId, out BattleUnitState explicitUnit);
            return explicitUnit;
        }
        BattleUnitState activeUnit = GetRuntimeActiveUnit();
        if (IsManuallyCancellableCastUnit(battleState, activeUnit))
            return activeUnit;
        if (Port != null)
        {
            Vector2I selectedCoord = Port.GetBattleSelectedCoord();
            if (battleState.ContainsCell(selectedCoord))
            {
                BattleUnitState selectedUnit = Port.GetBattleUnitAtCoord(
                    battleState,
                    selectedCoord
                );
                if (IsManuallyCancellableCastUnit(battleState, selectedUnit))
                    return selectedUnit;
            }
        }
        BattleUnitState onlyCandidate = null;
        foreach (BattleUnitState unitState in battleState.GetUnitsTyped())
        {
            if (!IsManuallyCancellableCastUnit(battleState, unitState))
                continue;
            if (onlyCandidate != null)
                return null;
            onlyCandidate = unitState;
        }
        return onlyCandidate;
    }

    private static BattleFinalDecision BuildRetreatFinalDecision(BattleState battleState)
    {
        BattleObjectiveMode objectiveMode =
            battleState?.ObjectiveRuntimeState?.Mode ?? BattleObjectiveMode.Elimination;
        if (objectiveMode == BattleObjectiveMode.Unknown)
            objectiveMode = BattleObjectiveMode.Elimination;
        BattleEndReasonKind endReason = objectiveMode switch
        {
            BattleObjectiveMode.Elimination => BattleEndReasonKind.EliminationAlliesDefeated,
            BattleObjectiveMode.Boss => BattleEndReasonKind.BossPartyDefeated,
            BattleObjectiveMode.Rescue => BattleEndReasonKind.RescuePartyDefeated,
            BattleObjectiveMode.Escape => BattleEndReasonKind.EscapeRequiredUnitDefeated,
            BattleObjectiveMode.Escort => BattleEndReasonKind.EscortPartyDefeated,
            BattleObjectiveMode.Defense => BattleEndReasonKind.DefensePartyDefeated,
            BattleObjectiveMode.Intercept => BattleEndReasonKind.InterceptPartyDefeated,
            BattleObjectiveMode.NodeOperation => BattleEndReasonKind.NodeOperationPartyDefeated,
            BattleObjectiveMode.Control => BattleEndReasonKind.ControlPartyDefeated,
            _ => BattleEndReasonKind.EliminationAlliesDefeated,
        };
        int decisionTu = Math.Max(battleState?.timeline?.current_tu ?? 0, 0);
        return new BattleFinalDecision(
            objectiveMode,
            BattleOutcomeKind.PlayerFailure,
            endReason,
            decisionTu
        );
    }

    private static BattleResolutionResult BuildRetreatResolutionResult(
        BattleState battleState,
        BattleFinalDecision retreatDecision
    )
    {
        var result = new BattleResolutionResult
        {
            battle_id = battleState?.battle_id ?? "",
            seed = battleState?.seed ?? 0,
            world_coord = battleState?.world_coord ?? Vector2I.Zero,
            encounter_anchor_id = battleState?.encounter_anchor_id ?? "",
            terrain_profile_id = battleState?.terrain_profile_id ?? "default",
        };
        result.SetFinalDecision(retreatDecision);
        result.SetLootEntries(System.Array.Empty<BattleLootEntry>());
        result.SetOverflowEntries(System.Array.Empty<BattleLootEntry>());
        return result;
    }

    private static string FirstPreviewLogLine(BattlePreview preview, string fallback)
    {
        if (preview != null)
        {
            foreach (string line in preview.LogLinesTyped)
            {
                if (!string.IsNullOrEmpty(line))
                    return line;
            }
        }
        return fallback ?? "";
    }

    internal RuntimeCommandResult ResetBattleFocusTyped()
    {
        if (!IsBattleReady())
            return RuntimeUnavailableTypedResult();
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
            return CommandErrorTyped(blockReason);
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return RuntimeUnavailableTypedResult();
        return CommandOkTyped("", battleSelection.ResetBattleMovement());
    }

    public void StartBattle(EncounterAnchorData encounterAnchor)
    {
        if (!IsBattleReady() || encounterAnchor == null)
            return;
        GetBattleSelection()?.ResetForBattleEnd();
        Port.PrepareBattleStart(encounterAnchor);
        StringName startState = Port.BeginBattleStart(
            encounterAnchor,
            BuildBattleSeed(encounterAnchor),
            BuildBattleStartContext(encounterAnchor)
        );
        if (startState == "failed")
            return;
    }

    internal RuntimeCommandResult ResolveActiveBattleTyped()
    {
        if (!IsBattleReady() || !IsBattleActive())
            return CommandErrorTyped("当前没有进行中的战斗。");
        if (!IsBattleFinished())
        {
            if (
                GetBattleSelection() is GameRuntimeBattleSelection selection
                && selection.HasConfirmableMultiTargetSelection()
            )
            {
                BattleRefreshMode refreshMode = selection.ConfirmSelectedMultiTargetSkill();
                if (refreshMode == BattleRefreshMode.Error)
                    return CommandErrorTyped(GetRuntimeStatusText("当前多目标技能无法施放。"));
                return CommandOkTyped("", refreshMode);
            }
            var waitCommand = BuildWaitCommand();
            if (waitCommand == null)
            {
                UpdateStatus("当前尚未到可操作单位或战斗结果未结算。");
                return CommandErrorTyped("当前尚未到可操作单位或战斗结果未结算。");
            }
            IssueBattleCommand(waitCommand);
            return CommandOkTyped();
        }
        BattleResolutionResult battleResolutionResult = Port.GetBattleResolutionResult();
        if (battleResolutionResult == null)
        {
            UpdateStatus("战斗已结束，但缺少正式结算结果。");
            return CommandErrorTyped("战斗已结束，但缺少正式结算结果。");
        }
        bool finalized = Port.FinalizeBattleResolution(battleResolutionResult);
        if (!finalized)
            return CommandErrorTyped("战斗结算失败，已保留当前战斗状态以便重试。");
        Port.ConsumeBattleResolutionResult();
        GetBattleSelection()?.ResetForBattleEnd();
        return CommandOkTyped();
    }

    internal BattleRefreshMode AttemptBattleMove(Vector2I direction)
    {
        if (!IsBattleReady() || !IsBattleActive())
            return BattleRefreshMode.Full;
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
        {
            UpdateStatus(blockReason);
            return BattleRefreshMode.Overlay;
        }
        var activeUnit = GetManualActiveUnit();
        if (activeUnit == null)
        {
            UpdateStatus("当前没有可手动操作的单位。");
            return BattleRefreshMode.Overlay;
        }
        var battleSelection = GetBattleSelection();
        if (battleSelection == null)
            return BattleRefreshMode.Full;
        return battleSelection.AttemptBattleMoveTo(
            activeUnit.GetAnchorCoord() + direction
        );
    }

    public void OnBattleCellClicked(Vector2I coord)
    {
        if (!IsBattleReady() || !IsBattleActive())
            return;
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
        {
            UpdateStatus(blockReason);
            return;
        }
        var battleSelection = GetBattleSelection();
        if (battleSelection != null)
            battleSelection.AttemptBattleMoveTo(coord);
    }

    public void OnBattleCellRightClicked(Vector2I coord)
    {
        if (!IsBattleReady() || !IsBattleActive())
            return;
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
        {
            UpdateStatus(blockReason);
            return;
        }
        if (TryOpenCharacterInfoAtBattleCoord(coord))
            return;
        UpdateStatus("该战斗格没有可查看单位。");
    }

    public void OnBattleSkillSlotSelected(int index)
    {
        if (!IsBattleReady())
            return;
        var blockReason = GetBattleInteractionBlockReason();
        if (!string.IsNullOrEmpty(blockReason))
        {
            UpdateStatus(blockReason);
            return;
        }
        var battleSelection = GetBattleSelection();
        if (battleSelection != null)
            battleSelection.SelectBattleSkillSlotTyped(index);
    }

    public void ApplyBattleBatch(BattleEventBatch batch)
    {
        if (batch == null)
            return;
        CapturePendingPromotionPrompt(batch.ProgressionDeltasTyped);
        RefreshBattleRuntimeState();
        Port?.RecordCommandBattleBatch(batch);
        if (batch.LogLinesTyped.Count > 0)
            UpdateStatus(batch.LogLinesTyped[batch.LogLinesTyped.Count - 1]);
        var battleState = GetBattleState();
        if (
            HasPendingPromotionPrompt()
            && battleState != null
            && battleState.ModalStateKind == BattleModalStateKind.PromotionChoice
        )
            SetActiveModalKind(RuntimeModalKind.Promotion);
        if (IsBattleFinished())
            ResolveActiveBattleTyped();
    }

    public void RefreshBattleRuntimeState()
    {
        if (!IsBattleReady())
            return;
        var battleSelection = GetBattleSelection();
        if (battleSelection != null)
            battleSelection.SyncSelectedBattleSkillState();
        var battleState = GetRuntimeBattleState();
        if (battleState == null || battleState.IsEmpty())
        {
            battleSelection?.ResetForBattleEnd();
            SetBattleState(null);
            SetBattleSelectedCoord(new Vector2I(-1, -1));
            return;
        }
        SetBattleState(battleState);
        if (
            Port.GetBattleSelectedCoord() == new Vector2I(-1, -1)
            || !battleState.ContainsCell(Port.GetBattleSelectedCoord())
        )
            SetBattleSelectedCoord(GetDefaultBattleSelectedCoord());
    }

    public int BuildBattleSeed(EncounterAnchorData encounterAnchor)
    {
        if (encounterAnchor == null)
            return 0;
        return _battleSeedSource.NextSeed(encounterAnchor);
    }

    public BattleState GetRuntimeBattleState()
    {
        return Port?.GetRuntimeBattleState();
    }

    public bool IsBattleFinished()
    {
        var runtimeState = GetRuntimeBattleState();
        return runtimeState != null && runtimeState.PhaseKind == BattlePhaseKind.BattleEnded;
    }

    public BattleUnitState GetRuntimeActiveUnit()
    {
        var runtimeState = GetRuntimeBattleState();
        if (runtimeState == null || runtimeState.active_unit_id == "")
            return null;
        return runtimeState.GetUnit(runtimeState.active_unit_id);
    }

    public BattleUnitState GetManualActiveUnit()
    {
        var runtimeState = GetRuntimeBattleState();
        var activeUnit = GetRuntimeActiveUnit();
        if (runtimeState == null || activeUnit == null)
            return null;
        if (runtimeState.PhaseKind != BattlePhaseKind.UnitActing)
            return null;
        if (runtimeState.ModalStateKind != BattleModalStateKind.None)
            return null;
        if (activeUnit.ControlModeKind != BattleUnitControlMode.Manual)
            return null;
        return activeUnit;
    }

    public BattleUnitState GetRuntimeUnitAtCoord(Vector2I coord)
    {
        var runtimeState = GetRuntimeBattleState();
        if (runtimeState == null || Port == null)
            return null;
        var unit = Port.GetBattleUnitAtCoord(runtimeState, coord);
        return BattleObservationRules.IsKnownToPlayer(runtimeState, unit) ? unit : null;
    }

    public BattleCommand BuildWaitCommand()
    {
        bool choosingFacing = GetRuntimeBattleState()?.PhaseKind == BattlePhaseKind.ChoosingFacing;
        bool choosingBonusStep = GetRuntimeBattleState()?.PhaseKind == BattlePhaseKind.ChoosingBonusStep;
        var activeUnit = choosingFacing || choosingBonusStep ? GetRuntimeActiveUnit() : GetManualActiveUnit();
        if (activeUnit == null)
            return null;
        return new BattleCommand
        {
            CommandKind = choosingBonusStep ? BattleCommandKind.SkipBonusStep
                : choosingFacing ? BattleCommandKind.ConfirmFacing : BattleCommandKind.Wait,
            unit_id = activeUnit.unit_id,
            Facing = activeUnit.Facing,
        };
    }

    private RuntimeCommandResult ConfirmBattleFacing(Vector2I direction)
    {
        BattleUnitState unit = GetRuntimeActiveUnit();
        if (unit == null || !unit.IsAlive() || unit.ControlModeKind != BattleUnitControlMode.Manual)
            return CommandErrorTyped("当前没有可选择面向的单位。");
        return CommandOkTyped("", IssueBattleCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.ConfirmFacing,
            unit_id = unit.unit_id,
            Facing = BattleFacingRules.FaceVector(direction, unit.Facing),
        }));
    }

    internal BattleRefreshMode IssueBattleCommand(BattleCommand command)
    {
        if (command == null)
            return BattleRefreshMode.Overlay;
        if (Port == null)
            return BattleRefreshMode.Overlay;
        BattleEventBatch batch = Port.IssueBattleCommand(command);
        if (
            command.CommandKind == BattleCommandKind.Skill
            && DidSkillCommandExecute(command, batch)
        )
            ClearBattleSelectionTargets();
        Port.CaptureLastCommandBattlePresentationDelta(batch);
        ApplyBattleBatch(batch);
        return BattleRefreshMode.Full;
    }

    internal void CapturePendingPromotionPrompt(
        IReadOnlyList<CharacterProgressionDelta> progressionDeltas
    )
    {
        if (progressionDeltas == null)
            return;
        foreach (CharacterProgressionDelta delta in progressionDeltas)
        {
            if (delta == null || !delta.needs_promotion_modal)
                continue;
            SetPendingPromotionPrompt(BuildPromotionPrompt(delta));
            if (HasPendingPromotionPrompt())
                return;
        }
    }

    internal GameRuntimePromotionPromptContext BuildPromotionPrompt(
        CharacterProgressionDelta delta,
        string selectionHint = "确认后将在战斗中立即生效。"
    )
    {
        if (delta == null || delta.PendingProfessionChoicesTyped.Count == 0)
            return GameRuntimePromotionPromptContext.Empty;
        var memberId = delta.member_id;
        IGameRuntimeBattleSessionPort port = Port;
        if (port == null
            || !port.TryGetMemberHealthGrowthContext(
                memberId,
                out CharacterHealthGrowthContext health
            )
            || health.RacialHitDieCount <= 0
            || health.RacialHitDieSides <= 0)
            return GameRuntimePromotionPromptContext.Empty;
        string memberName = port.GetMemberDisplayName(memberId) ?? memberId.ToString();
        var choiceEntries = new List<GameRuntimePromotionChoiceContext>();
        foreach (PendingProfessionChoice choiceObj in delta.PendingProfessionChoicesTyped)
        {
            if (choiceObj?.DefaultSelection?.IsWellFormed != true)
                continue;
            foreach (StringName pid in choiceObj.CandidateProfessionIdsTyped)
            {
                if (pid == "")
                    continue;
                if (!choiceObj.TryGetTargetRank(pid, out int targetRank))
                    continue;
                if (targetRank <= 0 || choiceObj.DefaultSelection.TargetRank != targetRank)
                    continue;
                if (
                    !port.TryGetProfessionDefinition(
                        pid,
                        out ProfessionDefinition professionDef
                    )
                )
                    continue;
                var grantedSkillIds = new List<StringName>();
                var grantedSkills = professionDef.GetGrantedSkillsForRank(targetRank);
                foreach (ProfessionGrantedSkillDefinition skillObj in grantedSkills)
                {
                    if (skillObj != null && skillObj.SkillId != "")
                        grantedSkillIds.Add(skillObj.SkillId);
                }
                choiceEntries.Add(
                    new GameRuntimePromotionChoiceContext(
                        pid,
                        !string.IsNullOrEmpty(professionDef.DisplayName)
                            ? professionDef.DisplayName
                            : pid.ToString(),
                        $"职业等级 {targetRank}\n成长技能：{port.GetSkillDisplayName(choiceObj.DefaultSelection.GrowthTriggerSkillId)}",
                        professionDef.Description,
                        grantedSkillIds,
                        selectionHint + FormatPromotionRequirementProgress(choiceObj.RequirementProgress)
                            + "\n职业核心：" + string.Join("、", choiceObj.DefaultSelection.AssignedCoreSkillIds.Select(port.GetSkillDisplayName))
                            + (choiceObj.DefaultSelection.QualifierSkillIds.Count > 0
                                ? "\n资格技能：" + string.Join("、", choiceObj.DefaultSelection.QualifierSkillIds.Select(port.GetSkillDisplayName)) : "")
                            + $"\n生命上限：{health.RacialHitDieCount}d{health.RacialHitDieSides}（种族）+ 1d{professionDef.HitDieSides}（职业）+ 2 × 自身体质修正，至少增加 1。"
                            + "\n授予技能：" + (grantedSkillIds.Count == 0 ? "无" : string.Join("、", grantedSkillIds.Select(port.GetSkillDisplayName))),
                        choiceObj.DefaultSelection
                    )
                );
            }
        }
        return choiceEntries.Count > 0
            ? new GameRuntimePromotionPromptContext(memberId, memberName, choiceEntries)
            : GameRuntimePromotionPromptContext.Empty;
    }

    internal IReadOnlyDictionary<string, object> BuildPromotionPromptPlain(
        CharacterProgressionDelta delta,
        string selectionHint = "确认后将在战斗中立即生效。"
    ) => BuildPromotionPrompt(delta, selectionHint).ToPlainSnapshot();

    private static string FormatPromotionRequirementProgress(PromotionRequirementProgress progress)
    {
        if (progress == null) return "";
        var lines = new List<string>
        {
            $"本次未消费成长技能：Lv.{progress.TriggerLevel} / 基础门槛 Lv.{progress.TriggerMilestoneLevel}。",
        };
        foreach (PromotionTagRequirementProgress rule in progress.TagRequirements)
        {
            string label = rule.Requirement.RequirePreviousProfessionPromotion ? "旧核心深修"
                : rule.Requirement.SelectionRoleKind == TagRequirementSelectionRole.Qualifier ? "已学资格技能"
                : "合格职业核心";
            lines.Add($"{label}：当前 {rule.CurrentCount}，本次方案 {rule.ProjectedCount} / {rule.Requirement.Count}，差 {rule.Deficit}。"
                + (rule.Requirement.RequirePreviousProfessionPromotion
                    ? $" 须此前用于本职业晋升、当前等级与上限均至少 {rule.Requirement.MinSkillLevel} 且练满；本次成长技能不计入。" : ""));
        }
        return "\n" + string.Join("\n", lines);
    }

    public Vector2I GetDefaultBattleSelectedCoord()
    {
        var activeUnit = GetBattleActiveUnit();
        if (activeUnit != null && BattleObservationRules.IsKnownToPlayer(GetBattleState(), activeUnit))
            return activeUnit.GetAnchorCoord();
        var battleState = GetBattleState();
        if (battleState != null)
        {
            foreach (StringName allyUnitId in battleState.ally_unit_ids)
            {
                var unit = GetBattleUnitById(allyUnitId);
                if (unit != null)
                    return unit.GetAnchorCoord();
            }
        }
        return Vector2I.Zero;
    }

    public BattleUnitState GetBattleUnitById(StringName unitId)
    {
        var battleState = GetBattleState();
        if (battleState == null || unitId == "")
            return null;
        return battleState.GetUnit(unitId);
    }

    public BattleUnitState GetBattleUnitAtCoord(Vector2I coord)
    {
        var battleState = GetBattleState();
        if (battleState == null || Port == null)
            return null;
        var unit = Port.GetBattleUnitAtCoord(battleState, coord);
        return BattleObservationRules.IsKnownToPlayer(battleState, unit) ? unit : null;
    }

    public BattleUnitState GetBattleActiveUnit()
    {
        var battleState = GetBattleState();
        if (battleState == null)
            return null;
        return GetBattleUnitById(battleState.active_unit_id);
    }

    public string GetBattleUnitTypeLabel(string unitId)
    {
        var battleState = GetBattleState();
        if (battleState == null)
            return "战斗单位";
        foreach (StringName allyUnitId in battleState.ally_unit_ids)
        {
            if (allyUnitId.ToString() == unitId)
                return "己方单位";
        }
        foreach (StringName enemyUnitId in battleState.enemy_unit_ids)
        {
            if (enemyUnitId.ToString() == unitId)
                return "敌方单位";
        }
        return "战斗单位";
    }

    internal Dictionary BuildBattleStartContext(EncounterAnchorData encounterAnchor)
    {
        var context = new Dictionary
        {
            ["world_coord"] =
                encounterAnchor != null
                    ? encounterAnchor.world_coord
                    : Port?.GetPlayerCoord() ?? Vector2I.Zero,
        };
        context["battle_terrain_profile"] = ResolveBattleTerrainProfile(encounterAnchor).ToString();
        context["validate_spawn_reachability"] = false;
        if (Port != null)
        {
            context["world_step"] = Port.GetWorldStep();
            var tags = new GStringNameArray();
            if (WorldTimeSystem.IsNightStep(Port.GetWorldStep())) tags.Add("night");
            if (WorldTimeSystem.IsDawnStep(Port.GetWorldStep())) tags.Add("dawn");
            foreach (StringName tag in Port.GetBattleEnvironmentTags((Vector2I)context["world_coord"])) tags.Add(tag);
            context["global_environment_tags"] = tags;
        }
        return context;
    }

    public StringName ResolveBattleTerrainProfile(EncounterAnchorData encounterAnchor)
    {
        if (encounterAnchor == null)
            return "default";
        var regionTag = encounterAnchor.region_tag.ToString().StripEdges().ToLower(System.Globalization.CultureInfo.GetCultureInfo(""));
        switch (regionTag)
        {
            case "canyon":
            case "north_wilds":
            case "south_wilds":
                return "canyon";
            case "narrow_assault":
                return "narrow_assault";
            case "holdout_push":
                return "holdout_push";
            default:
                return "default";
        }
    }

    private IBattleSelectionSessionSurface GetBattleSelection()
    {
        return Port?.GetBattleSelection();
    }

    private bool IsBattleReady()
    {
        return Port != null && GetBattleSelection() != null;
    }

    private string GetRuntimeStatusText(string fallbackMessage)
    {
        if (Port != null)
        {
            string statusText = Port.GetStatusText();
            if (!string.IsNullOrEmpty(statusText))
                return statusText;
        }
        return fallbackMessage;
    }

    private RuntimeCommandResult CommandOkTyped(
        string message = "",
        BattleRefreshMode battleRefreshMode = BattleRefreshMode.None
    )
    {
        return RuntimeCommandResult.Success(
            message ?? "",
            RuntimeCommandCode.Ok,
            battleRefreshMode
        );
    }

    private RuntimeCommandResult CommandErrorTyped(string message)
    {
        return RuntimeCommandResult.Failure(
            message ?? "",
            RuntimeCommandCode.InvalidState
        );
    }

    private RuntimeCommandResult RuntimeUnavailableTypedResult()
    {
        return RuntimeCommandResult.Failure(
            RuntimeUnavailableMessage,
            RuntimeCommandCode.RuntimeUnavailable
        );
    }

    private BattleState GetBattleState()
    {
        return Port?.GetPublishedBattleState();
    }

    private bool HasPendingPromotionPrompt() =>
        Port?.HasPendingPromotionPrompt() ?? false;

    private void SetPendingPromotionPrompt(GameRuntimePromotionPromptContext prompt)
    {
        Port?.SetPendingPromotionPrompt(prompt);
    }

    private void SetBattleState(BattleState state)
    {
        Port?.SetPublishedBattleState(state);
    }

    private void SetBattleSelectedCoord(Vector2I coord)
    {
        Port?.SetBattleSelectedCoord(coord);
    }

    private void SetActiveModalKind(RuntimeModalKind modalKind)
    {
        Port?.SetActiveModalKind(modalKind);
    }

    private void ClearBattleSelectionTargets()
    {
        Port?.ClearBattleSelectionTargets();
    }

    private bool IsBattleActive()
    {
        return Port?.IsBattleActive() ?? false;
    }

    private string GetBattleInteractionBlockReason()
    {
        if (!IsBattleReady() || !IsBattleActive())
            return "";
        var battleState = GetBattleState();
        if (battleState != null && battleState.ModalStateKind != BattleModalStateKind.None)
            return GetBattleModalBlockReason(battleState.modal_state);
        var activeModalKind = GetActiveModalKind();
        if (IsModalWindowOpen() && IsBattleOverlayModalKind(activeModalKind))
            return GetRuntimeModalBlockReason(activeModalKind);
        return "";
    }

    private bool IsBattleInteractionBlocked()
    {
        return !string.IsNullOrEmpty(GetBattleInteractionBlockReason());
    }

    private static string GetBattleModalBlockReason(StringName modalState)
    {
        if (modalState == "start_confirm")
            return "战斗尚未开始，确认后才能操作。";
        if (modalState == "promotion_choice")
            return "当前处于晋升选择中，无法操作。";
        return "当前有待处理的战斗流程，暂时无法操作。";
    }

    private static string GetRuntimeModalBlockReason(RuntimeModalKind modalKind)
    {
        if (modalKind == RuntimeModalKind.CharacterInfo)
            return "当前正在查看角色信息，无法操作战斗。";
        return "";
    }

    private static bool IsBattleOverlayModalKind(RuntimeModalKind modalKind)
    {
        return modalKind == RuntimeModalKind.CharacterInfo;
    }

    private RuntimeModalKind GetActiveModalKind()
    {
        return Port?.GetActiveModalKind() ?? RuntimeModalKind.None;
    }

    private bool IsModalWindowOpen()
    {
        return Port?.IsModalWindowOpen() ?? false;
    }

    private static bool BatchHasUpdates(BattleEventBatch batch) =>
        batch != null
        && (
            batch.ChangeFlags != BattleChangeFlags.None
            || batch.phase_changed
            || batch.battle_ended
            || batch.modal_requested
            || batch.ChangedUnitIdsTyped.Count > 0
            || batch.ChangedCoordsTyped.Count > 0
            || batch.LogLinesTyped.Count > 0
            || batch.ProgressionDeltaCount > 0
        );

    private bool DidSkillCommandExecute(BattleCommand command, BattleEventBatch batch)
    {
        if (command == null || batch == null)
            return false;
        return batch.ContainsChangedUnitId(command.unit_id);
    }

    private void UpdateStatus(string message)
    {
        Port?.UpdateStatus(message);
    }

    private bool TryOpenCharacterInfoAtBattleCoord(Vector2I coord)
    {
        return Port?.TryOpenCharacterInfoAtBattleCoord(coord) ?? false;
    }

    private static BattleUnitState DictionaryBattleUnitState(Dictionary dictionary, StringName key)
    {
        if (dictionary == null || key == null || !dictionary.ContainsKey(key))
            return null;
        var value = dictionary[key];
        return BattleUnitState.TryReadUnitPayload(value, out BattleUnitState unitState)
            ? unitState
            : null;
    }

    private static IReadOnlyList<Vector2I> DuplicateVector2IArray(
        System.Collections.Generic.IEnumerable<Vector2I> values
    ) => new Vector2IList(values);

    private static IReadOnlyList<Vector2I> EmptyVector2IArray() =>
        System.Array.Empty<Vector2I>();

    private static IReadOnlyList<StringName> DuplicateStringNameArray(
        System.Collections.Generic.IEnumerable<StringName> values
    ) => new StringNameList(values);

    private static IReadOnlyList<StringName> EmptyStringNameArray() =>
        System.Array.Empty<StringName>();

    private static IGameRuntimeBattleSessionPort ResolveWeakRef(
        WeakReference<IGameRuntimeBattleSessionPort> weakRef
    )
    {
        if (
            weakRef == null
            || !weakRef.TryGetTarget(out IGameRuntimeBattleSessionPort target)
        )
            return null;
        return target;
    }
}
