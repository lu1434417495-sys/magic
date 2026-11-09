using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentRetargetToken(StringName DefeatedPreyId, long GeneratedActionSerial,
    EquipmentHuntRetargetPolicyKind Policy = EquipmentHuntRetargetPolicyKind.NextNormalAction,
    int OriginalMarkExpiresAtTu = 0, int ExpiresAtTu = 0, bool ExpiresAfterNextNormalAction = false);
internal sealed record BattlePendingPreyDeath(StringName OwnerId, string GroupId,
    StringName PreyId, long GeneratedActionSerial, long ContinuityRevision,
    EquipmentHuntRetargetPolicyKind Policy = EquipmentHuntRetargetPolicyKind.NextNormalAction,
    int OriginalMarkExpiresAtTu = 0, int ExpiresAtTu = 0, bool ExpiresAfterNextNormalAction = false);
internal sealed record BattlePendingPreyBounty(StringName OwnerId, string ProfileId, string SourceKey,
    StringName PreyId, StringName KillerId, int DiceCount, int DiceSides);

internal sealed partial class BattleEquipmentTemporalState
{
    internal long NormalActionSerial { get; private set; }
    internal long EndedNormalActionSerial { get; private set; } = -1;
    internal Dictionary<string, BattleEquipmentRetargetToken> RetargetTokens { get; } = new(StringComparer.Ordinal);
    // Kept across source loss/reprojection: re-equipping cannot buy another free cast.
    internal Dictionary<string, long> RetargetLastConsumedAction { get; } = new(StringComparer.Ordinal);
    internal HashSet<string> RetargetEnabledGroups { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, long> RetargetContinuityRevision { get; } = new(StringComparer.Ordinal);

    internal void ReconcileRetargetGroups(IEnumerable<string> activeGroups)
    {
        var active = new HashSet<string>(activeGroups, StringComparer.Ordinal);
        foreach (var group in RetargetEnabledGroups)
            if (!active.Contains(group))
            {
                RetargetContinuityRevision[group] = checked(RetargetContinuityRevision.GetValueOrDefault(group) + 1);
                RetargetTokens.Remove(group);
            }
        RetargetEnabledGroups.Clear();
        RetargetEnabledGroups.UnionWith(active);
    }

    internal void BeginHuntNormalAction() => NormalActionSerial = checked(NormalActionSerial + 1);
    internal void EndHuntNormalAction()
    {
        EndedNormalActionSerial = NormalActionSerial;
        foreach (var pair in RetargetTokens.ToArray())
            if ((pair.Value.Policy == EquipmentHuntRetargetPolicyKind.NextNormalAction || pair.Value.ExpiresAfterNextNormalAction)
                && NormalActionSerial > pair.Value.GeneratedActionSerial) RetargetTokens.Remove(pair.Key);
    }
    internal bool HasRetargetToken(string group) => RetargetTokens.ContainsKey(group)
        && RetargetLastConsumedAction.GetValueOrDefault(group, -1) != NormalActionSerial;
    internal bool GrantRetargetToken(string group, StringName prey, long generationSerial,
        EquipmentHuntRetargetPolicyKind policy = EquipmentHuntRetargetPolicyKind.NextNormalAction,
        int originalMarkExpiresAtTu = 0, int expiresAtTu = 0, bool expiresAfterNextNormalAction = false) =>
        ((policy == EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry && !expiresAfterNextNormalAction) || EndedNormalActionSerial <= generationSerial)
        && RetargetTokens.TryAdd(group, new(prey, generationSerial, policy, originalMarkExpiresAtTu, expiresAtTu, expiresAfterNextNormalAction));
    internal bool ConsumeRetargetToken(string group)
    {
        if (!HasRetargetToken(group)) return false;
        RetargetTokens.Remove(group);
        RetargetLastConsumedAction[group] = NormalActionSerial;
        return true;
    }

    private IReadOnlyDictionary<string, object> HuntPlainSnapshot() => new Dictionary<string, object>
    {
        ["preview_capture_quote"] = HuntPreviewQuote?.ToString() ?? "",
        ["progress"] = HuntProgress.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => (object)p.Value.ToPlainSnapshot(), StringComparer.Ordinal),
        ["binding_ids"] = HuntBindings.Select(b => b.BindingId.ToString()).OrderBy(s => s, StringComparer.Ordinal).ToArray(),
        ["normal_action_serial"] = NormalActionSerial,
        ["ended_normal_action_serial"] = EndedNormalActionSerial,
        ["retarget_tokens"] = RetargetTokens.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => (object)new Dictionary<string, object> { ["group"] = p.Key, ["prey"] = p.Value.DefeatedPreyId.ToString(),
                ["generated_action_serial"] = p.Value.GeneratedActionSerial,
                ["policy"] = (int)p.Value.Policy, ["original_mark_expires_at_tu"] = p.Value.OriginalMarkExpiresAtTu,
                ["expires_at_tu"] = p.Value.ExpiresAtTu, ["expires_after_next_normal_action"] = p.Value.ExpiresAfterNextNormalAction }).ToArray(),
        ["last_consumed_action"] = RetargetLastConsumedAction.OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToDictionary(p => p.Key, p => (object)p.Value, StringComparer.Ordinal),
        ["enabled_groups"] = RetargetEnabledGroups.OrderBy(g => g, StringComparer.Ordinal).ToArray(),
        ["continuity_revision"] = RetargetContinuityRevision.OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToDictionary(p => p.Key, p => (object)p.Value, StringComparer.Ordinal),
    };
}
