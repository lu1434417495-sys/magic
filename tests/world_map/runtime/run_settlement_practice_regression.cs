using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_settlement_practice_regression : LifecycleTestSceneTree
{
    private const string SettlementId = "practice_village";
    private const string TempTestName = "settlement-practice";
    private readonly TestHarness _test = new();
    private ContentSnapshot _content;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            await TestProductionMenuAndFocus();
            await TestEligibilityAndLocation();
            await TestSlotConfigurationTransaction();
            await TestMethodSwitchTransactionAndGate();
            await TestFailedCommitRestoresWholeState();
            await TestInnUsesPostTimeEffectivePools();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Settlement practice regression")); }
    }

    private async Task TestProductionMenuAndFocus()
    {
        Fixture fixture = await CreateFixture();
        SettlementWindow window = null;
        try
        {
            var runtime = fixture.Runtime;
            SettlementOverviewWindowData menu = runtime.GetSettlementOverviewWindowData(SettlementId);
            _test.Eq(menu.Services.Count(s => s.InteractionScriptId == "service_practice_focus"), 2,
                "Production settlement menu exposes both practice tracks.");
            var mp = menu.Services.Single(s => s.ActionId == GameRuntimeSettlementCommandHandler.PracticeMpActionId);
            _test.True(mp.MemberAvailability["hero"].IsEnabled, "A learned living member can use the selected track.");
            _test.False(mp.MemberAvailability["ally"].IsEnabled, "The same service row disables an unlearned member.");
            ConfigurePracticeDetailsPresentationFixture(runtime);
            var view = PartyManagementViewBuilder.Capture(runtime.GetPartyState(), runtime._character_management);
            _test.True(view.Members["hero"].MpPractice != null && view.Members["hero"].AuraPractice != null,
                "Detached party details capture both formal practice snapshots.");
            _test.True(view.Members["ally"].MpPractice == null, "Unlearned details have no invented practice method.");

            window = GD.Load<PackedScene>("res://scenes/ui/settlement_window.tscn").Instantiate<SettlementWindow>();
            Root.AddChild(window);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            string selectedMember = "", action = "", source = "";
            window.action_requested += (_, _, selectedAction, member, _, selectedSource) =>
            { action = selectedAction; selectedMember = member; source = selectedSource; };
            window.ShowSettlement(menu);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            int heroIndex = MemberIndex(window, "hero"), allyIndex = MemberIndex(window, "ally");
            _test.True(heroIndex >= 0 && allyIndex >= 0, "Production member selector contains both members.");
            window.member_selector.Select(allyIndex);
            window._on_member_selected(allyIndex);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            _test.True(PracticeButton(window, "冥想潜修").Disabled,
                "Selecting the unlearned member disables the existing practice button.");
            window.member_selector.Select(heroIndex);
            window._on_member_selected(heroIndex);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            Button button = PracticeButton(window, "冥想潜修");
            _test.False(button.Disabled, "Switching back to the trained member enables the button.");
            _test.True(button.Text.Contains("3 世界步"), "The production button states the actual time cost.");
            await CaptureNativePracticeViews(window, view);
            button.EmitSignal(BaseButton.SignalName.Pressed);
            _test.Eq(selectedMember, "hero", "Window submission carries only the selected stable member id.");
            _test.Eq(action, GameRuntimeSettlementCommandHandler.PracticeMpActionId,
                "Window submission routes the chosen track through its stable action id.");
            _test.Eq(source, "settlement", "Submission remains on the formal settlement command route.");

            int gold = runtime.GetPartyState().GetGold();
            RuntimeCommandResult result = runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Mp);
            _test.True(result.Ok, $"Formal focus command succeeds: {result.Message}");
            _test.Eq(runtime.GetWorldStep(), 3, "Focus consumes exactly three elapsed world steps.");
            _test.Eq(runtime.GetPartyState().GetGold(), gold, "Neutral safe-settlement focus has no invented gold cost.");
            var state = runtime.GetPartyState().GetMemberState("hero").progression.PracticeState;
            _test.Eq(state.NextFocusStep, 15, "Cooldown is anchored to start plus fifteen steps.");
            _test.True(state.Focus.PayoutApplied && state.Focus.Status == PracticeFocusStatus.Completed,
                "The world progression path pays and completes the stored focus exactly once.");
            var snapshot = runtime._character_management.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
            _test.True(snapshot.Level > 0, "Three daily steps plus the frozen extra mastery reach a real method upgrade.");
            _test.True(snapshot.Current > 0 && snapshot.Current < snapshot.EffectiveMaximum,
                "Focus restores earned resources without filling the entire pool.");
            // The first settlement action unlocks the production wayfarer achievement.
            // Resolve that real reward through the normal modal flow before testing cooldown.
            var rewardBlocked = runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Aura);
            _test.False(rewardBlocked.Ok, $"Pending settlement achievement reward blocks focus: {rewardBlocked.Message}");
            _test.True(rewardBlocked.Message.Contains("奖励"),
                $"The first rejection is the pending-reward gate, not the cooldown: {rewardBlocked.Message}");
            var close = runtime.CommandCloseActiveModalTyped();
            _test.True(close.Ok, $"Player closes settlement to receive the reward: {close.Message}");
            var claim = runtime.CommandConfirmPendingRewardTyped();
            _test.True(claim.Ok, $"Player confirms the actual achievement reward: {claim.Message}");
            var reopen = runtime.CommandOpenSettlementTyped(Vector2I.Zero);
            _test.True(reopen.Ok, $"Player reopens the current settlement normally: {reopen.Message}");
            string before = RuntimeState(runtime);
            var blocked = runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Aura);
            _test.False(blocked.Ok, $"The other track shares the same fifteen-step cooldown: {blocked.Message}");
            _test.True(blocked.Message.Contains("间隔"), $"The actual cooldown gate rejects this request: {blocked.Message}");
            _test.Eq(RuntimeState(runtime), before, "Cooldown rejection changes neither party nor world payload.");
            runtime.AdvanceWorldTimeBySteps(11);
            _test.Eq(runtime.GetWorldStep(), 14, "The last step before the anniversary is tested explicitly.");
            var lastBlocked = runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Aura);
            _test.False(lastBlocked.Ok, $"Shared focus remains unavailable at start plus fourteen steps: {lastBlocked.Message}");
            _test.True(lastBlocked.Message.Contains("间隔"), $"Step fourteen is rejected for cooldown: {lastBlocked.Message}");
            runtime.AdvanceWorldTimeBySteps(1);
            var second = runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Aura);
            _test.True(second.Ok, $"The other track becomes available at start plus exactly fifteen steps: {second.Message}");
            _test.Eq(runtime.GetWorldStep(), 18, "The second successful focus consumes its own three steps.");
            _test.Eq(runtime.GetPartyState().GetMemberState("hero").progression.PracticeState.NextFocusStep, 30,
                "Second focus resets the shared interval relative to its own start.");
        }
        finally
        {
            if (window != null) { window.QueueFree(); await ToSignal(this, SceneTree.SignalName.ProcessFrame); }
            await DisposeFixture(fixture);
        }
    }

    private async Task TestEligibilityAndLocation()
    {
        Fixture fixture = await CreateFixture();
        try
        {
            var runtime = fixture.Runtime;
            string before = RuntimeState(runtime);
            _test.False(runtime.CommandPracticeFocusTyped(SettlementId, "ally", PracticeGrowthResource.Mp).Ok,
                "A current party member without the chosen method is rejected.");
            _test.Eq(RuntimeState(runtime), before, "Unlearned rejection does not advance time or grant work.");
            runtime.SetPlayerCoord(new Vector2I(3, 3));
            before = RuntimeState(runtime);
            _test.False(runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Mp).Ok,
                "A visible remote settlement cannot provide focus before arrival.");
            _test.Eq(RuntimeState(runtime), before, "Remote rejection preserves complete owner payloads.");
            runtime.SetPlayerCoord(Vector2I.Zero);
            before = RuntimeState(runtime);
            _test.False(runtime.CommandPracticeFocusTyped("other_village", "hero", PracticeGrowthResource.Mp).Ok,
                "A real visible settlement other than the currently opened venue cannot provide focus.");
            _test.Eq(RuntimeState(runtime), before, "Non-current venue rejection preserves owner payloads.");
            runtime.SetRuntimeActiveModalKind(RuntimeModalKind.Shop);
            _test.False(runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Mp).Ok,
                "An active transaction window cannot be bypassed by a direct focus command.");
        }
        finally { await DisposeFixture(fixture); }

        fixture = await CreateFixture();
        try
        {
            fixture.Runtime._fog_system.RebuildVisibilityForFaction("player", Array.Empty<VisionSourceData>());
            string before = RuntimeState(fixture.Runtime);
            _test.False(fixture.Runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Mp).Ok,
                "A real settlement outside current visibility cannot provide focus.");
            _test.Eq(RuntimeState(fixture.Runtime), before, "Invisible venue rejection has no partial payout.");
        }
        finally { await DisposeFixture(fixture); }
    }

    private async Task TestFailedCommitRestoresWholeState()
    {
        Fixture fixture = await CreateFixture();
        try
        {
            var transaction = new RuntimeTransaction().MarkPartyChanged().MarkWorldChanged();
            RuntimeCommitResult baseline = ((IGameRuntimeSettlementTransactionPort)fixture.Runtime)
                .CommitRuntimeTransaction(transaction, "practice_test_baseline");
            _test.True(baseline.Ok, "Rollback fixture first commits a complete valid baseline.");
            string stateBefore = RuntimeState(fixture.Runtime), diskBefore = DiskPayload(fixture.Session);
            fixture.Session.fail_payload_write = true;
            RuntimeCommandResult result = fixture.Runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Mp);
            _test.False(result.Ok, "A failed persistent commit cannot report focus success.");
            _test.Eq(result.Code, RuntimeCommandCode.PersistenceFailure, "Failure stays typed as a persistence failure.");
            _test.Eq(RuntimeState(fixture.Runtime), stateBefore,
                "Rollback restores complete party/world snapshots, including raw work, mastery, cooldown and time.");
            _test.Eq(DiskPayload(fixture.Session), diskBefore, "Failure leaves the full stored payload unchanged.");
            fixture.Session.fail_payload_write = false;
            _test.True(fixture.Runtime.CommandPracticeFocusTyped(SettlementId, "hero", PracticeGrowthResource.Mp).Ok,
                "The same focus can be retried after rollback without a leaked cooldown.");
            _test.Eq(fixture.Runtime.GetWorldStep(), 3, "Retry applies three steps once, not six.");
        }
        finally { fixture.Session.fail_payload_write = false; await DisposeFixture(fixture); }
    }

    private async Task TestSlotConfigurationTransaction()
    {
        Fixture fixture = await CreateFixture();
        try
        {
            PartyMemberState hero = fixture.Runtime.GetPartyState().GetMemberState("hero");
            var learned = new UnitSkillProgress
            {
                skill_id = "meditation_deep_reservoir",
                is_learned = true,
                skill_level = 3,
            };
            hero.progression.SetSkillProgress(learned);
            PracticeGrowthService.BindLearnedMethod(hero.progression,
                _content.Skills[new StringName("meditation_deep_reservoir")]);
            hero.progression.PracticeState.ComprehendedAffixIds.Add("af_gentle_slope");
            hero.progression.PracticeState.ComprehendedAffixIds.Add("af_mind_reserve");

            RuntimeCommandResult configured = fixture.Runtime.CommandConfigurePracticeSlotTyped(
                SettlementId, "hero", "meditation_deep_reservoir", 1, "af_gentle_slope");
            _test.True(configured.Ok, $"A comprehended same-track affix can be configured at the open settlement: {configured.Message}");
            PracticeMethodState method = hero.progression.PracticeState.MethodStates["meditation_deep_reservoir"];
            _test.Eq(method.GetCustomSlotAffix(1), (StringName)"af_gentle_slope",
                "The configured override is stored in that method's independent slot state.");

            string before = RuntimeState(fixture.Runtime);
            fixture.Session.fail_payload_write = true;
            RuntimeCommandResult failed = fixture.Runtime.CommandConfigurePracticeSlotTyped(
                SettlementId, "hero", "meditation_deep_reservoir", 1, "af_mind_reserve");
            _test.False(failed.Ok, "A slot change cannot report success when persistence fails.");
            _test.Eq(failed.Code, RuntimeCommandCode.PersistenceFailure,
                "Slot persistence failure remains a typed persistence error.");
            _test.Eq(RuntimeState(fixture.Runtime), before,
                "Slot persistence failure restores the complete party and world owner graph.");
        }
        finally
        {
            fixture.Session.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestMethodSwitchTransactionAndGate()
    {
        Fixture fixture = await CreateFixture();
        try
        {
            PartyMemberState hero = fixture.Runtime.GetPartyState().GetMemberState("hero");
            hero.progression.SetSkillProgress(new UnitSkillProgress
            {
                skill_id = "meditation_deep_reservoir",
                is_learned = true,
                skill_level = 3,
            });
            PracticeGrowthService.BindLearnedMethod(
                hero.progression,
                _content.Skills[new StringName("meditation_deep_reservoir")]
            );
            _test.Eq(hero.progression.PracticeState.Mp.ActiveMethodId,
                (StringName)"basic_meditation", "The fixture starts on its original meditation method.");
            int threshold = fixture.Runtime._character_management.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp).Threshold;
            int focusAvailableAt = hero.progression.PracticeState.NextFocusStep;

            string beforeGate = RuntimeState(fixture.Runtime);
            RuntimeCommandResult remote = fixture.Runtime.CommandSwitchPracticeMethodTyped(
                "other_village", "hero", PracticeGrowthResource.Mp, "meditation_deep_reservoir");
            _test.False(remote.Ok, "A method switch is rejected outside the explicitly opened settlement.");
            _test.Eq(RuntimeState(fixture.Runtime), beforeGate,
                "A settlement-gate rejection does not mutate the runtime graph.");

            RuntimeCommandResult switched = fixture.Runtime.CommandSwitchPracticeMethodTyped(
                SettlementId, "hero", PracticeGrowthResource.Mp, "meditation_deep_reservoir");
            _test.True(switched.Ok, $"A learned same-track method switches at the open settlement: {switched.Message}");
            hero = fixture.Runtime.GetPartyState().GetMemberState("hero");
            _test.Eq(hero.progression.PracticeState.Mp.ActiveMethodId,
                (StringName)"meditation_deep_reservoir", "The selected method becomes the active MP practice owner.");
            _test.Eq(hero.progression.PracticeState.Mp.AttunementRemainingSteps, 3,
                "A human character attunes to the new method in three steps.");
            _test.Eq(hero.progression.PracticeState.NextFocusStep, focusAvailableAt,
                "Switching preserves the shared focus cooldown.");
            _test.Eq(fixture.Runtime._character_management.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp).Threshold,
                threshold, "Changing the main method preserves the permanent horizon.");

            string beforeFailure = RuntimeState(fixture.Runtime);
            fixture.Session.fail_payload_write = true;
            RuntimeCommandResult failed = fixture.Runtime.CommandSwitchPracticeMethodTyped(
                SettlementId, "hero", PracticeGrowthResource.Mp, "basic_meditation");
            _test.False(failed.Ok, "A method switch cannot report success when persistence fails.");
            _test.Eq(failed.Code, RuntimeCommandCode.PersistenceFailure,
                "Method-switch persistence failure remains a typed persistence error.");
            _test.Eq(RuntimeState(fixture.Runtime), beforeFailure,
                "Method-switch persistence failure restores the complete party and world owner graph.");
        }
        finally
        {
            fixture.Session.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestInnUsesPostTimeEffectivePools()
    {
        Fixture fixture = await CreateFixture();
        try
        {
            var runtime = fixture.Runtime;
            PartyMemberState hero = runtime.GetPartyState().GetMemberState("hero");
            PartyMemberState ally = runtime.GetPartyState().GetMemberState("ally");
            runtime.GetPartyState().active_member_ids.Remove("ally");
            runtime.GetPartyState().reserve_member_ids.Add("ally");
            hero.progression.PracticeState.PostBattleWeaknessSteps = 8;
            ally.progression.PracticeState.PostBattleWeaknessSteps = 8;
            hero.progression.PracticeState.Mp.AttunementRemainingSteps = 7;
            ally.progression.PracticeState.Mp.AttunementRemainingSteps = 7;
            hero.progression.SetSkillProgress(new UnitSkillProgress { skill_id = "mage_chain_contingency", is_learned = true, skill_level = 5 });
            hero.progression.SetSkillProgress(new UnitSkillProgress { skill_id = "mage_mirror_image", is_learned = true, skill_level = 2 });
            var setup = ContingencyContentRules.BuildSetupStateFromTemplate(_content.ContingencyTemplates["hp_mirror_self"],
                5, new Dictionary<StringName, int> { ["mage_mirror_image"] = 2 });
            setup = setup.WithChargeState(true, 6,
                new[] { ContingencyMaterialCostState.Create("special_contingency_gem", 1) });
            hero = hero.WithContingencySetupsForMutation(new[] { setup });
            hero.SetVitals(1, 0, 0);
            runtime.GetPartyState().SetMemberState(hero);
            AttributeSnapshot initial = runtime._character_management.GetMemberAttributeSnapshot("hero");
            _test.True(initial.GetValue(AttributeService.MP_MAX) < initial.GetValue(AttributeService.MP_MAX_UNRESERVED),
                "Inn sample actually reserves part of its raw MP pool.");
            PracticeTrackSnapshot practice = runtime._character_management.GetPracticeSnapshot("hero", PracticeGrowthResource.Mp);
            var mpState = hero.progression.PracticeState.Mp;
            mpState.PricingThreshold = practice.Threshold;
            mpState.WorkStepRemainder = 0;
            mpState.InvestedWork = PracticeGrowthRules.Price(practice.Capacity, practice.Threshold)
                - practice.WorkFine * 5 / WorldTimeSystem.StepsPerDay;
            int gold = runtime.GetPartyState().GetGold();
            RuntimeCommandResult result = runtime.CommandExecuteSettlementActionTyped(new SettlementActionRequest(
                SettlementId, "service:rest_full", "service:rest_full", "hero", 0, SettlementSubmissionSource.Settlement));
            _test.True(result.Ok, $"Formal inn service succeeds: {result.Message}");
            _test.Eq(runtime.GetWorldStep(), 5, "Inn advances five steps before its resource restoration.");
            _test.Eq(runtime.GetPartyState().GetGold(), gold - 50, "Inn still costs fifty gold.");
            hero = runtime.GetPartyState().GetMemberState("hero");
            AttributeSnapshot after = runtime._character_management.GetMemberAttributeSnapshot("hero");
            _test.Eq(after.GetValue(AttributeService.MP_MAX), initial.GetValue(AttributeService.MP_MAX) + 1,
                "The fifth inn step actually earns one new point, making restore-before-time observably wrong.");
            _test.Eq(hero.current_hp, after.GetValue(AttributeService.HP_MAX), "Inn restores post-time effective HP.");
            _test.Eq(hero.current_mp, after.GetValue(AttributeService.MP_MAX), "Inn respects reserved MP capacity.");
            _test.Eq(hero.current_aura, after.GetValue(AttributeService.AURA_MAX), "Inn restores the actual aura pool.");
            _test.Eq(hero.progression.PracticeState.Mp.LastSettledWorldStep, 5,
                "Inn time uses the canonical daily practice progression before restoration.");
            _test.Eq(hero.progression.PracticeState.PostBattleWeaknessSteps, 0,
                "Inn preparation clears post-battle weakness for a living active member.");
            _test.Eq(hero.progression.PracticeState.Mp.AttunementRemainingSteps, 0,
                "Inn preparation clears practice attunement for a living active member.");
            ally = runtime.GetPartyState().GetMemberState("ally");
            _test.Eq(ally.progression.PracticeState.PostBattleWeaknessSteps, 0,
                "Inn preparation clears post-battle weakness for a living reserve member.");
            _test.Eq(ally.progression.PracticeState.Mp.AttunementRemainingSteps, 0,
                "Inn preparation clears practice attunement for a living reserve member.");
        }
        finally { await DisposeFixture(fixture); }
    }

    private async Task<Fixture> CreateFixture()
    {
        var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(TempTestName, out string directory);
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        try
        {
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.Name = "SettlementPracticeSession";
            Root.AddChild(session);
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            var party = new PartyState { leader_member_id = "hero", main_character_member_id = "hero",
                active_member_ids = new StringNameList { "hero", "ally" }, gold = 200 };
            foreach (string id in new[] { "hero", "ally" })
            {
                using var payload = new GDictionary
                {
                    ["display_name"] = id, ["race_id"] = "human", ["subrace_id"] = "common_human",
                    ["origin_id"] = "human_freeman", ["versatility_pick"] = "strength",
                    ["age_years"] = 18, ["biological_age_years"] = 18,
                    ["astral_memory_years"] = 0, ["birth_at_world_step"] = 0,
                    ["age_profile_id"] = "human_age_profile", ["natural_age_stage_id"] = "young_adult",
                    ["effective_age_stage_id"] = "young_adult", ["effective_age_stage_source_type"] = "",
                    ["effective_age_stage_source_id"] = "", ["strength"] = 10, ["agility"] = 10,
                    ["constitution"] = 10, ["perception"] = 10, ["intelligence"] = 10, ["willpower"] = 10,
                    ["action_threshold"] = 30, ["reroll_count"] = 0,
                };
                var member = CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(id,
                    payload, _content.IdentityCatalog);
                if (member == null) throw new InvalidOperationException("Practice fixture could not create its human member.");
                party.SetMemberState(member);
            }
            using GDictionary world = BuildWorld();
            session.ConfigureRuntimeWorldForTests("practice-test", "test", world, party,
                "runtime_test", "Practice test", new Vector2I(8, 8), TestWorldGenerationDefinitionFactory.Load("test"));
            runtime = new GameRuntimeFacade { _generation_definition = session._generation_definition };
            runtime.SetupForTestFixture(gameSession: session, partyState: party, playerCoord: Vector2I.Zero,
                selectedCoord: Vector2I.Zero, playerFactionId: "player", activeModalKind: RuntimeModalKind.Settlement);
            runtime.SetActiveSettlementId(SettlementId);
            runtime._world_map_data_context.BindRootWorldData(world);
            GameContentCatalog catalog = session.GetContentCatalogTyped();
            // Match the real world-time composition and the established settlement rollback fixture:
            // starting-area rules require the challenge projection even when this test has no anchors.
            runtime._world_map_data_context.ConfigureEncounterChallenges(new EncounterChallengeCatalog(
                catalog.GetBattleEncounterDefinitions(), catalog.GetEncounterRosterDefinitions(),
                catalog.GetEnemyTemplateDefinitions()));
            foreach (WildEncounterRosterDefinition roster in catalog.GetEncounterRosterDefinitions().Values)
                runtime.SetWildEncounterRosterDefinitionForTests(roster);
            foreach (BattleEncounterDefinition encounter in catalog.GetBattleEncounterDefinitions().Values)
                runtime.SetBattleEncounterDefinitionForTests(encounter);
            runtime._world_map_data_context.SyncActiveWorldContext(session._generation_definition,
                runtime._grid_system, Vector2I.Zero, Vector2I.Zero);
            runtime._fog_system.Setup(new Vector2I(8, 8));
            runtime._fog_system.RebuildVisibilityForFaction("player",
                new[] { new VisionSourceData("practice-test", Vector2I.Zero, 8, "player") });
            runtime._character_management.setup(party, _content.Skills, _content.Professions, _content.Achievements,
                _content.Items, _content.Quests, true, _content.Traits, session.AllocateEquipmentInstanceId,
                _content.IdentityCatalog, _content.GearSets);
            runtime._character_management.ConfigurePractice(_content.Practice);
            if (!runtime._character_management.LearnSkillTyped("hero", "basic_meditation")
                || !runtime._character_management.LearnSkillTyped("hero", "basic_cultivation"))
                throw new InvalidOperationException("Formal basic-method learning failed in practice fixture.");
            party.GetMemberState("hero").SetCurrentMp(0);
            party.GetMemberState("hero").SetCurrentAura(0);
            runtime._party_warehouse_service.Setup(party, _content.Items, session.AllocateEquipmentInstanceId);
            runtime._party_item_use_service.Setup(party, _content.Items, _content.Skills,
                runtime._party_warehouse_service, runtime._character_management);
            runtime._party_equipment_service.Setup(party, _content.Items,
                runtime._party_warehouse_service, session.AllocateEquipmentInstanceId);
            runtime._settlement_command_handler.SetupRuntime(runtime);
            runtime._warehouse_handler.Setup(runtime);
            runtime._quest_command_handler.Setup(runtime);
            runtime._reward_flow_handler.Setup(runtime);
            _test.Eq(runtime.FlushCanonicalRuntimeState("practice_fixture_baseline"), (int)Error.Ok,
                "Fixture baseline materializes and saves the formal fog/party/world owners before rejection snapshots.");
            return new(runtime, session, directory);
        }
        catch
        {
            await DisposeFixtureParts(runtime, session, directory, verifyClear: false);
            throw;
        }
    }

    private Task DisposeFixture(Fixture fixture) =>
        DisposeFixtureParts(fixture.Runtime, fixture.Session, fixture.Directory, verifyClear: true);

    private void ConfigurePracticeDetailsPresentationFixture(GameRuntimeFacade runtime)
    {
        PartyMemberState hero = runtime.GetPartyState().GetMemberState("hero");
        hero.progression.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = "meditation_deep_reservoir",
            is_learned = true,
            skill_level = 3,
        });
        PracticeGrowthService.BindLearnedMethod(
            hero.progression,
            _content.Skills[new StringName("meditation_deep_reservoir")]
        );
        hero.progression.PracticeState.Mp.ActiveMethodId = "meditation_deep_reservoir";
        hero.progression.PracticeState.Mp.AttunementRemainingSteps = 2;
        hero.progression.PracticeState.PostBattleWeaknessSteps = 2;
        hero.progression.PracticeState.ComprehendedAffixIds.Add("af_gentle_slope");
        hero.progression.PracticeState.ComprehendedAffixIds.Add("af_mind_reserve");
        hero.progression.PracticeState.MethodStates["meditation_deep_reservoir"]
            .SetCustomSlotAffix(1, "af_gentle_slope");
    }

    private async Task DisposeFixtureParts(GameRuntimeFacade runtime, GameSession session,
        string directory, bool verifyClear)
    {
        try
        {
            try { runtime?.Dispose(); }
            finally
            {
                if (session != null)
                {
                    session.fail_payload_write = false;
                    try
                    {
                        int error = session.ClearPersistedGame();
                        if (verifyClear) _test.Eq(error, (int)Error.Ok, "Isolated fixture save clears cleanly.");
                    }
                    finally
                    {
                        if (session.IsInsideTree())
                        {
                            session.QueueFree();
                            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
                        }
                        else session.Dispose();
                    }
                }
            }
        }
        finally { GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempTestName, directory); }
    }

    private async Task CaptureNativePracticeViews(SettlementWindow settlement,
        PartyManagementViewData view)
    {
        string requested = OS.GetEnvironment("MAGIC_PRACTICE_CAPTURE_DIR");
        bool nativeCapture = DisplayServer.GetName() != "headless" && !string.IsNullOrWhiteSpace(requested);
        string directory = "";
        if (nativeCapture)
        {
            if (!System.IO.Path.IsPathRooted(requested))
                throw new InvalidOperationException("Practice captures require an explicit absolute temporary directory.");
            directory = System.IO.Path.GetFullPath(requested);
            string temp = System.IO.Path.GetFullPath(System.IO.Path.GetTempPath())
                .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
                + System.IO.Path.DirectorySeparatorChar;
            if (!directory.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Practice captures must stay inside the system temporary directory.");
            System.IO.Directory.CreateDirectory(directory);
            Root.Size = new Vector2I(1440, 900);
            Root.ContentScaleSize = new Vector2I(1440, 900);
            await Frames(2);

            var servicesScroll = settlement.services_container.GetParent<ScrollContainer>();
            Button meditationButton = PracticeButton(settlement, "冥想潜修");
            Button auraButton = PracticeButton(settlement, "斗气潜修");
            servicesScroll.ScrollVertical = (int)Math.Max(0, meditationButton.Position.Y);
            await Frames(2);
            await SaveNativeViewport(settlement.GetViewport(), directory, "settlement-practice-1440x900.png");
            float buttonSpan = auraButton.Position.Y + auraButton.Size.Y - meditationButton.Position.Y;
            GD.Print($"[practice-capture] settlement service viewport={servicesScroll.Size.Y} two-button-span={buttonSpan}");
            if (buttonSpan > servicesScroll.Size.Y)
            {
                // Preserve the real production layout; use another actual scroll position if both rows do not fit.
                servicesScroll.EnsureControlVisible(auraButton);
                await Frames(2);
                await SaveNativeViewport(settlement.GetViewport(), directory, "settlement-practice-aura-1440x900.png");
            }
        }
        else if (DisplayServer.GetName() == "headless")
            GD.Print("[practice-capture] screenshot skipped: headless renderer.");

        PartyManagementWindow partyWindow = null;
        settlement.Visible = false;
        try
        {
            partyWindow = GD.Load<PackedScene>("res://scenes/ui/party_management_window.tscn")
                .Instantiate<PartyManagementWindow>();
            Root.AddChild(partyWindow);
            await Frames(2);
            partyWindow.SetItemDefs(_content.Items);
            partyWindow.SetAchievementDefs(_content.Achievements);
            partyWindow.SetSkillDefinitions(_content.Skills);
            partyWindow.SetProfessionDefs(_content.Professions);
            partyWindow.SetTraitDefs(_content.Traits);
            partyWindow.SetIdentityCatalog(_content.IdentityCatalog);
            partyWindow.SetStartingBoonDefinitions(_content.StartingBoons);
            partyWindow.ShowParty(view);
            partyWindow.SelectMember("hero");
            var tabs = partyWindow.GetNode<TabContainer>("%DetailsTabs");
            tabs.CurrentTab = 1;
            await Frames(2);
            string details = partyWindow.attributes_label.Text;
            _test.True(details.Contains("修炼（六维容器与拓印词条）："),
                "Production party details include the practice section heading.");
            _test.True(details.Contains("同轨已学 2 门"),
                "Production party details render the typed same-track learned-method count.");
            _test.True(details.Contains("自由槽2") && details.Contains("调息暂挂"),
                "Production party details distinguish an imprinted free slot suspended by attunement.");
            _test.True(details.Contains("残烛温养期") && details.Contains("剩余 2 世界步"),
                "Production party details render the typed post-battle weakness countdown.");

            if (nativeCapture)
            {
                // Target the practice heading, rather than the bottom's unrelated fate block.
                if (tabs.GetTabControl(1) is ScrollContainer scroll)
                    ScrollToParagraph(scroll, partyWindow.attributes_label, "修炼（六维容器与拓印词条）：");
                await Frames(2);
                await SaveNativeViewport(partyWindow.GetViewport(), directory, "party-practice-1440x900.png");
            }
        }
        finally
        {
            if (partyWindow != null) { partyWindow.QueueFree(); await Frames(2); }
            settlement.Visible = true;
            await Frames(2);
        }
    }

    private async Task SaveNativeViewport(Viewport viewport, string directory, string fileName)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = viewport.GetTexture().GetImage();
        _test.Eq(image.GetSize(), new Vector2I(1440, 900), "Practice capture retains its requested native viewport size.");
        _test.Eq(image.SavePng(System.IO.Path.Combine(directory, fileName)), Error.Ok,
            "Explicitly requested temporary practice capture saves successfully.");
    }

    private static void ScrollToParagraph(ScrollContainer scroll, RichTextLabel label, string marker)
    {
        int index = label.Text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) throw new InvalidOperationException($"Missing native capture paragraph: {marker}");
        int paragraph = label.Text.Take(index).Count(character => character == '\n');
        scroll.ScrollVertical = (int)Math.Max(0, label.Position.Y + label.GetParagraphOffset(paragraph) - 8);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static GDictionary BuildWorld() => new()
    {
        ["map_seed"] = 1, ["world_step"] = 0, ["next_equipment_instance_serial"] = 1,
        ["active_submap_id"] = "", ["submap_return_stack"] = new GArray(),
        ["settlements"] = new GArray { BuildSettlement(SettlementId, Vector2I.Zero),
            BuildSettlement("other_village", new Vector2I(2, 0)) },
        ["world_events"] = new GArray(), ["encounter_anchors"] = new GArray(), ["resource_nodes"] = new GArray(),
        ["mounted_submaps"] = new GDictionary(), ["world_npcs"] = new GArray(),
        ["player_start_coord"] = Vector2I.Zero, ["player_start_settlement_id"] = SettlementId,
        ["player_start_settlement_name"] = "修炼村",
        ["fog_states"] = new GDictionary { ["version"] = WorldMapFogSystem.PersistentStateVersion, ["factions"] = new GDictionary() },
    };

    private static GDictionary BuildSettlement(string id, Vector2I origin) => new()
    {
        ["entity_id"] = $"settlement_{id}", ["template_id"] = "template_practice",
        ["settlement_id"] = id, ["display_name"] = "修炼村", ["tier"] = 1,
        ["tier_name"] = "村镇", ["faction_id"] = "neutral", ["country_id"] = "",
        ["origin"] = origin, ["footprint_size"] = Vector2I.One,
        ["facilities"] = new GArray(), ["service_npcs"] = new GArray(), ["is_player_start"] = origin == Vector2I.Zero,
        ["available_services"] = new GArray { new GDictionary { ["action_id"] = "service:rest_full",
            ["facility_name"] = "旅店", ["npc_name"] = "店主", ["service_type"] = "整备", ["interaction_script_id"] = "service_rest_full" } },
        ["settlement_state"] = new GDictionary { ["visited"] = true, ["reputation"] = 0,
            ["active_conditions"] = new GArray(), ["cooldowns"] = new GDictionary(), ["shop_states"] = new GDictionary() },
    };

    private static Button PracticeButton(SettlementWindow window, string label) =>
        window.services_container.GetChildren().OfType<Button>().Single(b => b.Text.Contains(label));

    private static int MemberIndex(SettlementWindow window, StringName memberId)
    {
        for (int i = 0; i < window.member_selector.ItemCount; i++)
            if (UiOptionButtonUtils.GetIdAt(window.member_selector, i) == memberId) return i;
        return -1;
    }

    private static string RuntimeState(GameRuntimeFacade runtime) => Canonical(new Dictionary<string, object>
    {
        ["party"] = runtime.GetPartyState().BuildSaveSnapshotPlain(),
        ["world"] = runtime._world_map_data_context.GetRootWorldDataSnapshotPlain(),
        ["player_coord"] = runtime.GetPlayerCoord(),
    });

    private string DiskPayload(GameSession session)
    {
        int error = session.ReadSavePayload(session.GetActiveSavePath(), out Dictionary<string, object> payload, false);
        _test.Eq(error, (int)Error.Ok, "Full committed payload is readable.");
        return Canonical(payload);
    }

    private static string Canonical(object value) => JsonSerializer.Serialize(Normalize(value));
    private static object Normalize(object value)
    {
        if (value is IReadOnlyDictionary<string, object> map)
        {
            var result = new SortedDictionary<string, object>(StringComparer.Ordinal);
            foreach (var entry in map) result.Add(entry.Key, Normalize(entry.Value));
            return result;
        }
        if (value is Vector2I coord) return new[] { coord.X, coord.Y };
        if (value is StringName name) return name.ToString();
        if (value is IEnumerable list && value is not string)
        {
            var result = new List<object>(); foreach (object entry in list) result.Add(Normalize(entry)); return result;
        }
        return value;
    }

    private sealed record Fixture(GameRuntimeFacade Runtime, GameSession Session, string Directory);
}
