using System.Collections.Generic;
using Godot;

internal interface IBattleBarrierRuntimePort
{
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleReportFormatter GetReportFormatter();

    IReadOnlyList<StringName> CollectProjectedWeaponEffectCategories(
        BattleUnitState sourceUnitPreview,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariantDefinition
    );

    void AppendChangedCoords(BattleEventBatch batch, IEnumerable<Vector2I> coords);
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void AppendChangedUnitCoords(BattleEventBatch batch, BattleUnitState unitState);

    void SetRuntimeBarrierStatusEffect(
        BattleUnitState unitState,
        StringName statusId,
        StringName sourceUnitId,
        StringName sourceProfileId,
        StringName sourceLayerId,
        int saveDc,
        StringName saveAbility,
        StringName saveTag
    );

    void HandleUnitDefeatedByRuntimeEffect(
        BattleUnitState unitState,
        BattleUnitState killerUnit,
        BattleEventBatch batch,
        string defeatLogMessage,
        BattleDefeatHandlingOptions options
    );

    void RemoveSummonedUnitFromBattle(
        BattleUnitState unitState,
        BattleEventBatch batch,
        string logMessage
    );
}
