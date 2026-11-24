using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_earth_warden_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "earth_warden_set";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            _test.True(content.GearSets.TryGetValue(SetId, out var set), "production snapshot publishes Earth Warden");
            if (set == null) return;
            TestProductionMembersAndThresholds(content, set);
            TestStationaryAndGroupedReduction(content);
            TestSingleItemActions(content);
            TestFormAndSourceCleanup(content);
            TestFormExpiryAndDailyReset(content);
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Earth Warden production battle regression")); }
    }

    private int Reduction(CombatFixture fixture, BattleUnitState target, StringName tag = default,
        BattleDamageOriginKind origin = BattleDamageOriginKind.MainDirectEffect) => fixture.Runtime
        .GetEquipmentAbilityRuntimeService().DamageQuery.CollectDamageReductions(new()
        {
            BattleState = fixture.State, SourceUnit = fixture.Enemy, TargetUnit = target,
            DamageOriginKind = origin, DamageTag = tag == default ? new StringName("physical_blunt") : tag,
        }).Sum(value => value.Amount);

    private int Damage(CombatFixture fixture, BattleUnitState target, int amount, StringName tag = default)
    {
        int hp = target.GetCurrentHp();
        fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Enemy, target,
            new[] { TestSkillDefinitionProjection.BuildEffect("damage", damageTag:
                tag == default ? new StringName("physical_blunt") : tag, power: amount) },
            DamageResolutionContext.Empty().WithBattleState(fixture.State)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect));
        return hp - target.GetCurrentHp();
    }

    private void TestStationaryAndGroupedReduction(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content, 6);
        _test.Eq(Reduction(fixture, fixture.Actor), 0, "battle entry is not stationary");
        fixture.Runtime.OnEquipmentActivationEnded(fixture.Actor);
        _test.True(fixture.Actor.EquipmentDefenseState.Stationary, "a complete unmoved activation establishes stationarity");
        _test.Eq(Reduction(fixture, fixture.Actor), 1, "four pieces protect the holder once");
        _test.Eq(Reduction(fixture, fixture.Other), 1, "six pieces protect a neighboring ally");
        _test.Eq(Reduction(fixture, fixture.Actor, "fire"), 0, "earth armor does not reduce fire");
        _test.Eq(Reduction(fixture, fixture.Actor, origin: BattleDamageOriginKind.EquipmentBonus), 0,
            "equipment secondary damage must not enter the main-direct aura");
        _test.Eq(Damage(fixture, fixture.Other, 10), 9, "real canonical damage applies adjacent DR1");
        _test.Eq(Damage(fixture, fixture.Actor, 1), 1, "earth reduction preserves one positive damage");
        var aura = fixture.Runtime.GetEquipmentAbilityBindingIndexTyped()["binding.gear_set.earth_warden.6"].GetProfiles<EquipmentCheckAuraDefinition>().Single();
        _test.True(aura.RequireStationary, "production import projects the stationary requirement");
        _test.True(BattleEquipmentCheckAuraRules.CoversCell(fixture.State, fixture.Runtime.GetGridService(),
            fixture.Actor, fixture.Other.GetAnchorCoord(), aura), "stationary visual coverage agrees with damage coverage");
        fixture.Runtime.OnEquipmentActivationStarted(fixture.Actor);
        fixture.Runtime.OnEquipmentActivationAccepted(fixture.Actor);
        fixture.Move(new(1, 1));
        _test.False(fixture.Actor.EquipmentDefenseState.Stationary, "successful movement immediately breaks stationarity");
        _test.Eq(Reduction(fixture, fixture.Other), 0, "moving source stops ally reduction immediately");
        _test.False(BattleEquipmentCheckAuraRules.CoversCell(fixture.State, fixture.Runtime.GetGridService(),
            fixture.Actor, fixture.Actor.GetAnchorCoord() + Vector2I.Down, aura), "visual coverage also stops after movement");
        fixture.Runtime.OnEquipmentActivationEnded(fixture.Actor);
        _test.False(fixture.Actor.EquipmentDefenseState.Stationary, "moving then ending cannot reacquire stationarity");
        fixture.Runtime.OnEquipmentActivationStarted(fixture.Actor);
        fixture.Runtime.OnEquipmentActivationAccepted(fixture.Actor);
        fixture.Runtime.OnEquipmentActivationEnded(fixture.Actor);
        _test.True(fixture.Actor.EquipmentDefenseState.Stationary, "later complete unmoved activation reacquires stationarity");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, fixture.Actor, fixture.Runtime.GetGridService()), 2,
            "plate stationary AC2 is the single replacement winner");
        _test.True(BattleEquipmentDefenseRules.ForcedMoveImmune(fixture.Actor), "real boots block forced displacement");
        _test.True(BattleEquipmentDefenseRules.ProneImmune(fixture.Actor), "real boots block prone");
        var equipment = fixture.Actor.GetEquipmentView().DuplicateState();
        equipment.ClearSlot("head");
        fixture.Actor.SetEquipmentView(equipment);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(Reduction(fixture, fixture.Other), 0, "dropping below six removes ally aura");
        _test.Eq(Reduction(fixture, fixture.Actor), 1, "five intact members retain the four-piece self aura");
    }

    private void TestSingleItemActions(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        var fists = fixture.Actor.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(fists.ProfileKind, new StringName("unarmed"), "hands only replace the empty-main-hand profile");
        _test.Eq(fists.OneHandedDice.DiceSides, 8, "production hands provide D8 unarmed damage");
        _test.Eq(fists.PhysicalDamageTag, new StringName("physical_blunt"), "stone fists retain physical blunt damage");
        var ring = fixture.Entry("equipment_earth_stone_skin");
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Actor, ring, "equipment_earth_stone_skin");
        int ap = fixture.Actor.GetCurrentAp();
        _test.True(fixture.Runtime.PreviewCommand(command).allowed, "daily stone skin is a legal granted action");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Actor, 0).Remaining, 0, "preview cannot grant live temporary HP");
        using (fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(fixture.Actor.GetCurrentAp(), ap - 1, "stone skin costs one AP");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Actor, 0).Remaining, 12, "ring grants a real 12-point temporary HP pool");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Actor, 119).Remaining, 12, "stone skin lasts through TU119");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Actor, 120).Remaining, 0, "stone skin expires exactly at TU120");
        fixture.CycleEquipment();
        _test.False(fixture.Runtime.PreviewCommand(command).allowed, "equipment cycling does not refund the daily ring use");
        int holderMaxHp = fixture.Actor.attribute_snapshot.GetValue("hp_max");
        int holderBeforeHeal = Math.Max(holderMaxHp - 20, 1);
        fixture.Actor.SetCurrentHp(holderBeforeHeal); fixture.Other.SetCurrentHp(900);
        var flower = fixture.Entry("equipment_earth_healing_flower");
        var heal = fixture.Ground(flower, fixture.Actor.GetAnchorCoord());
        _test.True(fixture.Runtime.PreviewCommand(heal).allowed, "flower is a legal area action");
        using (fixture.Runtime.IssueCommand(heal)) { }
        _test.Eq(fixture.Actor.GetCurrentHp(), Math.Min(holderBeforeHeal + 16, holderMaxHp),
            "fixed max dice healing flower heals its wearer within the actual reprojected HP maximum");
        _test.Eq(fixture.Other.GetCurrentHp(), 916, "flower heals the nearby actual ally by 2D8");
        _test.False(fixture.Runtime.PreviewCommand(heal).allowed, "flower consumes its world-day instance use");
        fixture.State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), WorldTimeSystem.StepsPerDay));
        _test.Eq(fixture.Entry("equipment_earth_stone_skin").DisabledReason,
            EquipmentAbilityUsageRuntime.PerActionTurnUseExhaustedReason,
            "day rollover cannot refund the ring's use within the same normal action");
        _test.Eq(fixture.Entry("equipment_earth_healing_flower").DisabledReason,
            EquipmentAbilityUsageRuntime.PerActionTurnUseExhaustedReason,
            "day rollover cannot refund the flower's use within the same normal action");
        fixture.BeginNextNormalAction();
        _test.True(fixture.Entry("equipment_earth_stone_skin").IsSelectable, "a new world day restores the ring allowance");
        _test.True(fixture.Entry("equipment_earth_healing_flower").IsSelectable, "a new world day restores the seed allowance");
    }

    private void TestFormAndSourceCleanup(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        var grasp = fixture.Entry("equipment_earth_grasp");
        var graspCommand = fixture.Ground(grasp, fixture.Actor.GetAnchorCoord());
        _test.False(fixture.Runtime.PreviewCommand(graspCommand).allowed, "grasp is rejected outside the fortress");
        var attackContext = fixture.Runtime.GetAttackCheckPolicyService().BuildSkillDefinitionAttackContext(
            fixture.State, fixture.Enemy, fixture.Actor, content.Skills["basic_attack"], "earth_probe", "earth_probe", false);
        _test.Eq(fixture.Runtime.GetAttackCheckPolicyService().BuildModifierBundle(attackContext).Breakdown
            .Where(value => value.source_domain == "equipment_ability_aura").Sum(value => value.modifier_delta), -1,
            "eight pieces apply real neighboring enemy attack suppression");
        fixture.Runtime.OnEquipmentActivationEnded(fixture.Actor);
        var formEntry = fixture.Entry("equipment_earth_fortress");
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Actor,
            formEntry, "equipment_earth_fortress");
        var preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "full set may activate fortress");
        _test.True(preview.EquipmentAuraActivation?.Benefits.Any(value => value.ActivatedReduction == 3) == true,
            "canonical form preview exposes actual DR3 protection to AI scoring");
        var ai = fixture.Entries(BattleSkillAvailabilityConsumer.AiPlanning);
        _test.True(ai.Any(value => value.EntryRef.SkillId == "equipment_earth_fortress" && value.IsSelectable),
            "AI planning sees the same legal fortress grant");
        _test.False(ai.Single(value => value.EntryRef.SkillId == "equipment_earth_grasp").IsSelectable,
            "AI shares the form requirement for grasp");
        _test.False(fixture.Actor.HasStatusEffect("equipment_earth_fortress"), "preview cannot activate live form");
        int ap = fixture.Actor.GetCurrentAp();
        using (fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(fixture.Actor.GetCurrentAp(), ap - 2, "fortress costs two AP");
        _test.True(fixture.Actor.HasStatusEffect("equipment_earth_fortress"), "form produces its real bounded status");
        _test.Eq(Reduction(fixture, fixture.Actor), 3, "form DR3 replaces self DR1");
        _test.Eq(Reduction(fixture, fixture.Other), 3, "form DR3 replaces neighboring DR1");
        _test.Eq(Damage(fixture, fixture.Other, 10), 7, "real ally damage uses DR3 once");
        _test.True(BattleEquipmentDefenseRules.ForcedMoveImmune(fixture.Other), "form protects a real ally against forced displacement");
        _test.True(BattleEquipmentDefenseRules.ProneImmune(fixture.Other), "form protects a real ally against prone");
        var option = new BattlePredeterminedRollOption("fixed:earth_grasp", "grasp save", 1, true, "", true)
            { Range = 8, DurationTu = 360, RemainingUses = 1 };
        long activation = fixture.State.PredeterminedRolls.BeginNormalActivation(fixture.Actor.unit_id);
        _test.True(BattlePredeterminedRollRules.TryAssign(fixture.State, fixture.Actor, fixture.Enemy,
            new(option.OptionId, PredeterminedCheckKind.SavingThrow), activation, option, "", "", "", 0, null, out _),
            "fixture fixes the enemy's next real save to natural one");
        _test.True(fixture.Runtime.PreviewCommand(graspCommand).allowed, "active form permits grasp");
        using (fixture.Runtime.IssueCommand(graspCommand)) { }
        _test.True(fixture.Enemy.HasStatusEffect("rooted"), "grasp performs a real strength save and applies rooted on failure");
        fixture.CycleEquipment();
        _test.False(fixture.Actor.HasStatusEffect("equipment_earth_fortress"), "source removal clears bound fortress status");
        _test.Eq(Reduction(fixture, fixture.Other), 1, "source cycling removes DR3 while stationary six-piece DR1 remains");
        _test.False(BattleEquipmentDefenseRules.ForcedMoveImmune(fixture.Other), "source removal clears the moving control-immunity aura");
        _test.False(fixture.Runtime.PreviewCommand(command).allowed, "cycling cannot refund the per-battle fortress");
        _test.False(fixture.Runtime.PreviewCommand(graspCommand).allowed, "form removal rejects stale grasp entry");
        _test.True(fixture.Enemy.HasStatusEffect("rooted"), "already committed rooted survives source removal");
    }

    private void TestFormExpiryAndDailyReset(ContentSnapshot content)
    {
        using var fixture = new CombatFixture(content);
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(fixture.Actor, fixture.Actor,
            fixture.Entry("equipment_earth_fortress"), "equipment_earth_fortress");
        using (fixture.Runtime.IssueCommand(command)) { }
        fixture.State.timeline.current_tu = 239;
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(Reduction(fixture, fixture.Other), 3, "form lasts through TU239");
        fixture.State.timeline.current_tu = 240;
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(Reduction(fixture, fixture.Other), 0, "nonstationary form protection expires at TU240");
        _test.False(BattleEquipmentDefenseRules.ForcedMoveImmune(fixture.Other), "control aura expires at the same exact TU");
        _test.False(fixture.Actor.HasStatusEffect("equipment_earth_fortress"), "bounded form status is removed at expiry");
        _test.False(fixture.Entry("equipment_earth_grasp").IsSelectable, "expired form closes the grasp grant");
        using var nextBattle = new CombatFixture(content);
        _test.True(nextBattle.Entry("equipment_earth_fortress").IsSelectable, "new battle gets a fresh fortress battle allowance");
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

        internal CombatFixture(ContentSnapshot content, int pieces = 10)
        {
            _content = content;
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "earth_actor", display_name = "Earth",
                progression = new UnitProgress { unit_id = "earth_actor", character_level = 20 }, equipment_state = new() };
            foreach (StringName id in content.GearSets[SetId].MemberItemIds.Take(pieces))
            {
                var item = content.Items[id];
                var slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                    EquipmentInstanceState.CreateInstance(id, "earth:" + id));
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
            Actor.SetNaturalWeaponProjectionTyped("earth_test_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("earth_enemy", "enemy", new(2, 2), currentHp: 1000);
            Other = BattleTestFixture.BuildUnit("earth_other", "player", new(1, 3), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Enemy); BonusStepRuntimeFixture.EnsureCombatAttributes(Other);
            Enemy.attribute_snapshot.SetValue("armor_class", 10); Other.attribute_snapshot.SetValue("armor_class", 10);
            State = BattleTestFixture.BuildFlatState("earth_runtime", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor, Other }, new[] { Enemy });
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
        int[] expectedThresholds = { 4, 6, 8, 10 };
        _test.True(set.Thresholds.Select(value => value.RequiredPieceCount).SequenceEqual(expectedThresholds),
            "production set should expose the approved threshold progression");
        if (set.MemberItemIds.Count != 10 || set.MemberItemIds.Any(id => !content.Items.ContainsKey(id)))
        {
            _test.Fail("all ten authored members must resolve in the production item snapshot");
            return;
        }
        _test.Eq(set.MemberItemIds.Sum(id => content.Items[id].BuyPrice), 125000,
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
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(itemId, $"earth_warden_test_{index}");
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
