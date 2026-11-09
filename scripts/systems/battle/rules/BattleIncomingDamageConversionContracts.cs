using System.Collections.Generic;
using Godot;

internal sealed class BattleIncomingDamageConversionContext
{
    public BattleUnitState SourceUnit { get; init; }
    public BattleUnitState TargetUnit { get; init; }
    public BattleState BattleState { get; init; }
    public StringName SkillId { get; init; } = "";
    public StringName DamageTag { get; init; } = "";
    public BattleDamageOriginKind DamageOriginKind { get; init; }
    public bool IsPreview { get; init; }
}

internal sealed class BattleIncomingDamageConversionCandidate
{
    public string SourceKey { get; init; } = "";
    public StringName BindingId { get; init; } = "";
    public StringName EquipmentInstanceId { get; init; } = "";
    public EquipmentIncomingDamageConversionDefinition Definition { get; init; }
}

internal interface IBattleEquipmentIncomingDamageConversionQuery
{
    // Presence is independent of the current segment's tag/origin and usage.
    // Preview must remain read-only after a source becomes unavailable.
    bool HasIncomingDamageConversionSource(BattleUnitState targetUnit);

    IReadOnlyList<BattleIncomingDamageConversionCandidate> CollectIncomingDamageConversions(
        BattleIncomingDamageConversionContext context
    );
}

internal interface IBattleEquipmentIncomingDamageConversionSink
{
    bool TryPrepareIncomingDamageConversion(
        BattleIncomingDamageConversionContext context,
        BattleIncomingDamageConversionCandidate candidate
    );

    bool CommitPreparedIncomingDamageConversion(
        BattleIncomingDamageConversionContext context,
        BattleIncomingDamageConversionCandidate candidate
    );

    bool TryCommitIncomingDamageConversion(
        BattleIncomingDamageConversionContext context,
        BattleIncomingDamageConversionCandidate candidate
    );

    // This method accepts detached preview owners only. It consumes the chosen
    // successful branch's usage without rolling or touching the real battle.
    bool ApplyIncomingDamageConversionPreviewUsage(
        BattleIncomingDamageConversionContext context,
        BattleIncomingDamageConversionCandidate candidate
    );
}

// Owned by one original damage segment. Query consumers share gate outcomes
// across the original and converted type without persisting a runtime cache.
internal sealed class BattleIncomingDamageConversionRollSnapshot
{
    public Dictionary<string, bool> RollResults { get; } = new(System.StringComparer.Ordinal);

    public bool GetOrEvaluate(string key, System.Func<bool> evaluate)
    {
        if (!RollResults.TryGetValue(key, out bool result))
            RollResults.Add(key, result = evaluate());
        return result;
    }

    public bool GetOrEvaluatePreview(string key, int successBasisPoints)
    {
        if (RollResults.TryGetValue(key, out bool result)) return result;
        int chance = System.Math.Clamp(successBasisPoints, 0, 10000);
        if (chance == 0 || chance == 10000)
        {
            RollResults.Add(key, chance == 10000);
            return chance == 10000;
        }
        throw new BattleIncomingDamageConversionGateBranchRequest(key, chance);
    }

    public BattleIncomingDamageConversionRollSnapshot Fork(string key, bool success)
    {
        var fork = new BattleIncomingDamageConversionRollSnapshot();
        foreach (var entry in RollResults) fork.RollResults.Add(entry.Key, entry.Value);
        fork.RollResults[key] = success;
        return fork;
    }
}

internal sealed class BattleIncomingDamageConversionGateBranchRequest : System.Exception
{
    public string GateKey { get; }
    public int SuccessBasisPoints { get; }
    public BattleIncomingDamageConversionGateBranchRequest(string gateKey, int successBasisPoints)
    {
        GateKey = gateKey;
        SuccessBasisPoints = successBasisPoints;
    }
}
