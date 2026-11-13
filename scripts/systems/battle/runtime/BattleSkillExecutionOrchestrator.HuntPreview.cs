using System;
using System.Linq;

internal sealed partial class BattleSkillExecutionOrchestrator
{
    private void ProjectHuntCaptureExpectedDamage(BattleUnitState actor, BattleCommand command,
        SkillDefinition skill, System.Collections.Generic.IReadOnlyList<CombatEffectDefinition> effects, BattlePreview preview)
    {
        if (actor.EquipmentTemporalState.HuntPreviewQuote == null || effects == null || preview.hit_preview == null) return;
        var repeat = effects.FirstOrDefault(e => e.EffectKind is BattleEffectKind.FixedRepeatAttack or BattleEffectKind.RepeatAttackUntilFail);
        int stages = repeat == null ? 1 : BattleRepeatAttackResolver.resolve_repeat_attack_preview_stage_count(actor, skill, repeat);
        var capture = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(Runtime._state, actor, skill, effects,
            preview.TargetUnitIdsTyped, Runtime.GetDamageResolver(), Runtime.GetGridService(), stages, true,
            hitProbabilities: preview.hit_preview);
        var ordinaryActor = actor.DuplicateForPreview();
        ordinaryActor.EquipmentTemporalState.HuntPreviewQuote = null;
        var ordinaryCommand = command.Clone();
        ordinaryCommand.HuntCaptureMode = EquipmentHuntCaptureMode.None;
        ordinaryCommand.HuntCaptureQuote = null;
        var ordinaryPreview = new BattlePreview();
        using var ordinaryScope = new BattleDetachedUnitPreviewScope(ordinaryActor);
        _skillPreviewService._preview_skill_command(ordinaryScope, ordinaryCommand, ordinaryPreview);
        var ordinary = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(Runtime._state, ordinaryActor, skill, effects,
            preview.TargetUnitIdsTyped, Runtime.GetDamageResolver(), Runtime.GetGridService(), stages, true,
            hitProbabilities: ordinaryPreview.hit_preview);
        preview.HuntCaptureExpectedTotalDamage = capture.DirectTargetHpDamage;
        preview.HuntCaptureExpectedAdditionalDamage = Math.Max(capture.DirectTargetHpDamage - ordinary.DirectTargetHpDamage, 0);
        preview.AddLogLine("收网仅限首个原始武器阶段；落空、取消或拦截不后移。支付后本根不产生缉捕进度。");
    }
}
