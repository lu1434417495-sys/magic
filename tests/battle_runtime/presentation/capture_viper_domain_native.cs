using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Native production board verification of the typed moving equipment area.</summary>
public partial class capture_viper_domain_native : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private readonly BattleRuntimeModule _runtime = new();
    private BattleState _state;
    private BattleBoard2D _board;
    private BattleUnitState _holder;
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            string directory = System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
                throw new InvalidOperationException("Supply an absolute external capture directory.");
            directory = Path.GetFullPath(directory);
            string project = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"));
            if (directory.StartsWith(project, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Capture output must be outside the checkout.");
            if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Native rendering is required.");
            Directory.CreateDirectory(directory);
            DisplayServer.WindowSetSize(new(1600, 900));
            Root.ContentScaleSize = new(1600, 900);
            Root.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
            const string binding = "native_moving_domain";
            _runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [binding] = new() { BindingId = binding, Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
                {
                    new EquipmentMovingAreaDefinition { AreaId = "domain_eight", ActivationSkillId = "native_domain",
                        ReplacementGroupId = "domain", Priority = 100, Radius = 2, DurationTu = 240,
                        ContactIntervalTu = 60, TargetTeamFilter = "enemy", DamageDiceCount = 2,
                        DamageDiceSides = 1, DamageTag = "poison", MovementCapacityDelta = -1 },
                    new EquipmentMovingAreaDefinition { AreaId = "domain_ten", ActivationSkillId = "native_domain",
                        RequiredTraitId = "native_full_set", ReplacementGroupId = "domain", Priority = 200,
                        Radius = 3, DurationTu = 240, ContactIntervalTu = 60, TargetTeamFilter = "enemy",
                        DamageDiceCount = 2, DamageDiceSides = 1, DamageTag = "poison", MovementCapacityDelta = -1,
                        SourceArmorClassBonus = 2 },
                })},
            });
            _state = BattleTestFixture.BuildFlatState("viper_domain_native", new(11, 9));
            _holder = BattleTestFixture.BuildUnit("viper_holder", "player", new(4, 4), currentHp: 100);
            _holder.display_name = "蛇母遗赠·万毒归一";
            _holder.battle_sprite_asset_id = "battle.unit.player.warrior";
            var enemy = BattleTestFixture.BuildUnit("viper_target", "enemy", new(6, 4), currentHp: 100);
            enemy.display_name = "毒域目标";
            enemy.battle_sprite_asset_id = "battle.unit.player.warrior";
            _holder.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "native:badge", EquipmentDefId = "acc_vipers_kiss_badge",
                SourceEquipmentInstanceId = "native:badge", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName> { binding },
            } }, null);
            BattleTestFixture.InstallUnits(_state, new[] { _holder }, new[] { enemy });
            _state.active_unit_id = _holder.unit_id;
            _runtime.SetupStateForTests(_state);
            _board = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_board_2d.tscn")
                .Instantiate<BattleBoard2D>();
            Root.AddChild(_board);
            _board.MinimumCameraZoom = .35f;
            _board.SetViewportSize(new(1600, 900));
            Activate(binding);
            int eightCells = BattleEquipmentAreaVisualSnapshotCapture.Capture(_state).Single().Cells.Count;
            _test.Eq(eightCells, 13, "二格菱形领域覆盖13格。");
            await Capture(directory, "01-radius-two.png");
            _state.EquipmentMovingAreaState.Activations.Clear();
            _holder.ReplaceEffectiveTraitsTyped(TraitTestData.EffectiveTraits(
                TraitTestData.EffectiveTrait("native_full_set", "native_full_set", "", "", "")));
            Activate(binding);
            _test.Eq(BattleEquipmentAreaVisualSnapshotCapture.Capture(_state).Single().Cells.Count, 25,
                "三格菱形领域覆盖25格。");
            await Capture(directory, "02-radius-three.png");
            using (var batch = new BattleEventBatch())
            using (var boundary = _runtime.BeginReactionBoundary(batch))
            using (var origin = _runtime.EffectExecutionContext.Push(BattleEffectOrigin.PlayerCommand()))
            {
                _runtime.GetGridService().MoveUnitForce(_state, _holder, new(6, 5));
                boundary.Complete();
            }
            _test.True(BattleEquipmentAreaVisualSnapshotCapture.Capture(_state).Single().Cells.Contains(new(9, 5)),
                "来源移动后正式投影同步新边界。");
            await Capture(directory, "03-domain-follows-holder.png");
            using var timelineBatch = new BattleEventBatch();
            BattleReactionRootTestHelper.ExecuteInReactionRoot(_runtime, timelineBatch,
                BattleEffectOrigin.Timeline("timeline_tick"),
                () => _runtime._timeline_driver.ApplyTimelineStep(timelineBatch, 240));
            _test.Eq(BattleEquipmentAreaVisualSnapshotCapture.Capture(_state).Count, 0, "到期移除正式范围投影。");
            await Capture(directory, "04-domain-expired.png");
            Cleanup();
            RequestTestExit(_test.Finish("Viper domain native"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure($"Viper domain native crashed: {exception}");
            Cleanup();
            RequestTestExit(_test.Finish("Viper domain native", 1));
        }
    }

    private void Activate(string binding)
    {
        using var batch = new BattleEventBatch();
        using var boundary = _runtime.BeginReactionBoundary(batch);
        using var origin = _runtime.EffectExecutionContext.Push(BattleEffectOrigin.PlayerCommand());
        _runtime.OnEquipmentTemporalGrantedSkill(new BattleEquipmentAbilityGrantedSkillUsedContext
        { SourceUnit = _holder, BindingId = binding, SkillId = "native_domain", BattleState = _state, Batch = batch });
        boundary.Complete();
    }

    private async Task Capture(string directory, string name)
    {
        _board.Configure(new BattleBoardSnapshotBuilder().Build(_state), new(5, 4));
        for (int i = 0; i < 8; i++) await ToSignal(this, SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(Path.Combine(directory, name)), Error.Ok, "原生截屏保存成功。");
    }

    private void Cleanup()
    {
        if (_board != null && GodotObject.IsInstanceValid(_board)) { Root.RemoveChild(_board); _board.Free(); }
        _board = null;
        BattleTestFixture.DisposeBattleFixture(_runtime, _state);
    }
}
