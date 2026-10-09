using Godot;

public partial class BattleRuntimeModule : IBattleTerrainAttackDisadvantageSink
{
    internal void OnVoluntaryTerrainStepPaid(BattleVoluntaryMoveStepPaymentFact fact, BattleEventBatch batch)
    {
        if (_state == null || fact.TotalPaidCost <= 0 || fact.TerrainCost.PositiveDelta <= 0) return;
        var terrain = fact.TerrainCost;
        BattleUnitState source = _state.GetUnit(terrain.SourceUnitId);
        BattleUnitState target = _state.GetUnit(fact.UnitId);
        var grant = _skill_mastery_service.BuildTerrainControlGrant(source, target,
            GetSkillDefinitionTyped(terrain.SourceSkillId), CombatSkillMasteryTriggerMode.TerrainExtraMoveCostPaid);
        if (grant == null || !_state.TryRecordTerrainMoveMastery(terrain.SourceUnitId,
            terrain.SourceSkillId, fact.UnitId, fact.TargetActivationSequence)) return;
        ApplySkillMasteryGrantTyped(source, grant, batch);
    }

    void IBattleTerrainAttackDisadvantageSink.OnTerrainAttackDisadvantageApplied(
        in BattleTerrainAttackDisadvantageFact fact, BattleEventBatch batch)
    {
        if (_state == null) return;
        BattleUnitState source = _state.GetUnit(fact.SourceCasterUnitId);
        BattleUnitState target = _state.GetUnit(fact.AttackerUnitId);
        var grant = _skill_mastery_service.BuildTerrainControlGrant(source, target,
            GetSkillDefinitionTyped(fact.SourceSkillId), CombatSkillMasteryTriggerMode.TerrainAttackDisadvantageApplied);
        if (grant == null || !_state.TryRecordTerrainAttackMastery(fact.SourceCasterUnitId,
            fact.SourceSkillId, fact.AttackActionId.Value, fact.RootBoundaryId)) return;
        ApplySkillMasteryGrantTyped(source, grant, batch);
    }
}
