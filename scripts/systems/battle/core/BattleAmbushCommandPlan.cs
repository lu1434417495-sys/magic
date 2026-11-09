using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleAmbushCandidate(
    string SourceKey, StringName BindingId, StringName ReactionId, StringName ActionId,
    StringName GroupId, int Priority, int DiceCount, int DiceSides, int FlatBonus,
    StringName DamageType, IReadOnlyList<StringName> DamageTags,
    IReadOnlyList<StringName> MitigationBypassDamageTags, IReadOnlyList<StringName> MitigationBypassTiers,
    EquipmentAbilityAmbushDefinition Ambush, int CompletionSaveDc = 0);

internal sealed record BattleAmbushHitCompletion(BattleAmbushCandidate Candidate,
    StringName TargetUnitId, bool QualifiedHpDamage);

internal sealed record BattleAmbushCompletionRequest(string SourceKey, StringName BindingId,
    StringName ReactionId, StringName ActionId, StringName EffectGroupId, int DurationTu);

// Command-local frozen eligibility and growth. Each detached branch owns its reservations.
internal sealed class BattleAmbushCommandPlan
{
    private readonly IReadOnlyList<BattleAmbushCandidate> _candidates;
    private readonly Dictionary<StringName, (StringName Target, long ActionId, int EffectOrdinal, BattleAmbushCandidate Candidate)> _reservations = new();
    private readonly HashSet<StringName> _damagingGroups = new();
    private readonly HashSet<StringName> _typedDamagingGroups = new();
    private bool _hitCompletionsClaimed;
    private readonly IReadOnlyDictionary<StringName, bool> _unseenByTarget;
    private readonly long _acceptedActionSerial;
    private readonly HashSet<string> _consumedAtCommit;
    internal bool WasUnseenBy(StringName actualTargetUnitId) =>
        _unseenByTarget.TryGetValue(actualTargetUnitId, out bool unseen) && unseen;
    internal bool OwnNormalAction { get; }
    internal bool OrdinaryMeleeCommand { get; }

    internal BattleAmbushCommandPlan(IReadOnlyDictionary<StringName, bool> unseenByTarget, bool ownNormalAction, IReadOnlyList<BattleAmbushCandidate> candidates,
        long acceptedActionSerial = 0, IReadOnlyList<string> consumedAtCommit = null,
        bool ordinaryMeleeCommand = true)
    {
        _unseenByTarget = new Dictionary<StringName, bool>(unseenByTarget ?? new Dictionary<StringName, bool>());
        OwnNormalAction = ownNormalAction;
        OrdinaryMeleeCommand = ordinaryMeleeCommand;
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
            || (candidate.Ambush.ChecksAcceptedActionBudget && IsConsumed(source, candidate.GroupId))) return false;
        if (candidate.Ambush.OncePerAcceptedAction && source.AmbushUsage.AcceptedActionSerial == _acceptedActionSerial
            && !source.AmbushUsage.TryConsume(candidate.GroupId)) return false;
        _reservations.Add(candidate.GroupId, (targetId, actionId, effectOrdinal, candidate));
        return true;
    }

    // Called only for a primary direct packet or its equipment bonus, after actual HP application.
    internal void ObserveHpDamage(StringName targetId, long actionId, int effectOrdinal, int hpDamage,
        string equipmentSourceKey = "", StringName damageTag = default)
    {
        if (hpDamage <= 0) return;
        foreach (var pair in _reservations)
            if (pair.Value.Target == targetId && pair.Value.ActionId == actionId && pair.Value.EffectOrdinal == effectOrdinal
                && (equipmentSourceKey.Length == 0 || pair.Value.Candidate.SourceKey == equipmentSourceKey))
            {
                _damagingGroups.Add(pair.Key);
                if (equipmentSourceKey.Length > 0
                    && pair.Value.Candidate.Ambush.CompletionDamageTag == (damageTag?.ToString() ?? ""))
                    _typedDamagingGroups.Add(pair.Key);
            }
    }

    internal IReadOnlyList<BattleAmbushHitCompletion> HitCompletions() => _reservations
        .Select(pair => new BattleAmbushHitCompletion(pair.Value.Candidate, pair.Value.Target,
            _typedDamagingGroups.Contains(pair.Key))).ToArray();

    internal IReadOnlyList<BattleAmbushHitCompletion> TakeHitCompletions()
    {
        if (_hitCompletionsClaimed) return Array.Empty<BattleAmbushHitCompletion>();
        _hitCompletionsClaimed = true;
        return HitCompletions();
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

    internal BattleAmbushCommandPlan Clone(bool? ordinaryMeleeCommand = null)
    {
        var clone = new BattleAmbushCommandPlan(_unseenByTarget, OwnNormalAction, _candidates,
            _acceptedActionSerial, _consumedAtCommit.ToArray(), ordinaryMeleeCommand ?? OrdinaryMeleeCommand);
        foreach (var pair in _reservations) clone._reservations.Add(pair.Key, pair.Value);
        foreach (var group in _damagingGroups) clone._damagingGroups.Add(group);
        foreach (var group in _typedDamagingGroups) clone._typedDamagingGroups.Add(group);
        clone._hitCompletionsClaimed = _hitCompletionsClaimed;
        return clone;
    }

    internal Dictionary<string, object> ToPlainSnapshot() => new()
    {
        ["own_normal_action"] = OwnNormalAction,
        ["ordinary_melee_command"] = OrdinaryMeleeCommand,
        ["hit_completions_claimed"] = _hitCompletionsClaimed,
        ["accepted_action_serial"] = _acceptedActionSerial,
        ["consumed_at_commit"] = _consumedAtCommit.OrderBy(s => s, StringComparer.Ordinal).ToArray(),
        ["unseen_by_target"] = _unseenByTarget.ToDictionary(p => p.Key.ToString(), p => (object)p.Value),
        ["candidates"] = _candidates.Select(c => (object)new Dictionary<string, object> {
            ["source"] = c.SourceKey, ["binding"] = c.BindingId.ToString(), ["reaction"] = c.ReactionId.ToString(),
            ["action"] = c.ActionId.ToString(), ["group"] = c.GroupId.ToString(), ["priority"] = c.Priority,
            ["dice_count"] = c.DiceCount, ["dice_sides"] = c.DiceSides, ["flat"] = c.FlatBonus,
            ["damage_type"] = c.DamageType.ToString(), ["damage_tags"] = c.DamageTags.Select(t => t.ToString()).ToArray(),
            ["mitigation_tags"] = c.MitigationBypassDamageTags.Select(t => t.ToString()).ToArray(),
            ["mitigation_tiers"] = c.MitigationBypassTiers.Select(t => t.ToString()).ToArray(),
            ["rear"] = c.Ambush.AllowRear, ["once"] = c.Ambush.OncePerAcceptedAction,
            ["ignore_accepted_action_group_consumption"] = c.Ambush.IgnoreAcceptedActionGroupConsumption,
            ["completion_tu"] = c.Ambush.CompletionInvisibilityDurationTu,
            ["completion_group"] = c.Ambush.CompletionEffectGroupId.ToString(),
            ["require_unseen"] = c.Ambush.RequireUnseen,
            ["ordinary_command"] = c.Ambush.RequireOrdinaryCommand,
            ["consume_status"] = c.Ambush.ConsumeSourceStatusId,
            ["status"] = c.Ambush.CompletionStatusId, ["status_tu"] = c.Ambush.CompletionDurationTu,
            ["status_damage_tag"] = c.Ambush.CompletionDamageTag,
            ["status_dc"] = c.CompletionSaveDc, ["status_save"] = c.Ambush.CompletionSaveAbility,
            ["status_save_tag"] = c.Ambush.CompletionSaveTag,
            ["additional_status"] = c.Ambush.CompletionAdditionalStatusId,
            ["additional_duration"] = c.Ambush.CompletionAdditionalDurationTu }).ToArray(),
        ["typed_damage_groups"] = _typedDamagingGroups.OrderBy(g => g.ToString(), StringComparer.Ordinal).Select(g => g.ToString()).ToArray(),
        ["reservations"] = CaptureReservations().OrderBy(s => s, StringComparer.Ordinal).ToArray(),
    };
}
