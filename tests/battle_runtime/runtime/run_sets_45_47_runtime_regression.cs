using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_sets_45_47_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            SoulHarvest(content);
            SoulHarvestRejectsFriendlyAndPreventedDeaths(content);
            SoulRelease(content);
            ChronoControl(content);
            ChronoDefense(content);
            DreamSleep(content);
            DreamInvasion(content);
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Sets 45–47 production battle regression")); }
    }

    private void SoulHarvest(ContentSnapshot content)
    {
        using var f = new Fixture(content, "soul_reaper_set");
        f.Actor.SetCurrentHp(200);
        var ordinary = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Enemy);
        _test.True(f.Runtime.PreviewCommand(ordinary).allowed, "soul ordinary attack previews");
        using (f.Runtime.IssueCommand(ordinary)) { }
        _test.Eq(f.Actor.GetCurrentHp(), 200, "nonlethal damage cannot harvest a soul");
        f.Begin(); f.Enemy.SetCurrentHp(1);
        var lethal = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Enemy);
        _test.True(f.Runtime.PreviewCommand(lethal).allowed, "soul killing attack previews");
        _test.Eq(f.Actor.GetCurrentHp(), 200, "kill preview cannot heal the live owner");
        using (f.Runtime.IssueCommand(lethal)) { }
        int healed = f.Actor.GetCurrentHp();
        _test.True(healed >= 202 && healed <= 212, "actual kill harvests precisely one bounded 2D6 heal");
        f.Begin(); f.Other.SetCurrentHp(1);
        using (f.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Other))) { }
        _test.Eq(f.Actor.GetCurrentHp(), healed, "second kill during 120 TU cooldown cannot heal");
        Advance(f, 120); f.Begin(); f.Third.SetCurrentHp(1);
        using (f.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Third))) { }
        _test.True(f.Actor.GetCurrentHp() > healed, "harvest becomes available after 120 TU");
        foreach (var tag in new StringName[] { "construct", "elemental", "ooze" })
        {
            using var blocked = new Fixture(content, "soul_reaper_set");
            blocked.Actor.SetCurrentHp(200); blocked.Enemy.SetCurrentHp(1);
            blocked.Enemy.ReplaceCreatureTypeTagsTyped(new[] { tag });
            using (blocked.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(blocked.Actor, blocked.Enemy))) { }
            _test.Eq(blocked.Actor.GetCurrentHp(), 200, $"{tag} cannot provide a harvest heal");
        }
    }

    private void SoulHarvestRejectsFriendlyAndPreventedDeaths(ContentSnapshot content)
    {
        using (var friendly = new Fixture(content, "soul_reaper_set"))
        {
            friendly.Actor.SetCurrentHp(200);
            friendly.Enemy.faction_id = friendly.Actor.faction_id;
            friendly.Enemy.SetCurrentHp(1);
            using var batch = new BattleEventBatch();
            using var boundary = friendly.Runtime.BeginReactionBoundary(batch);
            var context = DamageResolutionContext.Empty().WithBattleState(friendly.State)
                .WithDamageApplicationHookContext(batch, BattleEffectOrigin.PlayerCommand());
            friendly.Runtime.GetDamageResolver().ResolveEffects(friendly.Actor, friendly.Enemy,
                new[] { TestSkillDefinitionProjection.BuildEffect("damage", effectTargetTeamFilter: "any",
                    power: 100, damageTag: "physical_slash") }, context);
            boundary.Complete();
            _test.False(friendly.Enemy.IsAlive(), "controlled canonical friendly-fire damage actually kills its target");
            _test.Eq(friendly.Actor.GetCurrentHp(), 200, "same-faction fatal damage cannot harvest a soul");
        }
        using var saved = new Fixture(content, "soul_reaper_set");
        saved.Actor.SetCurrentHp(200); saved.Enemy.SetCurrentHp(1);
        saved.Enemy.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "death_ward", source_unit_id = saved.Enemy.unit_id,
            source_skill_id = "warrior_last_stand", source_skill_level = 7,
            death_prevention_priority = 1000, power = 1, stacks = 1, duration = -1,
        });
        var command = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(saved.Actor, saved.Enemy);
        _test.True(saved.Runtime.PreviewCommand(command).allowed, "warded target still accepts a legal attack preview");
        _test.Eq(saved.Actor.GetCurrentHp(), 200, "fatal-protection preview cannot grant live harvest healing");
        using (saved.Runtime.IssueCommand(command)) { }
        _test.True(saved.Enemy.IsAlive(), "canonical death prevention actually saves the otherwise lethal target");
        _test.True(saved.Enemy.GetCurrentHp() > 0, "last stand resolves positive HP before harvest eligibility");
        _test.Eq(saved.Actor.GetCurrentHp(), 200, "prevented death cannot grant a harvest heal");
        saved.Begin(); saved.Other.SetCurrentHp(1);
        using (saved.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(saved.Actor, saved.Other))) { }
        _test.True(saved.Actor.GetCurrentHp() > 200, "prevented death does not consume the harvest cooldown");
    }

    private void SoulRelease(ContentSnapshot content)
    {
        using var f = new Fixture(content, "soul_reaper_set");
        var command = f.Ground("equipment_soul_reaper_release", f.Enemy.GetAnchorCoord());
        int hp = f.Enemy.GetCurrentHp(), ap = f.Actor.GetCurrentAp();
        _test.True(f.Runtime.PreviewCommand(command).allowed, "soul release uses canonical area preview");
        _test.Eq(f.Enemy.GetCurrentHp(), hp, "release preview is pure");
        using (f.Runtime.IssueCommand(command)) { }
        int damage = hp - f.Enemy.GetCurrentHp();
        _test.Eq(damage, 18, "failed constitution save takes fixed-maximum 3D6 negative damage");
        _test.Eq(f.Actor.GetCurrentAp(), ap - 2, "release pays 2 AP");
        f.Begin(); _test.False(f.Entry("equipment_soul_reaper_release").IsSelectable, "release spends daily quota");
        using var resisted = new Fixture(content, "soul_reaper_set", 20);
        hp = resisted.Enemy.GetCurrentHp();
        using (resisted.Runtime.IssueCommand(resisted.Ground("equipment_soul_reaper_release", resisted.Enemy.GetAnchorCoord()))) { }
        _test.Eq(hp - resisted.Enemy.GetCurrentHp(), damage / 2, "successful constitution save halves release");
    }

    private void ChronoControl(ContentSnapshot content)
    {
        using var f = new Fixture(content, "chrono_walker_set");
        _test.Eq(f.Actor.GetActionProgressTyped(), 5, "time prediction adds five opening action progress");
        var slow = f.Unit("equipment_chrono_walker_slow", f.Enemy);
        int ap = f.Actor.GetCurrentAp();
        int moveCost = f.Runtime._movement_service.GetMoveCostForUnitTarget(f.Enemy, new Vector2I(3, 2));
        _test.True(f.Runtime.PreviewCommand(slow).allowed, "time slow previews");
        _test.False(f.Enemy.HasStatusEffect("slow"), "slow preview does not apply status");
        using (f.Runtime.IssueCommand(slow)) { }
        _test.True(f.Enemy.HasStatusEffect("slow"), "failed will save applies temporal slow");
        var status = f.Enemy.GetStatusEffect("slow");
        if (status != null)
        {
            _test.Eq(f.Runtime._movement_service.GetMoveCostForUnitTarget(f.Enemy, new Vector2I(3, 2)), moveCost + 1, "slow adds actual movement cost");
            _test.Eq(status.attack_roll_bonus, -1, "slow penalizes actual attack rolls");
        }
        _test.Eq(f.Actor.GetCurrentAp(), ap - 1, "slow pays one AP");
        f.Begin(); using (f.Runtime.IssueCommand(f.Unit("equipment_chrono_walker_slow", f.Enemy))) { }
        f.Begin(); _test.False(f.Entry("equipment_chrono_walker_slow").IsSelectable, "slow is limited to twice per battle");
        Advance(f, 60); _test.False(f.Enemy.HasStatusEffect("slow"), "temporal slow expires at 60 TU");
        using var resisted = new Fixture(content, "chrono_walker_set", 20);
        using (resisted.Runtime.IssueCommand(resisted.Unit("equipment_chrono_walker_slow", resisted.Enemy))) { }
        _test.False(resisted.Enemy.HasStatusEffect("slow"), "successful will save prevents slow");
    }

    private void ChronoDefense(ContentSnapshot content)
    {
        using var f = new Fixture(content, "chrono_walker_set");
        int capacity = f.Actor.GetMovePointCapacity();
        var glide = f.Unit("equipment_chrono_walker_glide", f.Actor);
        _test.True(f.Runtime.PreviewCommand(glide).allowed, "time glide previews");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.Actor), "glide preview cannot grant immunity");
        using (f.Runtime.IssueCommand(glide)) { }
        _test.Eq(f.Actor.GetMovePointCapacity(), capacity + 1, "time glide adds one movement capacity");
        _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Actor), "time glide grants actual opportunity immunity");
        f.Begin(); _test.False(f.Entry("equipment_chrono_walker_glide").IsSelectable, "glide is once per battle");
        Advance(f, 120);
        _test.Eq(f.Actor.GetMovePointCapacity(), capacity, "glide capacity expires at 120 TU");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.Actor), "glide immunity expires at 120 TU");
        f.Begin(); f.Actor.SetCurrentHp(200);
        var repair = f.Unit("equipment_chrono_walker_repair", f.Actor);
        int beforeAc = BattleEquipmentDefenseRules.ArmorClassBonus(f.State, f.Actor, f.Runtime.GetGridService());
        _test.True(f.Runtime.PreviewCommand(repair).allowed, "time repair previews");
        _test.Eq(f.Actor.GetCurrentHp(), 200, "repair preview cannot heal live owner");
        using (f.Runtime.IssueCommand(repair)) { }
        _test.Eq(f.Actor.GetCurrentHp(), 224, "time repair applies fixed-maximum 3D8 healing");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(f.State, f.Actor, f.Runtime.GetGridService()), beforeAc + 2, "time repair grants AC2");
        f.Begin(); _test.False(f.Entry("equipment_chrono_walker_repair").IsSelectable, "repair spends daily quota");
        Advance(f, 60);
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(f.State, f.Actor, f.Runtime.GetGridService()), beforeAc, "time repair AC expires after 60 TU");
        using var sourceLoss = new Fixture(content, "chrono_walker_set");
        using (sourceLoss.Runtime.IssueCommand(sourceLoss.Unit("equipment_chrono_walker_glide", sourceLoss.Actor))) { }
        using (sourceLoss.Runtime.IssueCommand(sourceLoss.Unit("equipment_chrono_walker_repair", sourceLoss.Actor))) { }
        sourceLoss.Unequip();
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(sourceLoss.Actor), "equipment removal immediately revokes source-bound time immunity");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(sourceLoss.State, sourceLoss.Actor, sourceLoss.Runtime.GetGridService()), 0, "equipment removal revokes source-bound time AC");
    }

    private void DreamSleep(ContentSnapshot content)
    {
        using var f = new Fixture(content, "dream_weaver_set");
        var sleep = f.Unit("equipment_dream_weaver_sleep", f.Enemy);
        _test.True(f.Runtime.PreviewCommand(sleep).allowed, "dream sleep previews");
        _test.False(f.Enemy.HasStatusEffect("sleeping"), "sleep preview is pure");
        using (f.Runtime.IssueCommand(sleep)) { }
        _test.True(f.Enemy.HasStatusEffect("sleeping"), "failed will save enters actual sleep");
        f.Begin(); using (f.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Enemy))) { }
        _test.False(f.Enemy.HasStatusEffect("sleeping"), "positive basic attack damage wakes target");
        _test.True(f.Enemy.HasStatusEffect("wakeful"), "waking creates formal wakeful protection");
        f.Begin(); using (f.Runtime.IssueCommand(f.Unit("equipment_dream_weaver_sleep", f.Enemy))) { }
        _test.False(f.Enemy.HasStatusEffect("sleeping"), "wakeful prevents immediate sleep chaining");
        f.Begin(); _test.False(f.Entry("equipment_dream_weaver_sleep").IsSelectable, "sleep is limited to twice per battle");
        using var resisted = new Fixture(content, "dream_weaver_set", 20);
        using (resisted.Runtime.IssueCommand(resisted.Unit("equipment_dream_weaver_sleep", resisted.Enemy))) { }
        _test.False(resisted.Enemy.HasStatusEffect("sleeping"), "successful will save prevents sleep");
        using var expired = new Fixture(content, "dream_weaver_set");
        using (expired.Runtime.IssueCommand(expired.Unit("equipment_dream_weaver_sleep", expired.Enemy))) { }
        Advance(expired, 120);
        _test.False(expired.Enemy.HasStatusEffect("sleeping"), "sleep naturally expires after 120 TU");
        _test.True(expired.Enemy.HasStatusEffect("wakeful"), "natural expiry also creates wakeful protection");
    }

    private void DreamInvasion(ContentSnapshot content)
    {
        using var f = new Fixture(content, "dream_weaver_set");
        var invasion = f.Unit("equipment_dream_weaver_invasion", f.Enemy);
        int hp = f.Enemy.GetCurrentHp(), ap = f.Actor.GetCurrentAp();
        _test.False(f.Runtime.PreviewCommand(invasion).allowed, "dream invasion rejects an awake target");
        using (f.Runtime.IssueCommand(invasion)) { }
        _test.Eq(f.Enemy.GetCurrentHp(), hp, "rejected invasion cannot damage");
        _test.Eq(f.Actor.GetCurrentAp(), ap, "rejected invasion cannot spend AP");
        _test.True(f.Entry("equipment_dream_weaver_invasion").IsSelectable, "rejected invasion preserves daily usage");
        using (f.Runtime.IssueCommand(f.Unit("equipment_dream_weaver_sleep", f.Enemy))) { }
        _test.True(f.Runtime.PreviewCommand(invasion).allowed, "dream invasion previews a sleeping target");
        _test.True(f.Enemy.HasStatusEffect("sleeping"), "invasion preview preserves actual sleep");
        using (f.Runtime.IssueCommand(invasion)) { }
        _test.Eq(hp - f.Enemy.GetCurrentHp(), 24, "failed will save takes fixed-maximum 3D8 psychic");
        _test.False(f.Enemy.HasStatusEffect("sleeping"), "invasion damage wakes target");
        _test.True(f.Enemy.HasStatusEffect("wakeful"), "invasion damage creates wakeful protection");
        f.Begin(); _test.False(f.Entry("equipment_dream_weaver_invasion").IsSelectable, "invasion spends daily usage");
        using var resisted = new Fixture(content, "dream_weaver_set", 20);
        resisted.Enemy.SetStatusEffect(new BattleStatusEffectState { status_id = "sleeping", duration = 120, stacks = 1, break_on_positive_damage = true });
        hp = resisted.Enemy.GetCurrentHp();
        using (resisted.Runtime.IssueCommand(resisted.Unit("equipment_dream_weaver_invasion", resisted.Enemy))) { }
        _test.Eq(hp - resisted.Enemy.GetCurrentHp(), 12, "successful will save halves invasion");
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
        internal readonly BattleUnitState Other;
        internal readonly BattleUnitState Third;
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
            Actor.attribute_snapshot.SetValue("spell_proficiency_bonus", 4);
            Actor.attribute_snapshot.SetValue("hp_max", 300); Actor.attribute_snapshot.SetValue("armor_class", 10); Actor.SetCurrentHp(300);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Actor);
            Actor.SetNaturalWeaponProjectionTyped("set_test_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("set_test_enemy", "enemy", new(2, 2), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Enemy); Enemy.attribute_snapshot.SetValue("armor_class", 10);
            State = BattleTestFixture.BuildFlatState("sets_45_47_runtime", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            Other = BattleTestFixture.BuildUnit("set_other_enemy", "enemy", new(1, 3), currentHp: 1000);
            Third = BattleTestFixture.BuildUnit("set_third_enemy", "enemy", new(0, 2), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Other); BonusStepRuntimeFixture.EnsureCombatAttributes(Third);
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Enemy, Other, Third });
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
        internal void Unequip()
        {
            Actor.SetEquipmentView(new EquipmentState());
            Runtime._unit_factory.RefreshEquipmentProjection(Actor);
            Runtime.ReconcileEquipmentTemporalState();
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
