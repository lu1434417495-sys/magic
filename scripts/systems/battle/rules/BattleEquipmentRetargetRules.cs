using System.Linq;
using Godot;

internal static class BattleEquipmentRetargetRules
{
    internal static bool CanUse(BattleState state, BattleUnitState owner, string group)
        => owner?.IsAlive() == true && state?.PhaseKind == BattlePhaseKind.UnitActing
            && state.active_unit_id == owner.unit_id
            && !owner.IsTurnCastingExhaustedTyped() && !BattleStatusSemanticTable.HasSkipTurnControl(owner)
            && owner.EquipmentTemporalState.HasRetargetToken(group)
            && owner.EquipmentTemporalState.RetargetTokens.TryGetValue(group, out var token)
            && (!token.ExpiresAfterNextNormalAction || owner.EquipmentTemporalState.NormalActionSerial <= token.GeneratedActionSerial + 1
                && owner.EquipmentTemporalState.EndedNormalActionSerial <= token.GeneratedActionSerial)
            && (token.Policy != EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry
                || (token.ExpiresAtTu > BattleObservationRules.Now(state)
                    && token.OriginalMarkExpiresAtTu > BattleObservationRules.Now(state)
                    && state.GetUnit(token.DefeatedPreyId)?.IsAlive() == false))
            && BattleEquipmentHuntRules.GetActiveMark(state, owner, group) == null
            && BattleEquipmentHuntRules.GetActiveProfiles(state, owner)
                .Any(p => p.Profile.LogicalGroupId == group && p.Profile.GrantRetargetToken
                    && p.Profile.RetargetPolicy == token.Policy);

    internal static bool CanBypassDesignationUsage(BattleState state, BattleUnitState owner, StringName skill)
    {
        var profile = BattleEquipmentHuntRules.FindDesignateProfile(state, owner, skill);
        return profile?.RetargetPolicy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry
            && CanUse(state, owner, profile.LogicalGroupId);
    }

    internal static int ApCost(BattleState state, BattleUnitState owner, StringName skill, int ordinary)
    {
        var profile = BattleEquipmentHuntRules.FindDesignateProfile(state, owner, skill);
        return profile != null && CanUse(state, owner, profile.LogicalGroupId) ? 0 : ordinary;
    }

    // Called only after a valid mark has been atomically installed.
    internal static void OnDesignated(BattleUnitState owner, string group, bool free)
    {
        if (free) owner.EquipmentTemporalState.ConsumeRetargetToken(group);
        else owner.EquipmentTemporalState.RetargetTokens.Remove(group);
    }

    internal static void OnUnitRevived(BattleState state, BattleUnitState revived)
    {
        if (state == null || revived?.IsAlive() != true) return;
        foreach (var owner in state.GetUnitsTyped())
            foreach (var pair in owner.EquipmentTemporalState.RetargetTokens.ToArray())
                if (pair.Value.Policy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry
                    && pair.Value.DefeatedPreyId == revived.unit_id)
                    owner.EquipmentTemporalState.RetargetTokens.Remove(pair.Key);
    }

    internal static void Reconcile(BattleState state)
    {
        if (state == null) return;
        foreach (var owner in state.GetUnitsTyped())
        {
            var groups = BattleEquipmentHuntRules.GetActiveProfiles(state, owner)
                .Where(p => p.Profile.GrantRetargetToken).Select(p => p.Profile.LogicalGroupId).ToHashSet();
            owner.EquipmentTemporalState.ReconcileRetargetGroups(groups);
            foreach (var group in owner.EquipmentTemporalState.RetargetTokens.Keys.ToArray())
            {
                var token = owner.EquipmentTemporalState.RetargetTokens[group];
                if (token.ExpiresAfterNextNormalAction && (owner.EquipmentTemporalState.NormalActionSerial > token.GeneratedActionSerial + 1
                        || owner.EquipmentTemporalState.EndedNormalActionSerial > token.GeneratedActionSerial)
                    || !groups.Contains(group)
                    || !BattleEquipmentHuntRules.GetActiveProfiles(state, owner).Any(p => p.Profile.LogicalGroupId == group
                        && p.Profile.GrantRetargetToken && p.Profile.RetargetPolicy == token.Policy)
                    || BattleEquipmentHuntRules.GetActiveMark(state, owner, group) != null
                    || token.Policy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry
                        && (token.ExpiresAtTu <= BattleObservationRules.Now(state)
                            || token.OriginalMarkExpiresAtTu <= BattleObservationRules.Now(state)
                            || state.GetUnit(token.DefeatedPreyId)?.IsAlive() != false))
                    owner.EquipmentTemporalState.RetargetTokens.Remove(group);
            }
        }
    }
}
