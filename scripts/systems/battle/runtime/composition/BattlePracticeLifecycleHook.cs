#nullable enable
using System;
using Godot;

internal sealed class BattlePracticeLifecycleHook : IBattleLifecycleHook
{
    public int Order => 200;

    public void OnBattleInitialized(BattleRuntimeModule runtime, BattleState state)
    {
        if (state == null) return;
        foreach (BattleUnitState unit in state.UnitIndex.Values)
        {
            if (!unit.PracticeState.IsInitialized)
                continue;
            BattleMeditationRecoveryRules.Initialize(unit, state.timeline?.current_tu ?? 0);
            BattlePracticeAffixRules.RefreshManaWaterline(unit);
            if (state.enemy_unit_ids.Contains(unit.unit_id)
                && runtime.GetSkillDefinitionTyped(BattlePracticeAffixRules.AuraActivationSkillId) != null
                && unit.HasCombatResourceUnlocked(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura))
                && BattlePracticeAffixRules.GetAuraMax(unit) > 0)
            {
                unit.AddKnownActiveSkill(BattlePracticeAffixRules.AuraActivationSkillId);
                unit.SetKnownSkillLevelTyped(BattlePracticeAffixRules.AuraActivationSkillId, 1);
            }
        }
    }

    public void OnReconcile(BattleRuntimeModule runtime, BattleState state, BattleEventBatch batch)
    {
        if (state == null) return;
        int nowTu = state.timeline?.current_tu ?? 0;
        foreach (BattleUnitState unit in state.UnitIndex.Values)
        {
            if (unit != null)
                ReconcileUnitState(unit, nowTu, batch);
        }
    }

    public void OnActivationStartedAfterReconcile(BattleRuntimeModule runtime, BattleState state, BattleUnitState unit)
    {
        if (unit == null || !unit.PracticeState.IsInitialized) return;
        unit.PracticeState.Values.MovedThisTurn = false;
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
    }

    public void OnPositionCommitted(BattleRuntimeModule runtime, BattleState state, BattleUnitState unit,
        BattleConcealmentService.PositionObservationRefresh? positionRefresh)
    {
        if (unit == null || !unit.PracticeState.IsInitialized) return;
        ref BattlePracticeMutableValues v = ref unit.PracticeState.Values;
        v.MovedThisTurn = true;
        if (v.StationaryStacks > 0)
            v.StationaryStacks--; // af_immovable_peak: 移动后山岳沉势平滑回落 1 层而非清零
        if (unit.PracticeState.IsAuraOffenseActive && unit.PracticeState.HasAffix(PracticeAffixKind.MomentumDeflect))
            v.MomentumDeflectStacks = Math.Min(3, v.MomentumDeflectStacks + 1); // af_momentum_deflect: 移动积蓄卸劲层
    }

    public void OnActivationEnded(BattleRuntimeModule runtime, BattleState state, BattleUnitState unit)
    {
        if (unit == null || !unit.IsAlive()) return;
        ref BattlePracticeMutableValues v = ref unit.PracticeState.Values;
        if (!v.MovedThisTurn)
        {
            if (unit.PracticeState.HasAffix(PracticeAffixKind.ImmovablePeak))
                v.StationaryStacks = Math.Min(3, v.StationaryStacks + 1);
            if (v.MomentumDeflectStacks > 0)
                v.MomentumDeflectStacks--;
        }
    }

    public bool HasActiveTimedAuras(BattleRuntimeModule runtime, BattleState state)
    {
        if (state == null) return false;
        foreach (BattleUnitState unit in state.UnitIndex.Values)
        {
            if (unit.IsAlive() && (unit.PracticeState.Values.AuraActive
                || unit.PracticeState.Values.StaggeredDamagePool > 0
                || BattleMeditationRecoveryRules.HasMissingMp(unit)))
                return true;
        }
        return false;
    }

    public void OnProcessTimedEffects(BattleRuntimeModule runtime, BattleState state, BattleEventBatch batch,
        BattleConcealmentService.PositionObservationRefresh? positionRefresh = null)
    {
        if (state == null) return;
        int nowTu = state.timeline?.current_tu ?? 0;
        foreach (BattleUnitState unit in state.UnitIndex.Values)
        {
            if (unit == null || !unit.IsAlive()) continue;
            ReconcileUnitState(unit, nowTu, batch);
            ProcessAuraUpkeepTicks(unit, nowTu, batch);
            ProcessStaggerPoolTicks(unit, nowTu, batch);
            if (unit.IsAlive() && BattleMeditationRecoveryRules.ApplyDueRecovery(unit, nowTu))
                batch?.AddChangedUnitId(unit.unit_id);
            if (!unit.IsAlive())
            {
                runtime.HandleUnitDefeatedByRuntimeEffect(unit, null, batch,
                    $"{unit.display_name} 因缓伤倒下。", new BattleDefeatHandlingOptions(collectLoot: true));
            }
        }
    }

    public void OnRootSettled(
        BattleRuntimeModule runtime,
        BattleRootDamageCommandState root,
        BattleEventBatch batch
    )
    {
        BattleState? state = runtime.GetState();
        if (state == null || root == null) return;
        foreach (BattleUnitState unit in state.UnitIndex.Values)
            unit.PracticeState.ClearRootTriggers();
    }

    public void OnBattleEnding(BattleRuntimeModule runtime, BattleState state)
    {
        if (state == null) return;
        foreach (BattleUnitState unit in state.UnitIndex.Values)
        {
            if (unit == null || !unit.IsAlive()) continue;
            int stagger = unit.PracticeState.Values.StaggeredDamagePool;
            if (stagger > 0)
            {
                unit.ApplyHpDamage(Math.Min(Math.Max(unit.GetCurrentHp() - 1, 0), stagger));
                unit.PracticeState.Values.StaggeredDamagePool = 0;
            }
        }
    }

    internal static void ReconcileUnitState(BattleUnitState unit, int nowTu, BattleEventBatch? batch)
    {
        if (!unit.PracticeState.IsInitialized)
            return;
        ref BattlePracticeMutableValues v = ref unit.PracticeState.Values;
        if (!unit.IsAlive())
        {
            BattlePracticeAffixRules.CloseAura(unit);
            v.StaggeredDamagePool = 0;
            v.NextStaggerTickAtTu = 0;
            return;
        }

        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        bool hardControlled = BattleStatusSemanticTable.IsHardControlled(unit);

        // af_tide_cleanse: 受深层硬控时自动耗 12% MP_MAX 冲脉降级控制
        if (hardControlled
            && unit.PracticeState.HasAffix(PracticeAffixKind.TideCleanse)
            && unit.PracticeState.IsAffixOffCooldown(PracticeAffixKind.TideCleanse, nowTu))
        {
            int mpMax = Math.Max(unit.attribute_snapshot?.GetValue(AttributeService.ToStringName(AttributeIdKind.MpMax)) ?? 0, 0);
            int cost = Math.Max(1, (int)((long)mpMax * 12 / 100));
            int floor = (int)((long)mpMax * BattlePracticeAffixRules.ManaSafetyFloorPercent / 100);
            if (mpMax > 0 && (long)unit.GetCurrentMp() * 100 >= (long)mpMax * 30 && unit.GetCurrentMp() - cost >= floor)
            {
                unit.SetCurrentMp(unit.GetCurrentMp() - cost);
                unit.PracticeState.StartAffixCooldown(PracticeAffixKind.TideCleanse, nowTu, 300);
                ReduceHardControlDurationsByPercent(unit, 60);
                batch?.AddChangedUnitId(unit.unit_id);
                hardControlled = BattleStatusSemanticTable.IsHardControlled(unit);
            }
        }

        if (!v.AuraActive)
            return;

        if (hardControlled)
        {
            if (unit.PracticeState.HasAffix(PracticeAffixKind.TurtlePulse))
            {
                // af_turtle_pulse: 龟息潜藏不断脉，冻结维持时钟
                if (!v.AuraSuppressedByControl)
                {
                    v.AuraSuppressedByControl = true;
                    v.AuraSuppressedAtTu = nowTu;
                    batch?.AddChangedUnitId(unit.unit_id);
                }
            }
            else
            {
                BreakAura(unit, nowTu, batch);
            }
        }
        else if (v.AuraSuppressedByControl)
        {
            // 硬控解除瞬间零动作恢复激发，顺延下一跳维持时钟
            v.AuraSuppressedByControl = false;
            v.NextAuraUpkeepAtTu = BattlePracticeAffixRules.SaturatingAdd(
                v.NextAuraUpkeepAtTu, Math.Max(0, nowTu - v.AuraSuppressedAtTu));
            v.AuraSuppressedAtTu = 0;
            batch?.AddChangedUnitId(unit.unit_id);
        }
    }

    private static void ProcessAuraUpkeepTicks(BattleUnitState unit, int nowTu, BattleEventBatch? batch)
    {
        ref BattlePracticeMutableValues v = ref unit.PracticeState.Values;
        if (!v.AuraActive || v.AuraSuppressedByControl)
            return;

        while (v.AuraActive && v.NextAuraUpkeepAtTu > 0 && v.NextAuraUpkeepAtTu <= nowTu)
        {
            int baseCost = BattlePracticeAffixRules.ResolveBaseAuraUpkeepCost(unit);
            int heatExtra = 0;
            if (unit.PracticeState.HasAffix(PracticeAffixKind.FurnaceOverdrive))
            {
                v.FurnaceHeatStacks = Math.Min(4, v.FurnaceHeatStacks + 1);
                heatExtra = v.FurnaceHeatStacks * 3;
                if (unit.PracticeState.Header.PrimalAspect == PrimalAspectKind.StarfireCataclysm && v.ManaAboveWaterline)
                    heatExtra /= 2;
            }

            int dueCost = baseCost + heatExtra;
            if (v.AuraUpkeepCredit > 0)
            {
                int offset = Math.Min(v.AuraUpkeepCredit, dueCost);
                dueCost -= offset;
                v.AuraUpkeepCredit -= offset;
            }

            if (!TryPaySingleUpkeepCost(unit, dueCost))
            {
                BreakAura(unit, nowTu, batch);
                break;
            }

            // af_furnace_thaw & 心气相通第二重【神守气脉】：维持跳字顺带净化轻度寒冷/流血
            if (unit.PracticeState.HasAffix(PracticeAffixKind.FurnaceThaw))
                PurgeOneLightDebuff(unit, coldAndSlowPriority: true);
            if (unit.PracticeState.Header.HarmonyResonanceTier >= 2 && v.ManaAboveWaterline)
                PurgeOneLightDebuff(unit, coldAndSlowPriority: false);

            v.NextAuraUpkeepAtTu = BattlePracticeAffixRules.SaturatingAdd(
                v.NextAuraUpkeepAtTu, BattlePracticeAffixRules.AuraUpkeepIntervalTu);
            batch?.AddChangedUnitId(unit.unit_id);
            if (v.NextAuraUpkeepAtTu == int.MaxValue)
                break;
        }
    }

    private static void BreakAura(BattleUnitState unit, int nowTu, BattleEventBatch? batch)
    {
        BattlePracticeAffixRules.CloseAura(unit);
        unit.PracticeState.Values.AuraCooldownUntilTu = BattlePracticeAffixRules.SaturatingAdd(
            nowTu, BattlePracticeAffixRules.BrokenAuraCooldownTu);
        batch?.AddChangedUnitId(unit.unit_id);
        batch?.AddLogLine($"{unit.display_name} 的斗气激发中断。");
    }

    private static bool TryPaySingleUpkeepCost(BattleUnitState unit, int dueAuraCost)
    {
        if (dueAuraCost <= 0) return true;
        ref BattlePracticeMutableValues v = ref unit.PracticeState.Values;
        int currentAura = unit.GetCurrentAura();
        if (currentAura >= dueAuraCost)
        {
            unit.SetCurrentAura(currentAura - dueAuraCost);
            v.RealAuraSpent = BattlePracticeAffixRules.SaturatingAdd(v.RealAuraSpent, dueAuraCost);
            return true;
        }

        // af_stamina_sustain: 2 点富余体力代付 1 点斗气（保留 25% 体力安全底线）
        if (unit.PracticeState.HasAffix(PracticeAffixKind.StaminaSustain))
        {
            int deficit = dueAuraCost - currentAura;
            long staminaNeeded = (long)deficit * 2;
            int staminaMax = Math.Max(unit.attribute_snapshot?.GetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax)) ?? 0, 0);
            int safetyFloor = (int)(((long)staminaMax * BattlePracticeAffixRules.StaminaSafetyFloorPercent + 99) / 100);
            if (unit.GetCurrentStamina() - staminaNeeded >= safetyFloor)
            {
                unit.SetCurrentAura(0);
                unit.SetCurrentStamina(unit.GetCurrentStamina() - (int)staminaNeeded);
                v.RealAuraSpent = BattlePracticeAffixRules.SaturatingAdd(v.RealAuraSpent, currentAura);
                return true;
            }
        }
        return false;
    }

    private static void ProcessStaggerPoolTicks(BattleUnitState unit, int nowTu, BattleEventBatch? batch)
    {
        ref BattlePracticeMutableValues v = ref unit.PracticeState.Values;
        while (unit.IsAlive() && v.StaggeredDamagePool > 0 && v.NextStaggerTickAtTu > 0 && v.NextStaggerTickAtTu <= nowTu)
        {
            int chunk = (int)(((long)v.StaggeredDamagePool + 2) / 3);
            chunk = Math.Min(chunk, v.StaggeredDamagePool);
            v.StaggeredDamagePool -= chunk;
            unit.ApplyHpDamage(chunk);
            v.NextStaggerTickAtTu = BattlePracticeAffixRules.SaturatingAdd(v.NextStaggerTickAtTu, 50);
            batch?.AddChangedUnitId(unit.unit_id);
            if (v.NextStaggerTickAtTu == int.MaxValue)
                break;
        }
    }

    private static void ReduceHardControlDurationsByPercent(BattleUnitState unit, int reducePercent)
    {
        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (status == null || !BattleStatusSemanticTable.IsHardControlStatus(status.status_id))
                continue;
            if (status.duration > 0)
            {
                int shortened = (int)((long)status.duration * (100 - reducePercent) / 100);
                status.duration = Math.Min(status.duration, Math.Max(10, shortened));
                unit.SetStatusEffect(status);
            }
        }
    }

    private static void PurgeOneLightDebuff(BattleUnitState unit, bool coldAndSlowPriority)
    {
        foreach (BattleStatusEffectState status in unit.GetStatusEffectsTyped())
        {
            if (status == null || status.undispellable || !BattleStatusSemanticTable.IsHarmfulStatusEntry(status))
                continue;
            string id = status.status_id.ToString();
            bool match = coldAndSlowPriority
                ? (id.Contains("cold") || id.Contains("slow") || id.Contains("web") || id.Contains("poison"))
                : (id.Contains("bleed") || id.Contains("off_balance"));
            if (match)
            {
                unit.EraseStatusEffect(status.status_id);
                return;
            }
        }
    }

}
