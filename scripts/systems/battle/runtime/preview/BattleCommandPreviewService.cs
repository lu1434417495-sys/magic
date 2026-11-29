using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleCommandPreviewService
{
    private WeakReference<IBattleCommandPreviewRuntimePort> _runtimeRef;

    private IBattleCommandPreviewRuntimePort Runtime =>
        _runtimeRef != null && _runtimeRef.TryGetTarget(out IBattleCommandPreviewRuntimePort port)
            ? port
            : null;

    internal void Setup(IBattleCommandPreviewRuntimePort runtime)
    {
        _runtimeRef =
            runtime != null ? new WeakReference<IBattleCommandPreviewRuntimePort>(runtime) : null;
    }

    internal void DisposeRuntime()
    {
        _runtimeRef = null;
    }

    public BattlePreview PreviewCommand(BattleCommand command) =>
        PreviewCommand(command, null);

    internal BattlePreview PreviewCommand(
        BattleCommand command,
        BattleSkillPreviewAvailabilityCache skillAvailabilityCache,
        bool includePostPreviewAugments = true
    )
    {
        Runtime.EnsureSidecarsReady();
        var preview = new BattlePreview();
        if (!CanPreviewCommand(command))
            return preview;
        if (command.CommandKind == BattleCommandKind.PrepareTemporarySkill || Runtime.IsTemporarySkillPreparationCommand(command))
        {
            Runtime.PreviewTemporarySkillPreparation(command, preview);
            return preview;
        }
        if (!command.IsSkill() && command.GetEquipmentMeleeAugment()?.HasAny == true)
        {
            preview.AddLogLine("装备近战附伤选项只适用于近战攻击技能。");
            return preview;
        }
        if (Runtime.GetStateView().ModalStateKind != BattleModalStateKind.None)
        {
            preview.AddLogLine(_get_battle_interaction_block_message());
            return preview;
        }
        BattleUnitReadView activeUnit = ResolvePreviewActiveUnit(command);
        if (!activeUnit.IsValid || !activeUnit.IsAlive)
            return preview;
        BattleStateReadView state = Runtime.GetStateView();
        if (Runtime.TryPreviewMovementFollowup(command, preview)) return preview;
        if (state.PhaseKind == BattlePhaseKind.ChoosingBonusStep
            || command.CommandKind is BattleCommandKind.BonusStep or BattleCommandKind.SkipBonusStep)
        {
            if (state.ActiveUnitId != command.unit_id) return preview;
            if (command.CommandKind == BattleCommandKind.SkipBonusStep)
                preview.allowed = state.BonusStep != null || state.PhaseKind == BattlePhaseKind.ChoosingBonusStep;
            else if (command.CommandKind == BattleCommandKind.BonusStep)
            {
                var plan = Runtime.BuildBonusStepPlan(activeUnit, command.target_coord);
                preview.allowed = plan.Allowed;
                if (plan.Allowed) preview.BonusStepPath = Runtime.PreviewBonusStepPath(activeUnit, plan.Path);
                preview.resolved_anchor_coord = plan.FinalCoord;
                preview.SetSourceRetreatPath(plan.Path);
                foreach (var coord in plan.Path) preview.AddTargetCoord(coord);
                preview.AddLogLine(plan.Allowed ? "撤步不消耗 AP 或移动力，且仅此次撤步免借机；逐格承受地形。" : plan.Message);
            }
            return preview;
        }
        if (command.CommandKind == BattleCommandKind.PreparedMove)
        {
            var plan = Runtime.BuildPreparedMovementPlan(activeUnit, command.target_coord);
            preview.allowed = plan.Allowed;
            preview.resolved_anchor_coord = plan.FinalCoord;
            preview.SetSourceRetreatPath(plan.Path);
            foreach (var coord in plan.Path) preview.AddTargetCoord(coord);
            if (plan.Allowed) preview.BonusStepPath = Runtime.PreviewBonusStepPath(activeUnit, plan.Path);
            preview.AddLogLine(plan.Allowed ? "预备移动不消耗AP或普通移动点，仅此次命令免借机；逐格承受地形，提交时重验。" : plan.Message);
            return preview;
        }
        if (state.PhaseKind == BattlePhaseKind.ChoosingFacing)
        {
            preview.allowed = state.ActiveUnitId == command.unit_id
                && !BattleFacingRules.IsFacingLocked(activeUnit)
                && activeUnit.ControlModeKind == BattleUnitControlMode.Manual
                && (command.CommandKind == BattleCommandKind.ConfirmFacing && BattleFacingRules.IsValid(command.Facing)
                    || command.CommandKind == BattleCommandKind.CancelFacing && activeUnit.CurrentAp > 0);
            return preview;
        }

        if (command.IsCancelCast())
        {
            Runtime.PreviewCancelCast(command, preview);
            return preview;
        }

        if (command.CommandKind == BattleCommandKind.PrepareRoll)
            Runtime.PreviewPredeterminedRoll(command, preview);
        else if (command.IsMove())
            PreviewMoveCommand(activeUnit, command, preview);
        else if (command.IsSkill())
            PreviewSkillCommand(
                activeUnit,
                command,
                preview,
                skillAvailabilityCache,
                includePostPreviewAugments
            );
        else if (command.IsWait())
            PreviewWaitCommand(activeUnit, preview);
        else if (command.CommandKind == BattleCommandKind.Search)
        {
            preview.allowed = Runtime.GetStateView().PhaseKind == BattlePhaseKind.UnitActing
                && Runtime.GetStateView().ActiveUnitId == activeUnit.UnitId
                && activeUnit.CurrentAp > 0
                && !activeUnit.TurnCastingExhausted
                && !activeUnit.HasSkipTurnControl;
            preview.AddLogLine(preview.allowed ? "消耗1 AP，搜索6格内可观察区域。" : "当前无法搜索。");
        }
        else if (command.IsInteract())
            Runtime.PreviewObjectiveInteraction(activeUnit, command, preview);
        else if (command.IsChangeEquipment())
            PreviewChangeEquipmentCommand(activeUnit, command, preview);
        else
            PreviewUnknownCommand(preview);
        return preview;
    }

    private bool CanPreviewCommand(BattleCommand command)
    {
        BattleStateReadView state = Runtime?.GetStateView() ?? default;
        return state.IsValid && command != null && state.PhaseKind != BattlePhaseKind.BattleEnded;
    }

    private BattleUnitReadView ResolvePreviewActiveUnit(BattleCommand command)
    {
        return command != null
            ? Runtime.GetStateView().GetUnit(command.unit_id)
            : default;
    }

    private void PreviewMoveCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview
    )
    {
        using BattleAiTraceSpan trace = new("preview:move");
        if (Runtime.IsMovementBlocked(activeUnit))
        {
            preview.AddLogLine($"{activeUnit.DisplayName} 当前被限制移动。");
            return;
        }

        BattleMovePathResult moveResult;
        using (new BattleAiTraceSpan("preview:move.resolve_path_result"))
        {
            moveResult = Runtime.ResolveMovePathResult(activeUnit, command.target_coord);
        }

        using (new BattleAiTraceSpan("preview:move.build_preview"))
        {
            ApplyMovePreviewResult(activeUnit, command, preview, moveResult);
        }
    }

    private void ApplyMovePreviewResult(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview,
        BattleMovePathResult moveResult
    )
    {
        if (!moveResult.Allowed)
        {
            preview.AddLogLine(
                string.IsNullOrEmpty(moveResult.Message) ? "该移动不可执行。" : moveResult.Message
            );
            return;
        }

        preview.allowed = true;
        preview.move_cost = moveResult.Cost;
        foreach (var line in Runtime.DescribeOpportunityAttacks(activeUnit, moveResult.Path)) preview.AddLogLine(line);
        preview.resolved_anchor_coord = command.target_coord;
        preview.AddLogLine(
            $"移动可执行，距离消耗 {moveResult.Cost} 点移动力，执行后锁定剩余移动力。"
        );
        AddPreviewFootprintCoords(preview, activeUnit, command.target_coord);
    }

    private void AddPreviewFootprintCoords(
        BattlePreview preview,
        BattleUnitReadView activeUnit,
        Vector2I anchorCoord
    )
    {
        foreach (Vector2I targetCoord in Runtime.GetUnitFootprintCoords(activeUnit, anchorCoord))
            preview.AddTargetCoord(targetCoord);
    }

    private void PreviewSkillCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview,
        BattleSkillPreviewAvailabilityCache skillAvailabilityCache,
        bool includePostPreviewAugments
    )
    {
        using var detail = BattleAiDecisionProbe.BeginDetail(
            BattleAiDecisionProbe.Detail.PreviewSkill
        );
        using BattleAiTraceSpan trace = new("preview:skill");
        if (activeUnit.TurnCastingExhausted)
        {
            preview.AddLogLine("本次施法准备失败后只能移动、等待或取消读条。");
            return;
        }
        BattleSkillAccessResult accessResult;
        using (
            BattleAiDecisionProbe.BeginDetail(
                BattleAiDecisionProbe.Detail.ValidateSkillAccess
            )
        )
        {
            accessResult = ValidateSkillCommandEntryAccess(
                command,
                BattleSkillAvailabilityConsumer.PreviewExecution,
                skillAvailabilityCache
            );
        }
        if (!accessResult.Allowed)
        {
            preview.AddLogLine(accessResult.Message);
            return;
        }
        Runtime.PreviewSkillCommand(
            activeUnit,
            command,
            preview,
            accessResult.Entry,
            includePostPreviewAugments
        );
        if (preview.allowed)
            ProjectEquipmentGrantedSkillReaction(command, accessResult.Entry, preview);
    }

    private void ProjectEquipmentGrantedSkillReaction(
        BattleCommand command,
        BattleAvailableSkillEntry entry,
        BattlePreview preview
    )
    {
        BattleStateReadView state = Runtime?.GetStateView() ?? default;
        if (
            command == null
            || entry?.EntryRef == null
            || entry.EquipmentBindingId == ""
            || entry.EquipmentGrantedActionId == ""
            || !state.IsValid
        )
        {
            return;
        }
        if (
            !state.GetUnit(command.unit_id).IsValid
        )
        {
            return;
        }

        BattleDetachedPreviewState reactionSeed =
            Runtime.CreateDetachedReactionPreview(command.unit_id);
        BattleDetachedPreviewState detached =
            reactionSeed?.State != null
                ? BattleDetachedPreviewState.CreateFullCopy(reactionSeed.State)
                : null;
        if (detached == null)
            return;
        BattleUnitState sourcePreview = detached.GetUnit(command.unit_id);
        BattleUnitState targetPreview = ResolvePreviewPrimaryTarget(
            detached.State,
            command
        );
        if (sourcePreview == null)
            return;

        BattleEquipmentSkillUseOutcomePreview outcomePreview =
            Runtime.PreviewEquipmentGrantedSkillOutcome(
                command,
                entry,
                detached,
                preview
            );
        var actions = new List<BattleEquipmentAbilityActionPreviewResult>();
        bool triggered = Runtime.ResolveEquipmentGrantedSkillUsed(
            new BattleEquipmentAbilityGrantedSkillUsedContext
            {
                SourceUnit = sourcePreview,
                TargetUnit = targetPreview,
                TargetCoord = command.target_coord == new Vector2I(-1, -1) ? null : command.target_coord,
                BattleState = detached.State,
                Batch = null,
                BindingId = entry.EquipmentBindingId,
                GrantedActionId = entry.EquipmentGrantedActionId,
                SkillId = entry.EntryRef.SkillId,
                SkillEntryId = entry.EntryRef.SkillEntryId,
                SkillOutcome = outcomePreview.Outcome,
                PreviewSkillOutcomeSupported = outcomePreview.Supported,
                PreviewSkillOutcomeUnsupportedReason = outcomePreview.UnsupportedReason,
                IsPreview = true,
                IsDetachedPreview = true,
                PreviewActionSink = actions.Add,
            }
        );
        foreach (BattleEquipmentAbilityActionPreviewResult action in actions)
        {
            if (action?.Applied == true && action.HealingArea is BattleEquipmentHealingAreaPreview area)
            {
                int potentialHealing = 0;
                foreach (var grant in area.FirstTickPotential)
                    potentialHealing += Math.Max(grant.ExpectedAmount, 0);
                int delay = Math.Max(area.FirstTickTu - (detached.State.timeline?.current_tu ?? 0), 0);
                preview.AddLogLine($"固定治疗区：中心({area.Center.X},{area.Center.Y})，半径{area.Radius}格，持续{area.DurationTu} TU；首跳在{delay} TU后，按当前站位预计总恢复{potentialHealing}生命。治疗延迟生效，实际收益随站位与状态变化。");
            }
            if (action?.BlocksCommand == true)
            {
                preview.allowed = false;
                preview.AddLogLine(action.LegalityReason);
                break;
            }
            if (
                action?.ActionKind == new StringName("coordinated_weapon_attacks")
                && !action.Applied
            )
            {
                preview.allowed = false;
                preview.AddLogLine("没有可执行号令的友军。");
                break;
            }
        }
        preview.SetEquipmentAbilityPreview(
            new BattleEquipmentAbilityCommandPreviewResult
            {
                Triggered = triggered,
                SourceUnitId = sourcePreview.unit_id,
                SourceUnitAfter = sourcePreview,
                Actions = actions.AsReadOnly(),
            }
        );
    }

    private static BattleUnitState ResolvePreviewPrimaryTarget(
        BattleState state,
        BattleCommand command
    )
    {
        if (state == null || command == null)
            return null;
        StringName targetUnitId = ProgressionDataUtils.to_string_name(command.target_unit_id);
        if (targetUnitId != "" && state.TryGetUnitTyped(targetUnitId, out BattleUnitState target))
            return target;
        foreach (StringName candidateId in command.TargetUnitIdsTyped ?? Array.Empty<StringName>())
        {
            if (state.TryGetUnitTyped(candidateId, out target))
                return target;
        }
        return null;
    }

    private BattleSkillAccessResult ValidateSkillCommandEntryAccess(
        BattleCommand command,
        BattleSkillAvailabilityConsumer consumer,
        BattleSkillPreviewAvailabilityCache skillAvailabilityCache = null
    )
    {
        return Runtime.ValidateSkillCommandEntryAccess(
            command,
            consumer,
            skillAvailabilityCache
        );
    }

    private static void PreviewWaitCommand(BattleUnitReadView activeUnit, BattlePreview preview)
    {
        using BattleAiTraceSpan trace = new("preview:wait");
        preview.allowed = true;
        preview.AddLogLine($"{activeUnit.DisplayName} 可以结束行动。");
    }

    private void PreviewChangeEquipmentCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview
    )
    {
        using BattleAiTraceSpan trace = new("preview:change_equipment");
        if (activeUnit.TurnCastingExhausted)
        {
            preview.AddLogLine("本次施法准备失败后只能移动、等待或取消读条。");
            return;
        }
        _preview_change_equipment_command(activeUnit, command, preview);
    }

    private static void PreviewUnknownCommand(BattlePreview preview)
    {
        preview.AddLogLine("未知命令类型。");
    }

    internal string _get_battle_interaction_block_message()
    {
        BattleStateReadView state = Runtime?.GetStateView() ?? default;
        if (!state.IsValid)
            return "当前无法操作。";
        return state.ModalStateKind switch
        {
            BattleModalStateKind.StartConfirm => "战斗尚未开始，确认后才能操作。",
            BattleModalStateKind.PromotionChoice => "当前处于晋升选择中，无法操作。",
            _ => "当前有待处理的战斗流程，暂时无法操作。",
        };
    }

    internal bool _should_block_skill_issue_from_preview(
        BattleCommand command,
        BattleEventBatch batch
    )
    {
        BattlePreview preview = PreviewCommand(
            command,
            skillAvailabilityCache: null,
            includePostPreviewAugments: false
        );
        try
        {
            if (preview != null && preview.allowed)
                return false;
            if (preview != null)
            {
                foreach (string logLine in preview.LogLinesTyped)
                    batch.AddLogLine(logLine);
            }
            if (batch.LogLinesTyped.Count == 0)
                batch.AddLogLine("技能或目标无效。");
            return true;
        }
        finally
        {
            preview?.ReleaseHitPreview();
        }
    }

    internal void _preview_change_equipment_command(
        BattleUnitReadView active_unit,
        BattleCommand command,
        BattlePreview preview
    ) => Runtime.PreviewChangeEquipmentCommand(active_unit, command, preview);
}
