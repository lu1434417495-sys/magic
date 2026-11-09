using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleEquipmentInsightRules
{
    internal static void Freeze(BattleUnitState owner, BattleEquipmentSpellCast cast,
        IEnumerable<BattleUnitState> targets, StringName primaryTarget, Vector2I center, int now)
    {
        if (owner == null || cast == null || cast.InsightFrozen) return;
        cast.InsightFrozen = true;
        cast.InsightProfile = cast.Sources.Select(s => s.Modifier)
            .Where(m => m.InsightDurationTu > 0)
            .OrderByDescending(m => m.InsightSavePenalty).ThenBy(m => m.ModifierId.ToString(), StringComparer.Ordinal)
            .FirstOrDefault();
        var profile = cast.InsightProfile;
        if (profile == null || (!cast.IsSpell && !(cast.IsEquipmentTriggered
            && profile.InsightEquipmentSkillIds.Contains(cast.SkillId)))) return;
        cast.InsightEffect = cast.HostilePrimaryEffects.FirstOrDefault(e => e.SaveAbility == "willpower"
            && (cast.IsEquipmentTriggered || BattleEquipmentSpellEffectRules.Matches(profile, e)));
        if (cast.InsightEffect == null) return;
        cast.InsightEffectIndex = cast.HostilePrimaryEffects.ToList().IndexOf(cast.InsightEffect);
        var eligible = targets.Where(t => t != null && t.IsAlive() && t.faction_id != owner.faction_id
                && owner.EquipmentInsightState.Marks.TryGetValue(t.unit_id, out int expiry) && expiry > now)
            .DistinctBy(t => t.unit_id).ToList();
        BattleUnitState chosen = cast.InsightRequestedTargetId != ""
            ? eligible.FirstOrDefault(t => t.unit_id == cast.InsightRequestedTargetId)
            : eligible.OrderBy(t => t.unit_id == primaryTarget ? 0 : 1)
                .ThenBy(t => Math.Max(Math.Abs(t.GetAnchorCoord().X - center.X), Math.Abs(t.GetAnchorCoord().Y - center.Y)))
                .ThenBy(t => t.unit_id.ToString(), StringComparer.Ordinal).FirstOrDefault();
        cast.InsightTargetId = chosen?.unit_id ?? new StringName("");
    }

    // Reprojection may replace immutable effect objects when a cast resumes. Keep
    // its original ordinal, target and profile; never search for a later save.
    internal static void RebindEffects(BattleEquipmentSpellCast cast, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects)
    {
        if (cast == null) return;
        cast.HostilePrimaryEffects = BattleEquipmentSpellEffectRules.HostilePrimaryEffects(skill, effects);
        int index = cast.InsightEffectIndex;
        var effect = index >= 0 && index < cast.HostilePrimaryEffects.Count ? cast.HostilePrimaryEffects[index] : null;
        cast.InsightEffect = effect?.SaveAbility == "willpower" && cast.InsightProfile != null
            && (cast.IsEquipmentTriggered || BattleEquipmentSpellEffectRules.Matches(cast.InsightProfile, effect))
                ? effect : null;
    }

    // Called once after semantic immunity has been established, before the existing save roll.
    internal static int SavePenalty(BattleUnitState source, BattleUnitState target,
        CombatEffectDefinition effect, BattleSaveContext context, bool immune, bool commit)
    {
        var cast = source?.EquipmentSpellCast;
        if (cast?.InsightProfile == null || cast.SkillId != context.SkillId || target == null
            || target.unit_id != cast.InsightTargetId || cast.InsightSaveAttempted
            || !ReferenceEquals(cast.InsightEffect, effect)
            || (context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect
                && !(cast.IsEquipmentTriggered && context.DamageOriginKind == BattleDamageOriginKind.EquipmentTriggeredSkill)))
            return 0;
        if (commit) cast.InsightSaveAttempted = true;
        int now = context.BattleState?.timeline?.current_tu ?? 0;
        if (immune || !source.EquipmentInsightState.Marks.TryGetValue(target.unit_id, out int expiry) || expiry <= now)
            return 0;
        if (commit)
        {
            source.EquipmentInsightState.Marks.Remove(target.unit_id);
            cast.InsightConsumed = true;
        }
        return -cast.InsightProfile.InsightSavePenalty;
    }

    internal static void RecordEffect(BattleUnitState source, BattleUnitState target,
        CombatEffectDefinition effect, DamageResolutionContext context)
    {
        var cast = source?.EquipmentSpellCast;
        if (cast?.Committed != true || !cast.IsSpell || cast.IsEquipmentTriggered || cast.InsightConsumed
            || cast.InsightProfile == null || target == null || source.faction_id == target.faction_id
            || context?.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect
            || context.SkillId != cast.SkillId || !cast.HostilePrimaryEffects.Contains(effect)
            || !BattleEquipmentSpellEffectRules.Matches(cast.InsightProfile, effect)) return;
        cast.InsightAffectedTargets.Add(target.unit_id);
    }

}
