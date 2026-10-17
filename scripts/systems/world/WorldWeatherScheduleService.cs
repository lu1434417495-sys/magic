using System;
using System.Collections.Generic;
using Godot;

public enum WorldWeatherKind
{
    Clear = 0,
    Rain,
    Thunderstorm,
}

public enum WorldWeatherLocationKind
{
    Unknown = 0,
    Outdoors,
    Indoors,
    Underground,
}

public sealed class WorldWeatherQuery
{
    public long WorldSeed { get; init; }
    public Vector2I WorldCoord { get; init; }
    public int WorldStep { get; init; }
    public StringName TerrainTag { get; init; } = "";
    public WorldWeatherLocationKind LocationKind { get; init; } =
        WorldWeatherLocationKind.Unknown;

    public WorldWeatherQuery WithWorldStep(int worldStep) =>
        new()
        {
            WorldSeed = WorldSeed,
            WorldCoord = WorldCoord,
            WorldStep = worldStep,
            TerrainTag = TerrainTag,
            LocationKind = LocationKind,
        };
}

public sealed class WorldWeatherSnapshot
{
    public static readonly WorldWeatherSnapshot Unknown = new();

    public WorldWeatherKind Kind { get; init; } = WorldWeatherKind.Clear;
    public int WorldStep { get; init; }
    public int SegmentIndex { get; init; }
    public Vector2I RegionCoord { get; init; } = Vector2I.Zero;
    public bool AllowsNaturalWeather { get; init; }
    public IReadOnlyList<StringName> EnvironmentTags { get; init; } =
        Array.Empty<StringName>();

    public string DisplayName => WorldWeatherScheduleService.GetDisplayName(Kind);
}

public static class WorldWeatherScheduleService
{
    public const int WorldStepsPerDay = WorldTimeSystem.StepsPerDay;
    public const int StepsPerWeatherSegment = 3;
    public const int RegionSizeCells = 8;

    private static readonly StringName TerrainIndoor = "indoor";
    private static readonly StringName TerrainIndoors = "indoors";
    private static readonly StringName TerrainInterior = "interior";
    private static readonly StringName TerrainUnderground = "underground";
    private static readonly StringName TerrainCave = "cave";
    private static readonly StringName TerrainDungeon = "dungeon";

    public static WorldWeatherSnapshot Resolve(WorldWeatherQuery query)
    {
        if (query == null)
            return WorldWeatherSnapshot.Unknown;

        int normalizedStep = Math.Max(query.WorldStep, 0);
        Vector2I regionCoord = new(
            FloorDiv(query.WorldCoord.X, RegionSizeCells),
            FloorDiv(query.WorldCoord.Y, RegionSizeCells)
        );
        int segmentIndex = normalizedStep / StepsPerWeatherSegment;
        bool allowsNaturalWeather = AllowsNaturalWeather(query);
        WorldWeatherKind kind = allowsNaturalWeather
            ? ResolveOutdoorKind(query.WorldSeed, regionCoord, segmentIndex)
            : WorldWeatherKind.Clear;

        return new WorldWeatherSnapshot
        {
            Kind = kind,
            WorldStep = normalizedStep,
            SegmentIndex = segmentIndex,
            RegionCoord = regionCoord,
            AllowsNaturalWeather = allowsNaturalWeather,
            EnvironmentTags = BuildEnvironmentTags(kind),
        };
    }

    public static IReadOnlyList<WorldWeatherSnapshot> ForecastNextSteps(
        WorldWeatherQuery query,
        int stepCount = WorldStepsPerDay
    )
    {
        if (query == null || stepCount <= 0)
            return Array.Empty<WorldWeatherSnapshot>();

        int count = Math.Min(stepCount, WorldStepsPerDay);
        var result = new List<WorldWeatherSnapshot>(count);
        for (int offset = 1; offset <= count; offset++)
        {
            long candidate = (long)Math.Max(query.WorldStep, 0) + offset;
            int step = candidate > int.MaxValue ? int.MaxValue : (int)candidate;
            result.Add(Resolve(query.WithWorldStep(step)));
        }
        return result.AsReadOnly();
    }

    public static IReadOnlyList<StringName> ResolveEnvironmentTags(WorldWeatherQuery query) =>
        Resolve(query).EnvironmentTags;

    public static string GetDisplayName(WorldWeatherKind kind) =>
        kind switch
        {
            WorldWeatherKind.Rain => "雨",
            WorldWeatherKind.Thunderstorm => "雷暴",
            _ => "晴",
        };

    private static WorldWeatherKind ResolveOutdoorKind(
        long worldSeed,
        Vector2I regionCoord,
        int segmentIndex
    )
    {
        ulong hash = unchecked((ulong)worldSeed);
        hash = Mix(hash ^ unchecked((ulong)(long)regionCoord.X));
        hash = Mix(hash ^ unchecked((ulong)(long)regionCoord.Y));
        hash = Mix(hash ^ unchecked((ulong)(long)segmentIndex));
        int percentile = (int)(hash % 100UL);
        if (percentile < 60)
            return WorldWeatherKind.Clear;
        if (percentile < 85)
            return WorldWeatherKind.Rain;
        return WorldWeatherKind.Thunderstorm;
    }

    private static bool AllowsNaturalWeather(WorldWeatherQuery query)
    {
        if (
            query.LocationKind != WorldWeatherLocationKind.Outdoors
            || query.TerrainTag == ""
        )
        {
            return false;
        }

        StringName terrain = ProgressionDataUtils.to_string_name(query.TerrainTag);
        return terrain != TerrainIndoor
            && terrain != TerrainIndoors
            && terrain != TerrainInterior
            && terrain != TerrainUnderground
            && terrain != TerrainCave
            && terrain != TerrainDungeon;
    }

    private static IReadOnlyList<StringName> BuildEnvironmentTags(WorldWeatherKind kind) =>
        kind switch
        {
            WorldWeatherKind.Rain => Array.AsReadOnly(new[] { new StringName("rain") }),
            WorldWeatherKind.Thunderstorm =>
                Array.AsReadOnly(new[] { new StringName("rain"), new StringName("storm") }),
            _ => Array.AsReadOnly(new[] { new StringName("clear") }),
        };

    private static int FloorDiv(int value, int divisor)
    {
        int quotient = value / divisor;
        int remainder = value % divisor;
        return remainder < 0 ? quotient - 1 : quotient;
    }

    private static ulong Mix(ulong value)
    {
        value += 0x9E3779B97F4A7C15UL;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }
}
