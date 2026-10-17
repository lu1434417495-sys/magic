using System;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private sealed class EquipmentSpellScope : IDisposable
    {
        private readonly BattleUnitState _unit;
        private readonly BattleEquipmentSpellCast _previous;
        internal EquipmentSpellScope(BattleUnitState unit, BattleEquipmentSpellCast cast)
        {
            _unit = unit;
            _previous = unit?.EquipmentSpellCast;
            if (unit != null) unit.EquipmentSpellCast = cast;
        }
        public void Dispose() { if (_unit != null) _unit.EquipmentSpellCast = _previous; }
    }

    private EquipmentSpellScope BeginEquipmentSpell(BattleUnitState unit, BattleCommand command,
        SkillDefinition skill, BattleSkillResolutionPolicy policy)
    {
        var cast = IsEquipmentSkillCommand(command)
            ? new BattleEquipmentSpellCast { IsEquipmentTriggered = true, SkillId = skill?.SkillId ?? new StringName(""), OptionalModifierId = command?.equipment_spell_modifier_id ?? new StringName("") }
            : BattleEquipmentSpellRules.Capture(
            Runtime?._equipment_ability_runtime_service, unit, skill, policy?.EffectDefinitions,
            RtState()?.timeline?.current_tu ?? 0, command?.equipment_spell_modifier_id ?? new StringName(""));
        return new EquipmentSpellScope(unit, cast);
    }

    private void CompleteEquipmentSpell(BattleUnitState unit) =>
        BattleEquipmentSpellRules.Complete(Runtime?._equipment_ability_runtime_service, unit,
            RtState()?.timeline?.current_tu ?? 0);
}
