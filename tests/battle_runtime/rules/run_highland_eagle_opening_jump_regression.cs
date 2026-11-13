using System;
using Godot;

public partial class run_highland_eagle_opening_jump_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        BattleState state = null;
        try
        {
            using var grid = new BattleGridService();
            state = BattleTestFixture.BuildFlatState("eagle_jump_height", new(10, 7));
            foreach (BattleCellState cell in state.Cells())
                SetHeight(grid, state, cell.coord, 0);
            var source = BattleTestFixture.BuildUnit("jumper", "player", new(1, 1), currentHp: 100);
            source.attribute_snapshot.SetValue("strength", 20);
            BattleTestFixture.InstallUnits(state, new[] { source }, Array.Empty<BattleUnitState>());
            var limited = Jump(2);
            var unrestricted = Jump(0);
            _test.Eq(limited.JumpMaxHeightDelta, 2, "jump height bound survives immutable projection");
            foreach (int delta in new[] { -3, -2, 2, 3 })
            {
                SetHeight(grid, state, new(3, 1), delta);
                bool expected = Math.Abs(delta) <= 2;
                _test.Eq(grid.CanJumpArc(state, source, new(3, 1), limited), expected,
                    $"unit path enforces absolute landing difference {delta}");
                _test.Eq(grid.CanJumpArc(state, new BattleUnitReadView(source), new(3, 1), limited), expected,
                    $"read-view preview enforces identical landing difference {delta}");
            }
            SetHeight(grid, state, new(3, 1), -3);
            _test.True(grid.CanJumpArc(state, source, new(3, 1), unrestricted), "default bound zero preserves existing cliff jump behavior");
            source.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            source.SetAnchorCoord(new(1, 1));
            SetHeight(grid, state, new(3, 1), 2);
            foreach (var coord in new[] { new Vector2I(4, 1), new(3, 2), new(4, 2) })
                SetHeight(grid, state, coord, 2);
            _test.True(grid.CanJumpArc(state, source, new(3, 1), limited), "entire large landing footprint at difference two qualifies");
            SetHeight(grid, state, new(4, 2), 3);
            _test.False(grid.CanJumpArc(state, source, new(3, 1), limited), "one non-anchor landing cell at difference three rejects jump");
            _test.False(grid.CanJumpArc(state, new BattleUnitReadView(source), new(3, 1), limited), "read view also checks the non-anchor cell");
            SetHeight(grid, state, new(4, 2), 2);
            state.GetCell(new(4, 2)).SetOccupant("blocker");
            _test.False(grid.CanJumpArc(state, source, new(3, 1), limited), "height permission preserves occupied landing rejection");
            state.GetCell(new(4, 2)).ClearOccupant();
            source.SetBodySizeProjection(BattleUnitState.BodySizeMedium);
            source.SetAnchorCoord(new(1, 1));
            SetHeight(grid, state, new(3, 1), 0);
            _test.True(grid.CanJumpArc(state, source, new(3, 1), limited), "arc obstacle case starts with a valid flat jump");
            SetHeight(grid, state, new(2, 1), 8);
            _test.False(grid.CanJumpArc(state, source, new(3, 1), limited), "height permission preserves arc obstacle rejection");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(null, state); }
        RequestTestExit(_test.Finish("Highland eagle opening jump regression"));
    }

    private static void SetHeight(BattleGridService grid, BattleState state, Vector2I coord, int height)
    {
        BattleCellState cell = state.GetCell(coord);
        grid.SetHeightOffset(state, coord, height - cell.base_height);
    }

    private static CombatEffectDefinition Jump(int maximumDelta) => SkillDefinitionProjector.ProjectEffect(
        new CombatEffectImportModel(CombatEffectImportKind.ForcedMove, EmptyCombatEffectPayloadImportModel.Instance)
        { ForcedMoveMode = CombatForcedMoveImportKind.Jump, ForcedMoveDistance = 4,
            JumpBaseBudget = 10, JumpStrScale = 0, JumpArcRatio = .4, JumpMaxHeightDelta = maximumDelta });
}
