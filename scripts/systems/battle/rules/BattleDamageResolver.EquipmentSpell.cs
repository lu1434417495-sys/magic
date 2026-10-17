using System;
using Godot;

public partial class BattleDamageResolver
{
    private BattleEquipmentSpellCast ResolveEquipmentSpell(BattleUnitState source, DamageResolutionContext context)
    {
        if (source == null || context == null || context.SkillId == ""
            || context.DamageApplicationHookOrigin?.OriginKind != "player_command"
            || context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect) return null;
        if (source.EquipmentSpellCast?.SkillId == context.SkillId) return source.EquipmentSpellCast;
        var captured = _skillDefinitionIndex.TryGetValue(context.SkillId, out var skill)
            ? (_equipment_ability_damage_query as IBattleEquipmentSpellQuery)?.CaptureSpell(source, skill) : null;
        if (context.IsDetachedPreview) source.EquipmentSpellCast = captured;
        return captured;
    }

    private DicePoolRollResult RollEquipmentSpellMainBonus(BattleEquipmentSpellCast cast,
        BattleUnitState target, StringName tag, DamageResolutionContext context, StringName rollMode,
        out int flat)
    {
        flat = 0;
        var result = DicePoolRollResult.Empty;
        if (cast?.IsSpell != true || target == null) return result;
        bool first = !cast.BonusTargets.Contains(target.unit_id);
        bool hasOnce = false;
        foreach (var source in cast.Sources)
        {
            var m = source.Modifier;
            if (!cast.Applies(m, tag)) continue;
            flat += m.MainDamageFlatBonus;
            if (m.MainDamageDiceCount > 0)
                result = CombineDicePoolRolls(result, RollDicePool(m.MainDamageDiceCount, m.MainDamageDiceSides, 0, "equipment_spell_main", rollMode));
            if (!first) continue;
            if (cast.ReadySources.Contains(source.StateKey("followup")) && m.FollowupDamageDiceCount > 0)
            {
                result = CombineDicePoolRolls(result, RollDicePool(m.FollowupDamageDiceCount, m.FollowupDamageDiceSides, 0, "equipment_spell_followup", rollMode));
                hasOnce = true;
            }
            if (cast.OptionalModifierId == m.ModifierId && m.OptionalDamageDiceCount > 0)
            {
                result = CombineDicePoolRolls(result, RollDicePool(m.OptionalDamageDiceCount, m.OptionalDamageDiceSides, 0, "equipment_spell_optional", rollMode));
                hasOnce = true;
            }
        }
        // Resolution owns this ledger; preview branches have their own cloned cast snapshot.
        if (hasOnce && (!context.IsPreview || context.IsDetachedPreview)) cast.BonusTargets.Add(target.unit_id);
        return result;
    }

    private void RecordEquipmentSpellHpLoss(BattleUnitState source, BattleUnitState target,
        DamageResolutionContext context, DamageEventResult damageEvent, int hpDamage)
    {
        var cast = source?.EquipmentSpellCast;
        if (cast?.Committed != true || cast.SkillId != context?.SkillId || hpDamage <= 0
            || context.DamageApplicationHookOrigin?.OriginKind != "player_command"
            || context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect
            || source.faction_id == "" || target?.faction_id == "" || source.faction_id == target?.faction_id
            ) return;
        bool qualifying = false;
        foreach (var sourceModifier in cast.Sources)
            if (cast.Applies(sourceModifier.Modifier, damageEvent.DamageTag) && (sourceModifier.Modifier.FollowupDamageDiceCount > 0 || sourceModifier.Modifier.RefundPaidMpPercent > 0)) qualifying = true;
        if (!qualifying) return;
        if (!context.IsPreview || context.IsDetachedPreview) cast.DamagedEnemies.Add(target.unit_id);
    }
}
