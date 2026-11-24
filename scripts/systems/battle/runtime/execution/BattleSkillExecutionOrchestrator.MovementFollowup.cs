using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private bool TryHandleMovementFollowupCommand(BattleUnitState actor, BattleCommand command,
        SkillDefinition skill, BattleAvailableSkillEntry entry, BattleEventBatch batch)
    {
        if (!BattleEquipmentMovementFollowupRules.IsFollowupSkill(actor, command.skill_id)) return false;
        if (entry?.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill) return true;
        var state = Runtime.GetState();
        var plan = BattleEquipmentMovementFollowupRules.BuildPlan(state, Runtime.GetGridService(), actor, command,
            Runtime.GetMovementService().IsMovementBlocked(actor));
        if (!plan.Allowed) { batch.AddLogLine(plan.Message); return true; }
        if (!Runtime.CanCompleteMovementFollowupAttack(plan, actor))
        { batch.AddLogLine("奖励移动终点无法完成普通近战攻击。"); return true; }
        string blocked = _get_skill_command_block_reason(actor, skill, null);
        if (blocked != "") { batch.AddLogLine(blocked); return true; }
        BattleMovementFollowupLedger ledgerBackup =
            actor.EquipmentTemporalState.MovementFollowups.TryGetValue(plan.Group, out var existingLedger)
                ? existingLedger.Clone()
                : null;
        if (!BattleEquipmentMovementFollowupRules.Consume(state, actor, command, plan)) return true;
        if (!_consume_skill_costs(actor, skill, batch: batch))
        {
            if (ledgerBackup != null)
                actor.EquipmentTemporalState.MovementFollowups[plan.Group] = ledgerBackup;
            return true;
        }
        CommitResolvedEquipmentSkillUsage(actor, command, entry, batch);
        _record_skill_attempt(actor, skill.SkillId);
        _record_action_issued(actor, BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            _get_effective_skill_resource_costs(actor, skill).ApCost);
        if (!actor.IsAlive() || BattleStatusSemanticTable.IsHardControlled(actor)
            || BattleStatusSemanticTable.HasSkipTurnControl(actor))
        {
            batch.AddLogLine("奖励移动被中断，已消费的机会不返还。");
            Runtime.GetSkillMasteryService().Clear();
            return true;
        }
        var start = actor.GetAnchorCoord();
        using (Runtime.GetMovementService().BeginFollowupOpportunityExemption(plan.Token.TriggerTargetId))
        {
            var movement = Runtime.GetMovementService().MoveUnitAlongValidatedPathTyped(actor, plan.Path, plan.Path[^1],
                batch, BattleMovementFacingPolicy.Preserve);
            batch.AddMovement(actor.unit_id, movement.ExecutedPath, movement.ExecutedFacings,
                movement.ExecutedFacingLocks, movement.BarrierPassages);
            batch.AddChangedUnitId(actor.unit_id);
            foreach (var anchor in movement.ExecutedPath)
                foreach (var coord in Runtime.GetGridService().GetUnitTargetCoords(actor, anchor)) batch.AddChangedCoord(coord);
            if (actor.IsAlive() && actor.GetAnchorCoord() != start)
                Runtime.EmitContingencyPositionChanged(actor, start, actor.GetAnchorCoord(),
                    Runtime.AllocateContingencySourceEventId("position_changed"));
            if (!movement.ReachedTarget || !actor.IsAlive() || BattleStatusSemanticTable.IsHardControlled(actor)
                || BattleStatusSemanticTable.HasSkipTurnControl(actor))
            { batch.AddLogLine("奖励移动被中断，已消费的机会不返还。"); return true; }
        }
        if (!plan.IsSideStep)
        {
            var target = state.GetUnit(plan.TargetId);
            if (target?.IsAlive() == true && BattleObservationRules.CanTarget(state, Runtime.GetGridService(), actor, target)
                && BattleSkillLineOfSightRules.HasClearTargetLine(state, Runtime.GetGridService(), actor, target))
            {
                var immediate = Runtime.GetImmediateWeaponAttackService();
                var attack = immediate.PrepareCoordinatedWeaponAttack(state, actor, target,
                    new BattleImmediateWeaponAttackEquipmentAttribution(Runtime.GetEquipmentAbilityBindingIndexTyped()[plan.Token.BindingId].TraitId,
                        plan.Token.BindingId, entry.EquipmentGrantedActionId,
                        entry.EntryRef.SourceEquipmentInstanceId));
                if (immediate.Query(attack).IsAllowed)
                    using (Runtime.EffectExecutionContext.Push(BattleEffectOrigin.EquipmentAbility())) immediate.Execute(attack, batch);
            }
        }
        batch.AddLogLine(plan.IsSideStep ? $"{actor.display_name} 完成掠影侧步。" : $"{actor.display_name} 消费一次连猎机会。");
        Runtime.GetSkillMasteryService().Clear();
        return true;
    }
}
