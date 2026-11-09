using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private CombatEffectDefinition CommitRitualPreparation(BattleUnitState attacker,
        SkillDefinition skill, AttackCheckInput attackCheck, BattleAttackActionContext action)
    {
        if (attackCheck.Invalid || skill == null
            || action?.Origin?.OriginKind != "player_command") return null;
        var owner = Runtime.GetEquipmentRitualRuntime()?.FindRitualOwner(attacker);
        var ritual = owner?.EquipmentRitualState;
        if (!BattleEquipmentRitualAttackPreviewRules.MatchesOrdinaryAttack(ritual, skill.SkillId)) return null;
        WeaponDice dice = BattleEquipmentRitualRules.ConsumePreparation(ritual, RtState()?.timeline?.current_tu ?? 0);
        return dice == null ? null : BattleRuntimeEffectDefinitions.Create("damage",
            damageTag: ritual.Profile.PreparationDamageTag, diceCount: dice.dice_count, diceSides: dice.dice_sides);
    }

    private AttackEffectResolutionResult ResolveRitualAttackRiders(BattleUnitState attacker,
        BattleUnitState target, SkillDefinition skill, BattleAttackActionContext action,
        BattleEventBatch batch, CombatEffectDefinition preparation, AttackEffectResolutionResult result)
    {
        if (!result.AttackSuccess || skill == null
            || action?.Origin?.OriginKind != "player_command") return result;
        var ritual = Runtime.GetEquipmentRitualRuntime()?.FindRitualOwner(attacker)?.EquipmentRitualState;
        if (!BattleEquipmentRitualAttackPreviewRules.MatchesOrdinaryAttack(ritual, skill.SkillId)) return result;
        var context = DamageResolutionContext.ForSkill(skill.SkillId).WithBattleState(RtState())
            .WithAttackAction(action).WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus)
            .WithDamageApplicationHookContext(batch, BattleEffectOrigin.EquipmentDirectReaction());
        if (preparation != null && target.IsAlive())
            result = BattleDamageResolver.MergeSupplementalResult(result, target,
                Runtime.GetDamageResolver().ResolveEffects(attacker, target, new[] { preparation }, context));
        if (target.IsAlive() && Runtime.GetEquipmentRitualRuntime()?.TryCreateOnHitEffect(attacker, target,
                RtState()?.timeline?.current_tu ?? 0, out var rider) == true)
            result = BattleDamageResolver.MergeSupplementalResult(result, target,
                Runtime.GetDamageResolver().ResolveEffects(attacker, target, new[] { rider }, context));
        return result;
    }
}
