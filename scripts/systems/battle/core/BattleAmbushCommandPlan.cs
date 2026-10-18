using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleAmbushCandidate(
    string SourceKey, StringName BindingId, StringName ReactionId, StringName ActionId,
    StringName GroupId, int Priority, int DiceCount, int DiceSides, int FlatBonus,
    StringName DamageType, IReadOnlyList<StringName> DamageTags,
    IReadOnlyList<StringName> MitigationBypassDamageTags, IReadOnlyList<StringName> MitigationBypassTiers,
    EquipmentAbilityAmbushDefinition Ambush);

internal sealed record BattleAmbushCompletionRequest(string SourceKey, StringName BindingId,
    StringName ReactionId, StringName ActionId, StringName EffectGroupId, int DurationTu);

// Command-local frozen eligibility and growth. Each detached branch owns its reservations.
internal sealed class BattleAmbushCommandPlan
{
    private readonly IReadOnlyList<BattleAmbushCandidate> _candidates;
    private readonly Dictionary<StringName, (StringName Target, long ActionId, int EffectOrdinal, BattleAmbushCandidate Candidate)> _reservations = new();
    private readonly HashSet<StringName> _damagingGroups = new();
    private readonly IReadOnlyDictionary<StringName, bool> _unseenByFaction;
    private readonly long _acceptedActionSerial;
    private readonly HashSet<string> _consumedAtCommit;
    internal bool WasUnseenBy(StringName faction) => _unseenByFaction.TryGetValue(faction, out bool unseen) && unseen;
    internal bool OwnNormalAction { get; }

    internal BattleAmbushCommandPlan(IReadOnlyDictionary<StringName, bool> unseenByFaction, bool ownNormalAction, IReadOnlyList<BattleAmbushCandidate> candidates,
        long acceptedActionSerial = 0, IReadOnlyList<string> consumedAtCommit = null)
    {
        _unseenByFaction = new Dictionary<StringName, bool>(unseenByFaction ?? new Dictionary<StringName, bool>());
        OwnNormalAction = ownNormalAction;
        _acceptedActionSerial = acceptedActionSerial;
        _consumedAtCommit = new(consumedAtCommit ?? Array.Empty<string>(), StringComparer.Ordinal);
        _candidates = Array.AsReadOnly(new List<BattleAmbushCandidate>(candidates ?? Array.Empty<BattleAmbushCandidate>()).ToArray());
    }

    internal IReadOnlyList<BattleAmbushCandidate> Candidates => _candidates;
    internal bool IsReserved(StringName group) => _reservations.ContainsKey(group);
    internal bool IsConsumed(BattleUnitState source, StringName group) => source == null
        || _consumedAtCommit.Contains(group.ToString())
        || (source.AmbushUsage.AcceptedActionSerial == _acceptedActionSerial && source.AmbushUsage.IsConsumed(group));

    internal IEnumerable<string> CaptureReservations()
    {
        foreach (var pair in _reservations)
            yield return $"ambush:{pair.Key}:{pair.Value.Target}:{pair.Value.ActionId}:{pair.Value.EffectOrdinal}:{_damagingGroups.Contains(pair.Key)}";
    }

    internal bool TryReserve(BattleUnitState source, StringName targetId, long actionId, int effectOrdinal, BattleAmbushCandidate candidate)
    {
        if (!OwnNormalAction || candidate == null || IsReserved(candidate.GroupId)
            || IsConsumed(source, candidate.GroupId)) return false;
        if (candidate.Ambush.OncePerAcceptedAction && source.AmbushUsage.AcceptedActionSerial == _acceptedActionSerial
            && !source.AmbushUsage.TryConsume(candidate.GroupId)) return false;
        _reservations.Add(candidate.GroupId, (targetId, actionId, effectOrdinal, candidate));
        return true;
    }

    // Called only for a primary direct packet or its equipment bonus, after actual HP application.
    internal void ObserveHpDamage(StringName targetId, long actionId, int effectOrdinal, int hpDamage, string equipmentSourceKey = "")
    {
        if (hpDamage <= 0) return;
        foreach (var pair in _reservations)
            if (pair.Value.Target == targetId && pair.Value.ActionId == actionId && pair.Value.EffectOrdinal == effectOrdinal
                && (equipmentSourceKey.Length == 0 || pair.Value.Candidate.SourceKey == equipmentSourceKey))
                _damagingGroups.Add(pair.Key);
    }

    internal IReadOnlyList<BattleAmbushCompletionRequest> CompletionRequests()
    {
        var result = new List<BattleAmbushCompletionRequest>();
        foreach (var group in _damagingGroups)
        {
            var candidate = _reservations[group].Candidate;
            if (candidate.Ambush.CompletionInvisibilityDurationTu > 0)
                result.Add(new(candidate.SourceKey, candidate.BindingId, candidate.ReactionId, candidate.ActionId,
                    candidate.Ambush.CompletionEffectGroupId, candidate.Ambush.CompletionInvisibilityDurationTu));
        }
        return result;
    }

    internal BattleAmbushCommandPlan Clone()
    {
        var clone = new BattleAmbushCommandPlan(_unseenByFaction, OwnNormalAction, _candidates, _acceptedActionSerial, _consumedAtCommit.ToArray());
        foreach (var pair in _reservations) clone._reservations.Add(pair.Key, pair.Value);
        foreach (var group in _damagingGroups) clone._damagingGroups.Add(group);
        return clone;
    }

    internal Dictionary<string, object> ToPlainSnapshot() => new()
    {
        ["own_normal_action"] = OwnNormalAction,
        ["accepted_action_serial"] = _acceptedActionSerial,
        ["consumed_at_commit"] = _consumedAtCommit.OrderBy(s => s, StringComparer.Ordinal).ToArray(),
        ["unseen_by_faction"] = _unseenByFaction.ToDictionary(p => p.Key.ToString(), p => (object)p.Value),
        ["candidates"] = _candidates.Select(c => (object)new Dictionary<string, object> {
            ["source"] = c.SourceKey, ["binding"] = c.BindingId.ToString(), ["reaction"] = c.ReactionId.ToString(),
            ["action"] = c.ActionId.ToString(), ["group"] = c.GroupId.ToString(), ["priority"] = c.Priority,
            ["dice_count"] = c.DiceCount, ["dice_sides"] = c.DiceSides, ["flat"] = c.FlatBonus,
            ["damage_type"] = c.DamageType.ToString(), ["damage_tags"] = c.DamageTags.Select(t => t.ToString()).ToArray(),
            ["mitigation_tags"] = c.MitigationBypassDamageTags.Select(t => t.ToString()).ToArray(),
            ["mitigation_tiers"] = c.MitigationBypassTiers.Select(t => t.ToString()).ToArray(),
            ["rear"] = c.Ambush.AllowRear, ["once"] = c.Ambush.OncePerAcceptedAction,
            ["completion_tu"] = c.Ambush.CompletionInvisibilityDurationTu,
            ["completion_group"] = c.Ambush.CompletionEffectGroupId.ToString() }).ToArray(),
        ["reservations"] = CaptureReservations().OrderBy(s => s, StringComparer.Ordinal).ToArray(),
    };
}
