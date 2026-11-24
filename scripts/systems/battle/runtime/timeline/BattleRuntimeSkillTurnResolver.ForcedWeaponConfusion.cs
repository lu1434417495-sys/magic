using System;
using Godot;

internal sealed partial class BattleRuntimeSkillTurnResolver
{
    internal bool HasForcedWeaponConfusion(BattleUnitState unit) =>
        ResolveForcedWeaponConfusionStatus(unit) != null;

    internal BattleCommand BuildForcedWeaponConfusionCommand(BattleUnitState unit)
    {
        IBattleSkillTurnRuntimePort runtime = _runtime;
        BattleState state = runtime?.GetState();
        BattleGridService grid = runtime?.GetGridService();
        BattleMovementQueryService movementQuery =
            runtime?.GetForcedWeaponConfusionMovementQuery();
        BattleStatusEffectState status = ResolveForcedWeaponConfusionStatus(unit);
        if (
            runtime == null
            || state == null
            || grid == null
            || movementQuery == null
            || status == null
            || unit?.IsAlive() != true
        )
        {
            return BuildWaitCommand(unit);
        }
        if (unit.HasTakenActionThisTurnTyped())
            return BuildWaitCommand(unit);

        StringName basicAttackSkillId = runtime.GetBasicAttackSkillId();
        if (basicAttackSkillId == "")
            return BuildWaitCommand(unit);
        SkillDefinition basicAttack = runtime.GetSkillDefinitionTyped(basicAttackSkillId);
        if (
            basicAttack != null
            && BattleSkillCastBlockReasonKinds.IsBlocked(
                GetSkillCastBlockReason(unit, basicAttack)
            )
        )
        {
            return BuildWaitCommand(unit);
        }
        int weaponRange = Math.Max(BattleRangeService.GetWeaponAttackRange(unit), 1);
        int moveBudget = IsMovementBlocked(unit)
            ? 0
            : BattleAiActionEvaluatorUtilities.ResolveCurrentMoveBudget(unit);
        BattleUnitState bestTarget = null;
        MovementDistanceBandResult bestPath = null;
        foreach (BattleUnitState candidate in state.GetUnitsTyped())
        {
            if (
                candidate?.IsAlive() != true
                || candidate.unit_id == unit.unit_id
                || !BattleObservationRules.CanTarget(state, grid, unit, candidate)
            )
            {
                continue;
            }
            MovementDistanceBandResult path = movementQuery.resolve_distance_band_path_cost(
                unit.unit_id,
                candidate.unit_id,
                1,
                weaponRange
            );
            if (!path.Ok || !path.TargetCoordValid || path.Cost > moveBudget)
                continue;
            if (
                bestTarget == null
                || path.Cost < bestPath.Cost
                || (
                    path.Cost == bestPath.Cost
                    && StringComparer.Ordinal.Compare(
                        candidate.unit_id.ToString(),
                        bestTarget.unit_id.ToString()
                    ) < 0
                )
            )
            {
                bestTarget = candidate;
                bestPath = path;
            }
        }
        if (bestTarget == null || bestPath == null)
            return BuildWaitCommand(unit);

        if (bestPath.Cost > 0 && bestPath.TargetCoord != unit.GetAnchorCoord())
        {
            return new BattleCommand
            {
                CommandKind = BattleCommandKind.Move,
                unit_id = unit.unit_id,
                target_coord = bestPath.TargetCoord,
            };
        }

        return new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = unit.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(basicAttackSkillId),
            skill_id = basicAttackSkillId,
            target_unit_id = bestTarget.unit_id,
            target_coord = bestTarget.GetAnchorCoord(),
        };
    }

    private BattleStatusTickResult ApplyForcedWeaponConfusionActivationDamage(
        BattleUnitState unit,
        BattleEventBatch batch
    )
    {
        BattleStatusEffectState status = ResolveForcedWeaponConfusionStatus(unit);
        if (
            status == null
            || status.forced_weapon_confusion_activation_damage_trigger_count
                >= status.forced_weapon_confusion_activation_damage_max_triggers
        )
        {
            return BattleStatusTickResult.Empty();
        }

        // Commit the limited trigger before damage/reactions so nested resolution cannot
        // consume the same activation twice.
        status.forced_weapon_confusion_activation_damage_trigger_count++;
        unit.SetStatusEffect(status);
        int rawDamage = 0;
        for (
            int die = 0;
            die < status.forced_weapon_confusion_activation_damage_dice_count;
            die++
        )
        {
            rawDamage += RollStatusTimelineDamageDie(
                status.forced_weapon_confusion_activation_damage_dice_sides
            );
        }
        BattleUnitState source = null;
        _runtime?.GetState()?.TryGetUnitTyped(status.source_unit_id, out source);
        if (rawDamage > 0)
        {
            _runtime?.GetDamageResolver()?.ApplyFrozenStatusSpellDamageToTargetTyped(
                unit,
                rawDamage,
                "psychic",
                false,
                source,
                _runtime?.GetState(),
                BattleDamageOriginKind.EquipmentTriggeredSkill
            );
        }
        _append_changed_unit(batch, unit);
        _append_log(
            batch,
            $"{DisplayName(unit)} 受混乱低语侵扰，承受 {rawDamage} 点心灵伤害。"
        );
        return new BattleStatusTickResult(
            true,
            unit.IsAlive() ? new StringName("") : status.source_unit_id
        );
    }

    private static BattleStatusEffectState ResolveForcedWeaponConfusionStatus(
        BattleUnitState unit
    )
    {
        if (unit == null)
            return null;
        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (
                status?.forced_weapon_confusion == true
                && status.stacks > 0
                && status.duration != 0
            )
            {
                return status;
            }
        }
        return null;
    }

    private static BattleCommand BuildWaitCommand(BattleUnitState unit) => new()
    {
        CommandKind = BattleCommandKind.Wait,
        unit_id = unit?.unit_id ?? new StringName(""),
    };
}
