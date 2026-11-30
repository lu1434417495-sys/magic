using System;
using System.Collections.Generic;
using Godot;

public partial class run_terrain_movement_cost_preview_parity_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestLayeredFieldsChooseTheSamePayableSource();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected terrain movement cost failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Terrain movement cost preview parity regression"));
        }
    }

    private void TestLayeredFieldsChooseTheSamePayableSource()
    {
        Vector2I destination = new(1, 0);
        var state = new BattleState { map_size = new Vector2I(3, 1) };
        state.timeline.current_tu = 20;
        var cell = new BattleCellState { coord = destination, passable = true };
        state.SetCell(destination, cell);

        var mover = BattleUnitTestBuilder.Create("mover").InFaction("player").At(Vector2I.Zero)
            .WithVitals(20, 20).Build();
        var caster = BattleUnitTestBuilder.Create("caster").InFaction("hostile").At(new Vector2I(2, 0))
            .WithVitals(20, 20).Build();
        state.SetUnit(mover);
        state.SetUnit(caster);
        var grid = new BattleGridService();

        var empty = new StringName("");
        CheckCost("empty cell", destination, 0, empty);
        CheckCost("missing cell", new Vector2I(0, 0), 0, empty);

        var looseGravel = CreateField("rubble", "ordinary", 2, 1);
        var mud = CreateField("mud", "later_mud", 3, 5);
        var ice = CreateField("ice", "older_ice", 3, 4);
        ice.terrain_requires_ground_contact = true;
        ice.source_unit_id = caster.unit_id;
        ice.source_skill_id = "ice_spell";
        ice.source_skill_level = 4;
        ice.target_team_filter = "enemy";
        var expired = CreateField("ice", "expired", 9, 2);
        expired.lifetime_policy = "timed";
        expired.remaining_tu = 20;
        var allyOnly = CreateField("ice", "caster_allies", 8, 3);
        allyOnly.source_unit_id = caster.unit_id;
        allyOnly.target_team_filter = "ally";
        cell.timed_terrain_effects.AddRange(new[]
        {
            looseGravel, expired, allyOnly, mud, ice, CreateField("ice", "zero_cost", 0, 6),
        });

        CheckCost("maximum eligible field then earlier placement wins", destination, 3, ice.field_instance_id);
        var earlierName = CreateField("ice", "first_tie", 3, 4);
        cell.timed_terrain_effects.Add(earlierName);
        CheckCost("equal placement sequence uses stable field identity", destination, 3, earlierName.field_instance_id);
        cell.timed_terrain_effects.Remove(earlierName);

        mover.ReplaceMovementTagsTyped(new[] { new StringName("fly") });
        CheckCost("flight skips the ground-contact field only", destination, 3, mud.field_instance_id);
        mover.ReplaceMovementTagsTyped(Array.Empty<StringName>());
        CheckCost("equipment can exempt ice", destination, 3, mud.field_instance_id,
            new HashSet<StringName> { "ice" });
        CheckCost("named exemptions leave ordinary field surcharges payable", destination, 2, looseGravel.field_instance_id,
            new HashSet<StringName> { "ice", "mud", "rubble" });

        mover.SetStatusEffect(new BattleStatusEffectState { status_id = "existing_slow", stacks = 1 });
        ice.does_not_stack_with_status_id = "existing_slow";
        CheckCost("declared status suppresses the ice surcharge", destination, 3, mud.field_instance_id);
        mud.does_not_stack_with_status_ids.Add("unrelated_slow");
        mud.does_not_stack_with_status_ids.Add("existing_slow");
        CheckCost("a matching member of the exclusion list also suppresses the mud surcharge",
            destination, 2, looseGravel.field_instance_id);

        void CheckCost(string scenario, Vector2I coord, int delta, StringName source,
            IReadOnlySet<StringName> exemptions = null)
        {
            var authoritative = BattleTerrainEffectSystem.GetMoveCostResultForUnitTarget(state, grid, mover, coord, exemptions);
            var preview = BattleTerrainEffectSystem.GetMoveCostResultForUnitTarget(state, grid,
                state.GetUnitView(mover.unit_id), coord, exemptions);
            _test.Eq(authoritative.PositiveDelta, delta, $"{scenario}: authoritative surcharge");
            _test.Eq(authoritative.FieldInstanceId, source, $"{scenario}: authoritative field identity");
            _test.Eq(preview, authoritative, $"{scenario}: query and execution agree on surcharge and source metadata");
        }
    }

    private static BattleTerrainEffectState CreateField(StringName effect, StringName instance, int delta, int sequence) =>
        new()
        {
            effect_id = effect,
            field_instance_id = instance,
            effect_type = "movement_cost",
            lifetime_policy = "battle",
            move_cost_delta = delta,
            field_creation_sequence = sequence,
        };
}
