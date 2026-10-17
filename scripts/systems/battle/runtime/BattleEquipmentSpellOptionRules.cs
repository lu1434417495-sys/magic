using System;
using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentSpellOptionRules
{
    internal static BattleEquipmentSpellOptionSnapshot Query(
        BattleEquipmentAbilityRuntimeService owner,
        BattleUnitState unit,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        int worldStep,
        int now = -1
    )
    {
        BattleEquipmentSpellCast cast = BattleEquipmentSpellRules.Capture(
            owner,
            unit,
            skill,
            effects,
            now
        );
        foreach (BattleEquipmentSpellSource source in
            cast?.Sources ?? Array.Empty<BattleEquipmentSpellSource>())
        {
            EquipmentSpellModifierDefinition modifier = source.Modifier;
            if (
                modifier.OptionalDamageDiceCount <= 0
                || modifier.OptionalDamageDiceSides <= 0
                || !cast.IsDirectSpell
                || (
                    modifier.DamageTag != ""
                    && !cast.DirectTags.Contains(modifier.DamageTag)
                )
            )
            {
                continue;
            }

            BattleEquipmentSpellCast selected = cast.Clone();
            selected.OptionalModifierId = modifier.ModifierId;
            bool available = BattleEquipmentSpellRules.OptionalAvailable(
                selected,
                unit,
                worldStep
            );
            EquipmentInstanceState instance = EquipmentAbilityUsageRuntime.FindEquipmentInstance(
                unit,
                source.InstanceId
            );
            int used = EquipmentAbilityUsageRuntime.GetUsedCount(
                instance,
                modifier.OptionalUsageKey,
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
                    EquipmentAbilityUsagePeriodKind.PerWorldDay,
                    worldStep
                )
            );
            return new BattleEquipmentSpellOptionSnapshot(
                modifier.ModifierId,
                modifier.OptionalDamageDiceCount,
                modifier.OptionalDamageDiceSides,
                Math.Max(modifier.OptionalUsesPerDay - used, 0),
                available
            );
        }
        return BattleEquipmentSpellOptionSnapshot.None;
    }

    internal static int QueryCastingReductionTu(
        BattleEquipmentAbilityRuntimeService owner,
        BattleUnitState unit,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        int now = -1
    ) => Math.Max(BattleEquipmentSpellRules.Capture(owner, unit, skill, effects, now).CastingReductionTu, 0);
}
