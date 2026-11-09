using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentDefenseRules
{
    internal static int GetCriticalDowngradeChance(BattleState state, BattleUnitState unit)
    {
        int chance = 0;
        foreach (var source in ActiveSources(unit))
        {
            if (source.Profile is EquipmentCriticalDowngradeDefenseDefinition critical)
                chance = Math.Max(chance, critical.ChanceBasisPoints);
            if (source.Profile is EquipmentFortressFormDefenseDefinition fortress && FormActive(unit, source, state))
                chance = Math.Max(chance, fortress.CriticalDowngradeChanceBasisPoints);
        }
        return Math.Clamp(chance, 0, 10000);
    }

    internal static IEnumerable<BattleEquipmentDefenseSource> ActiveSources(BattleUnitState unit) =>
        unit?.IsAlive() == true ? unit.EquipmentDefenseState.Sources : Array.Empty<BattleEquipmentDefenseSource>();

    internal static string BudgetKey(BattleEquipmentDefenseSource source) =>
        source.Profile.ReplacementGroupId != "" ? source.Profile.ReplacementGroupId.ToString() : source.BindingId + ":" + source.Profile.ProfileId;

    internal static string CooldownKey(BattleEquipmentDefenseSource source) =>
        CooldownKey(source.BindingId, source.Profile);

    internal static string CooldownKey(StringName bindingId, EquipmentDefenseProfileDefinition profile) =>
        bindingId + ":" + profile.ProfileId;

    internal static bool FormActive(BattleUnitState unit, BattleEquipmentDefenseSource source, BattleState state) =>
        unit?.EquipmentDefenseState.FormExpiresAtTu.TryGetValue(source.Key, out int expiry) == true
            && expiry > (state?.timeline?.current_tu ?? 0);

    internal static int ArmorClassBonus(
        BattleState state,
        BattleUnitState unit,
        BattleGridService grid,
        BattleAttackDeliveryKind attackDeliveryKind = BattleAttackDeliveryKind.Unknown
    )
    {
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in ActiveSources(unit))
        {
            int bonus = 0;
            if (source.Profile is EquipmentStationaryDefenseDefinition stationary && unit.EquipmentDefenseState.Stationary)
                bonus = stationary.ArmorClassBonus;
            if (source.Profile is EquipmentRangedWeaponArmorClassDefenseDefinition rangedWeapon
                && attackDeliveryKind == BattleAttackDeliveryKind.RangedWeapon)
                bonus = rangedWeapon.ArmorClassBonus;
            if (source.Profile is EquipmentAdjacentArmorClassDefenseDefinition adjacent && state != null)
            {
                string filter = adjacent.TeamFilter == EquipmentDefenseTeamFilterKind.Ally ? "ally" : "enemy";
                int count = state.GetUnitsTyped().Count(other => other?.IsAlive() == true && other.unit_id != unit.unit_id
                    && BattleTargetTeamRules.IsUnitValidForFilter(unit, other, filter)
                    && BattleGridDistanceService.GetDistanceBetweenUnits(unit, other) <= adjacent.Radius);
                if (count >= adjacent.MinUnitCount)
                    bonus = Math.Min(Math.Min(count, adjacent.MaxUnitCount) * adjacent.BonusPerUnit, adjacent.MaximumBonus);
            }
            AddHighest(groups, BudgetKey(source), bonus);
        }
        foreach (var aura in FortressAuras(state, unit, grid))
            AddHighest(groups, aura.Form.AuraReplacementGroupId.ToString(), aura.Form.AllyArmorClassBonus);
        foreach (var grant in unit?.EquipmentDefenseState.TimedGrants.Values.AsEnumerable() ?? Enumerable.Empty<BattleEquipmentTimedDefenseGrant>())
            if (grant.ExpiresAtTu > (state?.timeline?.current_tu ?? 0)) AddHighest(groups, grant.GroupKey, grant.ArmorClassBonus);
        return groups.Values.Sum();
    }

    internal static bool ForcedMoveImmune(BattleUnitState unit, bool shove = false)
    {
        if (unit?.EquipmentDefenseState.AuraForcedMoveImmune == true) return true;
        foreach (var source in ActiveSources(unit))
        {
            if (source.Profile is EquipmentControlImmunityDefenseDefinition immunity && immunity.ForcedMoveImmune
                && (!immunity.ShoveOnly || shove)) return true;
            if (source.Profile is EquipmentStationaryDefenseDefinition stationary && stationary.ForcedMoveImmune
                && unit.EquipmentDefenseState.Stationary) return true;
        }
        return unit?.EquipmentDefenseState.TimedGrants.Values.Any(g => g.ForcedMoveImmune && (!g.ShoveOnly || shove)) == true;
    }

    internal static bool ProneImmune(BattleUnitState unit)
    {
        if (unit?.EquipmentDefenseState.AuraProneImmune == true) return true;
        foreach (var source in ActiveSources(unit))
        {
            if (source.Profile is EquipmentControlImmunityDefenseDefinition immunity && immunity.ProneImmune) return true;
            if (source.Profile is EquipmentStationaryDefenseDefinition stationary && stationary.ProneImmune
                && unit.EquipmentDefenseState.Stationary) return true;
        }
        return unit?.EquipmentDefenseState.TimedGrants.Values.Any(g => g.ProneImmune) == true;
    }

    internal static int TimedAttackBonus(BattleUnitState unit, int now)
    {
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var grant in unit?.EquipmentDefenseState.TimedGrants.Values.AsEnumerable() ?? Enumerable.Empty<BattleEquipmentTimedDefenseGrant>())
            if (grant.ExpiresAtTu > now) AddHighest(groups, grant.GroupKey, grant.AttackBonus);
        return groups.Values.Sum() + (unit?.EquipmentDefenseState.SacrificeAttackBonus ?? 0);
    }

    internal static int SaveBonus(BattleUnitState unit, int now, bool forcedMove, bool prone)
    {
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in ActiveSources(unit))
            if (source.Profile is EquipmentControlSaveBonusDefenseDefinition save
                && ((save.ForcedMove && forcedMove) || (save.Prone && prone))) AddHighest(groups, BudgetKey(source), save.Bonus);
        foreach (var grant in unit?.EquipmentDefenseState.TimedGrants.Values.AsEnumerable() ?? Enumerable.Empty<BattleEquipmentTimedDefenseGrant>())
            if (grant.ExpiresAtTu > now) AddHighest(groups, grant.GroupKey, grant.SaveBonus);
        return groups.Values.Sum();
    }

    internal static IEnumerable<(BattleUnitState Protector, BattleEquipmentDefenseSource Source, EquipmentFortressFormDefenseDefinition Form)>
        FortressAuras(BattleState state, BattleUnitState target, BattleGridService grid)
    {
        if (state == null || target?.IsAlive() != true) yield break;
        foreach (var unit in state.GetUnitsTyped())
        {
            if (unit?.IsAlive() != true || unit.unit_id == target.unit_id
                || !BattleTargetTeamRules.IsUnitValidForFilter(unit, target, "ally")) continue;
            foreach (var source in ActiveSources(unit))
                if (source.Profile is EquipmentFortressFormDefenseDefinition form && FormActive(unit, source, state)
                    && InReach(state, grid, unit, target, form.AuraRadius)) yield return (unit, source, form);
        }
    }

    internal static void RefreshAuraImmunities(BattleState state, BattleGridService grid)
    {
        if (state == null) return;
        foreach (var unit in state.GetUnitsTyped())
        {
            unit.EquipmentDefenseState.AuraForcedMoveImmune = false;
            unit.EquipmentDefenseState.AuraProneImmune = false;
            foreach (var aura in FortressAuras(state, unit, grid))
            {
                unit.EquipmentDefenseState.AuraForcedMoveImmune |= aura.Form.ForcedMoveImmune;
                unit.EquipmentDefenseState.AuraProneImmune |= aura.Form.ProneImmune;
            }
        }
    }

    internal static bool InReach(BattleState state, BattleGridService grid, BattleUnitState source, BattleUnitState target, int radius)
    {
        if (source?.IsAlive() != true || target?.IsAlive() != true
            || BattleGridDistanceService.GetDistanceBetweenUnits(source, target) > radius) return false;
        if (state == null || grid == null) return false;
        foreach (var ray in BattleSkillLineOfSightRules.EnumerateClearTargetLines(state, grid, source, target))
            if (!BattleBarrierBoundaryRules.BlocksProjectedEffectBetween(state, grid, ray.SourceCell, ray.TargetCell,
                Array.Empty<StringName>())) return true;
        return false;
    }

    internal static bool InReachToCell(
        BattleState state,
        BattleGridService grid,
        BattleUnitState source,
        Vector2I targetCell,
        int radius
    )
    {
        if (
            source?.IsAlive() != true
            || BattleGridDistanceService.GetDistanceFromUnitToCoord(source, targetCell) > radius
            || state == null
            || grid == null
        )
        {
            return false;
        }
        foreach (
            BattleSkillLineOfSightRay ray in
            BattleSkillLineOfSightRules.EnumerateClearTargetLines(
                state,
                grid,
                new BattleUnitReadView(source),
                targetCell
            )
        )
        {
            if (
                !BattleBarrierBoundaryRules.BlocksProjectedEffectBetween(
                    state,
                    grid,
                    ray.SourceCell,
                    ray.TargetCell,
                    Array.Empty<StringName>()
                )
            )
            {
                return true;
            }
        }
        return false;
    }

    internal static bool InFront(BattleUnitState attacker, BattleUnitState defender) =>
        attacker?.IsAlive() == true && defender?.IsAlive() == true
        && BattleTargetTeamRules.IsUnitValidForFilter(attacker, defender, "enemy")
        && BattleFacingRules.CenterTwice(attacker) != BattleFacingRules.CenterTwice(defender)
        && BattleFacingRules.GetAttackSide(attacker, defender) == BattleAttackSide.Front;

    private static void AddHighest(Dictionary<string, int> groups, string key, int value)
    { if (value > 0) groups[key] = Math.Max(groups.GetValueOrDefault(key), value); }
}
