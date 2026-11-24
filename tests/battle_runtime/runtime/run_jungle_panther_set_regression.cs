using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_jungle_panther_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "jungle_panther_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(content.GearSets.TryGetValue(SetId, out GearSetDefinition set),
                "production snapshot should contain the Jungle Panther set");
            if (set != null)
            {
                TestProductionMembersAndThresholds(content, set);
                TestProductionHandsAndEnvironmentalBonuses(content);
                TestSingleItemActions(content);
                TestSummonLifecycle(content);
                TestMovementAndSideStep(content);
                TestFormAndFollowup(content);
            }
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Jungle Panther production set regression"));
        }
    }

    private void TestProductionHandsAndEnvironmentalBonuses(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        var claws = fixture.Actor.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(claws.ProfileKind, new StringName("unarmed"), "empty main hand should remain an unarmed profile");
        _test.Eq(claws.OneHandedDice.DiceCount, 1, "production hands should provide one claw die");
        _test.Eq(claws.OneHandedDice.DiceSides, 8, "production hands should replace unarmed dice with D8");
        _test.Eq(claws.PhysicalDamageTag, new StringName("physical_slash"), "unarmed claws should deal slash damage");

        var sword = content.Items[new StringName("bronze_sword")];
        var equipment = fixture.Actor.GetEquipmentView().DuplicateState();
        StringName swordSlot = sword.GetEquipmentSlotIdsTyped()[0];
        _test.True(equipment.SetEquippedEntry(swordSlot, "bronze_sword", sword.GetFinalOccupiedSlotIdsTyped(swordSlot),
            EquipmentInstanceState.CreateInstance("bronze_sword", "panther_test_sword")), "fixture should equip a production sword");
        fixture.Actor.SetEquipmentView(equipment);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        var withHands = fixture.Actor.GetWeaponProjectionReadViewTyped().Values;
        int swordCount = withHands.OneHandedDice.DiceCount;
        int swordSides = withHands.OneHandedDice.DiceSides;
        StringName swordTag = withHands.PhysicalDamageTag;
        _test.Eq(withHands.ProfileKind, new StringName("equipped"), "production sword should remain an equipped weapon");
        equipment.ClearSlot("hands");
        fixture.Actor.SetEquipmentView(equipment);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        var withoutHands = fixture.Actor.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(withoutHands.OneHandedDice.DiceCount, swordCount, "claw hands must not change equipped weapon dice count");
        _test.Eq(withoutHands.OneHandedDice.DiceSides, swordSides, "claw hands must not change equipped weapon dice sides");
        _test.Eq(withoutHands.PhysicalDamageTag, swordTag, "claw hands must not replace an equipped weapon's damage tag");

        var grid = fixture.Runtime.GetGridService();
        var cell = fixture.State.GetCell(fixture.Actor.GetAnchorCoord());
        EquipmentAbilityBindingDefinition[] Bindings() => fixture.Runtime.GetEquipmentAbilityRuntimeService()
            .CollectActiveBindings(fixture.Actor).Select(value => value.Binding).ToArray();
        cell.SetBaseTerrain("land");
        _test.Eq(BattleEquipmentEnvironmentalModifierResolver.ResolveArmorClassBonus(fixture.State, grid, fixture.Actor, Bindings()), 1,
            "on ordinary ground the ring's camouflage group should contribute AC 1");
        _test.Eq(BattleEquipmentEnvironmentalModifierResolver.ResolveAttackRollBonus(fixture.State, grid, fixture.Actor, Bindings()), 0,
            "forest attack bonus must not apply on ordinary ground");
        cell.SetBaseTerrain("forest");
        _test.Eq(BattleEquipmentEnvironmentalModifierResolver.ResolveArmorClassBonus(fixture.State, grid, fixture.Actor, Bindings()), 3,
            "forest camouflage candidates should share a group and take the highest AC 3");
        _test.Eq(BattleEquipmentEnvironmentalModifierResolver.ResolveAttackRollBonus(fixture.State, grid, fixture.Actor, Bindings()), 1,
            "forest should activate the ring's conditional attack bonus");
        equipment.ClearSlot("ring_1");
        fixture.Actor.SetEquipmentView(equipment);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        _test.Eq(BattleEquipmentEnvironmentalModifierResolver.ResolveAttackRollBonus(fixture.State, grid, fixture.Actor, Bindings()), 0,
            "removing the ring must remove its forest attack bonus");
    }
    private void TestSingleItemActions(ContentSnapshot content)
    {
        using (var fixture = new CombatFixture(content))
        {
            fixture.Move(new(3, 2));
            _test.Eq(fixture.Actor.MovementAttackState.Steps, 2, "claw scenario should start with a prepared pounce");
            var entry = fixture.Entry("equipment_panther_claw");
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Enemy, entry,
                "equipment_panther_claw");
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            _test.True(preview?.allowed == true, $"claw should be legal: {string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}");
            if (preview?.allowed != true) return;
            int hp = fixture.Enemy.GetCurrentHp();
            using (fixture.Runtime.IssueCommand(command)) { }
            _test.Eq(hp - fixture.Enemy.GetCurrentHp(), 6,
                "fixed maximum-roll claw should deal only 1D6, without weapon dice or prepared pounce");
            _test.False(fixture.Actor.MovementAttackState.IsConsumed("panther_pounce_damage"),
                "equipment claw must not consume the native-action pounce allowance");
        }

        using (var fixture = new CombatFixture(content))
        {
            fixture.Move(new(3, 2));
            fixture.Enemy.ReplaceShieldStateTyped(100, 100, 1000, "panther_tail_test_shield", fixture.Enemy.unit_id, "test");
            long activation = fixture.State.PredeterminedRolls.BeginNormalActivation(fixture.Actor.unit_id);
            var option = new BattlePredeterminedRollOption("fixed:panther_tail", "tail save", 1, true, "", true)
                { Range = 8, DurationTu = 360, RemainingUses = 1 };
            _test.True(BattlePredeterminedRollRules.TryAssign(fixture.State, fixture.Actor, fixture.Enemy,
                new(option.OptionId, PredeterminedCheckKind.SavingThrow), activation, option, "", "", "", 0, null, out _),
                "fixture should fix the tail target's next save to natural one");
            var entry = fixture.Entry("equipment_panther_tail");
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Enemy, entry,
                "equipment_panther_tail");
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            _test.True(preview?.allowed == true, $"tail should be legal: {string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}");
            if (preview?.allowed != true) return;
            int hp = fixture.Enemy.GetCurrentHp();
            using (fixture.Runtime.IssueCommand(command)) { }
            _test.Eq(fixture.Enemy.GetCurrentHp(), hp, "shield should absorb the tail's direct damage");
            _test.True(fixture.Enemy.GetShieldStateTyped().CurrentHp < 100, "tail hit should actually consume shield");
            _test.True(fixture.Enemy.HasStatusEffect("rooted"),
                "a hit followed by a failed save should apply rooted even when the shield absorbs HP damage");
            _test.False(fixture.Actor.MovementAttackState.IsConsumed("panther_pounce_damage"),
                "equipment tail must not consume the native-action pounce allowance");
        }
    }

    private void TestSummonLifecycle(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        var entry = fixture.Entry("equipment_panther_summon");
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Actor, entry,
            "equipment_panther_summon");
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview?.allowed == true, $"summon should be legal: {string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}");
        if (preview?.allowed != true) return;
        int beforeTu = fixture.State.timeline.current_tu;
        int ap = fixture.Actor.GetCurrentAp();
        using (fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(fixture.Actor.GetCurrentAp(), ap - 2, "summon should cost two AP");
        var summons = fixture.State.GetUnitsTyped().Where(unit => unit.SummonState.IsSummoned
            && unit.SummonState.SourceUnitId == fixture.Actor.unit_id
            && unit.SummonState.StateKey == "panther_spirit" && unit.IsAlive()).ToArray();
        _test.Eq(summons.Length, 1, "formal summon command should create exactly one living panther");
        if (summons.Length != 1) return;
        var panther = summons[0];
        _test.Eq(panther.GetCurrentHp(), 30, "summoned panther should have 30 HP");
        _test.Eq(panther.attribute_snapshot.GetValue("armor_class"), 14, "summoned panther should have AC 14");
        _test.Eq(panther.SummonState.ExpiresAtTu, beforeTu + 300, "summon duration should be 300 TU");
        _test.False(panther.MovementAttackState.Sources.Any(source => source.Profile.GroupId == new StringName("panther_pounce_damage")),
            "summon must not inherit the owner's set pounce or followup profiles");
        _test.False(fixture.Runtime.PreviewCommand(command).allowed, "the daily summon command may not be submitted twice");
        using (fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(fixture.State.GetUnitsTyped().Count(unit => unit.SummonState.IsSummoned
            && unit.SummonState.StateKey == "panther_spirit" && unit.IsAlive()), 1,
            "a rejected repeat must not create a second panther");
        fixture.State.phase = "timeline_running";
        fixture.State.active_unit_id = "";
        fixture.State.timeline.ready_unit_ids.Clear();
        fixture.State.timeline.tu_per_tick = 5;
        foreach (BattleUnitState unit in fixture.State.GetUnitsTyped()) unit.SetActionThresholdTyped(1_000_000);
        using (fixture.Runtime.advance(60)) { }
        _test.True(fixture.State.GetUnit(panther.unit_id)?.IsAlive() != true,
            "the normal timeline must remove the temporary panther at its 300 TU expiry");
    }
    private void TestMovementAndSideStep(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        fixture.Move(new(3, 2));
        _test.Eq(fixture.Actor.GetAnchorCoord(), new Vector2I(3, 2), "ordinary move should commit two cells");
        _test.Eq(fixture.Actor.MovementAttackState.Steps, 2, "committed ordinary steps should prepare pounce");
        var profiles = content.EquipmentAbilityBindings.Values.SelectMany(value => value.GetProfiles<EquipmentMovementAttackProfileDefinition>())
            .Where(value => value.GroupId == new StringName("panther_pounce_damage") && value.LevelDiceSteps.Count > 0)
            .ToDictionary(value => value.ReplacementPriority);
        foreach (var sample in new[] { (1, 1, 2, 3), (4, 1, 2, 3), (5, 2, 3, 4), (10, 2, 3, 4),
            (11, 2, 3, 4), (16, 2, 3, 4), (17, 3, 4, 5), (20, 3, 4, 5) })
        {
            _test.Eq(profiles[3].ResolveDiceCount(sample.Item1), sample.Item2,
                $"production three-piece definition should use the approved level {sample.Item1} tier");
            _test.Eq(profiles[9].ResolveDiceCount(sample.Item1), sample.Item3,
                $"production nine-piece definition should use the approved level {sample.Item1} tier");
            _test.Eq(profiles[10].ResolveDiceCount(sample.Item1), sample.Item4,
                $"production form definition should use the approved level {sample.Item1} tier");
            fixture.Actor.CharacterLevel = sample.Item1;
            var plan = BattleEquipmentMovementAttackRules.CapturePlan(fixture.State, fixture.Actor, true);
            _test.Eq(plan.Candidates.Count, 1, $"level {sample.Item1} should select one replacement-group winner");
            if (plan.Candidates.Count == 1)
            {
                _test.Eq(plan.Candidates[0].Source.Profile.ReplacementPriority, 9,
                    $"level {sample.Item1} should use nine-piece pounce while the form is inactive");
                _test.Eq(plan.Candidates[0].DiceCount, sample.Item3,
                    $"level {sample.Item1} runtime plan should capture the nine-piece dice");
            }
        }
        fixture.Actor.CharacterLevel = 20;
        var attack = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(fixture.Actor, fixture.Enemy);
        var context = new BattleAiContext { state = fixture.State, unit_state = fixture.Actor, grid_service = new BattleGridService() };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition>(content.Skills));
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattlePreview first = fixture.Runtime.PreviewCommand(attack);
        fixture.Runtime.PreviewCommand(attack);
        _test.True(first?.allowed == true, "prepared basic attack should be legal");
        var differences = before.CompareCurrentState(context);
        _test.Eq(differences.Count, 0, $"repeated canonical preview must not mutate battle state: {string.Join(" | ", differences)}");
        int hp = fixture.Enemy.GetCurrentHp();
        using (fixture.Runtime.IssueCommand(attack)) { }
        _test.True(fixture.Enemy.GetCurrentHp() < hp, "real basic attack should deal damage");
        _test.True(fixture.Actor.MovementAttackState.IsConsumed("panther_pounce_damage"),
            "a qualifying hit should consume the once-per-action pounce");
        _test.True(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_sidestep", out _), "melee hit should offer a side step");
        var entry = fixture.Entry("equipment_panther_sidestep");
        var invalid = fixture.Ground(entry, new(11, 9));
        _test.False(fixture.Runtime.PreviewCommand(invalid).allowed, "unreachable side-step destination should be rejected");
        _test.True(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_sidestep", out _), "invalid preview must not consume the side-step opportunity");
        int ap = fixture.Actor.GetCurrentAp();
        var valid = fixture.Ground(entry, new(3, 3));
        _test.True(fixture.Runtime.PreviewCommand(valid).allowed, "adjacent ground should allow the side step");
        using (fixture.Runtime.IssueCommand(valid)) { }
        _test.Eq(fixture.Actor.GetAnchorCoord(), new Vector2I(3, 3), "side-step command should move to the chosen cell");
        _test.Eq(fixture.Actor.GetCurrentAp(), ap, "side step should cost zero AP");
        _test.False(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_sidestep", out _), "successful side step should spend the action opportunity");
        _test.False(fixture.Runtime.PreviewCommand(valid).allowed, "replaying the stale side-step command must fail");
        _test.True(fixture.Actor.MovementAttackState.IsConsumed("panther_pounce_damage"),
            "side step must not refresh pounce during the same action");
        fixture.CycleEquipment();
        _test.True(fixture.Actor.MovementAttackState.IsConsumed("panther_pounce_damage"),
            "removing and restoring production equipment must not refresh pounce in the same action");
        _test.False(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_sidestep", out _), "removing and restoring equipment must not refund side step");
        _test.False(fixture.Runtime.PreviewCommand(valid).allowed,
            "a previously used side-step command stays invalid after equipment reprojection");
    }

    private void TestFormAndFollowup(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        fixture.Move(new(3, 2));
        int steps = fixture.Actor.MovementAttackState.Steps;
        var formEntry = fixture.Entry("equipment_panther_chain_hunt");
        var form = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Actor, formEntry,
            "equipment_panther_chain_hunt");
        int ap = fixture.Actor.GetCurrentAp();
        _test.True(fixture.Runtime.PreviewCommand(form).allowed, "full set should allow chain-hunt activation");
        using (fixture.Runtime.IssueCommand(form)) { }
        _test.Eq(fixture.Actor.GetCurrentAp(), ap - 1, "form activation should cost one AP");
        _test.True(fixture.Actor.HasStatusEffect("equipment_panther_chain_hunt"), "form should apply its combat status");
        _test.Eq(fixture.Actor.MovementAttackState.Steps, steps, "form activation should preserve ordinary movement preparation");
        var formPlan = BattleEquipmentMovementAttackRules.CapturePlan(fixture.State, fixture.Actor, true);
        _test.Eq(formPlan.Candidates.Count, 1, "the active form should select one replacement winner");
        if (formPlan.Candidates.Count == 1)
        {
            _test.Eq(formPlan.Candidates[0].Source.Profile.ReplacementPriority, 10,
                "the active form should replace the nine-piece pounce");
            _test.Eq(formPlan.Candidates[0].DiceCount, 5, "level-20 form should capture five damage dice");
        }
        using (fixture.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(fixture.Actor, fixture.Enemy))) { }
        _test.True(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_followup", out _), "pounce causing HP damage should grant the first followup");
        var entry = fixture.Entry("equipment_panther_followup");
        var repeatedTarget = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Enemy, entry,
            "equipment_panther_followup");
        _test.False(fixture.Runtime.PreviewCommand(repeatedTarget).allowed, "followup may not target the original victim");
        var follow = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Other, entry,
            "equipment_panther_followup");
        BattlePreview followPreview = fixture.Runtime.PreviewCommand(follow);
        _test.True(followPreview?.allowed == true,
            "another reachable enemy should be a legal followup target; "
            + $"actor={fixture.Actor.GetAnchorCoord()}, target={fixture.Other.GetAnchorCoord()}, "
            + $"active={fixture.State.active_unit_id}, phase={fixture.State.PhaseKind}, "
            + $"AP={fixture.Actor.GetCurrentAp()}, stamina={fixture.Actor.GetCurrentStamina()}, "
            + $"entry={entry.EntryRef.SkillEntryId}; preview={string.Join(" | ", followPreview?.LogLinesTyped ?? Array.Empty<string>())}");
        if (followPreview?.allowed != true) return;
        int before = fixture.Other.GetCurrentHp();
        ap = fixture.Actor.GetCurrentAp();
        using (fixture.Runtime.IssueCommand(follow)) { }
        _test.True(fixture.Other.GetCurrentHp() < before, "followup should execute a real weapon attack");
        _test.Eq(fixture.Actor.GetCurrentAp(), ap, "followup should cost zero AP");
        _test.False(fixture.Runtime.PreviewCommand(follow).allowed, "the old followup command must not replay");
        _test.False(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_followup", out _), "the followup attack must not recursively create another opportunity");
        var ledger = fixture.Actor.EquipmentTemporalState.MovementFollowups.Values.Single(value => value.FormStarted);
        _test.Eq(ledger.RemainingFollowups, 1, "the first followup should consume one of two form charges");
        fixture.Other.SetCurrentHp(1);
        var finish = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(fixture.Actor, fixture.Other);
        _test.True(fixture.Runtime.PreviewCommand(finish).allowed, "a subsequent native attack on the adjacent target should be legal");
        using (fixture.Runtime.IssueCommand(finish)) { }
        _test.False(fixture.Other.IsAlive(), "the native attack should defeat the one-HP target");
        _test.True(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_followup", out _), "the native kill should create the second followup opportunity");
        var secondEntry = fixture.Entry("equipment_panther_followup");
        var second = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Enemy, secondEntry,
            "equipment_panther_followup");
        BattlePreview secondPreview = fixture.Runtime.PreviewCommand(second);
        _test.True(secondPreview?.allowed == true,
            "a different reachable target should allow the second followup; "
            + $"actor={fixture.Actor.GetAnchorCoord()}, target={fixture.Enemy.GetAnchorCoord()}, "
            + $"active={fixture.State.active_unit_id}, phase={fixture.State.PhaseKind}, "
            + $"AP={fixture.Actor.GetCurrentAp()}, stamina={fixture.Actor.GetCurrentStamina()}, "
            + $"form={fixture.Actor.HasStatusEffect("equipment_panther_chain_hunt")}, "
            + $"entry={secondEntry.EntryRef.SkillEntryId}, remaining={ledger.RemainingFollowups}, "
            + $"preview={string.Join(" | ", secondPreview?.LogLinesTyped ?? Array.Empty<string>())}");
        if (secondPreview?.allowed != true) return;
        int enemyHp = fixture.Enemy.GetCurrentHp();
        using (fixture.Runtime.IssueCommand(second)) { }
        _test.True(fixture.Enemy.GetCurrentHp() < enemyHp, "second followup should perform a real attack");
        _test.Eq(ledger.RemainingFollowups, 0, "the second followup must exhaust the form budget");
        _test.False(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_followup", out _), "no third followup may be granted");
        fixture.CycleEquipment();
        _test.False(BattleEquipmentMovementFollowupRules.CanUse(fixture.State, fixture.Actor,
            "equipment_panther_followup", out _), "removing and restoring equipment cannot refund followups");
        var restoredForm = fixture.Entry("equipment_panther_chain_hunt");
        var reactivate = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Actor, restoredForm,
            "equipment_panther_chain_hunt");
        _test.False(fixture.Runtime.PreviewCommand(reactivate).allowed,
            "removing and restoring equipment cannot refund the once-per-battle form");
        _test.Eq(ledger.RemainingFollowups, 0, "equipment reprojection must preserve the exhausted form budget");
    }

    private sealed class CombatFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly ContentSnapshot _content;
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Enemy;
        internal readonly BattleUnitState Other;

        internal CombatFixture(ContentSnapshot content)
        {
            _content = content;
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "panther_actor", display_name = "Panther",
                progression = new UnitProgress { unit_id = "panther_actor", character_level = 20 }, equipment_state = new() };
            foreach (StringName id in content.GearSets[SetId].MemberItemIds)
            {
                var item = content.Items[id];
                var slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                    EquipmentInstanceState.CreateInstance(id, "panther:" + id));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, content.Skills, content.Professions, content.Achievements, content.Items,
                content.Quests, content.Traits, null, new ProgressionIdentityCatalogData(), content.GearSets);
            Runtime.setup(_characters, content.Skills, enemy_ai_brains: content.EnemyBrains, item_defs: content.Items, trait_defs: content.Traits,
                equipment_ability_bindings: content.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedRollDamageResolver());
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(15));
            Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Actor.SetAnchorCoord(new(1, 2)); Actor.faction_id = "player"; Actor.control_mode = "manual";
            Actor.attribute_snapshot.SetValue("hp_max", 300); Actor.attribute_snapshot.SetValue("armor_class", 10); Actor.SetCurrentHp(300);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Actor);
            Actor.SetNaturalWeaponProjectionTyped("panther_test_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("panther_enemy", "enemy", new(4, 2), currentHp: 1000);
            Other = BattleTestFixture.BuildUnit("panther_other", "enemy", new(4, 3), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Enemy); BonusStepRuntimeFixture.EnsureCombatAttributes(Other);
            Enemy.attribute_snapshot.SetValue("armor_class", 10); Other.attribute_snapshot.SetValue("armor_class", 10);
            State = BattleTestFixture.BuildFlatState("panther_runtime", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Enemy, Other });
            Runtime.SetupStateForTests(State);
            Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges(); Actor.SetCurrentAp(6);
            Actor.SetCurrentStamina(100); Actor.SetCurrentMovePoints(5);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);
        }
        internal void CycleEquipment()
        {
            EquipmentState original = Actor.GetEquipmentView().DuplicateState();
            Actor.SetEquipmentView(new EquipmentState());
            Runtime._unit_factory.RefreshEquipmentProjection(Actor);
            Runtime.ReconcileEquipmentTemporalState();
            Actor.SetEquipmentView(original);
            Runtime._unit_factory.RefreshEquipmentProjection(Actor);
            Runtime.ReconcileEquipmentTemporalState();
        }
        internal void Move(Vector2I target)
        {
            using var batch = Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Move,
                unit_id = Actor.unit_id, target_coord = target });
        }
        internal BattleAvailableSkillEntry Entry(StringName skill)
        {
            var entries = new BattleSkillAvailabilityService(_content.Skills, _content.EquipmentAbilityBindings, _content.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries;
            var matches = entries.Where(value => value.EntryRef.SkillId == skill).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException($"Expected one entry for {skill}, got {matches.Length}; available: "
                    + string.Join(", ", entries.Select(value => value.EntryRef.SkillId.ToString()))
                    + $"; actor={Actor.unit_id}, phase={State.PhaseKind}, active={State.active_unit_id}, "
                    + $"steps={Actor.MovementAttackState.Steps}, action={Actor.MovementAttackState.NormalActionSerial}");
            return matches[0];
        }
        internal BattleCommand Ground(BattleAvailableSkillEntry entry, Vector2I destination) => new()
        {
            CommandKind = BattleCommandKind.Skill, unit_id = Actor.unit_id, skill_entry_id = entry.EntryRef.SkillEntryId,
            skill_id = entry.EntryRef.SkillId, target_coord = destination,
        };
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }

    private void TestProductionMembersAndThresholds(ContentSnapshot content, GearSetDefinition set)
    {
        _test.Eq(set.MemberItemIds.Count, 10, "set should contain ten production members");
        _test.Eq(set.MemberItemIds.Distinct().Count(), 10, "production members should be distinct");
        int[] expectedThresholds = { 2, 3, 6, 9, 10 };
        _test.True(set.Thresholds.Select(value => value.RequiredPieceCount).SequenceEqual(expectedThresholds),
            "production set should expose the approved threshold progression");
        if (set.MemberItemIds.Count != 10 || set.MemberItemIds.Any(id => !content.Items.ContainsKey(id)))
        {
            _test.Fail("all ten authored members must resolve in the production item snapshot");
            return;
        }
        _test.Eq(set.MemberItemIds.Sum(id => content.Items[id].BuyPrice), 121000,
            "the ten original member prices should remain intact");
        var equipment = new EquipmentState();
        for (int index = 0; index < set.MemberItemIds.Count; index++)
        {
            StringName itemId = set.MemberItemIds[index];
            ItemDefinition item = content.Items[itemId];
            var slots = item.GetEquipmentSlotIdsTyped();
            _test.True(slots.Count > 0, $"{itemId} should provide a legal equipment slot");
            if (slots.Count == 0) return;
            StringName slot = slots[0];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(itemId, $"jungle_panther_test_{index}");
            _test.True(equipment.SetEquippedEntry(slot, itemId, item.GetFinalOccupiedSlotIdsTyped(slot), instance),
                $"{itemId} should equip in its production slot");
            GearSetEvaluationSnapshot evaluation = GearSetEvaluationService.Evaluate(equipment, content.Items, content.GearSets);
            GearSetActivationSummary summary = evaluation.ActiveSets.SingleOrDefault(value => value.GearSetId == SetId);
            _test.True(summary != null, "equipped member should project its production set");
            if (summary == null) return;
            int pieces = index + 1;
            _test.Eq(summary.EquippedPieceCount, pieces, "each distinct intact member should count once");
            foreach (var threshold in summary.Thresholds)
                _test.Eq(threshold.IsActive, pieces >= threshold.RequiredPieceCount,
                    $"{pieces} pieces should correctly activate the {threshold.RequiredPieceCount}-piece threshold");
        }
        StringName headSlot = content.Items[set.MemberItemIds[0]].GetEquipmentSlotIdsTyped()[0];
        equipment.GetEquippedInstance(headSlot).current_durability = 0;
        GearSetActivationSummary broken = GearSetEvaluationService.Evaluate(equipment, content.Items, content.GearSets)
            .ActiveSets.Single(value => value.GearSetId == SetId);
        _test.Eq(broken.EquippedPieceCount, 9, "a broken set member must stop counting");
        _test.False(broken.Thresholds.Single(value => value.RequiredPieceCount == 10).IsActive,
            "breaking one member must deactivate the ten-piece threshold");
    }
}
