using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Detached committed checkpoints through the real board and action players.
// Runtime capture and gameplay ordering are covered by the reaction facts runner.
public partial class run_battle_action_participant_playback_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BattleBoard2D _board;
    private readonly BattleActionUnitSnapshot _source = Unit("source", new(2, 3))
        with { Facing = BattleFacing.North, FacingLocked = true };
    private readonly BattleActionUnitSnapshot _target = Unit("target", new(3, 3));
    private readonly BattleActionUnitSnapshot _reaction = Unit("reaction", new(4, 2));
    private readonly BattleActionUnitSnapshot _spawned = Unit("spawned", new(4, 4)) with { Hp = 0, IsAlive = false };
    private readonly BattleActionUnitSnapshot _removed = Unit("removed", new(2, 4));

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
            foreach (string kind in new[] { "melee", "blink", "windup", "chain", "shot" })
            {
                CheckContactAndTerminal(kind);
                CheckCancelBeforeContact(kind);
            }
            CheckLaterHopRevivesEarlierTarget();
            CheckLandingWithoutAttack();
        }
        catch (Exception exception) { _test.Fail($"Participant playback: {exception}"); }
        finally
        {
            _board?.QueueFree();
            await Frames(2);
            RequestTestExit(_test.Finish("Battle action participant playback regression"));
        }
    }

    private static BattleActionUnitSnapshot Unit(string id, Vector2I coord) => new(
        id, id, id == "source" ? "player" : "enemy", "battle.unit.player.warrior",
        coord, Vector2I.One, BattleFacing.East, 4, 100, 100, 0, 0, true);

    private BattleActionUnitSnapshot[] Before() => new[] { _source, _target, _reaction, _spawned, _removed };
    private BattleActionUnitSnapshot[] Contact() => new[] {
        _source, _target with { Hp = 80, Anchor = _target.Anchor + Vector2I.Right }, _reaction with { Hp = 0, IsAlive = false },
        _spawned with { Hp = 40, IsAlive = true }, _removed with { IsAlive = false }
    };
    private BattleActionUnitSnapshot[] Terminal() => new[] {
        _source, _target with { Hp = 90 }, _reaction with { Hp = 35, IsAlive = true },
        _spawned with { Hp = 50, IsAlive = true }, _removed with { IsAlive = false }
    };

    private BattlePresentationParticipantTimeline Timeline() => new(Before(), new[] {
        new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Prelude, 0, Before()),
        new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.BeforeContact, 0, Before()),
        new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Contact, 0, Contact()),
        new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Terminal, 0, Terminal())
    });

    private void CheckContactAndTerminal(string kind)
    {
        Configure();
        using IBattleActionPresentationPlayer player = CreatePlayer(kind, CreateFact(kind) with { Participants = Timeline() });
        _test.True(player.IsPlaying, kind + ": starts the real action player.");
        AssertUnits(Before(), kind + " initial");
        player.Advance(0.01);
        AssertUnits(Before(), kind + " before contact");
        for (int frame = 0; player.IsPlaying && !player.ImpactApplied && frame < 200; frame++) player.Advance(0.01);
        _test.True(player.ImpactApplied, kind + ": reaches contact.");
        AssertUnits(Contact(), kind + " contact");
        if (kind != "chain")
        {
            Node2D source = _board.unit_layer.GetNode<Node2D>("source");
            _test.Eq(source.GetMeta("facing").AsInt32(), (int)BattleFacing.East,
                kind + ": contact checkpoints retain temporary attack facing.");
            _test.Eq(source.TokenDirectionMarker().Facing, BattleFacing.North,
                kind + ": locked defensive marker does not turn with artwork.");
        }
        Drain(player);
        AssertUnits(Terminal(), kind + " terminal");
        _test.Eq(_board.unit_layer.GetNode<Node2D>("source").GetMeta("facing").AsInt32(), (int)BattleFacing.North,
            kind + ": terminal projection restores the committed facing.");
    }

    private void CheckCancelBeforeContact(string kind)
    {
        Configure();
        IBattleActionPresentationPlayer player = CreatePlayer(kind, CreateFact(kind) with { Participants = Timeline() });
        try
        {
            player.Advance(0.01);
            _test.False(player.ImpactApplied, kind + ": cancellation occurs before contact.");
            player.Dispose();
            player.Dispose();
            _test.False(player.IsPlaying, kind + ": disposal is idempotent.");
            AssertUnits(Terminal(), kind + " cancelled terminal");
        }
        finally { player.Dispose(); }
    }

    private void CheckLaterHopRevivesEarlierTarget()
    {
        Configure();
        BattleActionUnitSnapshot dead = _target with { Hp = 0, IsAlive = false };
        BattleActionUnitSnapshot revived = _target with { Hp = 35, IsAlive = true };
        BattleActionUnitSnapshot secondAfter = _reaction with { Hp = 80 };
        BattleActionUnitSnapshot[] firstContact = { _source, dead, _reaction };
        BattleActionUnitSnapshot[] secondContact = { _source, revived, secondAfter };
        var timeline = new BattlePresentationParticipantTimeline(new[] { _source, _target, _reaction }, new[] {
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Prelude, 0, new[] { _source, _target, _reaction }),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.BeforeContact, 0, new[] { _source, _target, _reaction }),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Contact, 0, firstContact),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.BeforeContact, 1, firstContact),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Contact, 1, secondContact),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Terminal, 0, secondContact)
        });
        var fact = new BattleChainPresentation(BattleChainPresentationStyle.Lightning, _source, _source, new[] {
            new BattleChainPresentationHop(_source, _target, dead, _source.Anchor, _target.Anchor, false, false, null, 100, 0, false, false),
            new BattleChainPresentationHop(dead, _reaction, secondAfter, _target.Anchor, _reaction.Anchor, false, false, null, 20, 0, false, false)
        }, secondContact, false, false) { Participants = timeline };
        using var player = new BattleChainPresentationPlayer(_board._controller, fact);
        for (int frame = 0; player.IsPlaying && player.AppliedHopCount < 2 && frame < 200; frame++) player.Advance(0.01);
        _test.Eq(player.AppliedHopCount, 2, "Both chain contacts execute.");
        AssertUnits(secondContact, "second hop revival");
        for (int frame = 0; player.IsPlaying && frame < 200; frame++)
        {
            player.Advance(0.01);
            AssertUnits(secondContact, "old death fade cannot hide later revival");
        }
        _test.False(player.IsPlaying, "The revived chain completes in bounded time.");
    }

    private void CheckLandingWithoutAttack()
    {
        Configure();
        var landing = new[] { _source, _target, _reaction with { Hp = 45 }, _spawned, _removed };
        var timeline = new BattlePresentationParticipantTimeline(Before(), new[] {
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Prelude, 0, Before()),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Landing, 0, landing),
            new BattlePresentationParticipantCheckpoint(BattlePresentationCheckpointKind.Terminal, 0, landing)
        });
        var fact = (BattleBlinkStrikePresentation)CreateFact("blink");
        using var player = new BattleActionPresentationPlayer(_board._controller,
            fact with { AttackCompleted = false, TargetAfter = _target, TargetAtImpact = _target, Participants = timeline });
        Drain(player);
        _test.False(player.ImpactApplied, "Interrupted blink does not fabricate an attack.");
        AssertUnits(landing, "landing reaction survives interruption");
    }

    private BattleActionPresentation CreateFact(string kind)
    {
        var contact = _target with { Hp = 80, Anchor = _target.Anchor + Vector2I.Right };
        var terminal = _target with { Hp = 90 };
        return kind switch {
            "shot" => new BattleRangedShotPresentation(_source, _target, _source, terminal, contact,
                BattleFacing.East, true, false, 20, 0, false, null, "aimed_shot"),
            "melee" => new BattleMeleeStrikePresentation(BattleMeleeStrikePresentationStyle.WeaponAttack,
                _source, _target, _source, terminal, contact, BattleFacing.East, true, false, false, 20, 0),
            "blink" => new BattleBlinkStrikePresentation(BattleBlinkStrikePresentationStyle.ShadowBlink,
                _source, _target, _source, terminal, contact, _source.Anchor, _source.Anchor, _source.Facing,
                BattleFacing.East, true, true, true, false, false, BattleAttackSide.Front, 20, 0, false, 4),
            "windup" => new BattleWindupPresentation(BattleWindupPresentationStyle.HeavyWeapon,
                BattleWindupPresentationKind.Released, 1, 1, _source, _target, _source, terminal, contact,
                BattleFacing.East, true, true, false, 20, 0, false, BattleWindupStopReason.None, ""),
            "chain" => new BattleChainPresentation(BattleChainPresentationStyle.Lightning, _source, _source,
                new[] { new BattleChainPresentationHop(_source, _target, contact, _source.Anchor, _target.Anchor,
                    false, false, null, 20, 0, false, false) }, Terminal(), false, false),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    private IBattleActionPresentationPlayer CreatePlayer(string kind, BattleActionPresentation fact) => kind switch {
        "shot" => BattleAnimationTemplate.Create(_board._controller, fact, BattleAnimationProfiles.Production,
            new BattlePresentationPlaybackOptions { Muted = true }),
        "melee" => new BattleMeleeStrikePresentationPlayer(_board._controller, (BattleMeleeStrikePresentation)fact),
        "blink" => new BattleActionPresentationPlayer(_board._controller, (BattleBlinkStrikePresentation)fact),
        "windup" => new BattleHeavyBlowPresentationPlayer(_board._controller, (BattleWindupPresentation)fact),
        "chain" => new BattleChainPresentationPlayer(_board._controller, (BattleChainPresentation)fact),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private void Configure()
    {
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < 7; y++)
        for (int x = 0; x < 7; x++) { Vector2I coord = new(x, y); cells.Add(coord, new(coord, 4, "land", null, null)); }
        var units = Before().ToDictionary(unit => unit.UnitId, unit => new BattleBoardUnitSnapshot(
            unit.UnitId, unit.DisplayName, unit.FactionId, unit.IsAlive, unit.Anchor, new[] { unit.Anchor },
            unit.SpriteAssetId, unit.Hp, unit.MaxHp, unit.Facing));
        _board.Configure(new BattleBoardRenderSnapshot("participant-playback", new(7, 7), "canyon", _source.UnitId,
            cells, units, null, null, new[] { _source.UnitId }), _target.Anchor);
    }

    private void AssertUnits(IEnumerable<BattleActionUnitSnapshot> units, string phase)
    {
        foreach (var unit in units)
        {
            Node2D token = _board.unit_layer.GetNodeOrNull<Node2D>(unit.UnitId.ToString());
            _test.True(token != null, $"{phase}/{unit.UnitId}: token exists.");
            if (token == null) continue;
            _test.Eq(token.Visible, unit.IsAlive, $"{phase}/{unit.UnitId}: committed presence.");
            _test.Eq(token.TokenHealthText().Text, $"{unit.Hp}/{unit.MaxHp}", $"{phase}/{unit.UnitId}: committed HP.");
            _test.Eq(token.GetMeta("board_coord").AsVector2I(), unit.Anchor,
                $"{phase}/{unit.UnitId}: committed position.");
        }
    }

    private void Drain(IBattleActionPresentationPlayer player)
    {
        for (int frame = 0; player.IsPlaying && frame < 300; frame++) player.Advance(0.01);
        _test.False(player.IsPlaying, "Action completes in bounded presentation time.");
    }

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++) await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
