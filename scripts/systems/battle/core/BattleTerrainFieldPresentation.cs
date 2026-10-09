using System;
using System.Collections.Generic;
using Godot;

internal enum BattleTerrainFieldVisualKind { Rime, Sand }

// A detached, read-only projection. Neither the board nor an action player owns
// the field lifetime, targeting, or attack/movement rules.
internal sealed record BattleTerrainFieldVisualSnapshot(
    StringName InstanceId,
    BattleTerrainFieldVisualKind Kind,
    StringName SourceUnitId,
    StringName SourceSkillId,
    int SourceSkillLevel,
    long CreationSequence,
    int RemainingTu,
    int MoveCostDelta,
    string DisplayName,
    IReadOnlyList<BattleGroundImpactCell> Cells);

internal static class BattleTerrainFieldVisualSnapshotCapture
{
    internal static IReadOnlyList<BattleTerrainFieldVisualSnapshot> CaptureAll(BattleState state)
    {
        var grouped = new Dictionary<StringName, (BattleTerrainEffectState Effect,
            BattleTerrainFieldVisualKind Kind, List<BattleGroundImpactCell> Cells)>();
        if (state == null) return Array.Empty<BattleTerrainFieldVisualSnapshot>();
        int now = state.timeline?.current_tu ?? 0;
        foreach (BattleState.BattleCellEntry entry in state.CellEntries())
            foreach (BattleTerrainEffectState effect in entry.Cell.timed_terrain_effects)
            {
                if (effect == null || effect.field_instance_id == "" || effect.GetRemainingTuAt(now) <= 0)
                    continue;
                BattleTerrainFieldVisualKind kind;
                if (effect.render_overlay_id == "rime_field") kind = BattleTerrainFieldVisualKind.Rime;
                else if (effect.render_overlay_id == "sandstorm_field") kind = BattleTerrainFieldVisualKind.Sand;
                else continue;
                if (!grouped.TryGetValue(effect.field_instance_id, out var field))
                    field = (effect, kind, new List<BattleGroundImpactCell>());
                field.Cells.Add(new(entry.Coord, effect.placement_height));
                grouped[effect.field_instance_id] = field;
            }
        var result = new List<BattleTerrainFieldVisualSnapshot>();
        foreach (var pair in grouped)
        {
            var (effect, kind, cells) = pair.Value;
            cells.Sort((a, b) => a.Coord.Y != b.Coord.Y ? a.Coord.Y.CompareTo(b.Coord.Y) : a.Coord.X.CompareTo(b.Coord.X));
            result.Add(new(pair.Key, kind, effect.source_unit_id, effect.source_skill_id,
                effect.source_skill_level, effect.field_creation_sequence, effect.GetRemainingTuAt(now),
                effect.move_cost_delta, effect.display_name, cells.AsReadOnly()));
        }
        result.Sort((a, b) => a.CreationSequence != b.CreationSequence
            ? a.CreationSequence.CompareTo(b.CreationSequence)
            : string.CompareOrdinal(a.InstanceId.ToString(), b.InstanceId.ToString()));
        return result.AsReadOnly();
    }
}
