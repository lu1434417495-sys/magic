using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_coordinated_attack_actor_preview_regression
    : LifecycleTestSceneTree
{
    private const string CaptureDirectoryEnvironmentVariable =
        "MAGIC_COORDINATED_PREVIEW_CAPTURE_DIR";
    private static readonly PackedScene BattleBoardScene = GD.Load<PackedScene>(
        "res://scenes/ui/battle_board_2d.tscn"
    );

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        BattleBoard2D board = null;
        BattleState state = null;
        BattlePreview preview = null;
        try
        {
            Root.Size = new Vector2I(1280, 720);
            (state, BattleUnitState commander, BattleUnitState first,
                BattleUnitState second, BattleUnitState third,
                BattleUnitState target) = BuildState();
            preview = BuildTypedPreview(first, second, third, target);

            BattleHudSnapshot hudSnapshot;
            using (var adapter = new BattleHudAdapter())
            {
                hudSnapshot = adapter.BuildSnapshot(
                    state,
                    target.GetAnchorCoord(),
                    "",
                    "",
                    "",
                    new[] { target.GetAnchorCoord() },
                    1,
                    new[] { target.unit_id },
                    "",
                    "协同攻击高亮 fixture",
                    preview
                );
            }
            AssertProjectedActors(
                hudSnapshot,
                first.unit_id,
                second.unit_id,
                third.unit_id,
                target.unit_id
            );

            board = BattleBoardScene.Instantiate<BattleBoard2D>();
            Root.AddChild(board);
            board.MinimumCameraZoom = 0.55f;
            board.SetViewportSize(Root.Size);
            await ProcessFrames(1);

            BattleBoardRenderSnapshot renderSnapshot =
                new BattleBoardSnapshotBuilder().Build(state);
            board.Configure(
                renderSnapshot,
                commander.GetAnchorCoord(),
                new[] { target.GetAnchorCoord() },
                new[] { target.GetAnchorCoord() },
                "single_unit",
                1,
                1,
                new Dictionary<Vector2I, string>
                {
                    [target.GetAnchorCoord()] = "敌方目标",
                },
                hudSnapshot.SelectedSkillCoordinatedActorUnitIds
            );
            await ProcessFrames(1);

            AssertActorFootprintHalos(board, first, second, third, target);
            await CaptureIfRequested(board);

            board.UpdateSelection(
                new Vector2I(-1, -1),
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                "single_unit",
                1,
                1,
                null,
                Array.Empty<StringName>()
            );
            await ProcessFrames(1);
            _test.Eq(
                CoordinatedHalos(board).Count,
                0,
                "清空技能preview后不得残留任何协同行动者halo。"
            );
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            if (board != null && GodotObject.IsInstanceValid(board))
            {
                board.ClearBoard();
                Root.RemoveChild(board);
                board.Free();
            }
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleState(state);
        }

        RequestTestExit(
            _test.Finish("Coordinated attack actor preview regression")
        );
    }

    private void AssertProjectedActors(
        BattleHudSnapshot snapshot,
        StringName first,
        StringName second,
        StringName third,
        StringName target
    )
    {
        IReadOnlyList<StringName> actorIds =
            snapshot?.SelectedSkillCoordinatedActorUnitIds
            ?? Array.Empty<StringName>();
        _test.Eq(actorIds.Count, 3, "HUD只应投影supported/applied协同行动者。 ");
        if (actorIds.Count == 3)
        {
            _test.Eq(actorIds[0], first, "HUD应保留首见行动者顺序[0]。 ");
            _test.Eq(actorIds[1], second, "HUD应保留首见行动者顺序[1]。 ");
            _test.Eq(actorIds[2], third, "HUD应保留首见行动者顺序[2]。 ");
        }
        _test.Eq(
            actorIds.Distinct().Count(),
            actorIds.Count,
            "HUD协同行动者列表应按unit_id首见去重。"
        );
        _test.False(
            actorIds.Contains(target),
            "协同行动者列表表达actor语义，不得把被攻击目标当作行动者。"
        );
        _test.False(
            actorIds.Contains(new StringName("unsupported_actor"))
                || actorIds.Contains(new StringName("not_applied_actor"))
                || actorIds.Contains(new StringName("wrong_kind_actor")),
            "unsupported、未applied或非coordinated action不得进入HUD。"
        );
    }

    private void AssertActorFootprintHalos(
        BattleBoard2D board,
        params BattleUnitState[] units
    )
    {
        BattleUnitState target = units[^1];
        BattleUnitState[] actors = units[..^1];
        List<Polygon2D> halos = CoordinatedHalos(board);
        int expectedCount = actors.Sum(actor => actor.GetOccupiedCoordsReadViewTyped().Count);
        _test.Eq(
            halos.Count,
            expectedCount,
            "协同行动者halo应覆盖每名actor的完整footprint。"
        );

        foreach (BattleUnitState actor in actors)
        {
            HashSet<Vector2I> expectedCoords = actor
                .GetOccupiedCoordsReadViewTyped()
                .ToHashSet();
            HashSet<Vector2I> actualCoords = halos
                .Where(halo =>
                    halo.GetMeta("coordinated_actor_unit_id").AsString()
                        == actor.unit_id.ToString()
                )
                .Select(halo => halo.GetMeta("board_coord").AsVector2I())
                .ToHashSet();
            _test.True(
                actualCoords.SetEquals(expectedCoords),
                $"{actor.unit_id}: halo坐标必须完整匹配actor footprint。"
            );
        }

        _test.False(
            halos.Any(halo =>
                halo.GetMeta("coordinated_actor_unit_id").AsString()
                    == target.unit_id.ToString()
                || halo.GetMeta("board_coord").AsVector2I()
                    == target.GetAnchorCoord()
            ),
            "敌方目标只能使用目标高亮，不得获得协同行动者halo。"
        );
        _test.True(
            board._controller._preview_target_coords.SequenceEqual(
                new[] { target.GetAnchorCoord() }
            ),
            "production board应保留独立的敌方目标选择语义。"
        );
        _test.False(
            board._controller._coordinated_preview_actor_unit_ids.Contains(
                target.unit_id
            ),
            "目标标记不得混入协同行动者列表。"
        );
    }

    private async Task CaptureIfRequested(BattleBoard2D board)
    {
        string directory = System.Environment.GetEnvironmentVariable(
            CaptureDirectoryEnvironmentVariable
        );
        if (string.IsNullOrWhiteSpace(directory))
            return;
        if (!Path.IsPathFullyQualified(directory))
        {
            throw new InvalidOperationException(
                $"{CaptureDirectoryEnvironmentVariable} must be an absolute path."
            );
        }
        string resolved = Path.GetFullPath(directory);
        string projectRoot = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"));
        if (resolved.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Coordinated preview captures must be outside the checkout.");
        if (DisplayServer.GetName() == "headless")
            throw new InvalidOperationException("Native capture requires a non-headless renderer.");

        Directory.CreateDirectory(resolved);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        Root.ContentScaleSize = new Vector2I(1280, 720);
        Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        board.SetViewportSize(new Vector2(1280, 720));
        await ProcessFrames(8);
        await ToSignal(
            RenderingServer.Singleton,
            RenderingServer.SignalName.FramePostDraw
        );
        using Image image = Root.GetTexture().GetImage();
        string outputPath = Path.Combine(
            resolved,
            "coordinated_attack_actor_preview.png"
        );
        _test.Eq(image.SavePng(outputPath), Error.Ok, "原生协同行动者高亮截图应保存成功。 ");
        ConsoleProcessOutput.WriteStandard(
            $"Coordinated actor preview capture: {outputPath}"
        );
    }

    private static List<Polygon2D> CoordinatedHalos(BattleBoard2D board) =>
        board?.target_highlight_layer?.GetChildren()
            .OfType<Polygon2D>()
            .Where(halo => halo.HasMeta("coordinated_actor_unit_id"))
            .ToList()
        ?? new List<Polygon2D>();

    private static BattlePreview BuildTypedPreview(
        BattleUnitState first,
        BattleUnitState second,
        BattleUnitState third,
        BattleUnitState target
    )
    {
        BattleCoordinatedWeaponAttackPreview Attack(StringName actorId) =>
            new(
                actorId,
                target.unit_id,
                7500,
                false,
                "",
                Array.Empty<BattleDamagePreviewResult>()
            );

        var preview = new BattlePreview { allowed = true };
        preview.SetEquipmentAbilityPreview(
            new BattleEquipmentAbilityCommandPreviewResult
            {
                Triggered = true,
                Actions = new BattleEquipmentAbilityActionPreviewResult[]
                {
                    new()
                    {
                        ActionKind = "coordinated_weapon_attacks",
                        Supported = true,
                        Applied = true,
                        CoordinatedWeaponAttacks = new[]
                        {
                            Attack(first.unit_id),
                            Attack(second.unit_id),
                            Attack(first.unit_id),
                        },
                    },
                    new()
                    {
                        ActionKind = "coordinated_weapon_attacks",
                        Supported = true,
                        Applied = true,
                        CoordinatedWeaponAttacks = new[]
                        {
                            Attack(third.unit_id),
                            Attack(second.unit_id),
                            Attack(""),
                        },
                    },
                    new()
                    {
                        ActionKind = "coordinated_weapon_attacks",
                        Supported = false,
                        Applied = true,
                        CoordinatedWeaponAttacks = new[] { Attack("unsupported_actor") },
                    },
                    new()
                    {
                        ActionKind = "coordinated_weapon_attacks",
                        Supported = true,
                        Applied = false,
                        CoordinatedWeaponAttacks = new[] { Attack("not_applied_actor") },
                    },
                    new()
                    {
                        ActionKind = "apply_status",
                        Supported = true,
                        Applied = true,
                        CoordinatedWeaponAttacks = new[] { Attack("wrong_kind_actor") },
                    },
                },
            }
        );
        return preview;
    }

    private static (
        BattleState State,
        BattleUnitState Commander,
        BattleUnitState First,
        BattleUnitState Second,
        BattleUnitState Third,
        BattleUnitState Target
    ) BuildState()
    {
        BattleState state = BattleTestFixture.BuildFlatState(
            "coordinated_actor_preview",
            new Vector2I(10, 7)
        );
        BattleUnitState commander = Unit(
            "preview_commander",
            "player",
            "帝王指挥者",
            new Vector2I(1, 3)
        );
        BattleUnitState first = Unit(
            "preview_actor_a",
            "player",
            "协同甲（大型）",
            new Vector2I(3, 2)
        );
        first.SetBodySizeCategory("large");
        BattleUnitState second = Unit(
            "preview_actor_b",
            "player",
            "协同乙",
            new Vector2I(5, 1)
        );
        BattleUnitState third = Unit(
            "preview_actor_c",
            "player",
            "协同丙",
            new Vector2I(5, 5)
        );
        BattleUnitState target = Unit(
            "preview_enemy_target",
            "enemy",
            "被号令攻击的敌人",
            new Vector2I(7, 3)
        );
        BattleTestFixture.InstallUnits(
            state,
            new[] { commander, first, second, third },
            new[] { target }
        );
        state.active_unit_id = commander.unit_id;
        state.PhaseKind = BattlePhaseKind.UnitActing;
        return (state, commander, first, second, third, target);
    }

    private static BattleUnitState Unit(
        StringName id,
        StringName faction,
        string displayName,
        Vector2I coord
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(
            id,
            faction,
            coord,
            currentAp: 3,
            currentHp: 100
        );
        unit.display_name = displayName;
        unit.battle_sprite_asset_id = "battle.unit.player.warrior";
        return unit;
    }

    private async Task ProcessFrames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
