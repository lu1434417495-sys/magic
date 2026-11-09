using Godot;

public sealed partial class BattleRuntimeModule
{
    internal bool CanDiscardTemporarySkill(StringName unitId, StringName grantId)
    {
        if (_state == null || _state.PhaseKind != BattlePhaseKind.UnitActing
            || _state.ModalStateKind != BattleModalStateKind.None || _state.active_unit_id != unitId
            || unitId == "" || grantId == "" || !_state.TryGetUnitTyped(unitId, out var unit)
            || unit?.IsAlive() != true || unit.ControlModeKind != BattleUnitControlMode.Manual
            || _skill_turn_resolver?.IsTurnAiOverrideActive(unit) == true)
            return false;
        return unit.TemporarySkills?.FindGrant(grantId) != null;
    }

    // Explicit player housekeeping: no AP, period-use refund, cooldown reset or AI policy.
    internal bool TryDiscardTemporarySkill(StringName unitId, StringName grantId)
    {
        if (!CanDiscardTemporarySkill(unitId, grantId)) return false;
        _state.TryGetUnitTyped(unitId, out var unit);
        unit.TemporarySkills.RemoveInvalid(grant => grant.GrantId != grantId);
        return true;
    }
}
