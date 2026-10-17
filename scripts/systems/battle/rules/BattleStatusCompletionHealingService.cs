using System;
using Godot;

internal enum BattleStatusCompletionReason
{
    NaturalExpiry = 0,
    SuccessfulBattleExit,
}

internal readonly record struct BattleStatusCompletionHealingResult(
    bool Completed,
    int RolledHealing,
    int AppliedHealing,
    string ActivationKey
)
{
    internal static BattleStatusCompletionHealingResult None => new(false, 0, 0, "");
}

/// <summary>
/// Owns the once-only completion transaction for timed statuses that heal when they finish.
/// The status carries its exact activation token and absolute due TU, so save/detached state
/// does not restart the timer and timeline expiry cannot race a successful battle writeback.
/// </summary>
internal sealed class BattleStatusCompletionHealingService
{
    private BattleDamageResolver _damageResolver;
    private long _nextActivationSequence = 1;

    internal void Setup(BattleDamageResolver damageResolver)
    {
        _damageResolver = damageResolver;
    }

    internal void EndBattle()
    {
        _nextActivationSequence = 1;
    }

    internal bool TryArmFromAppliedStatus(
        BattleStatusEffectState status,
        BattleUnitState targetUnit,
        DamageResolutionContext context
    )
    {
        if (
            status == null
            || targetUnit == null
            || context?.BattleState == null
            || !HasCompletionHealing(status)
            || status.duration <= 0
        )
        {
            return false;
        }

        BattleState battleState = context.BattleState;
        int currentTu = Math.Max(battleState.timeline?.current_tu ?? 0, 0);
        BattleEffectOrigin origin = context.DamageApplicationHookOrigin;
        StringName stableSourceInstance = origin?.InstanceId ?? new StringName("");
        if (stableSourceInstance == "")
            stableSourceInstance = origin?.OriginKind ?? new StringName("status_effect");
        if (context.IsPreview)
        {
            StringName previewSource = new StringName(
                $"preview:{stableSourceInstance}:{targetUnit.unit_id}:{status.status_id}"
            );
            return Arm(
                status,
                battleState.battle_id,
                previewSource,
                activationSequence: 1,
                currentTu
            );
        }
        long activationSequence = AllocateActivationSequence(
            battleState,
            battleState.battle_id,
            stableSourceInstance
        );
        return Arm(
            status,
            battleState.battle_id,
            stableSourceInstance,
            activationSequence,
            currentTu
        );
    }

    private long AllocateActivationSequence(
        BattleState battleState,
        StringName battleId,
        StringName sourceInstanceId
    )
    {
        while (true)
        {
            long candidate = checked(_nextActivationSequence++);
            string activationKey = BuildActivationKey(
                battleId,
                sourceInstanceId,
                candidate
            );
            bool alreadyUsed = false;
            foreach (BattleUnitState unit in battleState.UnitIndex.Values)
            {
                foreach (BattleStatusEffectState existing in unit.GetStatusEffectsTyped())
                {
                    if (existing?.completion_activation_key == activationKey)
                    {
                        alreadyUsed = true;
                        break;
                    }
                }
                if (alreadyUsed)
                    break;
            }
            if (!alreadyUsed)
                return candidate;
        }
    }

    internal static bool Arm(
        BattleStatusEffectState status,
        StringName battleId,
        StringName sourceInstanceId,
        long activationSequence,
        int currentTu
    )
    {
        if (
            status == null
            || !HasCompletionHealing(status)
            || status.duration <= 0
            || activationSequence <= 0
        )
        {
            return false;
        }

        status.completion_activation_key = BuildActivationKey(
            battleId,
            sourceInstanceId,
            activationSequence
        );
        status.completion_due_tu = checked(Math.Max(currentTu, 0) + status.duration);
        status.completion_claimed = false;

        // A completion-bearing status becomes an independent battle-local activation.
        // Later source refresh/unequip must not erase or rewrite it.
        status.remove_on_source_deactivated = false;
        status.source_provenance_unit_id = "";
        status.source_provenance_source_kind = "";
        status.source_provenance_effective_key = "";
        status.source_provenance_binding_id = "";
        status.source_provenance_action_id = "";
        return true;
    }

    private static string BuildActivationKey(
        StringName battleId,
        StringName sourceInstanceId,
        long activationSequence
    )
    {
        string battleToken = ProgressionDataUtils.to_string_name(battleId).ToString();
        string sourceToken = ProgressionDataUtils.to_string_name(sourceInstanceId).ToString();
        if (string.IsNullOrEmpty(battleToken))
            battleToken = "battle";
        if (string.IsNullOrEmpty(sourceToken))
            sourceToken = "status_effect";
        return $"{battleToken}|{sourceToken}|{activationSequence}";
    }

    internal BattleStatusCompletionHealingResult CompleteIfDue(
        BattleUnitState unit,
        BattleStatusEffectState status,
        int currentTu,
        BattleEventBatch batch
    )
    {
        if (status == null || status.completion_due_tu < 0 || currentTu < status.completion_due_tu)
            return BattleStatusCompletionHealingResult.None;
        return Complete(unit, status, BattleStatusCompletionReason.NaturalExpiry, batch);
    }

    internal BattleStatusCompletionHealingResult CompleteForSuccessfulBattleExit(
        BattleUnitState unit,
        BattleStatusEffectState status
    ) => Complete(unit, status, BattleStatusCompletionReason.SuccessfulBattleExit, null);

    internal bool CancelForDeath(BattleUnitState unit)
    {
        if (unit == null || unit.IsAlive())
            return false;
        bool changed = false;
        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (!HasCompletionHealing(status))
                continue;
            status.completion_claimed = true;
            unit.EraseStatusEffect(status.status_id);
            changed = true;
        }
        return changed;
    }

    private BattleStatusCompletionHealingResult Complete(
        BattleUnitState unit,
        BattleStatusEffectState status,
        BattleStatusCompletionReason reason,
        BattleEventBatch batch
    )
    {
        if (
            unit == null
            || status == null
            || !HasCompletionHealing(status)
            || string.IsNullOrWhiteSpace(status.completion_activation_key)
            || status.completion_due_tu < 0
            || status.completion_claimed
            || unit.GetStatusEffect(status.status_id) != status
        )
        {
            return BattleStatusCompletionHealingResult.None;
        }

        // Claim before any observable mutation. All remaining operations are local and cannot
        // fail, and erasing the status closes the transaction for same-TU exit processing.
        status.completion_claimed = true;
        unit.SetStatusEffect(status);
        string activationKey = status.completion_activation_key;
        int rolledHealing = 0;
        int appliedHealing = 0;
        if (unit.IsAlive())
        {
            rolledHealing = RollHealing(status);
            appliedHealing = _damageResolver?.ApplyStatusCompletionHealing(unit, rolledHealing) ?? 0;
        }
        unit.EraseStatusEffect(status.status_id);

        batch?.AddChangedUnitId(unit.unit_id);
        if (unit.IsAlive() && appliedHealing > 0)
        {
            string timing = reason == BattleStatusCompletionReason.NaturalExpiry
                ? "状态结束"
                : "战斗结束";
            batch?.AddLogLine($"{unit.display_name} 在{timing}时恢复 {appliedHealing} 点生命。");
        }
        return new BattleStatusCompletionHealingResult(
            true,
            rolledHealing,
            appliedHealing,
            activationKey
        );
    }

    private int RollHealing(BattleStatusEffectState status)
    {
        long total = Math.Max(status.completion_heal_flat_bonus, 0);
        for (int index = 0; index < status.completion_heal_dice_count; index++)
        {
            int roll = _damageResolver?._roll_damage_die(status.completion_heal_dice_sides)
                ?? TrueRandomSeedService.RandiRange(1, status.completion_heal_dice_sides);
            total += Math.Clamp(roll, 1, status.completion_heal_dice_sides);
        }
        return (int)Math.Min(total, int.MaxValue);
    }

    internal static bool HasCompletionHealing(BattleStatusEffectState status) =>
        status != null
        && status.completion_heal_dice_count > 0
        && status.completion_heal_dice_sides > 0
        && status.completion_heal_flat_bonus >= 0;
}
