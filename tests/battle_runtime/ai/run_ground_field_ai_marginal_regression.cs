using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_ground_field_ai_marginal_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            CheckRoutesAndMutation();
            CheckPhaseWalkApproachThroughTemporaryWall();
            CheckRays();
            CheckRayRelocation();
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Ground field AI marginal regression"));
    }
    private void CheckRoutesAndMutation()
    {
        var fixture = Fixture();
        using var scorer = new BattleAiScoreService();
        var skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_rime_burst");
        var effect = skill.CombatProfile.EffectDefinitions.Single(e => e.IsUnlockedAtSkillLevel(7)
            && e.EffectKind == BattleEffectKind.TerrainEffect);
        var input = new BattleAiScoreInput { skill_id = skill.SkillId };
        input.target_coords.Add(new Vector2I(3,0));
        input.has_ground_terrain_effect_coords = true;
        input.ground_terrain_effect_coords.Add(new Vector2I(3,0));
        fixture.Actor.ReplaceMovementTagsTyped(new[] { new StringName("fly") });
        var before = BattleAiMutationSnapshot.Capture(fixture.Context);
        int positive = scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { effect });
        _test.True(positive > 0, "real enemy approach cost adds field value");
        _test.True(before.MatchesCurrentState(fixture.Context), "candidate terrain scoring is read only: " + string.Join("; ", before.CompareCurrentState(fixture.Context)));
        fixture.Enemy.ReplaceMovementTagsTyped(new[] { new StringName("fly") });
        _test.Eq(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { effect }), 0,
            "flying units receive no ground route penalty");
        fixture.Actor.ReplaceMovementTagsTyped(Array.Empty<StringName>());
        _test.True(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { effect }) < 0,
            "allied approach penalty lowers candidate score");
        fixture.Actor.ReplaceMovementTagsTyped(new[] { new StringName("fly") });
        fixture.Enemy.ReplaceMovementTagsTyped(Array.Empty<StringName>());
        fixture.Grid.SetBaseTerrain(fixture.State, new Vector2I(4,0), "deep_water");
        _test.Eq(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { effect }), 0,
            "field beyond an impassable route has no approach value");
        var snapshot = BattleAiMutationSnapshot.Capture(fixture.Context);
        fixture.State.terrain_field_creation_sequence++;
        _test.False(snapshot.MatchesCurrentState(fixture.Context), "mutation detects sequence allocation");
        snapshot = BattleAiMutationSnapshot.Capture(fixture.Context);
        fixture.State.BeginTerrainMoveActivation(fixture.Enemy.unit_id);
        _test.False(snapshot.MatchesCurrentState(fixture.Context), "mutation detects terrain activation dedupe state");
        var field = new BattleTerrainEffectState { field_instance_id = "test", effect_id = "frost",
            remaining_tu = 60, accuracy_modifier_spec = new BattleAttackRollModifierSpec() };
        fixture.State.GetCell(new Vector2I(3,0)).timed_terrain_effects.Add(field);
        foreach (Action change in new Action[] {
            () => field.source_skill_level++, () => field.field_creation_sequence++,
            () => field.field_created_tu++, () => field.field_lifetime_updated_tu++, () => field.placement_height++,
            () => field.terrain_requires_ground_contact = !field.terrain_requires_ground_contact,
            () => field.accuracy_modifier_spec.coverage_mode = "attack_ray",
            () => field.accuracy_modifier_spec.attack_delivery_filter = "ranged_attack_roll"
        })
        {
            snapshot = BattleAiMutationSnapshot.Capture(fixture.Context);
            change();
            _test.False(snapshot.MatchesCurrentState(fixture.Context), "mutation detects typed terrain metadata change");
        }
    }
    private void CheckPhaseWalkApproachThroughTemporaryWall()
    {
        var state = new BattleState { map_size = new Vector2I(7, 3) };
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 7; x++)
                state.SetCell(new Vector2I(x, y), new BattleCellState { coord = new Vector2I(x, y), passable = true });

        var actor = BattleUnitTestBuilder.Create("caster").At(Vector2I.Zero).WithVitals(100, 100)
            .WithAttribute("armor_class", 12).WithResources(ap: 2, mp: 100).Build();
        actor.ReplaceMovementTagsTyped(new[] { new StringName("fly") });
        var enemy = BattleUnitTestBuilder.Create("phase_enemy").InFaction("enemy").At(new Vector2I(6, 0))
            .WithVitals(100, 100).WithAttribute("armor_class", 12).WithResources(ap: 2, mp: 100).Build();
        state.SetUnit(actor);
        state.SetUnit(enemy);
        state.active_unit_id = actor.unit_id;
        state.timeline.ready_unit_ids.Add(actor.unit_id);
        state.timeline.ready_unit_ids.Add(enemy.unit_id);

        using var grid = new BattleGridService();
        grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true);
        grid.PlaceUnit(state, enemy, enemy.GetAnchorCoord(), true);

        // Full vertical phase-passable temporary wall between x=4 and x=5 blocks all normal paths.
        PutTemporaryWallColumn(state, x: 4, height: 3, phasePassable: true, actionId: "wall_col_4");

        using var scorer = new BattleAiScoreService();
        var rimeBurst = TestSkillDefinitionProjection.LoadSkillDefinition("mage_rime_burst");
        var frostEffect = rimeBurst.CombatProfile.EffectDefinitions.Single(e =>
            e.IsUnlockedAtSkillLevel(7) && e.EffectKind == BattleEffectKind.TerrainEffect);
        var context = new BattleAiContext { state = state, unit_state = actor, grid_service = grid };

        var onRouteInput = new BattleAiScoreInput { skill_id = rimeBurst.SkillId, has_ground_terrain_effect_coords = true };
        onRouteInput.target_coords.Add(new Vector2I(3, 0));
        onRouteInput.ground_terrain_effect_coords.Add(new Vector2I(3, 0));

        var offRouteInput = new BattleAiScoreInput { skill_id = rimeBurst.SkillId, has_ground_terrain_effect_coords = true };
        offRouteInput.target_coords.Add(new Vector2I(3, 2));
        offRouteInput.ground_terrain_effect_coords.Add(new Vector2I(3, 2));

        // 1. Without phase permission, temporary wall blocks approach completely -> 0 marginal score.
        _test.Eq(
            scorer.EstimateMarginalTerrainFieldScore(context, onRouteInput, new[] { frostEffect }),
            0,
            "non-phasing enemy behind temporary wall yields zero frost approach value"
        );

        // 2. With phase permission (budget=1), enemy can phase through the temporary wall:
        //    frost on the phase route yields positive marginal score and strictly outranks off-route candidate.
        enemy.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
        var beforeSnapshot = BattleAiMutationSnapshot.Capture(context);
        int onRouteScore = scorer.EstimateMarginalTerrainFieldScore(context, onRouteInput, new[] { frostEffect });
        int offRouteScore = scorer.EstimateMarginalTerrainFieldScore(context, offRouteInput, new[] { frostEffect });
        _test.True(
            onRouteScore > 0,
            $"phasing enemy crossing temporary wall must yield positive frost approach value (got {onRouteScore})"
        );
        _test.Eq(
            offRouteScore,
            0,
            "off-route frost candidate that phasing enemy avoids must yield zero approach value"
        );
        _test.True(
            onRouteScore > offRouteScore,
            "AI terrain scoring must rank on-route frost above off-route frost for phasing enemies"
        );
        _test.True(
            beforeSnapshot.MatchesCurrentState(context),
            "phase-walk terrain scoring must remain strictly read-only: " + string.Join("; ", beforeSnapshot.CompareCurrentState(context))
        );

        // 3. Decision-bound BattleMovementQueryService must also reflect phase-walk and invalidate when budget changes at same TU.
        using var movementQuery = new BattleMovementQueryService();
        var aiQuery = new BattleAiQueryService();
        movementQuery.Setup(1L, state, grid, move_cost_provider: null);
        aiQuery.Setup(
            BattleObservationRules.CreateSanitizedView(state, grid, actor),
            grid,
            null,
            null,
            movementQuery
        );
        context.ai_query_service = aiQuery;
        int boundScoreWithBudget1 = scorer.EstimateMarginalTerrainFieldScore(context, onRouteInput, new[] { frostEffect });
        _test.Eq(
            boundScoreWithBudget1,
            onRouteScore,
            "decision-bound movement query must match unbound phase-walk terrain score"
        );
        enemy.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 0, 0);
        context.GroundFieldDecisionCache?.Clear();
        context.GroundFieldDecisionCache = null;
        int boundScoreWithBudget0 = scorer.EstimateMarginalTerrainFieldScore(context, onRouteInput, new[] { frostEffect });
        _test.Eq(
            boundScoreWithBudget0,
            0,
            "same-TU wall budget exhaustion (1 -> 0) must invalidate ActorNavigationGrid cache and return 0"
        );
        aiQuery.ClearRuntimeBindings();
        context.ai_query_service = null;

        // 4. Two temporary wall columns exceed WallBudget=1 -> unreachable (0), while WallBudget=2 restores positive score.
        PutTemporaryWallColumn(state, x: 2, height: 3, phasePassable: true, actionId: "wall_col_2");
        enemy.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
        _test.Eq(
            scorer.EstimateMarginalTerrainFieldScore(context, onRouteInput, new[] { frostEffect }),
            0,
            "two temporary wall columns with WallBudget=1 must be unreachable and score 0"
        );
        enemy.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 2, 0);
        int twoWallScore = scorer.EstimateMarginalTerrainFieldScore(context, onRouteInput, new[] { frostEffect });
        _test.True(
            twoWallScore > 0,
            $"WallBudget=2 crossing two temporary wall columns must restore positive frost value (got {twoWallScore})"
        );

        // 5. Non-phase-passable temporary wall blocks even with WallBudget=2.
        PutTemporaryWallColumn(state, x: 4, height: 3, phasePassable: false, actionId: "wall_col_4_solid");
        _test.Eq(
            scorer.EstimateMarginalTerrainFieldScore(context, onRouteInput, new[] { frostEffect }),
            0,
            "non-phase-passable wall on the same edge must block phase-walk approach and score 0"
        );
    }

    private static void PutTemporaryWallColumn(
        BattleState state,
        int x,
        int height,
        bool phasePassable,
        string actionId
    )
    {
        for (int y = 0; y < height; y++)
        {
            state.PutTemporaryEdgeFeature(
                new BattleTemporaryEdgeFeatureState
                {
                    OriginCoord = new Vector2I(x, y),
                    Direction = Vector2I.Right,
                    BindingId = $"phase_test_wall_{actionId}_{y}",
                    ActionId = $"{actionId}_{y}",
                    ExpiresAtTu = 600,
                    Feature = new BattleEdgeFeatureState
                    {
                        feature_kind = "wall",
                        render_kind = "wall",
                        render_layers = 1,
                        blocks_move = true,
                        blocks_occupancy = true,
                        phase_passable = phasePassable,
                    },
                },
                true,
                32
            );
        }
    }
    private void CheckRays()
    {
        var fixture = Fixture();
        using var scorer = new BattleAiScoreService();
        var sand = TestSkillDefinitionProjection.LoadSkillDefinition("mage_sandstorm");
        var field = sand.CombatProfile.EffectDefinitions.Single(e => e.IsUnlockedAtSkillLevel(0)
            && e.EffectKind == BattleEffectKind.TerrainEffect);
        var input = new BattleAiScoreInput { skill_id = sand.SkillId };
        input.target_coords.Add(new Vector2I(3,0));
        input.has_ground_terrain_effect_coords = true;
        input.ground_terrain_effect_coords.Add(new Vector2I(3,0));
        _test.Eq(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { field }), 0,
            "no shooter means no unconditional sand cell value");
        var shot = TestSkillDefinitionProjection.BuildSkill("field_test_shot", "shot",
            TestSkillDefinitionProjection.BuildCombatProfile("field_test_shot", targetMode: "unit", targetTeamFilter: "enemy",
                rangeValue: 8, projectileKind: "magical", attackDeliveryKind: BattleSpellAttackDeliveryKind.ProjectileSpell, effects: new[] {
                    TestSkillDefinitionProjection.BuildEffect("damage", effectTargetTeamFilter: "enemy", diceCount: 1, diceSides: 6,
                        damageTag: "arcane") }));
        fixture.Context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [shot.SkillId] = shot });
        fixture.Enemy.AddKnownActiveSkill(shot.SkillId);
        fixture.Context.projected_skill_target_allowed_callback = (attacker, defender, skill) =>
            fixture.Grid.GetDistanceBetweenUnits(attacker, defender) <= BattleRangeService.GetEffectiveSkillThreatRange(attacker, skill, null);
        int positive = scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { field });
        _test.True(positive > 0, "legal enemy projectile crossing sand gains disadvantage value");
        fixture.Enemy.SetStatusEffect(new BattleStatusEffectState { status_id = "blind", duration = 60, stacks = 1, power = 1 });
        _test.Eq(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { field }), 0,
            "existing equal disadvantage removes sand marginal value");
        fixture.Enemy.SetKnownActiveSkillIds(Array.Empty<StringName>());
        fixture.Actor.AddKnownActiveSkill(shot.SkillId);
        _test.True(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { field }) < 0,
            "blocking allied projectile rays has negative value");
    }
    private void CheckRayRelocation()
    {
        var fixture = Fixture();
        using var scorer = new BattleAiScoreService();
        var sand = TestSkillDefinitionProjection.LoadSkillDefinition("mage_sandstorm");
        var field = sand.CombatProfile.EffectDefinitions.Single(e => e.IsUnlockedAtSkillLevel(0)
            && e.EffectKind == BattleEffectKind.TerrainEffect);
        var shot = TestSkillDefinitionProjection.BuildSkill("relocation_shot", "shot",
            TestSkillDefinitionProjection.BuildCombatProfile("relocation_shot", targetMode: "unit", targetTeamFilter: "enemy",
                rangeValue: 8, projectileKind: "magical", attackDeliveryKind: BattleSpellAttackDeliveryKind.ProjectileSpell, effects: new[] {
                    TestSkillDefinitionProjection.BuildEffect("damage", effectTargetTeamFilter: "enemy", diceCount: 1,
                        diceSides: 6, damageTag: "arcane") }));
        fixture.Context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [shot.SkillId] = shot });
        fixture.Context.projected_skill_target_allowed_callback = (attacker, defender, skill) =>
            fixture.Grid.GetDistanceBetweenUnits(attacker, defender) <= BattleRangeService.GetEffectiveSkillThreatRange(attacker, skill, null);
        fixture.State.map_size = new Vector2I(7, 3);
        for (int y = 1; y < 3; y++)
            for (int x = 0; x < 7; x++) fixture.State.SetCell(new Vector2I(x,y), new BattleCellState {
                coord = new Vector2I(x,y), passable = true });
        fixture.State.GetCell(new Vector2I(3,0)).timed_terrain_effects.Add(new BattleTerrainEffectState {
            field_instance_id = "old_sand", effect_id = field.TerrainEffectId,
            source_unit_id = fixture.Actor.unit_id, source_skill_id = sand.SkillId,
            remaining_tu = 60, field_creation_sequence = fixture.State.AllocateTerrainFieldCreationSequence(),
            target_team_filter = "any", accuracy_modifier_spec = field.AccuracyModifierSpec.Clone()
        });
        var input = new BattleAiScoreInput { skill_id = sand.SkillId, has_ground_terrain_effect_coords = true };
        input.target_coords.Add(new Vector2I(3,2)); input.ground_terrain_effect_coords.Add(new Vector2I(3,2));
        fixture.Enemy.AddKnownActiveSkill(shot.SkillId);
        var before = BattleAiMutationSnapshot.Capture(fixture.Context);
        _test.True(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { field }) < 0,
            "relocating same-source sand away from an enemy shot loses suppression value");
        _test.True(before.MatchesCurrentState(fixture.Context), "relocation comparison preserves live field and mastery state");
        fixture.Enemy.SetKnownActiveSkillIds(Array.Empty<StringName>());
        fixture.Actor.AddKnownActiveSkill(shot.SkillId);
        _test.True(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { field }) > 0,
            "relocating same-source sand away from allied fire restores useful shooting value");
        input.ground_terrain_effect_coords.Clear(); input.ground_terrain_effect_coords.Add(new Vector2I(3,0));
        _test.Eq(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { field }), 0,
            "same-ray replacement has zero immediate disadvantage margin");
        input.ground_terrain_effect_coords.Clear(); input.ground_terrain_effect_coords.Add(new Vector2I(3,2));
        fixture.Actor.SetStatusEffect(new BattleStatusEffectState { status_id = "blind", duration = 60, stacks = 1, power = 1 });
        _test.Eq(scorer.EstimateMarginalTerrainFieldScore(fixture.Context, input, new[] { field }), 0,
            "removing sand cannot remove existing nonterrain disadvantage");
    }
    private static (BattleState State, BattleUnitState Actor, BattleUnitState Enemy, BattleGridService Grid, BattleAiContext Context) Fixture()
    {
        var state = new BattleState { map_size = new Vector2I(7,1) };
        for (int x = 0; x < 7; x++) state.SetCell(new Vector2I(x,0), new BattleCellState {
            coord = new Vector2I(x,0), passable = true });
        var actor = BattleUnitTestBuilder.Create("caster").At(Vector2I.Zero).WithVitals(100,100).WithAttribute("armor_class", 12).WithResources(ap: 2, mp: 100).Build();
        var enemy = BattleUnitTestBuilder.Create("enemy").InFaction("enemy").At(new Vector2I(6,0))
            .WithVitals(100,100).WithAttribute("armor_class", 12).WithResources(ap: 2, mp: 100).Build();
        state.SetUnit(actor); state.SetUnit(enemy);
        state.active_unit_id = actor.unit_id;
        state.timeline.ready_unit_ids.Add(actor.unit_id); state.timeline.ready_unit_ids.Add(enemy.unit_id);
        var grid = new BattleGridService();
        grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true); grid.PlaceUnit(state, enemy, enemy.GetAnchorCoord(), true);
        var context = new BattleAiContext { state = state, unit_state = actor, grid_service = grid };
        return (state, actor, enemy, grid, context);
    }
}
