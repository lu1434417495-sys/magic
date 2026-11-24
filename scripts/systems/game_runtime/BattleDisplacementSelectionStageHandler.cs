using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleDisplacementSelectionStageHandler : IBattleSelectionStageHandler
{
    private readonly GameRuntimeBattleSelection _selection;

    internal BattleDisplacementSelectionStageHandler(GameRuntimeBattleSelection selection)
    {
        _selection = selection;
    }

    public bool CanHandle(GameRuntimeBattleSelectionStage stage) =>
        stage == GameRuntimeBattleSelectionStage.SourceRetreatDirection
        || stage == GameRuntimeBattleSelectionStage.ForcedMoveDestination;

    public bool TryCancelStage()
    {
        if (_selection.GetSelectedSkillId() == "")
            return false;
        _selection.ClearBattleSkillTargetSelection();
        if (_selection.IsBattleActive())
            _selection.RefreshBattleSelectionState();
        return true;
    }

    public BattleRefreshMode HandleClick(BattleUnitState activeUnit, Vector2I targetCoord)
    {
        return _selection.GetSelectionStage()
            == GameRuntimeBattleSelectionStage.SourceRetreatDirection
            ? HandleSourceRetreatDirectionClick(activeUnit, targetCoord)
            : HandleForcedMoveDestinationClick(activeUnit, targetCoord);
    }

    public BattleCommand BuildPreviewCommand(BattleUnitState activeUnit, Vector2I coord)
    {
        BattleCommand command = _selection.BuildSelectedSkillPreviewCommandBase(activeUnit, coord);
        if (command == null)
            return null;

        BattleUnitState queuedTargetUnit = ResolveQueuedTarget();
        if (queuedTargetUnit == null)
            return null;

        if (_selection.GetSelectionStage() == GameRuntimeBattleSelectionStage.SourceRetreatDirection)
        {
            if (
                !BattleSourceRetreatRules.TryResolveSelectionDirection(
                    activeUnit.GetAnchorCoord(),
                    coord,
                    out Vector2I direction
                )
            )
            {
                return null;
            }
            command.target_unit_id = queuedTargetUnit.unit_id;
            command.target_coord = queuedTargetUnit.GetAnchorCoord();
            command.source_retreat_direction = direction;
            return command;
        }

        command.target_unit_id = queuedTargetUnit.unit_id;
        command.target_coord = queuedTargetUnit.GetAnchorCoord();
        command.forced_move_destination_coord = coord;
        return command;
    }

    public List<Vector2I> CollectValidTargetCoords(BattleUnitState activeUnit)
    {
        return _selection.GetSelectionStage()
            == GameRuntimeBattleSelectionStage.SourceRetreatDirection
            ? CollectSourceRetreatDirectionCoords(activeUnit)
            : CollectAirbornePullDestinationCoords(activeUnit);
    }

    internal BattleUnitState ResolveQueuedTarget()
    {
        IReadOnlyList<StringName> targetUnitIds = _selection.GetTargetUnitIdsStateTyped();
        return targetUnitIds.Count == 1
            ? _selection.GetBattleUnitById(targetUnitIds[0])
            : null;
    }

    internal CombatEffectDefinition GetSourceRetreatEffect(
        BattleUnitState unitState,
        SkillDefinition skillDefinition
    )
    {
        if (unitState == null || skillDefinition?.CombatProfile == null)
            return null;
        int skillLevel = _selection.GetUnitSkillLevel(unitState, skillDefinition.SkillId);
        foreach (
            CombatEffectDefinition effectDefinition
            in skillDefinition.CombatProfile.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition?.EffectKind != BattleEffectKind.SourceRetreat
                || skillLevel < Math.Max(effectDefinition.MinSkillLevel, 0)
                || (
                    effectDefinition.MaxSkillLevel >= 0
                    && skillLevel > effectDefinition.MaxSkillLevel
                )
            )
            {
                continue;
            }
            return effectDefinition;
        }
        return null;
    }

    internal CombatEffectDefinition GetAirbornePullEffect(
        BattleUnitState unitState,
        SkillDefinition skillDefinition
    )
    {
        if (unitState == null || skillDefinition?.CombatProfile == null)
            return null;
        int skillLevel = _selection.GetUnitSkillLevel(unitState, skillDefinition.SkillId);
        foreach (
            CombatEffectDefinition effectDefinition
            in skillDefinition.CombatProfile.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition?.EffectKind != BattleEffectKind.ForcedMove
                || effectDefinition.ForcedMoveModeKind != BattleForcedMoveMode.AirbornePull
                || !effectDefinition.IsUnlockedAtSkillLevel(skillLevel)
            )
            {
                continue;
            }
            return effectDefinition;
        }
        return null;
    }

    private BattleRefreshMode HandleSourceRetreatDirectionClick(
        BattleUnitState activeUnit,
        Vector2I selectedCoord
    )
    {
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatEffectDefinition sourceRetreatEffect = GetSourceRetreatEffect(
            activeUnit,
            skillDefinition
        );
        BattleUnitState targetUnit = ResolveQueuedTarget();
        if (
            activeUnit == null
            || skillDefinition == null
            || sourceRetreatEffect == null
            || targetUnit == null
        )
        {
            _selection.ClearBattleSkillTargetSelection();
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("后撤目标已经失效，请重新选择攻击目标。");
            return BattleRefreshMode.Error;
        }
        if (
            !BattleSourceRetreatRules.TryResolveSelectionDirection(
                activeUnit.GetAnchorCoord(),
                selectedCoord,
                out Vector2I direction
            )
            || !BattleSourceRetreatRules.IncreasesDistanceFromTarget(
                activeUnit.GetAnchorCoord(),
                targetUnit.GetAnchorCoord(),
                direction
            )
        )
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("请选择一个使你远离攻击目标的上下左右方向。");
            return BattleRefreshMode.Error;
        }

        BattleCommand skillCommand = _selection.TargetHandler.BuildSelectedSkillCommand(
            activeUnit,
            targetUnit
        );
        if (skillCommand == null)
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("当前攻击目标已经无效。");
            return BattleRefreshMode.Error;
        }
        skillCommand.source_retreat_direction = direction;
        _selection.ActivePort?.SetQueuedSourceRetreatDirection(direction);
        return ConfirmDisplacementCommand(
            skillCommand,
            "后撤方向已确定。请点选至多两名散射次目标，再点击确认散射。",
            "当前后撤方向无效。"
        );
    }

    private BattleRefreshMode HandleForcedMoveDestinationClick(
        BattleUnitState activeUnit,
        Vector2I selectedCoord
    )
    {
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatEffectDefinition effect = GetAirbornePullEffect(
            activeUnit,
            skillDefinition
        );
        BattleUnitState targetUnit = ResolveQueuedTarget();
        if (
            activeUnit == null
            || skillDefinition == null
            || effect == null
            || targetUnit == null
        )
        {
            _selection.ClearBattleSkillTargetSelection();
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("牵引目标已经失效，请重新选择目标。");
            return BattleRefreshMode.Error;
        }
        BattleCommand command = _selection.TargetHandler.BuildSelectedSkillCommand(
            activeUnit,
            targetUnit
        );
        if (command == null)
            return BattleRefreshMode.Error;
        command.forced_move_destination_coord = selectedCoord;
        _selection.ActivePort?.SetQueuedForcedMoveDestinationCoord(selectedCoord);
        return ConfirmDisplacementCommand(
            command,
            "牵引落点已确定。请点选至多两名散射次目标，再点击确认散射。",
            "当前牵引落点无效。"
        );
    }

    private BattleRefreshMode ConfirmDisplacementCommand(
        BattleCommand command,
        string scatterPrompt,
        string fallbackFailure
    )
    {
        if (
            _selection.RangedAugmentHandler.HasSelectedAugment()
            && (_selection.ActivePort?.GetSelectedEquipmentRangedAugmentMode()
                ?? BattleEquipmentRangedAugmentMode.None)
                == BattleEquipmentRangedAugmentMode.Scatter
        )
        {
            BattlePreview basePreview = _selection.PreviewBattleCommand(command);
            if (basePreview?.allowed == true)
            {
                _selection.SetSelectionStage(
                    GameRuntimeBattleSelectionStage.EquipmentRangedScatterTargets
                );
                _selection.RefreshBattleSelectionState();
                _selection.UpdateStatus(scatterPrompt);
                return BattleRefreshMode.Overlay;
            }
        }
        _selection.RangedAugmentHandler.ApplyAugment(command);
        BattlePreview preview = _selection.PreviewBattleCommand(command);
        if (preview?.allowed == true)
            return _selection.IssueBattleCommand(command);

        _selection.RefreshBattleSelectionState();
        _selection.UpdateStatus(
            preview != null && preview.LogLinesTyped.Count > 0
                ? preview.LogLinesTyped[^1]
                : fallbackFailure
        );
        return BattleRefreshMode.Error;
    }

    private List<Vector2I> CollectSourceRetreatDirectionCoords(BattleUnitState activeUnit)
    {
        var result = new List<Vector2I>();
        BattleState battleState = _selection.GetBattleState();
        BattleUnitState targetUnit = ResolveQueuedTarget();
        if (battleState == null || activeUnit == null || targetUnit == null)
            return result;

        Vector2I sourceCoord = activeUnit.GetAnchorCoord();
        Vector2I targetCoord = targetUnit.GetAnchorCoord();
        foreach (Vector2I direction in BattleSourceRetreatRules.CardinalDirections)
        {
            Vector2I selectionCoord = sourceCoord + direction;
            if (
                BattleSourceRetreatRules.IncreasesDistanceFromTarget(
                    sourceCoord,
                    targetCoord,
                    direction
                )
                && battleState.TryGetCellTyped(selectionCoord, out _)
            )
            {
                result.Add(selectionCoord);
            }
        }
        return GameRuntimeBattleSelection.SortCoordsTyped(result);
    }

    private List<Vector2I> CollectAirbornePullDestinationCoords(BattleUnitState activeUnit)
    {
        BattleState state = _selection.GetBattleState();
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatEffectDefinition effect = GetAirbornePullEffect(
            activeUnit,
            skillDefinition
        );
        BattleUnitState targetUnit = ResolveQueuedTarget();
        if (state == null || activeUnit == null || targetUnit == null || effect == null)
            return new List<Vector2I>();
        return new List<Vector2I>(
            BattleAirbornePullRules.CollectLegalDestinations(
                state,
                _selection.GetBattleGridService(),
                activeUnit,
                targetUnit,
                effect
            )
        );
    }
}
