using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_sets_36_40_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            RedFox(content);
            GreenViper(content);
            Butterfly(content);
            Amethyst(content);
            BlackIron(content);
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Sets 36–40 production battle regression")); }
    }

    private void RedFox(ContentSnapshot content)
    {
        using (var front = new Fixture(content, "red_fox_set"))
        using (var rear = new Fixture(content, "red_fox_set"))
        {
            front.Enemy.SetFacing(BattleFacing.West);
            rear.Enemy.SetFacing(BattleFacing.East);
            var frontCommand = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(front.Actor, front.Enemy);
            var rearCommand = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(rear.Actor, rear.Enemy);
            _test.True(front.Runtime.PreviewCommand(frontCommand).allowed, "front basic attack previews");
            _test.True(rear.Runtime.PreviewCommand(rearCommand).allowed, "rear basic attack previews");
            using (front.Runtime.IssueCommand(frontCommand)) { }
            using (rear.Runtime.IssueCommand(rearCommand)) { }
            int frontDamage = 1000 - front.Enemy.GetCurrentHp();
            int rearDamage = 1000 - rear.Enemy.GetCurrentHp();
            _test.Eq(rearDamage - frontDamage, 6, "rear attack adds one fixed-maximum 1D6 piercing die");
        }
        using var f = new Fixture(content, "red_fox_set");
        var step = f.Ground("equipment_red_fox_step", new Vector2I(1, 3));
        int ap = f.Actor.GetCurrentAp();
        _test.True(f.Runtime.PreviewCommand(step).allowed, "fox step previews a free visible cell");
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(1, 2), "step preview preserves position");
        _test.Eq(f.Actor.GetCurrentAp(), ap, "step preview preserves AP");
        using (f.Runtime.IssueCommand(step)) { }
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(1, 3), "step moves on commit");
        _test.Eq(f.Actor.GetCurrentAp(), ap - 1, "step pays 1 AP");
        var veil = f.Unit("equipment_red_fox_veil", f.Actor);
        _test.True(f.Runtime.PreviewCommand(veil).allowed, "fox veil previews");
        using (f.Runtime.IssueCommand(veil)) { }
        _test.True(BattleConcealmentRules.IsInvisible(f.Actor), "fox veil grants actual invisibility");
        _test.False(f.Runtime.PreviewCommand(veil).allowed, "fox veil cannot be repeated immediately");
    }

    private void GreenViper(ContentSnapshot content)
    {
        using (var clean = new Fixture(content, "green_viper_set"))
        using (var poisoned = new Fixture(content, "green_viper_set"))
        {
            poisoned.Enemy.SetStatusEffect(new BattleStatusEffectState { status_id = "poisoned", duration = 120, stacks = 1 });
            var cleanCommand = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(clean.Actor, clean.Enemy);
            var poisonCommand = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(poisoned.Actor, poisoned.Enemy);
            BattlePreview cleanPreview = clean.Runtime.PreviewCommand(cleanCommand);
            BattlePreview poisonedPreview = poisoned.Runtime.PreviewCommand(poisonCommand);
            _test.True(cleanPreview.allowed, "viper clean-target basic attack previews");
            _test.True(poisonedPreview.allowed, "viper poisoned-target basic attack previews");
            _test.True(cleanPreview.DamagePreviewTyped.HasValue && poisonedPreview.DamagePreviewTyped.HasValue,
                "Both poison eligibility branches expose canonical damage ranges.");
            if (cleanPreview.DamagePreviewTyped is { } cleanRange && poisonedPreview.DamagePreviewTyped is { } poisonedRange)
                _test.Eq(poisonedRange.MaxDamage - cleanRange.MaxDamage, 6,
                    "Canonical preview preserves the additional 1D6 alongside the 1D4 poison pool.");
            using (clean.Runtime.IssueCommand(cleanCommand)) { }
            using (poisoned.Runtime.IssueCommand(poisonCommand)) { }
            int cleanDamage = 1000 - clean.Enemy.GetCurrentHp();
            int poisonedDamage = 1000 - poisoned.Enemy.GetCurrentHp();
            _test.Eq(cleanDamage, 8, "clean target receives fixed-maximum 1D4 weapon and 1D4 poison");
            _test.Eq(poisonedDamage - cleanDamage, 6, "target poisoned at command start receives additional 1D6 poison");
        }
        using var f = new Fixture(content, "green_viper_set");
        var domain = f.Unit("equipment_green_viper_domain", f.Actor);
        int hp = f.Enemy.GetCurrentHp();
        _test.True(f.Runtime.PreviewCommand(domain).allowed, "viper domain previews");
        _test.Eq(f.Enemy.GetCurrentHp(), hp, "viper preview does not damage enemy");
        using (f.Runtime.IssueCommand(domain)) { }
        _test.True(f.Enemy.GetCurrentHp() < hp, "viper domain applies real initial poison damage");
        f.Begin();
        _test.False(f.Entry("equipment_green_viper_domain").IsSelectable, "viper domain spends daily allowance");
    }

    private void Butterfly(ContentSnapshot content)
    {
        using var f = new Fixture(content, "golden_butterfly_set");
        var command = f.Unit("equipment_golden_butterfly_bewilder", f.Enemy);
        _test.True(f.Runtime.PreviewCommand(command).allowed, "butterfly confusion previews");
        _test.False(f.Enemy.HasStatusEffect("golden_butterfly_confusion"), "confusion preview is pure");
        using (f.Runtime.IssueCommand(command)) { }
        _test.True(f.Enemy.HasStatusEffect("golden_butterfly_confusion"), "failed save applies confusion");
        f.Begin();
        _test.False(f.Entry("equipment_golden_butterfly_phantasmal_cage").IsSelectable, "butterfly actions share daily allowance");
        using var resisted = new Fixture(content, "golden_butterfly_set", 20);
        using (resisted.Runtime.IssueCommand(resisted.Unit("equipment_golden_butterfly_bewilder", resisted.Enemy))) { }
        _test.False(resisted.Enemy.HasStatusEffect("golden_butterfly_confusion"), "successful will save prevents confusion");
        using var cage = new Fixture(content, "golden_butterfly_set");
        using (cage.Runtime.IssueCommand(cage.Unit("equipment_golden_butterfly_phantasmal_cage", cage.Enemy))) { }
        _test.True(cage.Enemy.HasStatusEffect("stunned"), "failed cage save applies stun");
        cage.Begin();
        _test.False(cage.Entry("equipment_golden_butterfly_bewilder").IsSelectable, "cage also spends the shared daily pool");
        Advance(cage, 60);
        _test.False(cage.Enemy.HasStatusEffect("stunned"), "stun ends naturally after 60 TU");
        _test.True(cage.Enemy.HasStatusEffect("frightened"), "natural stun expiry applies fear");
        Advance(cage, 60);
        _test.False(cage.Enemy.HasStatusEffect("frightened"), "fear ends after its 60 TU duration");
    }

    private void Amethyst(ContentSnapshot content)
    {
        using var f = new Fixture(content, "amethyst_psychic_set");
        var normalCommand = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = f.Actor.unit_id,
            skill_id = "mage_color_spray", target_coord = f.Enemy.GetAnchorCoord() };
        var normalCast = f.Runtime.CaptureEquipmentInsightCommandCast(f.Actor, normalCommand);
        var psychicEffect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "psychic", power: 1);
        _test.True(normalCast.IsSpell, "ordinary color spray is classified as a spell");
        _test.Eq(normalCast.SaveBonus(psychicEffect), 1, "three-piece amethyst increases ordinary psychic spell DC");
        var command = f.Unit("equipment_amethyst_psychic_mind_spike", f.Enemy);
        var equipmentCast = f.Runtime.CaptureEquipmentInsightCommandCast(f.Actor, command);
        _test.False(equipmentCast.IsSpell, "equipment action does not inherit ordinary spell DC modifiers");
        _test.Eq(equipmentCast.SaveBonus(psychicEffect), 0, "mind spike keeps its equipment caster DC");
        int hp = f.Enemy.GetCurrentHp();
        _test.True(f.Runtime.PreviewCommand(command).allowed, "mind spike previews");
        _test.Eq(f.Enemy.GetCurrentHp(), hp, "mind spike preview does not damage");
        using (f.Runtime.IssueCommand(command)) { }
        _test.True(f.Enemy.GetCurrentHp() < hp, "mind spike deals psychic damage on commit");
        f.Begin();
        _test.False(f.Entry("equipment_amethyst_psychic_mind_spike").IsSelectable, "mind spike is limited per battle");
        using var failed = new Fixture(content, "amethyst_psychic_set");
        int initial = failed.Enemy.GetCurrentHp();
        using (failed.Runtime.IssueCommand(failed.Unit("equipment_amethyst_psychic_mental_break", failed.Enemy))) { }
        int full = initial - failed.Enemy.GetCurrentHp();
        _test.True(full > 0, "failed save takes mental break damage");
        _test.True(failed.Enemy.HasStatusEffect("frightened"), "failed mental break save applies fear");
        using var success = new Fixture(content, "amethyst_psychic_set", 20);
        initial = success.Enemy.GetCurrentHp();
        using (success.Runtime.IssueCommand(success.Unit("equipment_amethyst_psychic_mental_break", success.Enemy))) { }
        _test.Eq(initial - success.Enemy.GetCurrentHp(), full / 2, "successful save halves the same fixed-roll damage");
        _test.False(success.Enemy.HasStatusEffect("frightened"), "successful mental break save prevents fear");
    }

    private void BlackIron(ContentSnapshot content)
    {
        using var f = new Fixture(content, "black_iron_warlock_set");
        f.Actor.SetCurrentHp(200);
        var command = f.Unit("equipment_black_iron_warlock_siphon", f.Enemy);
        int hp = f.Enemy.GetCurrentHp();
        _test.True(f.Runtime.PreviewCommand(command).allowed, "siphon previews");
        _test.Eq(f.Actor.GetCurrentHp(), 200, "siphon preview does not heal");
        using (f.Runtime.IssueCommand(command)) { }
        _test.True(f.Enemy.GetCurrentHp() < hp, "siphon damages the target");
        _test.True(f.Actor.GetCurrentHp() > 200, "siphon heals from actual damage");
        f.Begin();
        using (f.Runtime.IssueCommand(f.Unit("equipment_black_iron_warlock_siphon", f.Enemy))) { }
        f.Begin();
        _test.False(f.Entry("equipment_black_iron_warlock_siphon").IsSelectable, "siphon is limited to twice per battle");
        using var bloodless = new Fixture(content, "black_iron_warlock_set");
        bloodless.Enemy.ReplaceCreatureTypeTagsTyped(new StringName[] { "undead" });
        bloodless.Actor.SetCurrentHp(200);
        using (bloodless.Runtime.IssueCommand(bloodless.Unit("equipment_black_iron_warlock_siphon", bloodless.Enemy))) { }
        _test.True(bloodless.Actor.GetCurrentHp() < 200, "undead causes backlash instead of healing");
        using var domain = new Fixture(content, "black_iron_warlock_set");
        int enemyHp = domain.Enemy.GetCurrentHp();
        using (domain.Runtime.IssueCommand(domain.Unit("equipment_black_iron_warlock_domain", domain.Actor))) { }
        int first = domain.Enemy.GetCurrentHp();
        _test.True(first < enemyHp, "black iron domain damages at activation");
        Advance(domain, 60);
        int second = domain.Enemy.GetCurrentHp();
        _test.True(second < first, "black iron domain damages at TU60");
        Advance(domain, 60);
        Advance(domain, 60);
        _test.Eq(domain.Enemy.GetCurrentHp(), second, "expired domain cannot tick again");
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
        private bool _started;

        internal Fixture(ContentSnapshot content, StringName setId, int saveRoll = 1)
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
            State = BattleTestFixture.BuildFlatState("sets_36_40_runtime", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Enemy });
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
