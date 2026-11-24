using System.Linq;
using System.Collections.Generic;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private void CaptureEquipmentPreyDeath(BattleUnitState prey)
    {
        if (prey == null || prey.IsAlive() || _state == null) return;
        var root = _attackActionCoordinator?.CurrentRootDamageState;
        if (root == null) return;
        foreach (var mark in _state.GetEquipmentTargetMarksTyped())
        {
            if (mark.TargetUnitId != prey.unit_id || mark.LogicalGroupId == ""
                || mark.ExpiresAtTu <= BattleObservationRules.Now(_state)) continue;
            var owner = _state.GetUnit(mark.SourceUnitId);
            if (owner?.IsAlive() != true) continue;
            var profile = BattleEquipmentHuntRules.GetActiveProfiles(_state, owner)
                .Select(p => p.Profile).FirstOrDefault(p => p.LogicalGroupId == mark.LogicalGroupId
                    && p.GrantRetargetToken);
            if (profile == null) continue;
            if (profile.RetargetRequiresCapture
                && (!root.HuntPlans.TryGetValue((owner.unit_id, mark.LogicalGroupId), out var hunt)
                    || !hunt.CaptureLethalFact || hunt.Capture == null
                    || BattleNonlethalDefeatRules.IsNonlethalDefeated(prey))) continue;
            // Freeze qualification before cleanup reveals the corpse or clears concealment.
            bool observed = profile.RequirePersonalObservation
                ? BattleObservationRules.CanPersonallyObserve(_state, _grid_service, owner, prey, revealDefeated: false)
                : BattleObservationRules.ResolveForFaction(_state, _grid_service, owner.faction_id,
                    prey, revealDefeated: false).CanTarget;
            if (!observed) continue;
            int tokenExpires = profile.RetargetPolicy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry
                ? System.Math.Min(mark.ExpiresAtTu, checked(BattleObservationRules.Now(_state) + profile.RetargetTokenDurationTu)) : 0;
            root.RegisterPreyDeath(new(owner.unit_id, mark.LogicalGroupId, prey.unit_id,
                owner.EquipmentTemporalState.NormalActionSerial,
                owner.EquipmentTemporalState.RetargetContinuityRevision.GetValueOrDefault(mark.LogicalGroupId),
                profile.RetargetPolicy, mark.ExpiresAtTu, tokenExpires, profile.RetargetExpiresAfterNextNormalAction));
        }
    }

    private void SettleEquipmentPreyDeaths(BattleRootDamageCommandState root, BattleEventBatch batch)
    {
        SettleEquipmentPreyBounties(root, batch);
        foreach (var pending in root.TakePreyDeaths())
        {
            var owner = _state?.GetUnit(pending.OwnerId);
            var prey = _state?.GetUnit(pending.PreyId);
            if (owner?.IsAlive() != true || prey == null || prey.IsAlive()
                || owner.EquipmentTemporalState.RetargetContinuityRevision.GetValueOrDefault(pending.GroupId) != pending.ContinuityRevision
                || !BattleEquipmentHuntRules.GetActiveProfiles(_state, owner)
                    .Any(p => p.Profile.LogicalGroupId == pending.GroupId && p.Profile.GrantRetargetToken
                        && p.Profile.RetargetPolicy == pending.Policy)
                || BattleEquipmentHuntRules.GetActiveMark(_state, owner, pending.GroupId) != null
                || pending.Policy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry
                    && (pending.ExpiresAtTu <= BattleObservationRules.Now(_state)
                        || pending.OriginalMarkExpiresAtTu <= BattleObservationRules.Now(_state))) continue;
            if (owner.EquipmentTemporalState.GrantRetargetToken(pending.GroupId, pending.PreyId,
                pending.GeneratedActionSerial, pending.Policy, pending.OriginalMarkExpiresAtTu,
                pending.ExpiresAtTu, pending.ExpiresAfterNextNormalAction)) batch?.AddChangedUnitId(owner.unit_id);
        }
    }

    private void CaptureEquipmentPreyBounty(BattleUnitState prey, BattleUnitState killer)
    {
        var root = _attackActionCoordinator?.CurrentRootDamageState;
        if (root == null || prey == null || prey.IsAlive() || killer?.IsAlive() != true
            || prey.faction_id == killer.faction_id) return;
        foreach (var mark in _state.GetEquipmentTargetMarksTyped())
        {
            if (mark.TargetUnitId != prey.unit_id || mark.LogicalGroupId == ""
                || mark.ExpiresAtTu <= BattleObservationRules.Now(_state)) continue;
            var owner = _state.GetUnit(mark.SourceUnitId);
            if (owner?.IsAlive() != true || owner.faction_id != killer.faction_id
                || !BattleObservationRules.ResolveForFaction(_state, _grid_service, killer.faction_id,
                    prey, revealDefeated: false).CanTarget) continue;
            foreach (var source in BattleEquipmentHuntRules.GetActiveProfiles(_state, owner))
            {
                var p = source.Profile;
                if (p.LogicalGroupId != mark.LogicalGroupId || p.AlliedPreyKillHealDiceCount <= 0
                    || !BattleEquipmentDefenseRules.InReach(_state, _grid_service, owner, killer, p.AuraRadius)) continue;
                root.RegisterPreyBounty(new(owner.unit_id, p.ProfileId, source.SourceKey, prey.unit_id,
                    killer.unit_id, p.AlliedPreyKillHealDiceCount, p.AlliedPreyKillHealDiceSides));
            }
        }
    }

    private void SettleEquipmentPreyBounties(BattleRootDamageCommandState root, BattleEventBatch batch)
    {
        foreach (var bounty in root.TakePreyBounties())
        {
            var prey = _state?.GetUnit(bounty.PreyId);
            var killer = _state?.GetUnit(bounty.KillerId);
            var owner = _state?.GetUnit(bounty.OwnerId);
            if (prey == null || prey.IsAlive() || killer?.IsAlive() != true || owner?.IsAlive() != true
                || !BattleEquipmentHuntRules.GetActiveProfiles(_state, owner).Any(p => p.SourceKey == bounty.SourceKey
                    && p.Profile.ProfileId == bounty.ProfileId)) continue;
            int previousHp = killer.GetCurrentHp();
            _damage_resolver.ResolveEffects(owner, killer,
                new[] { BattleRuntimeEffectDefinitions.Heal(bounty.DiceCount, bounty.DiceSides, 0, 0) },
                DamageResolutionContext.Empty().WithBattleState(_state)
                    .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction));
            if (killer.GetCurrentHp() > previousHp) batch?.AddChangedUnitId(killer.unit_id);
        }
    }
}
