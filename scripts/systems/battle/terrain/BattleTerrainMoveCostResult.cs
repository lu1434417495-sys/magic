using System;
using Godot;

internal readonly record struct BattleTerrainMoveCostResult(
    int PositiveDelta,
    StringName FieldInstanceId,
    StringName SourceUnitId,
    StringName SourceSkillId,
    int SourceSkillLevel,
    int FieldCreatedTu,
    long FieldCreationSequence)
{
    internal static BattleTerrainMoveCostResult None => new(0, "", "", "", 0, 0, 0);
    internal static BattleTerrainMoveCostResult FromEffect(int delta, BattleTerrainEffectState effect) =>
        effect == null || delta <= 0 ? None : new(delta, effect.field_instance_id,
            effect.source_unit_id, effect.source_skill_id, effect.source_skill_level,
            effect.field_created_tu, effect.field_creation_sequence);

    internal static int CompareSource(BattleTerrainEffectState left, BattleTerrainEffectState right)
    {
        if (right == null) return -1;
        int order = left.field_creation_sequence.CompareTo(right.field_creation_sequence);
        return order != 0 ? order : StringComparer.Ordinal.Compare(
            left.field_instance_id.ToString(), right.field_instance_id.ToString());
    }
}

internal readonly record struct BattleVoluntaryMoveStepPaymentFact(
    StringName UnitId,
    long TargetActivationSequence,
    Vector2I FromCoord,
    Vector2I ToCoord,
    int TotalPaidCost,
    BattleTerrainMoveCostResult TerrainCost);
