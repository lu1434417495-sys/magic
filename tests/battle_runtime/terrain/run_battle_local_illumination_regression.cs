using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_local_illumination_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestMoonlightRadiusOcclusionExpiryAndPreviewCopy();
            TestOverlappingMoonlightSourcesRemainIndependent();
            TestEnvironmentalArmorClassReplacementGroup();
            RequestTestExit(_test.Finish("Battle local illumination regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure(
                $"Battle local illumination regression crashed: {exception}"
            );
            RequestTestExit(_test.Finish("Battle local illumination regression", 1));
        }
    }

    private void TestMoonlightRadiusOcclusionExpiryAndPreviewCopy()
    {
        var runtime = new BattleRuntimeModule();
        runtime.setup();
        BattleState state = BuildState(new Vector2I(7, 3), "land");
        BattleUnitState source = BuildUnit("moonlight_source", new Vector2I(0, 1));
        BattleUnitState target = BuildUnit("moonlight_target", new Vector2I(3, 1));
        state.SetUnit(source);
        state.SetUnit(target);
        runtime.SetupStateForTests(state);

        CombatEffectDefinition moonlight = TestSkillDefinitionProjection.BuildEffect(
            "terrain_effect",
            effectTargetTeamFilter: "any",
            statusId: "",
            power: 3,
            terrainEffectId: "test_moonlight_field",
            damageTag: "",
            durationTu: 300,
            tickIntervalTu: 300,
            tickEffectType: "none",
            lifetimePolicy: "timed",
            renderOverlayId: "",
            saveAbility: "",
            saveTag: "",
            effectTags: new[] { BattleLocalIlluminationRules.MoonlightEffectTag }
        );
        _test.True(
            runtime._terrain_effect_system.UpsertTimedTerrainEffectFromDefinition(
                source.GetAnchorCoord(),
                source,
                null,
                moonlight,
                "moonlight_field_1"
            ),
            "人工月光应进入 timed terrain state。"
        );
        BattleCellState sourceCell = state.GetCell(source.GetAnchorCoord());
        BattleTerrainEffectState placedMoonlight = sourceCell?.timed_terrain_effects.Count > 0
            ? sourceCell.timed_terrain_effects[0]
            : null;
        _test.True(placedMoonlight != null, "人工月光 fixture 应生成可查询的 terrain state。");
        if (placedMoonlight == null)
            return;
        placedMoonlight.does_not_stack_with_status_id = "";
        _test.True(
            BattleLocalIlluminationRules.IsUnitMoonlit(
                state,
                runtime._grid_service,
                target
            ),
            "半径3内无遮挡单位应被月光照亮。"
        );
        BattleLocalIlluminationResult illumination =
            BattleLocalIlluminationRules.ResolveCellMoonlight(
                state,
                runtime._grid_service,
                target.GetAnchorCoord()
            );
        _test.Eq(illumination.Radius, 3, "月光query应投影光源半径。 ");
        _test.Eq(illumination.RemainingTu, 300, "月光query应投影当前剩余TU。 ");

        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(state);
        _test.True(
            BattleLocalIlluminationRules.IsUnitMoonlit(
                detached.State,
                runtime._grid_service,
                detached.GetUnit(target.unit_id)
            ),
            "detached preview cell copy应保留正式月光事实。"
        );

        source.ClearEquipmentAbilityProjectionTyped();
        source.SetAnchorCoord(new Vector2I(6, 1));
        _test.True(
            BattleLocalIlluminationRules.IsUnitMoonlit(
                state,
                runtime._grid_service,
                target
            ),
            "月光场提交后不应随来源卸装或移动而迁移、消失。"
        );

        state.GetCell(new Vector2I(2, 1)).SetPassable(false);
        state.MarkMovementGeometryChanged();
        _test.True(
            !BattleLocalIlluminationRules.IsUnitMoonlit(
                state,
                runtime._grid_service,
                target
            ),
            "中间solid cell应阻断月光。"
        );
        state.GetCell(new Vector2I(2, 1)).SetPassable(true);
        state.MarkMovementGeometryChanged();

        _test.True(state.PutTemporaryEdgeFeature(
            new BattleTemporaryEdgeFeatureState
            {
                OriginCoord = new Vector2I(1, 1),
                Direction = Vector2I.Right,
                SourceUnitId = source.unit_id,
                BindingId = "test_light_blocker_binding",
                ActionId = "test_light_blocker_action",
                CreatedAtTu = 0,
                ExpiresAtTu = 400,
                Feature = new BattleEdgeFeatureState
                {
                    feature_kind = "wall",
                    render_kind = "wall",
                    render_layers = 1,
                    blocks_move = false,
                    blocks_occupancy = false,
                    blocks_los = true,
                    interaction_kind = "none",
                    state_tag = "test_light_blocker",
                },
            },
            refreshExisting: false,
            maxActiveEdges: 1
        ), "测试LOS边应成功写入。 ");
        _test.True(
            !BattleLocalIlluminationRules.IsUnitMoonlit(
                state,
                runtime._grid_service,
                target
            ),
            "blocks_los edge应阻断月光。"
        );

        state.ReplaceTemporaryEdgeFeaturesTyped(
            Array.Empty<BattleTemporaryEdgeFeatureState>()
        );
        state.timeline.current_tu = 299;
        _test.Eq(
            BattleLocalIlluminationRules.ResolveCellMoonlight(
                state,
                runtime._grid_service,
                target.GetAnchorCoord()
            ).RemainingTu,
            1,
            "current_tu 299时query应报告剩余1 TU。"
        );
        state.timeline.current_tu = 300;
        _test.True(
            !BattleLocalIlluminationRules.IsUnitMoonlit(
                state,
                runtime._grid_service,
                target
            ),
            "current_tu达到300时月光应在正式expiry边界失效。"
        );
    }

    private void TestEnvironmentalArmorClassReplacementGroup()
    {
        var grid = new BattleGridService();
        BattleState state = BuildState(new Vector2I(5, 3), "forest");
        BattleUnitState target = BuildUnit("camouflage_target", new Vector2I(1, 1));
        state.SetUnit(target);

        EquipmentAbilityBindingDefinition forestBinding = BuildEnvironmentalBinding(
            "forest_camouflage",
            "all_occupied_cells_terrain",
            "forest",
            2
        );
        EquipmentAbilityBindingDefinition moonlightBinding = BuildEnvironmentalBinding(
            "moonlight_camouflage",
            "any_occupied_cell_moonlit",
            "",
            3
        );
        _test.Eq(
            BattleEquipmentEnvironmentalModifierResolver.ResolveArmorClassBonus(
                state,
                grid,
                target,
                new[] { forestBinding, moonlightBinding }
            ),
            2,
            "纯森林条件应提供AC2。"
        );

        state.GetCell(new Vector2I(0, 1)).timed_terrain_effects.Add(
            new BattleTerrainEffectState
            {
                field_instance_id = "moonlight_ac_field",
                effect_id = "test_moonlight",
                effect_type = "none",
                lifetime_policy = "timed",
                effect_tags = new List<StringName>
                {
                    BattleLocalIlluminationRules.MoonlightEffectTag,
                },
                power = 3,
                remaining_tu = 300,
                field_lifetime_updated_tu = 0,
            }
        );
        int bonus = BattleEquipmentEnvironmentalModifierResolver.ResolveArmorClassBonus(
            state,
            grid,
            target,
            new[] { forestBinding, moonlightBinding }
        );
        _test.Eq(bonus, 3, "同一replacement group的森林AC2与月光AC3应取max。 ");

        state.GetCell(target.GetAnchorCoord()).SetBaseTerrain("land");
        _test.Eq(
            BattleEquipmentEnvironmentalModifierResolver.ResolveArmorClassBonus(
                state,
                grid,
                target,
                new[] { forestBinding, moonlightBinding }
            ),
            3,
            "离开森林后仍应保留月光AC3。"
        );
    }

    private void TestOverlappingMoonlightSourcesRemainIndependent()
    {
        using var fixture = new SilvermoonSetTestFixture();
        fixture.Setup(false, SilvermoonSetTestFixture.Enemy());
        var skill = fixture.Skills["equipment_silvermoon_moonlight"];
        CombatEffectDefinition effect = skill.CombatProfile.EffectDefinitions[0];
        Vector2I first = new(2, 5), second = new(4, 5), overlap = new(3, 5);
        _test.True(fixture.Runtime._terrain_effect_system.UpsertTimedTerrainEffectFromDefinition(
            first, fixture.Source, skill, effect, "overlap_first"), "正式月光效果应成功放置第一个光源。");
        fixture.State.timeline.current_tu = 100;
        _test.True(fixture.Runtime._terrain_effect_system.UpsertTimedTerrainEffectFromDefinition(
            second, fixture.Source, skill, effect, "overlap_second"), "不同落点可存在第二个独立光源。");

        BattleLocalIlluminationResult Query(Vector2I coord) =>
            BattleLocalIlluminationRules.ResolveCellMoonlight(fixture.State, fixture.Runtime._grid_service, coord);
        var combined = Query(overlap);
        _test.True(combined.IsMoonlit, "两光源交集保持照亮。");
        _test.Eq(combined.Radius, 3, "重叠不能扩大月光半径。");
        _test.Eq(combined.SourceCoord, first, "等距离时稳定选取先创建的光源。");
        _test.Eq(combined.RemainingTu, 200, "第二个光源不能刷新第一个光源的剩余寿命。");
        _test.False(Query(new Vector2I(3, 8)).IsMoonlit, "两源均在四格外，重叠不得拼出额外覆盖范围。");

        fixture.Source.SetAnchorCoord(overlap);
        var bindings = new[] { fixture.Bindings["binding.equipment.silvermoon_ranger.cloak"] };
        _test.Eq(BattleEquipmentEnvironmentalModifierResolver.ResolveArmorClassBonus(
            fixture.State, fixture.Runtime._grid_service, fixture.Source, bindings), 3,
            "两个月光源不能把正式斗篷防御叠加为AC6。");
        fixture.State.timeline.current_tu = 300;
        _test.True(Query(overlap).IsMoonlit, "第一个光源到期后第二个仍照亮交集。");
        _test.Eq(Query(overlap).SourceCoord, second, "过期光源不继续遮蔽有效光源的查询结果。");
        _test.Eq(Query(overlap).RemainingTu, 100, "第二个光源保留独立的100TU寿命。");
        fixture.State.timeline.current_tu = 400;
        _test.False(Query(overlap).IsMoonlit, "两个独立光源均到期后交集不再照亮。");
    }

    private static EquipmentAbilityBindingDefinition BuildEnvironmentalBinding(
        StringName modifierId,
        StringName conditionKind,
        StringName conditionValue,
        int armorClassBonus
    ) => new()
    {
        BindingId = $"binding.{modifierId}",
        Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
        {
            new EquipmentEnvironmentalModifierDefinition
            {
                ModifierId = modifierId,
                ReplacementGroupId = "silvermoon_camouflage_ac",
                ConditionKind = conditionKind,
                ConditionValue = conditionValue,
                ArmorClassBonus = armorClassBonus,
            },
        }),
    };

    private static BattleState BuildState(Vector2I mapSize, StringName terrain)
    {
        var state = new BattleState
        {
            map_size = mapSize,
            timeline = new BattleTimelineState { current_tu = 0 },
        };
        for (int y = 0; y < mapSize.Y; y++)
        for (int x = 0; x < mapSize.X; x++)
        {
            Vector2I coord = new(x, y);
            var cell = new BattleCellState { coord = coord };
            cell.SetBaseTerrain(terrain);
            state.SetCell(coord, cell);
        }
        return state;
    }

    private static BattleUnitState BuildUnit(StringName unitId, Vector2I coord)
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = "player",
        }.WithCombatResourcesForTest(isAlive: true);
        unit.SetAnchorCoord(coord);
        return unit;
    }
}
