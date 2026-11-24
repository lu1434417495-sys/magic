using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleHudAdapter : IDisposable
{
    private static readonly StringName TARGET_SELECTION_NEARBY_UNITS = "nearby_units";

    private readonly BattleHudUnitProjector _unitProjector = new();
    private readonly BattleHudEquipmentPanelProjector _equipmentPanelProjector = new();
    private IBattleHudContext _context;

    public static string EQUIPMENT_PREVIEW_DEFAULT_FAILURE_MESSAGE() =>
        BattleHudEquipmentPanelProjector.DefaultFailureMessage;

    public void Dispose()
    {
        _context = null;
        _unitProjector.Clear();
        _equipmentPanelProjector.Clear();
    }

    internal void SetupRuntimeContext(IBattleHudContext context)
    {
        _context = context;
    }

    internal BattleHudSnapshot DiscardTemporarySkill(StringName unitId, StringName grantId)
    {
        if (_context?.TryDiscardTemporarySkill(unitId, grantId) != true)
            return null;
        BattleState state = _context.GetBattleState();
        if (state == null || !state.TryGetUnitTyped(unitId, out var unit))
            return null;
        return BuildSnapshot(
            state,
            unit.GetAnchorCoord(),
            "",
            "",
            "",
            Array.Empty<Vector2I>(),
            0,
            Array.Empty<StringName>(),
            "",
            "",
            null
        );
    }

    internal BattleHudSnapshot BuildSnapshot(
        BattleState battle_state,
        Vector2I selected_coord,
        StringName selected_skill_id,
        string selected_skill_name,
        string selected_skill_variant_name,
        IEnumerable<Vector2I> selected_skill_target_coords,
        int selected_skill_required_coord_count,
        IEnumerable<StringName> selected_skill_target_unit_ids,
        StringName selected_skill_variant_id,
        string encounter_display_name,
        BattlePreview selected_skill_runtime_preview,
        StringName selected_skill_entry_id = default,
        StringName selected_skill_input_mode = default
    )
    {
        selected_skill_id = BattleHudFormatting.NormalizeStringName(selected_skill_id);
        selected_skill_entry_id = BattleHudFormatting.NormalizeStringName(selected_skill_entry_id);
        selected_skill_variant_id = BattleHudFormatting.NormalizeStringName(selected_skill_variant_id);
        if (battle_state == null)
            return BattleHudSnapshot.Empty;

        List<Vector2I> targetCoords = BattleHudFormatting.CloneVector2IList(
            selected_skill_target_coords
        );
        BattleUnitState activeUnit = BattleHudFormatting.GetUnit(
            battle_state,
            battle_state.active_unit_id
        );
        BattleCellState selectedCell = BattleHudFormatting.GetCell(battle_state, selected_coord);
        BattleUnitState selectedUnit = BattleHudFormatting.GetUnitAtCoord(
            battle_state,
            selected_coord
        );
        BattleUnitState focusUnit =
            selectedUnit
            ?? (BattleObservationRules.IsKnownToPlayer(battle_state, activeUnit) ? activeUnit : null);
        int selectedTargetCount = targetCoords.Count;
        BattlePreview runtimePreview = selected_skill_runtime_preview;
        BattleHudSelectionInfo selectionInfo =
            BattleHudSkillMatrixProjector.BuildSkillTargetSelectionInfo(
                _context,
                battle_state,
                activeUnit,
                selected_skill_id,
                selectedTargetCount
            );
        if (!BattleHudFormatting.IsEmpty(selected_skill_input_mode))
        {
            selectionInfo = selectionInfo with
            {
                SelectionMode = selected_skill_input_mode,
                ConfirmReady = false,
                AutoCastReady = false,
            };
        }
        AttackPreviewData hitPreview =
            BattleHudSkillPreviewProjector.BuildSelectedSkillHitPreview(runtimePreview);
        BattlePresentationPayload saveBranchPreview =
            BattleHudSkillPreviewProjector.BuildSelectedSkillSaveBranchPreview(runtimePreview);
        BattleHudDamagePreviewSummary damagePreview =
            BattleHudSkillPreviewProjector.BuildSelectedSkillDamagePreview(runtimePreview);
        if (BattleHudSkillPreviewProjector.SaveBranchReplacesDamagePreview(runtimePreview))
            damagePreview = BattleHudDamagePreviewSummary.Empty;
        BattleHudFatePreviewFacts fatePreview =
            BattleHudSkillPreviewProjector.BuildSelectedSkillFatePreview(runtimePreview);
        IReadOnlyList<StringName> coordinatedActorUnitIds =
            BattleHudSkillPreviewProjector.BuildEquipmentPreviewParticipantUnitIds(
                battle_state,
                runtimePreview
            );
        string tooltipText = BattleHudSkillPreviewProjector.BuildSelectedSkillPreviewTooltip(
            hitPreview,
            fatePreview,
            damagePreview,
            saveBranchPreview,
            runtimePreview?.ShieldPreviewTyped,
            runtimePreview?.EquipmentDurabilityPreviewTyped,
            runtimePreview?.ForcedMovePreviewTyped,
            runtimePreview?.PositionSwapPreviewTyped,
            runtimePreview?.RangedWeaponReactionPreviewTyped,
            runtimePreview?.StatusContributionPreviewsTyped
        );
        tooltipText = AppendAmbushStatusTooltip(tooltipText, runtimePreview);
        string headerTitle = !string.IsNullOrWhiteSpace(encounter_display_name)
            ? encounter_display_name
            : "遭遇战";
        IReadOnlyList<BattleHudBarrierSnapshot> barrierSnapshots =
            BattleHudBoardInfoProjector.BuildBarrierSnapshots(battle_state);
        BattleHudCommandDockSnapshot commandDock = BuildCommandDock(
            battle_state,
            activeUnit,
            selected_skill_id,
            selectedTargetCount
        );
        string resourceSummary = BuildBattleResourceSummary(battle_state, activeUnit);
        BattleHudGearSetHudSnapshot gearSetHud = BattleHudGearSetProjector.Build(
            _context,
            battle_state,
            activeUnit,
            focusUnit,
            resourceSummary,
            commandDock.BonusStep,
            commandDock.PreparedMovement
        );

        return new BattleHudSnapshot(
            headerTitle: headerTitle,
            headerSubtitle: BattleHudUnitProjector.BuildHeaderSubtitle(battle_state, activeUnit),
            roundBadge: BattleHudUnitProjector.BuildRoundBadge(battle_state),
            modeText: BattleHudFormatting.FormatControlMode(
                activeUnit != null ? activeUnit.control_mode : new StringName("manual")
            ),
            queueEntries: _unitProjector.BuildQueueEntries(_context, battle_state),
            focusUnit: BattleHudUnitProjector.BuildFocusUnitSnapshot(
                _context,
                focusUnit,
                battle_state
            ),
            skillTitle: BattleHudSkillMatrixProjector.BuildSkillTitle(
                selected_skill_name,
                selected_skill_variant_name
            ),
            selectedSkillVariantName: selected_skill_variant_name ?? "",
            skillSubtitle: BattleHudSkillMatrixProjector.BuildSkillSubtitle(
                _context,
                activeUnit,
                selected_skill_name,
                selected_skill_variant_name,
                selectedTargetCount,
                selected_skill_required_coord_count,
                selectionInfo,
                hitPreview,
                damagePreview,
                saveBranchPreview
            ),
            skillSlots: BattleHudSkillMatrixProjector.BuildSkillSlots(
                this,
                _context,
                activeUnit,
                selected_skill_entry_id
            ),
            tileText: BattleHudBoardInfoProjector.BuildTileText(
                selected_coord,
                selectedCell,
                selectedUnit,
                battle_state
            ),
            selectedSkillHitPreviewText: hitPreview?.SummaryText ?? "",
            hitPreviewPayload: BattlePresentationPayload.FromAttackPreview(hitPreview),
            selectedSkillHitBadgeText: BattleHudSkillPreviewProjector.BuildSelectedSkillHitBadgeText(
                hitPreview
            ),
            selectedSkillHitStageRates: BattleHudSkillPreviewProjector.BuildStageSuccessRates(
                hitPreview
            ),
            selectedSkillDamagePreviewText: damagePreview.SummaryText,
            selectedSkillDamageMin: damagePreview.MinDamage,
            selectedSkillDamageMax: damagePreview.MaxDamage,
            saveBranchPreviewPayload: saveBranchPreview,
            selectedSkillSaveBranchPreviewText: saveBranchPreview.SummaryText,
            selectedSkillFatePreviewText: fatePreview.SummaryText,
            selectedSkillFateBadges: fatePreview.Badges,
            selectedSkillPreviewTooltipText: tooltipText,
            selectedSkillTargetSelectionMode: selectionInfo.SelectionMode.ToString(),
            selectedSkillTargetMinCount: selectionInfo.MinTargetCount,
            selectedSkillTargetMaxCount: selectionInfo.MaxTargetCount,
            selectedSkillTargetCount: selectedTargetCount,
            selectedSkillConfirmReady: selectionInfo.ConfirmReady,
            selectedSkillAutoCastReady: selectionInfo.AutoCastReady,
            commandDock: commandDock,
            hintText: BuildHintText(
                battle_state,
                activeUnit,
                selected_skill_id,
                selectedTargetCount,
                selectionInfo
            ),
            recentBattleLogLines: BattleHudBoardInfoProjector.BuildRecentBattleLogLines(
                battle_state
            ),
            equipmentPanel: _equipmentPanelProjector.BuildEquipmentPanelSnapshot(
                _context,
                battle_state,
                activeUnit,
                BuildBattleResourceSummary(battle_state, activeUnit, includeActions: true)
            ),
            barriers: barrierSnapshots,
            barrierSummaryText: BattleHudBoardInfoProjector.BuildBarrierSummaryText(
                barrierSnapshots
            ),
            objectiveProgress: new BattleHudObjectiveProgressSnapshot(
                new BattleStateReadView(battle_state).ObjectiveProgress
            ),
            gearSetSummaries: gearSetHud.FocusUnitGearSets,
            equipmentMeleeStatus: gearSetHud.ActiveUnitMeleeStatus,
            selectedSkillCoordinatedActorUnitIds: coordinatedActorUnitIds
        )
        {
            GearSetHud = gearSetHud,
            AllyOverviewEntries = BattleHudUnitProjector.BuildAllyOverviewEntries(
                _context,
                battle_state
            ),
            AmbushStatusPreviews = (
                runtimePreview?.AmbushStatusPreviews ?? Array.Empty<BattleAmbushStatusPreview>()
            )
                .Select(status => new BattlePresentationPayload(status.ToPlainSnapshot()))
                .ToArray(),
        };
    }

    internal BattleHoverSnapshot BuildHoverPreview(
        BattleState battle_state,
        Vector2I hover_coord,
        StringName selected_skill_id,
        StringName selected_skill_variant_id,
        IEnumerable<Vector2I> valid_target_coords,
        BattlePreview hover_runtime_preview
    )
    {
        selected_skill_id = BattleHudFormatting.NormalizeStringName(selected_skill_id);
        selected_skill_variant_id = BattleHudFormatting.NormalizeStringName(
            selected_skill_variant_id
        );
        bool hasSelectedSkill = !BattleHudFormatting.IsEmpty(selected_skill_id);
        BattleHoverTargetUnitSnapshot targetUnit = null;
        if (battle_state == null || !battle_state.ContainsCell(hover_coord))
            return EmptyHover(hover_coord, hasSelectedSkill, targetUnit);

        BattleUnitState activeUnit = BattleHudFormatting.GetUnit(
            battle_state,
            battle_state.active_unit_id
        );
        BattleUnitState hoveredUnit = BattleHudFormatting.GetUnitAtCoord(battle_state, hover_coord);
        hoveredUnit ??= FindHealingHoverTarget(battle_state, hover_coord, hover_runtime_preview);
        if (hoveredUnit != null)
            targetUnit = BattleHudUnitProjector.BuildHoverTargetUnitSnapshot(
                _context,
                hoveredUnit,
                battle_state
            );
        BattleCellState hoverCell = battle_state.GetCell(hover_coord);
        string terrainText = BattleHudBoardInfoProjector.BuildTerrainFieldText(
            hoverCell,
            battle_state
        );
        string tileDetailText = BattleHudBoardInfoProjector.BuildTileDetailText(
            battle_state,
            hoverCell,
            activeUnit,
            hoveredUnit
        );

        if (!hasSelectedSkill)
        {
            (
                IReadOnlyList<Vector2I> movePathCoords,
                int movePathCost,
                int remainingMovePoints
            ) = BattleHudBoardInfoProjector.BuildMovementPathPreview(
                battle_state,
                activeUnit,
                hover_coord
            );
            return EmptyHover(
                hover_coord,
                false,
                targetUnit,
                terrainText,
                tileDetailText,
                movePathCoords,
                movePathCost,
                remainingMovePoints
            );
        }

        List<Vector2I> normalizedValid = BattleHudFormatting.CloneVector2IList(valid_target_coords);
        bool isValidTarget = normalizedValid.Contains(hover_coord);
        if (!isValidTarget)
        {
            string invalidTargetReason = BattleHudSkillPreviewProjector.BuildInvalidTargetReason(
                _context,
                battle_state,
                activeUnit,
                selected_skill_id,
                selected_skill_variant_id,
                hover_coord,
                hoverCell,
                hoveredUnit
            );
            return EmptyHover(
                hover_coord,
                true,
                targetUnit,
                terrainText,
                tileDetailText,
                invalidTargetReason: invalidTargetReason
            );
        }

        AttackPreviewData hitPreview =
            BattleHudSkillPreviewProjector.BuildSelectedSkillHitPreview(hover_runtime_preview);
        BattlePresentationPayload saveBranchPreview =
            BattleHudSkillPreviewProjector.BuildSelectedSkillSaveBranchPreview(
                hover_runtime_preview
            );
        BattleHudDamagePreviewSummary damagePreview =
            BattleHudSkillPreviewProjector.BuildSelectedSkillDamagePreview(hover_runtime_preview);
        if (BattleHudSkillPreviewProjector.SaveBranchReplacesDamagePreview(hover_runtime_preview))
            damagePreview = BattleHudDamagePreviewSummary.Empty;
        BattleHudFatePreviewFacts fatePreview =
            BattleHudSkillPreviewProjector.BuildSelectedSkillFatePreview(hover_runtime_preview);

        HealingPreviewSummary healingPreview = BuildHealingPreviewSummary(
            battle_state,
            hover_runtime_preview,
            targetUnit?.UnitId ?? new StringName("")
        );
        return new BattleHoverSnapshot(
            hoverCoord: hover_coord,
            hoverIsValidTarget: true,
            hasSelectedSkill: true,
            hitPreview: BattlePresentationPayload.FromAttackPreview(hitPreview),
            hitStageRates: BattleHudSkillPreviewProjector.BuildStageSuccessRates(hitPreview),
            hitBadgeText: BattleHudSkillPreviewProjector.BuildSelectedSkillHitBadgeText(hitPreview),
            fateBadges: fatePreview.Badges,
            saveBranchPreview: saveBranchPreview,
            saveBranchPreviewText: saveBranchPreview.SummaryText,
            damageMin: damagePreview.MinDamage,
            damageMax: damagePreview.MaxDamage,
            damageText: damagePreview.SummaryText,
            targetUnit: targetUnit,
            terrainText: terrainText,
            healingText: healingPreview.Text,
            healingMin: healingPreview.MinimumHealing,
            healingMax: healingPreview.MaximumHealing,
            revives: healingPreview.Revives,
            reviveRecoveryDelayTu: healingPreview.ReviveRecoveryDelayTu,
            hitBreakdownText: BattleHudSkillPreviewProjector.BuildHitBreakdownText(hitPreview),
            tileDetailText: tileDetailText
        );
    }

    public string FormatSelectedSkillHitBadgeText(AttackPreviewData hit_preview) =>
        BattleHudSkillPreviewProjector.BuildSelectedSkillHitBadgeText(hit_preview);

    internal static IReadOnlyList<BattleHudStatusEffectSnapshot> BuildStatusEffectSnapshots(
        BattleUnitState unitState,
        BattleState battleState = null
    ) => BattleHudStatusEffectProjector.BuildStatusEffectSnapshots(unitState, battleState);

    internal BattleHudTemporarySkillSnapshot BuildTemporarySkillTooltip(
        BattleAvailableSkillEntry entry,
        BattleUnitState unit = null
    ) => BattleHudSkillMatrixProjector.BuildTemporarySkillTooltip(_context, entry, unit);

    internal static BattleHudEquipmentSkillUsageSnapshot BuildEquipmentSkillUsage(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        BattleState battle,
        int worldStep,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    ) =>
        BattleHudSkillMatrixProjector.BuildEquipmentSkillUsage(
            unit,
            entry,
            battle,
            worldStep,
            bindings
        );

    internal static string GetSkillIconKeyForTest(SkillDefinition skillDefinition) =>
        BattleHudSkillMatrixProjector.GetSkillIconKey(skillDefinition);

    internal static IReadOnlyList<string> BuildRecentBattleLogLines(BattleState battleState) =>
        BattleHudBoardInfoProjector.BuildRecentBattleLogLines(battleState);

    private static BattleHoverSnapshot EmptyHover(
        Vector2I coord,
        bool hasSelectedSkill,
        BattleHoverTargetUnitSnapshot targetUnit,
        string terrainText = "",
        string tileDetailText = "",
        IEnumerable<Vector2I> movementPathCoords = null,
        int movementPathCost = -1,
        int activeUnitMoveRemaining = -1,
        string invalidTargetReason = ""
    ) =>
        new(
            coord,
            false,
            hasSelectedSkill,
            BattlePresentationPayload.Empty,
            Array.Empty<int>(),
            "",
            Array.Empty<BattleHudFateBadgeSnapshot>(),
            BattlePresentationPayload.Empty,
            "",
            0,
            0,
            "",
            targetUnit,
            terrainText,
            tileDetailText: tileDetailText,
            movementPathCoords: movementPathCoords,
            movementPathCost: movementPathCost,
            activeUnitMoveRemaining: activeUnitMoveRemaining,
            invalidTargetReason: invalidTargetReason
        );

    private (bool CanCancelCast, string CancelCastLabel) ResolveCancelCastState(
        BattleState battleState,
        BattleUnitState activeUnit
    )
    {
        if (
            battleState == null
            || battleState.ModalStateKind != BattleModalStateKind.None
            || battleState.PhaseKind == BattlePhaseKind.BattleEnded
        )
        {
            return (false, "");
        }

        BattleUnitState candidate = null;
        if (IsUnitCancellableCast(battleState, activeUnit))
        {
            candidate = activeUnit;
        }
        else
        {
            int count = 0;
            foreach (StringName allyId in battleState.GetAllyUnitIdsTyped())
            {
                BattleUnitState ally = battleState.GetUnit(allyId);
                if (!IsUnitCancellableCast(battleState, ally))
                    continue;
                candidate = ally;
                count++;
                if (count > 1)
                {
                    candidate = null;
                    break;
                }
            }
        }
        if (candidate?.pending_cast == null)
            return (false, "");

        SkillDefinition skillDef = BattleHudFormatting.GetSkillDefinition(
            GetSkillDefinitions(),
            candidate.pending_cast.SkillId
        );
        string skillName =
            skillDef != null && !string.IsNullOrWhiteSpace(skillDef.DisplayName)
                ? skillDef.DisplayName
                : candidate.pending_cast.SkillId.ToString();
        string label = string.IsNullOrWhiteSpace(skillName)
            ? "取消读条"
            : $"取消读条：{skillName}";
        return (true, label);
    }

    private static bool IsUnitCancellableCast(BattleState battleState, BattleUnitState unit)
    {
        if (
            battleState == null
            || unit == null
            || !unit.IsAlive()
            || !unit.HasPendingCast()
            || unit.pending_cast == null
            || unit.pending_cast.IsWindup
            || unit.ControlModeKind != BattleUnitControlMode.Manual
        )
        {
            return false;
        }
        return battleState.GetAllyUnitIdsTyped().Contains(unit.unit_id);
    }

    // Source of truth for command-dock button enable states. The risk note in the
    // A2 rebuild plan requires this to live ONLY here so the panel never shows a
    // button as enabled while the facade would reject the command. Definitions
    // mirror facade gating (manual active unit, UnitActing phase, no modal flow).
    private BattleHudCommandDockSnapshot BuildCommandDock(
        BattleState battleState,
        BattleUnitState activeUnit,
        StringName selectedSkillId,
        int selectedTargetCount
    )
    {
        (bool canCancelCast, string cancelCastLabel) = ResolveCancelCastState(
            battleState,
            activeUnit
        );
        if (
            battleState?.PhaseKind == BattlePhaseKind.ChoosingFacing
            && battleState.ModalStateKind == BattleModalStateKind.None
            && activeUnit?.ControlModeKind == BattleUnitControlMode.Manual
            && !BattleFacingRules.IsFacingLocked(activeUnit)
        )
            return new(
                true,
                activeUnit.GetCurrentAp() > 0,
                false,
                false,
                true,
                activeUnit.Facing,
                activeUnit.unit_id,
                activeUnit.GetAnchorCoord(),
                CanCancelCast: canCancelCast,
                CancelCastLabel: cancelCastLabel
            );
        var bonusStepDock = BuildBonusStepDock(battleState, activeUnit);
        if (bonusStepDock.Choosing)
            return new(
                true,
                true,
                false,
                false,
                BonusStep: bonusStepDock,
                CanCancelCast: canCancelCast,
                CancelCastLabel: cancelCastLabel
            );
        bool unitActing = IsManualUnitActing(battleState, activeUnit);
        bool hasSkill = !BattleHudFormatting.IsEmpty(selectedSkillId);
        // Cast variants cycle with wraparound (CycleSelectedBattleSkillOption uses
        // PosMod), so prev/next share one enable condition: more than one unlocked
        // option to switch between. Keeping both keys lets the panel label them
        // independently while staying faithful to the keyboard Q/E behaviour.
        bool canCycleVariant =
            unitActing
            && hasSkill
            && BattleHudSkillMatrixProjector.GetSwitchableSkillOptionCount(
                _context,
                activeUnit,
                selectedSkillId
            ) > 1;
        return new BattleHudCommandDockSnapshot(
            unitActing,
            unitActing && hasSkill,
            canCycleVariant,
            canCycleVariant,
            BonusStep: bonusStepDock,
            PreparedMovement: BuildPreparedMovementDock(battleState, activeUnit),
            CanCancelCast: canCancelCast,
            CancelCastLabel: cancelCastLabel
        );
    }

    // One-line "what can I do now" hint, covering the five states called out in the
    // A2 plan: modal block / no manual unit / auto mode / no skill selected /
    // multi-target selection progress / single-target ready.
    private string BuildHintText(
        BattleState battleState,
        BattleUnitState activeUnit,
        StringName selectedSkillId,
        int selectedTargetCount,
        BattleHudSelectionInfo selectionInfo
    )
    {
        if (battleState == null)
            return "";
        if (!BattleHudFormatting.IsEmpty(battleState.modal_state))
            return "战斗结算中…请稍候";
        if (battleState.PhaseKind == BattlePhaseKind.ChoosingFacing && activeUnit != null)
            return BattleFacingRules.IsFacingLocked(activeUnit)
                ? "防御朝向已锁定；Enter 结束行动并保持朝向"
                : "选择面向：箭头确认 · Enter 保持";
        if (battleState.PhaseKind == BattlePhaseKind.ChoosingBonusStep)
            return "命中撤步：选择远离命中目标的落点，或跳过撤步后选择结束面向。";
        if (activeUnit == null || battleState.PhaseKind != BattlePhaseKind.UnitActing)
            return "等待行动单位";
        if (activeUnit.ControlModeKind != BattleUnitControlMode.Manual)
            return "自动模式：等待 AI 行动";
        if (BattleHudFormatting.IsEmpty(selectedSkillId))
        {
            if (
                battleState.ObjectiveRuntimeState
                    is BattleRescueObjectiveRuntimeState rescueObjective
                && !rescueObjective.TargetSecured
                && activeUnit.source_member_id != ""
            )
            {
                BattleUnitState target = battleState.GetUnit(rescueObjective.TargetUnitId);
                string targetName =
                    target != null && !string.IsNullOrWhiteSpace(target.display_name)
                        ? target.display_name
                        : "救援目标";
                return $"移动到 {targetName} 相邻位置并点击目标解救；Enter 结束行动";
            }
            if (battleState.ObjectiveRuntimeState is BattleEscortObjectiveRuntimeState)
                return "保护护送目标；目标会自动寻路到绿色出口；Enter 结束行动";
            if (battleState.ObjectiveRuntimeState is BattleInterceptObjectiveRuntimeState)
                return "截停逃跑目标；绿色区域是敌方逃脱区；Enter 结束行动";
            if (battleState.ObjectiveRuntimeState is BattleDefenseObjectiveRuntimeState)
                return "保护防守目标直到倒计时结束；Enter 结束行动";
            if (battleState.ObjectiveRuntimeState is BattleControlObjectiveRuntimeState)
                return "进入绿色占领区持续得分；争夺区不会计分；Enter 结束行动";
            return "点选技能或移动；Enter 结束行动";
        }
        if (selectionInfo.IsMultiUnit)
        {
            if (selectionInfo.AutoCastReady)
                return "已达目标上限，将自动施放";
            if (selectionInfo.ConfirmReady)
                return "已达最少目标；点击自己或空地结算，或继续点选";
            int remaining = Mathf.Max(selectionInfo.MinTargetCount - selectedTargetCount, 0);
            return $"继续点选目标，还需 {remaining} 个；Esc 取消";
        }
        if (selectionInfo.SelectionMode == TARGET_SELECTION_NEARBY_UNITS)
            return "自动选择施法者附近的合格单位并施放；Esc 取消";
        SkillDefinition selectedSkillDefinition = BattleHudFormatting.GetSkillDefinition(
            GetSkillDefinitions(),
            selectedSkillId
        );
        return selectedSkillDefinition?.CombatProfile?.Windup != null
            ? "左键选择目标释放；Esc 清除未确认选择，Q/E 调整蓄力挡位"
            : "左键选择目标格释放；Esc 取消，Q/E 切换形态";
    }

    private IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> GetEquipmentAbilityBindings() =>
        _context?.GetEquipmentAbilityBindings();

    private IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() =>
        BattleHudFormatting.GetSkillDefinitions(_context);

    private static bool IsManualUnitActing(BattleState battleState, BattleUnitState activeUnit) =>
        BattleHudFormatting.IsManualUnitActing(battleState, activeUnit);

    private static string FormatUnitName(BattleUnitState unitState, string fallbackText) =>
        BattleHudFormatting.FormatUnitName(unitState, fallbackText);
}
