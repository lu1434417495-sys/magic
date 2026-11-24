using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentSpatialRules
{
    internal static bool IsPhaseActive(BattleUnitState unit, int now) => unit?.IsAlive() == true
        && unit.EquipmentSpatialState.Permissions.Values.Any(p => p.ExpiresAtTu > now);
    internal static bool IsFormActive(BattleUnitState unit, int now) => unit?.IsAlive() == true
        && unit.EquipmentSpatialState.Permissions.Values.Any(p => p.Form && p.ExpiresAtTu > now);
    internal static int WallBudget(BattleUnitState unit, int now) => unit?.IsAlive() == true
        ? unit.EquipmentSpatialState.Permissions.Values.Where(p => p.ExpiresAtTu > now).Select(p => p.WallEdgesRemaining).DefaultIfEmpty(0).Max() : 0;
    internal static bool HasTrueSight(BattleUnitState unit, int now, int distance) => unit?.IsAlive() == true
        && unit.EquipmentSpatialState.Sources.Any(s => s.Profile.Kind == EquipmentSpatialProfileKind.Form && distance <= s.Profile.Radius
            && unit.EquipmentSpatialState.Permissions.Values.Any(p => p.SourceKey == s.Key && p.Form && p.ExpiresAtTu > now));
    internal static bool ForceShelterActive(BattleUnitState unit, int now) => unit?.IsAlive() == true
        && unit.EquipmentSpatialState.AuraGrants.Values.Any(g => g.ExpiresAtTu > now);
    internal static StringName ResolveForceShelterSourceId(BattleUnitState unit, int now)
    {
        if (unit?.IsAlive() != true) return "equipment_spatial_force_shelter";
        foreach (var grant in unit.EquipmentSpatialState.AuraGrants.Values)
            if (grant.ExpiresAtTu > now && grant.StatusId != "") return grant.StatusId;
        return "equipment_spatial_force_shelter";
    }
    internal static StringName ResolveActiveFormSourceId(BattleUnitState unit, int now) =>
        ResolveActivePermissionSourceId(unit, now, formOnly: true, "equipment_spatial_form");
    internal static StringName ResolveActivePhaseSourceId(BattleUnitState unit, int now) =>
        ResolveActivePermissionSourceId(unit, now, formOnly: false, "equipment_spatial_phase");
    private static StringName ResolveActivePermissionSourceId(
        BattleUnitState unit, int now, bool formOnly, StringName fallback)
    {
        if (unit?.IsAlive() != true) return fallback;
        foreach (var permission in unit.EquipmentSpatialState.Permissions.Values)
        {
            if (permission.ExpiresAtTu <= now || (formOnly && !permission.Form)) continue;
            var source = unit.EquipmentSpatialState.Sources.FirstOrDefault(s => s.Key == permission.SourceKey);
            if (source?.Profile?.ProfileId is { } profileId && profileId != "") return profileId;
            if (source?.BindingId is { } bindingId && bindingId != "") return bindingId;
        }
        return fallback;
    }
    internal static bool HasActiveFormGroup(BattleUnitState unit, StringName groupId, int now) => unit?.IsAlive() == true
        && unit.EquipmentSpatialState.Permissions.TryGetValue(groupId.ToString(), out var p) && p.Form && p.ExpiresAtTu > now;
    internal static bool AllowsTeleport(BattleUnitState unit, BattleTeleportReason reason) => unit?.IsAlive() == true
        && (!(reason is BattleTeleportReason.SelfVoluntary or BattleTeleportReason.ReactionVoluntary or BattleTeleportReason.AllyAccepted)
            || !BattleCommandCategoryLockRules.MovementLocked(unit))
        && (!(reason is BattleTeleportReason.EnemyForced or BattleTeleportReason.Banishment)
            || !unit.EquipmentSpatialState.Sources.Any(s => s.Profile.Kind == EquipmentSpatialProfileKind.ForcedTeleportImmunity));
    internal static bool IsQualifiedTeleport(BattleSuccessfulTeleportFact fact) => fact.DisplacementId > 0 && fact.PositionCommitted
        && fact.Origin != fact.CommittedLanding && fact.FinalPosition == fact.CommittedLanding && fact.AliveAfterReactions && fact.SourceQualified
        && fact.Reason is BattleTeleportReason.SelfVoluntary or BattleTeleportReason.ReactionVoluntary or BattleTeleportReason.AllyAccepted;
    internal static bool IsSafetyImprovement(bool attackInvalidated, int adjacentEnemies, int originalAdjacentEnemies) =>
        attackInvalidated || adjacentEnemies < originalAdjacentEnemies;
    internal static bool TrySetReactionEnabled(BattleUnitState unit, string group, bool enabled, bool isCurrentNormalAction)
    {
        if (!isCurrentNormalAction || unit?.IsAlive() != true || !unit.EquipmentSpatialState.Sources.Any(s => s.BudgetKey == group && s.Profile.Kind == EquipmentSpatialProfileKind.ReactionBlink)) return false;
        unit.EquipmentSpatialState.ReactionEnabled[group] = enabled;
        return true;
    }
    internal static bool CanEndForm(BattleUnitState unit, StringName skill, int now) => unit?.IsAlive() == true
        && unit.EquipmentSpatialState.Sources.Any(s => s.Profile.Kind == EquipmentSpatialProfileKind.Form && s.Profile.EndSkillId == skill
            && unit.EquipmentSpatialState.Permissions.Values.Any(p => p.SourceKey == s.Key && p.Form && p.ExpiresAtTu > now));
    internal static string GetGrantedSkillBlockReason(BattleState state, BattleUnitState unit, StringName skillId)
    {
        if (unit == null) return "";
        int now = BattleObservationRules.Now(state);
        foreach (var source in unit.EquipmentSpatialState.Sources)
        {
            var p = source.Profile;
            if (p.Kind == EquipmentSpatialProfileKind.Form)
            {
                if (p.EndSkillId == skillId && !CanEndForm(unit, skillId, now)) return "当前未处于化身状态。";
                if (p.ActivationSkillId == skillId && HasActiveFormGroup(unit, p.GroupId, now)) return "当前已处于化身状态。";
            }
            if (p.Kind == EquipmentSpatialProfileKind.ReactionBlink && p.ActivationSkillId == skillId
                && (state?.PhaseKind != BattlePhaseKind.UnitActing || state.active_unit_id != unit.unit_id)) return "只能在自己的正常行动中切换自动闪步。";
        }
        return "";
    }

    internal static bool ConsumeWallBudget(BattleUnitState unit, int now)
    {
        if (unit == null) return false;
        foreach (var entry in unit.EquipmentSpatialState.Permissions.ToArray())
            if (entry.Value.ExpiresAtTu > now && entry.Value.WallEdgesRemaining > 0)
            { unit.EquipmentSpatialState.Permissions[entry.Key] = entry.Value with { WallEdgesRemaining = entry.Value.WallEdgesRemaining - 1 }; return true; }
        return false;
    }
}
