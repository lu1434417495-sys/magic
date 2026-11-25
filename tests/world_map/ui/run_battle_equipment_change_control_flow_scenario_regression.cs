using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Native battle equipment journey: authored backpack instance -> real overlay controls ->
// canonical change-equipment command -> refreshed weapon/stat projection.
public partial class run_battle_equipment_change_control_flow_scenario_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName SwordId = "bronze_sword";
    private static readonly StringName SwordInstanceId = "battle-equipment-ui:bronze-sword";

    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;
    private E2eInputDriver _input;
    private BattleState _state;
    private BattleUnitState _actor;
    private int _attackBonusBefore;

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
            string directory = $"user://test_battle_equipment_change_controls/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat")
            );
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok,
                "Create an isolated native world.");

            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn"
            ).Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);

            await StartBattleWithAuthoredBackpackItem();
            await CheckNativeEquipmentChangeFlow();
        }
        catch (Exception exception)
        {
            _test.Fail($"Battle equipment native control flow: {exception}");
        }
        finally
        {
            if (_input != null)
                await _input.ReleaseAllAsync();
            _world?.QueueFree();
            if (_wait != null)
                await _wait.FramesAsync(2);
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok,
                    "Remove the isolated save.");
            RequestTestExit(_test.Finish("Battle equipment change control flow scenario regression"));
        }
    }

    private async Task StartBattleWithAuthoredBackpackItem()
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
            unit.faction_id == new StringName("player")
            && unit.source_member_id != new StringName(""));
        if (_actor == null)
            throw new InvalidOperationException(
                "The generated battle has no party-backed actor for equipment projection."
            );

        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        if (!content.Items.TryGetValue(SwordId, out ItemDefinition sword) || !sword.IsEquipment())
            throw new InvalidOperationException(
                $"Authored equipment {SwordId} is missing from the process snapshot."
            );

        _state.PhaseKind = BattlePhaseKind.UnitActing;
        _state.ModalStateKind = BattleModalStateKind.None;
        _state.active_unit_id = _actor.unit_id;
        _state.timeline.frozen = false;
        _state.ClearBonusStep();
        _actor.control_mode = "manual";
        _actor.SetCurrentAp(6);
        _actor.SetEquipmentView(new EquipmentState());
        Runtime.GetBattleRuntime()._unit_factory.RefreshEquipmentProjection(_actor);
        _attackBonusBefore = _actor.attribute_snapshot.GetValue(
            AttributeService.ToStringName(AttributeIdKind.AttackBonus)
        );

        var backpack = new WarehouseState();
        backpack.AddEquipmentInstance(
            EquipmentInstanceState.CreateInstance(SwordId, SwordInstanceId)
        );
        _state.SetPartyBackpackView(backpack);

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
        // The paused world can retain the first loading/busy projection. Republish the
        // complete live runtime snapshot after both native presentation barriers clear.
        _world.RenderFromRuntime(false);
        await _wait.FramesAsync(2);
    }

    private async Task CheckNativeEquipmentChangeFlow()
    {
        Button open = FindControl<Button>("BattleEquipmentButton");
        Control overlay = FindControl<Control>("BattleEquipmentOverlay");
        ItemList backpack = FindControl<ItemList>("BattleEquipmentBackpackList");
        OptionButton slot = FindControl<OptionButton>("BattleEquipmentSlotSelector");
        Button equip = FindControl<Button>("BattleEquipmentEquipButton");
        Label details = FindControl<Label>("BattleEquipmentDetailsLabel");
        Label status = FindControl<Label>("BattleEquipmentStatusLabel");
        Label summary = FindControl<Label>("BattleEquipmentSummaryLabel");

        string openFacts = $"visible={open.IsVisibleInTree()}, disabled={open.Disabled}, "
            + $"tooltip={open.TooltipText}, phase={_state.PhaseKind}, "
            + $"active={_state.active_unit_id}, actor={_actor.unit_id}, ap={_actor.GetCurrentAp()}";
        _test.True(open.IsVisibleInTree() && !open.Disabled,
            $"The active party member exposes the battle equipment control: {openFacts}");
        if (!open.IsVisibleInTree() || open.Disabled)
            throw new InvalidOperationException($"Battle equipment control cannot open: {openFacts}");

        await _input.ClickAsync(open);
        _test.True(Panel.IsBattleEquipmentPanelOpen && overlay.Visible,
            "A real pointer click opens the native equipment overlay.");
        _test.Eq(backpack.ItemCount, 1,
            "The overlay projects the exact authored battle-backpack instance.");
        _test.True(backpack.GetItemText(0).Contains("青铜短剑", StringComparison.Ordinal),
            $"The native row names the authored weapon: {backpack.GetItemText(0)}");
        _test.Eq(_actor.GetCurrentAp(), 6, "Opening the overlay spends no AP.");

        await _input.ClickAtAsync(backpack, backpack.GetItemRect(0).GetCenter());
        _test.Eq(backpack.GetSelectedItems().Single(), 0,
            "Pointer selection updates the live ItemList row.");
        _test.Eq(slot.ItemCount, 1,
            $"The authored sword offers its canonical main-hand slot: details={details.Text}");
        _test.True(slot.GetItemText(0).Contains("主手", StringComparison.Ordinal),
            $"The slot selector labels the production main-hand slot: {slot.GetItemText(0)}");
        _test.False(equip.Disabled,
            $"The canonical preview enables equip: details={details.Text}; status={status.Text}");

        // One authored slot is selected during projection; emitting the live GUI selection
        // signal exercises the same production OptionButton handler without opening a nested
        // native PopupMenu window in headless mode.
        slot.Select(0);
        slot.EmitSignal(OptionButton.SignalName.ItemSelected, 0L);
        await _wait.NextFrameAsync();
        _test.False(equip.Disabled,
            $"The production slot-selection handler preserves legality: {equip.TooltipText}");

        int apBefore = _actor.GetCurrentAp();
        await _input.ClickAsync(equip);
        _test.Eq(_actor.GetCurrentAp(), apBefore,
            "The first native equip click stages confirmation without mutating runtime state.");
        _test.True(equip.Text.Contains("确认装备", StringComparison.Ordinal),
            $"The live button exposes the required confirmation state: {equip.Text}");
        _test.True(details.Text.Contains("待确认", StringComparison.Ordinal),
            $"The comparison details explain the staged transaction: {details.Text}");

        await _input.ClickAsync(equip);
        await _wait.FramesAsync(2);

        EquipmentInstanceState equipped = _actor.GetEquipmentView().GetEquippedInstance("main_hand");
        _test.Eq(equipped?.instance_id.ToString() ?? "", SwordInstanceId.ToString(),
            "The second native click commits the exact selected equipment instance.");
        _test.Eq(equipped?.item_id.ToString() ?? "", SwordId.ToString(),
            "The committed main-hand entry retains the authored item identity.");
        _test.Eq(_actor.GetCurrentAp(), apBefore - 2,
            "Successful battle equipment change spends the canonical two AP exactly once.");
        _test.Eq(_state.GetPartyBackpackView().GetNonEmptyEquipmentInstancesTyped().Count, 0,
            "Committed ownership removes the selected instance from the battle backpack.");

        BattleWeaponProjectionValues weapon = _actor.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(weapon.ItemId.ToString(), SwordId.ToString(),
            "The transaction refreshes the actor's effective weapon projection.");
        _test.Eq(weapon.ProfileTypeId.ToString(), "shortsword",
            "The refreshed projection uses the authored shortsword profile.");
        _test.Eq(weapon.AttackRange, 1,
            "The refreshed weapon projection retains the authored melee range.");
        int attackBonusAfter = _actor.attribute_snapshot.GetValue(
            AttributeService.ToStringName(AttributeIdKind.AttackBonus)
        );
        _test.Eq(attackBonusAfter, _attackBonusBefore + 2,
            "The effective battle attributes gain both authored bronze-sword attack modifiers.");

        await _wait.UntilAsync(
            () => !Panel.IsLoadingBattle() && !_world._runtime_proxy.IsBattlePresentationBusy,
            600,
            "post-equipment HUD presentation barrier"
        );
        // The command has already transferred canonical ownership above. Because this
        // isolated world is paused, republish its fresh full snapshot after the command's
        // presentation barrier so the open modal drops the transferred backpack row too.
        _world.RenderFromRuntime(false);
        await _wait.UntilAsync(
            () => backpack.ItemCount == 1
                && backpack.IsItemDisabled(0)
                && backpack.GetItemText(0).Contains(
                    "随身背包中没有可更换的装备。",
                    StringComparison.Ordinal
                ),
            120,
            "open equipment overlay ownership refresh"
        );
        _test.Eq(backpack.ItemCount, 1,
            "The refreshed empty backpack renders only its native placeholder row.");
        _test.True(backpack.IsItemDisabled(0),
            "The native empty-state placeholder cannot be selected as equipment.");
        _test.True(backpack.GetItemText(0).Contains(
                "随身背包中没有可更换的装备。",
                StringComparison.Ordinal),
            $"The remaining row is the stable empty-state explanation: {backpack.GetItemText(0)}");
        _test.False(backpack.GetItemText(0).Contains("青铜短剑", StringComparison.Ordinal),
            $"The transferred sword row disappears from the refreshed overlay: {backpack.GetItemText(0)}");
        _test.True(summary.Text.Contains("背包装备 0 件", StringComparison.Ordinal),
            $"The refreshed user-facing summary reports the transferred ownership: {summary.Text}");
        _test.True(status.Text.Contains("装备", StringComparison.Ordinal),
            $"The command result remains visible to the player: {status.Text}");
    }

    private T FindControl<T>(string name) where T : Node
    {
        T control = Panel.FindChild(name, true, false) as T;
        return control ?? throw new InvalidOperationException(
            $"Missing native control {name} ({typeof(T).Name})."
        );
    }
}
