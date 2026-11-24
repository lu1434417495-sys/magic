using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_sets_41_44_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            Solar(content); Void(content); Nature(content); Rune(content);
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { RequestTestExit(_test.Finish("Sets 41–44 production battle regression")); }
    }
    private void Solar(ContentSnapshot content)
    {
        using var f = new Fixture(content, "solar_paladin_set");
        using var weak = new Fixture(content, "solar_paladin_set");
        foreach (StringName slot in new StringName[] { "head", "body", "feet", "cloak", "necklace", "ring_2", "special_trinket" }) weak.Remove(slot);
        using (f.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Enemy))) { }
        using (weak.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(weak.Actor, weak.Enemy))) { }
        _test.Eq(weak.Enemy.GetCurrentHp() - f.Enemy.GetCurrentHp(), 4, "four pieces add one fixed-roll 1D4 radiant to melee weapon damage");
        f.Begin();
        int hp = f.Enemy.GetCurrentHp();
        var light = f.Unit("equipment_solar_paladin_ray", f.Enemy);
        _test.True(f.Runtime.PreviewCommand(light).allowed, "solar ray previews");
        _test.Eq(f.Enemy.GetCurrentHp(), hp, "ray preview is pure");
        using (f.Runtime.IssueCommand(light)) { }
        _test.True(f.Enemy.GetCurrentHp() < hp, "solar ray deals damage");
        f.Begin();
        _test.False(f.Entry("equipment_solar_paladin_ray").IsSelectable, "solar ray is once per battle");
        var guard = f.Unit("equipment_solar_paladin_guard", f.Actor);
        _test.True(f.Runtime.PreviewCommand(guard).allowed, "solar protection previews");
        _test.Eq(BattleTemporaryHitPointService.Read(f.Actor, 0).Remaining, 0, "preview grants no temporary HP");
        using (f.Runtime.IssueCommand(guard)) { }
        _test.True(BattleTemporaryHitPointService.Read(f.Actor, 0).Remaining > 0, "solar protection grants temporary HP");
        f.Begin();
        _test.False(f.Entry("equipment_solar_paladin_guard").IsSelectable, "solar protection spends daily use");
        Advance(f, 120);
        _test.Eq(BattleTemporaryHitPointService.Read(f.Actor, 120).Remaining, 0, "solar protection expires");
        using var removed = new Fixture(content, "solar_paladin_set");
        using (removed.Runtime.IssueCommand(removed.Unit("equipment_solar_paladin_guard", removed.Actor))) { }
        _test.True(removed.Actor.HasStatusEffect("solar_paladin_guard"), "guard status applied");
        _test.True(BattleTemporaryHitPointService.Read(removed.Actor, 0).Remaining > 0, "guard pool exists before source removal");
        removed.Remove("badge");
        _test.False(removed.Actor.HasStatusEffect("solar_paladin_guard"), "guard status removed with source");
        _test.Eq(BattleTemporaryHitPointService.Read(removed.Actor, 0).Remaining, 0, "source-bound guard pool removed with source");
    }
    private void Void(ContentSnapshot content)
    {
        using var f = new Fixture(content, "void_warden_set");
        var step = f.Ground("gear_set_void_warden_step", new Vector2I(1, 3));
        _test.True(f.Runtime.PreviewCommand(step).allowed, "void step previews");
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(1, 2), "preview does not move");
        using (f.Runtime.IssueCommand(step)) { }
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(1, 3), "void step commits");
        f.Begin();
        _test.False(f.Entry("gear_set_void_warden_step").IsSelectable, "void step spends daily use");
        using var push = new Fixture(content, "void_warden_set");
        int psychicHp = push.Actor.GetCurrentHp();
        push.Runtime.GetDamageResolver().ResolveEffects(push.Enemy, push.Actor,
            new[] { TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "psychic", power: 20) },
            DamageResolutionContext.Empty().WithBattleState(push.State).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect));
        _test.Eq(psychicHp - push.Actor.GetCurrentHp(), 10, "void resistance halves psychic damage");
        SetNextSave(push, 1);
        var before = push.Enemy.GetAnchorCoord();
        using (push.Runtime.IssueCommand(push.Unit("equipment_void_warden_fault", push.Enemy))) { }
        _test.True(push.Enemy.GetAnchorCoord() != before, "failed save applies void push");
        using var fail = new Fixture(content, "void_warden_set", 20);
        SetNextSave(fail, 20);
        var pos = fail.Enemy.GetAnchorCoord();
        using (fail.Runtime.IssueCommand(fail.Unit("equipment_void_warden_fault", fail.Enemy))) { }
        _test.Eq(fail.Enemy.GetAnchorCoord(), pos, "successful save resists void push");
    }
    private void Nature(ContentSnapshot content)
    {
        using var f = new Fixture(content, "nature_warden_set");
        f.Actor.SetCurrentHp(200);
        var heal = f.Unit("equipment_nature_warden_touch", f.Actor);
        _test.True(f.Runtime.PreviewCommand(heal).allowed, "nature touch previews");
        _test.Eq(f.Actor.GetCurrentHp(), 200, "healing preview is pure");
        using (f.Runtime.IssueCommand(heal)) { }
        _test.True(f.Actor.GetCurrentHp() > 200, "nature touch heals");
        f.Begin();
        var bind = f.Unit("equipment_nature_warden_bind", f.Enemy);
        _test.True(f.Runtime.PreviewCommand(bind).allowed, "nature bind previews");
        _test.False(f.Enemy.HasStatusEffect("restrained"), "preview does not bind");
        using (f.Runtime.IssueCommand(bind)) { }
        _test.True(f.Enemy.HasStatusEffect("restrained"), "failed save binds target");
        f.Begin();
        _test.False(f.Entry("equipment_nature_warden_bind").IsSelectable, "bind spends battle use");
        Advance(f, 60);
        _test.False(f.Enemy.HasStatusEffect("restrained"), "bind expires at 60 TU");
        using var saved = new Fixture(content, "nature_warden_set", 20);
        using (saved.Runtime.IssueCommand(saved.Unit("equipment_nature_warden_bind", saved.Enemy))) { }
        _test.False(saved.Enemy.HasStatusEffect("restrained"), "successful save resists bind");
    }
    private void Rune(ContentSnapshot content)
    {
        using var f = new Fixture(content, "rune_smith_set");
        var stance = f.Unit("equipment_rune_smith_stance", f.Actor);
        _test.True(f.Runtime.PreviewCommand(stance).allowed, "rune stance previews");
        _test.False(f.Actor.HasStatusEffect("rune_smith_stance"), "preview does not apply stance");
        using (f.Runtime.IssueCommand(stance)) { }
        _test.True(f.Actor.HasStatusEffect("rune_smith_stance"), "rune stance commits");
        _test.Eq(Damage(f, "physical_blunt"), 20, "rune stance requires stationarity");
        f.Runtime.OnEquipmentActivationEnded(f.Actor);
        _test.Eq(Damage(f, "physical_blunt"), 18, "stationary rune reduces physical damage");
        _test.Eq(Damage(f, "fire"), 20, "fire bypasses rune physical reduction");
        f.Begin();
        _test.False(f.Entry("equipment_rune_smith_stance").IsSelectable, "rune stance spends daily use");
        using (f.Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Move, unit_id = f.Actor.unit_id, target_coord = new(1, 3) })) { }
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(1, 3), "rune counterplay uses a real movement");
        _test.Eq(Damage(f, "physical_blunt"), 20, "movement removes stationary reduction");
        f.Remove("badge");
        _test.False(f.Actor.HasStatusEffect("rune_smith_stance"), "removing source clears rune stance");
        using var expires = new Fixture(content, "rune_smith_set");
        using (expires.Runtime.IssueCommand(expires.Unit("equipment_rune_smith_stance", expires.Actor))) { }
        Advance(expires, 120);
        _test.False(expires.Actor.HasStatusEffect("rune_smith_stance"), "rune stance expires");
    }

    private void SetNextSave(Fixture f, int naturalRoll)
    {
        const string optionId = "test_forced_move_save";
        var option = new BattlePredeterminedRollOption(optionId, "Test save", naturalRoll, true, "", true) { DurationTu = 60 };
        bool assigned = BattlePredeterminedRollRules.TryAssign(f.State, f.Actor, f.Enemy,
            new BattlePredeterminedRollSelection(optionId, PredeterminedCheckKind.SavingThrow),
            f.State.PredeterminedRolls.GetNormalActivation(f.Actor.unit_id), option, "", "", "", 0, null, out _);
        _test.True(assigned, "forced movement test receives deterministic next save");
    }

    private static int Damage(Fixture f, StringName tag)
    {
        int hp = f.Actor.GetCurrentHp();
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Actor,
            new[] { TestSkillDefinitionProjection.BuildEffect("damage", damageTag: tag, power: 20) },
            DamageResolutionContext.Empty().WithBattleState(f.State).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect));
        return hp - f.Actor.GetCurrentHp();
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
            State = BattleTestFixture.BuildFlatState("sets_41_44_runtime", new(12, 10));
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
        internal void Remove(StringName slot)
        {
            EquipmentState equipment = Actor.GetEquipmentView().DuplicateState(); equipment.ClearSlot(slot);
            Actor.SetEquipmentView(equipment); Runtime._unit_factory.RefreshEquipmentProjection(Actor);
            Runtime.ReconcileEquipmentTemporalState();
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
