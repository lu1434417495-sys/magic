using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleAiSkillAvailabilityCache
{
    private readonly Dictionary<BattleAiSkillAvailabilityCacheKey, BattleSkillAvailabilityView>
        _views = new();

    internal int Count => _views.Count;

    internal int BuildCount { get; private set; }

    internal bool TryGet(
        BattleAiSkillAvailabilityCacheKey key,
        out BattleSkillAvailabilityView view
    ) => _views.TryGetValue(key, out view);

    internal void Set(BattleAiSkillAvailabilityCacheKey key, BattleSkillAvailabilityView view)
    {
        if (view != null)
        {
            _views[key] = view;
        }
    }

    internal BattleSkillAvailabilityView GetOrBuild(
        BattleAiSkillAvailabilityCacheKey key,
        BattleSkillAvailabilityQuery query,
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
    )
    {
        if (_views.TryGetValue(key, out BattleSkillAvailabilityView cached))
        {
            return cached;
        }

        BattleSkillAvailabilityView built = new BattleSkillAvailabilityService(
            skillCatalog,
            skillDefinitions,
            equipmentAbilityBindings,
            itemDefinitions
        ).BuildView(query);
        BuildCount++;
        _views[key] = built;
        return built;
    }

    internal void Clear()
    {
        _views.Clear();
    }
}

internal interface IBattleAiScoreContext
{
    SanitizedBattleView SanitizedView { get; }
    BattleUnitState unit_state { get; }
    BattleGridService grid_service { get; }
    StringName basic_attack_skill_id { get; }
    IReadOnlyDictionary<StringName, SkillDefinition> skill_definitions { get; }
    IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipment_ability_bindings { get; }
    IReadOnlyDictionary<StringName, ItemDefinition> item_definitions { get; }
    IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrier_profile_definitions { get; }
    ISkillCatalog skill_catalog { get; }
    BattleEquipmentSpellCast equipment_spell_cast { get; }
    Func<
        BattleUnitState,
        SkillDefinition,
        BattleSkillCastBlockReasonKind
    > skill_cast_block_reason_callback { get; }
    Func<BattleUnitState, BattleUnitState, SkillDefinition, bool> projected_skill_target_allowed_callback { get; }
    BattleSkillAvailabilityView GetSkillAvailabilityView(BattleSkillAvailabilityQuery query);
}
