using Godot;

public sealed partial class BattleRuntimeModule
{
    internal bool CanCompleteMovementFollowupAttack(BattleMovementFollowupPlan plan, BattleUnitState actor)
    {
        if (plan.IsSideStep) return true;
        var detached = BattleDetachedPreviewState.Create(_state, actor);
        var projected = BattleRearAttackRules.ProjectSource(detached.GetUnit(actor.unit_id), plan.Path[^1]);
        detached.State.SetUnit(projected);
        var target = detached.GetUnit(plan.TargetId);
        if (target?.IsAlive() != true) return false;
        var immediate = GetImmediateWeaponAttackService();
        var attack = immediate.PrepareCoordinatedWeaponAttack(detached.State, projected, target,
            new BattleImmediateWeaponAttackEquipmentAttribution(
                _equipmentAbilityBindingIndex[plan.Token.BindingId].TraitId,
                plan.Token.BindingId, plan.Token.Profile.ProfileId, ""));
        if (!attack.DefinitionAvailable) return false;
        int effectiveRange = BattleRangeService.GetEffectiveSkillRange(attack.SourceUnit, attack.SkillDefinition);
        if (_grid_service.GetDistanceBetweenUnits(attack.SourceUnit, attack.TargetUnit) > effectiveRange) return false;
        if (_layered_barrier_service?.ResolveDetachedPreviewBarrier(
                detached.State, attack.SourceUnit, attack.TargetUnit, attack.SkillDefinition, attack.EffectDefinitions) == true)
            return false;
        return attack.SourceUnit.GetCurrentStamina() >= attack.StaminaCost;
    }
    internal void RecordMovementFollowupDirectKill(BattleUnitState source, BattleUnitState target) =>
        _attackActionCoordinator?.CurrentRootDamageState?.RecordMovementFollowupKill(source.unit_id, target.unit_id);

    internal bool TryPreviewMovementFollowup(BattleCommand command, BattlePreview preview)
    {
        var actor = _state?.GetUnit(command.unit_id);
        if (!command.IsSkill() || !BattleEquipmentMovementFollowupRules.IsFollowupSkill(actor, command.skill_id)) return false;
        var access = new BattleSkillAvailabilityService(_skillCatalog, _skillDefinitionIndex,
            _equipmentAbilityBindingIndex, _itemDefIndex).ValidateSkillCommandEntryAccess(
                _state, command, BattleSkillAvailabilityConsumer.PreviewExecution, GetBattleWorldStep());
        if (!access.Allowed) { preview.AddLogLine(access.Message); return true; }
        var skill = access.Entry.SkillDefinition;
        string blocked = _skill_orchestrator._get_skill_command_block_reason(actor, skill, null);
        if (blocked != "") { preview.AddLogLine(blocked); return true; }
        var plan = BattleEquipmentMovementFollowupRules.BuildPlan(_state, _grid_service, actor, command,
            _movement_service.IsMovementBlocked(actor));
        if (!plan.Allowed) { preview.AddLogLine(plan.Message); return true; }
        if (!CanCompleteMovementFollowupAttack(plan, actor))
        { preview.AddLogLine("奖励移动终点无法完成普通近战攻击。"); return true; }
        preview.allowed = true;
        preview.SetSourceAdvancePath(plan.Path);
        preview.resolved_anchor_coord = plan.Path[^1];
        foreach (var line in _movement_service.BuildOpportunityPreviewLines(actor, plan.Path, plan.Token.TriggerTargetId))
            preview.AddLogLine(line);
        var detached = BattleDetachedPreviewState.Create(_state, actor);
        var projected = detached.GetUnit(actor.unit_id);
        preview.BonusStepPath = BattleBonusStepTerrainPreview.Project(detached.State, _grid_service, projected, plan.Path,
            GetDamageResolver().AttachEquipmentSaveModifierPorts(BattleSaveContext.Empty, detached.State, isPreview: true));
        if (!plan.IsSideStep)
        {
            var beforeLanding = projected;
            projected = BattleRearAttackRules.ProjectSource(beforeLanding, plan.Path[^1]);
            // The entry was validated before landing. Keep that accepted permission in
            // the detached damage query; a real position commit still clears live tokens.
            projected.EquipmentTemporalState.MovementFollowups.Clear();
            beforeLanding.EquipmentTemporalState.CopyMovementFollowupTo(projected.EquipmentTemporalState);
            detached.State.SetUnit(projected);
            var previous = _state;
            try
            {
                _state = detached.State;
                _skill_preview_service.PreviewSkillCommand(new BattleUnitReadView(projected), command, preview, access.Entry);

            }
            finally { _state = previous; }
        }
        preview.SetSourceAdvancePath(plan.Path);
        preview.resolved_anchor_coord = plan.Path[^1];
        preview.AddLogLine(plan.IsSideStep ? "0 AP侧步；只豁免触发目标的借机攻击。"
            : "0 AP连猎：对另一敌人进行一次普通近战攻击；此次追击不会再次触发本套奖励。");
        return true;
    }
}
