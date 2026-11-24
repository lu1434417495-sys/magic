using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentMovementAttackRules
{
    internal static bool SourceEnabled(BattleUnitState actor, BattleMovementAttackSource source) =>
        actor?.IsAlive() == true && source?.Profile != null
        && (source.Profile.RequiredStatusId == "" || actor.HasStatusEffect(source.Profile.RequiredStatusId));

    internal static bool AllowsLockedMovement(BattleUnitState actor) => actor?.MovementAttackState.Sources.Any(s =>
        s.Profile.AllowLockedMovement && SourceEnabled(actor, s)) == true;

    internal static BattleMovementAttackCommandPlan CapturePlan(BattleState state, BattleUnitState actor, bool ordinaryCommand)
    {
        var candidates = new List<BattleMovementAttackCandidate>();
        if (actor == null || !ordinaryCommand || state?.active_unit_id != actor.unit_id
            || state.PhaseKind != BattlePhaseKind.UnitActing) return new(candidates.AsReadOnly());
        var preparation = actor.MovementAttackState;
        foreach (var source in preparation.Sources)
        {
            var p = source.Profile;
            if (!SourceEnabled(actor, source) || p.LevelDiceSteps.Count == 0 || preparation.Steps < p.MinSteps
                || preparation.IsConsumed(p.GroupId)) continue;
            int agility = Math.Max(new BattleUnitReadView(actor).GetAttributeValue("agility_modifier", 0), 0);
            candidates.Add(new(source, actor.CharacterLevel, agility, p.ResolveDiceCount(actor.CharacterLevel),
                checked(agility * p.AgilityModifierMultiplier), preparation.StraightSteps, preparation.NormalActionSerial));
        }
        return new(Array.AsReadOnly(candidates.OrderByDescending(c => c.Source.Profile.ReplacementPriority)
            .ThenBy(c => c.Source.BindingId.ToString(), StringComparer.Ordinal)
            .ThenBy(c => c.Source.Profile.ProfileId.ToString(), StringComparer.Ordinal)
            .GroupBy(c => c.Source.Profile.GroupId).Select(g => g.First()).ToArray()));
    }

    internal static void Collect(BattleEquipmentAbilityDirectDamageContext context,
        List<BattleEquipmentAbilityBonusDamageDiceResult> result)
    {
        if (context?.SourceUnit == null || context.TargetUnit == null || context.AttackAction == null
            || !context.AttackAction.RootDamageState.OrdinaryMeleeCommand
            || context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect || !context.IsMainDirectEffect
            || !context.HasAttackCheck || !context.AttackSucceeded || !context.IncludesWeaponDamage
            || context.DeliveryKind != BattleAttackDeliveryKind.MeleeWeapon
            || context.AttackAction.Origin?.OriginKind != "player_command"
            || context.AttackAction.SegmentRole != BattleAttackSegmentRole.Primary
            || context.SourceUnit.faction_id == context.TargetUnit.faction_id) return;
        var root = context.AttackAction.RootDamageState;
        var plan = root.GetMovementAttackPlan(context.SourceUnit.unit_id)
            ?? CapturePlan(context.BattleState, context.SourceUnit, root.OrdinaryMeleeCommand);
        foreach (var candidate in plan.Candidates)
        {
            var source = candidate.Source;
            var p = source.Profile;
            if (plan.IsReserved(p.GroupId) || context.SourceUnit.IsAlive() != true
                || !context.SourceUnit.MovementAttackState.Sources.Any(s => s.SourceKey == source.SourceKey
                    && s.Profile.ProfileId == p.ProfileId)) continue;
            BattleEquipmentAbilityBonusDamageReplacementRules.AddCandidateBundle(result, new[]
            { new BattleEquipmentAbilityBonusDamageDiceResult
                {
                    SourceKey = source.SourceKey, BindingId = source.BindingId, ActionId = p.ProfileId, DamageSourceGroup = p.GroupId,
                    ReplacementGroupId = p.GroupId, ReplacementPriority = p.ReplacementPriority,
                    DiceCount = candidate.DiceCount, DiceSides = p.DiceSides, FlatBonus = candidate.FlatBonus,
                    DamageType = p.DamageTag, DamageTags = new[] { p.DamageTag }, MovementAttackCandidate = candidate,
                }
            });
        }
    }
}
