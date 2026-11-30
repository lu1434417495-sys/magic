using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleObservedSkill(StringName SkillId, int Level, int ObservedAtTu);

internal sealed record BattleTemporarySkillGrant
{
    internal StringName GrantId { get; init; } = "";
    internal StringName SkillId { get; init; } = "";
    internal int SkillLevel { get; init; }
    internal int RemainingUses { get; init; }
    internal int ExpiresAtTu { get; init; }
    internal EquipmentTemporarySkillActionKind Kind { get; init; }
    internal StringName SourceBindingId { get; init; } = "";
    internal StringName SourceEquipmentInstanceId { get; init; } = "";
    internal StringName SourceEffectiveInstanceKey { get; init; } = "";
    internal StringName RequiredTraitId { get; init; } = "";
    internal string OriginLabel => Kind == EquipmentTemporarySkillActionKind.Copy ? "临摹" : "研习";
}

// Battle-only, bounded facts. Definitions remain borrowed from the process snapshot.
internal sealed class BattleTemporarySkillState : IBattleUnitStateComponent
{
    private readonly List<BattleObservedSkill> _observations = new();
    private readonly List<BattleTemporarySkillGrant> _grants = new();
    private int _nextGrantId;
    private long _actionPlanRevision;
    string IBattleUnitStateComponent.ComponentKey => "temporary_skill_state";
    bool IBattleUnitStateComponent.ClearOnDeath => true;
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.TemporarySkills = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() => Clear();
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();
    internal IReadOnlyList<BattleObservedSkill> Observations => _observations.AsReadOnly();
    internal IReadOnlyList<BattleTemporarySkillGrant> Grants => _grants.AsReadOnly();
    internal int GrantCount => _grants.Count;
    internal long ActionPlanRevision => _actionPlanRevision;
    internal BattleObservedSkill FindObservation(StringName skillId) => _observations.Find(x => x.SkillId == skillId);
    internal BattleTemporarySkillGrant FindGrant(StringName grantId) => _grants.Find(x => x.GrantId == grantId);

    internal void Observe(StringName skillId, int level, int now, int capacity)
    {
        if (skillId == "" || level < 0 || capacity <= 0) return;
        var previous = FindObservation(skillId);
        if (previous != null) _observations.Remove(previous);
        _observations.Add(new(skillId, level, now));
        TrimObservations(capacity);
    }

    internal void TrimObservations(int capacity)
    {
        // List order is completion order, including multiple roots at the same TU.
        while (_observations.Count > Math.Max(0, capacity)) _observations.RemoveAt(0);
    }

    internal BattleTemporarySkillGrant Add(BattleTemporarySkillGrant grant)
    {
        var added = grant with { GrantId = $"temporary_grant_{checked(++_nextGrantId)}" };
        _grants.Add(added);
        MarkActionPlanChanged();
        return added;
    }

    internal bool Consume(StringName grantId)
    {
        int index = _grants.FindIndex(g => g.GrantId == grantId);
        if (index < 0 || _grants[index].RemainingUses <= 0) return false;
        var grant = _grants[index];
        if (grant.RemainingUses == 1) _grants.RemoveAt(index);
        else _grants[index] = grant with { RemainingUses = grant.RemainingUses - 1 };
        MarkActionPlanChanged();
        return true;
    }

    internal void RemoveInvalid(Func<BattleTemporarySkillGrant, bool> keep)
    {
        if (_grants.RemoveAll(g => !keep(g)) > 0)
            MarkActionPlanChanged();
    }
    internal void Clear()
    {
        _observations.Clear();
        if (_grants.Count == 0)
            return;
        _grants.Clear();
        MarkActionPlanChanged();
    }
    // Called only after the strict codec has validated the complete wire payload.
    internal static BattleTemporarySkillState RestoreValidated(int nextGrantId,
        IEnumerable<BattleObservedSkill> observations, IEnumerable<BattleTemporarySkillGrant> grants)
    {
        var result = new BattleTemporarySkillState { _nextGrantId = nextGrantId };
        result._observations.AddRange(observations);
        result._grants.AddRange(grants);
        return result;
    }

    internal BattleTemporarySkillState Clone()
    {
        var copy = new BattleTemporarySkillState
        {
            _nextGrantId = _nextGrantId,
            _actionPlanRevision = _actionPlanRevision,
        };
        copy._observations.AddRange(_observations);
        copy._grants.AddRange(_grants);
        return copy;
    }

    internal Dictionary<string, object> ToPlainSnapshot() => new(StringComparer.Ordinal)
    {
        ["next_grant_id"] = _nextGrantId,
        ["observations"] = _observations.Select(x => (object)new Dictionary<string, object>
        { ["skill_id"] = x.SkillId.ToString(), ["level"] = x.Level, ["observed_at_tu"] = x.ObservedAtTu }).ToList(),
        ["grants"] = _grants.Select(g => (object)new Dictionary<string, object>
        {
            ["grant_id"] = g.GrantId.ToString(), ["skill_id"] = g.SkillId.ToString(), ["level"] = g.SkillLevel,
            ["remaining_uses"] = g.RemainingUses, ["expires_at_tu"] = g.ExpiresAtTu, ["kind"] = g.Kind.ToString(),
            ["source_binding_id"] = g.SourceBindingId.ToString(), ["source_equipment_instance_id"] = g.SourceEquipmentInstanceId.ToString(),
            ["source_effective_instance_key"] = g.SourceEffectiveInstanceKey.ToString(), ["required_trait_id"] = g.RequiredTraitId.ToString(),
        }).ToList(),
    };

    internal void AppendPreviewSignature(BattlePreviewSignatureWriter writer)
    {
        writer.Append(_nextGrantId);
        writer.BeginSequence();
        foreach (BattleObservedSkill observation in _observations)
        {
            writer.Append(observation.SkillId);
            writer.Append(observation.Level);
            writer.Append(observation.ObservedAtTu);
        }
        writer.EndSequence();
        writer.BeginSequence();
        foreach (BattleTemporarySkillGrant grant in _grants)
        {
            writer.Append(grant.GrantId);
            writer.Append(grant.SkillId);
            writer.Append(grant.SkillLevel);
            writer.Append(grant.RemainingUses);
            writer.Append(grant.ExpiresAtTu);
            writer.Append((int)grant.Kind);
            writer.Append(grant.SourceBindingId);
            writer.Append(grant.SourceEquipmentInstanceId);
            writer.Append(grant.SourceEffectiveInstanceKey);
            writer.Append(grant.RequiredTraitId);
        }
        writer.EndSequence();
    }

    private void MarkActionPlanChanged() =>
        _actionPlanRevision = unchecked(_actionPlanRevision + 1);
}

public partial class BattleUnitState
{
    private BattleTemporarySkillState _temporarySkills = new();
    internal BattleTemporarySkillState TemporarySkills
    {
        get => _temporarySkills;
        set => _temporarySkills = value;
    }
}
