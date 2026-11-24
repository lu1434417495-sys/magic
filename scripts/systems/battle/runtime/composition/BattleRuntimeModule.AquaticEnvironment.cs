using System;

public sealed partial class BattleRuntimeModule
{
    internal BattleAquaticEnvironmentFacts GetAquaticEnvironmentFacts(
        BattleUnitState unit
    )
    {
        int now = Math.Max(_state?.timeline?.current_tu ?? 0, 0);
        return BattleAquaticEnvironmentRules.Evaluate(
            _state,
            unit,
            GetEquipmentRitualRuntime()?.HasActiveUnderwaterBreathing(unit, now) == true
        );
    }
}
