using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GBattleUnitArray = System.Collections.Generic.List<BattleUnitState>;
using GDictionary = Godot.Collections.Dictionary;
using GStringArray = Godot.Collections.Array<string>;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;
using GVector2IArray = Godot.Collections.Array<Godot.Vector2I>;

internal sealed class BattleMetricsReportService
{
    private WeakReference<IBattleSettlementRuntimePort> _runtimeRef;

    private IBattleSettlementRuntimePort _runtime =>
        _runtimeRef != null
        && _runtimeRef.TryGetTarget(out IBattleSettlementRuntimePort runtime)
            ? runtime
            : null;

    internal void Setup(IBattleSettlementRuntimePort runtime)
    {
        _runtimeRef = runtime != null ? new WeakReference<IBattleSettlementRuntimePort>(runtime) : null;
    }

    internal void DisposeRuntime()
    {
        _runtimeRef = null;
    }
    internal void AppendResultReportEntry(
        BattleEventBatch batch,
        AttackEffectResolutionResult result
    )
    {
        if (batch == null)
            return;
        IReadOnlyDictionary<string, object> reportEntry = result.HasReportEntry
            ? BattleReportEntryPayload.BuildPlainPayload(result.ReportEntry)
            : BuildAutoCastEffectResultReport(result);
        if (reportEntry.Count > 0)
            _append_report_entry_to_batch(batch, reportEntry);
    }

    private IReadOnlyDictionary<string, object> BuildAutoCastEffectResultReport(
        AttackEffectResolutionResult result
    )
    {
        BattleEffectOrigin origin = CurrentEffectOrigin;
        if (
            origin?.OriginKind != new StringName("contingency_auto_cast")
            || !result.Applied
        )
            return new Dictionary<string, object>(StringComparer.Ordinal);
        Dictionary<string, object> payload = AttackEffectResolutionPlainPayload.Build(result);
        payload["entry_kind"] = "effect_result";
        return payload;
    }

    internal void _append_report_entry_to_batch(
        BattleEventBatch batch,
        IReadOnlyDictionary<string, object> report_entry
    )
    {
        if (batch == null || report_entry == null || report_entry.Count == 0)
            return;
        var detachedReportEntry = new Dictionary<string, object>(
            report_entry,
            StringComparer.Ordinal
        );
        AttachCurrentEffectOrigin(detachedReportEntry);
        batch.AddReportEntry(detachedReportEntry);
        string entryText =
            detachedReportEntry.TryGetValue("text", out object textValue)
                ? textValue?.ToString()?.StripEdges() ?? ""
                : "";
        if (!string.IsNullOrEmpty(entryText))
            batch.AddLogLine(entryText);
    }

    private BattleEffectOrigin CurrentEffectOrigin =>
        _runtime.GetCurrentEffectOriginForReporting();

    private void AttachCurrentEffectOrigin(Dictionary<string, object> reportEntry)
    {
        if (reportEntry == null || reportEntry.Count == 0)
            return;
        reportEntry["effect_origin"] = CurrentEffectOrigin.ToPlainDictionary();
    }

    internal void RecordEnemyDefeatedAchievement(
        BattleUnitState active_unit,
        BattleUnitState target_unit
    ) => _runtime.GetBattleRatingSystem().RecordEnemyDefeatedAchievement(active_unit, target_unit);

    internal void RecordSkillEffectResult(
        BattleUnitState source_unit,
        int damage,
        int healing,
        int kill_count
    )
    {
        _runtime.GetBattleRatingSystem().RecordSkillEffectResult(source_unit, damage, healing, kill_count);
        if (source_unit == null)
            return;
        _runtime.GetMetricsCollector().RecordSkillEffectResult(source_unit, damage, healing, kill_count);
    }

    public void RecordBattleContributionResult(
        BattleUnitState source_unit,
        BattleUnitState target_unit,
        int damage,
        int healing,
        bool causedDefeat,
        StringName originKind,
        StringName skillId
    )
    {
        _runtime.GetBattleRatingSystem().RecordContributionFromUnits(
            source_unit,
            target_unit,
            damage,
            healing,
            causedDefeat,
            originKind,
            skillId
        );
    }

    internal void _initialize_battle_metrics()
    {
        _runtime.AssertRuntimeAvailable();
        _runtime.GetMetricsCollector().InitializeBattleMetrics();
    }

    internal void RecordTurnStartedMetrics(BattleUnitState unit_state)
    {
        _runtime.AssertRuntimeAvailable();
        _runtime.GetMetricsCollector().RecordTurnStarted(unit_state);
    }

    internal void _record_action_issued(
        BattleUnitState unit_state,
        StringName command_type,
        int ap_cost = 0
    )
    {
        _runtime.AssertRuntimeAvailable();
        _runtime.GetMetricsCollector().RecordActionIssued(unit_state, command_type, ap_cost);
    }

    internal void _record_skill_attempt(BattleUnitState unit_state, StringName skill_id)
    {
        _runtime.AssertRuntimeAvailable();
        _runtime.GetMetricsCollector().RecordSkillAttempt(unit_state, skill_id);
    }

    internal void _record_skill_success(BattleUnitState unit_state, StringName skill_id)
    {
        _runtime.AssertRuntimeAvailable();
        _runtime.GetMetricsCollector().RecordSkillSuccess(unit_state, skill_id);
    }

    internal void _record_effect_metrics(
        BattleUnitState source_unit,
        BattleUnitState target_unit,
        int damage,
        int healing,
        int kill_count
    )
    {
        _runtime.AssertRuntimeAvailable();
        _runtime.GetMetricsCollector().RecordEffectMetrics(
            source_unit,
            target_unit,
            damage,
            healing,
            kill_count
        );
    }

    internal void _record_unit_defeated(BattleUnitState unit_state)
    {
        _runtime.AssertRuntimeAvailable();
        _runtime.GetMetricsCollector().RecordUnitDefeated(unit_state);
    }
}
