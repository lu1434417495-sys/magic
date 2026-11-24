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
        int baseMp = skill?.CombatProfile == null ? 0 : BattleTargetSlotCostRules.Resolve(
            skill.CombatProfile, unit?.GetKnownSkillLevelTyped(skill.SkillId) ?? 0, 1).MpCost;
        var prepared = BattlePreparedSpellRules.Query(owner?.GetBattleState(), unit, cast, cast.NormalMpCost(baseMp));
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
                worldStep,
                owner?.GetBattleState()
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
            ) { Prepared = prepared };
        }
        return BattleEquipmentSpellOptionSnapshot.None with { Prepared = prepared };
    }

    internal static int QueryCastingReductionTu(
        BattleEquipmentAbilityRuntimeService owner,
        BattleUnitState unit,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        int now = -1
    ) => Math.Max(BattleEquipmentSpellRules.Capture(owner, unit, skill, effects, now).CastingReductionTu, 0);
}
