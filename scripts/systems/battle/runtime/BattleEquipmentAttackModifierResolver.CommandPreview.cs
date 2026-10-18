using System;
using Godot;

internal sealed partial class BattleEquipmentAttackModifierResolver
{
    bool IBattleEquipmentDamageQuery.RequiresCommandScopedPreview(BattleUnitState unit)
    {
        if (_owner == null || unit == null) return false;
        foreach (var active in _owner.CollectActiveBindings(unit))
        foreach (var reaction in active.Binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>())
        {
            if (reaction.Trigger == EquipmentAbilityTriggerKind.OnQualifiedCommandDamage
                || reaction.OnceScope == "root_command") return true;
            foreach (var action in reaction.Actions)
                if (action.PayloadDefinition is AddDamageDiceActionPayloadDefinition dice
                    && (dice.OncePerCommandTarget || dice.RequiredTargetStatusAtCommandStart != "")) return true;
        }
        return false;
    }
}
