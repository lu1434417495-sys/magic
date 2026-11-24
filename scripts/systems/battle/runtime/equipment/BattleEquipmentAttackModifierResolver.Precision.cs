using System.Collections.Generic;

internal sealed partial class BattleEquipmentAttackModifierResolver
{
    private static void CollectPrecisionAttackRollBonus(BattleAttackCheckPolicyContext context,
        BattleUnitState source, BattleUnitState target, List<BattleAttackRollModifierSpec> result)
    {
        if (context?.force_hit_no_crit != false
            || (context.has_repeat_stage_spec && context.repeat_stage_spec.stage_index > 0)) return;
        int bonus = BattleEquipmentCommandSupportRules.PrecisionAttackBonus(context.battle_state,
            source, target, context.attack_action, context.delivery_kind);
        if (bonus <= 0) return;
        result.Add(new BattleAttackRollModifierSpec
        {
            source_domain = "equipment_command_support", source_id = "precision_preparation",
            label = "稳弦准备", modifier_delta = bonus, stack_key = "equipment_precision_attack_bonus",
            stack_mode = "max", target_team_filter = "enemy", endpoint_mode = "target",
            footprint_mode = "any_cell", applies_to = "attack_roll",
        });
    }
}
