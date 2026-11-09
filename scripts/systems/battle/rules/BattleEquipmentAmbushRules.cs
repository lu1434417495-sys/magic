using System.Collections.Generic;

internal static class BattleEquipmentAmbushRules
{
    // Pure query: consumption belongs to the canonical damage resolver after a successful hit.
    internal static void Collect(BattleEquipmentAbilityDirectDamageContext context, List<BattleEquipmentAbilityBonusDamageDiceResult> result)
    {
        var plan = context?.SourceUnit == null ? null : context.AttackAction?.RootDamageState.GetAmbushPlan(context.SourceUnit.unit_id);
        if (plan?.OwnNormalAction != true || context.SourceUnit == null || context.TargetUnit == null
            || context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect || !context.IsMainDirectEffect
            || !context.HasAttackCheck || !context.AttackSucceeded || context.DeliveryKind != BattleAttackDeliveryKind.MeleeWeapon
            || context.AttackAction.Origin.OriginKind != "player_command"
            || context.SourceUnit.faction_id == "" || context.TargetUnit.faction_id == ""
            || context.SourceUnit.faction_id == context.TargetUnit.faction_id) return;
        if (BattleInnateTraitRules.HasAmbushQualificationImmunity(context.TargetUnit)) return;
        bool rear = BattleFacingRules.GetAttackSide(new BattleUnitReadView(context.SourceUnit), new BattleUnitReadView(context.TargetUnit)) == BattleAttackSide.Rear;
        foreach (var candidate in plan.Candidates)
        {
            if (plan.IsReserved(candidate.GroupId)
                || (candidate.Ambush.ChecksAcceptedActionBudget && plan.IsConsumed(context.SourceUnit, candidate.GroupId))
                || (candidate.Ambush.RequireOrdinaryCommand && !plan.OrdinaryMeleeCommand)
                || (candidate.Ambush.RequireUnseen && !plan.WasUnseenBy(context.TargetUnit.unit_id)
                    && !(candidate.Ambush.AllowRear && rear))) continue;
            BattleEquipmentAbilityBonusDamageReplacementRules.AddCandidateBundle(result, new[] { new BattleEquipmentAbilityBonusDamageDiceResult
            {
                SourceKey = candidate.SourceKey, BindingId = candidate.BindingId, ActionId = candidate.ActionId,
                ReplacementGroupId = candidate.GroupId, ReplacementPriority = candidate.Priority,
                DiceCount = candidate.DiceCount, DiceSides = candidate.DiceSides, FlatBonus = candidate.FlatBonus,
                DamageType = candidate.DamageType, DamageTags = candidate.DamageTags,
                MitigationBypassDamageTags = candidate.MitigationBypassDamageTags, MitigationBypassTiers = candidate.MitigationBypassTiers,
                AmbushCandidate = candidate,
            } });
        }
    }
}
