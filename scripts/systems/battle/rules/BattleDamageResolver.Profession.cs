using System;
using Godot;

public partial class BattleDamageResolver
{
    private static DamageApplicationInput ApplyProfessionPhysicalReduction(BattleUnitState target,
        BattleUnitState source, DamageResolutionContext context, DamageApplicationInput input)
    {
        var damage = input.Event;
        bool converted = damage.ConvertedDamageTag != null && damage.ConvertedDamageTag != ""
            && damage.OriginalTypeResolvedDamage + damage.ConvertedTypeResolvedDamage == input.ResolvedDamage;
        bool primaryPhysical = IsPhysical(damage.DamageTag);
        bool convertedPhysical = converted && IsPhysical(damage.ConvertedDamageTag);
        int physical = converted
            ? (primaryPhysical ? damage.OriginalTypeResolvedDamage : 0)
                + (convertedPhysical ? damage.ConvertedTypeResolvedDamage : 0)
            : primaryPhysical ? input.ResolvedDamage : 0;
        int reduction = BattleProfessionDefenseRules.ReducePhysicalDamage(source, target, context, damage.DamageTag,
            primaryPhysical ? physical : 0);
        if (reduction == 0 && convertedPhysical && !primaryPhysical)
            reduction = BattleProfessionDefenseRules.ReducePhysicalDamage(source, target, context, damage.ConvertedDamageTag, physical);
        if (reduction <= 0) return input;
        if (converted)
        {
            int primaryReduction = primaryPhysical ? Math.Min(reduction, damage.OriginalTypeResolvedDamage) : 0;
            damage.OriginalTypeResolvedDamage -= primaryReduction;
            damage.ConvertedTypeResolvedDamage -= reduction - primaryReduction;
        }
        damage.DefenseReduction = checked(damage.DefenseReduction + reduction);
        if (context?.IsPreview != true)
        {
            context?.DamageApplicationHookBatch?.AddChangedUnitId(target.unit_id);
            context?.DamageApplicationHookBatch?.AddLogLine($"{target.display_name} 的职业防御减少 {reduction} 点物理伤害。");
        }
        return (input with { Event = damage }).WithResolvedDamage(input.ResolvedDamage - reduction);
    }

    private static bool IsPhysical(StringName tag) =>
        DamageTagContentRules.IsPhysicalDamageTag(DamageTagContentRules.ToDamageTagKind(tag));
}
