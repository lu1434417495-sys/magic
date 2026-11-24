using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

internal interface IBattleSpecialSkillRuntimePort
{
    void AssertRuntimeAvailable();
    BattleState GetState();
    BattleGridService GetGridService();
    BattleDamageResolver GetDamageResolver();
    BattleLayeredBarrierService GetLayeredBarrierService();
    BattleTerrainEffectSystem GetTerrainEffectSystem();
    BattleReportFormatter GetReportFormatter();
    BattleSkillMasteryService GetSkillMasteryService();
    BattleSpecialSkillResolver GetSpecialSkillResolver();
    BattleRuntimeSkillTurnResolver GetSkillTurnResolver();
    FateRuntimeModule GetFateRuntime();
    SkillDefinition GetSkillDefinitionTyped(StringName skillId);
    IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionIndexTyped();
    bool IsUnitValidForEffect(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        StringName targetTeamFilter
    );
    void ApplySkillMasteryGrant(
        BattleUnitState unitState,
        GDictionary grant,
        BattleEventBatch batch
    );
    void ApplySkillMasteryGrantTyped(
        BattleUnitState unitState,
        BattleSkillMasteryGrant grant,
        BattleEventBatch batch
    );
    void AppendChangedCoords(BattleEventBatch batch, IEnumerable<Vector2I> coords);
    void AppendChangedUnitId(BattleEventBatch batch, StringName unitId);
    void AppendChangedUnitCoords(BattleEventBatch batch, BattleUnitState unitState);
    void ResolveEquipmentUnitEnterRadius(
        BattleUnitState enteredUnit,
        Vector2I previousAnchor,
        BattleEventBatch batch
    );
}
