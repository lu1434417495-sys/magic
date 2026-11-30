using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentDefenseEventRules
{
    internal static BattleEquipmentDefenseEvent Begin(BattleAttackActionContext action, BattleState state,
        BattleUnitState attacker, IEnumerable<BattleUnitState> eligibleTargets, BattleGridService grid)
    {
        if (action == null) return null;
        var targets = eligibleTargets.Where(t => t?.IsAlive() == true).DistinctBy(t => t.unit_id).ToArray();
        var scope = new BattleEquipmentDefenseEvent(action, action.AllocateDefenseEventId(), state, attacker, targets);
        int now = state?.timeline?.current_tu ?? 0;
        foreach (var protector in targets)
        {
            if (!BattleTargetTeamRules.IsUnitValidForFilter(attacker, protector, "enemy")) continue;
            foreach (var source in BattleEquipmentDefenseRules.ActiveSources(protector))
            {
                var defense = protector.EquipmentDefenseState;
                string budget = BattleEquipmentDefenseRules.CooldownKey(source);
                if (defense.CooldownUntilTu.GetValueOrDefault(budget) > now) continue;
                int self, ally, radius, count, cooldown;
                string opportunity;
                bool automatic;
                if (source.Profile is EquipmentPreparedGuardDefenseDefinition guard)
                {
                    if (!defense.Preparations.ContainsKey(source.Key)
                        || (guard.OpportunityGroupId != "" && defense.SpentOpportunityGroups.Contains(guard.OpportunityGroupId.ToString()))
                        || (guard.FrontOnly && !BattleEquipmentDefenseRules.InFront(attacker, protector))
                        || (guard.MeleeOnly && action.DeliveryKind != BattleAttackDeliveryKind.MeleeWeapon)) continue;
                    self = guard.SelfReductionBasisPoints; ally = guard.AllyReductionBasisPoints;
                    radius = guard.AllyRadius; count = guard.MaxAllies; cooldown = guard.CooldownTu;
                    opportunity = guard.OpportunityGroupId.ToString(); automatic = false;
                }
                else if (source.Profile is EquipmentFortressFormDefenseDefinition form)
                {
                    if (!BattleEquipmentDefenseRules.FormActive(protector, source, state)
                        || (form.FrontOnly && !BattleEquipmentDefenseRules.InFront(attacker, protector))) continue;
                    self = form.SelfReductionBasisPoints; ally = form.AllyReductionBasisPoints;
                    radius = form.AuraRadius; count = form.MaxAllies; cooldown = form.AutoGuardIntervalTu;
                    opportunity = ""; automatic = true;
                }
                else continue;
                // A control/AC-only form is not a zero-strength guard candidate.
                if (self <= 0 && ally <= 0) continue;
                var reductions = new Dictionary<StringName, int> { [protector.unit_id] = self };
                if (ally > 0 && count > 0)
                {
                    foreach (var friend in targets.Where(t => t.unit_id != protector.unit_id
                        && BattleTargetTeamRules.IsUnitValidForFilter(protector, t, "ally")
                        && BattleEquipmentDefenseRules.InReach(state, grid, protector, t, radius))
                        .OrderBy(t => (double)t.GetCurrentHp() / Math.Max(t.attribute_snapshot?.GetValue("hp_max") ?? 1, 1))
                        .ThenBy(t => BattleGridDistanceService.GetDistanceBetweenUnits(protector, t))
                        .ThenBy(t => t.unit_id.ToString(), StringComparer.Ordinal).Take(count))
                        reductions[friend.unit_id] = ally;
                }
                scope.Candidates.Add(new BattleEquipmentGuardCandidate
                {
                    Protector = protector, Source = source, ReductionBasisPoints = reductions,
                    BudgetKey = budget, OpportunityGroup = opportunity, CooldownTu = cooldown, Automatic = automatic,
                });
            }
        }
        scope.Candidates.Sort((a, b) =>
        {
            int priority = b.Source.Profile.ReplacementPriority.CompareTo(a.Source.Profile.ReplacementPriority);
            if (priority != 0) return priority;
            int unit = string.CompareOrdinal(a.Protector.unit_id.ToString(), b.Protector.unit_id.ToString());
            return unit != 0 ? unit : string.CompareOrdinal(a.Source.Key, b.Source.Key);
        });
        return scope;
    }

    internal static int Reduce(BattleEquipmentDefenseEvent scope, BattleUnitState target,
        int damage, BattleDamageOriginKind origin, bool commit = true)
    {
        if (damage <= 1 || scope == null || scope.Disposed || origin != BattleDamageOriginKind.MainDirectEffect) return damage;
        var available = scope.Candidates.Where(candidate => scope.CommittedCandidates.Contains(candidate)
            || Valid(candidate, scope.State)).ToArray();
        int tier = scope.CommittedCandidate?.Source.Profile.ReplacementPriority
            ?? (available.Length > 0 ? available.Max(candidate => candidate.Source.Profile.ReplacementPriority) : int.MinValue);
        var selected = available.Where(candidate => candidate.Source.Profile.ReplacementPriority == tier
                && candidate.ReductionBasisPoints.ContainsKey(target.unit_id))
            .OrderBy(candidate => Reduced(damage, candidate.ReductionBasisPoints[target.unit_id]))
            .ThenByDescending(candidate => scope.CommittedCandidates.Contains(candidate))
            .FirstOrDefault();
        if (selected == null) return damage;
        int result = Reduced(damage, selected.ReductionBasisPoints[target.unit_id]);
        if (commit && result < damage && !scope.CommittedCandidates.Contains(selected))
        {
            var defense = selected.Protector.EquipmentDefenseState;
            if (!selected.Automatic)
            {
                defense.Preparations.Remove(selected.Source.Key);
                if (selected.OpportunityGroup != "") defense.SpentOpportunityGroups.Add(selected.OpportunityGroup);
            }
            defense.CooldownUntilTu[selected.BudgetKey] = checked((scope.State?.timeline?.current_tu ?? 0) + selected.CooldownTu);
            scope.CommittedCandidates.Add(selected);
        }
        return result;
    }

    private static bool Valid(BattleEquipmentGuardCandidate candidate, BattleState state)
    {
        var unit = candidate.Protector;
        var defense = unit.EquipmentDefenseState;
        if (unit?.IsAlive() != true || !defense.Sources.Any(s => s.Key == candidate.Source.Key)) return false;
        if (defense.CooldownUntilTu.GetValueOrDefault(candidate.BudgetKey) > (state?.timeline?.current_tu ?? 0)) return false;
        return candidate.Automatic ? BattleEquipmentDefenseRules.FormActive(unit, candidate.Source, state)
            : defense.Preparations.ContainsKey(candidate.Source.Key)
                && (candidate.OpportunityGroup == "" || !defense.SpentOpportunityGroups.Contains(candidate.OpportunityGroup));
    }

    internal static int Reduced(int damage, int basisPoints) =>
        (int)(((long)Math.Max(damage, 0) * (10000 - Math.Clamp(basisPoints, 0, 10000)) + 9999) / 10000);

    internal static bool TryCancelHit(BattleState state, BattleGridService grid, BattleUnitState attacker,
        BattleUnitState target, BattleAttackActionContext action, BattleDamageOriginKind origin)
    {
        if (state == null || origin != BattleDamageOriginKind.MainDirectEffect
            || !BattleTargetTeamRules.IsUnitValidForFilter(attacker, target, "enemy")) return false;
        foreach (var protector in state.EnumerateUnitsReadOnly().Where(p => p?.IsAlive() == true)
            .OrderBy(p => p.unit_id.ToString(), StringComparer.Ordinal))
        {
            if (!BattleTargetTeamRules.IsUnitValidForFilter(protector, target, "ally")) continue;
            foreach (var source in BattleEquipmentDefenseRules.ActiveSources(protector).OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                if (source.Profile is not EquipmentCoverInterceptionDefenseDefinition cover || !cover.CancelDirectHit
                    || !protector.EquipmentDefenseState.Preparations.TryGetValue(source.Key, out var preparation)
                    || preparation.TargetUnitId != target.unit_id
                    || !BattleEquipmentDefenseRules.InReach(state, grid, protector, target, cover.TargetRadius)) continue;
                state.GetUnitForWrite(protector.unit_id).EquipmentDefenseState.Preparations.Remove(source.Key);
                action?.DefenseEvent?.CancelledTargetIds.Add(target.unit_id);
                return true;
            }
        }
        return false;
    }
}
