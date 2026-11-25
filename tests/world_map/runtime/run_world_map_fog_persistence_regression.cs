using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_world_map_fog_persistence_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestCurrentSchemaValidationDiagnostics();
            TestMalformedRestoreDoesNotPartiallyPublish();
            TestPerFactionVisibilityRoundTrip();

            RequestTestExit(_test.Finish("World map fog persistence regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure(
                $"World map fog persistence regression crashed: {exception}"
            );
            RequestTestExit(_test.Finish("World map fog persistence regression", 1));
        }
    }

    private void TestCurrentSchemaValidationDiagnostics()
    {
        _test.Eq(
            WorldMapFogSystem.GetPersistentStateSchemaValidationError(null),
            "expected Dictionary.",
            "null fog payload diagnostic"
        );
        AssertSchemaError(
            new Dictionary<string, object>(StringComparer.Ordinal),
            "fields must exactly match current schema.",
            "root fields"
        );

        Dictionary<string, object> extraRootField = ValidPayload();
        extraRootField["extra"] = true;
        AssertSchemaError(
            extraRootField,
            "fields must exactly match current schema.",
            "extra root field"
        );
        AssertSchemaError(
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["version"] = "2",
                ["factions"] = new Dictionary<string, object>(StringComparer.Ordinal),
            },
            "version must be an int.",
            "version type"
        );
        AssertSchemaError(
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion + 1,
                ["factions"] = new Dictionary<string, object>(StringComparer.Ordinal),
            },
            $"version must be {WorldMapFogSystem.PersistentStateVersion}.",
            "version value"
        );
        AssertSchemaError(
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion,
                ["factions"] = new List<object>(),
            },
            "factions must be a Dictionary.",
            "factions type"
        );

        Dictionary<string, object> emptyFaction = ValidPayload();
        Factions(emptyFaction).Clear();
        Factions(emptyFaction)["   "] = ValidFactionPayload();
        AssertSchemaError(
            emptyFaction,
            "faction id must be non-empty.",
            "empty faction id"
        );

        Dictionary<string, object> invalidFactionPayload = ValidPayload();
        Factions(invalidFactionPayload)["player"] = "not-a-dictionary";
        AssertSchemaError(
            invalidFactionPayload,
            "factions[player] must be a Dictionary.",
            "faction payload type"
        );

        Dictionary<string, object> missingFactionField = ValidPayload();
        Faction(missingFactionField, "player").Remove("revealed");
        AssertSchemaError(
            missingFactionField,
            "factions[player] fields must exactly match current schema.",
            "missing faction field"
        );

        Dictionary<string, object> extraFactionField = ValidPayload();
        Faction(extraFactionField, "player")["extra"] = 1;
        AssertSchemaError(
            extraFactionField,
            "factions[player] fields must exactly match current schema.",
            "extra faction field"
        );

        Dictionary<string, object> exploredNotArray = ValidPayload();
        Faction(exploredNotArray, "player")["explored"] = "1,1";
        AssertSchemaError(
            exploredNotArray,
            "factions[player].explored must be an Array.",
            "explored type"
        );

        Dictionary<string, object> revealedNotArray = ValidPayload();
        Faction(revealedNotArray, "player")["revealed"] = new Vector2I(1, 1);
        AssertSchemaError(
            revealedNotArray,
            "factions[player].revealed must be an Array.",
            "revealed type"
        );

        Dictionary<string, object> stringCoord = ValidPayload();
        Faction(stringCoord, "player")["explored"] = new List<object> { "1,1" };
        AssertSchemaError(
            stringCoord,
            "factions[player].explored must contain native Vector2i values.",
            "string coordinate is not current schema"
        );

        Dictionary<string, object> dictionaryCoord = ValidPayload();
        Faction(dictionaryCoord, "player")["revealed"] = new List<object>
        {
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["x"] = 1,
                ["y"] = 1,
            },
        };
        AssertSchemaError(
            dictionaryCoord,
            "factions[player].revealed must contain native Vector2i values.",
            "dictionary coordinate is not current schema"
        );

        AssertSchemaError(ValidPayload(), "", "valid current payload");

        using var explored = new GArray { new Vector2I(1, 1) };
        using var revealed = new GArray();
        using var factionPayload = new GDictionary
        {
            ["explored"] = explored,
            ["revealed"] = revealed,
        };
        using var numericFactions = new GDictionary { [7] = factionPayload };
        using var numericFactionRoot = new GDictionary
        {
            ["version"] = WorldMapFogSystem.PersistentStateVersion,
            ["factions"] = numericFactions,
        };
        _test.Eq(
            WorldMapFogSystem.GetPersistentStateSchemaValidationError(numericFactionRoot),
            "faction keys must be String.",
            "numeric faction keys fail with an actionable diagnostic"
        );
    }

    private void TestMalformedRestoreDoesNotPartiallyPublish()
    {
        var fog = new WorldMapFogSystem();
        fog.Setup(new Vector2I(6, 6));
        fog.MarkExplored(new Vector2I(0, 0), "prior");

        var mixedPayload = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["version"] = WorldMapFogSystem.PersistentStateVersion,
            ["factions"] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["first_valid"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["explored"] = new List<object> { new Vector2I(1, 1) },
                    ["revealed"] = new List<object>(),
                },
                ["later_invalid"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["explored"] = new List<object> { new Vector2I(2, 2) },
                    ["revealed"] = new List<object> { new Vector2I(99, 99) },
                },
            },
        };

        var sink = new RecordingSink();
        bool previousConsole = GameLog.IsConsoleOutputEnabled;
        GameLogLevel previousMinimum = GameLog.MinimumLevel;
        try
        {
            GameLog.IsConsoleOutputEnabled = false;
            GameLog.MinimumLevel = GameLogLevel.Error;
            GameLog.AddSink(sink);
            using GodotProjectionLease<GDictionary> lease = Project(
                mixedPayload,
                "world-fog-malformed-restore"
            );

            _test.False(fog.LoadPersistentState(lease.Value), "out-of-world coordinate rejects restore");
        }
        finally
        {
            GameLog.RemoveSink(sink);
            GameLog.MinimumLevel = previousMinimum;
            GameLog.IsConsoleOutputEnabled = previousConsole;
        }

        _test.True(
            sink.Has("world.fog.invalid_coord_payload"),
            "malformed restore emits the stable current-schema diagnostic"
        );
        _test.False(
            fog.IsExplored(new Vector2I(1, 1), "first_valid"),
            "a valid faction parsed before a later failure is not partially published"
        );
        _test.False(
            fog.IsExplored(new Vector2I(2, 2), "later_invalid"),
            "the malformed faction is not published"
        );

        Dictionary<string, object> validReplacement = ValidPayload();
        Faction(validReplacement, "player")["explored"] = new List<object>
        {
            new Vector2I(4, 4),
            new Vector2I(4, 4),
        };
        Faction(validReplacement, "player")["revealed"] = new List<object>
        {
            new Vector2I(5, 5),
        };
        using GodotProjectionLease<GDictionary> validLease = Project(
            validReplacement,
            "world-fog-valid-replacement"
        );
        _test.True(fog.LoadPersistentState(validLease.Value), "valid replacement restores");
        _test.True(fog.IsExplored(new Vector2I(4, 4), "player"), "explored coordinate restores");
        _test.True(fog.IsExplored(new Vector2I(5, 5), "player"), "revealed coordinate restores");
        _test.False(
            fog.IsVisible(new Vector2I(4, 4), "player"),
            "persistent coordinates do not become current visibility"
        );

        Dictionary<string, object> normalized = fog.BuildPersistentStatePlain();
        var normalizedPlayer = (Dictionary<string, object>)
            ((Dictionary<string, object>)normalized["factions"])["player"];
        _test.Eq(
            ((List<object>)normalizedPlayer["explored"]).Count,
            2,
            "restore de-duplicates explored coordinates and includes revealed coordinates"
        );
    }

    private void TestPerFactionVisibilityRoundTrip()
    {
        var fog = new WorldMapFogSystem();
        fog.Setup(new Vector2I(7, 7));
        var playerSource = new VisionSourceData("player_scout", new Vector2I(2, 2), 1, "player");
        var hostileSource = new VisionSourceData("hostile_scout", new Vector2I(5, 5), 1, "hostile");

        fog.RebuildVisibilityForFaction(
            "player",
            new VisionSourceData[] { null, playerSource, hostileSource }
        );
        fog.RebuildVisibilityForFaction("hostile", new[] { hostileSource });
        fog.RevealDiamond(new Vector2I(0, 6), 0, "player");
        fog.MarkExplored(new Vector2I(6, 0), "   ");
        long revisionBeforeOutOfBounds = fog.PersistentRevision;
        fog.MarkExplored(new Vector2I(-1, 0), "player");

        _test.True(fog.IsVisible(new Vector2I(2, 2), "player"), "player source is visible");
        _test.False(
            fog.IsVisible(new Vector2I(5, 5), "player"),
            "foreign source does not leak into player visibility"
        );
        _test.True(fog.IsVisible(new Vector2I(5, 5), "hostile"), "hostile visibility is independent");
        _test.True(fog.IsExplored(new Vector2I(0, 6), "player"), "paid reveal is explored");
        _test.True(
            fog.IsExplored(new Vector2I(6, 0), "neutral"),
            "blank faction ids normalize to the neutral faction"
        );
        _test.Eq(
            fog.PersistentRevision,
            revisionBeforeOutOfBounds,
            "out-of-world exploration is ignored without a persistence revision"
        );

        Dictionary<string, object> persisted = fog.BuildPersistentStatePlain();
        using GodotProjectionLease<GDictionary> persistedLease = Project(
            persisted,
            "world-fog-round-trip"
        );
        _test.Eq(
            WorldMapFogSystem.GetPersistentStateSchemaValidationError(persistedLease.Value),
            "",
            "runtime export satisfies the current schema"
        );

        var restored = new WorldMapFogSystem();
        restored.Setup(new Vector2I(7, 7), persistedLease.Value);
        _test.True(restored.IsExplored(new Vector2I(2, 2), "player"), "player exploration reloads");
        _test.True(restored.IsExplored(new Vector2I(5, 5), "hostile"), "hostile exploration reloads");
        _test.True(restored.IsExplored(new Vector2I(0, 6), "player"), "paid reveal reloads");
        _test.False(
            restored.IsVisible(new Vector2I(2, 2), "player"),
            "current player visibility is intentionally not persisted"
        );
        _test.False(
            restored.IsVisible(new Vector2I(5, 5), "hostile"),
            "current hostile visibility is intentionally not persisted"
        );
        _test.Eq(
            restored.GetFogState(new Vector2I(2, 2), "player"),
            WorldMapFogSystem.ToFogStateValue(WorldMapFogStateKind.Explored),
            "reloaded explored coordinate reports explored fog state"
        );
        _test.Eq(
            restored.GetFogState(new Vector2I(6, 6), "player"),
            WorldMapFogSystem.ToFogStateValue(WorldMapFogStateKind.Unexplored),
            "unknown coordinate reports unexplored fog state"
        );

        var movedPlayerSource = new VisionSourceData(
            "player_scout_moved",
            new Vector2I(3, 3),
            0,
            "player"
        );
        restored.RebuildVisibilityForFaction(
            "player",
            new VisionSourceData[] { hostileSource, null, movedPlayerSource }
        );
        _test.True(restored.IsVisible(new Vector2I(3, 3), "player"), "rebuilt visibility uses player source");
        _test.False(
            restored.IsVisible(new Vector2I(2, 2), "player"),
            "rebuild clears stale current visibility while preserving exploration"
        );
        _test.True(
            restored.IsExplored(new Vector2I(2, 2), "player"),
            "rebuild retains reloaded exploration"
        );
        _test.Eq(
            restored.GetFogState(new Vector2I(3, 3), "player"),
            WorldMapFogSystem.ToFogStateValue(WorldMapFogStateKind.Visible),
            "rebuilt source reports visible fog state"
        );

        restored.RebuildVisibilityForFaction("player", null);
        _test.False(
            restored.IsVisible(new Vector2I(3, 3), "player"),
            "null source collection clears current visibility"
        );
        _test.True(
            restored.IsExplored(new Vector2I(3, 3), "player"),
            "clearing visibility retains explored state"
        );
    }

    private void AssertSchemaError(
        Dictionary<string, object> payload,
        string expected,
        string label
    )
    {
        using GodotProjectionLease<GDictionary> lease = Project(payload, $"world-fog-schema-{label}");
        _test.Eq(
            WorldMapFogSystem.GetPersistentStateSchemaValidationError(lease.Value),
            expected,
            label
        );
    }

    private static GodotProjectionLease<GDictionary> Project(
        Dictionary<string, object> payload,
        string owner
    ) => RuntimePlainPayload.ProjectDictionaryLease(
        payload,
        owner,
        LifetimeDomain.Request,
        nameof(run_world_map_fog_persistence_regression),
        minimizeStrings: true
    );

    private static Dictionary<string, object> ValidPayload() => new(StringComparer.Ordinal)
    {
        ["version"] = WorldMapFogSystem.PersistentStateVersion,
        ["factions"] = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["player"] = ValidFactionPayload(),
        },
    };

    private static Dictionary<string, object> ValidFactionPayload() =>
        new(StringComparer.Ordinal)
        {
            ["explored"] = new List<object> { new Vector2I(1, 1) },
            ["revealed"] = new List<object> { new Vector2I(2, 2) },
        };

    private static Dictionary<string, object> Factions(Dictionary<string, object> payload) =>
        (Dictionary<string, object>)payload["factions"];

    private static Dictionary<string, object> Faction(
        Dictionary<string, object> payload,
        string factionId
    ) => (Dictionary<string, object>)Factions(payload)[factionId];

    private sealed class RecordingSink : IGameLogSink
    {
        private readonly List<GameLogRecord> _records = new();

        public void Write(GameLogRecord record) => _records.Add(record);

        public bool Has(string eventId) => _records.Exists(record => record.EventId == eventId);
    }
}
