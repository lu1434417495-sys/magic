using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed record BattlePredeterminedRollAssignmentView(
    int NaturalRoll, PredeterminedCheckKind CheckKind, int RemainingTu);

public sealed partial class BattleRuntimeModule
{
    private bool _preparingPredeterminedRoll;
    private sealed record PredeterminedProfile(
        BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding Active,
        EquipmentPredeterminedRollProfileDefinition Definition);
    private sealed record PredeterminedOption(
        BattlePredeterminedRollOption View, PredeterminedProfile Profile, StringName SlotId);

    private IEnumerable<PredeterminedProfile> GetPredeterminedProfiles(BattleUnitState unit)
    {
        if (unit == null || _equipment_ability_runtime_service == null) yield break;
        foreach (var active in _equipment_ability_runtime_service.CollectActiveBindings(unit))
            foreach (var profile in active.Binding.PredeterminedRollProfiles)
                yield return new(active, profile);
    }

    private static IEnumerable<PredeterminedProfile> SelectPredeterminedPools(
        IEnumerable<PredeterminedProfile> profiles) =>
        profiles.Where(p => p.Definition.Kind == EquipmentPredeterminedRollProfileKind.Pool)
            .GroupBy(p => (p.Active.Source.GearSetId, p.Definition.PoolId))
            .Select(group => group.OrderByDescending(p => p.Definition.Priority)
                .ThenBy(p => p.Definition.ProfileId.ToString(), StringComparer.Ordinal).First());

    private void InitializePredeterminedRollPools()
    {
        if (_state == null || _state.PredeterminedRolls.InitialRosterCaptured) return;
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
        {
            if (!unit.IsAlive()) continue;
            foreach (var profile in SelectPredeterminedPools(GetPredeterminedProfiles(unit)))
                _state.PredeterminedRolls.InitializePool(unit.unit_id,
                    profile.Active.Source.GearSetId, profile.Definition.PoolId, profile.Definition.Slots);
        }
        _state.PredeterminedRolls.SealInitialRoster();
    }

    private void ReconcilePredeterminedRollPools()
    {
        if (_state == null) return;
        foreach (BattleUnitState unit in _state.GetUnitsTyped())
        {
            _state.PredeterminedRolls.DisablePools(unit.unit_id);
            if (!unit.IsAlive()) continue;
            foreach (var profile in SelectPredeterminedPools(GetPredeterminedProfiles(unit)))
                _state.PredeterminedRolls.SynchronizePool(unit.unit_id,
                    profile.Active.Source.GearSetId, profile.Definition.PoolId,
                    profile.Definition.Slots, enabled: true);
        }
        BattlePredeterminedRollRules.CleanupExpired(_state);
    }

    public IReadOnlyList<BattlePredeterminedRollOption> GetPredeterminedRollOptions()
    {
        BattleUnitState unit = _state?.GetUnit(_state.active_unit_id);
        return GetPredeterminedOptions(unit).Select(option => option.View).ToArray();
    }

    public IReadOnlyList<BattlePredeterminedRollAssignmentView> GetPredeterminedRollAssignments(
        StringName targetUnitId)
    {
        var result = new List<BattlePredeterminedRollAssignmentView>();
        BattleUnitState unit = _state?.GetUnit(targetUnitId);
        foreach (PredeterminedCheckKind kind in Enum.GetValues<PredeterminedCheckKind>())
        {
            var preparation = BattlePredeterminedRollRules.Peek(_state, unit, kind);
            if (preparation != null)
                result.Add(new(preparation.NaturalRoll, kind,
                    preparation.ExpiresAtTu - (_state.timeline?.current_tu ?? 0)));
        }
        return result.AsReadOnly();
    }

    private string PredeterminedWindowFailure(BattleUnitState unit)
    {
        if (_state == null || unit?.IsAlive() != true
            || _state.PhaseKind != BattlePhaseKind.UnitActing || _state.active_unit_id != unit.unit_id)
            return "只能在自身正常行动期间准备预兆。";
        if (_state.ModalStateKind != BattleModalStateKind.None
            || _attackActionCoordinator?.CurrentRootBatch != null || _preparingPredeterminedRoll)
            return "当前命令尚未完成，不能准备预兆。";
        if (BattleStatusSemanticTable.HasSkipTurnControl(unit) || unit.IsTurnCastingExhaustedTyped())
            return "当前状态无法准备预兆。";
        if (!_state.PredeterminedRolls.HasPreparationAvailable(unit.unit_id))
            return "本次正常行动的预兆准备次数已用完。";
        return "";
    }

    private IReadOnlyList<PredeterminedOption> GetPredeterminedOptions(BattleUnitState unit)
    {
        var result = new List<PredeterminedOption>();
        if (_state == null || unit == null) return result;
        string windowFailure = PredeterminedWindowFailure(unit);
        var profiles = GetPredeterminedProfiles(unit).ToArray();
        foreach (var profile in SelectPredeterminedPools(profiles))
        {
            var definition = profile.Definition;
            var slots = _state.PredeterminedRolls.GetPoolOptions(unit.unit_id,
                profile.Active.Source.GearSetId, definition.PoolId, definition.DisplayName,
                definition.AllowEnemySave, definition.Range, definition.DurationTu);
            if (slots.Count == 0)
            {
                foreach (var slot in definition.Slots)
                    result.Add(new(new(
                        BattlePredeterminedRollState.PoolOptionId(unit.unit_id,
                            profile.Active.Source.GearSetId, definition.PoolId, slot.SlotId),
                        definition.DisplayName, slot.NaturalRoll, false,
                        "开战时未达到套装要求，本场没有套装预兆。", definition.AllowEnemySave)
                        { Range = definition.Range, DurationTu = definition.DurationTu }, profile, slot.SlotId));
                continue;
            }
            foreach (var slot in slots)
            {
                var slotDefinition = definition.Slots.FirstOrDefault(s =>
                    BattlePredeterminedRollState.PoolOptionId(unit.unit_id,
                        profile.Active.Source.GearSetId, definition.PoolId, s.SlotId) == slot.OptionId);
                string reason = slot.IsAvailable ? windowFailure : PredeterminedFailureText(slot.UnavailableReason);
                var view = slot with { IsAvailable = reason.Length == 0, UnavailableReason = reason };
                result.Add(new(view, profile, slotDefinition?.SlotId ?? new StringName("")));
            }
        }
        foreach (var profile in profiles.Where(p => p.Definition.Kind == EquipmentPredeterminedRollProfileKind.Fixed))
        {
            var definition = profile.Definition;
            var instanceId = profile.Active.Source.SourceEquipmentInstanceId;
            bool available = EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(unit, instanceId,
                definition.UsageGroupId, definition.UsagePeriodKind, definition.MaxUsesPerPeriod,
                GetBattleWorldStep(), _state);
            int period = EquipmentAbilityUsageRuntime.ResolvePeriodIndex(definition.UsagePeriodKind, GetBattleWorldStep());
            int used = EquipmentAbilityUsageRuntime.GetUsedCount(
                EquipmentAbilityUsageRuntime.FindEquipmentInstance(unit, instanceId),
                definition.UsageGroupId, definition.UsagePeriodKind, period);
            string reason = !available ? "此装备的本期使用次数已用完或实例不可用。" : windowFailure;
            result.Add(new(new($"fixed:{instanceId}:{profile.Active.Binding.BindingId}:{definition.ProfileId}",
                definition.DisplayName, definition.NaturalRoll, reason.Length == 0, reason, definition.AllowEnemySave)
                { Range = definition.Range, DurationTu = definition.DurationTu,
                    RemainingUses = Math.Max(definition.MaxUsesPerPeriod - used, 0) }, profile, ""));
        }
        return result;
    }

    private bool TryValidatePredeterminedRoll(BattleCommand command, out BattleUnitState source,
        out BattleUnitState target, out PredeterminedOption selected, out string reason)
    {
        source = _state?.GetUnit(command?.unit_id ?? new StringName(""));
        target = _state?.GetUnit(command?.target_unit_id ?? new StringName(""));
        selected = null;
        reason = PredeterminedWindowFailure(source);
        if (reason.Length != 0) return false;
        var selection = command?.PredeterminedRollSelection;
        if (selection == null || !Enum.IsDefined(selection.CheckKind))
        { reason = "请选择预兆槽和检定类别。"; return false; }
        selected = GetPredeterminedOptions(source).FirstOrDefault(o => o.View.OptionId == selection.OptionId);
        if (selected == null) { reason = "预兆来源已不可用。"; return false; }
        if (!selected.View.IsAvailable) { reason = selected.View.UnavailableReason; return false; }
        if (target?.IsAlive() != true) { reason = "预兆目标必须存活。"; return false; }
        bool ally = BattleTargetTeamRules.IsUnitValidForFilter(source, target, "ally");
        bool enemy = BattleTargetTeamRules.IsUnitValidForFilter(source, target, "enemy");
        if (!ally && !(enemy && selected.View.AllowEnemySave
            && selection.CheckKind == PredeterminedCheckKind.SavingThrow))
        { reason = "此预兆不能用于该阵营或检定类别。"; return false; }
        if (BattleGridDistanceService.GetDistanceBetweenUnits(source, target) > selected.View.Range)
        { reason = "目标超出预兆范围。"; return false; }
        if (!BattleObservationRules.ResolveForFaction(_state, _grid_service, source.faction_id, target).IsVisible
            || !HasPredeterminedRollLine(source, target))
        { reason = "目标不可见或预兆路径受到阻挡。"; return false; }
        if (BattlePredeterminedRollRules.Peek(_state, target, selection.CheckKind) != null)
        { reason = "目标的同类检定已有预兆，不能覆盖。"; return false; }
        reason = "";
        return true;
    }

    private bool HasPredeterminedRollLine(BattleUnitState source, BattleUnitState target)
    {
        if (source == target) return true;
        foreach (var ray in BattleSkillLineOfSightRules.EnumerateClearTargetLines(_state, _grid_service,
            new BattleUnitReadView(source), new BattleUnitReadView(target)))
            if (!BattleBarrierBoundaryRules.BlocksProjectedEffectBetween(_state, _grid_service,
                ray.SourceCell, ray.TargetCell, Array.Empty<StringName>())) return true;
        return false;
    }

    internal void PreviewPredeterminedRoll(BattleCommand command, BattlePreview preview)
    {
        preview.allowed = TryValidatePredeterminedRoll(command, out _, out var target, out var selected, out string reason);
        if (!preview.allowed) { preview.AddLogLine(reason); return; }
        preview.AddTargetUnitId(target.unit_id);
        preview.resolved_anchor_coord = target.GetAnchorCoord();
        string check = command.PredeterminedRollSelection.CheckKind == PredeterminedCheckKind.Attack ? "攻击检定" : "豁免";
        preview.AddLogLine($"{target.display_name} 的下一次{check}自然骰固定为 {selected.View.NaturalRoll}，持续 {selected.View.DurationTu} TU。免费准备，每次正常行动限一次。");
    }

    private void ExecutePredeterminedRoll(BattleCommand command, BattleEventBatch batch)
    {
        // Run outside a reaction boundary: this command cannot enter or interrupt a skill's checks.
        if (!TryValidatePredeterminedRoll(command, out var source, out var target, out var selected, out string reason))
        { batch.AddLogLine(reason); return; }
        _preparingPredeterminedRoll = true;
        try
        {
            var profile = selected.Profile;
            var definition = profile.Definition;
            bool isPool = definition.Kind == EquipmentPredeterminedRollProfileKind.Pool;
            int recovery = isPool ? GetPredeterminedProfiles(source)
                .Where(p => p.Definition.Kind == EquipmentPredeterminedRollProfileKind.Recovery
                    && p.Active.Source.GearSetId == profile.Active.Source.GearSetId
                    && p.Definition.PoolId == definition.PoolId)
                .Select(p => p.Definition.MpRecovery).DefaultIfEmpty(0).Max() : 0;
            Func<bool> commitUsage = isPool ? null : () => EquipmentAbilityUsageRuntime.TryCommitPeriodUse(
                source, profile.Active.Source.SourceEquipmentInstanceId, definition.UsageGroupId,
                definition.UsagePeriodKind, definition.MaxUsesPerPeriod, GetBattleWorldStep(), _state);
            if (!BattlePredeterminedRollRules.TryAssign(_state, source, target,
                command.PredeterminedRollSelection, _state.PredeterminedRolls.GetNormalActivation(source.unit_id),
                selected.View, isPool ? profile.Active.Source.GearSetId : new StringName(""),
                isPool ? definition.PoolId : new StringName(""), selected.SlotId, recovery, commitUsage, out reason))
            { batch.AddLogLine(PredeterminedFailureText(reason)); return; }
            batch.AddChangedUnitId(source.unit_id);
            batch.AddChangedUnitId(target.unit_id);
            string check = command.PredeterminedRollSelection.CheckKind == PredeterminedCheckKind.Attack ? "攻击检定" : "豁免";
            batch.AddLogLine($"{source.display_name} 使用{selected.View.DisplayName}：{target.display_name} 下一次{check}的自然骰为 {selected.View.NaturalRoll}。");
        }
        finally { _preparingPredeterminedRoll = false; }
    }

    private static string PredeterminedFailureText(string reason) => reason switch
    {
        "predetermined_slot_spent" => "该预兆槽已分配。",
        "predetermined_source_unavailable" => "当前装备未满足该预兆槽要求。",
        "predetermined_preparation_spent" => "本次正常行动的预兆准备次数已用完。",
        "predetermined_target_occupied" => "目标的同类检定已有预兆。",
        "predetermined_slot_unavailable" => "该预兆槽已不可用。",
        "predetermined_usage_unavailable" => "装备使用次数已不可用。",
        _ => "预兆选择已失效，请重新选择。",
    };
}
