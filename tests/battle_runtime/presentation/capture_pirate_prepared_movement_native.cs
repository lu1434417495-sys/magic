using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class capture_pirate_prepared_movement_native : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private Fixture _fixture;
    private BattleMapPanel _panel;
    private GameSession _session;
    private GameRuntimeFacade _facade;
    private WorldMapRuntimeProxy _proxy;
    private bool _synchronized;
    private Vector2I _captureResolution;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            string output = RequireExternalDirectory();
            if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Native rendering is required.");
            Directory.CreateDirectory(output);
            _captureResolution = new DisplaySettingsService().ApplyStartupSettings(Root).Resolution;
            GD.Print($"Native capture resolution: {_captureResolution.X} x {_captureResolution.Y}");
            _session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            _facade = new(); _facade.Setup(_session);
            _fixture = new(_facade.GetBattleRuntime());
            _proxy = new(); _proxy.Setup(_facade);
            _panel = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_map_panel.tscn").Instantiate<BattleMapPanel>();
            Root.AddChild(_panel);
            _panel.SetupRuntimeContext(_proxy, _facade);
            _panel.SetupHudContext(_fixture);
            _panel.PresentationSynchronizationRequested += Synchronize;
            _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            RefreshPanel(show: true);
            await WaitForBoard();
            BattleCommand flag = _fixture.BuildFlagCommand();
            BattlePreview flagPreview = _fixture.Runtime.PreviewCommand(flag);
            _test.True(flagPreview.allowed, "The production black-flag command is previewable.");
            Vector2I targetCoord = _fixture.Target.GetAnchorCoord();
            _panel.RefreshOverlayWithPreview(_fixture.State, targetCoord, flag.skill_id, "黑帆升旗", "",
                new[] { targetCoord }, new[] { targetCoord }, 1, new[] { _fixture.Target.unit_id }, "", flagPreview);
            await Frames(4);
            foreach (BattleUnitState recipient in new[] { _fixture.Captain, _fixture.Recipient })
            {
                _test.True(_panel._battle_board._controller._coordinated_preview_actor_unit_ids.Contains(recipient.unit_id),
                    "The production skill preview includes each boarding recipient.");
                foreach (Vector2I coord in recipient.GetOccupiedCoordsReadViewTyped())
                    _test.True(_panel._battle_board.FindChild($"CoordinatedActor_{recipient.unit_id}_{coord.X}_{coord.Y}", true, false) is Polygon2D,
                        "The recipient's complete footprint uses the production blue highlight.");
            }
            _test.False(_panel._battle_board._controller._coordinated_preview_actor_unit_ids.Contains(_fixture.Target.unit_id),
                "The hostile approach anchor never becomes a beneficiary highlight.");
            await Capture(output, "00-black-flag-grant-recipients.png");
            BattleTestFixture.DisposeBattlePreview(flagPreview);
            using (BattleEventBatch flagBatch = _fixture.Runtime.IssueCommand(flag)) { }
            BattleTestFixture.DisposeBattleCommand(flag);
            RefreshPanel();
            await WaitForBoard();
            _test.True(_panel._battle_board.FindChild("EquipmentArea_6_4", true, false) is Polygon2D,
                "The activated banner renders the four-cell boundary through the shared area overlay.");
            _test.True(_panel._battle_board.FindChild("EquipmentArea_7_4", true, false) == null,
                "The banner overlay excludes cells beyond its real radius.");
            await Capture(output, "00-black-flag-active-area.png");
            _fixture.ActivateRecipient();
            RefreshPanel();
            await WaitForBoard();
            _test.Eq(_fixture.Recipient.GetCurrentAp(), 0, "Recipient is at zero AP.");
            _test.Eq(_fixture.State.PhaseKind, BattlePhaseKind.UnitActing, "Preparation uses the ordinary activation phase.");
            var button = _panel.FindChild("PreparedMovementButton", true, false) as Button;
            _test.True(button?.IsVisibleInTree() == true && !button.Disabled, "Zero AP still exposes the usable prepared-movement entry.");
            if (button?.Disabled != false) throw new InvalidOperationException("Prepared-movement entry is unavailable.");
            button.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(4);
            await Capture(output, "01-zero-ap-legal-endpoints.png");
            Vector2I destination = new(6, 3);
            _panel._on_battle_board_cell_hovered(destination);
            await Frames(4);
            _test.True(_panel.hint_label.Text.Contains("登船 3 格"), "The selected endpoint exposes its canonical movement distance.");
            await Capture(output, "02-canonical-path-preview.png");
            _panel._on_battle_board_cell_right_clicked(destination);
            _test.True(BattlePreparedMovementRules.TryGetPreparation(_fixture.State, _fixture.Recipient, out _), "Cancelling local selection retains preparation.");

            var command = new BattleCommand { CommandKind = BattleCommandKind.PreparedMove,
                unit_id = _fixture.Recipient.unit_id, target_coord = destination };
            using (BattleEventBatch batch = _fixture.Runtime.IssueCommand(command))
            {
                BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(batch);
                _test.True(_panel.PlayPresentation(delta.ActionPresentations), "Actual command facts start production movement playback.");
            }
            ulong deadline = Time.GetTicksMsec() + 10000;
            while (_panel.IsPresentationBusy && Time.GetTicksMsec() < deadline) await Frames(1);
            _test.True(_synchronized && !_panel.IsPresentationBusy, "Playback completes through the full production snapshot barrier.");
            await WaitForBoard();
            _test.Eq(_fixture.Recipient.GetAnchorCoord(), destination, "Production movement reaches the canonical endpoint.");
            _test.Eq(_fixture.Recipient.GetCurrentAp(), 0, "Prepared movement consumes no AP.");
            _test.True(button.Visible == false, "Consumed preparation disappears from the dock.");
            var token = _panel._battle_board.FindChild(_fixture.Recipient.unit_id.ToString(), true, false) as Node2D;
            _test.True(token?.HasMeta("board_coord") == true && token.GetMeta("board_coord").AsVector2I() == destination,
                "The rendered token follows the committed endpoint.");
            await Capture(output, "03-committed-endpoint.png");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally
        {
            if (_panel != null && GodotObject.IsInstanceValid(_panel))
            {
                _panel.PresentationSynchronizationRequested -= Synchronize;
                Root.RemoveChild(_panel); _panel.Free();
            }
            _panel = null;
            try { await Frames(1); } catch (Exception error) { _test.Fail(error.ToString()); }
            _proxy?.Dispose(); _proxy = null;
            _fixture?.Detach();
            _facade?.Dispose(); _facade = null;
            _fixture?.Dispose(); _fixture = null;
            _session?.UnloadActiveWorld(); _session?.Dispose(); _session = null;
            RequestTestExit(_test.Finish("Pirate prepared movement native fixture capture"));
        }
    }

    private void RefreshPanel(bool show = false)
    {
        if (show)
            _panel.ShowBattle(_fixture.State, _fixture.Recipient.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
        else
            _panel.Refresh(_fixture.State, _fixture.Recipient.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(), 0, Array.Empty<StringName>(), "");
    }

    private void Synchronize(BattleMapPanel.PresentationSynchronizationRequest request)
    {
        if (_panel?.IsPresentationSynchronizationCurrent(request) != true) return;
        RefreshPanel(); _synchronized = true;
    }

    private async Task WaitForBoard()
    {
        ulong deadline = Time.GetTicksMsec() + 10000;
        while (_panel.IsLoadingBattle() && Time.GetTicksMsec() < deadline) await Frames(1);
        _test.True(_panel.IsBattleRenderContentReady(), "Production battle board is ready.");
        await Frames(8);
    }

    private async Task Frames(int count)
    { for (int i = 0; i < count; i++) await ToSignal(this, SignalName.ProcessFrame); }

    private async Task Capture(string output, string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = Root.GetTexture().GetImage();
        _test.Eq(image.GetWidth(), _captureResolution.X, "Native capture matches the production startup width.");
        _test.Eq(image.GetHeight(), _captureResolution.Y, "Native capture matches the production startup height.");
        _test.Eq(image.SavePng(Path.Combine(output, name)), Error.Ok, "Capture writes outside the checkout.");
    }

    private static string RequireExternalDirectory()
    {
        string value = System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
            throw new InvalidOperationException("Supply an absolute external MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR.");
        string output = Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar);
        string project = Path.GetFullPath(ProjectSettings.GlobalizePath("res://")).TrimEnd(Path.DirectorySeparatorChar);
        if (output.Equals(project, StringComparison.OrdinalIgnoreCase)
            || output.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Native captures must remain outside the checkout.");
        return output;
    }

    private sealed class Fixture : IBattleHudContext, IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly ContentSnapshot _snapshot = GameSessionTestFactory.GetProcessSnapshot();
        private readonly PartyState _party = new();
        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Recipient { get; }
        internal BattleUnitState Captain { get; }
        internal BattleUnitState Target { get; }

        internal Fixture(BattleRuntimeModule runtime)
        {
            Runtime = runtime;
            var member = new PartyMemberState { member_id = "native_pirate_captain", display_name = "黑帆船长",
                progression = new UnitProgress { unit_id = "native_pirate_captain", character_level = 12 }, equipment_state = new() };
            foreach (StringName itemId in _snapshot.GearSets["pirate_captain_set"].MemberItemIds)
            {
                ItemDefinition item = _snapshot.Items[itemId];
                member.equipment_state.SetEquippedEntry(item.GetEquipmentSlotIdsTyped()[0], itemId,
                    item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(itemId, "native-pirate:" + itemId));
            }
            _party.SetMemberState(member); _party.active_member_ids.Add(member.member_id); _party.leader_member_id = member.member_id;
            _characters.setup(_party, _snapshot.Skills, _snapshot.Professions, _snapshot.Achievements, _snapshot.Items,
                _snapshot.Quests, _snapshot.Traits, null, new ProgressionIdentityCatalogData(), _snapshot.GearSets);
            Runtime.setup(_characters, _snapshot.Skills, item_defs: _snapshot.Items, trait_defs: _snapshot.Traits,
                equipment_ability_bindings: _snapshot.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            BattleUnitState captain = Captain = Runtime._unit_factory.BuildAllyUnits(_party, null).Single();
            captain.SetAnchorCoord(new(2, 4)); captain.faction_id = "player"; captain.control_mode = "manual";
            captain.battle_sprite_asset_id = "battle.unit.player.warrior";
            BonusStepRuntimeFixture.EnsureCombatAttributes(captain);
            Recipient = BattleTestFixture.BuildUnit("native_pirate_recipient", "player", new(3, 3), currentHp: 200);
            Recipient.display_name = "接舷队员"; Recipient.control_mode = "manual";
            Recipient.battle_sprite_asset_id = "battle.unit.player.warrior";
            BonusStepRuntimeFixture.EnsureCombatAttributes(Recipient);
            BattleUnitState target = Target = BattleTestFixture.BuildUnit("native_pirate_target", "enemy", new(7, 3), currentHp: 1000);
            target.display_name = "接舷目标"; target.battle_sprite_asset_id = "battle.unit.player.warrior";
            BonusStepRuntimeFixture.EnsureCombatAttributes(target);
            State = BattleTestFixture.BuildFlatState("native_pirate_boarding", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { captain, Recipient }, new[] { target });
            Runtime.SetupStateForTests(State);
            Activate(captain, 3);
        }

        internal BattleCommand BuildFlagCommand()
        {
            const string skillId = "equipment_pirate_black_flag";
            BattleAvailableSkillEntry entry = new BattleSkillAvailabilityService(_snapshot.Skills, _snapshot.EquipmentAbilityBindings, _snapshot.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Captain, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries
                .Single(value => value.EntryRef.SkillId == skillId);
            return WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Captain, Target, entry, skillId);
        }

        internal void ActivateRecipient()
        {
            Activate(Recipient, 0);
            Recipient.SetCurrentMovePoints(0); Recipient.MarkActionTakenThisTurnTyped();
        }

        private void Activate(BattleUnitState actor, int ap)
        {
            actor.ResetTurnStateForTurnStartTyped(); actor.ResetPerTurnCharges(); actor.SetCurrentAp(ap);
            actor.SetCurrentStamina(1); actor.SetCurrentMovePoints(5);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = actor.unit_id;
            Runtime.OnEquipmentActivationStarted(actor); Runtime.OnEquipmentActivationAccepted(actor);
        }

        public BattleState GetBattleState() => State;
        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> GetEquipmentAbilityBindings() => _snapshot.EquipmentAbilityBindings;
        public int GetBattleWorldStep() => 0;
        public BattlePreview PreviewBattleCommand(BattleCommand command) => Runtime.PreviewCommand(command);
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() => _snapshot.Items;
        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() => _snapshot.Skills;
        public ISkillCatalog GetSkillCatalog() => null;
        public PartyMemberState GetPartyMemberState(StringName id) => _party.GetMemberState(id);
        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(StringName id, EquipmentState view) =>
            _characters.GetMemberAttributeSnapshotForEquipmentView(id, view);
        public string GetBattleSkillCastBlockMessage(BattleUnitState actor, StringName id) => Runtime.GetSkillCastBlockMessage(actor, id);
        public GearSetEvaluationSnapshot EvaluateUnitGearSets(BattleUnitState actor) => GearSetEvaluationService.Evaluate(actor.GetEquipmentView(), _snapshot.Items, _snapshot.GearSets);
        public IReadOnlyDictionary<StringName, TraitDefinition> GetTraitDefinitions() => _snapshot.Traits;
        internal void Detach() => Runtime.SetupStateForTests(null);
        public void Dispose() { BattleTestFixture.DisposeBattleState(State); _characters.Dispose(); }
    }
}
