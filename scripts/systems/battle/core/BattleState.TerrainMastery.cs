using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly record struct BattleTerrainMoveMasteryKey(StringName SourceUnitId, StringName SkillId, StringName TargetUnitId);
internal readonly record struct BattleTerrainAttackMasteryKey(StringName SourceUnitId, StringName SkillId, long AttackActionId, long RootBoundaryId);

// Business deduplication belongs to the battle, so detached previews receive an
// independent copy. World saves remain governed by the existing battle save lock.
public partial class BattleState
{
    private readonly Dictionary<StringName, long> _terrainMoveActivations = new();
    private readonly Dictionary<BattleTerrainMoveMasteryKey, long> _terrainMoveMastery = new();
    private readonly HashSet<BattleTerrainAttackMasteryKey> _terrainAttackMastery = new();

    private sealed class TerrainMasteryStateComponent : IBattleStateComponent
    {
        private readonly BattleState _owner;
        public TerrainMasteryStateComponent(BattleState owner) => _owner = owner;
        public string ComponentKey => "terrain_mastery";
        public void CloneForPreview(BattleState targetState) => targetState?.CopyTerrainMasteryStateFrom(_owner);
        public void ClearForBattleReset() { }
        public object CaptureMutationStableValue() => _owner.CaptureTerrainMasteryStateForMutation();
    }

    internal long GetTerrainMoveActivationSequence(StringName unitId) =>
        _terrainMoveActivations.GetValueOrDefault(unitId);

    internal void BeginTerrainMoveActivation(StringName unitId) =>
        _terrainMoveActivations[unitId] = checked(GetTerrainMoveActivationSequence(unitId) + 1);

    internal bool TryRecordTerrainMoveMastery(StringName sourceId, StringName skillId,
        StringName targetId, long activation)
    {
        var key = new BattleTerrainMoveMasteryKey(sourceId, skillId, targetId);
        if (_terrainMoveMastery.TryGetValue(key, out long seen) && seen >= activation) return false;
        _terrainMoveMastery[key] = activation;
        return true;
    }

    internal bool TryRecordTerrainAttackMastery(StringName sourceId, StringName skillId,
        long actionId, long boundaryId) => _terrainAttackMastery.Add(new(sourceId, skillId, actionId, boundaryId));

    internal void CopyTerrainMasteryStateFrom(BattleState source)
    {
        _terrainMoveActivations.Clear(); _terrainMoveMastery.Clear(); _terrainAttackMastery.Clear();
        if (source == null) return;
        foreach (var pair in source._terrainMoveActivations) _terrainMoveActivations.Add(pair.Key, pair.Value);
        foreach (var pair in source._terrainMoveMastery) _terrainMoveMastery.Add(pair.Key, pair.Value);
        foreach (var key in source._terrainAttackMastery) _terrainAttackMastery.Add(key);
    }

    internal IReadOnlyList<string> CaptureTerrainMasteryStateForMutation() =>
        _terrainMoveActivations.Select(pair => $"activation:{EncodeTerrainMasteryId(pair.Key)}:{pair.Value}")
        .Concat(_terrainMoveMastery.Select(pair => $"move:{EncodeTerrainMasteryId(pair.Key.SourceUnitId)}:{EncodeTerrainMasteryId(pair.Key.SkillId)}:{EncodeTerrainMasteryId(pair.Key.TargetUnitId)}:{pair.Value}"))
        .Concat(_terrainAttackMastery.Select(key => $"attack:{EncodeTerrainMasteryId(key.SourceUnitId)}:{EncodeTerrainMasteryId(key.SkillId)}:{key.AttackActionId}:{key.RootBoundaryId}"))
        .OrderBy(value => value, StringComparer.Ordinal).ToArray();

    private static string EncodeTerrainMasteryId(StringName id)
    {
        string value = id?.ToString() ?? "";
        return $"{value.Length}#{value}";
    }
}
