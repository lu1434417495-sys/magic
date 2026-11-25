using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private void InitializeBattleFacing()
    {
        foreach (BattleUnitState unit in _state.Units())
        {
            Vector2I sum = Vector2I.Zero;
            int count = 0;
            foreach (BattleUnitState other in _state.Units())
            {
                if (!other.IsAlive() || other.faction_id == unit.faction_id) continue;
                sum += BattleFacingRules.CenterTwice(other);
                count++;
            }
            if (count > 0)
                unit.SetFacing(BattleFacingRules.FaceVector(
                    sum - BattleFacingRules.CenterTwice(unit) * count, unit.Facing));
        }
    }

    // Called only after the command's reaction boundary has fully drained.
    private void CompleteCommandOrRequestFacing(BattleCommand command, BattleEventBatch batch)
    {
        if (_state?.PhaseKind != BattlePhaseKind.UnitActing) return;
        BattleUnitState unit = _state.GetUnit(_state.active_unit_id);
        if (unit == null || command.unit_id != unit.unit_id) return;
        if (!unit.IsAlive()) { _end_active_turn(batch); return; }
        if (unit.GetCurrentAp() > 0 && !command.IsWait() && !_state.BonusStepEndsActivation) return;
        if (_state.ModalStateKind != BattleModalStateKind.None) return;
        ReconcileBonusStep();
        if (_state.BonusStep != null)
        {
            _state.BonusStepEndRequestedByWait |= command.IsWait();
            _state.BonusStepEndsActivation = true;
            _state.PhaseKind = BattlePhaseKind.ChoosingBonusStep;
            batch.phase_changed = true;
            batch.AddChangedUnitId(unit.unit_id);
            return;
        }
        bool explicitEndRequested = command.IsWait() || _state.BonusStepEndRequestedByWait;
        _state.BonusStepEndsActivation = false;
        _state.BonusStepEndRequestedByWait = false;
        if (!explicitEndRequested && (HasUsablePreparedMovement(unit)
            || BattleEquipmentMovementFollowupRules.HasOpportunity(_state, unit))) return;
        if (unit.ControlModeKind == BattleUnitControlMode.Manual
            && !_skill_turn_resolver.IsFacingSelectionBlocked(unit)
            && !_skill_turn_resolver.IsTurnAiOverrideActive(unit))
        {
            _state.PhaseKind = BattlePhaseKind.ChoosingFacing;
            batch.phase_changed = true;
            batch.AddChangedUnitId(unit.unit_id);
            return;
        }
        if (!_skill_turn_resolver.IsFacingSelectionBlocked(unit))
        {
            SanitizedBattleView sanitizedView = BattleObservationRules.CreateSanitizedView(
                _state,
                _grid_service,
                unit
            );
            unit.SetFacing(BattleFacingRules.ChooseDefensiveFacing(sanitizedView));
        }
        if (command.IsWait())
        {
            _record_action_issued(unit, BattleTypedNames.CommandWait);
            batch.AddLogLine($"{unit.display_name} 结束行动。");
        }
        batch.AddChangedUnitId(unit.unit_id);
        _end_active_turn(batch);
    }

    private void HandleFacingCommand(BattleCommand command, BattleEventBatch batch)
    {
        BattleUnitState unit = _state.GetUnit(_state.active_unit_id);
        if (command.unit_id != _state.active_unit_id) return;
        if (unit == null || _skill_turn_resolver.IsFacingSelectionBlocked(unit))
        {
            _end_active_turn(batch);
            return;
        }
        if (unit.ControlModeKind != BattleUnitControlMode.Manual
            || _skill_turn_resolver.IsTurnAiOverrideActive(unit))
        {
            SanitizedBattleView sanitizedView = BattleObservationRules.CreateSanitizedView(
                _state,
                _grid_service,
                unit
            );
            unit.SetFacing(BattleFacingRules.ChooseDefensiveFacing(sanitizedView));
            batch.AddChangedUnitId(unit.unit_id);
            _end_active_turn(batch);
            return;
        }
        if (command.CommandKind == BattleCommandKind.CancelFacing)
        {
            if (unit.GetCurrentAp() <= 0) return;
            _state.PhaseKind = BattlePhaseKind.UnitActing;
            batch.phase_changed = true;
            batch.AddChangedUnitId(unit.unit_id);
        }
        else if (command.CommandKind == BattleCommandKind.ConfirmFacing
            && BattleFacingRules.IsValid(command.Facing))
        {
            unit.SetFacing(command.Facing);
            batch.AddChangedUnitId(unit.unit_id);
            if (unit.GetCurrentAp() > 0)
                _record_action_issued(unit, BattleTypedNames.CommandWait);
            batch.AddLogLine($"{unit.display_name} 面向{BattleFacingRules.DisplayName(unit.Facing)}，结束行动。");
            _end_active_turn(batch);
        }
    }

    internal void FaceCommittedSkill(BattleUnitState unit, BattleCommand command, BattleEventBatch batch,
        SkillDefinition skill = null, CombatCastVariantDefinition variant = null)
    {
        if (unit == null || command == null || _state?.active_unit_id != unit.unit_id
            || _state.PhaseKind != BattlePhaseKind.UnitActing
            || EffectExecutionContext.CurrentForReporting.OriginKind != "player_command") return;
        if (skill?.CombatProfile?.TargetMode == "self") return;
        if (skill?.CombatProfile?.TargetMode == "ground")
        {
            // A ground destination for self relocation is not an attack aim.
            var effects = variant?.EffectDefinitions?.Count > 0
                ? variant.EffectDefinitions : skill.CombatProfile.EffectDefinitions;
            if (effects.Any(effect => effect.EffectKind == BattleEffectKind.ForcedMove
                && effect.ForcedMoveModeKind is BattleForcedMoveMode.Blink
                    or BattleForcedMoveMode.Retreat or BattleForcedMoveMode.Evasive)) return;
        }
        BattleUnitState target = _state.GetUnit(command.target_unit_id);
        if (target == null && command.TargetUnitIdsTyped.Count > 0)
            target = _state.GetUnit(command.TargetUnitIdsTyped[0]);
        Vector2I aim;
        if (target != null) aim = BattleFacingRules.CenterTwice(target);
        else if (command.target_coord.X >= 0 && command.target_coord.Y >= 0)
        {
            if (unit.GetOccupiedCoordsReadViewTyped().Contains(command.target_coord)) return;
            aim = command.target_coord * 2;
        }
        else if (command.TargetCoordsTyped.Count > 0) aim = command.TargetCoordsTyped[0] * 2;
        else return;
        unit.SetFacing(BattleFacingRules.ResolveRequestedFacing(unit,
            BattleFacingRules.FaceVector(aim - BattleFacingRules.CenterTwice(unit), unit.Facing)));
        batch?.AddChangedUnitId(unit.unit_id);
    }
}
