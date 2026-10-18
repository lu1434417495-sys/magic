using System;
using System.Collections.Generic;
using Godot;

// Battle-only state. Source keys preserve the equipment instance across projections.
internal sealed class BattleEquipmentTemporalState
{
    internal bool InitialEvaluated { get; set; }
    internal int CapacityBonus { get; set; }
    internal int MovingAreaCapacityDelta { get; set; }
    internal Dictionary<string, PreparedEquipmentMove> Moves { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, EquipmentDamageAuraClock> Auras { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, EquipmentBoundStatus> BoundStatuses { get; } = new(StringComparer.Ordinal);

    internal bool HasMovePreparation(StringName skillId)
    {
        foreach (PreparedEquipmentMove move in Moves.Values)
            if (move.SkillId == skillId) return true;
        return false;
    }

    internal void ClearTransient()
    {
        CapacityBonus = 0;
        MovingAreaCapacityDelta = 0;
        Moves.Clear();
        Auras.Clear();
        BoundStatuses.Clear();
    }

    internal BattleEquipmentTemporalState Clone()
    {
        var copy = new BattleEquipmentTemporalState
        {
            InitialEvaluated = InitialEvaluated,
            CapacityBonus = CapacityBonus,
            MovingAreaCapacityDelta = MovingAreaCapacityDelta,
        };
        foreach (var pair in Moves) copy.Moves.Add(pair.Key, pair.Value with { });
        foreach (var pair in Auras) copy.Auras.Add(pair.Key, pair.Value.Clone());
        foreach (var pair in BoundStatuses) copy.BoundStatuses.Add(pair.Key, pair.Value with { });
        return copy;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot()
    {
        var moves = new List<object>();
        foreach (string key in SortedKeys(Moves))
        {
            PreparedEquipmentMove value = Moves[key];
            moves.Add(new Dictionary<string, object> { ["key"] = key, ["skill_id"] = value.SkillId.ToString(), ["bonus"] = value.Bonus, ["active"] = value.Active });
        }
        var auras = new List<object>();
        foreach (string key in SortedKeys(Auras))
        {
            var clocks = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (string target in SortedKeys(Auras[key].NextTargetTu)) clocks[target] = Auras[key].NextTargetTu[target];
            auras.Add(new Dictionary<string, object> { ["key"] = key, ["next_target_tu"] = clocks });
        }
        var statuses = new List<object>();
        foreach (string key in SortedKeys(BoundStatuses))
            statuses.Add(new Dictionary<string, object> { ["key"] = key, ["binding_id"] = BoundStatuses[key].BindingId.ToString(), ["status_id"] = BoundStatuses[key].StatusId.ToString(), ["charge_source_key"] = BoundStatuses[key].ChargeSourceKey, ["effective_key"] = BoundStatuses[key].EffectiveKey, ["source_kind"] = (int)BoundStatuses[key].SourceKind, ["expires_at_tu"] = BoundStatuses[key].ExpiresAtTu });
        return new Dictionary<string, object> { ["initial_evaluated"] = InitialEvaluated, ["capacity_bonus"] = CapacityBonus, ["moving_area_capacity_delta"] = MovingAreaCapacityDelta, ["moves"] = moves, ["auras"] = auras, ["bound_statuses"] = statuses };
    }

    private static List<string> SortedKeys<T>(Dictionary<string, T> values)
    {
        var keys = new List<string>(values.Keys);
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }
}

internal sealed record PreparedEquipmentMove(StringName SkillId, int Bonus, bool Active);
internal sealed record EquipmentBoundStatus(StringName BindingId, StringName StatusId, string ChargeSourceKey, string EffectiveKey, EquipmentAbilitySourceKind SourceKind, int ExpiresAtTu);
internal sealed class EquipmentDamageAuraClock
{
    internal Dictionary<string, int> NextTargetTu { get; } = new(StringComparer.Ordinal);
    internal EquipmentDamageAuraClock Clone()
    {
        var copy = new EquipmentDamageAuraClock();
        foreach (var pair in NextTargetTu) copy.NextTargetTu.Add(pair.Key, pair.Value);
        return copy;
    }
}

public partial class BattleUnitState
{
    internal BattleEquipmentTemporalState EquipmentTemporalState { get; set; } = new();
}
