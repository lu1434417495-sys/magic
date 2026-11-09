using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentStealthRules
{
    internal static IEnumerable<BattleEquipmentStealthSource> ActiveSources(BattleUnitState unit) =>
        unit?.IsAlive() == true ? unit.EquipmentStealthState.Sources.Where(s =>
            s.Profile.RequiredStatusId == "" || unit.HasStatusEffect(s.Profile.RequiredStatusId))
            : Array.Empty<BattleEquipmentStealthSource>();

    internal static IEnumerable<BattleEquipmentStealthSource> ForSkill(BattleUnitState unit, StringName skillId) =>
        ActiveSources(unit).Where(s => s.Profile.SkillId != "" && s.Profile.SkillId == skillId);

    internal static bool OpportunityImmune(BattleUnitState unit) => ActiveSources(unit).Any(s => s.Profile.OpportunityAttackImmunity);
    internal static bool IgnoreUnitObstacles(BattleUnitState unit) => ActiveSources(unit).Any(s => s.Profile.IgnoreUnitObstacles);
    internal static bool PreserveConcealment(BattleUnitState unit, StringName skillId) => ForSkill(unit, skillId).Any(s => s.Profile.PreserveConcealment);
    internal static bool OrdinaryExecution(BattleUnitState unit, StringName skillId) => ForSkill(unit, skillId).Any(s => s.Profile.OrdinaryExecution);
    internal static bool RequiresObservedLanding(BattleUnitState unit, StringName skillId) => ForSkill(unit, skillId).Any(s => s.Profile.RequireObservedLanding);
    internal static int RearAttackBonus(BattleUnitReadView actor, BattleUnitReadView target) =>
        BattleFacingRules.GetAttackSide(actor, target) == BattleAttackSide.Rear
            ? ActiveSources(actor.UnsafeUnitForReadOnlyRules).Select(s => s.Profile.RearAttackBonus).DefaultIfEmpty(0).Max() : 0;

    internal static int ApCost(BattleUnitState unit, StringName skillId, int original) =>
        ForSkill(unit, skillId).Where(s => s.Profile.ApCostOverride >= 0)
            .Select(s => s.Profile.ApCostOverride).DefaultIfEmpty(original).Min();

    internal static string GetBlockReason(BattleState state, BattleGridService grid, BattleUnitState actor,
        StringName skillId, BattleUnitState target = null)
    {
        foreach (var source in ForSkill(actor, skillId))
        {
            var p = source.Profile;
            if (state != null && (state.active_unit_id != actor.unit_id || state.PhaseKind != BattlePhaseKind.UnitActing || actor.GetCurrentAp() <= 0))
                return "只能在自己的正常行动可操作阶段使用。";
            if (p.OncePerAcceptedAction && actor.EquipmentStealthState.UsedActionGroups.Contains(p.UsageGroupId.ToString()))
                return "本次行动已经使用过此能力。";
            if (p.BlockWhileEffectActive && BattleConcealmentRules.IsInvisible(actor)
                && actor.EquipmentStealthState.EffectGroups.TryGetValue(p.EffectGroupId, out string key)
                && actor.ConcealmentState.Invisible?.SourceKey == key)
                return "当前影遁尚未结束。";
            if (p.BlockWhileEffectActive && p.Operation == EquipmentStealthOperationKind.SeeInvisible
                && actor.ConcealmentState.ObservationSenses.Any(sense => sense.SourceKey == source.Key
                    && sense.ExpiresAtTu > BattleObservationRules.Now(state)))
                return "当前观察感知尚未结束。";
            if (p.Operation == EquipmentStealthOperationKind.Hide && grid != null
                && !BattleObservationRules.HasEnvironmentalConcealment(state, grid, actor))
                return "需要暗光、黑暗、浓烟或完整遮蔽才能隐匿。";
            if (p.Operation is EquipmentStealthOperationKind.Hide or EquipmentStealthOperationKind.SmokeHide
                && actor.ConcealmentState.HideAttemptActionSerial == actor.ConcealmentState.AcceptedActionSerial)
                return "本次行动已经尝试过隐匿。";
            if (p.Operation == EquipmentStealthOperationKind.SmokeHide
                && state?.GetCell(actor.GetAnchorCoord())?.passable != true)
                return "当前地格无法铺设沙幕。";
            if (target != null && p.RequireUnawareTarget
                && BattleObservationRules.ResolveForFaction(state, grid, target.faction_id, actor).Kind != BattleObservationKind.Unknown)
                return "目标已经察觉你的存在。";
            if (target != null && p.TargetHpPercentExclusive > 0
                && (long)target.GetCurrentHp() * 100 >= (long)Math.Max(target.attribute_snapshot?.GetValue("hp_max") ?? 1, 1) * p.TargetHpPercentExclusive)
                return "目标当前生命未低于所需比例。";
        }
        return "";
    }
}
