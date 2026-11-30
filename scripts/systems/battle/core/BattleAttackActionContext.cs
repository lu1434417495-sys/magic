using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly record struct BattleAttackActionId(long Value)
{
    internal bool IsValid => Value > 0;
}

// Orthogonal to damage origin: a skill milestone is still direct skill damage
// for existing defenses, but must not masquerade as another ordinary attack.
internal enum BattleAttackSegmentRole
{
    Primary,
    SkillMilestoneReward,
}

internal sealed class BattleAttackActionContext
{
    internal BattleAttackActionContext(
        BattleAttackActionId actionId,
        long rootBoundaryId,
        BattleEffectOrigin origin,
        BattleAttackDeliveryKind deliveryKind,
        BattleRootDamageCommandState rootDamageState = null
    )
    {
        if (!actionId.IsValid)
            throw new ArgumentException("attack action id is invalid");
        if (rootBoundaryId <= 0)
            throw new ArgumentOutOfRangeException(nameof(rootBoundaryId));
        if (deliveryKind == BattleAttackDeliveryKind.Unknown)
            throw new ArgumentException("attack delivery kind is required");
        ActionId = actionId;
        RootBoundaryId = rootBoundaryId;
        Origin = origin ?? throw new ArgumentNullException(nameof(origin));
        DeliveryKind = deliveryKind;
        RootDamageState = rootDamageState ?? new BattleRootDamageCommandState();
    }

    internal BattleAttackActionId ActionId { get; }
    internal long RootBoundaryId { get; }
    internal BattleEffectOrigin Origin { get; }
    internal BattleAttackDeliveryKind DeliveryKind { get; }
    internal BattleRootDamageCommandState RootDamageState { get; }
    internal BattleEquipmentDefenseEvent DefenseEvent { get; set; }
    internal BattleAttackSegmentRole SegmentRole { get; private set; }

    internal IDisposable EnterSegmentRole(BattleAttackSegmentRole role)
    {
        if (!Enum.IsDefined(role)) throw new ArgumentOutOfRangeException(nameof(role));
        var scope = new SegmentRoleScope(this, SegmentRole);
        SegmentRole = role;
        return scope;
    }

    private sealed class SegmentRoleScope(BattleAttackActionContext owner, BattleAttackSegmentRole previous) : IDisposable
    {
        private BattleAttackActionContext _owner = owner;
        public void Dispose()
        {
            if (_owner == null) return;
            _owner.SegmentRole = previous;
            _owner = null;
        }
    }
    // Detached expected previews resolve one effect at a time. Preserve its command
    // segment identity so later HP loss cannot qualify an earlier shielded ambush.
    internal int PreviewEffectOrdinalOffset { get; set; }
    private int _nextDefenseOccurrence;
    private long _nextDamagePacketOccurrence;
    internal DefenseEventId AllocateDefenseEventId() => new(RootBoundaryId, ActionId.Value, checked(++_nextDefenseOccurrence));
    internal DamagePacketId AllocateDamagePacketId(StringName target) => new(RootBoundaryId, ActionId.Value, checked(++_nextDamagePacketOccurrence), target);

    internal BattleAttackActionContext CloneForDetachedPreview(BattleRootDamageCommandState rootState = null) => new(
        ActionId, RootBoundaryId, Origin, DeliveryKind, rootState ?? RootDamageState.Clone())
    {
        _nextDefenseOccurrence = _nextDefenseOccurrence,
        _nextDamagePacketOccurrence = _nextDamagePacketOccurrence,
        PreviewEffectOrdinalOffset = PreviewEffectOrdinalOffset,
        SegmentRole = SegmentRole,
        ReservedChargeOpportunitySourceKey = ReservedChargeOpportunitySourceKey,
        ReservedChargeOpportunityTargetId = ReservedChargeOpportunityTargetId,
    };

    internal string ReservedChargeOpportunitySourceKey { get; private set; } = "";
    internal StringName ReservedChargeOpportunityTargetId { get; private set; } = "";

    internal void ReserveChargeOpportunity(string sourceKey, StringName targetUnitId)
    {
        if (string.IsNullOrEmpty(ReservedChargeOpportunitySourceKey))
        {
            ReservedChargeOpportunitySourceKey = sourceKey ?? "";
            ReservedChargeOpportunityTargetId =
                ProgressionDataUtils.to_string_name(targetUnitId);
        }
    }

    internal string GetChargeOpportunitySourceKey(StringName targetUnitId) =>
        ReservedChargeOpportunityTargetId
            == ProgressionDataUtils.to_string_name(targetUnitId)
            ? ReservedChargeOpportunitySourceKey
            : "";
}

internal readonly record struct BattleEquipmentSpellCompletion(StringName OwnerId, BattleEquipmentSpellCast Cast);

internal sealed partial class BattleRootDamageCommandState
{
    private readonly Dictionary<StringName, BattleMovementAttackCommandPlan> _movementAttackPlans = new();
    internal BattleMovementAttackCommandPlan GetMovementAttackPlan(StringName actor) => _movementAttackPlans.GetValueOrDefault(actor);
    internal void RegisterMovementAttackPlan(StringName actor, BattleMovementAttackCommandPlan plan) { if (plan != null) _movementAttackPlans[actor] = plan; }
    internal IEnumerable<(StringName ActorId, BattleMovementAttackCommandPlan Plan)> EnumerateMovementAttackPlans()
    { foreach (var pair in _movementAttackPlans) yield return (pair.Key, pair.Value); }
    internal Dictionary<StringName, int> AcceptedCharacterLevels { get; } = new();
    internal Dictionary<(StringName, string), BattleHuntRootPlan> HuntPlans { get; } = new();
    internal bool HuntCaptureRoot { get; set; }
    internal bool OrdinaryMeleeCommand { get; set; } = true;
    private readonly Dictionary<(StringName, string), BattlePendingPreyDeath> _preyDeaths = new();
    private readonly Dictionary<StringName, BattlePendingPreyBounty> _preyBounties = new();
    internal void RegisterPreyBounty(BattlePendingPreyBounty bounty)
    {
        if (!_preyBounties.TryGetValue(bounty.PreyId, out var prior)
            || bounty.DiceCount * (bounty.DiceSides + 1) > prior.DiceCount * (prior.DiceSides + 1))
            _preyBounties[bounty.PreyId] = bounty;
    }
    internal BattlePendingPreyBounty[] TakePreyBounties()
    {
        var result = new List<BattlePendingPreyBounty>(_preyBounties.Values).ToArray();
        _preyBounties.Clear();
        return result;
    }
    internal void RegisterPreyDeath(BattlePendingPreyDeath death) => _preyDeaths.TryAdd((death.OwnerId, death.GroupId), death);
    internal void RemovePreyDeathsForTarget(StringName targetId)
    {
        foreach (var plan in HuntPlans.Values)
            if (plan.TargetId == targetId) plan.CaptureLethalFact = false;
        foreach (var pair in _preyDeaths.ToArray())
            if (pair.Value.PreyId == targetId
                && pair.Value.Policy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry)
                _preyDeaths.Remove(pair.Key);
    }
    internal BattlePendingPreyDeath[] TakePreyDeaths()
    {
        var result = new List<BattlePendingPreyDeath>(_preyDeaths.Values).ToArray();
        _preyDeaths.Clear();
        return result;
    }
    private readonly List<BattleGrantedSkillSettlementSnapshot> _grantedSkillSettlements = new();
    internal void RegisterGrantedSkillSettlement(BattleGrantedSkillSettlementSnapshot pending) => _grantedSkillSettlements.Add(pending);
    internal BattleGrantedSkillSettlementSnapshot[] TakeGrantedSkillSettlements()
    {
        var pending = _grantedSkillSettlements.ToArray();
        _grantedSkillSettlements.Clear();
        return pending;
    }
    internal void ClearPendingSettlements()
    {
        _grantedSkillSettlements.Clear();
        HuntPlans.Clear();
        _spellCompletions.Clear();
        _preyDeaths.Clear();
        _preyBounties.Clear();
    }
    private readonly List<BattleEquipmentSpellCompletion> _spellCompletions = new();
    internal void RegisterSpellCompletion(StringName ownerId, BattleEquipmentSpellCast cast)
    {
        if (cast == null || cast.CompletionSettled) return;
        foreach (var pending in _spellCompletions)
            if (ReferenceEquals(pending.Cast, cast)) return;
        // Retain the command-owned snapshot, not the unit's temporary scope property.
        _spellCompletions.Add(new(ownerId, cast));
    }
    internal BattleEquipmentSpellCompletion[] TakeSpellCompletions()
    {
        var pending = _spellCompletions.ToArray();
        _spellCompletions.Clear();
        return pending;
    }

    private readonly Dictionary<StringName, BattleAmbushCommandPlan> _ambushPlans = new();
    private readonly List<BattleAttackResolutionFact> _attackResolutions = new();
    internal BattleAmbushCommandPlan GetAmbushPlan(StringName actorId) => _ambushPlans.GetValueOrDefault(actorId);
    internal void RegisterAmbushPlan(StringName actorId, BattleAmbushCommandPlan plan)
    {
        if (plan != null) _ambushPlans[actorId] = plan;
    }
    internal IEnumerable<(StringName ActorId, BattleAmbushCommandPlan Plan)> EnumerateAmbushPlans()
    {
        foreach (var entry in _ambushPlans) yield return (entry.Key, entry.Value);
    }
    internal void ObserveAttackResolution(in BattleAttackResolutionFact fact) =>
        _attackResolutions.Add(fact);

    internal IReadOnlyList<BattleAttackResolutionFact> GetAttackResolutions() =>
        _attackResolutions.AsReadOnly();
    private readonly HashSet<string> _reservedTargetGroups =
        new(StringComparer.Ordinal);
    private readonly Dictionary<StringName, HashSet<StringName>> _startStatuses;
    private readonly HashSet<string> _reservedCommandReactions = new(StringComparer.Ordinal);

    internal BattleRootDamageCommandState(BattleState state = null, StringName ambushActorId = default, BattleAmbushCommandPlan ambushPlan = null)
    {
        RegisterAmbushPlan(ambushActorId, ambushPlan);
        if (state == null)
        {
            _professionInitialDeathSequences = new();
            return;
        }
        _professionInitialDeathSequences = new(state.UnitCount);
        Dictionary<StringName, HashSet<StringName>> startStatuses = null;
        // A root-command snapshot only reads these initial facts. In a detached preview,
        // GetUnitsTyped() routes through Units() and materializes every borrowed unit for
        // write; the read-only enumeration keeps unrelated units borrowed.
        foreach (BattleUnitState unit in state.EnumerateUnitsReadOnly(snapshotMembership: false))
        {
            if (unit == null) continue;
            CaptureProfessionInitialDeathSequence(unit);
            if (unit.GetStatusEffectCountTyped() == 0) continue;
            HashSet<StringName> statuses = null;
            foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
                if (status != null && status.status_id != "" && status.stacks > 0)
                    (statuses ??= new()).Add(status.status_id);
            if (statuses != null)
                (startStatuses ??= new())[unit.unit_id] = statuses;
        }
        _startStatuses = startStatuses;
    }

    private BattleRootDamageCommandState(
        Dictionary<StringName, HashSet<StringName>> startStatuses,
        Dictionary<StringName, long> professionInitialDeathSequences
    )
    {
        // Branches share command-start facts. Reservations and subsequent damage facts stay branch-local.
        _startStatuses = startStatuses;
        _professionInitialDeathSequences = professionInitialDeathSequences;
    }

    internal bool TargetHadStatus(StringName targetUnitId, StringName statusId) =>
        _startStatuses?.TryGetValue(targetUnitId, out HashSet<StringName> statuses) == true
            && statuses.Contains(statusId);

    internal bool TryReserveCommandReaction(string sourceKey, StringName reactionId) =>
        _reservedCommandReactions.Add($"{sourceKey}::{reactionId}");

    internal bool TryConsumeReaction(StringName equipmentInstanceId, StringName bindingId, StringName reactionId) =>
        TryReserveCommandReaction($"{equipmentInstanceId}::{bindingId}", reactionId);

    internal bool IsReactionConsumed(StringName equipmentInstanceId, StringName bindingId, StringName reactionId) =>
        _reservedCommandReactions.Contains($"{equipmentInstanceId}::{bindingId}::{reactionId}");

    internal bool TryReserve(StringName targetUnitId, StringName replacementGroupId)
    {
        StringName target = ProgressionDataUtils.to_string_name(targetUnitId);
        StringName group = ProgressionDataUtils.to_string_name(replacementGroupId);
        if (target == "" || group == "")
            return false;
        return _reservedTargetGroups.Add($"{target}::{group}");
    }

    internal BattleRootDamageCommandState Clone()
    {
        var clone = new BattleRootDamageCommandState(_startStatuses, _professionInitialDeathSequences)
        {
            OrdinaryMeleeCommand = OrdinaryMeleeCommand,
            HuntCaptureRoot = HuntCaptureRoot,
        };
        CopyMovementFollowupKillsTo(clone);
        CopyProfessionFactsTo(clone);
        foreach (var entry in _movementAttackPlans) clone._movementAttackPlans.Add(entry.Key, entry.Value.Clone());
        foreach (var entry in AcceptedCharacterLevels) clone.AcceptedCharacterLevels.Add(entry.Key, entry.Value);
        foreach (var entry in HuntPlans) clone.HuntPlans.Add(entry.Key, entry.Value.Clone());
        foreach (var entry in _ambushPlans) clone._ambushPlans.Add(entry.Key, entry.Value.Clone());
        foreach (string key in _reservedTargetGroups)
            clone._reservedTargetGroups.Add(key);
        foreach (string key in _reservedCommandReactions)
            clone._reservedCommandReactions.Add(key);
        clone._attackResolutions.AddRange(_attackResolutions);
        foreach (var pending in _spellCompletions)
            clone._spellCompletions.Add(new(pending.OwnerId, pending.Cast.Clone()));
        foreach (var pair in _preyDeaths) clone._preyDeaths.Add(pair.Key, pair.Value);
        foreach (var pair in _preyBounties) clone._preyBounties.Add(pair.Key, pair.Value);
        return clone;
    }

    internal IReadOnlyList<string> CaptureReservations()
    {
        var result = new List<string>(_reservedTargetGroups);
        AppendProfessionReservations(result);
        result.AddRange(CaptureMovementFollowupKills());
        foreach (var pair in _movementAttackPlans)
            foreach (var line in pair.Value.CaptureReservations()) result.Add($"{pair.Key}:{line}");
        foreach (var pair in AcceptedCharacterLevels) result.Add($"accepted_level::{pair.Key}:{pair.Value}");
        result.Add($"hunt_capture_root::{HuntCaptureRoot}");
        foreach (var plan in HuntPlans.Values) result.Add("hunt_root::" + plan.Signature());
        foreach (var entry in _ambushPlans)
            foreach (var reservation in entry.Value.CaptureReservations()) result.Add($"{entry.Key}:{reservation}");
        if (_startStatuses != null)
            foreach (var entry in _startStatuses)
                foreach (StringName status in entry.Value)
                    result.Add($"start_status::{entry.Key}::{status}");
        foreach (string key in _reservedCommandReactions)
            result.Add($"reaction::{key}");
        foreach (BattleAttackResolutionFact fact in _attackResolutions)
        {
            string footprint = fact.DefenderOccupiedCoords == null ? "<null>"
                : string.Join(";", fact.DefenderOccupiedCoords.Select(coord => $"{coord.X},{coord.Y}"));
            result.Add(
                $"attack::{fact.ActionId.Value}::{fact.AttackerUnitId}::{fact.DefenderUnitId}::{fact.AttackSucceeded}::{fact.IncludesWeaponDamage}::{fact.Origin?.OriginKind}::{fact.SegmentRole}::{footprint}"
            );
        }
        foreach (var pending in _spellCompletions)
            result.Add($"spell_completion::{pending.OwnerId}::{System.Text.Json.JsonSerializer.Serialize(pending.Cast.ToPlainSnapshot())}");
        foreach (var pending in _preyDeaths.Values)
            result.Add($"prey_death::{pending.OwnerId}::{pending.GroupId}::{pending.PreyId}::{pending.GeneratedActionSerial}::{pending.ContinuityRevision}::{(int)pending.Policy}::{pending.OriginalMarkExpiresAtTu}::{pending.ExpiresAtTu}::{pending.ExpiresAfterNextNormalAction}");
        foreach (var pending in _preyBounties.Values)
            result.Add($"prey_bounty::{pending.OwnerId}::{pending.ProfileId}::{pending.SourceKey}::{pending.PreyId}::{pending.KillerId}::{pending.DiceCount}::{pending.DiceSides}");
        result.Sort(StringComparer.Ordinal);
        return result.AsReadOnly();
    }
}
