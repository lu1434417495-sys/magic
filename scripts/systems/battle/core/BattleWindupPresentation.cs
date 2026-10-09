using System;
using System.Collections.Generic;
using Godot;

internal enum BattleWindupPresentationKind
{
    Started,
    Interrupted,
    Released,
}

internal enum BattleWindupStopReason
{
    None,
    SourceDead,
    SourceMoved,
    Controlled,
    WeaponChanged,
    TargetInvalid,
    CompletionInvalid,
    Blocked,
}

// Detached progress, measured in the same hundredths of a TU as the pending owner.
// RemainingTu is remaining base work, not an ETA under temporal status modifiers.
internal sealed record BattleWindupVisualSnapshot(
    BattleWindupPresentationStyle Style,
    ulong CastSequence,
    int Tier,
    int TotalProgress,
    int RemainingProgress,
    bool IsPaused,
    bool IsSlowed)
{
    internal int RemainingTu => (int)((Math.Max((long)RemainingProgress, 0) + 99) / 100);
    internal float ProgressRatio => TotalProgress <= 0
        ? 1f
        : Math.Clamp(1f - (float)RemainingProgress / TotalProgress, 0f, 1f);
}

// A lifecycle fact, with contact-stage state frozen before later outcome hooks/reactions.
// The snapshots contain no live units and cannot change when the runtime advances.
internal sealed record BattleWindupPresentation(
    BattleWindupPresentationStyle Style,
    BattleWindupPresentationKind Kind,
    ulong CastSequence,
    int Tier,
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot SourceAfter,
    BattleActionUnitSnapshot TargetAfter,
    BattleActionUnitSnapshot TargetAtImpact,
    BattleFacing AttackFacing,
    bool AttackCompleted,
    bool Hit,
    bool CriticalHit,
    int Damage,
    int ShieldAbsorbed,
    bool Immune,
    BattleWindupStopReason StopReason,
    string StopMessage) : BattleActionPresentation
{
    internal override IEnumerable<StringName> PresentedUnitIds => new[] { SourceBefore.UnitId };

    internal bool TargetDied => TargetAtImpact != null
        && (!TargetAtImpact.IsAlive || TargetAtImpact.Hp <= 0);
}
