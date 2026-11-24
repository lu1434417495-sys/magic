using Godot;

internal sealed partial class BattleEquipmentAttackModifierResolver : IBattleEquipmentSpellQuery
{
    public BattleEquipmentSpellCast CaptureSpell(BattleUnitState source, SkillDefinition skill) =>
        _captureSpell?.Invoke(source, skill);

    private void CollectSpellAttackBonus(BattleAttackCheckPolicyContext context,
        BattleUnitState attacker, System.Collections.Generic.List<BattleAttackRollModifierSpec> result)
    {
        var cast = attacker?.EquipmentSpellCast;
        if (cast == null || cast.SkillId != context.skill_definition?.SkillId)
            cast = CaptureSpell(attacker, context.skill_definition);
        if (!cast.IsSpell) return;
        foreach (var source in cast.Sources)
        {
            var m = source.Modifier;
            if (m.AttackBonus == 0 || !AppliesToAttackCheck(m, cast, context)) continue;
            result.Add(new BattleAttackRollModifierSpec
            {
                source_domain = "equipment_spell", source_id = m.ModifierId,
                source_instance_id = source.EffectiveInstanceKey.ToString(),
                label = "法术装备", modifier_delta = m.AttackBonus,
                stack_key = source.StateKey("attack"), endpoint_mode = "attacker",
            });
        }
    }
    private static bool AppliesToAttackCheck(EquipmentSpellModifierDefinition modifier,
        BattleEquipmentSpellCast cast, BattleAttackCheckPolicyContext context)
    {
        if (BattleEquipmentSpellEffectRules.HasUnion(modifier))
            return BattleEquipmentSpellEffectRules.AllHostileMatch(modifier, cast.HostilePrimaryEffects);
        if (modifier.DamageTag == "") return true;
        if (context.effective_effect_definitions == null)
            return cast.Tags.Contains(modifier.DamageTag);
        foreach (var effect in context.effective_effect_definitions)
            if (effect?.DamageTag == modifier.DamageTag) return true;
        return false;
    }

}
