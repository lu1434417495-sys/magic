using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private bool ProjectDefenseDamageRange(BattleUnitState source, BattleCommand command,
        IReadOnlyList<CombatEffectDefinition> effects, BattlePreview preview)
    {
        effects ??= Array.Empty<CombatEffectDefinition>();
        if (!effects.Any(e => e.EffectKind == BattleEffectKind.Damage)) return false;
        SkillDefinition skill = Runtime.GetSkillDefinitionTyped(command.skill_id);
        var defenseTargets = skill?.CombatProfile?.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain
            ? preview.RandomChainImpactCandidateUnitIdsTyped : preview.TargetUnitIdsTyped;
        bool commandScoped = Runtime.GetDamageResolver().RequiresCommandScopedPreview(source)
            || Runtime.GetDamageResolver().HasImmunityRecoveryPreview(Runtime._state, defenseTargets);
        if (!commandScoped && !BattleEquipmentDefenseCommandPreviewRules.HasRelevantDefense(Runtime._state, defenseTargets)) return false;
        var repeat = effects.FirstOrDefault(e => e.EffectKind is BattleEffectKind.FixedRepeatAttack or BattleEffectKind.RepeatAttackUntilFail);
        int stages = repeat == null ? 1 : BattleRepeatAttackResolver.resolve_repeat_attack_preview_stage_count(source, skill, repeat);
        bool attack = preview.hit_preview != null;
        if (skill?.CombatProfile?.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain)
        {
            // Candidate IDs are alternatives for the next random hop, never a frozen AOE.
            foreach (var id in preview.RandomChainImpactCandidateUnitIdsTyped)
            {
                var next = BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(Runtime._state, source, skill,
                    effects, new[] { id }, Runtime.GetDamageResolver(), Runtime.GetGridService(),
                    BattleDamagePreviewRollMode.Average, 10, stages, attack, ambushPlan: CaptureAmbushPreviewPlan(source, skill));
                var row = next.Units[id];
                if (row.DefenseReduction > 0 || row.CancelledHits > 0 || row.RecoveryHealing > 0
                    || next.Units.Values.Any(r => r.RedirectedHpDamage > 0))
                    preview.AddLogLine($"随机下一跳若选中 {Runtime._state.GetUnit(id)?.display_name ?? id.ToString()}：平均骰情景受伤 {row.DirectHpDamage}、恢复 {row.RecoveryHealing}，结算生命 {row.HpAfter}；后续随机路线将重新判断防守。");
                foreach (var receiver in next.Units.Values.Where(r => r.RedirectedHpDamage > 0))
                    preview.AddLogLine($"{Runtime._state.GetUnit(receiver.UnitId)?.display_name ?? receiver.UnitId.ToString()}：上述下一跳的代伤情景损失 {receiver.RedirectedHpDamage} 生命、恢复 {receiver.RecoveryHealing}，结算生命 {receiver.HpAfter}。");
            }
            // Candidate notes do not replace the command's original damage range.
            return false;
        }
        var minimum = BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(Runtime._state, source, skill, effects,
            preview.TargetUnitIdsTyped, Runtime.GetDamageResolver(), Runtime.GetGridService(),
            BattleDamagePreviewRollMode.Minimum, 20, stages, attack, ambushPlan: CaptureAmbushPreviewPlan(source, skill));
        var maximum = BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(Runtime._state, source, skill, effects,
            preview.TargetUnitIdsTyped, Runtime.GetDamageResolver(), Runtime.GetGridService(),
            BattleDamagePreviewRollMode.Maximum, 1, stages, attack, ambushPlan: CaptureAmbushPreviewPlan(source, skill));
        bool changesDamage = minimum.Units.Values.Concat(maximum.Units.Values).Any(row =>
            row.DefenseReduction > 0 || row.CancelledHits > 0 || row.RedirectedHpDamage > 0 || row.RecoveryHealing > 0);
        if (!changesDamage && !commandScoped) return false;
        preview.SetDamagePreview(new BattleSkillDamagePreview(true,
            Math.Min(minimum.DirectTargetHpDamage, maximum.DirectTargetHpDamage),
            Math.Max(minimum.DirectTargetHpDamage, maximum.DirectTargetHpDamage), Array.Empty<BattleDamageEffectRange>()));
        foreach (var pair in maximum.Units)
        {
            var high = pair.Value;
            var low = minimum.Units[pair.Key];
            if (high.RedirectedHpDamage == 0 && low.RedirectedHpDamage == 0 && high.DefenseReduction == 0
                && low.DefenseReduction == 0 && high.CancelledHits == 0 && low.CancelledHits == 0
                && high.RecoveryHealing == 0 && low.RecoveryHealing == 0) continue;
            string name = Runtime._state.GetUnit(pair.Key)?.display_name ?? pair.Key.ToString();
            if (high.CancelledHits > 0 || low.CancelledHits > 0) preview.AddLogLine($"{name}：掩护可取消下一次命中。");
            if (high.DefenseReduction > 0 || low.DefenseReduction > 0)
                preview.AddLogLine($"{name}：本次主伤害防守减少 {Math.Min(low.DefenseReduction, high.DefenseReduction)}—{Math.Max(low.DefenseReduction, high.DefenseReduction)}。");
            if (high.RecoveryHealing > 0 || low.RecoveryHealing > 0)
                preview.AddLogLine($"{name}：伤害后恢复 {Math.Min(low.RecoveryHealing, high.RecoveryHealing)}—{Math.Max(low.RecoveryHealing, high.RecoveryHealing)} 生命；低伤害情景结算生命 {low.HpAfter}，高伤害情景结算生命 {high.HpAfter}。");
            if (high.RedirectedHpDamage > 0 || low.RedirectedHpDamage > 0)
                preview.AddLogLine($"{name}：代伤可能损失 {Math.Min(low.RedirectedHpDamage, high.RedirectedHpDamage)}—{Math.Max(low.RedirectedHpDamage, high.RedirectedHpDamage)} 生命；低伤害情景结算生命 {low.HpAfter}，高伤害情景结算生命 {high.HpAfter}{(Math.Min(low.HpAfter, high.HpAfter) <= 0 ? "，存在倒下风险" : "")}。");
        }
        return true;
    }
}
