using System;
using System.Collections.Generic;

public sealed class ExplorationToolSnapshot
{
    public static readonly ExplorationToolSnapshot Empty = new();

    public WorldWeatherSnapshot CurrentWeather { get; init; } = WorldWeatherSnapshot.Unknown;
    public bool CanForecastWeather { get; init; }
    public IReadOnlyList<WorldWeatherSnapshot> WeatherForecast { get; init; } =
        Array.Empty<WorldWeatherSnapshot>();
    public IReadOnlyList<AbilityCheckEquipmentBonus> AbilityCheckBonuses { get; init; } =
        Array.Empty<AbilityCheckEquipmentBonus>();
}
