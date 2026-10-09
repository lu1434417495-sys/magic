using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Native design study. It uses the production board and mage attack art, but deliberately
// has no skill command, barrier instance, collision rule, or simulated combat result.
public partial class ForceWallAnimationStudy : Control, IApplicationShutdownParticipant
{
    private const double Duration = BattleForceWallEffect.DurationSeconds;
    private readonly Vector2I _center = new(7, 7);
    private ApplicationLifetimeCoordinator _coordinator;
    private BattleBoard2D _board;
    private SubViewportContainer _canvas;
    private SubViewport _viewport;
    private BattleForceWallEffect _wall;
    private BattlePresentationBodyPose _pose;
    private BattleUnitAttackFrames _frames;
    private Node2D _mageToken;
    private BattleActionUnitSnapshot _mage;
    private OptionButton _facingChoice, _lengthChoice;
    private CheckButton _heightChoice, _loopChoice;
    private Button _playButton;
    private HSlider _timeline;
    private Label _clock;
    private bool _playing = true, _seeking, _closed, _captureBusy;
    private double _time;

    string IApplicationShutdownParticipant.ShutdownParticipantId => $"force-wall-study:{GetInstanceId()}";
    ApplicationShutdownParticipantStage IApplicationShutdownParticipant.ShutdownStage => ApplicationShutdownParticipantStage.Runtime;
    int IApplicationShutdownParticipant.ShutdownOrder => 0;
    ValueTask IApplicationShutdownParticipant.CloseForApplicationShutdownAsync(ShutdownReport report)
    {
        Close();
        return ValueTask.CompletedTask;
    }

    public override void _Ready()
    {
        _coordinator = GetNode<ApplicationLifetimeCoordinator>("/root/ApplicationLifetimeCoordinator");
        _coordinator.RegisterParticipant(this);
        BuildInterface();
        Rebuild();
        SetProcess(true);
        if (!string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("MAGIC_FORCE_WALL_STUDY_CAPTURE_DIR"))
            || !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("MAGIC_FORCE_WALL_STUDY_RECORD_DIR")))
            _ = CaptureFromEnvironment();
    }

    private void BuildInterface()
    {
        var background = new ColorRect { Color = Color.FromHtml("#111b29"), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(background); background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var margin = new MarginContainer(); AddChild(margin); margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 18);
        var column = new VBoxContainer(); column.AddThemeConstantOverride("separation", 10); margin.AddChild(column);
        var heading = new HBoxContainer(); column.AddChild(heading);
        var title = new Label { Text = "力场墙 · 原生设计样片 / 规则尚未接入", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 24); heading.AddChild(title);
        var exit = new Button { Text = "退出" }; exit.Pressed += () => _coordinator.RequestExit(); heading.AddChild(exit);
        var note = new Label { Text = "银蓝平面、墙脚与端点锚。此处仅展示画面；不会生成战斗墙体或阻挡。" };
        column.AddChild(note);
        _canvas = new SubViewportContainer { Stretch = true, SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new(400, 300) };
        column.AddChild(_canvas);
        _viewport = new SubViewport { Disable3D = true, GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always, HandleInputLocally = false };
        _canvas.AddChild(_viewport);
        _board = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_board_2d.tscn")
            .Instantiate<BattleBoard2D>();
        _viewport.AddChild(_board);
        _board.MinimumCameraZoom = .35f;
        _canvas.Resized += ResizeBoard;
        ResizeBoard();
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 12); column.AddChild(row);
        _facingChoice = Choice(row, "方向", new[] { "右前", "左前", "左后", "右后" });
        _lengthChoice = Choice(row, "墙长", new[] { "3 格", "5 格" });
        _heightChoice = new CheckButton { Text = "高差样例" }; row.AddChild(_heightChoice);
        _loopChoice = new CheckButton { Text = "循环", ButtonPressed = true }; row.AddChild(_loopChoice);
        _facingChoice.ItemSelected += _ => Rebuild();
        _lengthChoice.ItemSelected += _ => Rebuild();
        _heightChoice.Toggled += _ => Rebuild();
        _timeline = new HSlider { MinValue = 0, MaxValue = Duration, Step = 1.0 / 120,
            SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddChild(_timeline);
        _timeline.ValueChanged += seconds =>
        {
            if (_seeking) return;
            _playing = false; _playButton.Text = "播放"; Seek(seconds);
        };
        var transport = new HBoxContainer(); column.AddChild(transport);
        _playButton = new Button { Text = "暂停" }; transport.AddChild(_playButton);
        _playButton.Pressed += () => { _playing = !_playing; _playButton.Text = _playing ? "暂停" : "播放"; };
        var restart = new Button { Text = "重播" }; transport.AddChild(restart);
        restart.Pressed += () => { Seek(0); _playing = true; _playButton.Text = "暂停"; };
        var step = new Button { Text = "逐帧" }; transport.AddChild(step);
        step.Pressed += () => { _playing = false; _playButton.Text = "播放"; Seek(_time + 1.0 / 60); };
        var screenshot = new Button { Text = "保存截图" }; transport.AddChild(screenshot);
        screenshot.Pressed += () => _ = SaveScreenshot();
        _clock = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Right };
        transport.AddChild(_clock);
    }

    private static OptionButton Choice(Node parent, string label, IReadOnlyList<string> options)
    {
        parent.AddChild(new Label { Text = label });
        var choice = new OptionButton();
        foreach (string option in options) choice.AddItem(option);
        parent.AddChild(choice);
        return choice;
    }

    private void ResizeBoard()
    {
        if (_board == null || _canvas == null) return;
        _board.SetViewportSize(_canvas.Size);
    }

    private void Rebuild()
    {
        if (_closed || _board == null) return;
        _pose?.Restore(); _pose = null;
        if (_wall != null && GodotObject.IsInstanceValid(_wall))
        { _wall.GetParent()?.RemoveChild(_wall); _wall.QueueFree(); }
        _wall = null;
        BattleFacing facing = (BattleFacing)_facingChoice.Selected;
        Vector2I direction = BattleFacingRules.Direction(facing);
        Vector2I across = new(-direction.Y, direction.X);
        int length = _lengthChoice.Selected == 1 ? 5 : 3;
        bool high = _heightChoice.ButtonPressed;
        Vector2I caster = _center - direction * 4;
        Vector2I target = _center + direction * 3;
        var elevated = new HashSet<Vector2I>();
        if (high)
            for (int i = -(length / 2); i <= length / 2; i++)
                for (int depth = -1; depth <= 1; depth++)
                    elevated.Add(_center + across * i + direction * depth);
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < 15; y++)
            for (int x = 0; x < 15; x++)
            {
                Vector2I coord = new(x, y);
                int height = elevated.Contains(coord) ? 1 : 0;
                cells.Add(coord, new(coord, height, "land", null, null));
            }
        var mageBoard = new BattleBoardUnitSnapshot("study_mage", "法师", "player", true,
            caster, new[] { caster }, "battle.unit.player.mage", 100, 100, facing);
        var targetBoard = new BattleBoardUnitSnapshot("study_target", "目标参照", "enemy", true,
            target, new[] { target }, "battle.unit.player.shield_warrior", 100, 100);
        var units = new Dictionary<StringName, BattleBoardUnitSnapshot>
        { [mageBoard.UnitId] = mageBoard, [targetBoard.UnitId] = targetBoard };
        var edges = new List<BattleBoardEdgeSnapshot>();
        foreach (BattleBoardCellSnapshot cell in cells.Values)
            foreach (Vector2I side in new[] { Vector2I.Right, Vector2I.Down })
            {
                Vector2I neighbor = cell.Coord + side;
                int low = cells.TryGetValue(neighbor, out var next) ? next.Height : -1;
                if (cell.Height <= low) continue;
                edges.Add(new(cell.Coord, neighbor, side, Enumerable.Range(low + 1, cell.Height - low),
                    BattleEdgeRenderKind.None, 0, cell.Height, false));
            }
        var snapshot = new BattleBoardRenderSnapshot("force_wall_study", new(15, 15), "canyon",
            mageBoard.UnitId, cells, units, edges, Array.Empty<Vector2I>(), new[] { mageBoard.UnitId });
        _board.Configure(snapshot, _center);
        _mage = new("study_mage", "法师", "player", "battle.unit.player.mage", caster,
            Vector2I.One, facing, 0, 100, 100, 0, 0, true);
        _mageToken = _board.unit_layer.GetNodeOrNull<Node2D>("study_mage");
        _frames = _board._controller.ResolvePresentationAttackFrames(_mage, facing);
        if (_mageToken != null) _pose = new(_mageToken, _board._controller.PresentationGroundBias);
        var points = new List<Vector2>();
        for (int i = -(length / 2); i <= length / 2; i++)
        {
            Vector2I coord = _center + across * i;
            // The near edge of each occupied wall cell faces the caster.
            Vector2 edgeCoord = (Vector2)coord - (Vector2)direction * .5f;
            points.Add(_board._controller.PresentationGroundPosition(edgeCoord, cells[coord].Height));
        }
        // Cell centres alone would make a three-cell wall only two cells long.
        points.Insert(0, points[0] - (points[1] - points[0]) * .5f);
        points.Add(points[^1] + (points[^1] - points[^2]) * .5f);
        _wall = new BattleForceWallEffect { Name = "ForceWallStudy", ZIndex = _board._controller.PresentationDepth(_center) + 1 };
        _board.unit_layer.AddChild(_wall);
        _wall.Configure(points, _board._controller.PresentationTileWidth);
        Rect2 bounds = new(points[0], Vector2.Zero);
        foreach (Vector2 point in points) bounds = bounds.Expand(point + Vector2.Up * _board._controller.PresentationTileWidth);
        bounds = bounds.Expand(_mageToken?.Position ?? points[0]).Expand(points[^1]);
        bounds = bounds.Expand(_board._controller.PresentationGroundPosition(target, cells[target].Height));
        _board.FrameViewportBounds(bounds.GrowIndividual(180, 170, 180, 145));
        Seek(0);
    }

    public override void _Process(double delta)
    {
        if (!_playing || _captureBusy || _closed) return;
        double next = _time + Math.Clamp(delta, 0, .05);
        if (next >= Duration)
        {
            if (_loopChoice.ButtonPressed) next %= Duration;
            else { next = Duration; _playing = false; _playButton.Text = "播放"; }
        }
        Seek(next);
    }

    private void Seek(double seconds)
    {
        _time = Math.Clamp(seconds, 0, Duration);
        _wall?.Seek((float)_time);
        if (_mageToken != null && GodotObject.IsInstanceValid(_mageToken) && _pose != null)
        {
            _pose.Restore();
            if (_time >= .08 && _time < 1.15)
            {
                BattleUnitAttackPose pose = _time < .28 ? BattleUnitAttackPose.Raise
                    : _time < .52 ? BattleUnitAttackPose.Backswing
                    : _time < .95 ? BattleUnitAttackPose.Contact
                    : _time < 1.08 ? BattleUnitAttackPose.FollowThrough : BattleUnitAttackPose.Recover;
                _board._controller.SetPresentationAttackFrame(_mageToken, _frames, pose, _pose.Scale);
            }
        }
        _seeking = true; _timeline.Value = _time; _seeking = false;
        _clock.Text = $"{_time:F2} / {Duration:F2} 秒";
    }

    private async Task SaveScreenshot()
    {
        if (DisplayServer.GetName() == "headless") return;
        string directory = ProjectSettings.GlobalizePath("user://force_wall_study");
        Directory.CreateDirectory(directory);
        await SaveFrame(Path.Combine(directory, $"force_wall_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png"));
    }

    private async Task SaveFrame(string path)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (_closed) return;
        using Image image = GetViewport().GetTexture().GetImage();
        Error error = image.SavePng(path);
        if (error != Error.Ok) throw new IOException($"Force wall study capture failed: {path}: {error}");
    }

    private async Task CaptureFromEnvironment()
    {
        _captureBusy = true; _playing = false;
        bool passed = false;
        int captured = 0;
        try
        {
            await WaitForSceneFrames(3);
            string stills = System.Environment.GetEnvironmentVariable("MAGIC_FORCE_WALL_STUDY_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(stills))
            {
                Directory.CreateDirectory(stills);
                for (int facing = 0; facing < 4; facing++)
                    for (int length = 0; length < 2; length++)
                        for (int height = 0; height < 2; height++)
                        {
                            _facingChoice.Select(facing); _lengthChoice.Select(length); _heightChoice.SetPressedNoSignal(height == 1);
                            Rebuild();
                            await WaitForSceneFrames(3);
                            foreach (double sample in new[] { .18, .42, .76, 1.64, 2.3, 3.04 })
                            {
                                Seek(sample);
                                await SaveFrame(Path.Combine(stills, $"wall_{(BattleFacing)facing}_{length * 2 + 3}_{height}_{sample:F2}.png"));
                                captured++;
                            }
                        }
            }
            string recording = System.Environment.GetEnvironmentVariable("MAGIC_FORCE_WALL_STUDY_RECORD_DIR");
            if (!string.IsNullOrWhiteSpace(recording))
            {
                Directory.CreateDirectory(recording);
                _facingChoice.Select(0); _lengthChoice.Select(1); _heightChoice.SetPressedNoSignal(false);
                Rebuild();
                await WaitForSceneFrames(3);
                for (int frame = 0; frame <= (int)Math.Ceiling(Duration * 30); frame++)
                {
                    Seek(Math.Min(Duration, frame / 30.0));
                    await SaveFrame(Path.Combine(recording, $"force_wall_{frame:D4}.png"));
                    captured++;
                }
            }
            passed = true;
            ConsoleProcessOutput.WriteStandard("FORCE_WALL_STUDY_CAPTURE count=", captured);
        }
        catch (Exception exception)
        {
            GameLog.Error($"Force wall study capture: {exception}", "force_wall_study.capture_failed", "dev");
            ConsoleProcessOutput.WriteFailure("FORCE_WALL_STUDY_CAPTURE ", exception);
        }
        finally
        {
            _captureBusy = false;
            if (_coordinator != null)
                await _coordinator.RequestShutdownAsync(new ShutdownRequest(passed ? 0 : 1, ShutdownReason.RequestedExit));
        }
    }

    private async Task WaitForSceneFrames(int count)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    public override void _ExitTree() => Close();

    private void Close()
    {
        if (_closed) return;
        _closed = true; SetProcess(false);
        _pose?.Restore(); _pose = null;
        if (_wall != null && GodotObject.IsInstanceValid(_wall))
        { _wall.GetParent()?.RemoveChild(_wall); _wall.Free(); }
        _wall = null;
        if (_board != null && GodotObject.IsInstanceValid(_board))
        { _board.GetParent()?.RemoveChild(_board); _board.Free(); }
        _board = null;
        _coordinator?.UnregisterParticipant(this);
    }
}
