using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

public sealed class BattleTerrainAttackDisadvantageContribution
{
    private readonly ReadOnlyCollection<Vector2I> _affectedRayCells;

    public BattleTerrainAttackDisadvantageContribution(
        StringName sourceCasterUnitId,
        StringName sourceSkillId,
        int sourceSkillLevel,
        StringName fieldInstanceId,
        long fieldCreationSequence,
        IEnumerable<Vector2I> affectedRayCells
    )
    {
        SourceCasterUnitId = sourceCasterUnitId;
        SourceSkillId = sourceSkillId;
        SourceSkillLevel = Math.Max(sourceSkillLevel, 0);
        FieldInstanceId = fieldInstanceId;
        FieldCreationSequence = Math.Max(fieldCreationSequence, 0L);
        Vector2I[] affectedRayCellsSnapshot = affectedRayCells == null
            ? Array.Empty<Vector2I>()
            : new List<Vector2I>(affectedRayCells).ToArray();
        _affectedRayCells = Array.AsReadOnly(affectedRayCellsSnapshot);
    }

    public StringName SourceCasterUnitId { get; }
    public StringName SourceSkillId { get; }
    public int SourceSkillLevel { get; }
    public StringName FieldInstanceId { get; }
    public long FieldCreationSequence { get; }
    public IReadOnlyList<Vector2I> AffectedRayCells => _affectedRayCells;
    public bool IsValid =>
        SourceCasterUnitId != ""
        && SourceSkillId != ""
        && FieldInstanceId != ""
        && FieldCreationSequence > 0;

    internal BattleTerrainAttackDisadvantageContribution Clone() =>
        new(
            SourceCasterUnitId,
            SourceSkillId,
            SourceSkillLevel,
            FieldInstanceId,
            FieldCreationSequence,
            _affectedRayCells
        );
}

internal readonly record struct BattleTerrainAttackDisadvantageFact(
    StringName SourceCasterUnitId,
    StringName SourceSkillId,
    int SourceSkillLevel,
    StringName FieldInstanceId,
    long FieldCreationSequence,
    BattleAttackActionId AttackActionId,
    long RootBoundaryId,
    StringName AttackerUnitId,
    StringName DefenderUnitId
);

internal interface IBattleTerrainAttackDisadvantageSink
{
    void OnTerrainAttackDisadvantageApplied(
        in BattleTerrainAttackDisadvantageFact fact,
        BattleEventBatch batch
    );
}
