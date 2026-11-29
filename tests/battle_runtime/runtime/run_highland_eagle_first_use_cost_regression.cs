using System;
using System.Linq;
using Godot;

public partial class run_highland_eagle_first_use_cost_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        var characters = new CharacterManagementModule();
        try
        {
            var snapshot = GameSessionTestFactory.GetProcessSnapshot();
            const string skillId = "equipment_highland_eagle_ascent";
            const string itemId = "armor_highland_eagle_feet";
            const string instanceId = "first_use_cost_boots";
            var grant = snapshot.EquipmentAbilityBindings["highland_eagle_feet"].GrantedActions.Single();
            _test.Eq(grant.FirstUseApDiscount, 1, "Production import projects the first-use discount.");
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "eagle", display_name = "Eagle",
                progression = new UnitProgress { unit_id = "eagle", character_level = 12 }, equipment_state = new EquipmentState() };
            var item = snapshot.Items[itemId];
            member.equipment_state.SetEquippedEntry("feet", itemId, item.GetEquipmentSlotIdsTyped(),
                EquipmentInstanceState.CreateInstance(itemId, instanceId));
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            characters.setup(party, snapshot.Skills, snapshot.Professions, snapshot.Achievements, snapshot.Items,
                snapshot.Quests, snapshot.Traits, null, new ProgressionIdentityCatalogData(), snapshot.GearSets);
            runtime = new BattleRuntimeModule();
            runtime.setup(characters, snapshot.Skills, item_defs: snapshot.Items, trait_defs: snapshot.Traits,
                equipment_ability_bindings: snapshot.EquipmentAbilityBindings);
            var actor = runtime._unit_factory.BuildAllyUnits(party, null).Single();
            actor.SetAnchorCoord(new(2, 2)); actor.faction_id = "player"; actor.control_mode = "manual";
            var enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(9, 7), currentHp: 100);
            state = BattleTestFixture.BuildFlatState("eagle_first_use_cost", new(12, 10));
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { enemy });
            runtime.SetupStateForTests(state);
            state.PhaseKind = BattlePhaseKind.UnitActing; state.active_unit_id = actor.unit_id;
            actor.SetCurrentAp(2); actor.SetCurrentStamina(100);
            var service = new BattleSkillAvailabilityService(snapshot.Skills, snapshot.EquipmentAbilityBindings, snapshot.Items);
            BattleAvailableSkillEntry Entry() => service.BuildView(new BattleSkillAvailabilityQuery { User = actor,
                IncludeKnownSkills = false, IncludeEquipmentSkills = true, Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                BattleState = state, WorldStep = 0 }).SkillEntries.Single(e => e.EntryRef.SkillId == skillId);
            BattleCommand Command(Vector2I destination) => new() { CommandKind = BattleCommandKind.Skill,
                unit_id = actor.unit_id, skill_id = skillId, skill_entry_id = Entry().EntryRef.SkillEntryId, target_coord = destination };
            var owner = EquipmentAbilityUsageRuntime.ResolveOwner(actor, Entry());
            var usageId = EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(Entry());
            int Used() => state.GetEquipmentPeriodUses(owner, usageId);
            int Cost() => runtime._get_effective_skill_resource_costs(actor, snapshot.Skills[skillId]).ApCost;
            BattleEquipmentAbilitySourceState Source(string id) => new() { SourceEquipmentInstanceId = id,
                EffectiveInstanceKey = id, EquipmentDefId = itemId,
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new System.Collections.Generic.List<StringName> { "highland_eagle_feet" } };
            EnemyAiBrainDefinition planBrain = TestEnemyDefinitionFactory.Brain(
                "first_use_plan_brain",
                "engage",
                new WaitActionDefinition(
                    "first_use_wait",
                    "",
                    BattleAiActionIntent.Wait,
                    0,
                    0
                )
            );
            using var actionPlan = new BattleAiRuntimeActionPlan();
            actionPlan.SetSource(
                actor,
                planBrain,
                runtime._skillCatalog,
                runtime.GetSkillDefinitionIndexTyped(),
                runtime.GetEquipmentAbilityBindingIndexTyped(),
                runtime.GetItemDefIndexTyped(),
                state,
                0
            );
            _test.False(
                actionPlan.IsStaleFor(
                    actor,
                    planBrain,
                    runtime._skillCatalog,
                    runtime.GetSkillDefinitionIndexTyped(),
                    runtime.GetEquipmentAbilityBindingIndexTyped(),
                    runtime.GetItemDefIndexTyped(),
                    state,
                    0
                ),
                "The initial first-use quote does not stale the equipment action-plan shape."
            );

            _test.Eq(Cost(), 0, "First quote uses the real unused instance ledger.");
            _test.True(runtime.PreviewCommand(Command(new(4, 2))).allowed, "The first legal jump previews successfully.");
            _test.Eq(Used(), 0, "Preview does not consume the first use.");
            using (runtime.IssueCommand(Command(new(11, 9)))) { }
            _test.Eq(Used(), 0, "An invalid jump does not consume its usage or discount.");
            using (runtime.IssueCommand(Command(actor.GetAnchorCoord()))) { }
            _test.Eq(Used(), 0, "A command that does not relocate the wearer cannot consume the use.");
            _test.Eq(Cost(), 0, "A failed jump keeps the first-use quote.");
            int apBefore = actor.GetCurrentAp();
            using (runtime.IssueCommand(Command(new(4, 2)))) { }
            _test.Eq(actor.GetAnchorCoord(), new Vector2I(4, 2), "The first production command actually moves the wearer.");
            _test.Eq(actor.GetCurrentAp(), apBefore, "The first successful jump costs zero AP.");
            _test.Eq(Used(), 1, "The successful jump records one use against the equipment instance.");
            _test.False(
                actionPlan.IsStaleFor(
                    actor,
                    planBrain,
                    runtime._skillCatalog,
                    runtime.GetSkillDefinitionIndexTyped(),
                    runtime.GetEquipmentAbilityBindingIndexTyped(),
                    runtime.GetItemDefIndexTyped(),
                    state,
                    0
                ),
                "Spending the first-use discount changes cost, not the action-plan entry signature."
            );
            enemy.ReplaceEquipmentAbilityProjectionTyped(new[] { Source(instanceId) }, null);
            _test.Eq(runtime._get_effective_skill_resource_costs(enemy, snapshot.Skills[skillId]).ApCost, 1,
                "Transferring the same spent instance cannot renew its first-use discount.");
            enemy.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
            actor.SetCooldownTyped(skillId, 0); actor.SetCurrentAp(2); actor.SetCurrentStamina(100);
            int instanceCooldown = EquipmentAbilityUsageRuntime.GetPerBattleCooldownRemainingTu(actor, Entry(), state);
            _test.Eq(instanceCooldown, 40, "The committed instance retains the published forty-TU cooldown.");
            _test.False(Entry().IsSelectable, "Clearing the unit cooldown cannot bypass the instance cooldown.");
            state.timeline.current_tu += instanceCooldown;
            _test.Eq(EquipmentAbilityUsageRuntime.GetPerBattleCooldownRemainingTu(actor, Entry(), state), 0,
                "The instance cooldown expires at its formal timeline deadline.");
            _test.Eq(Entry().DisabledReason, EquipmentAbilityUsageRuntime.PerActionTurnUseExhaustedReason,
                "Passing the cooldown deadline does not renew the same activation's granted action.");
            runtime.OnEquipmentActivationEnded(actor);
            actor.ResetPerTurnCharges();
            actor.ResetTurnStateForTurnStartTyped();
            state.PhaseKind = BattlePhaseKind.UnitActing; state.active_unit_id = actor.unit_id;
            runtime.OnEquipmentActivationStarted(actor);
            runtime.OnEquipmentActivationAccepted(actor);
            var secondEntry = Entry();
            _test.True(secondEntry.IsSelectable, "The second use becomes selectable in a new activation after the cooldown deadline. "
                + $"disabled={secondEntry.DisabledReason}; tu={state.timeline.current_tu}; "
                + $"instance_cooldown={EquipmentAbilityUsageRuntime.GetPerBattleCooldownRemainingTu(actor, secondEntry, state)}; "
                + $"unit_cooldown={actor.GetCooldownTyped(skillId)}; uses={Used()}");
            _test.Eq(Cost(), 1, "The second quote uses the normal one AP cost.");
            using (runtime.IssueCommand(Command(new(6, 2)))) { }
            _test.Eq(actor.GetAnchorCoord(), new Vector2I(6, 2), "The second command also moves the wearer.");
            _test.Eq(actor.GetCurrentAp(), 1, "The second successful jump spends one AP.");
            _test.Eq(Used(), 2, "The second successful jump spends the final use.");
            actor.SetCooldownTyped(skillId, 0);
            actor.ReplaceEquipmentAbilityProjectionTyped(new[] { Source(instanceId), Source("unused_second_boots") }, null);
            _test.Eq(Cost(), 1, "An unused second instance cannot lend its discount to an ambiguous skill entry.");
            actor.ReplaceEquipmentAbilityProjectionTyped(new[] { Source(instanceId) }, null);
            _test.Eq(Cost(), 1, "Rebinding the spent instance does not renew its first-use discount.");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); characters.Dispose(); }
        RequestTestExit(_test.Finish("Highland eagle first-use AP discount regression"));
    }
}
