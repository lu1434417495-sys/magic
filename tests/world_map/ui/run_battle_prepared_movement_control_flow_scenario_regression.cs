using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Native control journey for an authored equipment preparation:
// real battle runtime -> tactical action button -> board markers/click -> committed move.
public partial class run_battle_prepared_movement_control_flow_scenario_regression
    : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;
    private E2eInputDriver _input;
    private BattleState _state;
    private BattleUnitState _captain;
    private BattleUnitState _actor;
    private BattleUnitState _target;

    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;
    private BattleBoard2D Board => Panel._battle_board;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            _input = new E2eInputDriver(this, _wait);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_battle_prepared_movement_controls/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat")
            );
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "Create an isolated native world.");

            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn"
            ).Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);

            await StartBattleAndGrantAuthoredPreparation();
            await CheckPreparedMovementControlFlow();
        }
        catch (Exception exception)
        {
            _test.Fail($"Prepared movement native control flow: {exception}");
        }
        finally
        {
            BattleAnimationTemplate.PlaybackSpeedMultiplier = 1.0f;
            _world?.QueueFree();
            if (_wait != null)
                await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "Remove the isolated save.");
            RequestTestExit(_test.Finish("Battle prepared movement control flow scenario regression"));
        }
    }

    private async Task StartBattleAndGrantAuthoredPreparation()
    {
        Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors
            .First(anchor => anchor.encounter_kind == "single"));
        await _wait.UntilAsync(
            () => Runtime.GetBattleState()?.IsEmpty() == false,
            600,
            "battle generation"
        );
        _world.SetProcess(false);
        Runtime.CommandConfirmBattleStartTyped();
        _state = Runtime.GetBattleState();
        _captain = _state.GetUnitsTyped().FirstOrDefault(unit =>
            unit.faction_id == new StringName("player") && unit.source_member_id != new StringName(""));
        if (_captain == null)
            throw new InvalidOperationException(
                "The generated battle has no party-backed player unit for authored gear projection."
            );

        foreach (BattleCellState cell in _state.Cells())
        {
            cell.SetBaseHeight(4);
            cell.SetHeightOffset(0);
            cell.SetTerrain("land");
            cell.SetPassable(true);
            cell.ClearOccupant();
            cell.prop_ids.Clear();
            cell.terrain_effect_ids.Clear();
            cell.timed_terrain_effects.Clear();
        }
        _state.ReplaceLayeredBarrierFieldsTyped(
            Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>()
        );
        _state.ClearBonusStep();

        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        _captain.display_name = "登船队长";
        _captain.SetAnchorCoord(center + new Vector2I(-2, 0));
        _captain.faction_id = "player";
        _captain.control_mode = "manual";
        _captain.battle_sprite_asset_id = "battle.unit.player.warrior";
        _captain.SetFacing(BattleFacing.East);
        BonusStepRuntimeFixture.EnsureCombatAttributes(_captain);
        _captain.ResetTurnStateForTurnStartTyped();
        _captain.SetCurrentAp(3);

        _actor = BattleTestFixture.BuildUnit(
            "prepared_movement_beneficiary",
            "player",
            center + new Vector2I(-1, 0),
            currentAp: 3,
            currentHp: 220
        );
        _actor.display_name = "登船队员";
        _actor.control_mode = "manual";
        _actor.battle_sprite_asset_id = "battle.unit.player.warrior";
        _actor.SetFacing(BattleFacing.East);
        BonusStepRuntimeFixture.EnsureCombatAttributes(_actor);

        _target = BattleTestFixture.BuildUnit(
            "prepared_movement_target",
            "enemy",
            center + new Vector2I(3, 0),
            currentAp: 2,
            currentHp: 300
        );
        _target.display_name = "接舷目标";
        _target.battle_sprite_asset_id = "battle.unit.player.warrior";
        BonusStepRuntimeFixture.EnsureCombatAttributes(_target);

        BattleTestFixture.InstallUnits(_state, new[] { _captain, _actor }, new[] { _target });
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.ModalStateKind = BattleModalStateKind.None;
        _state.active_unit_id = _captain.unit_id;
        _state.timeline.frozen = false;

        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var equipment = new EquipmentState();
        foreach (StringName itemId in snapshot.GearSets["pirate_captain_set"].MemberItemIds.Take(8))
        {
            ItemDefinition item = snapshot.Items[itemId];
            equipment.SetEquippedEntry(
                item.GetEquipmentSlotIdsTyped()[0],
                itemId,
                item.GetEquipmentSlotIdsTyped(),
                EquipmentInstanceState.CreateInstance(itemId, $"prepared-movement:{itemId}")
            );
        }
        _captain.SetEquipmentView(equipment);
        BattleRuntimeModule battle = Runtime.GetBattleRuntime();
        battle._unit_factory.RefreshEquipmentProjection(_captain);
        string equipmentSources = DescribeEquipmentSources(_captain);
        if (!_captain.GetEquipmentAbilitySourcesReadViewTyped().Any(source =>
                source.GearSetId == new StringName("pirate_captain_set")))
        {
            throw new InvalidOperationException(
                $"Party-backed member '{_captain.source_member_id}' did not project pirate-captain "
                + $"gear sources from eight authored items. Projected sources: {equipmentSources}"
            );
        }
        battle.OnEquipmentActivationStarted(_captain);
        battle.OnEquipmentActivationAccepted(_captain);

        var availability = new BattleSkillAvailabilityService(
            snapshot.Skills,
            snapshot.EquipmentAbilityBindings,
            snapshot.Items
        ).BuildView(new BattleSkillAvailabilityQuery
        {
            User = _captain,
            IncludeKnownSkills = false,
            IncludeEquipmentSkills = true,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
            BattleState = _state,
            WorldStep = 0,
        });
        BattleAvailableSkillEntry entry = availability.SkillEntries.FirstOrDefault(value =>
            value.EntryRef.SkillId == new StringName("equipment_pirate_boarding_command"));
        if (entry == null)
        {
            string available = string.Join(
                ", ",
                availability.SkillEntries.Select(value =>
                    $"{value.EntryRef.SkillId}[binding={value.EquipmentBindingId},selectable={value.IsSelectable}]")
            );
            throw new InvalidOperationException(
                $"Party-backed pirate set did not publish equipment_pirate_boarding_command. "
                + $"member={_captain.source_member_id}; sources={equipmentSources}; "
                + $"available equipment skills={available}"
            );
        }
        BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
            _captain,
            _target,
            entry,
            "equipment_pirate_boarding_command"
        );
        BattlePreview preview = battle.PreviewCommand(command);
        string previewReason = string.Join(
            " | ",
            preview == null ? Array.Empty<string>() : preview.LogLinesTyped
        );
        _test.True(preview?.allowed == true, $"The authored boarding command must preview: {previewReason}");
        if (preview?.allowed != true)
            throw new InvalidOperationException($"Boarding preparation fixture is illegal: {previewReason}");
        BattleTestFixture.DisposeBattlePreview(preview);
        using (BattleEventBatch batch = battle.IssueCommand(command)) { }
        BattleTestFixture.DisposeBattleCommand(command);

        _test.True(
            BattlePreparedMovementRules.TryGetPreparation(_state, _actor, out _),
            "The real eight-piece command grants prepared movement to the nearby ally."
        );
        battle.OnEquipmentActivationEnded(_captain);
        _actor.ResetTurnStateForTurnStartTyped();
        _actor.SetCurrentAp(3);
        _actor.SetCurrentMovePoints(0);
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.ModalStateKind = BattleModalStateKind.None;
        _state.active_unit_id = _actor.unit_id;
        battle.OnEquipmentActivationStarted(_actor);
        battle.OnEquipmentActivationAccepted(_actor);
        _test.True(
            BattlePreparedMovementRules.TryGetPreparation(_state, _actor, out _),
            "The ally retains the grant when its own normal activation is accepted."
        );
        Vector2I nearestForward = _actor.GetAnchorCoord() + Vector2I.Right;
        BattlePreparedMovementPlan forwardPlan = BattlePreparedMovementRules.BuildPlan(
            _state,
            battle.GetGridService(),
            _actor,
            nearestForward,
            observed: true
        );
        var preparedCommand = new BattleCommand
        {
            CommandKind = BattleCommandKind.PreparedMove,
            unit_id = _actor.unit_id,
            target_coord = nearestForward,
        };
        BattlePreview preparedPreview = battle.PreviewCommand(preparedCommand);
        string preparedReason = string.Join(
            " | ",
            preparedPreview == null ? Array.Empty<string>() : preparedPreview.LogLinesTyped
        );
        bool preparedAllowed = preparedPreview?.allowed == true;
        BattleTestFixture.DisposeBattlePreview(preparedPreview);
        BattleTestFixture.DisposeBattleCommand(preparedCommand);
        if (!forwardPlan.Allowed || !preparedAllowed)
        {
            throw new InvalidOperationException(
                $"The beneficiary's nearest forward endpoint is not canonically legal. "
                + $"plan={forwardPlan.Message}; preview={preparedReason}; phase={_state.PhaseKind}; "
                + $"active={_state.active_unit_id}; actor={_actor.unit_id}"
            );
        }
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(
            () => Panel.IsBattleRenderContentReady() && !Panel.IsLoadingBattle() && !Panel.IsPresentationBusy,
            600,
            "prepared movement HUD render"
        );
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
    }

    private async Task CheckPreparedMovementControlFlow()
    {
        Button button = Panel.FindChildren("PreparedMovementButton", "Button", true, false)
            .OfType<Button>()
            .Single();
        string candidates = string.Join(
            ",",
            BattlePreparedMovementRules.Candidates(_state, _actor)
                .Select(command => command.target_coord.ToString())
        );
        string buttonFacts = $"visible={button.Visible}, disabled={button.Disabled}, "
            + $"tooltip={button.TooltipText}, phase={_state.PhaseKind}, active={_state.active_unit_id}, "
            + $"actor={_actor.unit_id}, pending_cast={_actor.HasPendingCast()}, "
            + $"movement_blocked={BattleMovementLegalityRules.IsMovementBlocked(_actor)}, "
            + $"candidates={candidates}";
        _test.True(button.Visible && !button.Disabled,
            $"The authored preparation publishes an enabled tactical action button: {buttonFacts}");
        if (!button.Visible || button.Disabled)
            throw new InvalidOperationException($"Prepared movement button cannot be clicked: {buttonFacts}");
        _test.True(button.Text.Contains("0 AP", StringComparison.Ordinal),
            $"The user-facing action states its zero-AP cost: {button.Text}");

        Vector2I start = _actor.GetAnchorCoord();
        int apBefore = _actor.GetCurrentAp();
        int movePointsBefore = _actor.GetCurrentMovePoints();
        await _input.ClickAsync(button);

        _test.True(_world._runtime_proxy.IsChoosingPreparedMovement(),
            "Pressing the real control enters prepared-movement selection.");
        _test.True(button.Text.Contains("取消", StringComparison.Ordinal),
            $"The active control changes to a cancel affordance: {button.Text}");
        _test.True(Board._pending_valid_target_coords.Count > 0,
            "Selection projects at least one canonical legal endpoint onto the board.");
        _test.True(Board._pending_target_hit_badges.Count == Board._pending_valid_target_coords.Count,
            "Every legal endpoint receives its movement-distance badge.");

        Vector2I illegal = start + Vector2I.Left;
        _test.False(Board._pending_valid_target_coords.Contains(illegal),
            "The backwards cell is deliberately outside the projected legal endpoints.");
        await ClickBoardCoord(illegal);
        _test.Eq(_actor.GetAnchorCoord(), start,
            "Clicking an unhighlighted cell does not move the unit.");
        _test.True(_world._runtime_proxy.IsChoosingPreparedMovement(),
            "An illegal board click keeps selection open for a valid choice.");
        _test.True(BattlePreparedMovementRules.TryGetPreparation(_state, _actor, out _),
            "The rejected click preserves the one-use preparation.");
        _test.Eq(_actor.GetCurrentAp(), apBefore, "The rejected click spends no AP.");

        Vector2I destination = Board._pending_valid_target_coords
            .OrderByDescending(coord => BattleGridDistanceService.GetDistance(start, coord))
            .First();
        int distanceBefore = BattleGridDistanceService.GetDistance(start, _target.GetAnchorCoord());
        BattleAnimationTemplate.PlaybackSpeedMultiplier = 8.0f;
        await ClickBoardCoord(destination);

        _test.False(_world._runtime_proxy.IsChoosingPreparedMovement(),
            "A legal endpoint closes the selection exactly once.");
        _test.Eq(_actor.GetAnchorCoord(), destination,
            "The native board click commits the canonical prepared move.");
        _test.True(
            BattleGridDistanceService.GetDistance(destination, _target.GetAnchorCoord()) < distanceBefore,
            "The committed endpoint advances toward the designated target."
        );
        _test.Eq(_actor.GetCurrentAp(), apBefore, "Prepared movement preserves AP.");
        _test.Eq(_actor.GetCurrentMovePoints(), movePointsBefore,
            "Prepared movement does not consume ordinary movement points.");
        _test.False(BattlePreparedMovementRules.TryGetPreparation(_state, _actor, out _),
            "The successful click consumes the preparation exactly once.");

        await _wait.FramesAsync(2);
        if (Panel.IsMovementPlaying)
            await _wait.UntilAsync(() => !Panel.IsMovementPlaying, 600, "prepared movement playback");
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
        _test.False(button.Visible,
            "After playback and refresh, the spent tactical action is removed from the HUD.");
        _test.Eq(Board._pending_valid_target_coords.Count, 0,
            "The completed action clears its board endpoint markers.");
    }

    private async Task ClickBoardCoord(Vector2I coord)
    {
        Vector2 position = Board.CoordToViewportPosition(coord);
        await _input.ClickAtAsync(Panel.map_viewport_container, position);
    }

    private static string DescribeEquipmentSources(BattleUnitState unit)
    {
        string description = string.Join(
            "; ",
            unit.GetEquipmentAbilitySourcesReadViewTyped().Select(source =>
            {
                string abilities = source.AbilityIds == null
                    ? ""
                    : string.Join(",", source.AbilityIds.Select(id => id.ToString()));
                return $"{source.SourceKind}:{source.GearSetId}:{source.EquipmentDefId}[{abilities}]";
            })
        );
        return string.IsNullOrEmpty(description) ? "<none>" : description;
    }
}
