using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentInsightOptions
{
    internal static IReadOnlyList<BattleEquipmentInsightTargetOption> Query(BattleEquipmentAbilityRuntimeService runtime,
        BattleUnitState wearer, SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects)
    {
        if (wearer == null || runtime?.GetBattleState() == null || skill == null) return Array.Empty<BattleEquipmentInsightTargetOption>();
        var cast = BattleEquipmentSpellRules.Capture(runtime, wearer, skill, effects);
        var profile = cast.Sources.Select(s => s.Modifier).FirstOrDefault(m => m.InsightDurationTu > 0);
        if (profile == null || (!cast.IsSpell && !profile.InsightEquipmentSkillIds.Contains(skill.SkillId)))
            return Array.Empty<BattleEquipmentInsightTargetOption>();
        bool hasWill = cast.HostilePrimaryEffects.Any(e => e.SaveAbility == "willpower"
            && (!cast.IsSpell || BattleEquipmentSpellEffectRules.Matches(profile, e)));
        // Equipment informational actions may expose their saving throw through a typed profile.
        if (!hasWill && cast.IsSpell) return Array.Empty<BattleEquipmentInsightTargetOption>();
        var state = runtime.GetBattleState();
        int now = state.timeline?.current_tu ?? 0;
        using var grid = new BattleGridService();
        return state.GetUnitsTyped().Where(t => t.IsAlive() && t.faction_id != wearer.faction_id
                && wearer.EquipmentInsightState.Marks.TryGetValue(t.unit_id, out int expires) && expires > now
                && BattleObservationRules.CanTarget(state, grid, wearer, t))
            .OrderBy(t => t.unit_id.ToString(), StringComparer.Ordinal)
            .Select(t => new BattleEquipmentInsightTargetOption(t.unit_id, t.display_name,
                wearer.EquipmentInsightState.Marks[t.unit_id] - now)).ToArray();
    }
}
