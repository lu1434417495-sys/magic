using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentDefenseRules
{
    private static readonly StringName FilterAlly = "ally";
    private static readonly StringName FilterEnemy = "enemy";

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

    internal static IEnumerable<BattleUnitState> TemporaryDefenseTargets(BattleState state, BattleGridService grid,
        BattleUnitState source, BattleUnitState selected, EquipmentTemporaryAllyDefenseDefinition profile)
    {
        // Read-only scoring can supply a detached actor with a projected skill level or position.
        // The mutating OnGrantedSkill entry point separately enforces source ownership.
        if (state == null || source?.IsAlive() != true || profile == null
            || !state.TryResolveUnitReadOnly(source.unit_id, out _)) yield break;
        foreach (var target in state.EnumerateUnitsReadOnly())
        {
            if (target?.IsAlive() != true || (profile.SingleTarget && target.unit_id != selected?.unit_id)) continue;
            bool self = target.unit_id == source.unit_id;
            if (self ? !profile.IncludeSource : !BattleTargetTeamRules.IsUnitValidForFilter(source, target, FilterAlly)) continue;
            if ((self || BattleObservationRules.CanTarget(state, grid, source, target))
                && InReach(state, grid, source, target, profile.Radius)) yield return target;
        }
    }

    internal static IEnumerable<BattleEquipmentTimedDefenseGrant> ActiveTimedGrants(BattleUnitState unit, int? now = null)
    {
        if (unit?.IsAlive() != true) yield break;
        int currentTu = now ?? unit.EquipmentDefenseState.EvaluatedAtTu;
        foreach (var grant in unit.EquipmentDefenseState.TimedGrants.Values)
            if (grant.ExpiresAtTu > currentTu) yield return grant;
    }

    internal static bool StatusImmune(BattleUnitState unit, StringName statusId) =>
        statusId is not null && !statusId.IsEmpty && ActiveTimedGrants(unit).Any(g => g.StatusImmunityIds.Contains(statusId));

    internal static bool OpportunityImmune(BattleUnitState unit) =>
        ActiveTimedGrants(unit).Any(g => g.OpportunityAttackImmunity);

    internal static int MovementCapacityBonus(BattleUnitState unit, int now)
    {
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var grant in ActiveTimedGrants(unit, now))
            AddHighest(groups, grant.GroupKey, grant.MovementCapacityBonus);
        return groups.Values.Sum();
    }

    internal static void RefreshTimedGrantCapacity(BattleUnitState unit, int now)
    {
        if (unit == null) return;
        unit.EquipmentDefenseState.EvaluatedAtTu = now;
        unit.EquipmentTemporalState.UpdateTimedDefenseCapacityBonus(MovementCapacityBonus(unit, now));
        if (unit.GetCurrentMovePoints() <= unit.GetMovePointCapacity()
            || !unit.CanUseLockedMovePointsThisTurnTyped())
            unit.ClampCurrentMovePointsToCapacity();
    }

    // Explicit source loss is distinct from absence in an observation-filtered preview.
    // Run after fatal protection has settled, before later effects or reactions can read grants.
    internal static void RevokeSourceBoundGrants(BattleState state, StringName sourceUnitId,
        BattleEventBatch batch = null)
    {
        if (state == null || sourceUnitId is null || sourceUnitId.IsEmpty) return;
        int now = state.timeline?.current_tu ?? 0;
        foreach (var unit in state.GetUnitsTyped())
        {
            if (unit == null) continue;
            bool changed = false;
            foreach (var key in unit.EquipmentDefenseState.TimedGrants.Keys.ToArray())
            {
                var grant = unit.EquipmentDefenseState.TimedGrants[key];
                if (!grant.SourceBound || grant.SourceUnitId != sourceUnitId) continue;
                unit.EquipmentDefenseState.TimedGrants.Remove(key);
                changed = true;
            }
            if (!changed) continue;
            RefreshTimedGrantCapacity(unit, now);
            batch?.AddChangedUnitId(unit.unit_id);
        }
    }

    internal static string BudgetKey(BattleEquipmentDefenseSource source) =>
        source.Profile.ReplacementGroupId is not null && !source.Profile.ReplacementGroupId.IsEmpty
            ? source.Profile.ReplacementGroupId.ToString()
            : source.BindingId + ":" + source.Profile.ProfileId;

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
                StringName filter = adjacent.TeamFilter == EquipmentDefenseTeamFilterKind.Ally ? FilterAlly : FilterEnemy;
                int count = state.EnumerateUnitsReadOnly().Count(other => other?.IsAlive() == true && other.unit_id != unit.unit_id
                    && BattleTargetTeamRules.IsUnitValidForFilter(unit, other, filter)
                    && BattleGridDistanceService.GetDistanceBetweenUnits(unit, other) <= adjacent.Radius);
                if (count >= adjacent.MinUnitCount)
                    bonus = Math.Min(Math.Min(count, adjacent.MaxUnitCount) * adjacent.BonusPerUnit, adjacent.MaximumBonus);
            }
            AddHighest(groups, BudgetKey(source), bonus);
        }
        foreach (var aura in FortressAuras(state, unit, grid))
            AddHighest(groups, aura.Form.AuraReplacementGroupId.ToString(), aura.Form.AllyArmorClassBonus);
        foreach (var grant in ActiveTimedGrants(unit, state?.timeline?.current_tu ?? 0))
            AddHighest(groups, grant.GroupKey, grant.ArmorClassBonus);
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
        return ActiveTimedGrants(unit).Any(g => g.ForcedMoveImmune && (!g.ShoveOnly || shove));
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
        return ActiveTimedGrants(unit).Any(g => g.ProneImmune);
    }

    internal static int TimedAttackBonus(BattleUnitState unit, int now)
    {
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var grant in ActiveTimedGrants(unit, now))
            AddHighest(groups, grant.GroupKey, grant.AttackBonus);
        return groups.Values.Sum() + (unit?.EquipmentDefenseState.SacrificeAttackBonus ?? 0);
    }

    internal static int SaveBonus(BattleUnitState unit, int now, bool forcedMove, bool prone)
    {
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var source in ActiveSources(unit))
            if (source.Profile is EquipmentControlSaveBonusDefenseDefinition save
                && ((save.ForcedMove && forcedMove) || (save.Prone && prone))) AddHighest(groups, BudgetKey(source), save.Bonus);
        foreach (var grant in ActiveTimedGrants(unit, now))
            AddHighest(groups, grant.GroupKey, grant.SaveBonus);
        return groups.Values.Sum();
    }

    internal static IEnumerable<(BattleUnitState Protector, BattleEquipmentDefenseSource Source, EquipmentFortressFormDefenseDefinition Form)>
        FortressAuras(BattleState state, BattleUnitState target, BattleGridService grid)
    {
        if (state == null || target?.IsAlive() != true) yield break;
        foreach (var unit in state.EnumerateUnitsReadOnly())
        {
            if (unit?.IsAlive() != true || unit.unit_id == target.unit_id
                || !BattleTargetTeamRules.IsUnitValidForFilter(unit, target, FilterAlly)) continue;
            foreach (var source in ActiveSources(unit))
                if (source.Profile is EquipmentFortressFormDefenseDefinition form && FormActive(unit, source, state)
                    && InReach(state, grid, unit, target, form.AuraRadius)) yield return (unit, source, form);
        }
    }

    internal static void RefreshAuraImmunities(BattleState state, BattleGridService grid,
        BattleEventBatch batch = null)
    {
        if (state == null) return;
        var units = new List<BattleUnitState>(state.UnitCount);
        var activeAuras = new List<(BattleUnitState Protector, EquipmentFortressFormDefenseDefinition Form)>();
        foreach (BattleUnitState unit in state.EnumerateUnitsReadOnly(snapshotMembership: false))
        {
            if (unit == null) continue;
            units.Add(unit);
            if (!unit.IsAlive()) continue;
            foreach (BattleEquipmentDefenseSource source in ActiveSources(unit))
            {
                if (source.Profile is EquipmentFortressFormDefenseDefinition form
                    && FormActive(unit, source, state))
                    activeAuras.Add((unit, form));
            }
        }
        foreach (BattleUnitState unit in units)
        {
            bool forcedMove = false;
            bool prone = false;
            if (unit.IsAlive()) foreach (var aura in activeAuras)
            {
                if (aura.Protector.unit_id == unit.unit_id
                    || !BattleTargetTeamRules.IsUnitValidForFilter(aura.Protector, unit, FilterAlly)
                    || !InReach(state, grid, aura.Protector, unit, aura.Form.AuraRadius))
                    continue;
                forcedMove |= aura.Form.ForcedMoveImmune;
                prone |= aura.Form.ProneImmune;
            }
            if (forcedMove == unit.EquipmentDefenseState.AuraForcedMoveImmune
                && prone == unit.EquipmentDefenseState.AuraProneImmune)
                continue;
            var defense = state.GetUnitForWrite(unit.unit_id).EquipmentDefenseState;
            defense.AuraForcedMoveImmune = forcedMove;
            defense.AuraProneImmune = prone;
            batch?.AddChangedUnitId(unit.unit_id);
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
        && BattleTargetTeamRules.IsUnitValidForFilter(attacker, defender, FilterEnemy)
        && BattleFacingRules.CenterTwice(attacker) != BattleFacingRules.CenterTwice(defender)
        && BattleFacingRules.GetAttackSide(attacker, defender) == BattleAttackSide.Front;

    private static void AddHighest(Dictionary<string, int> groups, string key, int value)
    { if (value > 0) groups[key] = Math.Max(groups.GetValueOrDefault(key), value); }
}
