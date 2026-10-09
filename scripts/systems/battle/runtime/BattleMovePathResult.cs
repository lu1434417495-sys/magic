using Godot;
using System.Collections.Generic;

internal sealed class BattleMovePathResult
{
    public bool Allowed { get; init; }
    public int Cost { get; init; }
    public IReadOnlyList<Vector2I> Path { get; init; } = System.Array.Empty<Vector2I>();
    public string Message { get; init; } = "";

    internal Godot.Collections.Array<Vector2I> ToPathArray() =>
        BattleMovePathResultProjection.ToVector2IArray(Path);
}

internal sealed class BattleMovePathTreeResult
{
    public Dictionary<Vector2I, int> Costs { get; } = new();
    public Dictionary<Vector2I, Vector2I> Previous { get; } = new();
    public Dictionary<Vector2I, int> Steps { get; } = new();
}

internal sealed class BattleValidatedMoveExecutionResult
{
    internal List<BattleVoluntaryMoveStepPaymentFact> VerifiedStepPayments { get; } = new();
    internal int VerifiedMoveCost { get; set; }
    public bool Executed { get; set; }
    public bool ReachedTarget { get; set; }
    public bool StoppedByBarrier { get; set; }
    public bool StoppedByTerrainContact { get; set; }
    public bool MovementAttemptCommitted { get; set; }
    public List<Vector2I> ExecutedPath { get; } = new();
    internal List<BattleBarrierPresentation> BarrierPassages { get; } = new();
    public List<BattleFacing> ExecutedFacings { get; } = new();
    public List<bool> ExecutedFacingLocks { get; } = new();
}
