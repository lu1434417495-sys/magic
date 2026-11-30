using System;
using System.Collections.Generic;
using Godot;

internal sealed class WorldRuntimeViewModel
{
    private static readonly IReadOnlySet<StringName> EmptyStringNameSet =
        new HashSet<StringName>();
    private static readonly IReadOnlyDictionary<StringName, WorldHoverRiskLevel>
        EmptyEncounterRiskLevels = new Dictionary<StringName, WorldHoverRiskLevel>();

    internal static readonly WorldRuntimeViewModel Empty = new();

    internal string StatusText { get; init; } = "";
    internal RuntimeModalKind ActiveModalKind { get; init; } = RuntimeModalKind.None;
    internal string ActiveModalId { get; init; } = "";
    internal Vector2I PlayerCoord { get; init; } = Vector2I.Zero;
    internal Vector2I SelectedCoord { get; init; } = Vector2I.Zero;
    internal bool PlayerVisible { get; init; } = true;
    internal string PlayerFactionId { get; init; } = "player";
    internal string ActiveMapId { get; init; } = "";
    internal string ActiveMapDisplayName { get; init; } = "";
    internal string SubmapReturnHintText { get; init; } = "";
    internal int WorldStep { get; init; }
    internal int WorldDay { get; init; } = 1;
    internal int DayStep { get; init; }
    internal bool IsNight { get; init; }
    internal bool IsDawn { get; init; }
    internal int PartyGold { get; init; }
    internal IReadOnlyList<WorldPartyMemberSummaryViewModel> PartyMembers { get; init; } =
        Array.Empty<WorldPartyMemberSummaryViewModel>();
    internal string CurrentCellSummary { get; init; } = "";
    internal WorldWeatherSnapshot CurrentWeather { get; init; } = WorldWeatherSnapshot.Unknown;
    internal bool HasPartyWeatherForecast { get; init; }
    internal StringName WeatherForecastMemberId { get; init; } = "";
    internal WorldContextActionViewModel ContextAction { get; init; } =
        WorldContextActionViewModel.None;
    internal IReadOnlySet<StringName> ActiveQuestEncounterAnchorIds { get; init; } =
        EmptyStringNameSet;
    internal IReadOnlyDictionary<StringName, WorldHoverRiskLevel> EncounterRiskLevels { get; init; } =
        EmptyEncounterRiskLevels;
    internal IReadOnlyList<WorldEncounterViewModel> NearbyEncounters { get; init; } =
        Array.Empty<WorldEncounterViewModel>();
    internal IReadOnlyList<WorldEventViewModel> NearbyWorldEvents { get; init; } =
        Array.Empty<WorldEventViewModel>();
    internal long LatestWorldNotificationSequence { get; init; }
}

internal enum WorldNotificationKind
{
    Info = 0,
    Quest = 1,
    Reward = 2,
    Discovery = 3,
    Warning = 4,
    System = 5,
}

internal readonly record struct WorldNotificationEntry(
    long SequenceId,
    WorldNotificationKind Kind,
    string Message
);

internal enum WorldContextActionKind
{
    None = 0,
    EnterSettlement = 1,
    HarvestResource = 2,
    EnterSubmap = 3,
    InspectNpc = 4,
}

internal enum WorldHoverRiskLevel
{
    None = 0,
    Safe = 1,
    Low = 2,
    Moderate = 3,
    High = 4,
    Deadly = 5,
}

internal readonly record struct WorldPartyMemberSummaryViewModel(
    StringName MemberId,
    string DisplayName,
    int CurrentHp,
    int MaxHp,
    bool IsDead,
    bool IsLeader
);

internal readonly record struct WorldContextActionViewModel(
    WorldContextActionKind Kind,
    string Label,
    Vector2I TargetCoord,
    bool IsAvailable
)
{
    internal static readonly WorldContextActionViewModel None = new(
        WorldContextActionKind.None,
        "",
        new Vector2I(-1, -1),
        false
    );
}

internal sealed record WorldHoverCellInfo(
    Vector2I Coord,
    WorldMapFogStateKind FogState,
    int DistanceSteps,
    bool HasContent,
    string Title,
    string Subtitle,
    string Details,
    string ActionHint,
    WorldHoverRiskLevel RiskLevel = WorldHoverRiskLevel.None,
    bool IsQuestTarget = false,
    bool IsNest = false,
    bool IsSuppressed = false
)
{
    internal static readonly WorldHoverCellInfo Empty = new(
        new Vector2I(-1, -1),
        WorldMapFogStateKind.Unexplored,
        0,
        false,
        "",
        "",
        "",
        ""
    );
}

internal readonly record struct WorldEncounterViewModel(
    string EntityId,
    string DisplayName,
    Vector2I Coord,
    int Distance,
    string EncounterKind,
    int GrowthStage
);

internal readonly record struct WorldEventViewModel(
    string EventId,
    string DisplayName,
    Vector2I Coord,
    int Distance,
    string EventType,
    string TargetSubmapId
);
