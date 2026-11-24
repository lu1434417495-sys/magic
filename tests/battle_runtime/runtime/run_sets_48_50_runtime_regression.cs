using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_sets_48_50_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { Abyss(GameSessionTestFactory.GetProcessSnapshot()); Star(GameSessionTestFactory.GetProcessSnapshot()); Chaos(GameSessionTestFactory.GetProcessSnapshot()); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Sets 48–50 production battle regression")); }
    }
    private void Abyss(ContentSnapshot content)
    {
        using (var front = new Fixture(content, "abyss_stalker_set"))
        using (var rear = new Fixture(content, "abyss_stalker_set"))
        {
            front.Enemy.SetFacing(BattleFacing.West); rear.Enemy.SetFacing(BattleFacing.East);
            var a = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(front.Actor, front.Enemy);
            var b = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(rear.Actor, rear.Enemy);
            _test.True(rear.Runtime.PreviewCommand(b).allowed, "abyss rear attack previews");
            using (front.Runtime.IssueCommand(a)) { } using (rear.Runtime.IssueCommand(b)) { }
            _test.Eq(front.Enemy.GetCurrentHp() - rear.Enemy.GetCurrentHp(), 6, "rear hit adds fixed maximum 1D6 cold");
            int beforeSecond = rear.Enemy.GetCurrentHp();
            using (rear.Runtime.IssueCommand(b)) { }
            _test.Eq(beforeSecond - rear.Enemy.GetCurrentHp(), 4, "second hit in the same normal action cannot repeat ambush");
        }
        using var f = new Fixture(content, "abyss_stalker_set");
        var cmd = f.Unit("equipment_abyss_stalker_pulse", f.Enemy);
        _test.True(f.Runtime.PreviewCommand(cmd).allowed, "cold restraint previews");
        _test.False(f.Enemy.HasStatusEffect("restrained"), "preview cannot restrain");
        using (f.Runtime.IssueCommand(cmd)) { }
        _test.True(f.Enemy.HasStatusEffect("restrained"), "failed strength save restrains");
        f.Begin(); _test.False(f.Entry("equipment_abyss_stalker_pulse").IsSelectable, "cold restraint spends battle allowance");
        Advance(f, 60); _test.False(f.Enemy.HasStatusEffect("restrained"), "restraint expires");
        using var saved = new Fixture(content, "abyss_stalker_set", 20);
        using (saved.Runtime.IssueCommand(saved.Unit("equipment_abyss_stalker_pulse", saved.Enemy))) { }
        _test.False(saved.Enemy.HasStatusEffect("restrained"), "successful save prevents restraint");
    }
    private void Star(ContentSnapshot content)
    {
        using var f = new Fixture(content, "star_gazer_set", extraTargets: true);
        var option = f.Runtime.GetPredeterminedRollOptions().Single(o => o.OptionId.StartsWith("fixed:"));
        _test.Eq(option.NaturalRoll, 15, "production omen uses natural 15");
        var command = new BattleCommand { CommandKind = BattleCommandKind.PrepareRoll, unit_id = f.Actor.unit_id,
            target_unit_id = f.Actor.unit_id };
        command.SetPredeterminedRollSelection(new(option.OptionId, PredeterminedCheckKind.Attack));
        _test.True(f.Runtime.PreviewCommand(command).allowed, "omen previews");
        _test.Eq(f.Runtime.GetPredeterminedRollAssignments(f.Actor.unit_id).Count, 0, "preview does not assign omen");
        using (f.Runtime.IssueCommand(command)) { }
        _test.Eq(f.Runtime.GetPredeterminedRollAssignments(f.Actor.unit_id).Single().NaturalRoll, 15, "commit assigns natural 15");
        using (var hit = new BattleHitResolver())
        {
            var result = hit.ResolveAttackMetadata(f.Actor, f.Enemy,
                new AttackCheckInput(requiredRoll: 16, naturalOneAutoMiss: true, naturalTwentyAutoHit: true, critThreshold: 20),
                new AttackContext(new[] { 1, 1 }) { BattleState = f.State });
            _test.Eq(result.HitRoll, 15, "actual attack consumes the assigned natural roll");
            _test.False(result.AttackSuccess, "natural 15 does not guarantee a hit");
            _test.Eq(f.Runtime.GetPredeterminedRollAssignments(f.Actor.unit_id).Count, 0, "actual check consumes omen");
        }
        f.Begin(); _test.False(f.Runtime.GetPredeterminedRollOptions().Single(o => o.OptionId.StartsWith("fixed:")).IsAvailable, "omen spends daily allowance");
        var meteor = f.Ground("equipment_star_gazer_cataclysm", f.Enemy.GetAnchorCoord());
        int hp = f.Enemy.GetCurrentHp(); int hp2 = f.ExtraEnemy.GetCurrentHp(); int outside = f.OutsideEnemy.GetCurrentHp(); int own = f.Actor.GetCurrentHp();
        _test.True(f.Runtime.PreviewCommand(meteor).allowed, "meteor previews");
        _test.Eq(f.Enemy.GetCurrentHp(), hp, "meteor preview is pure");
        using (f.Runtime.IssueCommand(meteor)) { }
        _test.True(f.Enemy.GetCurrentHp() < hp, "meteor damages enemy in radius");
        _test.True(f.ExtraEnemy.GetCurrentHp() < hp2, "meteor damages second enemy in radius");
        _test.Eq(f.OutsideEnemy.GetCurrentHp(), outside, "meteor excludes enemy outside radius");
        _test.Eq(f.Actor.GetCurrentHp(), own, "meteor excludes allied caster in radius");
        f.Begin(); _test.False(f.Entry("equipment_star_gazer_cataclysm").IsSelectable, "meteor spends daily allowance");
    }
    private void Chaos(ContentSnapshot content)
    {
        using var f = new Fixture(content, "chaos_herald_set");
        var cmd = f.Unit("equipment_chaos_herald_cataclysm", f.Enemy);
        int hp = f.Enemy.GetCurrentHp();
        var preview = f.Runtime.PreviewCommand(cmd);
        _test.True(preview.allowed, "chaos previews");
        _test.Eq(preview.SaveBranchPreviewTyped?.Kind ?? "", new StringName("weighted_status_on_save_failure"),
            "canonical preview exposes random control branches");
        _test.Eq(f.Enemy.GetCurrentHp(), hp, "chaos preview does not damage");
        using (var resolver = new FixedSaveResolver(1))
        {
            var effect = content.Skills[new StringName("equipment_chaos_herald_cataclysm")].CombatProfile.EffectDefinitions.Single();
            var damage = resolver.PreviewDamageEffectTyped(f.Actor, f.Enemy, effect,
                DamageResolutionContext.ForSkill("equipment_chaos_herald_cataclysm"));
            var outcomes = damage.SaveEstimate.SaveFailureStatusOutcomes;
            _test.Eq(outcomes.Count, 3, "canonical damage preview exposes three outcomes");
            _test.Eq(outcomes.Sum(o => o.ConditionalProbabilityBasisPoints), 10000, "conditional probabilities sum to 100 percent");
            _test.Eq(outcomes.Sum(o => o.ApplicationProbabilityBasisPoints), damage.SaveEstimate.SaveFailureProbabilityBasisPoints,
                "application probabilities sum to failure chance");
            _test.True(outcomes.All(o => o.ConditionalProbabilityBasisPoints >= 3333 && o.ConditionalProbabilityBasisPoints <= 3334),
                "three outcomes are equally weighted within basis-point rounding");
        }
        _test.Eq(f.Enemy.GetSortedStatusEffectIdsTyped().Count, 0, "chaos preview does not pick a status");
        using (f.Runtime.IssueCommand(cmd)) { }
        _test.True(f.Enemy.GetCurrentHp() < hp, "chaos damages enemy");
        _test.True(f.Enemy.HasStatusEffect("chaos_herald_dazzled") || f.Enemy.HasStatusEffect("staggered") || f.Enemy.HasStatusEffect("chaos_herald_shocked"), "failed save applies one typed random status");
        f.Begin(); _test.False(f.Entry("equipment_chaos_herald_cataclysm").IsSelectable, "chaos spends daily allowance");
        Advance(f, 60);
        _test.False(f.Enemy.HasStatusEffect("chaos_herald_dazzled") || f.Enemy.HasStatusEffect("staggered") || f.Enemy.HasStatusEffect("chaos_herald_shocked"), "chaos status expires");
        using var saved = new Fixture(content, "chaos_herald_set", 20);
        using (saved.Runtime.IssueCommand(saved.Unit("equipment_chaos_herald_cataclysm", saved.Enemy))) { }
        _test.False(saved.Enemy.HasStatusEffect("chaos_herald_dazzled") || saved.Enemy.HasStatusEffect("staggered") || saved.Enemy.HasStatusEffect("chaos_herald_shocked"), "successful save prevents random control");
    }

    private static void Advance(Fixture f, int elapsed)
    {
        foreach (var unit in f.State.GetUnitsTyped()) unit.SetActionThresholdTyped(1_000_000);
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(f.Runtime, batch, BattleEffectOrigin.Timeline("timeline_tick"),
            () => f.Runtime._timeline_driver.ApplyTimelineStep(batch, elapsed));
    }

    private sealed partial class FixedSaveResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal FixedSaveResolver(int roll) { _roll = roll; }
        internal override AttackEffectResolutionResult ResolveAttackEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, AttackCheckInput attackCheck, AttackContext attackContext)
        {
            attackContext ??= new AttackContext();
            for (int index = 0; index < 4; index++) attackContext.AddSaveRollOverride(_roll);
            return base.ResolveAttackEffects(source, target, effects, attackCheck, attackContext);
        }
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context) =>
            base.ResolveEffects(source, target, effects, (context ?? DamageResolutionContext.Empty())
                .WithSaveRollOverrides(new[] { _roll, _roll, _roll, _roll }));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly ContentSnapshot _content;
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Enemy;
        internal readonly BattleUnitState ExtraEnemy;
        internal readonly BattleUnitState OutsideEnemy;
        private bool _started;

        internal Fixture(ContentSnapshot content, StringName setId, int saveRoll = 1, bool extraTargets = false)
        {
            _content = content;
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "set_test_actor", display_name = "Test",
                progression = new UnitProgress { unit_id = "set_test_actor", character_level = 20 }, equipment_state = new() };
            foreach (StringName id in content.GearSets[setId].MemberItemIds)
            {
                var item = content.Items[id];
                var slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                    EquipmentInstanceState.CreateInstance(id, "set-test:" + id));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, content.Skills, content.Professions, content.Achievements, content.Items,
                content.Quests, content.Traits, null, new ProgressionIdentityCatalogData(), content.GearSets);
            Runtime.setup(_characters, content.Skills, enemy_ai_brains: content.EnemyBrains, item_defs: content.Items,
                trait_defs: content.Traits, equipment_ability_bindings: content.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedSaveResolver(saveRoll));
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(15));
            Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Actor.SetAnchorCoord(new(1, 2)); Actor.faction_id = "player"; Actor.control_mode = "manual";
            Actor.attribute_snapshot.SetValue("intelligence", 16); Actor.attribute_snapshot.SetValue("intelligence_modifier", 3);
            Actor.attribute_snapshot.SetValue("hp_max", 300); Actor.attribute_snapshot.SetValue("armor_class", 10); Actor.SetCurrentHp(300);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Actor);
            Actor.SetNaturalWeaponProjectionTyped("set_test_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("set_test_enemy", "enemy", new(2, 2), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Enemy); Enemy.attribute_snapshot.SetValue("armor_class", 10);
            State = BattleTestFixture.BuildFlatState("sets_48_50_runtime", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            if (extraTargets)
            {
                ExtraEnemy = BattleTestFixture.BuildUnit("set_test_extra", "enemy", new(3, 2), currentHp: 1000);
                OutsideEnemy = BattleTestFixture.BuildUnit("set_test_outside", "enemy", new(5, 2), currentHp: 1000);
                BonusStepRuntimeFixture.EnsureCombatAttributes(ExtraEnemy);
                BonusStepRuntimeFixture.EnsureCombatAttributes(OutsideEnemy);
            }
            BattleTestFixture.InstallUnits(State, new[] { Actor }, extraTargets ? new[] { Enemy, ExtraEnemy, OutsideEnemy } : new[] { Enemy });
            Runtime.SetupStateForTests(State);
            Begin();
        }
        internal void Begin()
        {
            if (_started) Runtime.OnEquipmentActivationEnded(Actor);
            Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges(); Actor.SetCurrentAp(6);
            Actor.SetCurrentStamina(100); Actor.SetCurrentMovePoints(5);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);
            _started = true;
        }
        internal BattleAvailableSkillEntry Entry(StringName skill) => new BattleSkillAvailabilityService(
            _content.Skills, _content.EquipmentAbilityBindings, _content.Items).BuildView(new BattleSkillAvailabilityQuery
            { User = Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true, Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                BattleState = State, WorldStep = State.GetEnvironmentSnapshot().WorldStep }).SkillEntries.Single(x => x.EntryRef.SkillId == skill);
        internal BattleCommand Unit(StringName skill, BattleUnitState target) => WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Actor, target, Entry(skill), skill);
        internal BattleCommand Ground(StringName skill, Vector2I target) => new() { CommandKind = BattleCommandKind.Skill,
            unit_id = Actor.unit_id, skill_entry_id = Entry(skill).EntryRef.SkillEntryId, skill_id = skill, target_coord = target };
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
