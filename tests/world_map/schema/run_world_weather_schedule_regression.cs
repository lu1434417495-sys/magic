using System.Collections.Generic;
using Godot;

public partial class run_world_weather_schedule_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        TestScheduleIsDeterministicAndSegmented();
        TestForecastMatchesDirectQueries();
        TestClosedLocationsFailClosed();
        TestDistributionIncludesAllKinds();
        RequestTestExit(_test.Finish("World weather schedule regression"));
    }

    private void TestScheduleIsDeterministicAndSegmented()
    {
        _test.Eq(
            WorldWeatherScheduleService.WorldStepsPerDay,
            WorldTimeSystem.StepsPerDay,
            "天气预测日长必须复用正式世界时间的一日步数。"
        );
        WorldWeatherQuery query = OutdoorQuery(seed: 9317, coord: new Vector2I(17, 9), step: 6);
        WorldWeatherSnapshot first = WorldWeatherScheduleService.Resolve(query);
        WorldWeatherSnapshot repeated = WorldWeatherScheduleService.Resolve(query);
        WorldWeatherSnapshot sameSegment = WorldWeatherScheduleService.Resolve(
            query.WithWorldStep(8)
        );

        _test.Eq(first.Kind, repeated.Kind, "同 seed/区域/step 的天气必须稳定。 ");
        _test.Eq(first.Kind, sameSegment.Kind, "同一 3-step 天气段必须保持同种天气。 ");
        _test.Eq(first.RegionCoord, new Vector2I(2, 1), "世界区域应按 8x8 格划分。 ");
        _test.Eq(first.SegmentIndex, 2, "第 6–8 步应属于第 2 个天气段。 ");
    }

    private void TestForecastMatchesDirectQueries()
    {
        WorldWeatherQuery query = OutdoorQuery(seed: 77, coord: new Vector2I(4, 4), step: 14);
        IReadOnlyList<WorldWeatherSnapshot> forecast =
            WorldWeatherScheduleService.ForecastNextSteps(query);
        _test.Eq(forecast.Count, 15, "天气预测应精确覆盖未来 15 个世界步。 ");
        for (int index = 0; index < forecast.Count; index++)
        {
            int expectedStep = query.WorldStep + index + 1;
            WorldWeatherSnapshot direct = WorldWeatherScheduleService.Resolve(
                query.WithWorldStep(expectedStep)
            );
            _test.Eq(forecast[index].WorldStep, expectedStep, "预测步序必须连续。 ");
            _test.Eq(
                forecast[index].Kind,
                direct.Kind,
                "只读预测必须与同一正式时间表的直接查询一致。 "
            );
            IReadOnlyList<StringName> battleTags =
                GameRuntimeFacade.BuildWorldBattleEnvironmentTags(
                    query.WorldSeed,
                    query.WorldCoord,
                    query.TerrainTag,
                    expectedStep,
                    query.LocationKind
                );
            _test.Eq(
                string.Join(",", battleTags),
                string.Join(",", direct.EnvironmentTags),
                "预测步与同 seed/coord/step 的正式战斗环境标签必须完全一致。"
            );
        }
    }

    private void TestClosedLocationsFailClosed()
    {
        foreach (
            WorldWeatherLocationKind location in new[]
            {
                WorldWeatherLocationKind.Unknown,
                WorldWeatherLocationKind.Indoors,
                WorldWeatherLocationKind.Underground,
            }
        )
        {
            for (int seed = 1; seed <= 100; seed++)
            {
                WorldWeatherSnapshot weather = WorldWeatherScheduleService.Resolve(
                    new WorldWeatherQuery
                    {
                        WorldSeed = seed,
                        WorldCoord = new Vector2I(8, 8),
                        WorldStep = seed,
                        TerrainTag = "underground",
                        LocationKind = location,
                    }
                );
                _test.Eq(
                    weather.Kind,
                    WorldWeatherKind.Clear,
                    "未知/室内/地下位置必须 fail-closed，不生成自然雷暴。 "
                );
                _test.False(weather.AllowsNaturalWeather, "封闭位置不得声明自然天气有效。 ");
            }
        }
    }

    private void TestDistributionIncludesAllKinds()
    {
        HashSet<WorldWeatherKind> kinds = new();
        for (int seed = 1; seed <= 512; seed++)
        {
            kinds.Add(
                WorldWeatherScheduleService.Resolve(
                    OutdoorQuery(seed, new Vector2I(seed % 32, seed % 17), seed % 45)
                ).Kind
            );
        }
        _test.True(kinds.Contains(WorldWeatherKind.Clear), "固定分布应能产生晴天。 ");
        _test.True(kinds.Contains(WorldWeatherKind.Rain), "固定分布应能产生雨天。 ");
        _test.True(kinds.Contains(WorldWeatherKind.Thunderstorm), "固定分布应能产生雷暴。 ");
    }

    private static WorldWeatherQuery OutdoorQuery(long seed, Vector2I coord, int step) =>
        new()
        {
            WorldSeed = seed,
            WorldCoord = coord,
            WorldStep = step,
            TerrainTag = "overworld",
            LocationKind = WorldWeatherLocationKind.Outdoors,
        };
}
