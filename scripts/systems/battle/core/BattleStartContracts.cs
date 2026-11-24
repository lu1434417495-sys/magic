using Godot;

internal enum BattleStartContextReferenceRole
{
    OwnedByStartScope = 0,
    BorrowedForSynchronousStart = 1,
}

internal static class BattleSpawnSides
{
    internal static readonly StringName NearLongEdge = "near_long_edge";
    internal static readonly StringName FarLongEdge = "far_long_edge";
}
