using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Native world-shell journey for battle character information. Unit changes travel through
// CharacterInfoWindow -> WorldMapSystem -> WorldMapRuntimeProxy -> runtime -> fresh render.
public partial class run_battle_character_info_switching_scenario_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;
    private BattleState _state;
    private BattleUnitState _actor, _ally, _enemy, _hiddenEnemy;

    private GameRuntimeFacade Runtime => _world._runtime;
    private CharacterInfoWindow Window => _world.character_info_window;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_battle_character_info_switching/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "Create an isolated native world.");

            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            await StartBattleAndInstallUnits();
            await CheckNativeSwitcherJourney();
            await CheckInspectShortcutVisibilityAndPriority();
            await CheckTimelineNavigationAcrossTurnChange();
            await CheckCombatFactsAcrossInspectionAndDamage();
        }
        catch (Exception exception)
        {
            _test.Fail($"Battle character information switching: {exception}");
        }
        finally
        {
            _world?.QueueFree();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "Remove the isolated save.");
            RequestTestExit(_test.Finish("Battle character info switching scenario regression"));
        }
    }

    private async Task CheckInspectShortcutVisibilityAndPriority()
    {
        var input = new E2eInputDriver(this, _wait);
        var sessionPort = (IGameRuntimeBattleSessionPort)Runtime;
        StringName activeBefore = _state.active_unit_id;
        Vector2I coordBefore = Runtime.GetBattleSelectedCoord();
        int apBefore = _actor.GetCurrentAp();
        try
        {
            sessionPort.SetBattleSelectedCoord(_enemy.GetAnchorCoord());
            Root.GuiGetFocusOwner()?.ReleaseFocus();
            await input.TapKeyAsync(Key.I);
            AssertBoundUnit(_enemy, "I shortcut prefers a focused observed enemy over the active ally");
            await input.ClickAsync(Window.close_button);

            sessionPort.SetBattleSelectedCoord(_hiddenEnemy.GetAnchorCoord());
            Root.GuiGetFocusOwner()?.ReleaseFocus();
            await input.TapKeyAsync(Key.I);
            AssertBoundUnit(_actor, "I shortcut ignores a concealed focus and inspects the active ally");
            await input.ClickAsync(Window.close_button);

            _state.active_unit_id = _hiddenEnemy.unit_id;
            sessionPort.SetBattleSelectedCoord(new Vector2I(-1, -1));
            Root.GuiGetFocusOwner()?.ReleaseFocus();
            await input.TapKeyAsync(Key.I);
            AssertBoundUnit(_actor, "I shortcut falls back to the first living ally during a concealed enemy turn");
            _test.Eq(_state.active_unit_id, _hiddenEnemy.unit_id, "Inspection does not change the hidden actor's turn.");
            _test.Eq(_actor.GetCurrentAp(), apBefore, "Inspection shortcuts never consume combat AP.");
            await input.ClickAsync(Window.close_button);
        }
        finally
        {
            _state.active_unit_id = activeBefore;
            sessionPort.SetBattleSelectedCoord(coordBefore);
            _world.RenderFromRuntime(false);
        }
    }

    private async Task StartBattleAndInstallUnits()
    {
        Runtime.StartBattle(Runtime.GetActiveWorldRuntimeData().EncounterAnchors
            .First(anchor => anchor.encounter_kind == "single"));
        await _wait.UntilAsync(() => Runtime.GetBattleState()?.IsEmpty() == false, 600, "battle generation");
        _world.SetProcess(false);
        Runtime.CommandConfirmBattleStartTyped();
        _state = Runtime.GetBattleState();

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
            Array.Empty<KeyValuePair<StringName, BattleBarrierInstanceState>>());

        Vector2I center = new(_state.map_size.X / 2, _state.map_size.Y / 2);
        _actor = Unit("info_actor", "测试主角", "player", center + Vector2I.Left, 180,
            "battle.unit.player.warrior");
        _ally = Unit("info_ally", "测试同伴", "player", center + new Vector2I(-2, 1), 160,
            "battle.unit.player.mage");
        _enemy = Unit("info_enemy", "可见敌人", "enemy", center + Vector2I.Right, 240,
            "battle.unit.player.archer");
        _hiddenEnemy = Unit("info_hidden", "潜行暗敌", "enemy",
            new(_state.map_size.X - 1, _state.map_size.Y - 1), 220,
            "battle.unit.player.warrior");

        BattleTestFixture.InstallUnits(_state, new[] { _actor, _ally }, new[] { _enemy, _hiddenEnemy });
        _state.RebuildCellColumns();
        _state.MarkRuntimeEdgesDirty();
        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.ModalStateKind = BattleModalStateKind.None;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        new BattleConcealmentService(_state, Runtime.GetBattleRuntime().GetGridService(), () => 20)
            .GrantInvisibility(_hiddenEnemy, "character_info_hidden", 120);
        ((IGameRuntimeBattleSessionPort)Runtime).SetBattleSelectedCoord(_actor.GetAnchorCoord());
        Runtime.CommandBattleClearSkillTyped();
        Runtime.RefreshBattleRuntimeState();

        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(() => _world.battle_map_panel.IsBattleRenderContentReady()
            && !_world.battle_map_panel.IsLoadingBattle(), 600, "battle board render");
        await _wait.FramesAsync(2);
    }

    private async Task CheckNativeSwitcherJourney()
    {
        var input = new E2eInputDriver(this, _wait);
        _test.True(BattleObservationRules.IsKnownToPlayer(_state, _enemy),
            "The nearby enemy is observable.");
        _test.False(BattleObservationRules.IsKnownToPlayer(_state, _hiddenEnemy),
            "The concealed remote enemy is not observable.");

        BattleMapPanel panel = _world.battle_map_panel;
        Vector2 inspectorPosition = panel._battle_board.CoordToViewportPosition(_actor.GetAnchorCoord());
        await input.ClickAtAsync(panel.map_viewport_container, inspectorPosition, MouseButton.Right);
        _test.True(Window.Visible, "Right-click inspection opens the native character information window.");
        AssertBoundUnit(_actor, "initial actor");

        Control switcher = Window.FindChild("UnitSwitcherBar", true, false) as Control;
        Button previous = Window.FindChild("PrevUnitButton", true, false) as Button;
        Button next = Window.FindChild("NextUnitButton", true, false) as Button;
        Label badge = Window.FindChild("UnitSwitcherBadge", true, false) as Label;
        _test.True(switcher?.Visible == true && previous != null && next != null && badge != null,
            "A multi-unit battle publishes the native previous/next controls.");
        _test.True(badge.Text.Contains("共 3 单位") && !badge.Text.Contains("4"),
            $"The switcher counts only observable living units: {badge.Text}");

        var visited = new HashSet<StringName> { CurrentUnitId() };
        for (int index = 0; index < 2; index++)
        {
            await input.ClickAsync(next);
            visited.Add(CurrentUnitId());
            BattleUnitState expected = UnitById(CurrentUnitId());
            AssertBoundUnit(expected, $"next button {index + 1}");
        }
        _test.True(visited.SetEquals(new[] { _actor.unit_id, _ally.unit_id, _enemy.unit_id }),
            $"Native next navigation visits both allies and the observed enemy: {string.Join(",", visited)}");
        _test.False(visited.Contains(_hiddenEnemy.unit_id), "Navigation never exposes the concealed enemy.");

        StringName beforeKeyboard = CurrentUnitId();
        Root.GuiGetFocusOwner()?.ReleaseFocus();
        await input.TapKeyAsync(Key.Bracketleft);
        _test.False(CurrentUnitId() == beforeKeyboard, "The [ shortcut selects the previous observed unit.");
        AssertBoundUnit(UnitById(CurrentUnitId()), "keyboard previous");

        await input.TapKeyAsync(Key.Bracketright);
        _test.Eq(CurrentUnitId(), beforeKeyboard, "The ] shortcut returns to the prior unit.");
        AssertBoundUnit(UnitById(CurrentUnitId()), "keyboard return");

        await input.ClickAsync(Window.close_button);
        _test.False(Window.Visible, "The native close action hides character information.");
        _test.True(_world._runtime_proxy.GetCharacterInfoContextTyped() == null,
            "Closing clears the runtime-bound character information context.");

        await input.TapKeyAsync(Key.Bracketright);
        _test.True(_world._runtime_proxy.GetCharacterInfoContextTyped() == null && !Window.Visible,
            "Hidden windows ignore unit-navigation keys and remain closed.");
    }

    private async Task CheckTimelineNavigationAcrossTurnChange()
    {
        var input = new E2eInputDriver(this, _wait);
        BattleMapPanel panel = _world.battle_map_panel;
        _state.timeline.ready_unit_ids.Clear();
        _state.timeline.ready_unit_ids.Add(_ally.unit_id);
        Runtime.RefreshBattleRuntimeState();
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);

        Button actorSlot = TimelineButton(panel, 1);
        Button allySlot = TimelineButton(panel, 2);
        Button enemySlot = TimelineButton(panel, 3);
        _test.True(actorSlot.TooltipText.Contains(_actor.display_name, StringComparison.Ordinal),
            "The timeline leads with the active unit.");
        _test.True(allySlot.TooltipText.Contains(_ally.display_name, StringComparison.Ordinal),
            "The next ready unit appears second.");
        _test.True(enemySlot.TooltipText.Contains(_enemy.display_name, StringComparison.Ordinal),
            "The timeline includes the visible enemy.");
        _test.True(panel.timeline_row.FindChild("TimelineEntryButton_4", true, false) == null,
            "The concealed enemy has no timeline button.");

        Vector2I actorCoord = _actor.GetAnchorCoord();
        int actorMovePoints = _actor.GetCurrentMovePoints();
        await input.ClickAsync(allySlot);
        _test.Eq(Runtime.GetBattleSelectedCoord(), _ally.GetAnchorCoord(),
            "Left-clicking a ready unit focuses its world coord through the battle shell.");
        _test.Eq(_state.active_unit_id, _actor.unit_id, "Timeline focus preserves the acting unit.");
        _test.Eq(_actor.GetAnchorCoord(), actorCoord, "Focusing a timeline slot does not issue a move.");
        _test.Eq(_actor.GetCurrentMovePoints(), actorMovePoints, "Timeline focus preserves movement resources.");
        _test.False(Window.Visible, "Left-click focus leaves character information closed.");

        await input.ClickAsync(TimelineButton(panel, 3), MouseButton.Right);
        AssertBoundUnit(_enemy, "right-click timeline inspection");
        await input.ClickAsync(Window.close_button);

        RuntimeCommandResult waiting = _world._runtime_proxy.CommandBattleWaitOrResolve();
        _test.True(waiting.Ok, $"Ending the current activation must succeed: {waiting.Message}");
        _test.Eq(_state.PhaseKind, BattlePhaseKind.ChoosingFacing, "A manual turn ends through facing confirmation.");
        var facing = new BattleCommand
        {
            CommandKind = BattleCommandKind.ConfirmFacing,
            unit_id = _actor.unit_id,
            Facing = BattleFacing.East,
        };
        try
        {
            _test.True(_world._runtime_proxy.IssueBattleCommand(facing).Ok, "Facing confirmation commits the turn end.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(facing);
        }
        _test.True(_world._runtime_proxy.CommandBattleTick(1).Ok, "The formal timeline consumes the ready queue.");
        await _wait.FramesAsync(2);
        _test.Eq(_state.active_unit_id, _ally.unit_id, "The ready ally has begun the next activation.");

        Button newActiveSlot = TimelineButton(panel, 1);
        _test.True(newActiveSlot.TooltipText.Contains(_ally.display_name, StringComparison.Ordinal),
            "The active badge rebinds from the former actor to the newly active ally.");
        await input.ClickAsync(newActiveSlot, MouseButton.Right);
        AssertBoundUnit(_ally, "timeline inspection after turn advancement");
        await input.ClickAsync(Window.close_button);
    }

    private static Button TimelineButton(BattleMapPanel panel, int slot) =>
        panel.timeline_row.FindChild($"TimelineEntryButton_{slot}", true, false) as Button
        ?? throw new InvalidOperationException($"Timeline slot {slot} did not render a button.");

    private async Task CheckCombatFactsAcrossInspectionAndDamage()
    {
        var input = new E2eInputDriver(this, _wait);
        _enemy.ReplaceDamageResistancesTyped(new Dictionary<StringName, StringName>
        {
            ["negative_energy"] = "half", ["fire"] = "double", ["poison"] = "immune",
        });
        _enemy.ReplaceSaveTagsTyped(
            advantageTags: new StringName[] { "magic", "fireball" },
            disadvantageTags: new StringName[] { "temporal" },
            immunityTags: new StringName[] { "sleep", "forced_move" });
        StringName spellId = "mage_bone_chill";
        _ally.AddKnownActiveSkill(spellId);
        _ally.SetKnownSkillLevelTyped(spellId, 1);
        _ally.attribute_snapshot.SetValue(AttributeService.MP_MAX, 40);
        _ally.UnlockCombatResource("mp");
        _ally.SetCurrentMp(40);
        _ally.SetCurrentAp(2);
        BattleRuntimeModule battle = Runtime.GetBattleRuntime();
        BattleTestFixture.ConfigureDamageResolverForTests(battle, new FixedHitMaxDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(battle, new FixedHitResolver());
        Runtime.RefreshBattleRuntimeState();
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);

        await InspectBoardUnit(input, _enemy);
        AssertBoundUnit(_enemy, "before casting at the resistant unit");
        AssertResistanceLabels();
        await input.ClickAsync(Window.close_button);

        var cast = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = _ally.unit_id, skill_id = spellId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(spellId), target_unit_id = _enemy.unit_id,
            target_coord = _enemy.GetAnchorCoord(),
        };
        BattlePreview preview = _world._runtime_proxy.PreviewBattleCommand(cast);
        try
        {
            _test.True(preview.allowed, $"The active ally can cast at the inspected target: {string.Join(" | ", preview.LogLinesTyped)}");
            _test.Eq(_enemy.GetCurrentHp(), 240, "The cast preview preserves the inspected target's current HP.");
            RuntimeCommandResult issued = _world._runtime_proxy.IssueBattleCommand(cast);
            _test.True(issued.Ok, $"The inspected target accepts the cast: {issued.Message}");
            _test.Eq(_enemy.GetCurrentHp(), 238, "The target's published negative-energy resistance halves the maximum 1D4 damage.");
            _test.Eq(_ally.GetCurrentMp(), 20, "The cast commits the authored spell cost.");
            if (_world.battle_map_panel.IsPresentationPlaying)
                _world.battle_map_panel.CancelPresentationPlayback();
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(cast);
        }

        await InspectBoardUnit(input, _enemy);
        AssertBoundUnit(_enemy, "after committing damage");
        AssertResistanceLabels();
        await input.ClickAsync(Window.close_button);
        await InspectBoardUnit(input, _ally);
        AssertBoundUnit(_ally, "switching back to the caster");
        _test.False(RenderedCharacterLabels().Contains("负能量"), "A different unit does not inherit the enemy's resistance row.");
        await input.ClickAsync(Window.close_button);
    }

    private async Task InspectBoardUnit(E2eInputDriver input, BattleUnitState unit)
    {
        BattleMapPanel panel = _world.battle_map_panel;
        Vector2 position = panel._battle_board.CoordToViewportPosition(unit.GetAnchorCoord());
        await input.ClickAtAsync(panel.map_viewport_container, position, MouseButton.Right);
    }

    private void AssertResistanceLabels()
    {
        string[] labels = RenderedCharacterLabels();
        foreach (string expected in new[] { "毒素", "负能量", "火焰", "法术", "火球", "时间", "睡眠", "强制位移" })
        {
            _test.True(labels.Any(label => label.Split('、').Contains(expected)),
                $"The inspected combat facts include the localized label {expected}.");
        }
    }

    private string[] RenderedCharacterLabels() => Window.FindChildren("*", "Label", true, false)
        .OfType<Label>().Select(label => label.Text).ToArray();

    private BattleUnitState Unit(string id, string name, string faction, Vector2I coord, int hp,
        string appearance)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, hp);
        unit.display_name = name;
        unit.battle_sprite_asset_id = appearance;
        unit.control_mode = faction == "player" ? "manual" : "ai";
        unit.attribute_snapshot.SetValue("armor_class", faction == "player" ? 12 : 9);
        return unit;
    }

    private StringName CurrentUnitId() =>
        _world._runtime_proxy.GetCharacterInfoContextTyped()?.UnitId ?? new StringName("");

    private BattleUnitState UnitById(StringName unitId) => _state.GetUnit(unitId);

    private void AssertBoundUnit(BattleUnitState expected, string phase)
    {
        _test.True(expected != null, $"{phase}: selected unit exists in the active battle.");
        if (expected == null) return;
        GameRuntimeCharacterInfoContext context = _world._runtime_proxy.GetCharacterInfoContextTyped();
        _test.Eq(context?.UnitId ?? new StringName(""), expected.unit_id,
            $"{phase}: runtime context follows the selected unit.");
        _test.Eq(Window.title_label.Text, expected.display_name,
            $"{phase}: visible title follows the selected unit.");
        Vector2I coord = expected.GetAnchorCoord();
        _test.True(Window.meta_label.Text.Contains($"({coord.X}, {coord.Y})", StringComparison.Ordinal),
            $"{phase}: visible metadata follows the selected unit coordinate, got {Window.meta_label.Text}.");
        string hpText = $"{expected.GetCurrentHp()} / {expected.attribute_snapshot.GetValue("hp_max")}";
        _test.True(Window.FindChildren("*", "Label", true, false).OfType<Label>()
            .Any(label => label.Text == hpText),
            $"{phase}: rendered detail rows contain current HP {hpText}.");
    }
}
