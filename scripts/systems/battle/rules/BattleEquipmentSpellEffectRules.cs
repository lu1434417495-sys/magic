using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentSpellEffectRules
{
    private static readonly StringName TargetFilterEnemy = "enemy";
    private static readonly StringName TargetFilterAny = "any";

    internal static bool HasUnion(EquipmentSpellModifierDefinition modifier) =>
        modifier.QualifiedDamageTagsAny.Count > 0 || modifier.QualifiedEffectCategoriesAny.Count > 0;

    internal static bool Matches(EquipmentSpellModifierDefinition modifier, CombatEffectDefinition effect)
    {
        if (effect == null) return false;
        if (!HasUnion(modifier)) return modifier.DamageTag is null || modifier.DamageTag.IsEmpty || modifier.DamageTag == effect.DamageTag;
        return Matches(modifier.QualifiedDamageTagsAny, modifier.QualifiedEffectCategoriesAny, effect);
    }

    internal static bool Matches(IReadOnlyList<StringName> tags, IReadOnlyList<StringName> categories,
        CombatEffectDefinition effect)
    {
        if (effect == null) return false;
        foreach (StringName tag in tags)
            if (tag == effect.DamageTag) return true;
        foreach (StringName category in categories)
            foreach (StringName actual in effect.EffectCategories)
                if (category == actual) return true;
        return false;
    }

    internal static IReadOnlyList<CombatEffectDefinition> HostilePrimaryEffects(SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects)
    {
        var result = new List<CombatEffectDefinition>();
        foreach (var effect in effects)
        {
            if (effect == null) continue;
            StringName filter = BattleTargetTeamRules.ResolveEffectTargetFilter(skill, effect);
            if (filter == TargetFilterEnemy || filter == TargetFilterAny) result.Add(effect);
        }
        return result.AsReadOnly();
    }

    internal static bool AllHostileMatch(EquipmentSpellModifierDefinition modifier,
        IReadOnlyList<CombatEffectDefinition> hostileEffects)
    {
        if (hostileEffects.Count == 0) return false;
        foreach (var effect in hostileEffects)
            if (!Matches(modifier, effect)) return false;
        return true;
    }
}
