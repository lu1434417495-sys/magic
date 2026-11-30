#nullable enable
using System;
using Godot;

internal readonly record struct BattlePracticeStaggerResult(
    int ImmediateDamage,
    int DeferredDamage
);

/// <summary>
/// Canonical practice damage rules shared by live execution and detached preview.
/// The caller owns damage ordering; these helpers only mutate the supplied unit state.
/// </summary>
internal static class BattlePracticeDamageRules
{
    private const int SpikeThresholdPercent = 15;
    private const int StaggerPercent = 35;
    private const int FirstStaggerTickDelayTu = 50;
    private const int DyingSparkThresholdPercent = 25;
    private const int DyingSparkRecoveryPercent = 30;
    private const int DyingSparkTimelineAdvanceTu = 35;

    internal static bool IsDirectDamageOrigin(BattleDamageOriginKind origin) =>
        origin is BattleDamageOriginKind.MainDirectEffect
            or BattleDamageOriginKind.EquipmentBonus
            or BattleDamageOriginKind.EquipmentDirectReaction
            or BattleDamageOriginKind.EquipmentTriggeredSkill;

    /// <summary>
    /// 海纳缓伤：超过 15% 最大生命的单次直接伤害将 35% 延后到缓伤池。
    /// Timeline、terrain、reflection、self damage 与 equipment aura 均 fail closed。
    /// </summary>
    internal static BattlePracticeStaggerResult InterceptIncomingSpikeDamage(
        BattleUnitState defender,
        int incomingDirectDamage,
        int currentTu,
        BattleDamageOriginKind origin
    )
    {
        int normalizedDamage = Math.Max(incomingDirectDamage, 0);
        if (
            defender == null
            || normalizedDamage <= 0
            || !IsDirectDamageOrigin(origin)
            || !defender.PracticeState.HasAffix(PracticeAffixKind.StaggerPool)
        )
        {
            return new BattlePracticeStaggerResult(normalizedDamage, 0);
        }

        int hpMax = Math.Max(
            defender.attribute_snapshot?.GetValue(
                AttributeService.ToStringName(AttributeIdKind.HpMax)
            ) ?? 1,
            1
        );
        if ((long)normalizedDamage * 100 <= (long)hpMax * SpikeThresholdPercent)
            return new BattlePracticeStaggerResult(normalizedDamage, 0);

        int deferredDamage = (int)((long)normalizedDamage * StaggerPercent / 100);
        if (deferredDamage <= 0)
            return new BattlePracticeStaggerResult(normalizedDamage, 0);

        ref BattlePracticeMutableValues values = ref defender.PracticeState.Values;
        values.StaggeredDamagePool = SaturatingAdd(
            values.StaggeredDamagePool,
            deferredDamage
        );
        if (values.NextStaggerTickAtTu <= currentTu)
        {
            values.NextStaggerTickAtTu = SaturatingAdd(
                Math.Max(currentTu, 0),
                FirstStaggerTickDelayTu
            );
        }

        return new BattlePracticeStaggerResult(
            normalizedDamage - deferredDamage,
            deferredDamage
        );
    }

    /// <summary>
    /// Records real HP loss and resolves the once-per-battle 残烛燃魂 crisis response.
    /// Returns true only when the crisis response newly triggers.
    /// </summary>
    internal static bool ResolveFinalizedIncomingDamage(
        BattleUnitState unit,
        int realHpDamage,
        bool shieldShattered,
        BattleUnitState? sourceUnit,
        BattleDamageOriginKind origin,
        BattleState? battleState
    )
    {
        if (unit == null)
            return false;

        ref BattlePracticeMutableValues values = ref unit.PracticeState.Values;
        RecordRealHpDamageTaken(unit, realHpDamage);

        if (
            !unit.IsAlive()
            || values.DyingSparkTriggered
            || !unit.PracticeState.HasAffix(PracticeAffixKind.DyingSpark)
        )
        {
            return false;
        }

        int hpMax = Math.Max(
            unit.attribute_snapshot?.GetValue(
                AttributeService.ToStringName(AttributeIdKind.HpMax)
            ) ?? 1,
            1
        );
        bool lowHp =
            (long)Math.Max(unit.GetCurrentHp(), 0) * 100
            <= (long)hpMax * DyingSparkThresholdPercent;
        bool hostileDirectShieldShatter =
            shieldShattered
            && IsDirectDamageOrigin(origin)
            && sourceUnit != null
            && BattleTargetTeamRules.IsUnitValidForFilter(sourceUnit, unit, "enemy");
        if (!lowHp && !hostileDirectShieldShatter)
            return false;

        values.DyingSparkTriggered = true;
        int mpMax = Math.Max(
            unit.attribute_snapshot?.GetValue(
                AttributeService.ToStringName(AttributeIdKind.MpMax)
            ) ?? 0,
            0
        );
        int auraMax = Math.Max(
            unit.attribute_snapshot?.GetValue(
                AttributeService.ToStringName(AttributeIdKind.AuraMax)
            ) ?? 0,
            0
        );
        if (mpMax > 0 && !unit.PracticeState.HasAffix(PracticeAffixKind.VoidCataclysm))
        {
            unit.SetCurrentMp(Math.Min(
                mpMax,
                SaturatingAdd(
                    Math.Max(unit.GetCurrentMp(), 0),
                    (int)((long)mpMax * DyingSparkRecoveryPercent / 100)
                )
            ));
        }
        if (auraMax > 0)
        {
            unit.SetCurrentAura(Math.Min(
                auraMax,
                SaturatingAdd(
                    Math.Max(unit.GetCurrentAura(), 0),
                    (int)((long)auraMax * DyingSparkRecoveryPercent / 100)
                )
            ));
        }

        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        AdvanceTimeline(unit, battleState, DyingSparkTimelineAdvanceTu);
        return true;
    }

    internal static void RecordRealHpDamageTaken(BattleUnitState unit, int realHpDamage)
    {
        if (
            unit == null
            || realHpDamage <= 0
            || !unit.PracticeState.IsInitialized
        )
            return;
        ref BattlePracticeMutableValues values = ref unit.PracticeState.Values;
        values.RealHpDamageTaken = SaturatingAdd(
            values.RealHpDamageTaken,
            realHpDamage
        );
    }

    private static void AdvanceTimeline(
        BattleUnitState unit,
        BattleState? battleState,
        int advanceTu
    )
    {
        if (unit == null || advanceTu <= 0)
            return;
        int threshold = Math.Max(unit.GetActionThresholdTyped(), 1);
        bool becameReady = unit.AdvanceActionClockTyped(advanceTu, threshold);
        if (
            becameReady
            && battleState?.timeline != null
            && battleState.TryResolveUnitReadOnly(unit.unit_id, out BattleUnitState owner)
            && ReferenceEquals(unit, owner)
            && !battleState.timeline.ready_unit_ids.Contains(unit.unit_id)
        )
        {
            battleState.timeline.ready_unit_ids.Add(unit.unit_id);
        }
    }

    internal static int SaturatingAdd(int left, int right) =>
        right > 0 && left > int.MaxValue - right
            ? int.MaxValue
            : left + right;
}
