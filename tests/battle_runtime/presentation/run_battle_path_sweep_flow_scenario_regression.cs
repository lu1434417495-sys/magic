using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Runs a production-captured whirlwind through the native board queue. This protects
// incremental contacts, a legitimate blocked terminal step, cancellation, and cleanup.
public partial class run_battle_path_sweep_flow_scenario_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BattleBoard2D _board;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _board = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/ui/battle_board_2d.tscn").Instantiate<BattleBoard2D>();
            Root.AddChild(_board);
            await Frames(2);
            _board.SetViewportSize(new(1280, 720));

            await CheckBlockedSweepCompletesInOrder();
            await CheckCancellationRestoresCommittedTerminal();
        }
        catch (Exception exception)
        {
            _test.Fail($"Battle path sweep flow: {exception}");
        }
        finally
        {
            _board?.QueueFree();
            await Frames(2);
            RequestTestExit(_test.Finish("Battle path sweep flow scenario regression"));
        }
    }

    private async Task CheckBlockedSweepCompletesInOrder()
    {
        using var fixture = new SweepFixture();
        using BattleEventBatch batch = fixture.ExecuteBlockedSweep();
        BattlePathSweepPresentation fact = CaptureFact(batch);
        BattlePathSweepStep[] moved = fact.Steps.Where(step => step.Moved).ToArray();

        _test.Eq(moved.Length, 2, "The production command captures two successful entries before obstruction.");
        _test.True(fact.Steps[^1].Moved == false && fact.Steps[^1].AttackExecuted == false,
            "The final blocked attempt is a real non-attacking terminal step.");
        _test.True(!string.IsNullOrEmpty(fact.StopReason), "The blocked production fact retains its stop reason.");
        _test.True(fact.Steps.SelectMany(step => step.Contacts).Any(),
            "The staged path includes real resolved contacts rather than an empty synthetic sweep.");

        Configure(fact.UnitsBefore, fact.SourceBefore.UnitId);
        _test.True(_board._controller.PlayPresentation(new BattleActionPresentation[] { fact }),
            "The production board queues the detached path sweep fact.");
        _test.False(_board._controller.PlayPresentation(new BattleActionPresentation[] { fact }),
            "An active path sweep cannot be replaced by a second queue request.");

        var player = _board._controller.CurrentActionPlayer as BattlePathSweepPresentationPlayer;
        _test.True(player != null && player.IsPlaying, "The queue activates the production path-sweep player.");
        player?.Advance(double.NaN);
        player?.Advance(-1);
        _test.Eq(player?.AppliedStepCount ?? -1, 0,
            "Invalid or negative elapsed time cannot skip the staged anticipation snapshot.");

        int previousStep = 0;
        bool interpolated = false;
        Vector2 start = Token(fact.SourceBefore.UnitId).Position;
        for (int frame = 0; _board._controller.IsPresentationPlaying && frame < 400; frame++)
        {
            player = _board._controller.CurrentActionPlayer as BattlePathSweepPresentationPlayer;
            int applied = player?.AppliedStepCount ?? previousStep;
            _test.True(applied >= previousStep, "The contact event cursor never rewinds.");
            previousStep = applied;

            IReadOnlyList<BattleActionUnitSnapshot> expected = applied == 0
                ? fact.UnitsBefore : moved[Math.Min(applied, moved.Length) - 1].After;
            AssertSnapshots(expected, $"blocked flow step {applied}");
            Vector2 position = Token(fact.SourceBefore.UnitId).Position;
            interpolated |= position.DistanceTo(start) > 0.1f
                && moved.All(step => position.DistanceTo(
                    _board._controller.PresentationPosition(step.SourceAtEntry)) > 0.1f);

            _board._controller.AdvancePresentation(0.02);
            await Frames(1);
        }

        _test.False(_board._controller.IsPresentationPlaying, "The blocked sweep drains in bounded presentation time.");
        _test.Eq(previousStep, moved.Length, "Every successful path entry reaches contact exactly once.");
        _test.True(interpolated, "The source occupies an in-between native board position during a real step.");
        _test.True(player?.ImpactApplied == true, "At least one committed sweep contact becomes visible.");
        AssertSnapshots(fact.UnitsAfter, "blocked flow terminal");
        await Frames(2);
        _test.Eq(CountWhirlNodes(_board.unit_layer), 0,
            "Completed playback releases trails, captions, flashes, and sound nodes.");

        _test.Eq(fixture.Actor.GetAnchorCoord(), fact.UnitsAfter.Single(unit =>
            unit.UnitId == fixture.Actor.unit_id).Anchor, "Playback does not move the already-committed runtime actor again.");
        _test.Eq(fixture.Target.GetCurrentHp(), fact.UnitsAfter.Single(unit =>
            unit.UnitId == fixture.Target.unit_id).Hp, "Playback does not apply committed contact damage again.");
    }

    private async Task CheckCancellationRestoresCommittedTerminal()
    {
        using var fixture = new SweepFixture();
        using BattleEventBatch batch = fixture.ExecuteOpenSweep();
        BattlePathSweepPresentation fact = CaptureFact(batch);
        Configure(fact.UnitsBefore, fact.SourceBefore.UnitId);
        _test.True(_board._controller.PlayPresentation(new BattleActionPresentation[] { fact }),
            "A fresh multi-step sweep starts after the completed blocked flow.");

        int appliedBeforeCancel = 0;
        for (int frame = 0; _board._controller.IsPresentationPlaying && frame < 200; frame++)
        {
            var player = _board._controller.CurrentActionPlayer as BattlePathSweepPresentationPlayer;
            appliedBeforeCancel = player?.AppliedStepCount ?? 0;
            if (appliedBeforeCancel == 1) break;
            _board._controller.AdvancePresentation(0.02);
            await Frames(1);
        }
        _test.Eq(appliedBeforeCancel, 1, "Cancellation is staged after the first committed path contact.");

        _board._controller.CancelPresentation();
        _board._controller.CancelPresentation();
        await Frames(2);

        _test.False(_board._controller.IsPresentationPlaying, "Repeated cancellation clears the active sweep exactly once.");
        AssertSnapshots(fact.UnitsAfter, "cancelled committed terminal");
        _test.Eq(CountWhirlNodes(_board.unit_layer), 0,
            "Cancellation releases every path-sweep transient node.");
    }

    private BattlePathSweepPresentation CaptureFact(BattleEventBatch batch)
    {
        BattlePathSweepPresentation[] facts = batch.ActionPresentations
            .OfType<BattlePathSweepPresentation>().ToArray();
        _test.Eq(facts.Length, 1, $"The production command publishes one sweep fact: {string.Join(" | ", batch.LogLinesTyped)}");
        return facts.Single();
    }

    private void Configure(IReadOnlyList<BattleActionUnitSnapshot> snapshots, StringName activeUnitId)
    {
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++)
        {
            var coord = new Vector2I(x, y);
            cells.Add(coord, new BattleBoardCellSnapshot(coord, 4, "land", null, null));
        }
        var units = snapshots.ToDictionary(unit => unit.UnitId, unit => new BattleBoardUnitSnapshot(
            unit.UnitId, unit.DisplayName, unit.FactionId, unit.IsAlive, unit.Anchor,
            Occupied(unit), unit.SpriteAssetId, unit.Hp, unit.MaxHp, unit.Facing));
        _board.Configure(new BattleBoardRenderSnapshot("path-sweep-flow", new(16, 16), "canyon",
            activeUnitId, cells, units, null, null, new[] { activeUnitId }),
            snapshots.Single(unit => unit.UnitId == activeUnitId).Anchor);
    }

    private static IReadOnlyList<Vector2I> Occupied(BattleActionUnitSnapshot unit)
    {
        var result = new List<Vector2I>();
        for (int y = 0; y < Math.Max(1, unit.Footprint.Y); y++)
        for (int x = 0; x < Math.Max(1, unit.Footprint.X); x++)
            result.Add(unit.Anchor + new Vector2I(x, y));
        return result;
    }

    private void AssertSnapshots(IEnumerable<BattleActionUnitSnapshot> snapshots, string phase)
    {
        foreach (BattleActionUnitSnapshot expected in snapshots)
        {
            Node2D token = Token(expected.UnitId);
            _test.True(token != null, $"{phase}/{expected.UnitId}: token exists.");
            if (token == null) continue;
            _test.Eq(token.Visible, expected.IsAlive, $"{phase}/{expected.UnitId}: visibility matches.");
            _test.Eq(token.TokenHealthText().Text, $"{expected.Hp}/{expected.MaxHp}",
                $"{phase}/{expected.UnitId}: HP matches the committed snapshot.");
        }
    }

    private Node2D Token(StringName unitId) =>
        _board.unit_layer.GetNodeOrNull<Node2D>(unitId.ToString());

    private static int CountWhirlNodes(Node node)
    {
        int count = node.Name.ToString().StartsWith("Whirl", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += CountWhirlNodes(child);
        return count;
    }

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private sealed class SweepFixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Target;

        internal SweepFixture()
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(
                WhirlwindPresentationFixture.SkillId);
            Runtime.setup(null, new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
            State = BattleTestFixture.BuildFlatState("path-sweep-flow", new(16, 16));
            Actor = WhirlwindPresentationFixture.Actor(new(7, 7));
            Target = ComboStrikePresentationFixture.Unit("sweep_target", "enemy", new(8, 8),
                "battle.unit.player.shield_warrior", 500);
            Target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            BattleUnitState sentinel = ComboStrikePresentationFixture.Unit("sweep_sentinel", "enemy",
                Vector2I.Zero, "battle.unit.player.archer", 100);
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Target, sentinel });
            Runtime.SetupStateForTests(State);
            ComboStrikePresentationFixture.Configure(Runtime, 100);
        }

        internal BattleEventBatch ExecuteBlockedSweep()
        {
            State.GetCell(new(10, 7)).SetBaseHeight(8);
            State.RebuildCellColumns();
            State.MarkRuntimeEdgesDirty();
            return Runtime.IssueCommand(WhirlwindPresentationFixture.Command(Actor, new(12, 7)));
        }

        internal BattleEventBatch ExecuteOpenSweep() =>
            Runtime.IssueCommand(WhirlwindPresentationFixture.Command(Actor, new(10, 7)));

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
