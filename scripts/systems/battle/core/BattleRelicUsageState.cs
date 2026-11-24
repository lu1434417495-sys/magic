using System.Collections.Generic;

/// <summary>Battle-local relic consumption, independent of AI decision memory.</summary>
public sealed class BattleRelicUsageState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "relic_usage";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.RelicUsage = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() { }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => Clone();

    public bool ReverseFateUsed { get; set; }
    public bool BlackStarWedgeUsed { get; set; }

    public BattleRelicUsageState Clone() => (BattleRelicUsageState)MemberwiseClone();

    internal Dictionary<string, object> ToPlainSnapshot() => new()
    {
        ["reverse_fate_used"] = ReverseFateUsed,
        ["black_star_wedge_used"] = BlackStarWedgeUsed,
    };
}
