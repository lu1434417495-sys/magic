using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_movement_aura_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        ProcessFrame += RunOnFirstProcessFrame;
    }

    private void RunOnFirstProcessFrame()
    {
        ProcessFrame -= RunOnFirstProcessFrame;
        try
        {
            TestAuraUsesEveryPathEdgeOriginAndStopsImmediately();
            TestSlowCategoryUsesMaximumAndOtherGroupsRemainIndependent();
            TestIceAndSnowExemptionOnlyRemovesMatchingTerrainSurcharge();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Equipment movement aura regression"));
    }

    private void TestAuraUsesEveryPathEdgeOriginAndStopsImmediately()
    {
        using Fixture fixture = Fixture.Build();
        fixture.Query.AuraEnabled = true;

        IReadOnlyList<Vector2I> path = new[]
        {
            new Vector2I(2, 0),
            new Vector2I(3, 0),
            new Vector2I(4, 0),
            new Vector2I(5, 0),
        };
        _test.Eq(
            fixture.Runtime._movement_service.GetMovePathCost(fixture.Mover, path),
            4,
            "光环覆盖边起点时，离开半径的第一步仍应支付 +1，下一步立即恢复。"
        );

        BattleMovePathResult preview = fixture.Runtime._movement_service.ResolveMovePathResultTyped(
            fixture.Mover,
            new Vector2I(5, 0)
        );
        _test.True(preview.Allowed, "四点移动力应足够沿直线路径走出光环。 ");
        _test.Eq(preview.Cost, 4, "路径预览应使用逐边光环费用。 ");
        _test.Eq(
            fixture.Runtime._ai_move_query_cost_callback(
                fixture.Mover.unit_id,
                new Vector2I(2, 0),
                new Vector2I(3, 0)
            ),
            2,
            "AI 路径回调应在边起点仍位于半径内时计算 +1。"
        );
        _test.Eq(
            fixture.Runtime._ai_move_query_cost_callback(
                fixture.Mover.unit_id,
                new Vector2I(3, 0),
                new Vector2I(4, 0)
            ),
            1,
            "AI 路径回调应在边起点离开半径后立即停止加耗。"
        );

        using (var batch = new BattleEventBatch())
        {
            fixture.Runtime._movement_service.HandleMoveCommand(
                fixture.Mover,
                new BattleCommand
                {
                    command_type = "move",
                    unit_id = fixture.Mover.unit_id,
                    target_coord = new Vector2I(5, 0),
                },
                batch
            );
        }
        _test.Eq(fixture.Mover.GetAnchorCoord(), new Vector2I(5, 0), "正式移动应到达预览终点。 ");
        _test.Eq(fixture.Mover.GetCurrentMovePoints(), 0, "正式移动应支付与预览相同的四点费用。 ");

        fixture.ResetMover(new Vector2I(2, 0), movePoints: 6);
        fixture.Source.SetCurrentHp(0);
        _test.Eq(
            fixture.Runtime._movement_service.GetMovePathCost(fixture.Mover, path),
            3,
            "光环来源死亡后下一次查询应立即消失。"
        );
        fixture.Source.SetCurrentHp(100);
        fixture.Query.AuraEnabled = false;
        _test.Eq(
            fixture.Runtime._movement_service.GetMovePathCost(fixture.Mover, path),
            3,
            "卸装或投影刷新移除能力后下一次查询应立即消失。"
        );
    }

    private void TestSlowCategoryUsesMaximumAndOtherGroupsRemainIndependent()
    {
        using Fixture fixture = Fixture.Build();
        fixture.Query.AuraEnabled = true;
        fixture.Mover.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = "slow",
                duration = 60,
                power = 1,
                stacks = 1,
            }
        );

        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(2, 0),
                new Vector2I(3, 0)
            ),
            2,
            "普通 slow 与同类 +1 光环应取最大值，不能叠成每格 +2。"
        );

        fixture.Query.IncludeIndependentAura = true;
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(2, 0),
                new Vector2I(3, 0)
            ),
            3,
            "未声明与 slow 互斥的独立移动费用组仍应正常相加。"
        );
    }

    private void TestIceAndSnowExemptionOnlyRemovesMatchingTerrainSurcharge()
    {
        using Fixture fixture = Fixture.Build();
        fixture.State.GetCell(new Vector2I(3, 0)).base_terrain = "snow";
        fixture.State.GetCell(new Vector2I(4, 0)).base_terrain = "mud";
        fixture.State.GetCell(new Vector2I(5, 0)).base_terrain = "ice";

        _test.Eq(BattleTerrainRules.NormalizeTerrainId("snow"), new StringName("snow"), "snow 应是正式地形 id。 ");
        _test.Eq(BattleTerrainRules.GetBaseMoveCost("snow"), 2, "积雪基础移动费用应为 2。 ");
        _test.Eq(BattleTerrainRules.GetBaseMoveCost("ice"), 1, "本次不能擅改既有冰层基础费用。 ");
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(2, 0),
                new Vector2I(3, 0)
            ),
            2,
            "没有豁免时积雪应保留一格基础费用和一点地形加耗。"
        );

        fixture.Query.ExemptionEnabled = true;
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(2, 0),
                new Vector2I(3, 0)
            ),
            1,
            "冰雪豁免只能移除积雪超过基础一格的地形加耗。"
        );
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(3, 0),
                new Vector2I(4, 0)
            ),
            2,
            "冰雪豁免不能移除泥地加耗。"
        );

        BattleCellState snowCell = fixture.State.GetCell(new Vector2I(3, 0));
        snowCell.timed_terrain_effects.Add(BuildMovementField("snow", 2));
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(2, 0),
                new Vector2I(3, 0)
            ),
            1,
            "明确标记为 snow 的 timed terrain surcharge 也应被豁免。"
        );
        snowCell.timed_terrain_effects.Add(BuildMovementField("arrow_rain_suppression", 1));
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(2, 0),
                new Vector2I(3, 0)
            ),
            2,
            "冰雪格上的其他 timed terrain 加耗不能被冰雪豁免。"
        );

        BattleCellState iceCell = fixture.State.GetCell(new Vector2I(5, 0));
        iceCell.timed_terrain_effects.Add(BuildMovementField("ice", 1));
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(4, 0),
                new Vector2I(5, 0)
            ),
            1,
            "ice 的明确 timed surcharge 应被豁免，同时保留基础一格费用。"
        );

        fixture.Mover.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = "slow",
                duration = 60,
                power = 1,
                stacks = 1,
            }
        );
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                fixture.Mover,
                new Vector2I(2, 0),
                new Vector2I(3, 0)
            ),
            3,
            "其他 timed terrain 加耗与 slow 状态费用都必须保留。"
        );
    }

    private static BattleTerrainEffectState BuildMovementField(StringName effectId, int delta) =>
        new()
        {
            field_instance_id = new StringName($"field.{effectId}"),
            effect_id = effectId,
            effect_type = "movement_cost",
            lifetime_policy = "battle",
            move_cost_delta = delta,
            target_team_filter = "any",
        };

    private sealed class Fixture : IDisposable
    {
        private Fixture(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState source,
            BattleUnitState mover,
            FakeMovementQuery query
        )
        {
            Runtime = runtime;
            State = state;
            Source = source;
            Mover = mover;
            Query = query;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Source { get; }
        internal BattleUnitState Mover { get; }
        internal FakeMovementQuery Query { get; }

        internal static Fixture Build()
        {
            var runtime = new BattleRuntimeModule();
            runtime.setup();
            var state = new BattleState
            {
                battle_id = "equipment_movement_aura_test",
                map_size = new Vector2I(6, 1),
                timeline = new BattleTimelineState(),
            };
            for (int x = 0; x < state.map_size.X; x++)
            {
                state.SetCell(
                    new Vector2I(x, 0),
                    new BattleCellState
                    {
                        coord = new Vector2I(x, 0),
                        base_terrain = "land",
                        passable = true,
                    }
                );
            }

            BattleUnitState source = BattleUnitTestBuilder.Create("aura_source")
                .InFaction("player")
                .At(new Vector2I(0, 0))
                .WithVitals(100, 100)
                .Build();
            BattleUnitState mover = BattleUnitTestBuilder.Create("aura_target")
                .InFaction("enemy")
                .At(new Vector2I(2, 0))
                .WithVitals(100, 100)
                .WithResources(movePoints: 4, ap: 2)
                // Equipment temporal reconciliation clamps current move points to capacity.
                .WithAttribute(AttributeContentRules.MovePointCapacityBonus, 2)
                .Build();
            state.SetUnit(source);
            state.SetUnit(mover);
            state.active_unit_id = mover.unit_id;
            runtime._grid_service.PlaceUnit(state, source, source.GetAnchorCoord(), true);
            runtime._grid_service.PlaceUnit(state, mover, mover.GetAnchorCoord(), true);
            runtime.SetupStateForTests(state);

            var query = new FakeMovementQuery(source.unit_id);
            runtime._movement_service.SetEquipmentMovementQuery(query);
            return new Fixture(runtime, state, source, mover, query);
        }

        internal void ResetMover(Vector2I coord, int movePoints)
        {
            Runtime._grid_service.PlaceUnit(State, Mover, coord, true);
            Mover.SetCurrentMovePoints(movePoints);
            State.active_unit_id = Mover.unit_id;
        }

        public void Dispose()
        {
            Runtime.Dispose();
        }
    }

    private sealed class FakeMovementQuery : IBattleEquipmentMovementQuery
    {
        private readonly StringName _sourceUnitId;

        internal FakeMovementQuery(StringName sourceUnitId)
        {
            _sourceUnitId = sourceUnitId;
        }

        internal bool AuraEnabled { get; set; }
        internal bool ExemptionEnabled { get; set; }
        internal bool IncludeIndependentAura { get; set; }

        public IReadOnlyList<BattleEquipmentMovementCostAuraResult> CollectMovementCostAuras(
            BattleEquipmentMovementCostAuraContext context
        )
        {
            var result = new List<BattleEquipmentMovementCostAuraResult>();
            BattleUnitState source = context?.BattleState?.GetUnit(_sourceUnitId);
            if (
                !AuraEnabled
                || source == null
                || !source.IsAlive()
                || context?.TargetUnit == null
                || source.faction_id == context.TargetUnit.faction_id
                || BattleGridDistanceService.GetDistanceFromUnitToCoord(source, context.TargetCell) > 2
            )
            {
                return result;
            }

            result.Add(
                new BattleEquipmentMovementCostAuraResult
                {
                    BindingId = "binding.test.frost_movement_aura",
                    AuraId = "test.frost_movement_aura",
                    SourceUnitId = source.unit_id,
                    MoveCostDelta = 1,
                    DoesNotStackWithStatusIds = new[] { new StringName("slow") },
                }
            );
            if (IncludeIndependentAura)
            {
                result.Add(
                    new BattleEquipmentMovementCostAuraResult
                    {
                        BindingId = "binding.test.independent_movement_aura",
                        AuraId = "test.independent_movement_aura",
                        SourceUnitId = source.unit_id,
                        MoveCostDelta = 1,
                    }
                );
            }
            return result;
        }

        public IReadOnlyList<BattleEquipmentTerrainMoveCostSurchargeExemptionResult>
            CollectTerrainMoveCostSurchargeExemptions(
                BattleEquipmentTerrainMoveCostSurchargeContext context
            )
        {
            if (!ExemptionEnabled || context?.TargetUnit == null)
                return Array.Empty<BattleEquipmentTerrainMoveCostSurchargeExemptionResult>();
            return new[]
            {
                new BattleEquipmentTerrainMoveCostSurchargeExemptionResult
                {
                    BindingId = "binding.test.frost_terrain_exemption",
                    SourceUnitId = context.TargetUnit.unit_id,
                    TerrainIds = new[] { new StringName("ice"), new StringName("snow") },
                },
            };
        }
    }
}
