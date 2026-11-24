using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleBarrierBridgeService
    : BattleRuntimeModuleBorrower,
        IBattleBarrierRuntimePort
{
    BattleState IBattleBarrierRuntimePort.GetState() => _runtime?._state;

    BattleGridService IBattleBarrierRuntimePort.GetGridService() => _runtime?.GetGridService();

    BattleDamageResolver IBattleBarrierRuntimePort.GetDamageResolver() => _runtime?.GetDamageResolver();

    BattleReportFormatter IBattleBarrierRuntimePort.GetReportFormatter() => _runtime?._report_formatter;

    IReadOnlyList<StringName> IBattleBarrierRuntimePort.CollectProjectedWeaponEffectCategories(
        BattleUnitState sourceUnitPreview,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition
    ) =>
        _runtime
            ?.GetEquipmentAbilityRuntimeService()
            ?.CollectProjectedWeaponEffectCategories(
                sourceUnitPreview,
                effectDefinitions,
                skillDefinition,
                castVariantDefinition
            )
        ?? Array.Empty<StringName>();

    void IBattleBarrierRuntimePort.AppendChangedCoords(
        BattleEventBatch batch,
        IEnumerable<Vector2I> coords
    ) => _runtime?._append_changed_coords_typed(batch, coords);

    void IBattleBarrierRuntimePort.AppendChangedUnitId(
        BattleEventBatch batch,
        StringName unitId
    ) => _runtime?._append_changed_unit_id(batch, unitId);

    void IBattleBarrierRuntimePort.AppendChangedUnitCoords(
        BattleEventBatch batch,
        BattleUnitState unitState
    ) => _runtime?._append_changed_unit_coords(batch, unitState);

    void IBattleBarrierRuntimePort.SetRuntimeBarrierStatusEffect(
        BattleUnitState unitState,
        StringName statusId,
        StringName sourceUnitId,
        StringName sourceProfileId,
        StringName sourceLayerId,
        int saveDc,
        StringName saveAbility,
        StringName saveTag
    ) =>
        _runtime?._set_runtime_barrier_status_effect(
            unitState,
            statusId,
            sourceUnitId,
            sourceProfileId,
            sourceLayerId,
            saveDc,
            saveAbility,
            saveTag
        );

    void IBattleBarrierRuntimePort.HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options
    ) =>
        _runtime?.HandleUnitDefeatedByRuntimeEffect(
            unitState,
            killerUnit,
            batch,
            defeatLogMessage,
            options
        );

    void IBattleBarrierRuntimePort.RemoveSummonedUnitFromBattle(
        BattleUnitState unitState,
        BattleEventBatch batch,
        string logMessage
    ) => _runtime?.RemoveSummonedUnitFromBattle(unitState, batch, logMessage);
}
