using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Actual board and all action players, with detached contact facts. Not a gameplay E2E.
public partial class run_battle_damage_caption_regression : LifecycleTestSceneTree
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
            string captureDirectory = OS.GetEnvironment("MAGIC_DAMAGE_CAPTION_CAPTURE_DIR");
            foreach (Vector2I size in new[] { new Vector2I(1280, 720), new Vector2I(3840, 2160) })
            {
                Root.ContentScaleSize = Vector2I.Zero;
                Root.Size = size;
                _board.SetViewportSize(size);
                for (int scenario = 0; scenario < 6; scenario++)
                {
                    int height = scenario == 4 ? -2 : scenario == 5 ? 8 : 4;
                    BattleFacing facing = (BattleFacing)(scenario % 4);
                    StringName art = scenario == 4 ? "battle.unit.enemy.wolf"
                        : scenario == 5 ? "" : "battle.unit.player.shield_warrior";
                    Vector2I footprint = scenario == 4 ? new(2, 2) : Vector2I.One;
                    var target = new BattleActionUnitSnapshot("target", "目标", "enemy", art,
                        new(3, 3), footprint, facing, height, 100, 100, 8, 8, true);
                    var source = new BattleActionUnitSnapshot("source", "攻击者", "player",
                        "battle.unit.player.warrior", target.Anchor + BattleFacingRules.Direction(facing) * 2,
                        Vector2I.One, BattleFacing.East, height, 100, 100, 0, 0, true);
                    float? baseline = null;
                    foreach (string action in new[] { "melee", "shadow", "chain", "heavy", "fireball", "repeat" })
                    {
                        Configure(source, target);
                        await Frames(1);
                        using IBattleActionPresentationPlayer player = CreatePlayer(action, source, target);
                        Label caption = null;
                        for (int frame = 0; player.IsPlaying && frame < 2000 && caption == null; frame++)
                        {
                            player.Advance(0.001);
                            caption = DamageLabels().FirstOrDefault();
                        }
                        _test.True(caption != null, $"{action}: contact produces the actual damage label.");
                        if (caption == null) continue;
                        Control bar = _board.unit_layer.GetNode<Control>("target/HealthBarRoot");
                        Vector2 anchor = _board.unit_layer.ToLocal(bar.GetGlobalTransform() * new Vector2(bar.Size.X / 2, 0));
                        float offset = caption.Position.Y - anchor.Y;
                        baseline ??= offset;
                        _test.True(Math.Abs(offset - baseline.Value) < 0.2f,
                            $"{action}: same initial height above health bar across players ({offset}, {baseline}).");
                        _test.Eq(caption.GetThemeFontSize("font_size"), 44, $"{action}: common damage font size.");
                        _test.Eq(caption.GetThemeConstant("outline_size"), 8, $"{action}: common outline.");
                        _test.True(!caption.ZAsRelative && caption.ZIndex == 4094, $"{action}: foreground damage layer.");
                        AssertAboveBar(caption, bar, action);
                        Label details = caption.GetNodeOrNull<Label>("Details");
                        _test.True(details != null && details.Text.Contains("护盾"), $"{action}: shield details retained below damage.");
                        if (details != null) AssertAboveBar(details, bar, action + " details");

                        // Body recoil cannot drag the label down into the character artwork.
                        Sprite2D body = _board.unit_layer.GetNodeOrNull<Sprite2D>("target/UnitSprite");
                        Vector2 bodyPosition = body?.Position ?? Vector2.Zero;
                        if (body != null) body.Position += new Vector2(13, 70);
                        for (int frame = 0; frame < 3; frame++) player.Advance(0.01);
                        _test.True(caption.Position.Y <= anchor.Y + offset && caption.Position.Y >= anchor.Y + offset - 11,
                            $"{action}: a bounded upward track independent of body recoil.");
                        AssertAboveBar(caption, bar, action);
                        if (body != null) body.Position = bodyPosition;
                        if (scenario == 0 && DisplayServer.GetName() != "headless" && captureDirectory.Length > 0)
                            await Capture(captureDirectory, $"{action}_{size.X}x{size.Y}");

                        if (action == "repeat")
                        {
                            Label first = caption;
                            Label second = null;
                            for (int frame = 0; player.IsPlaying && frame < 500 && second == null; frame++)
                            {
                                player.Advance(0.001);
                                second = DamageLabels().FirstOrDefault(label => label != first);
                            }
                            _test.True(second != null, "A second real hit produces a second caption.");
                            if (second != null)
                                _test.True(Math.Abs(second.Position.Y - anchor.Y - baseline.Value) < 0.2f,
                                    "Consecutive hits retain the same starting height.");
                        }
                        player.Dispose();
                        _test.False(DamageLabels().Any(), $"{action}: cancel removes the damage nodes.");
                    }
                }
            }
        }
        catch (Exception exception) { _test.Fail($"Damage caption regression: {exception}"); }
        finally
        {
            _board?.QueueFree();
            await Frames(2);
            RequestTestExit(_test.Finish("Battle damage caption regression"));
        }
    }

    private IEnumerable<Label> DamageLabels() => _board.unit_layer.GetChildren().OfType<Label>()
        .Where(label => label.Text == "−12");

    private void AssertAboveBar(Label label, Control bar, string action) =>
        _test.True(label.GetGlobalRect().End.Y < bar.GetGlobalRect().Position.Y,
            action + ": the complete text rectangle stays above the health bar.");

    private void Configure(BattleActionUnitSnapshot source, BattleActionUnitSnapshot target)
    {
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < 7; y++)
        for (int x = 0; x < 7; x++)
        {
            Vector2I coord = new(x, y);
            cells.Add(coord, new(coord, target.Height, "land", null, null));
        }
        var units = new Dictionary<StringName, BattleBoardUnitSnapshot>();
        foreach (BattleActionUnitSnapshot unit in new[] { source, target })
        {
            var occupied = new List<Vector2I>();
            for (int y = 0; y < unit.Footprint.Y; y++)
            for (int x = 0; x < unit.Footprint.X; x++) occupied.Add(unit.Anchor + new Vector2I(x, y));
            units.Add(unit.UnitId, new(unit.UnitId, unit.DisplayName, unit.FactionId, true, unit.Anchor,
                occupied, unit.SpriteAssetId, unit.Hp, unit.MaxHp, unit.Facing));
        }
        _board.Configure(new BattleBoardRenderSnapshot("captions", new(7, 7), "canyon", source.UnitId,
            cells, units, null, null, new[] { source.UnitId }), target.Anchor);
        _board.Scale = Vector2.One * (Root.Size.Y / 720f * 1.3f);
        Node2D targetToken = _board.unit_layer.GetNode<Node2D>("target");
        _board.Position += (Vector2)Root.Size * new Vector2(0.5f, 0.72f) - targetToken.GlobalPosition;
    }

    private IBattleActionPresentationPlayer CreatePlayer(string kind, BattleActionUnitSnapshot source,
        BattleActionUnitSnapshot target)
    {
        BattleActionUnitSnapshot after = target with { Hp = 88, Shield = 0 };
        BattleFacing attack = BattleFacingRules.FaceVector(target.Anchor - source.Anchor, source.Facing);
        var board = _board._controller;
        switch (kind)
        {
            case "melee":
                return new BattleMeleeStrikePresentationPlayer(board, new(BattleMeleeStrikePresentationStyle.WeaponAttack,
                    source, target, source, after, after, attack, true, true, false, 12, 8));
            case "shadow":
                return new BattleActionPresentationPlayer(board, new(BattleBlinkStrikePresentationStyle.ShadowBlink,
                    source, target, source, after, after, source.Anchor, source.Anchor, source.Facing, attack,
                    true, true, true, true, true, BattleAttackSide.Rear, 12, 8, false, source.Height));
            case "chain":
                return new BattleChainPresentationPlayer(board, new(BattleChainPresentationStyle.Lightning, source, source,
                    new[] { new BattleChainPresentationHop(source, target, after, source.Anchor, target.Anchor,
                        false, false, null, 12, 8, true, true) }, new[] { after }, false, false));
            case "heavy":
                return new BattleHeavyBlowPresentationPlayer(board, new(BattleWindupPresentationStyle.HeavyWeapon,
                    BattleWindupPresentationKind.Released, 1, 1, source, target, source, after, after, attack,
                    true, true, true, 12, 8, false, BattleWindupStopReason.None, ""));
            case "fireball":
                var cells = new[] { new BattleGroundImpactCell(target.Anchor, target.Height) };
                return new BattleFireballPresentationPlayer(board, new(BattleGroundPresentationStyle.Fireball, source, source,
                    target.Anchor, target.Anchor, target.Height, BattleGroundImpactOutcome.Released, cells, cells,
                    Array.Empty<BattleGroundImpactCell>(), Array.Empty<BattleGroundBarrierContact>(), new[] { source, target },
                    new[] { source, after }, new[] { new BattleGroundImpactTarget(target, after, 12, 8, true, true,
                        false, Array.Empty<BattleGroundImpactSave>()) }, 0, 0, false, new[] { source, after }));
            case "repeat":
                var second = after with { Hp = 76 };
                return new BattleRepeatAttackPresentationPlayer(board, new(BattleRepeatAttackPresentationStyle.MeleeWeapon,
                    source, target, new[] {
                        new BattleRepeatAttackPresentationStage(0, source, target, source, after, new[] { source, after },
                            true, true, false, 12, 8, false, 0, attack),
                        new BattleRepeatAttackPresentationStage(1, source, after, source, second, new[] { source, second },
                            true, false, false, 12, 0, false, 0, attack),
                    }, new[] { source, second }, BattleRepeatAttackPresentationEndReason.Completed));
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private async Task Capture(string directory, string name)
    {
        System.IO.Directory.CreateDirectory(directory);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, name + ".png")), Error.Ok, "Native capture saved.");
    }

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++) await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
