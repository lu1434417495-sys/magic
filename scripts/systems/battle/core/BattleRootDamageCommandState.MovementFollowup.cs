using System.Collections.Generic;
using Godot;

internal sealed partial class BattleRootDamageCommandState
{
    private readonly HashSet<(StringName Actor, StringName Target, long Attack)> _movementFollowupKills = new();
    internal void RecordMovementFollowupKill(StringName actor, StringName target)
    {
        if (!OrdinaryMeleeCommand) return;
        foreach (var fact in GetAttackResolutions())
            if (fact.AttackerUnitId == actor && fact.DefenderUnitId == target && fact.AttackSucceeded
                && fact.IncludesWeaponDamage && fact.DeliveryKind == BattleAttackDeliveryKind.MeleeWeapon
                && fact.SegmentRole == BattleAttackSegmentRole.Primary && fact.Origin?.OriginKind == "player_command")
                _movementFollowupKills.Add((actor, target, fact.ActionId.Value));
    }
    internal bool IsMovementFollowupKill(in BattleAttackResolutionFact fact) =>
        _movementFollowupKills.Contains((fact.AttackerUnitId, fact.DefenderUnitId, fact.ActionId.Value));
    internal void CopyMovementFollowupKillsTo(BattleRootDamageCommandState copy) =>
        copy._movementFollowupKills.UnionWith(_movementFollowupKills);
    internal IEnumerable<string> CaptureMovementFollowupKills()
    {
        foreach (var kill in _movementFollowupKills)
            yield return $"movement_followup_kill:{kill.Actor}:{kill.Target}:{kill.Attack}";
    }
}
