using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private void ProjectRitualAttackPreview(BattleUnitState actor, BattleCommand command,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, BattlePreview preview)
    {
        if (preview?.allowed != true || skill == null
            || actor?.SummonState?.IsSummoned != true || preview.hit_preview == null) return;
        var rows = new List<BattleEquipmentRitualTargetPreview>();
        int commandMinimum = 0, commandMaximum = 0;
        foreach (var id in preview.TargetUnitIdsTyped)
        {
            var target = RtState()?.GetUnit(id);
            var rider = BattleEquipmentRitualAttackPreviewRules.Capture(RtState(), actor, target,
                RtState()?.timeline?.current_tu ?? 0, skill.SkillId);
            if (rider.Preparation == null && rider.OnHitStatus == null) continue;
            var average = ResolveRitualPreviewSequence(actor, target, skill, effects, rider, BattleDamagePreviewRollMode.Average);
            var minimum = rider.Preparation == null ? default : ResolveRitualPreviewSequence(actor, target, skill, effects, rider, BattleDamagePreviewRollMode.Minimum);
            var maximum = rider.Preparation == null ? default : ResolveRitualPreviewSequence(actor, target, skill, effects, rider, BattleDamagePreviewRollMode.Maximum);
            commandMinimum += Math.Min(minimum.TotalDamage, maximum.TotalDamage);
            commandMaximum += Math.Max(minimum.TotalDamage, maximum.TotalDamage);
            rows.Add(new(id, average.Damage, Math.Min(minimum.Damage, maximum.Damage), Math.Max(minimum.Damage, maximum.Damage),
                rider.OnHitStatus?.StatusId ?? new StringName(""), rider.OnHitStatus?.DurationTu ?? 0, average.StatusProbability));
            if (rider.Preparation != null)
                preview.AddLogLine($"触须准备：本次命中后额外造成 {Math.Min(minimum.Damage, maximum.Damage)}—{Math.Max(minimum.Damage, maximum.Damage)} 生命伤害；合法出手即消耗准备。");
            if (rider.OnHitStatus != null)
                preview.AddLogLine($"触须命中追加：{rider.OnHitStatus.StatusId} {rider.OnHitStatus.DurationTu} TU，命中后生效概率 {average.StatusProbability / 100.0:0.##}%。");
        }
        preview.RitualAttackPreview = new() { Targets = rows.AsReadOnly() };
        if (rows.Any(row => row.PreparationMaximumHpDamage > 0) && preview.DamagePreviewTyped is { } damage)
            preview.SetDamagePreview(damage with
            {
                MinDamage = commandMinimum,
                MaxDamage = commandMaximum,
            });
    }

    private (int Damage, int StatusProbability, int TotalDamage) ResolveRitualPreviewSequence(BattleUnitState actor,
        BattleUnitState target, SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects,
        BattleEquipmentRitualAttackEffects riders, BattleDamagePreviewRollMode mode)
    {
        var working = BattleDamagePreviewWorkingSet.CreateDetached(actor, target, RtState());
        if (working == null) return default;
        var source = working.SourcePreview;
        var victim = working.TargetPreview;
        var delivery = BattleAttackDeliveryRules.Resolve(skill, effects, source);
        if (delivery == BattleAttackDeliveryKind.Unknown) delivery = BattleAttackDeliveryKind.NonWeapon;
        var action = new BattleAttackActionContext(new BattleAttackActionId(1), 1,
            BattleEffectOrigin.PlayerCommand(), delivery, working.RootDamageState);
        var context = DamageResolutionContext.ForSkill(skill.SkillId).WithBattleState(working.BattleState)
            .WithAttackAction(action).WithAttackCheck().WithDetachedPreviewMode()
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
        var resolver = Runtime.GetDamageResolver();
        if (!resolver.TryResolveIncomingAttackSpatialReactionPreview(working, skill, effects, context)) return default;
        using var defense = BattleEquipmentDefenseEventRules.Begin(action, working.BattleState, source,
            new[] { victim }, Runtime.GetGridService());
        if (BattleEquipmentDefenseEventRules.TryCancelHit(working.BattleState, Runtime.GetGridService(), source,
            victim, action, BattleDamageOriginKind.MainDirectEffect)) return default;
        int primaryDamage = 0;
        foreach (var effect in effects ?? Array.Empty<CombatEffectDefinition>())
            if (effect?.EffectKind == BattleEffectKind.Damage)
                primaryDamage += resolver.PreviewDamageEffectOnWorkingSetTyped(working, effect, context, mode,
                    BattleDamagePreviewSaveMode.Expected)?.HpDamage ?? 0;
        int damage = 0;
        if (riders.Preparation != null)
            damage = resolver.PreviewDamageEffectOnWorkingSetTyped(working, riders.Preparation,
                DamageResolutionContext.ForSkill(skill.SkillId).WithBattleState(working.BattleState)
                    .WithAttackAction(action).WithDetachedPreviewMode().WithDamageOriginKind(BattleDamageOriginKind.EquipmentBonus), mode,
                BattleDamagePreviewSaveMode.Expected)?.HpDamage ?? 0;
        int StatusProbability(BattleUnitState branchSource, BattleUnitState branchTarget, BattleState branchState)
        {
            if (riders.OnHitStatus == null || branchSource?.IsAlive() != true || branchTarget?.IsAlive() != true) return 0;
            var save = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(branchSource, branchTarget, riders.OnHitStatus,
                resolver.AttachEquipmentSaveModifierPorts(BattleSaveContext.ForSkill(skill.SkillId), branchState,
                    isPreview: true, origin: BattleDamageOriginKind.EquipmentBonus));
            return save.Immune || !save.HasSave ? 0 : 10000 - save.SuccessProbabilityBasisPoints;
        }
        long probability = working.HasContinuationState
            ? working.ContinuationBranches.Sum(branch => (long)branch.ProbabilityBasisPoints
                * StatusProbability(branch.SourceUnit, branch.TargetUnit, branch.BattleState)) / 10000L
            : StatusProbability(working.SourcePreview, working.TargetPreview, working.BattleState);
        return (damage, (int)Math.Clamp(probability, 0, 10000), primaryDamage + damage);
    }
}
