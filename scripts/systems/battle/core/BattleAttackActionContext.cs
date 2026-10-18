using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleAttackActionId(long Value)
{
    internal bool IsValid => Value > 0;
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

internal sealed class BattleRootDamageCommandState
{
    private readonly Dictionary<StringName, BattleAmbushCommandPlan> _ambushPlans = new();
    internal BattleAmbushCommandPlan GetAmbushPlan(StringName actorId) => _ambushPlans.GetValueOrDefault(actorId);
    internal void RegisterAmbushPlan(StringName actorId, BattleAmbushCommandPlan plan)
    {
        if (plan != null) _ambushPlans[actorId] = plan;
    }
    internal IEnumerable<(StringName ActorId, BattleAmbushCommandPlan Plan)> EnumerateAmbushPlans()
    {
        foreach (var entry in _ambushPlans) yield return (entry.Key, entry.Value);
    }
    private readonly HashSet<string> _reservedTargetGroups =
        new(StringComparer.Ordinal);
    private readonly Dictionary<StringName, HashSet<StringName>> _startStatuses = new();
    private readonly HashSet<string> _reservedCommandReactions = new(StringComparer.Ordinal);

    internal BattleRootDamageCommandState(BattleState state = null, StringName ambushActorId = default, BattleAmbushCommandPlan ambushPlan = null)
    {
        RegisterAmbushPlan(ambushActorId, ambushPlan);
        if (state == null) return;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            if (unit == null) continue;
            var statuses = new HashSet<StringName>();
            foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
                if (status != null && status.status_id != "" && status.stacks > 0)
                    statuses.Add(status.status_id);
            _startStatuses[unit.unit_id] = statuses;
        }
    }

    internal bool TargetHadStatus(StringName targetUnitId, StringName statusId) =>
        _startStatuses.TryGetValue(targetUnitId, out HashSet<StringName> statuses)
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
        var clone = new BattleRootDamageCommandState();
        foreach (var entry in _ambushPlans) clone._ambushPlans.Add(entry.Key, entry.Value.Clone());
        foreach (string key in _reservedTargetGroups)
            clone._reservedTargetGroups.Add(key);
        foreach (var entry in _startStatuses)
            clone._startStatuses.Add(entry.Key, new HashSet<StringName>(entry.Value));
        foreach (string key in _reservedCommandReactions)
            clone._reservedCommandReactions.Add(key);
        return clone;
    }

    internal IReadOnlyList<string> CaptureReservations()
    {
        var result = new List<string>(_reservedTargetGroups);
        foreach (var entry in _ambushPlans)
            foreach (var reservation in entry.Value.CaptureReservations()) result.Add($"{entry.Key}:{reservation}");
        foreach (var entry in _startStatuses)
            foreach (StringName status in entry.Value)
                result.Add($"start_status::{entry.Key}::{status}");
        foreach (string key in _reservedCommandReactions)
            result.Add($"reaction::{key}");
        result.Sort(StringComparer.Ordinal);
        return result.AsReadOnly();
    }
}
