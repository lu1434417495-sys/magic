using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleMovementFollowupToken(string SourceKey, StringName BindingId,
    EquipmentMovementAttackProfileDefinition Profile, StringName TriggerTargetId, long ActionSerial, long Version);

internal sealed class BattleMovementFollowupLedger
{
    internal long SideStepConsumedAction = -1;
    internal bool FormStarted;
    internal bool FirstFollowupReady;
    internal int RemainingFollowups;
    internal long NextVersion;
    internal HashSet<StringName> FollowupTargets { get; } = new();
    internal BattleMovementFollowupToken SideStep;
    internal BattleMovementFollowupToken Followup;

    internal BattleMovementFollowupLedger Clone()
    {
        var copy = new BattleMovementFollowupLedger
        {
            SideStepConsumedAction = SideStepConsumedAction, FormStarted = FormStarted,
            FirstFollowupReady = FirstFollowupReady, RemainingFollowups = RemainingFollowups,
            NextVersion = NextVersion,
            SideStep = SideStep, Followup = Followup,
        };
        copy.FollowupTargets.UnionWith(FollowupTargets);
        return copy;
    }
}

internal sealed partial class BattleEquipmentTemporalState
{
    internal Dictionary<string, BattleMovementFollowupLedger> MovementFollowups { get; } = new(StringComparer.Ordinal);
    // Source loss invalidates opportunities, while spent action/form budgets survive reprojection.
    internal void ClearMovementFollowup()
    {
        foreach (var ledger in MovementFollowups.Values) { ledger.SideStep = null; ledger.Followup = null; }
    }
    internal void CopyMovementFollowupTo(BattleEquipmentTemporalState copy)
    {
        foreach (var pair in MovementFollowups) copy.MovementFollowups.Add(pair.Key, pair.Value.Clone());
    }
    internal IReadOnlyDictionary<string, object> MovementFollowupPlainSnapshot() =>
        MovementFollowups.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => (object)new Dictionary<string, object>
        {
            ["sidestep_consumed_action"] = p.Value.SideStepConsumedAction,
            ["form_started"] = p.Value.FormStarted,
            ["first_ready"] = p.Value.FirstFollowupReady,
            ["remaining"] = p.Value.RemainingFollowups,
            ["next_version"] = p.Value.NextVersion,
            ["targets"] = p.Value.FollowupTargets.Select(id => id.ToString()).OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            ["sidestep"] = Capture(p.Value.SideStep), ["followup"] = Capture(p.Value.Followup),
        }, StringComparer.Ordinal);
    private static object Capture(BattleMovementFollowupToken token) => token == null ? "" : new Dictionary<string, object>
    {
        ["source"] = token.SourceKey, ["binding"] = token.BindingId.ToString(),
        ["profile"] = token.Profile.ProfileId.ToString(), ["trigger_target"] = token.TriggerTargetId.ToString(),
        ["action"] = token.ActionSerial, ["version"] = token.Version,
    };
}
