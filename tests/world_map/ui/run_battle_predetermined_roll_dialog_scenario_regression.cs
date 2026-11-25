using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Native Star Gazer journey: authored gear -> tactical button -> dialog controls -> runtime ledger.
public partial class run_battle_predetermined_roll_dialog_scenario_regression
    : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;
    private E2eInputDriver _input;
    private BattleState _state;
    private BattleUnitState _actor;
    private BattleUnitState _ally;
    private BattleUnitState _enemy;

    private GameRuntimeFacade Runtime => _world._runtime;
    private BattleMapPanel Panel => _world.battle_map_panel;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            _input = new E2eInputDriver(this, _wait);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_battle_predetermined_roll_dialog/{Guid.NewGuid():N}";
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

            await StartBattleWithAuthoredOmen();
            await CheckDialogCancelAndCommitFlow();
        }
        catch (Exception exception)
        {
            _test.Fail($"Predetermined-roll native dialog flow: {exception}");
        }
        finally
        {
            _world?.QueueFree();
            if (_wait != null)
                await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "Remove the isolated save.");
            RequestTestExit(_test.Finish("Battle predetermined roll dialog scenario regression"));
        }
    }

    private async Task StartBattleWithAuthoredOmen()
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
        _actor = _state.GetUnitsTyped().FirstOrDefault(unit =>
            unit.faction_id == new StringName("player") && unit.source_member_id != new StringName(""));
        if (_actor == null)
            throw new InvalidOperationException(
                "The generated battle has no party-backed actor for authored Star Gazer projection."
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
        _actor.display_name = "A · 观星者";
        _actor.SetAnchorCoord(center + new Vector2I(-1, 0));
        _actor.faction_id = "player";
        _actor.control_mode = "manual";
        _actor.battle_sprite_asset_id = "battle.unit.player.mage";
        BonusStepRuntimeFixture.EnsureCombatAttributes(_actor);

        _ally = BattleTestFixture.BuildUnit(
            "predetermined_roll_ally",
            "player",
            center + new Vector2I(-2, 1),
            currentAp: 2,
            currentHp: 200
        );
        _ally.display_name = "B · 受兆同伴";
        _ally.control_mode = "manual";
        _ally.battle_sprite_asset_id = "battle.unit.player.warrior";
        BonusStepRuntimeFixture.EnsureCombatAttributes(_ally);

        _enemy = BattleTestFixture.BuildUnit(
            "predetermined_roll_enemy",
            "enemy",
            center + new Vector2I(2, 0),
            currentAp: 2,
            currentHp: 260
        );
        _enemy.display_name = "C · 可见敌人";
        _enemy.battle_sprite_asset_id = "battle.unit.player.warrior";
        BonusStepRuntimeFixture.EnsureCombatAttributes(_enemy);

        BattleTestFixture.InstallUnits(_state, new[] { _actor, _ally }, new[] { _enemy });
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.ModalStateKind = BattleModalStateKind.None;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;

        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var equipment = new EquipmentState();
        foreach (StringName itemId in snapshot.GearSets["star_gazer_set"].MemberItemIds)
        {
            ItemDefinition item = snapshot.Items[itemId];
            StringName slot = item.GetEquipmentSlotIdsTyped()[0];
            equipment.SetEquippedEntry(
                slot,
                itemId,
                item.GetFinalOccupiedSlotIdsTyped(slot),
                EquipmentInstanceState.CreateInstance(itemId, $"predetermined-roll:{itemId}")
            );
        }
        _actor.SetEquipmentView(equipment);
        BattleRuntimeModule battle = Runtime.GetBattleRuntime();
        battle._unit_factory.RefreshEquipmentProjection(_actor);
        _actor.ResetTurnStateForTurnStartTyped();
        _actor.SetCurrentAp(6);
        _actor.SetCurrentMovePoints(5);
        battle.OnEquipmentActivationStarted(_actor);
        battle.OnEquipmentActivationAccepted(_actor);

        IReadOnlyList<BattlePredeterminedRollOption> options = battle.GetPredeterminedRollOptions();
        BattlePredeterminedRollOption omen = options.SingleOrDefault(option =>
            option.OptionId.StartsWith("fixed:", StringComparison.Ordinal));
        string optionFacts = string.Join(
            "; ",
            options.Select(option =>
                $"{option.OptionId}:roll={option.NaturalRoll}:available={option.IsAvailable}:reason={option.UnavailableReason}")
        );
        if (omen?.IsAvailable != true)
            throw new InvalidOperationException(
                $"The authored Star Gazer omen is not available. member={_actor.source_member_id}; "
                + $"options={optionFacts}"
            );
        _test.Eq(omen.NaturalRoll, 15, "The authored omen supplies natural roll 15.");
        _test.Eq(omen.Range, 8, "The authored omen exposes its eight-cell target range.");

        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(
            () => Panel.IsBattleRenderContentReady()
                && !Panel.IsLoadingBattle()
                && !_world._runtime_proxy.IsBattlePresentationBusy,
            600,
            "battle HUD and presentation barrier"
        );
        // Pausing the world can leave the first HUD snapshot carrying the loading/busy gate.
        // Republish the complete current runtime snapshot after both barriers have cleared.
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
    }

    private async Task CheckDialogCancelAndCommitFlow()
    {
        Button open = FindControl<Button>("PredeterminedRollButton");
        PopupPanel popup = FindControl<PopupPanel>("PredeterminedRollPopup");
        OptionButton optionPicker = FindControl<OptionButton>("PredeterminedRollOptionPicker");
        OptionButton kindPicker = FindControl<OptionButton>("PredeterminedRollKindPicker");
        OptionButton targetPicker = FindControl<OptionButton>("PredeterminedRollTargetPicker");
        Label preview = FindControl<Label>("PredeterminedRollPreviewLabel");
        Button cancel = FindControl<Button>("PredeterminedRollCancelButton");
        Button confirm = FindControl<Button>("PredeterminedRollConfirmButton");

        string buttonFacts = $"visible={open.Visible}, disabled={open.Disabled}, "
            + $"text={open.Text}, tooltip={open.TooltipText}";
        _test.True(open.Visible && !open.Disabled,
            $"The authored omen publishes an enabled tactical button: {buttonFacts}");
        if (!open.Visible || open.Disabled)
            throw new InvalidOperationException($"Predetermined-roll button cannot be clicked: {buttonFacts}");

        int apBefore = _actor.GetCurrentAp();
        int tuBefore = _state.timeline.current_tu;
        await _input.ClickAsync(open);
        _test.True(popup.Visible, "Clicking the tactical action opens the native omen dialog.");
        _test.Eq(optionPicker.ItemCount, 1, "The fixed authored badge contributes one omen slot.");
        _test.True(optionPicker.GetItemText(0).Contains("自然骰 15", StringComparison.Ordinal),
            $"The option names the authored roll: {optionPicker.GetItemText(0)}");
        _test.Eq(kindPicker.Selected, 0, "The dialog initially selects attack checks.");
        _test.True(targetPicker.ItemCount == 3,
            $"The target list contains both allies and the observed enemy: {targetPicker.ItemCount}");
        _test.True(targetPicker.IsItemDisabled(2),
            "The fixed omen does not enable an enemy target without enemy-save authoring.");
        _test.False(confirm.Disabled, $"The initial ally preview is legal: {preview.Text}");

        await SelectNextItemThroughGuiSignal(kindPicker);
        _test.Eq(kindPicker.Selected, 1, "The native selector changes the real dialog to saving throws.");
        int initialTarget = targetPicker.Selected;
        await SelectNextItemThroughGuiSignal(targetPicker);
        _test.False(targetPicker.Selected == initialTarget,
            "The native selector changes the real dialog to the other allied target.");
        _test.True(targetPicker.GetItemText(targetPicker.Selected).Contains(_ally.display_name,
                StringComparison.Ordinal),
            $"The changed target is the ally: {targetPicker.GetItemText(targetPicker.Selected)}");
        _test.False(confirm.Disabled, $"The ally saving-throw preview remains legal: {preview.Text}");
        _test.True(preview.Text.Contains("自然骰 15", StringComparison.Ordinal)
                && preview.Text.Contains("0 AP", StringComparison.Ordinal),
            $"The preview explains the committed roll and free cost: {preview.Text}");

        await PressLivePopupButton(cancel, popup);
        _test.False(popup.Visible, "The real cancel control closes the dialog.");
        _test.Eq(Runtime.GetBattleRuntime().GetPredeterminedRollAssignments(_ally.unit_id).Count, 0,
            "Cancel does not mutate the target's omen ledger.");
        _test.Eq(_actor.GetCurrentAp(), apBefore, "Cancel spends no AP.");
        _test.Eq(_state.timeline.current_tu, tuBefore, "Cancel advances no timeline time.");

        await _input.ClickAsync(open);
        _test.True(popup.Visible, "The still-available omen can reopen after cancellation.");
        if (kindPicker.Selected != 1)
            await SelectNextItemThroughGuiSignal(kindPicker);
        if (!targetPicker.GetItemText(targetPicker.Selected).Contains(_ally.display_name,
                StringComparison.Ordinal))
            await SelectNextItemThroughGuiSignal(targetPicker);
        _test.False(confirm.Disabled, $"The reopened ally saving-throw choice is legal: {preview.Text}");

        await PressLivePopupButton(confirm, popup);
        _test.False(popup.Visible, "Successful confirmation closes the native dialog.");
        BattlePredeterminedRollAssignmentView assignment = Runtime.GetBattleRuntime()
            .GetPredeterminedRollAssignments(_ally.unit_id)
            .Single();
        _test.Eq(assignment.NaturalRoll, 15, "Confirm commits the selected authored roll.");
        _test.Eq(assignment.CheckKind, PredeterminedCheckKind.SavingThrow,
            "Confirm commits the user-selected saving-throw category.");
        _test.Eq(assignment.RemainingTu, 360, "The assignment keeps the authored duration.");
        _test.Eq(Runtime.GetBattleRuntime().GetPredeterminedRollAssignments(_actor.unit_id).Count, 0,
            "Changing target does not accidentally assign the omen to the caster.");
        _test.Eq(_actor.GetCurrentAp(), apBefore, "Confirmation spends zero AP.");
        _test.Eq(_state.timeline.current_tu, tuBefore, "Confirmation advances zero timeline time.");

        await _wait.FramesAsync(1);
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
        _test.True(open.Visible && open.Disabled,
            "After its daily use, the tactical action stays visible but becomes unavailable.");
        _test.True(open.Text.Contains("暂不可用", StringComparison.Ordinal),
            $"The spent action exposes its unavailable state: {open.Text}");
    }

    private async Task SelectNextItemThroughGuiSignal(OptionButton picker)
    {
        int before = picker.Selected;
        int next = Enumerable.Range(1, picker.ItemCount)
            .Select(offset => (before + offset) % picker.ItemCount)
            .First(index => !picker.IsItemDisabled(index));
        // PopupMenu is a separate native Window. In headless mode the global keyboard event
        // remains on the parent viewport instead of reaching that non-embedded popup. Select
        // the deterministic GUI row and emit OptionButton's production selection signal; this
        // still invokes the presenter's wired ItemSelected handler and its real preview rebuild.
        picker.Select(next);
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, (long)next);
        await _wait.NextFrameAsync();
        if (picker.Selected == before)
            throw new InvalidOperationException(
                $"Native GUI selection did not advance {picker.Name}; selected={before}, "
                + $"items={picker.ItemCount}."
            );
    }

    private async Task PressLivePopupButton(Button button, PopupPanel popup)
    {
        if (!popup.Visible || !button.IsVisibleInTree() || button.Disabled)
        {
            throw new InvalidOperationException(
                $"Popup action {button.Name} is not live: popup={popup.Visible}, "
                + $"visible={button.IsVisibleInTree()}, disabled={button.Disabled}."
            );
        }
        // The headless OS window accepts the real outer opener, but its nested PopupPanel
        // viewport does not receive synthetic pointer delivery, even when subwindows are
        // embedded and focused. Emit the live Button's production Pressed signal so the
        // presenter's actual wired cancel/submit handler is still exercised.
        button.EmitSignal(BaseButton.SignalName.Pressed);
        await _wait.NextFrameAsync();
    }

    private T FindControl<T>(string name) where T : Node
    {
        T control = Panel.FindChild(name, true, false) as T;
        return control ?? throw new InvalidOperationException($"Missing native control {name} ({typeof(T).Name}).");
    }
}
