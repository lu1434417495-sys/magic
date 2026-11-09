using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public enum EquipmentHuntCaptureMode { None, Complete, Quick }

public sealed record BattleHuntCaptureQuote(string GroupId, StringName TargetUnitId,
    long MarkEpoch, int PointsBefore, EquipmentHuntCaptureMode Mode, int PointCost,
    int DiceCount, int DiceSides);

public sealed record BattleHuntProgressView(string GroupId, StringName TargetUnitId,
    long MarkEpoch, int Points, int Capacity, bool WeaponCreditUsedThisAction,
    bool ControlCreditUsedForTarget, int CapturesUsed, int CaptureLimit, bool CaptureUsedForTarget);

internal sealed class BattleHuntProgressState
{
    internal StringName TargetUnitId { get; set; } = "";
    internal long MarkEpoch { get; set; }
    internal int Points { get; set; }
    internal bool ProgressEnabled { get; set; }
    internal int MarkExpiresAtTu { get; set; }
    internal int CapturesUsed { get; set; }
    internal HashSet<long> WeaponCreditActions { get; } = new();
    internal HashSet<StringName> ControlCreditTargets { get; } = new();
    internal HashSet<StringName> CapturedTargets { get; } = new();

    internal void Reconcile(StringName target, int expiresAtTu, bool enabled, bool preserve)
    {
        if (!preserve || TargetUnitId != target || ProgressEnabled && !enabled)
        {
            MarkEpoch = checked(MarkEpoch + 1);
            Points = 0;
        }
        TargetUnitId = target;
        MarkExpiresAtTu = expiresAtTu;
        ProgressEnabled = enabled;
    }

    internal BattleHuntProgressState Clone()
    {
        var copy = new BattleHuntProgressState { TargetUnitId = TargetUnitId,
            MarkEpoch = MarkEpoch, Points = Points, ProgressEnabled = ProgressEnabled,
            MarkExpiresAtTu = MarkExpiresAtTu, CapturesUsed = CapturesUsed };
        copy.WeaponCreditActions.UnionWith(WeaponCreditActions);
        copy.ControlCreditTargets.UnionWith(ControlCreditTargets);
        copy.CapturedTargets.UnionWith(CapturedTargets);
        return copy;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    {
        ["target"] = TargetUnitId.ToString(), ["epoch"] = MarkEpoch, ["points"] = Points,
        ["progress_enabled"] = ProgressEnabled, ["mark_expires_at_tu"] = MarkExpiresAtTu,
        ["captures_used"] = CapturesUsed,
        ["weapon_actions"] = WeaponCreditActions.OrderBy(x => x).ToArray(),
        ["control_targets"] = ControlCreditTargets.Select(x => x.ToString()).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
        ["captured_targets"] = CapturedTargets.Select(x => x.ToString()).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
    };
}

internal sealed class BattleHuntRootPlan
{
    internal StringName OwnerId { get; init; } = "";
    internal string GroupId { get; init; } = "";
    internal StringName TargetId { get; init; } = "";
    internal long MarkEpoch { get; init; }
    internal int PointsBefore { get; init; }
    internal long AcceptedActionSerial { get; init; }
    internal bool WeaponDamageFact { get; set; }
    internal bool ControlFact { get; set; }
    internal bool BaseBonusConsumed { get; set; }
    internal BattleHuntCaptureQuote Capture { get; init; }
    internal long FirstWeaponActionId { get; set; }
    internal long CaptureSourceRevision { get; init; }
    internal bool CaptureDamageConsumed { get; set; }
    internal bool CaptureLethalFact { get; set; }
    internal bool CaptureStageActive { get; set; }
    internal BattleHuntRootPlan Clone() => (BattleHuntRootPlan)MemberwiseClone();
    internal string Signature() => $"{OwnerId}:{GroupId}:{TargetId}:{MarkEpoch}:{PointsBefore}:{AcceptedActionSerial}:{WeaponDamageFact}:{ControlFact}:{BaseBonusConsumed}:{Capture}:{FirstWeaponActionId}:{CaptureSourceRevision}:{CaptureDamageConsumed}:{CaptureStageActive}:{CaptureLethalFact}";
}

internal sealed partial class BattleEquipmentTemporalState
{
    internal Dictionary<string, BattleHuntProgressState> HuntProgress { get; } = new(StringComparer.Ordinal);
}
