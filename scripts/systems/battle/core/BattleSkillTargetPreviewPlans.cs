using System.Collections.Generic;
using System.Linq;
using Godot;

// Plans exposed to preview consumers contain borrowed read views, never writable targets.
internal sealed class BattleSequentialLineHitPreviewPlan
{
    internal BattleSequentialLineHitPreviewPlan(BattleSequentialLineHitPlan plan)
    {
        Allowed = plan.Allowed; Direction = plan.Direction; PathCoords = plan.PathCoords;
        Targets = plan.Targets.Select(unit => new BattleUnitReadView(unit)).ToArray();
        Message = plan.Message; StopMessage = plan.StopMessage;
    }
    internal bool Allowed { get; }
    internal Vector2I Direction { get; }
    internal IReadOnlyList<Vector2I> PathCoords { get; }
    internal IReadOnlyList<BattleUnitReadView> Targets { get; }
    internal string Message { get; }
    internal string StopMessage { get; }
}
internal sealed class BattleLineThroughAttackPreviewPlan
{
    internal BattleLineThroughAttackPreviewPlan(BattleLineThroughAttackPlan plan)
    {
        Allowed = plan.Allowed; Direction = plan.Direction; AnchorPath = plan.AnchorPath;
        IntermediateTargets = plan.IntermediateTargets.Select(unit => new BattleUnitReadView(unit)).ToArray();
        PrimaryTarget = plan.PrimaryTarget; Message = plan.Message;
        Origin = plan.Origin; Destination = plan.Destination; TravelDistance = plan.TravelDistance;
    }
    internal bool Allowed { get; }
    internal Vector2I Direction { get; }
    internal IReadOnlyList<Vector2I> AnchorPath { get; }
    internal IReadOnlyList<BattleUnitReadView> IntermediateTargets { get; }
    internal BattleUnitReadView PrimaryTarget { get; }
    internal string Message { get; }
    internal Vector2I Origin { get; }
    internal Vector2I Destination { get; }
    internal int TravelDistance { get; }
}
internal sealed class BattleDirectionalPiercingPreviewPlan
{
    internal BattleDirectionalPiercingPreviewPlan(BattleDirectionalPiercingPlan plan)
    {
        Allowed = plan.Allowed; Message = plan.Message; FullRange = plan.FullRange;
        SourceHeight = plan.SourceHeight; LockedHeightSign = plan.LockedHeightSign; Direction = plan.Direction;
        PathCoords = plan.PathCoords; Targets = plan.Targets.Select(unit => new BattleUnitReadView(unit)).ToArray();
        SkippedTargets = plan.SkippedTargets;
    }
    internal bool Allowed { get; }
    internal string Message { get; }
    internal int FullRange { get; }
    internal int SourceHeight { get; }
    internal int LockedHeightSign { get; }
    internal Vector2I Direction { get; }
    internal IReadOnlyList<Vector2I> PathCoords { get; }
    internal IReadOnlyList<BattleUnitReadView> Targets { get; }
    internal IReadOnlyList<BattleDirectionalPiercingSkippedTarget> SkippedTargets { get; }
}
