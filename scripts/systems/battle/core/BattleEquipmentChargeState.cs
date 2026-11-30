using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentChargeToken(long Sequence, string SourceKey, long ReadyActivation);
internal sealed class BattleEquipmentChargePool
{
    internal int Capacity;
    internal List<BattleEquipmentChargeToken> Tokens = new();
    internal BattleEquipmentChargePool Clone() => new() { Capacity = Capacity, Tokens = new(Tokens) };
}
internal sealed class BattleEquipmentMeleeCommandState
{
    internal long CommandId;
    internal StringName PoolId = "";
    internal HashSet<long> CandidateSequences = new();
    internal bool Discharging;
    internal string DischargeSourceKey = "";
    internal string BurstSourceKey = "";
    internal StringName BurstModifierId = "";
    internal int BurstRemaining;
    internal BattleEquipmentMeleeCommandState Clone() => new()
    {
        CommandId = CommandId, PoolId = PoolId, CandidateSequences = new(CandidateSequences),
        Discharging = Discharging, DischargeSourceKey = DischargeSourceKey,
        BurstSourceKey = BurstSourceKey, BurstModifierId = BurstModifierId, BurstRemaining = BurstRemaining,
    };
}
internal sealed class BattleEquipmentChargeState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "equipment_charge_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentChargeState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        Pools.Clear();
        NextMoveChargeTu.Clear();
        Commands.Clear();
        ChargeOpportunitySourceKeys.Clear();
        BattleStartProcessed = false;
        Activation = 0;
        NextSequence = 1;
        NextPackageId = 1;
        NextCommandId = 1;
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    // Empty charge ledgers are frequent in detached AI previews. Stream their scalar
    // state directly; retain the established projection for the uncommon nested ledgers.
    internal void AppendPreviewSignature(BattlePreviewSignatureWriter writer)
    {
        writer.Append(BattleStartProcessed);
        writer.Append(Activation);
        writer.Append(NextPackageId);
        writer.Append(NextSequence);
        writer.Append(NextCommandId);
        bool hasLedger = Pools.Count != 0 || NextMoveChargeTu.Count != 0 || Commands.Count != 0
            || ChargeOpportunitySourceKeys.Count != 0;
        writer.Append(hasLedger);
        if (hasLedger)
            writer.AppendValue(ToPlainSnapshot());
    }

    internal Dictionary<StringName, BattleEquipmentChargePool> Pools { get; } = new();
    internal Dictionary<StringName, int> NextMoveChargeTu { get; } = new();
    internal List<BattleEquipmentMeleeCommandState> Commands { get; } = new();
    internal HashSet<string> ChargeOpportunitySourceKeys { get; } =
        new(StringComparer.Ordinal);
    internal bool BattleStartProcessed { get; set; }
    internal long Activation { get; private set; }
    internal long NextSequence { get; private set; } = 1;
    internal long NextPackageId { get; private set; } = 1;
    internal long AllocatePackageId() => NextPackageId++;
    internal long NextCommandId { get; private set; } = 1;
    internal BattleEquipmentMeleeCommandState CurrentCommand => Commands.Count == 0 ? null : Commands[^1];
    internal int Available(StringName poolId) => Pools.TryGetValue(poolId, out var pool)
        ? pool.Tokens.Count(t => t.ReadyActivation <= Activation) : 0;
    internal int Pending(StringName poolId) => Pools.TryGetValue(poolId, out var pool)
        ? pool.Tokens.Count(t => t.ReadyActivation > Activation) : 0;
    internal void ActivationStarted() => Activation++;
    internal bool Add(StringName poolId, int capacity, string sourceKey, bool delayed)
    {
        if (!Pools.TryGetValue(poolId, out var pool)) Pools.Add(poolId, pool = new());
        pool.Capacity = capacity;
        if (pool.Tokens.Count >= capacity) return false;
        pool.Tokens.Add(new(NextSequence++, sourceKey, Activation + (delayed ? 1 : 0)));
        return true;
    }
    internal void Fill(StringName poolId, int capacity, string sourceKey)
    {
        if (!Pools.TryGetValue(poolId, out var pool)) Pools.Add(poolId, pool = new());
        for (int i = 0; i < pool.Tokens.Count; i++)
            pool.Tokens[i] = pool.Tokens[i] with { ReadyActivation = Math.Min(pool.Tokens[i].ReadyActivation, Activation) };
        while (Add(poolId, capacity, sourceKey, false)) { }
    }
    internal bool ConsumeFrozenCandidate(BattleEquipmentMeleeCommandState command)
    {
        if (!Pools.TryGetValue(command.PoolId, out var pool)) return false;
        var token = pool.Tokens.Where(t => t.ReadyActivation <= Activation && command.CandidateSequences.Contains(t.Sequence))
            .OrderBy(t => t.ReadyActivation).ThenBy(t => t.Sequence).FirstOrDefault();
        return token != null && pool.Tokens.Remove(token);
    }
    internal long Push(BattleEquipmentMeleeCommandState command)
    {
        command.CommandId = NextCommandId++;
        Commands.Add(command);
        return command.CommandId;
    }
    internal void End(long commandId) => Commands.RemoveAll(c => c.CommandId == commandId);
    internal void GrantChargeOpportunity(string sourceKey)
    {
        if (!string.IsNullOrEmpty(sourceKey))
            ChargeOpportunitySourceKeys.Add(sourceKey);
    }
    internal bool TryConsumeChargeOpportunity(
        IReadOnlySet<string> activeSourceKeys,
        out string sourceKey
    )
    {
        sourceKey = ChargeOpportunitySourceKeys
            .Where(key => activeSourceKeys?.Contains(key) == true)
            .OrderBy(key => key, StringComparer.Ordinal)
            .FirstOrDefault() ?? "";
        return sourceKey.Length > 0 && ChargeOpportunitySourceKeys.Remove(sourceKey);
    }
    internal void ClearChargeOpportunities() => ChargeOpportunitySourceKeys.Clear();
    internal void RemoveSource(string sourceKey)
    {
        foreach (var pool in Pools.Values) pool.Tokens.RemoveAll(t => t.SourceKey == sourceKey);
        foreach (var command in Commands)
        {
            if (command.DischargeSourceKey == sourceKey) { command.Discharging = false; command.PoolId = ""; }
            if (command.BurstSourceKey == sourceKey) command.BurstRemaining = 0;
        }
        ChargeOpportunitySourceKeys.Remove(sourceKey);
    }
    internal void ClearTransient() { Pools.Clear(); Commands.Clear(); ChargeOpportunitySourceKeys.Clear(); }
    internal BattleEquipmentChargeState Clone()
    {
        var clone = new BattleEquipmentChargeState { BattleStartProcessed = BattleStartProcessed,
            Activation = Activation, NextSequence = NextSequence, NextPackageId = NextPackageId, NextCommandId = NextCommandId };
        foreach (var p in Pools) clone.Pools.Add(p.Key,p.Value.Clone());
        foreach (var p in NextMoveChargeTu) clone.NextMoveChargeTu.Add(p.Key,p.Value);
        foreach (var c in Commands) clone.Commands.Add(c.Clone());
        foreach (string key in ChargeOpportunitySourceKeys) clone.ChargeOpportunitySourceKeys.Add(key);
        return clone;
    }
    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    {
        ["battle_start_processed"] = BattleStartProcessed, ["activation"] = Activation,
        ["next_package_id"] = NextPackageId, ["next_sequence"] = NextSequence, ["next_command_id"] = NextCommandId,
        ["pools"] = Pools.OrderBy(p => p.Key.ToString(),StringComparer.Ordinal).Select(p => (object)new Dictionary<string,object>
        {
            ["pool_id"] = p.Key.ToString(), ["capacity"] = p.Value.Capacity,
            ["tokens"] = p.Value.Tokens.Select(t => (object)new Dictionary<string,object>
            { ["sequence"] = t.Sequence, ["source_key"] = t.SourceKey, ["ready_activation"] = t.ReadyActivation }).ToList(),
        }).ToList(),
        ["move_cooldowns"] = NextMoveChargeTu.ToDictionary(p => p.Key.ToString(),p => (object)p.Value),
        ["charge_opportunity_sources"] = ChargeOpportunitySourceKeys.OrderBy(x => x, StringComparer.Ordinal).Select(x => (object)x).ToList(),
        ["commands"] = Commands.Select(c => (object)new Dictionary<string,object>
        {
            ["id"] = c.CommandId, ["pool_id"] = c.PoolId.ToString(), ["discharging"] = c.Discharging,
            ["discharge_source"] = c.DischargeSourceKey, ["burst_source"] = c.BurstSourceKey,
            ["burst_id"] = c.BurstModifierId.ToString(), ["burst_remaining"] = c.BurstRemaining,
            ["candidates"] = c.CandidateSequences.OrderBy(x => x).Select(x => (object)x).ToList(),
        }).ToList(),
    };
}
public partial class BattleUnitState
{
    internal BattleEquipmentChargeState EquipmentChargeState { get; set; } = new();
}
