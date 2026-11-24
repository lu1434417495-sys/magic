using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleSkillPreviewService
{
    private void AppendHealingPreview(BattlePreview preview, BattleUnitReadView sourceView, BattleCommand command,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, IReadOnlyList<StringName> targetIds)
    {
        var state = RtState();
        var copies = new BattlePreviewUnitCopies(state);
        var source = copies.Get(sourceView);
        if (!state.IsValid || source == null) return;
        var candidates = targetIds.Select(copies.GetUnit).Where(t => t != null).ToArray();
        var plan = BattleSkillTargetPlanRules.BuildUnitEffectTargetPlan(source, skill, effects, candidates);
        var cast = Runtime.CaptureHealingPreviewCast(source, skill, command);
        var entries = new List<BattleHealingPreviewEntry>();
        foreach (var effect in effects)
        {
            if (effect == null || !plan.TryGetValue(effect, out var targets)) continue;
            foreach (var target in targets)
            {
                int minimum = 0, maximum = 0;
                bool revives = false;
                IReadOnlyList<StringName> removed = Array.Empty<StringName>();
                var protectedIds = new List<StringName>();
                if (effect.EffectKind == BattleEffectKind.Heal)
                {
                    if (effect.HealMaxHpPercent > 0 || effect.HealWillpowerModifierCoefficient > 0)
                        minimum = maximum = BattleHealingRules.ResolveScaledHealing(source, target, effect, cast.FrozenWillpowerModifier);
                    else if (effect.HealToHpPercentFloor > 0)
                        minimum = maximum = BattleCombatEffectTargetRules.ResolveHealToHpPercentFloorAmount(target, effect.HealToHpPercentFloor);
                    else if (effect.HealMissingHpPercent > 0)
                        minimum = maximum = BattleCombatEffectTargetRules.ResolveHealMissingHpPercentAmount(target, effect.HealMissingHpPercent);
                    else
                    {
                        minimum = Math.Max(1, effect.Power + effect.DiceCount + effect.DiceBonus);
                        maximum = Math.Max(minimum, effect.Power + effect.DiceCount * effect.DiceSides + effect.DiceBonus);
                    }
                    minimum = BattleHealingRules.ResolveEffectiveDirectHealing(source, target, minimum, cast.DirectHealBonus());
                    maximum = BattleHealingRules.ResolveEffectiveDirectHealing(source, target, maximum, cast.DirectHealBonus());
                    preview.AddLogLine($"{target.display_name}：预计治疗 {minimum}–{maximum} HP。");
                }
                else if (effect.EffectKind == BattleEffectKind.CleanseHarmful)
                {
                    removed = BattleHealingRules.SelectCleanseStatuses(target, effect);
                    IEnumerable<StringName> considered = effect.CleanseAllowedStatusIds.Count > 0
                        ? effect.CleanseAllowedStatusIds : target.GetSortedStatusEffectIdsTyped();
                    foreach (var id in considered)
                    {
                        var status = target.GetStatusEffect(id);
                        if (!effect.CleanseExactStatusIds && status != null && !BattleStatusSemanticTable.IsCleansableHarmfulStatusEntry(status)) protectedIds.Add(id);
                    }
                    if (removed.Count > 0) preview.AddLogLine($"{target.display_name}：净化 {string.Join("、", removed.Select(BattleStatusSemanticTable.GetDisplayLabel))}。");
                    if (protectedIds.Count > 0) preview.AddLogLine($"{target.display_name}：不可净化状态保留 {string.Join("、", protectedIds.Select(BattleStatusSemanticTable.GetDisplayLabel))}。");
                }
                else if (effect.HealFatalDeadOnly)
                {
                    // Revival eligibility includes canonical roster identity; detached healing
                    // inputs cannot satisfy that check against the live battle state.
                    revives = Runtime.CanRevive(state.GetUnit(target.unit_id));
                    minimum = maximum = revives ? 1 : 0;
                    preview.AddLogLine(revives ? $"{target.display_name}：复起至 1 HP，本次 AP/移动为 0，正常等待下次行动。" : $"{target.display_name}：无法复起。");
                }
                else continue;
                entries.Add(new(target.unit_id, minimum, maximum, revives, removed, protectedIds.AsReadOnly(),
                    revives ? (target.GetActionThresholdTyped() > 0 ? target.GetActionThresholdTyped() : BattleUnitState.DefaultActionThreshold) : 0));
            }
        }
        preview.HealingPreviews = entries.AsReadOnly();
    }
}
