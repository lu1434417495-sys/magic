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
        try { CheckRoutesAndMutation(); CheckRays(); CheckRayRelocation(); }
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
