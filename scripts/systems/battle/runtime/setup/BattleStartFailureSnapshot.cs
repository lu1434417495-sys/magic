using Godot;
using GDictionary = Godot.Collections.Dictionary;

public sealed class BattleStartFailureSnapshot
{
    public string Reason { get; init; } = "";
    public int AllyUnitCount { get; init; } = -1;
    public int EnemyUnitCount { get; init; } = -1;
    public int PlacementAttempt { get; init; } = -1;
    public long TerrainSeed { get; init; } = 0;
    public int AllySpawnCount { get; init; } = -1;
    public int EnemySpawnCount { get; init; } = -1;
    public int PlacementAttempts { get; init; } = -1;
    internal BattleSpawnReachabilityResult ReachabilityResult { get; init; }

    public bool IsEmpty =>
        string.IsNullOrEmpty(Reason)
        && AllyUnitCount < 0
        && EnemyUnitCount < 0
        && PlacementAttempt < 0
        && AllySpawnCount < 0
        && EnemySpawnCount < 0
        && PlacementAttempts < 0
        && ReachabilityResult == null;

    internal static BattleStartFailureSnapshot FromDictionary(GDictionary source)
    {
        if (source == null || source.Count == 0)
            return new BattleStartFailureSnapshot();
        return new BattleStartFailureSnapshot
        {
            Reason = ReadString(source, "reason"),
            AllyUnitCount = ReadOptionalInt(source, "ally_unit_count"),
            EnemyUnitCount = ReadOptionalInt(source, "enemy_unit_count"),
            PlacementAttempt = ReadOptionalInt(source, "placement_attempt"),
            TerrainSeed = ReadOptionalLong(source, "terrain_seed", 0),
            AllySpawnCount = ReadOptionalInt(source, "ally_spawn_count"),
            EnemySpawnCount = ReadOptionalInt(source, "enemy_spawn_count"),
            PlacementAttempts = ReadOptionalInt(source, "placement_attempts"),
            ReachabilityResult = ReadReachabilityResult(source),
        };
    }

    private static int ReadOptionalInt(GDictionary source, string key, int missingValue = -1)
    {
        if (!source.ContainsKey(key))
            return missingValue;
        Variant value = source[key];
        return value.VariantType == Variant.Type.Int ? value.AsInt32() : missingValue;
    }

    private static long ReadOptionalLong(GDictionary source, string key, long missingValue = -1)
    {
        if (!source.ContainsKey(key))
            return missingValue;
        Variant value = source[key];
        return value.VariantType == Variant.Type.Int ? value.AsInt64() : missingValue;
    }

    private static BattleSpawnReachabilityResult ReadReachabilityResult(GDictionary source)
    {
        if (!source.ContainsKey("reachability"))
            return null;
        Variant value = source["reachability"];
        if (value.VariantType != Variant.Type.Dictionary)
            return null;
        GDictionary reachability = value.AsGodotDictionary();
        return reachability.Count > 0
            ? BattleSpawnReachabilityProjection.ParseResultPayload(reachability)
            : null;
    }

    private static string ReadString(GDictionary source, string key)
    {
        if (source == null || string.IsNullOrEmpty(key) || !source.ContainsKey(key))
            return "";
        return source[key].ToString();
    }
}
