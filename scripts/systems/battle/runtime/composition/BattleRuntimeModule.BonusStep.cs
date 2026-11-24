using System;
using System.Linq;
using Godot;

public sealed partial class BattleRuntimeModule
{
    private BattleBonusStepOpportunity _pendingBonusStepSmoke;
    internal static bool IsOrdinaryKnownSkillEntry(BattleAvailableSkillEntry entry) =>
        entry?.EntryRef.SourceKind == BattleSkillEntrySourceKind.KnownSkill
        && entry.SkillDefinition != null && entry.SkillDefinition.LearnSourceKind != SkillLearnSourceKind.Internal;
    internal bool IsBonusStepEligibleCommand(BattleCommand command)
    {
        if (command?.CommandKind != BattleCommandKind.Skill || _state?.PhaseKind != BattlePhaseKind.UnitActing)
            return false;
        var access = new BattleSkillAvailabilityService(_skillCatalog, _skillDefinitionIndex,
            _equipmentAbilityBindingIndex, _itemDefIndex).ValidateSkillCommandEntryAccess(
                _state, command, BattleSkillAvailabilityConsumer.PreviewExecution, GetBattleWorldStep());
        return access.Allowed && IsOrdinaryKnownSkillEntry(access.Entry);
    }

    private void CompleteBonusStep(BattleRootDamageCommandState root, BattleCommand command,
        bool eligible, BattleEventBatch batch)
    {
        ReconcileBonusStep();
        if (!eligible || root == null || _state?.BonusStep != null || _state?.PhaseKind != BattlePhaseKind.UnitActing)
            return;
        var actor = _state.GetUnit(command.unit_id);
        if (actor?.IsAlive() != true || _state.active_unit_id != actor.unit_id) return;
        var hit = root.GetAttackResolutions().FirstOrDefault(f => f.AttackerUnitId == actor.unit_id
            && f.AttackSucceeded && f.DeliveryKind == BattleAttackDeliveryKind.MeleeWeapon
            && f.Origin?.OriginKind == "player_command" && f.SegmentRole == BattleAttackSegmentRole.Primary);
        if (!hit.ActionId.IsValid) return;
        var selected = _equipment_ability_runtime_service.CollectActiveBindings(actor)
            .SelectMany(active => active.Binding.GetProfiles<EquipmentStealthProfileDefinition>()
                .Where(p => p.Operation == EquipmentStealthOperationKind.BonusStep && p.BonusStep != null
                    && (p.RequiredStatusId == "" || actor.HasStatusEffect(p.RequiredStatusId)))
                .Select(p => (active, profile: p)))
            .OrderByDescending(x => x.profile.BonusStep.MaxDistance)
            .ThenByDescending(x => x.profile.BonusStep.SmokeDurationTu)
            .ThenBy(x => x.profile.ProfileId.ToString(), StringComparer.Ordinal)
            .ThenBy(x => x.active.Source.SourceEquipmentInstanceId.ToString(), StringComparer.Ordinal)
            .ThenBy(x => x.active.Binding.BindingId.ToString(), StringComparer.Ordinal).FirstOrDefault();
        if (selected.profile == null) return;
        int now = _state.timeline?.current_tu ?? 0;
        var owner = BattleEquipmentUsageOwnerKey.EquipmentInstance(selected.active.Source.SourceEquipmentInstanceId);
        if (!_state.TryCommitEquipmentPeriodUse(owner, selected.profile.UsageGroupId,
            int.MaxValue, now, selected.profile.BonusStep.CooldownTu)) return;
        var target = _state.GetUnit(hit.DefenderUnitId);
        var coords = hit.DefenderOccupiedCoords ?? (target == null
            ? new[] { hit.DefenderCellAtResolution }
            : _grid_service.GetUnitTargetCoords(target, hit.DefenderCellAtResolution).ToArray());
        _state.BonusStep = new(actor.unit_id, selected.active.Source.SourceEquipmentInstanceId,
            BattleEquipmentAbilityRuntimeService.ChargeSourceKey(selected.active), selected.profile.UsageGroupId,
            selected.profile.BonusStep, Array.AsReadOnly(coords.ToArray()), hit.ActionId, hit.RootBoundaryId);
        batch.AddChangedUnitId(actor.unit_id);
        batch.AddLogLine($"{actor.display_name} 获得撤步机会（最多 {selected.profile.BonusStep.MaxDistance} 格）。");
    }

    private void ReconcileBonusStep()
    {
        if (_state?.BonusStep is not { } opportunity) return;
        var actor = _state.GetUnit(opportunity.ActorId);
        if (actor?.IsAlive() != true || _state.active_unit_id != actor.unit_id
            || !IsBonusStepSourceActive(actor, opportunity))
            _state.ClearBonusStep();
    }

    private bool IsBonusStepSourceActive(BattleUnitState actor, BattleBonusStepOpportunity opportunity) =>
        actor?.IsAlive() == true && _equipment_ability_runtime_service.CollectActiveBindings(actor).Any(active =>
                active.Source.SourceEquipmentInstanceId == opportunity.AnchorInstanceId
                && BattleEquipmentAbilityRuntimeService.ChargeSourceKey(active) == opportunity.SourceKey
                && active.Binding.GetProfiles<EquipmentStealthProfileDefinition>().Any(p => p.Operation == EquipmentStealthOperationKind.BonusStep
                    && p.UsageGroupId == opportunity.UsageGroupId
                    && (p.RequiredStatusId == "" || actor.HasStatusEffect(p.RequiredStatusId))));

    private void CompleteBonusStepSmoke(BattleEventBatch batch)
    {
        var opportunity = _pendingBonusStepSmoke;
        _pendingBonusStepSmoke = null;
        if (opportunity == null || _state?.PhaseKind == BattlePhaseKind.BattleEnded) return;
        var actor = _state.GetUnit(opportunity.ActorId);
        if (!IsBonusStepSourceActive(actor, opportunity) || opportunity.Definition.SmokeDurationTu <= 0) return;
        foreach (var coord in Concealment.PlaceSmoke(actor, opportunity.SourceKey,
            actor.GetAnchorCoord(), opportunity.Definition.SmokeRadius, opportunity.Definition.SmokeDurationTu,
            opportunity.Definition.SmokeGroupId, opportunity.Definition.SmokeSubgroupId, replaceSameSubgroup: true))
            batch.AddChangedCoord(coord);
    }

    private void HandleBonusStepCommand(BattleCommand command, BattleEventBatch batch)
    {
        if (_state?.active_unit_id != command.unit_id) return;
        ReconcileBonusStep();
        bool ending = _state.BonusStepEndsActivation || _state.PhaseKind == BattlePhaseKind.ChoosingBonusStep;
        var actor = _state.GetUnit(command.unit_id);
        if (actor?.IsAlive() != true)
        {
            _state.ClearBonusStep();
            _state.PhaseKind = BattlePhaseKind.UnitActing;
            _end_active_turn(batch);
            return;
        }
        if (command.CommandKind == BattleCommandKind.SkipBonusStep)
        {
            _state.ClearBonusStep();
            _state.BonusStepEndsActivation = ending;
            if (ending) _state.PhaseKind = BattlePhaseKind.UnitActing;
            batch.phase_changed |= ending;
            batch.AddChangedUnitId(command.unit_id);
            return;
        }
        if (command.CommandKind != BattleCommandKind.BonusStep) return;
        var plan = BattleBonusStepRules.BuildPlan(_state, _grid_service, actor, command.target_coord,
            _movement_service.IsMovementBlocked(actor));
        if (!plan.Allowed) { batch.AddLogLine(plan.Message); return; }
        var opportunity = _state.BonusStep;
        Vector2I start = actor.GetAnchorCoord();
        var result = _movement_service.MoveUnitAlongValidatedPathTyped(actor, plan.Path, plan.FinalCoord,
            batch, BattleMovementFacingPolicy.Preserve, specialStep: BattleSpecialStepKind.BonusStep);
        batch.AddMovement(actor.unit_id, result.ExecutedPath, result.ExecutedFacings,
            result.ExecutedFacingLocks, result.BarrierPassages);
        if (result.ExecutedPath.Count > 1)
        {
            _state.ClearBonusStep();
            _state.BonusStepEndsActivation = ending;
            batch.AddChangedUnitId(actor.unit_id);
            foreach (var anchor in plan.Path)
                foreach (var coord in _grid_service.GetUnitTargetCoords(actor, anchor)) batch.AddChangedCoord(coord);
            _pendingBonusStepSmoke = opportunity;
            if (actor.IsAlive()) EmitContingencyPositionChanged(actor, start, actor.GetAnchorCoord(),
                AllocateContingencySourceEventId("position_changed"));
            if (ending && _state.PhaseKind != BattlePhaseKind.BattleEnded) _state.PhaseKind = BattlePhaseKind.UnitActing;
            batch.phase_changed |= ending;
            batch.AddLogLine($"{actor.display_name} 撤步 {result.ExecutedPath.Count - 1} 格。");
        }
    }

    internal BattleCommand ChooseBonusStepCommand(BattleUnitState actor)
    {
        // Candidates and execution use the same canonical preview; hazardous terrain
        // remains legal and is ranked by its actual public cell facts by normal AI.
        return BattleAiBonusStepPolicy.Choose(_state, actor, PreviewCommand);
    }
}
