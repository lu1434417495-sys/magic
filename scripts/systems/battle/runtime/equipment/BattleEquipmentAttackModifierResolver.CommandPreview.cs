using System;
using Godot;

internal sealed partial class BattleEquipmentAttackModifierResolver
{
    bool IBattleEquipmentDamageQuery.RequiresCommandScopedPreview(BattleUnitState unit, BattleState state)
    {
        if (_collectActiveBindings == null || unit == null) return false;
        if (BattleEquipmentMovementAttackRules.CapturePlan(state, unit, true).Candidates.Count > 0) return true;
        // HuntBindings is the candidate catalog. Check the owner's current sources and timed forms.
        foreach (var hunt in BattleEquipmentHuntRules.GetActiveProfiles(state, unit))
            if (hunt.Profile.BonusOncePerRoot || hunt.Profile.CaptureBattleLimit > 0) return true;
        foreach (var active in _collectActiveBindings(unit))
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
