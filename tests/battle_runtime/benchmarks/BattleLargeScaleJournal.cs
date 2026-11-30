using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

internal sealed class BattleLargeScaleJournal : IDisposable
{
    private const int DecisionsPerCheckpoint = 64;
    private static readonly TimeSpan CheckpointInterval = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly BattleState _state;
    private readonly BattleMetricsState _metrics;
    private readonly string _path;
    private readonly int _quietTuThreshold;
    private readonly int _quietDecisionThreshold;
    private StreamWriter _writer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Dictionary<string, UnitSnapshot> _previous = new();
    private Dictionary<string, UnitSnapshot> _current = new();
    private Submission _submission;
    private long _recordedDamage;
    private long _recordedDeaths;
    private int _lastCheckpointDecision;
    private TimeSpan _lastCheckpointTime;
    private int _lastCombatTu;
    private int _lastCombatDecision;
    private int _tracedDecisions;

    internal BattleLargeScaleJournal(
        string path, BattleState state, BattleMetricsState metrics,
        int quietTuThreshold, int quietDecisionThreshold)
    {
        _path = path;
        _state = state;
        _metrics = metrics;
        _quietTuThreshold = quietTuThreshold;
        _quietDecisionThreshold = quietDecisionThreshold;
        _lastCombatTu = state.timeline.current_tu;
        ReadUnits(_previous);
    }

    internal bool TraceActive { get; private set; }
    internal bool HasDetailedSample => _tracedDecisions >= 128;

    internal void RecordSubmission(BattleCommand command, StringName actionId)
    {
        _submission = new Submission(
            actionId.ToString(),
            command.command_type.ToString(),
            command.unit_id.ToString(),
            command.skill_id.ToString(),
            command.skill_variant_id.ToString(),
            command.target_unit_id.ToString(),
            command.TargetUnitIdsTyped.Select(id => id.ToString()).ToArray(),
            ToPoint(command.target_coord),
            command.TargetCoordsTyped.Select(ToPoint).ToArray(),
            command.windup_tier);
    }

    internal void RecordStep(
        int iteration, int decisions, BattleEventBatch batch,
        IReadOnlyList<BattleAiTurnTraceProjection> traces)
    {
        ReadUnits(_current);
        var hpChanges = new List<HpChange>();
        var deaths = new List<string>();
        var removed = new List<string>();
        foreach (var (id, before) in _previous)
        {
            if (!_current.TryGetValue(id, out UnitSnapshot after))
            {
                removed.Add(id);
                continue;
            }
            if (before.Hp != after.Hp)
                hpChanges.Add(new HpChange(id, before.Hp, after.Hp));
            if (before.Alive && !after.Alive)
                deaths.Add(id);
        }

        (_previous, _current) = (_current, _previous);
        long damage = _metrics.Factions.Values.Sum(entry => (long)entry.TotalDamageTaken);
        long deathCount = _metrics.Factions.Values.Sum(entry => (long)entry.DeathCount);
        long damageDelta = damage - _recordedDamage;
        long deathDelta = deathCount - _recordedDeaths;
        _recordedDamage = damage;
        _recordedDeaths = deathCount;
        bool combatProgress = damageDelta > 0 || deathDelta > 0 || deaths.Count > 0
            || hpChanges.Any(change => change.After < change.Before);
        int tu = _state.timeline.current_tu;
        if (combatProgress)
        {
            _lastCombatTu = tu;
            _lastCombatDecision = decisions;
        }
        if (!TraceActive)
        {
            if (tu - _lastCombatTu >= _quietTuThreshold
                && decisions - _lastCombatDecision >= _quietDecisionThreshold
                && _previous.Values.Where(unit => unit.Alive).Select(unit => unit.Faction).Distinct().Count() > 1)
            {
                _writer ??= new StreamWriter(new FileStream(
                    _path, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.Read));
                TraceActive = true;
                _tracedDecisions = 0;
                Checkpoint(iteration, decisions, "stalemate_detected");
            }
            return;
        }
        if (_submission != null || damageDelta != 0 || deathDelta != 0
            || hpChanges.Count > 0 || deaths.Count > 0 || removed.Count > 0)
        {
            string actor = _submission?.Actor;
            UnitSnapshot before = actor != null ? _current.GetValueOrDefault(actor) : null;
            UnitSnapshot after = actor != null ? _previous.GetValueOrDefault(actor) : null;
            Write(new
            {
                kind = "step",
                iteration,
                decisions,
                tu = _state.timeline.current_tu,
                command = _submission,
                actor_before = before?.Position,
                actor_after = after?.Position,
                damage_recorded = damageDelta,
                deaths_recorded = deathDelta,
                hp_changes = hpChanges,
                deaths,
                removed,
                outcome_log = batch?.LogLinesTyped,
            });
        }
        foreach (BattleAiTurnTraceProjection trace in traces)
        {
            var payload = BattleAiTurnTracePayloadProjection.BuildPlain(trace);
            payload["kind"] = "ai_decision";
            payload["iteration"] = iteration;
            payload["decisions"] = decisions;
            using var lease = TraceDictionaryProjection.BuildJsonSafeLease(
                payload, "stalemate-trace", LifetimeDomain.Request, "BattleLargeScaleJournal.RecordStep");
            _writer.WriteLine(Json.Stringify(lease.Value));
            _tracedDecisions++;
        }
        _submission = null;
        if (combatProgress)
        {
            Checkpoint(iteration, decisions, "combat_resumed");
            TraceActive = false;
            _tracedDecisions = 0;
            return;
        }
        if (decisions - _lastCheckpointDecision >= DecisionsPerCheckpoint
            || _clock.Elapsed - _lastCheckpointTime >= CheckpointInterval)
        {
            Checkpoint(iteration, decisions, "running");
        }
    }

    internal void Finish(int iteration, int decisions, string reason)
    {
        if (TraceActive)
            Checkpoint(iteration, decisions, reason);
    }

    private void Checkpoint(int iteration, int decisions, string status)
    {
        Write(new
        {
            kind = "checkpoint",
            status,
            iteration,
            decisions,
            tu = _state.timeline.current_tu,
            elapsed_seconds = _clock.Elapsed.TotalSeconds,
            last_combat_tu = _lastCombatTu,
            last_combat_decision = _lastCombatDecision,
            quiet_tu_threshold = _quietTuThreshold,
            quiet_decision_threshold = _quietDecisionThreshold,
            traced_decisions = _tracedDecisions,
            factions = _metrics.Factions.Values.Select(entry => new
            {
                entry.FactionId,
                entry.TotalDamageTaken,
                entry.TotalHealingReceived,
                entry.DeathCount,
            }),
            units = _previous.Values,
        });
        _writer.Flush();
        ((FileStream)_writer.BaseStream).Flush(flushToDisk: true);
        _lastCheckpointDecision = decisions;
        _lastCheckpointTime = _clock.Elapsed;
    }

    private void ReadUnits(Dictionary<string, UnitSnapshot> destination)
    {
        destination.Clear();
        foreach (BattleUnitState unit in _state.Units())
        {
            string id = unit.unit_id.ToString();
            destination.Add(id, new UnitSnapshot(
                id, unit.faction_id.ToString(), unit.GetCurrentHp(), unit.IsAlive(), ToPoint(unit.GetAnchorCoord())));
        }
    }

    private void Write<T>(T value) => _writer.WriteLine(JsonSerializer.Serialize(value, JsonOptions));

    public void Dispose() => _writer?.Dispose();

    private static Point ToPoint(Vector2I value) => new(value.X, value.Y);

    private readonly record struct Point(int X, int Y);
    private sealed record UnitSnapshot(string Id, string Faction, int Hp, bool Alive, Point Position);
    private sealed record HpChange(string Unit, int Before, int After);
    private sealed record Submission(
        string Action, string Type, string Actor, string Skill, string Variant, string Target,
        string[] Targets, Point TargetCoord, Point[] TargetCoords, int WindupTier);
}
