using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Exercises the production board queue with a committed attack, two deferred reactions,
// and a trailing action. The scenario protects handoff, cancellation, and cleanup as one flow.
public partial class run_battle_reaction_sequence_flow_scenario_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BattleBoard2D _board;

    private readonly BattleActionUnitSnapshot _attacker = Unit("attacker", new(2, 3));
    private readonly BattleActionUnitSnapshot _reactor = Unit("reactor", new(3, 3));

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
            _board._controller.PlaybackOptions.Muted = true;

            await CheckOrderedCompletion();
            await CheckCancellationDuringReaction();
        }
        catch (Exception exception)
        {
            _test.Fail($"Battle reaction sequence flow: {exception}");
        }
        finally
        {
            _board?.QueueFree();
            await Frames(2);
            RequestTestExit(_test.Finish("Battle reaction sequence flow scenario regression"));
        }
    }

    private async Task CheckOrderedCompletion()
    {
        Configure();
        var flow = BuildFlow();
        _test.True(_board._controller.PlayPresentation(flow),
            "The production board accepts the staged action/reaction/trailing-action queue.");
        _test.False(_board._controller.PlayPresentation(flow),
            "A second request cannot replace an active staged queue.");

        var observed = new List<IBattleActionPresentationPlayer>();
        bool sawMainHandoff = false;
        bool sawFirstReactionImpact = false;
        bool sawSecondReactionImpact = false;
        bool sawTrailingImpact = false;

        for (int frame = 0; _board._controller.IsPresentationPlaying && frame < 500; frame++)
        {
            IBattleActionPresentationPlayer outer = _board._controller.CurrentActionPlayer;
            IBattleActionPresentationPlayer current = outer is BattleReactionSequencePresentationPlayer sequence
                ? sequence.Current : outer;
            if (current != null && (observed.Count == 0 || !ReferenceEquals(observed[^1], current)))
                observed.Add(current);

            if (current is BattleMeleeStrikePresentationPlayer melee)
            {
                if (outer is BattleReactionSequencePresentationPlayer)
                {
                    if (!melee.ImpactApplied) AssertUnits(_attacker, _reactor, "main pre-contact");
                }
                else
                {
                    sawTrailingImpact |= melee.ImpactApplied;
                }
            }
            else if (current is BattleOrbitReactionPresentationPlayer reaction)
            {
                int reactionIndex = observed.Count(player => player is BattleOrbitReactionPresentationPlayer);
                if (reactionIndex == 1)
                {
                    sawMainHandoff = true;
                    sawFirstReactionImpact |= reaction.ImpactApplied;
                    AssertHp("reactor", 80, "first reaction preserves incoming damage");
                    AssertHp("attacker", reaction.ImpactApplied ? 90 : 100,
                        "first reaction applies its committed snapshot at contact");
                }
                else
                {
                    sawSecondReactionImpact |= reaction.ImpactApplied;
                    AssertHp("attacker", reaction.ImpactApplied ? 75 : 90,
                        "second reaction starts from and advances the prior reaction snapshot");
                }
            }

            _board._controller.AdvancePresentation(0.02);
            await Frames(1);
        }

        _test.False(_board._controller.IsPresentationPlaying, "The complete queue drains in bounded time.");
        _test.True(sawMainHandoff && sawFirstReactionImpact && sawSecondReactionImpact && sawTrailingImpact,
            "Main contact, both deferred contacts, and the trailing action each execute.");
        _test.Eq(observed.Count(player => player is BattleOrbitReactionPresentationPlayer), 2,
            "Each deferred reaction receives exactly one player lifetime.");
        _test.Eq(observed.Count(player => player is BattleMeleeStrikePresentationPlayer), 2,
            "The main and trailing actions each receive exactly one player lifetime.");
        AssertUnits(_attacker with { Hp = 75 }, _reactor with { Hp = 70 }, "completed queue terminal");

        int transientCount = CountTransientNodes(_board.unit_layer);
        for (int index = 0; index < 5; index++) _board._controller.AdvancePresentation(1);
        await Frames(2);
        AssertUnits(_attacker with { Hp = 75 }, _reactor with { Hp = 70 }, "post-completion stable terminal");
        _test.Eq(CountTransientNodes(_board.unit_layer), transientCount,
            "Advancing after completion cannot replay a stage or allocate new transient nodes.");
        _test.Eq(transientCount, 0, "Completed stages release captions, effects, and audio.");
    }

    private async Task CheckCancellationDuringReaction()
    {
        Configure();
        _test.True(_board._controller.PlayPresentation(BuildFlow()), "A fresh staged queue starts after completion.");
        bool reachedFirstReaction = false;
        for (int frame = 0; _board._controller.IsPresentationPlaying && frame < 200; frame++)
        {
            if (_board._controller.CurrentActionPlayer is BattleReactionSequencePresentationPlayer
                { Current: BattleOrbitReactionPresentationPlayer reaction })
            {
                reachedFirstReaction = true;
                if (!reaction.ImpactApplied) break;
            }
            _board._controller.AdvancePresentation(0.02);
            await Frames(1);
        }
        _test.True(reachedFirstReaction, "Cancellation is staged after the incoming contact hands off to reaction flight.");

        _board._controller.CancelPresentation();
        _board._controller.CancelPresentation();
        await Frames(2);

        _test.False(_board._controller.IsPresentationPlaying, "Cancellation clears the active player and queued trailing action.");
        AssertUnits(_attacker with { Hp = 75 }, _reactor with { Hp = 80 }, "cancelled committed terminal");
        _test.Eq(CountTransientNodes(_board.unit_layer), 0,
            "Repeated cancellation is idempotent and releases every transient presentation node.");
    }

    private IReadOnlyList<BattleActionPresentation> BuildFlow()
    {
        BattleActionUnitSnapshot reactorAfterIncoming = _reactor with { Hp = 80 };
        BattleActionUnitSnapshot attackerAfterFirst = _attacker with { Hp = 90 };
        BattleActionUnitSnapshot attackerAfterSecond = _attacker with { Hp = 75 };
        BattleActionUnitSnapshot reactorAfterTrailing = reactorAfterIncoming with { Hp = 70 };

        var firstReaction = new BattleOrbitReactionPresentation(
            reactorAfterIncoming, _attacker, reactorAfterIncoming, attackerAfterFirst,
            true, 10, 0, false, "arcane_orbit");
        var secondReaction = new BattleOrbitReactionPresentation(
            reactorAfterIncoming, attackerAfterFirst, reactorAfterIncoming, attackerAfterSecond,
            true, 15, 0, false, "arcane_orbit");
        var terminal = new[] { attackerAfterSecond, reactorAfterIncoming };
        var participants = new BattlePresentationParticipantTimeline(new[] { _attacker, _reactor }, new[]
        {
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Prelude, 0,
                new[] { _attacker, _reactor }),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.BeforeContact, 0,
                new[] { _attacker, _reactor }),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Contact, 0,
                new[] { _attacker, reactorAfterIncoming }),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Terminal, 0, terminal),
        });
        var main = new BattleMeleeStrikePresentation(BattleMeleeStrikePresentationStyle.WeaponAttack,
            _attacker, _reactor, _attacker, reactorAfterIncoming, reactorAfterIncoming,
            BattleFacing.East, true, false, false, 20, 0)
        {
            Participants = participants,
            FollowUps = new BattleActionPresentation[] { firstReaction, secondReaction },
        };
        var trailing = new BattleMeleeStrikePresentation(BattleMeleeStrikePresentationStyle.WeaponAttack,
            attackerAfterSecond, reactorAfterIncoming, attackerAfterSecond, reactorAfterTrailing,
            reactorAfterTrailing, BattleFacing.East, true, false, false, 10, 0);
        return new BattleActionPresentation[] { main, trailing };
    }

    private void Configure()
    {
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < 7; y++)
        for (int x = 0; x < 7; x++)
        {
            var coord = new Vector2I(x, y);
            cells.Add(coord, new BattleBoardCellSnapshot(coord, 4, "land", null, null));
        }
        var units = new[] { _attacker, _reactor }.ToDictionary(unit => unit.UnitId, unit =>
            new BattleBoardUnitSnapshot(unit.UnitId, unit.DisplayName, unit.FactionId, unit.IsAlive,
                unit.Anchor, new[] { unit.Anchor }, unit.SpriteAssetId, unit.Hp, unit.MaxHp, unit.Facing));
        _board.Configure(new BattleBoardRenderSnapshot("reaction-flow", new(7, 7), "canyon", _attacker.UnitId,
            cells, units, null, null, new[] { _attacker.UnitId }), _reactor.Anchor);
    }

    private static BattleActionUnitSnapshot Unit(string id, Vector2I coord) => new(
        id, id, id == "attacker" ? "player" : "enemy", "battle.unit.player.warrior",
        coord, Vector2I.One, BattleFacing.East, 4, 100, 100, 0, 0, true);

    private void AssertUnits(BattleActionUnitSnapshot attacker, BattleActionUnitSnapshot reactor, string phase)
    {
        AssertUnit(attacker, phase);
        AssertUnit(reactor, phase);
    }

    private void AssertUnit(BattleActionUnitSnapshot expected, string phase)
    {
        Node2D token = _board.unit_layer.GetNodeOrNull<Node2D>(expected.UnitId.ToString());
        _test.True(token != null, $"{phase}/{expected.UnitId}: token exists.");
        if (token == null) return;
        _test.Eq(token.Visible, expected.IsAlive, $"{phase}/{expected.UnitId}: visibility matches snapshot.");
        _test.Eq(token.TokenHealthText().Text, $"{expected.Hp}/{expected.MaxHp}",
            $"{phase}/{expected.UnitId}: HP matches snapshot.");
        _test.Eq(token.GetMeta("board_coord").AsVector2I(), expected.Anchor,
            $"{phase}/{expected.UnitId}: board position matches snapshot.");
    }

    private void AssertHp(string unitId, int expected, string phase)
    {
        Node2D token = _board.unit_layer.GetNode<Node2D>(unitId);
        _test.Eq(token.TokenHealthText().Text, $"{expected}/100", phase);
    }

    private static int CountTransientNodes(Node node)
    {
        string name = node.Name.ToString();
        int count = name.StartsWith("MeleeStrike", StringComparison.Ordinal)
            || name.StartsWith("OrbitReaction", StringComparison.Ordinal) ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += CountTransientNodes(child);
        return count;
    }

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
