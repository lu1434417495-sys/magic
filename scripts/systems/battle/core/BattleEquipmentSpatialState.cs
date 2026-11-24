using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentSpatialSource(string Key, string BudgetKey, StringName BindingId,
    EquipmentSpatialProfileDefinition Profile, StringName EquipmentInstanceId);
internal sealed record BattleSpatialPermission(string SourceKey, int ExpiresAtTu, bool Form, int StartedAtTu,
    int WallEdgesRemaining, int ChecksProcessed);
internal sealed record BattleSpatialAuraGrant(StringName SourceUnitId, string SourceKey, int ExpiresAtTu, StringName StatusId);
internal enum BattleTeleportReason { Unknown, SelfVoluntary, ReactionVoluntary, AllyAccepted, EnemyForced, Banishment, Swap }
internal readonly record struct BattleSuccessfulTeleportFact(long DisplacementId, StringName UnitId,
    BattleTeleportReason Reason, Vector2I Origin, Vector2I CommittedLanding, Vector2I FinalPosition,
    bool PositionCommitted, bool AliveAfterReactions, bool SourceQualified);

internal sealed class BattleEquipmentSpatialState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "equipment_spatial_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentSpatialState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        ClearSources();
        Uses.Clear();
        Cooldowns.Clear();
        ReactionEnabled.Clear();
        AttemptedRootActions.Clear();
        PublishedTeleports.Clear();
        EvaluatedAtTu = 0;
        NextDisplacementId = 0;
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal IReadOnlyList<BattleEquipmentSpatialSource> Sources { get; set; } = Array.Empty<BattleEquipmentSpatialSource>();
    internal Dictionary<string, int> Uses { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, int> Cooldowns { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, bool> ReactionEnabled { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, BattleSpatialPermission> Permissions { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, BattleSpatialAuraGrant> AuraGrants { get; } = new(StringComparer.Ordinal);
    internal HashSet<long> AttemptedRootActions { get; } = new();
    internal HashSet<long> PublishedTeleports { get; } = new();
    internal int EvaluatedAtTu { get; set; }
    internal long NextDisplacementId { get; set; }
    internal int SpellEmpowermentExpiresAtTu { get; set; }
    internal int SpellEmpowermentPercent { get; set; }
    internal string SpellEmpowermentSourceKey { get; set; } = "";
    internal void ClearSources()
    {
        Sources = Array.Empty<BattleEquipmentSpatialSource>();
        Permissions.Clear();
        AuraGrants.Clear();
        SpellEmpowermentExpiresAtTu = SpellEmpowermentPercent = 0;
        SpellEmpowermentSourceKey = "";
    }
    internal BattleEquipmentSpatialState Clone()
    {
        var copy = new BattleEquipmentSpatialState { Sources = Sources.ToArray(), NextDisplacementId = NextDisplacementId, EvaluatedAtTu = EvaluatedAtTu,
            SpellEmpowermentExpiresAtTu = SpellEmpowermentExpiresAtTu, SpellEmpowermentPercent = SpellEmpowermentPercent,
            SpellEmpowermentSourceKey = SpellEmpowermentSourceKey };
        foreach (var x in Uses) copy.Uses.Add(x.Key, x.Value);
        foreach (var x in Cooldowns) copy.Cooldowns.Add(x.Key, x.Value);
        foreach (var x in ReactionEnabled) copy.ReactionEnabled.Add(x.Key, x.Value);
        foreach (var x in Permissions) copy.Permissions.Add(x.Key, x.Value with { });
        foreach (var x in AuraGrants) copy.AuraGrants.Add(x.Key, x.Value with { });
        copy.AttemptedRootActions.UnionWith(AttemptedRootActions);
        copy.PublishedTeleports.UnionWith(PublishedTeleports);
        return copy;
    }
    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    {
        ["sources"] = Sources.Select(s => (object)new object[] { s.Key, s.BudgetKey, s.BindingId.ToString(), s.Profile.ProfileId.ToString(), s.Profile.GroupId.ToString(), (int)s.Profile.Kind,
            s.Profile.ActivationSkillId.ToString(), s.Profile.EndSkillId.ToString(), s.Profile.StatusId.ToString(), s.Profile.DurationTu,
            s.Profile.CooldownTu, s.Profile.Radius, s.Profile.UsesPerBattle, s.Profile.CheckIntervalTu, s.Profile.SaveDc,
            s.Profile.CheckStatusDurationTu, s.Profile.DamagePercent, s.EquipmentInstanceId.ToString() }).ToArray(),
        ["uses"] = Uses.OrderBy(p => p.Key).Select(p => (object)new object[] { p.Key, p.Value }).ToArray(),
        ["cooldowns"] = Cooldowns.OrderBy(p => p.Key).Select(p => (object)new object[] { p.Key, p.Value }).ToArray(),
        ["reaction_enabled"] = ReactionEnabled.OrderBy(p => p.Key).Select(p => (object)new object[] { p.Key, p.Value }).ToArray(),
        ["permissions"] = Permissions.OrderBy(p => p.Key).Select(p => (object)new object[] { p.Key, p.Value.SourceKey, p.Value.ExpiresAtTu, p.Value.Form, p.Value.StartedAtTu, p.Value.WallEdgesRemaining, p.Value.ChecksProcessed }).ToArray(),
        ["aura_grants"] = AuraGrants.OrderBy(p => p.Key).Select(p => (object)new object[] { p.Key, p.Value.SourceUnitId.ToString(), p.Value.SourceKey, p.Value.ExpiresAtTu, p.Value.StatusId.ToString() }).ToArray(),
        ["attempted_roots"] = AttemptedRootActions.OrderBy(x => x).Select(x => (object)x).ToArray(),
        ["published_teleports"] = PublishedTeleports.OrderBy(x => x).Select(x => (object)x).ToArray(),
        ["evaluated_at_tu"] = EvaluatedAtTu, ["next_displacement"] = NextDisplacementId, ["spell_expiry"] = SpellEmpowermentExpiresAtTu,
        ["spell_percent"] = SpellEmpowermentPercent, ["spell_source"] = SpellEmpowermentSourceKey,
    };
}

public partial class BattleUnitState
{
    internal BattleEquipmentSpatialState EquipmentSpatialState { get; set; } = new();
}
