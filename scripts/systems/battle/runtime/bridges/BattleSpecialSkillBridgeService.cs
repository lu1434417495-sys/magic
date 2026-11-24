using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal sealed class BattleSpecialSkillBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleSpecialSkillRuntimePort
{
    void IBattleSpecialSkillRuntimePort.AssertRuntimeAvailable()
    {
        if (_runtime == null)
            throw new InvalidOperationException("Battle special skill runtime port is not bound.");
        _runtime.AssertRuntimeAvailable();
    }

    BattleState IBattleSpecialSkillRuntimePort.GetState() => _runtime?._state;

    BattleGridService IBattleSpecialSkillRuntimePort.GetGridService() => _runtime?.GetGridService();

    BattleDamageResolver IBattleSpecialSkillRuntimePort.GetDamageResolver() =>
        _runtime?.GetDamageResolver();

    BattleLayeredBarrierService IBattleSpecialSkillRuntimePort.GetLayeredBarrierService() =>
        _runtime?._layered_barrier_service;

    BattleTerrainEffectSystem IBattleSpecialSkillRuntimePort.GetTerrainEffectSystem() =>
        _runtime?._terrain_effect_system;

    BattleReportFormatter IBattleSpecialSkillRuntimePort.GetReportFormatter() =>
        _runtime?._report_formatter;

    BattleSkillMasteryService IBattleSpecialSkillRuntimePort.GetSkillMasteryService() =>
        _runtime?._skill_mastery_service;

    BattleSpecialSkillResolver IBattleSpecialSkillRuntimePort.GetSpecialSkillResolver() =>
        _runtime?._special_skill_resolver;

    BattleRuntimeSkillTurnResolver IBattleSpecialSkillRuntimePort.GetSkillTurnResolver() =>
        _runtime?._skill_turn_resolver;

    FateRuntimeModule IBattleSpecialSkillRuntimePort.GetFateRuntime() => _runtime?.GetFateRuntime();

    SkillDefinition IBattleSpecialSkillRuntimePort.GetSkillDefinitionTyped(StringName skillId) =>
        _runtime?.GetSkillDefinitionTyped(skillId);

    IReadOnlyDictionary<StringName, SkillDefinition>
        IBattleSpecialSkillRuntimePort.GetSkillDefinitionIndexTyped() =>
        _runtime?.GetSkillDefinitionIndexTyped();

    bool IBattleSpecialSkillRuntimePort.IsUnitValidForEffect(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        StringName targetTeamFilter
    ) => _runtime?._is_unit_valid_for_effect(sourceUnit, targetUnit, targetTeamFilter) == true;

    void IBattleSpecialSkillRuntimePort.ApplySkillMasteryGrant(
        BattleUnitState unitState,
        GDictionary grant,
        BattleEventBatch batch
    ) => _runtime?._apply_skill_mastery_grant(unitState, grant, batch);

    void IBattleSpecialSkillRuntimePort.ApplySkillMasteryGrantTyped(
        BattleUnitState unitState,
        BattleSkillMasteryGrant grant,
        BattleEventBatch batch
    ) => _runtime?.ApplySkillMasteryGrantTyped(unitState, grant, batch);

    void IBattleSpecialSkillRuntimePort.AppendChangedCoords(
        BattleEventBatch batch,
        IEnumerable<Vector2I> coords
    ) => _runtime?._append_changed_coords_typed(batch, coords);

    void IBattleSpecialSkillRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?._append_changed_unit_id(batch, unitId);

    void IBattleSpecialSkillRuntimePort.AppendChangedUnitCoords(
        BattleEventBatch batch,
        BattleUnitState unitState
    ) => _runtime?._append_changed_unit_coords(batch, unitState);

    void IBattleSpecialSkillRuntimePort.ResolveEquipmentUnitEnterRadius(
        BattleUnitState enteredUnit,
        Vector2I previousAnchor,
        BattleEventBatch batch
    ) =>
        _runtime?._equipment_ability_runtime_service?.ResolveUnitEnterRadius(
            enteredUnit,
            previousAnchor,
            batch
        );
}
