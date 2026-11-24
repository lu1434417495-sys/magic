using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_plague_doctor_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "plague_doctor_set";
    private static readonly int[] MemberOrder = { 0, 1, 2, 3, 8, 4, 5, 6, 7, 9 };
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(content.GearSets.TryGetValue(SetId, out var set), "production snapshot publishes Plague Doctor");
            if (set == null) return;
            TestProductionMembersAndThresholds(content, set);
            TestPassiveAndExploration(content);
            TestInfectionCommandAndTimeline(content, 8, 6);
            TestInfectionCommandAndTimeline(content, 10, 12);
            TestInfectionAppliedAfterTimelineStart(content, singleTarget: true);
            TestInfectionAppliedAfterTimelineStart(content, singleTarget: false);
            TestSingleCultureAndDailySharing(content);
            TestSuccessfulSaveAndImmunity(content);
            TestSingleTools(content);
            TestHealingAndProtectedCleanse(content);
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Plague Doctor production battle regression")); }
    }

    private void TestPassiveAndExploration(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        var bonuses = fixture.Exploration().AbilityCheckBonuses;
        foreach (var pair in new[] { (AbilityCheckKind.Medicine, 6), (AbilityCheckKind.SleightOfHand, 4),
            (AbilityCheckKind.Arcana, 2), (AbilityCheckKind.Investigation, 2) })
            _test.Eq(AbilityCheckService.GetAppliedEquipmentBonuses(pair.Item1, bonuses, Array.Empty<StringName>()).Sum(value => value.Bonus),
                pair.Item2, "production exploration modifiers reach " + pair.Item1);
        _test.Eq(AbilityCheckService.GetAttributeModifierId(AbilityCheckKind.Investigation), new StringName("intelligence_modifier"),
            "investigation uses the canonical intelligence owner");
        int hp = fixture.Actor.GetCurrentHp();
        fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Enemy, fixture.Actor,
            new[] { TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "poison", power: 20) },
            DamageResolutionContext.Empty().WithBattleState(fixture.State));
        _test.Eq(hp - fixture.Actor.GetCurrentHp(), 10, "body and two-piece poison half resistance cannot multiply");
        var equipment = fixture.Actor.GetEquipmentView().DuplicateState();
        equipment.ClearSlot("special_trinket");
        fixture.Actor.SetEquipmentView(equipment); fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        var summary = GearSetEvaluationService.Evaluate(equipment, content.Items, content.GearSets).ActiveSets.Single(value => value.GearSetId == SetId);
        _test.False(summary.Thresholds.Single(value => value.RequiredPieceCount == 5).IsActive, "five-piece daily grant needs its actual flask anchor");
        _test.False(summary.Thresholds.Single(value => value.RequiredPieceCount == 8).IsActive, "eight-piece infection needs its actual flask anchor");
    }

    private void TestInfectionCommandAndTimeline(ContentSnapshot content, int pieces, int tickDamage)
    {
        using var fixture = new CombatFixture(content, pieces);
        StringName skill = "equipment_plague_infection_" + pieces;
        var entry = fixture.Entry(skill);
        var command = fixture.Ground(entry, fixture.Enemy.GetAnchorCoord());
        var entries = fixture.Entries(BattleSkillAvailabilityConsumer.AiPlanning);
        _test.Eq(entries.Count(value => value.EntryRef.SkillId.ToString().StartsWith("equipment_plague_infection_")), 1,
            "AI receives only the highest infection replacement");
        _test.False(entries.Any(value => value.EntryRef.SkillId == "equipment_plague_culture"), "set infection suppresses the single-item culture grant");
        _test.True(fixture.Runtime.PreviewCommand(command).allowed, "production ground infection command is legal");
        _test.False(fixture.Enemy.HasStatusEffect("plague_infection"), "preview cannot infect a live enemy");
        int ap = fixture.Actor.GetCurrentAp();
        using (fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(fixture.Actor.GetCurrentAp(), ap - 3, "set infection costs three AP");
        var infection = fixture.Enemy.GetStatusEffect("plague_infection");
        _test.True(infection != null, "failed real constitution save applies the production infection status");
        if (infection == null) return;
        _test.True(infection.timeline_equipment_generated, "infection freezes equipment-generated provenance for periodic damage");
        _test.Eq(infection.tick_interval_tu, 60, "infection has an actual 60 TU tick interval");
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000, "infection has no immediate damage");
        _test.Eq(fixture.FarEnemy.HasStatusEffect("plague_infection"), pieces == 10, "ten pieces really expand the infection radius from one to two");
        _test.False(fixture.Other.HasStatusEffect("plague_infection"), "infection never targets an ally");
        Advance(fixture, 55);
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000, "infection cannot tick before TU60");
        Advance(fixture, 5);
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000 - tickDamage, "first actual poison damage occurs at TU60");
        Advance(fixture, 60);
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000 - 2 * tickDamage, "second actual poison tick occurs at TU120 before expiry");
        _test.False(fixture.Enemy.HasStatusEffect("plague_infection"), "infection expires after its TU120 endpoint tick");
        Advance(fixture, 60);
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000 - 2 * tickDamage, "expired infection produces no third tick");
        _test.Eq(fixture.State.EquipmentMovingAreaState.Activations.Count, 0, "infection creates no persistent moving or fixed area");
    }

    private void TestSingleCultureAndDailySharing(ContentSnapshot content)
    {
        using (var single = new CombatFixture(content, onlyTrinket: true))
        {
            var entry = single.Entry("equipment_plague_culture");
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(single.Actor, single.Enemy, entry, "equipment_plague_culture");
            using (single.Runtime.IssueCommand(command)) { }
            _test.True(single.Enemy.HasStatusEffect("plague_infection"), "single flask executes the same real infection status");
            Advance(single, 120);
            _test.Eq(single.Enemy.GetCurrentHp(), 988, "single culture performs two actual maximum 1D6 ticks");
        }
        using var fixture = new CombatFixture(content);
        var high = fixture.Entry("equipment_plague_infection_10");
        using (fixture.Runtime.IssueCommand(fixture.Ground(high, fixture.Enemy.GetAnchorCoord()))) { }
        fixture.BeginNextNormalAction();
        var original = fixture.Actor.GetEquipmentView().DuplicateState();
        var lower = original.DuplicateState(); lower.ClearSlot("head");
        fixture.Actor.SetEquipmentView(lower); fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.False(fixture.Entry("equipment_plague_infection_8").IsSelectable, "downgrading to eight pieces cannot reset the flask culture day ledger");
        _test.Eq(fixture.Entry("equipment_plague_infection_8").DisabledReason,
            new StringName("equipment_skill_usage_exhausted"), "eight-piece denial comes from the shared daily period");
        lower.ClearSlot("body"); lower.ClearSlot("hands");
        fixture.Actor.SetEquipmentView(lower); fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.False(fixture.Entry("equipment_plague_culture").IsSelectable, "single-item culture shares the same spent world-day allowance");
        _test.Eq(fixture.Entry("equipment_plague_culture").DisabledReason,
            new StringName("equipment_skill_usage_exhausted"), "single culture denial comes from the shared daily period");
        fixture.Actor.SetEquipmentView(original); fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        fixture.CycleEquipment();
        _test.False(fixture.Entry("equipment_plague_infection_10").IsSelectable, "cycling intact equipment cannot refund the daily culture");
        _test.Eq(fixture.Entry("equipment_plague_infection_10").DisabledReason,
            new StringName("equipment_skill_usage_exhausted"), "full-set denial is the daily period rather than an action charge");
        fixture.State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), WorldTimeSystem.StepsPerDay));
        _test.True(fixture.Entry("equipment_plague_infection_10").IsSelectable, "a real new world day restores the shared culture allowance");
    }

    private void TestInfectionAppliedAfterTimelineStart(ContentSnapshot content, bool singleTarget)
    {
        using var fixture = new CombatFixture(content, onlyTrinket: singleTarget);
        Advance(fixture, 30);
        fixture.BeginNextNormalAction();
        BattleCommand command = singleTarget
            ? WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Enemy,
                fixture.Entry("equipment_plague_culture"), "equipment_plague_culture")
            : fixture.Ground(fixture.Entry("equipment_plague_infection_10"), fixture.Enemy.GetAnchorCoord());
        _test.True(fixture.Runtime.PreviewCommand(command).allowed, "TU30 infection preview remains legal");
        _test.False(fixture.Enemy.HasStatusEffect("plague_infection"), "TU30 preview preserves authoritative statuses");
        using (fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(fixture.Enemy.GetStatusEffect("plague_infection")?.next_tick_at_tu ?? -1, 90,
            "both single-target and ground infection anchor their first tick to application TU30 + 60");
        Advance(fixture, 30);
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000, "TU60 is only 30TU after application and cannot cause damage");
        Advance(fixture, 25);
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000, "infection remains harmless until a complete interval has elapsed");
        Advance(fixture, 5);
        int tickDamage = singleTarget ? 6 : 12;
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000 - tickDamage, "first poison tick occurs at absolute TU90");
        Advance(fixture, 60);
        _test.Eq(fixture.Enemy.GetCurrentHp(), 1000 - 2 * tickDamage, "duration endpoint tick occurs at TU150");
        _test.False(fixture.Enemy.HasStatusEffect("plague_infection"), "infection expires after its application-relative endpoint");
    }

    private void TestSuccessfulSaveAndImmunity(ContentSnapshot content)
    {
        using (var saved = new CombatFixture(content, saveRoll: 20))
        {
            using (saved.Runtime.IssueCommand(saved.Ground(saved.Entry("equipment_plague_infection_10"), saved.Enemy.GetAnchorCoord()))) { }
            _test.False(saved.Enemy.HasStatusEffect("plague_infection"), "successful real constitution save prevents infection entirely");
            Advance(saved, 120);
            _test.Eq(saved.Enemy.GetCurrentHp(), 1000, "saved target takes no later infection damage");
        }
        using var immune = new CombatFixture(content);
        immune.Enemy.SetStatusEffect(new BattleStatusEffectState { status_id = "test_poison_immunity", stacks = 1,
            save_immunity_tags = new List<StringName> { "poison" }, duration = -1 });
        immune.FarEnemy.SetDamageResistanceTyped("poison", "immune");
        using (immune.Runtime.IssueCommand(immune.Ground(immune.Entry("equipment_plague_infection_10"), immune.Enemy.GetAnchorCoord()))) { }
        _test.False(immune.Enemy.HasStatusEffect("plague_infection"), "canonical poison save immunity prevents status application");
        Advance(immune, 120);
        _test.Eq(immune.Enemy.GetCurrentHp(), 1000, "poison-immune save target remains unharmed");
        _test.Eq(immune.FarEnemy.GetCurrentHp(), 1000, "canonical poison damage immunity also prevents actual infection tick HP loss");
    }

    private void TestHealingAndProtectedCleanse(ContentSnapshot content)
    {
        using (var fixture = new CombatFixture(content))
        {
            fixture.Other.SetCurrentHp(900); fixture.Actor.SetCurrentHp(200);
            fixture.Other.SetStatusEffect(Harmful("poisoned")); fixture.Other.SetStatusEffect(Harmful("plague_infection"));
            var touch = fixture.Entry("equipment_plague_medical_touch");
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Other, touch, "equipment_plague_medical_touch");
            using (fixture.Runtime.IssueCommand(command)) { }
            _test.Eq(fixture.Other.GetCurrentHp(), 912, "medical touch executes the exact 2D6 direct heal");
            _test.False(fixture.Other.HasStatusEffect("poisoned"), "medical touch actually cleanses ordinary poison");
            _test.False(fixture.Other.HasStatusEffect("plague_infection"), "medical touch actually cleanses this set's infection");
            fixture.BeginNextNormalAction();
            var protectedPoison = Harmful("poisoned"); protectedPoison.undispellable = true; fixture.Other.SetStatusEffect(protectedPoison);
            using (fixture.Runtime.IssueCommand(command)) { }
            _test.True(fixture.Other.HasStatusEffect("poisoned"), "non-exact cleanse respects protected poison");
            _test.Eq(fixture.Other.GetCurrentHp(), 924, "the second normal action performs a real second medical heal");
            fixture.BeginNextNormalAction();
            int holderHp = fixture.Actor.GetCurrentHp();
            using (fixture.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Actor, touch, "equipment_plague_medical_touch"))) { }
            _test.Eq(fixture.Actor.GetCurrentHp(), holderHp + 12, "third daily use genuinely heals the other patient");
            fixture.BeginNextNormalAction();
            _test.False(fixture.Entry("equipment_plague_medical_touch").IsSelectable, "three daily uses belong to the holder rather than each patient");
            _test.Eq(fixture.Entry("equipment_plague_medical_touch").DisabledReason,
                new StringName("equipment_skill_usage_exhausted"), "fourth normal action is blocked by the three-use daily period");
            fixture.CycleEquipment();
            _test.False(fixture.Entry("equipment_plague_medical_touch").IsSelectable, "cycling cannot refund medical touch");
            _test.Eq(fixture.Entry("equipment_plague_medical_touch").DisabledReason,
                new StringName("equipment_skill_usage_exhausted"), "reprojection preserves the spent daily medical period");
        }
        using (var fixture = new CombatFixture(content))
        {
            fixture.Other.SetCurrentHp(900); fixture.Other.SetStatusEffect(Harmful("poisoned"));
            using (fixture.Runtime.IssueCommand(fixture.Ground(fixture.Entry("equipment_plague_disinfect"), fixture.Actor.GetAnchorCoord()))) { }
            _test.Eq(fixture.Other.GetCurrentHp(), 916, "disinfect executes 2D8 healing");
            _test.False(fixture.Other.HasStatusEffect("poisoned"), "disinfect executes its actual poison cleanse");
            fixture.Other.SetStatusEffect(Harmful("frightened"));
            using (fixture.Runtime.IssueCommand(fixture.Ground(fixture.Entry("equipment_plague_soothe"), fixture.Actor.GetAnchorCoord()))) { }
            _test.Eq(fixture.Other.GetCurrentHp(), 926, "soothe executes 1D10 healing");
            _test.False(fixture.Other.HasStatusEffect("frightened"), "soothe cleanses actual fear");
        }
        using (var fixture = new CombatFixture(content))
        {
            fixture.Other.SetCurrentHp(900);
            var potion = fixture.Entry("equipment_plague_potion_heal");
            using (fixture.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Other, potion, "equipment_plague_potion_heal"))) { }
            _test.Eq(fixture.Other.GetCurrentHp(), 916, "potion executes 2D8 direct healing");
            _test.False(fixture.Entry("equipment_plague_potion_sleep").IsSelectable, "healing and sleep share the same potion allowance");
            fixture.CycleEquipment();
            _test.False(fixture.Entry("equipment_plague_potion_sleep").IsSelectable, "re-equipping cannot refresh the potion mode choice");
        }
    }

    private void TestSingleTools(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        fixture.Other.SetCurrentHp(900);
        var stitch = fixture.Entry("equipment_plague_stitch");
        using (fixture.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
            fixture.Actor, fixture.Other, stitch, "equipment_plague_stitch"))) { }
        _test.Eq(fixture.Other.GetCurrentHp(), 912, "hands execute actual adjacent 2D6 stitching");
        var anatomy = fixture.Entry("equipment_plague_anatomy");
        using (fixture.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
            fixture.Actor, fixture.Enemy, anatomy, "equipment_plague_anatomy"))) { }
        _test.Eq(fixture.Enemy.GetCurrentHp(), 994, "anatomy ring executes actual 1D6 slash damage");
        var sleep = fixture.Entry("equipment_plague_potion_sleep");
        using (fixture.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
            fixture.Actor, fixture.Enemy, sleep, "equipment_plague_potion_sleep"))) { }
        _test.True(fixture.Enemy.HasStatusEffect("sleeping"), "failed constitution save applies the real sleep status");
        _test.False(fixture.Entry("equipment_plague_potion_heal").IsSelectable, "choosing sleep also consumes the potion healing mode");
    }

    private static BattleStatusEffectState Harmful(StringName id) => new() { status_id = id, stacks = 1,
        duration = 120, counts_as_debuff_override = true, counts_as_debuff = true };
    private static void Advance(CombatFixture fixture, int elapsed)
    {
        foreach (var unit in fixture.State.GetUnitsTyped()) unit.SetActionThresholdTyped(1_000_000);
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(fixture.Runtime, batch, BattleEffectOrigin.Timeline("timeline_tick"),
            () => fixture.Runtime._timeline_driver.ApplyTimelineStep(batch, elapsed));
    }
    private sealed partial class SaveRollDamageResolver : FixedRollDamageResolver
    {
        private readonly int _saveRoll;
        internal SaveRollDamageResolver(int saveRoll) { _saveRoll = saveRoll; }
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context) =>
            base.ResolveEffects(source, target, effects, (context ?? DamageResolutionContext.Empty())
                .WithSaveRollOverrides(new[] { _saveRoll, _saveRoll, _saveRoll, _saveRoll }));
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
        internal readonly BattleUnitState FarEnemy;

        internal CombatFixture(ContentSnapshot content, int pieces = 10, int saveRoll = 1, bool onlyTrinket = false)
        {
            _content = content;
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "plague_actor", display_name = "Plague",
                progression = new UnitProgress { unit_id = "plague_actor", character_level = 20 }, equipment_state = new() };
            foreach (StringName id in (onlyTrinket ? new[] { content.GearSets[SetId].MemberItemIds[8] } : MemberOrder.Select(index => content.GearSets[SetId].MemberItemIds[index]).Take(pieces)))
            {
                var item = content.Items[id];
                var slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                    EquipmentInstanceState.CreateInstance(id, "plague:" + id));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, content.Skills, content.Professions, content.Achievements, content.Items,
                content.Quests, content.Traits, null, new ProgressionIdentityCatalogData(), content.GearSets);
            Runtime.setup(_characters, content.Skills, enemy_ai_brains: content.EnemyBrains, item_defs: content.Items, trait_defs: content.Traits,
                equipment_ability_bindings: content.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new SaveRollDamageResolver(saveRoll));
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(15));
            Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Actor.SetAnchorCoord(new(1, 2)); Actor.faction_id = "player"; Actor.control_mode = "manual";
            Actor.attribute_snapshot.SetValue("intelligence", 16); Actor.attribute_snapshot.SetValue("intelligence_modifier", 3); Actor.attribute_snapshot.SetValue("hp_max", 300); Actor.attribute_snapshot.SetValue("armor_class", 10); Actor.SetCurrentHp(300);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Actor);
            Actor.SetNaturalWeaponProjectionTyped("plague_test_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("plague_enemy", "enemy", new(2, 2), currentHp: 1000);
            FarEnemy = BattleTestFixture.BuildUnit("plague_far", "enemy", new(4, 2), currentHp: 1000);
            Other = BattleTestFixture.BuildUnit("plague_other", "player", new(1, 3), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(FarEnemy); BonusStepRuntimeFixture.EnsureCombatAttributes(Enemy); BonusStepRuntimeFixture.EnsureCombatAttributes(Other);
            Enemy.attribute_snapshot.SetValue("armor_class", 10); Other.attribute_snapshot.SetValue("armor_class", 10);
            State = BattleTestFixture.BuildFlatState("plague_runtime", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor, Other }, new[] { Enemy, FarEnemy });
            Runtime.SetupStateForTests(State);
            Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges(); Actor.SetCurrentAp(6);
            Actor.SetCurrentStamina(100); Actor.SetCurrentMovePoints(5);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);
        }
        internal EquipmentExplorationModifierSnapshot Exploration() => EquipmentExplorationModifierResolver.Resolve(
            _characters.BuildEffectiveTraitProjectionForEquipmentView("plague_actor", Actor.GetEquipmentView()),
            Actor.GetEquipmentView(), _content.EquipmentAbilityBindings, _content.Traits, _content.Items);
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
        internal void BeginNextNormalAction()
        {
            Runtime.OnEquipmentActivationEnded(Actor);
            Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges();
            Actor.SetCurrentAp(6); Actor.SetCurrentStamina(100); Actor.SetCurrentMovePoints(5);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);
        }
        internal void Move(Vector2I target)
        {
            using var batch = Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Move,
                unit_id = Actor.unit_id, target_coord = target });
        }
        internal BattleAvailableSkillEntry Entry(StringName skill)
        {
            var entries = Entries(BattleSkillAvailabilityConsumer.ManualSelection);
            var matches = entries.Where(value => value.EntryRef.SkillId == skill).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException($"Expected one entry for {skill}, got {matches.Length}");
            return matches[0];
        }
        internal IReadOnlyList<BattleAvailableSkillEntry> Entries(BattleSkillAvailabilityConsumer consumer) =>
            new BattleSkillAvailabilityService(_content.Skills, _content.EquipmentAbilityBindings, _content.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                    Consumer = consumer, BattleState = State, WorldStep = State.GetEnvironmentSnapshot().WorldStep }).SkillEntries;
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
        int[] expectedThresholds = { 2, 5, 8, 10 };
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
            StringName itemId = set.MemberItemIds[MemberOrder[index]];
            ItemDefinition item = content.Items[itemId];
            var slots = item.GetEquipmentSlotIdsTyped();
            _test.True(slots.Count > 0, $"{itemId} should provide a legal equipment slot");
            if (slots.Count == 0) return;
            StringName slot = slots[0];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(itemId, $"plague_doctor_test_{index}");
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
