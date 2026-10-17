using System;
using System.Collections.Generic;
using Godot;

public sealed partial class GameRuntimeFacade
{
    private static readonly StringName OverworldTerrainTag = "overworld";
    private static readonly StringName UnknownSubmapTerrainTag = "unknown_submap";

    public WorldWeatherSnapshot GetCurrentWorldWeather() =>
        WorldWeatherScheduleService.Resolve(BuildCurrentWorldWeatherQuery());

    public string GetCurrentWorldWeatherSummaryText()
    {
        WorldWeatherSnapshot weather = GetCurrentWorldWeather();
        string locationNote = weather.AllowsNaturalWeather ? "" : "（当前位置无自然天气）";
        return $"当前天气：{weather.DisplayName}{locationNote}";
    }

    public IReadOnlyList<StringName> GetCurrentWorldEnvironmentTagsTyped() =>
        GetCurrentWorldWeather().EnvironmentTags;

    public static IReadOnlyList<StringName> BuildWorldBattleEnvironmentTags(
        long worldSeed,
        Vector2I worldCoord,
        StringName terrainTag,
        int worldStep,
        WorldWeatherLocationKind locationKind
    ) =>
        WorldWeatherScheduleService.ResolveEnvironmentTags(
            new WorldWeatherQuery
            {
                WorldSeed = worldSeed,
                WorldCoord = worldCoord,
                TerrainTag = terrainTag,
                WorldStep = worldStep,
                LocationKind = locationKind,
            }
        );

    public ExplorationToolSnapshot GetExplorationToolSnapshot(StringName memberId)
    {
        EquipmentExplorationModifierSnapshot modifiers = ResolveExplorationModifiers(memberId);
        WorldWeatherQuery query = BuildCurrentWorldWeatherQuery();
        return new ExplorationToolSnapshot
        {
            CurrentWeather = WorldWeatherScheduleService.Resolve(query),
            CanForecastWeather = modifiers.HasWeatherForecast,
            WeatherForecast = modifiers.HasWeatherForecast
                ? WorldWeatherScheduleService.ForecastNextSteps(query)
                : Array.Empty<WorldWeatherSnapshot>(),
            AbilityCheckBonuses = modifiers.AbilityCheckBonuses,
        };
    }

    public AbilityCheckResult RunManualAbilityCheck(
        StringName memberId,
        AbilityCheckKind checkKind,
        int difficultyClass,
        IAbilityCheckD20Roller roller = null
    )
    {
        PartyMemberState member = _party_state?.GetMemberState(memberId);
        if (member == null || checkKind == AbilityCheckKind.Unknown || difficultyClass < 1)
            return AbilityCheckResult.Invalid;

        EquipmentExplorationModifierSnapshot modifiers =
            ResolveExplorationModifiers(member.member_id);
        return AbilityCheckService.Resolve(
            checkKind,
            difficultyClass,
            GetMemberAttributeSnapshot(member.member_id),
            modifiers.AbilityCheckBonuses,
            GetCurrentWorldEnvironmentTagsTyped(),
            roller
        );
    }

    private WorldWeatherQuery BuildCurrentWorldWeatherQuery()
    {
        bool isSubmap = _world_map_data_context?.IsSubmapActive() == true;
        return new WorldWeatherQuery
        {
            WorldSeed = _world_map_data_context?.ActiveRuntimeData?.MapSeed ?? 1L,
            WorldCoord = _player_coord,
            WorldStep = GetWorldStep(),
            TerrainTag = isSubmap ? UnknownSubmapTerrainTag : OverworldTerrainTag,
            LocationKind = isSubmap
                ? WorldWeatherLocationKind.Unknown
                : WorldWeatherLocationKind.Outdoors,
        };
    }

    private EquipmentExplorationModifierSnapshot ResolveExplorationModifiers(
        StringName memberId
    )
    {
        PartyMemberState member = _party_state?.GetMemberState(memberId);
        GameContentCatalog catalog = GetContentCatalogTyped();
        if (member?.equipment_state == null || catalog == null || _character_management == null)
            return EquipmentExplorationModifierSnapshot.Empty;

        return EquipmentExplorationModifierResolver.Resolve(
            _character_management.BuildEffectiveTraitProjectionForEquipmentView(
                member.member_id,
                member.equipment_state
            ),
            member.equipment_state,
            catalog.GetEquipmentAbilityBindingDefinitionsTyped(),
            catalog.GetTraitDefsTyped(),
            catalog.GetItemDefsTyped()
        );
    }
}
