using Godot;

internal readonly record struct BattleAquaticEnvironmentFacts(
    bool IsUnderwater,
    bool HasWaterPressure,
    bool CanBreatheUnderwater,
    bool IsWaterPressureAdapted
)
{
    internal bool HasBreathingRestriction => IsUnderwater && !CanBreatheUnderwater;

    internal bool HasWaterPressureRestriction =>
        IsUnderwater && HasWaterPressure && !IsWaterPressureAdapted;
}

internal static class BattleAquaticEnvironmentRules
{
    internal static readonly StringName UnderwaterEnvironmentTag = "underwater";
    internal static readonly StringName WaterPressureEnvironmentTag = "water_pressure";
    private static readonly StringName WaterPressureAdaptedMovementTag =
        "water_pressure_adapted";

    internal static BattleAquaticEnvironmentFacts Evaluate(
        BattleState state,
        BattleUnitState unit,
        bool hasTemporaryUnderwaterBreathing
    )
    {
        BattleEnvironmentSnapshot environment = state?.GetEnvironmentSnapshot();
        bool isUnderwater = environment?.HasGlobalTag(UnderwaterEnvironmentTag) == true;
        bool hasWaterPressure =
            environment?.HasGlobalTag(WaterPressureEnvironmentTag) == true;
        return new BattleAquaticEnvironmentFacts(
            isUnderwater,
            hasWaterPressure,
            hasTemporaryUnderwaterBreathing,
            unit?.HasMovementTag(WaterPressureAdaptedMovementTag) == true
        );
    }

}
