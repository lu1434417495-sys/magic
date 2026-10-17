using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleAiEquipmentMeleeChoice(BattleCommand Command,BattlePreview Preview,BattleAiScoreInput ScoreInput);
internal static class BattleAiEquipmentMeleePolicy
{
    internal static BattleAiEquipmentMeleeChoice SelectBest(BattleAiContext context,SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,BattleCommand baselineCommand,BattlePreview baselinePreview,
        BattleAiScoreInput baselineScore,Func<BattleCommand,BattlePreview,BattleAiScoreInput> buildScore)
    {
        if (context?.unit_state == null || baselineScore == null || baselinePreview?.allowed != true
            || context.unit_state.GetWeaponProjectionReadViewTyped().Values.RangeType == "ranged"
            || !effects.Any(e => e.EffectKind == BattleEffectKind.Damage && e.AddWeaponDice)) return null;
        var options = BattleEquipmentMeleeOptionRules.Query(context.unit_state,context.state,context.GetEquipmentAbilityBindingIndexTyped());
        var pools = new List<StringName> { "" };
        var bursts = new List<(StringName Id,int Count)> { ("",0) };
        foreach (var o in options)
        {
            if (o.PoolId != "" && o.AvailableCharges > 0) pools.Add(o.PoolId);
            for (int count = 1; count <= o.BurstRemaining; count++) bursts.Add((o.BurstModifierId,count));
        }
        BattleAiEquipmentMeleeChoice best = null;
        foreach (var pool in pools) foreach (var burst in bursts)
        {
            if (pool == "" && burst.Count == 0) continue;
            var command = baselineCommand.Clone();
            command.equipment_discharge_pool_id = pool;
            command.equipment_melee_burst_modifier_id = burst.Id;
            command.equipment_melee_burst_segments = burst.Count;
            var preview = context.PreviewCommand(command);
            if (preview?.allowed != true) continue;
            var score = buildScore(command,preview);
            if (score == null || score.total_score <= (best?.ScoreInput ?? baselineScore).total_score
                || score.estimated_enemy_damage <= baselineScore.estimated_enemy_damage
                || score.estimated_friendly_fire_damage > baselineScore.estimated_friendly_fire_damage) continue;
            best = new(command,preview,score);
        }
        return best;
    }
}
