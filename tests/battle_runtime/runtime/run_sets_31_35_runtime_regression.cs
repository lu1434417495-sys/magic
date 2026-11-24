using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_sets_31_35_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            TestWindDamageAndTeamTailwind(content);
            TestWaveDamageProneAndSuccessfulSave(content);
            TestEarthquakeStationaryDefense(content);
            TestNightBardReplacementAndExpiry(content);
            TestWhiteRavenTeleportAndUsage(content);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Sets 31-35 production runtime regression")); }
    }

    private void TestWindDamageAndTeamTailwind(ContentSnapshot content)
    {
        using var f = new CombatFixture(content, "wind_whisperer_set");
        StringName gale = "equipment_wind_whisperer_gale";
        int firstHp = f.Enemy.GetCurrentHp(), secondHp = f.SecondEnemy.GetCurrentHp();
        Cast(f, f.Ground(gale, new(7, 4)));
        _test.Eq(firstHp - f.Enemy.GetCurrentHp(), 24, "Wind gale damages the first actual enemy in its line.");
        _test.Eq(secondHp - f.SecondEnemy.GetCurrentHp(), 24, "Wind gale also damages the second actual enemy in its line.");
        _test.Eq(f.Ally.GetCurrentHp(), 1000, "Wind gale leaves an ally outside the line unharmed.");
        f.Next();
        _test.False(f.Runtime.PreviewCommand(f.Ground(gale, new(7, 4))).allowed,
            "The once-per-battle gale cannot be committed a second time.");

        StringName tailwind = "equipment_wind_whisperer_tailwind";
        int capacity = f.Ally.GetMovePointCapacity(), farCapacity = f.FarAlly.GetMovePointCapacity();
        int currentMoves = f.Ally.GetCurrentMovePoints();
        Cast(f, f.Unit(tailwind, f.Actor));
        _test.Eq(f.Ally.GetMovePointCapacity(), capacity + 1, "Team tailwind grants a real nearby ally one movement capacity.");
        _test.Eq(f.Ally.GetCurrentMovePoints(), currentMoves, "The capacity buff does not refill current movement.");
        _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Actor)
            && BattleEquipmentDefenseRules.OpportunityImmune(f.Ally), "Tailwind protects its caster and nearby ally from opportunity attacks.");
        _test.Eq(f.FarAlly.GetMovePointCapacity(), farCapacity, "Tailwind excludes a distant ally.");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.FarAlly), "The distant ally receives no opportunity immunity.");
        f.Remove("head");
        _test.Eq(f.Ally.GetMovePointCapacity(), capacity, "Losing the full-set source revokes its remote movement grant.");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally), "Source loss revokes remote opportunity protection.");
    }

    private void TestWaveDamageProneAndSuccessfulSave(ContentSnapshot content)
    {
        StringName surge = "equipment_wave_walker_surge";
        using (var f = new CombatFixture(content, "wave_walker_set"))
        {
            int hp = f.Enemy.GetCurrentHp();
            Cast(f, f.Ground(surge, f.Enemy.GetAnchorCoord()));
            _test.Eq(hp - f.Enemy.GetCurrentHp(), 18, "A failed save takes the surge's actual 3D6 blunt damage.");
            _test.True(f.Enemy.HasStatusEffect("prone"), "Failed strength save applies prone through the real status resolver.");
            _test.True(f.SecondEnemy.HasStatusEffect("prone"), "The surge resolves its area against another nearby enemy.");
            f.Next();
            _test.False(f.Runtime.PreviewCommand(f.Ground(surge, f.Enemy.GetAnchorCoord())).allowed,
                "Surge consumes its battle allowance.");
        }
        using var saved = new CombatFixture(content, "wave_walker_set", saveRoll: 20);
        int savedHp = saved.Enemy.GetCurrentHp();
        Cast(saved, saved.Ground(surge, saved.Enemy.GetAnchorCoord()));
        _test.Eq(savedHp - saved.Enemy.GetCurrentHp(), 9, "Successful damage save halves the actual surge damage.");
        _test.False(saved.Enemy.HasStatusEffect("prone"), "Successful strength save prevents prone.");
    }

    private void TestEarthquakeStationaryDefense(ContentSnapshot content)
    {
        using var f = new CombatFixture(content, "earthquake_seer_set");
        StringName stance = "equipment_earthquake_seer_stance";
        Cast(f, f.Unit(stance, f.Actor));
        _test.True(f.Actor.HasStatusEffect("earthquake_seer_stance"), "The actual stance action creates its bound activation status.");
        _test.Eq(Damage(f, "physical_blunt"), 20, "An activated stance does not bypass the stationary requirement.");
        f.Runtime.OnEquipmentActivationEnded(f.Actor);
        _test.True(f.Actor.EquipmentDefenseState.Stationary, "Completing an unmoved activation establishes stationarity.");
        _test.Eq(Damage(f, "physical_blunt"), 18, "Stationary stance reduces actual main physical damage by two.");
        _test.Eq(Damage(f, "fire"), 20, "Fire damage bypasses the physical-only stance reduction.");
        f.Begin();
        var move = new BattleCommand { CommandKind = BattleCommandKind.Move, unit_id = f.Actor.unit_id, target_coord = new(4, 3) };
        AssertPreviewPure(f, move);
        using (f.Runtime.IssueCommand(move)) { }
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(4, 3), "The stationary counterplay uses a real committed movement step.");
        _test.False(f.Actor.EquipmentDefenseState.Stationary, "Successful movement immediately ends stationarity.");
        _test.Eq(Damage(f, "physical_blunt"), 20, "Moving immediately removes stance damage reduction.");
        f.Remove("badge");
        _test.False(f.Actor.HasStatusEffect("earthquake_seer_stance"), "Removing the activation source clears its bound stance.");

        int Damage(CombatFixture fixture, StringName tag)
        {
            int hp = fixture.Actor.GetCurrentHp();
            fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Enemy, fixture.Actor,
                new[] { TestSkillDefinitionProjection.BuildEffect("damage", damageTag: tag, power: 20) },
                DamageResolutionContext.Empty().WithBattleState(fixture.State)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect));
            return hp - fixture.Actor.GetCurrentHp();
        }
    }

    private void TestNightBardReplacementAndExpiry(ContentSnapshot content)
    {
        using var f = new CombatFixture(content, "night_bard_set", pieces: 4);
        StringName chorus = "equipment_night_bard_chorus", finale = "equipment_night_bard_finale";
        Cast(f, f.Unit(chorus, f.Actor));
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(f.Ally, 0), 1, "The four-piece chorus gives another ally attack +1.");
        _test.Eq(BattleEquipmentDefenseRules.SaveBonus(f.Ally, 0, false, false), 1, "Chorus grants the actual save bonus.");
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(f.Actor, 0), 0, "Chorus excludes its own caster.");
        f.SetPieces(10);
        f.Next();
        _test.False(f.Entries().Any(value => value.EntryRef.SkillId == chorus), "The full-set finale replaces the lower chorus action.");
        Cast(f, f.Unit(finale, f.Actor));
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(f.Ally, 0), 2, "Finale replaces attack +1 with +2 instead of adding to +3.");
        _test.Eq(BattleEquipmentDefenseRules.SaveBonus(f.Ally, 0, false, false), 1, "Repeated inspiration does not stack its save bonus.");
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(f.FarAlly, 0), 0, "Finale excludes allies beyond the sampled radius.");
        f.Remove("badge");
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(f.Ally, 0), 2, "An already granted rally snapshot survives unequipping its caster.");
        f.State.timeline.current_tu = 119;
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(f.Ally, 119), 2, "The rally lasts through the TU before its deadline.");
        f.State.timeline.current_tu = 120;
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(f.Ally, 120), 0, "The rally expires exactly at its absolute 120 TU deadline.");
        _test.Eq(BattleEquipmentDefenseRules.SaveBonus(f.Ally, 120, false, false), 0, "The save benefit expires at the same deadline.");
    }

    private void TestWhiteRavenTeleportAndUsage(ContentSnapshot content)
    {
        using var f = new CombatFixture(content, "white_raven_set");
        StringName step = "equipment_white_raven_step";
        int uses = f.Remaining(step), ap = f.Actor.GetCurrentAp();
        BattleCommand occupied = f.Ground(step, f.Enemy.GetAnchorCoord());
        _test.False(f.Runtime.PreviewCommand(occupied).allowed, "Raven step rejects an occupied landing.");
        using (f.Runtime.IssueCommand(occupied)) { }
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(4, 4), "Rejected teleport does not move the wearer.");
        _test.Eq(f.Remaining(step), uses, "Rejected teleport preserves both battle uses.");
        _test.Eq(f.Actor.GetCurrentAp(), ap, "Rejected teleport spends no AP.");
        Cast(f, f.Ground(step, new(4, 2)));
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(4, 2), "The first actual blink commits the selected legal landing.");
        f.Next();
        Cast(f, f.Ground(step, new(4, 4)));
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(4, 4), "The second actual blink returns to its selected landing.");
        f.Next();
        _test.False(f.Runtime.PreviewCommand(f.Ground(step, new(4, 2))).allowed, "A third blink is rejected after two actual commits.");
        EquipmentState original = f.Actor.GetEquipmentView().DuplicateState();
        f.Actor.SetEquipmentView(new EquipmentState());
        f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor);
        f.Actor.SetEquipmentView(original);
        f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor);
        _test.Eq(f.Remaining(step), 0, "Equipment cycling preserves the exhausted battle ledger.");
    }

    private void Cast(CombatFixture fixture, BattleCommand command)
    {
        StringName skill = command.skill_id;
        int uses = fixture.Remaining(skill), ap = fixture.Actor.GetCurrentAp();
        _test.True(uses > 0, $"{skill}: production grant has an available use before commit.");
        AssertPreviewPure(fixture, command);
        _test.Eq(fixture.Remaining(skill), uses, $"{skill}: preview does not consume the grant.");
        using (fixture.Runtime.IssueCommand(command)) { }
        _test.True(fixture.Actor.GetCurrentAp() < ap, $"{skill}: the real commit charges AP.");
        _test.Eq(fixture.Remaining(skill), uses - 1, $"{skill}: one actual commit consumes exactly one period use.");
    }

    private void AssertPreviewPure(CombatFixture fixture, BattleCommand command)
    {
        var context = new BattleAiContext { state = fixture.State, unit_state = fixture.Actor,
            grid_service = fixture.Runtime.GetGridService() };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition>(fixture.Content.Skills));
        var before = BattleAiMutationSnapshot.Capture(context);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview?.allowed == true, $"{command.skill_id}: canonical preview allows the real command: "
            + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>()));
        fixture.Runtime.PreviewCommand(command);
        var diff = before.CompareCurrentState(context);
        _test.Eq(diff.Count, 0, "Repeated preview preserves live battle state and usage: " + string.Join(" | ", diff));
    }

    private sealed partial class SaveRollDamageResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal SaveRollDamageResolver(int roll) => _roll = roll;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context) =>
            base.ResolveEffects(source, target, effects, (context ?? DamageResolutionContext.Empty())
                .WithSaveRollOverrides(new[] { _roll, _roll, _roll, _roll }));
    }

    private sealed class CombatFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly StringName _setId;
        internal readonly ContentSnapshot Content;
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Enemy;
        internal readonly BattleUnitState SecondEnemy;
        internal readonly BattleUnitState Ally;
        internal readonly BattleUnitState FarAlly;

        internal CombatFixture(ContentSnapshot content, StringName setId, int pieces = 10, int saveRoll = 1)
        {
            Content = content; _setId = setId;
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "batch_runtime_actor", display_name = "Batch runtime",
                progression = new UnitProgress { unit_id = "batch_runtime_actor", character_level = 20 },
                equipment_state = BuildEquipment(pieces) };
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, content.Skills, content.Professions, content.Achievements, content.Items,
                content.Quests, content.Traits, null, new ProgressionIdentityCatalogData(), content.GearSets);
            Runtime.setup(_characters, content.Skills, item_defs: content.Items, trait_defs: content.Traits,
                equipment_ability_bindings: content.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new SaveRollDamageResolver(saveRoll));
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(15));
            Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Actor.SetAnchorCoord(new(4, 4)); Actor.faction_id = "player"; Actor.control_mode = "manual";
            Actor.attribute_snapshot.SetValue("hp_max", 1000); Actor.SetCurrentHp(1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Actor);
            Actor.SetNaturalWeaponProjectionTyped("batch_runtime_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("batch_runtime_enemy", "enemy", new(5, 4), currentHp: 1000);
            SecondEnemy = BattleTestFixture.BuildUnit("batch_runtime_second_enemy", "enemy", new(6, 4), currentHp: 1000);
            Ally = BattleTestFixture.BuildUnit("batch_runtime_ally", "player", new(4, 5), currentHp: 1000);
            FarAlly = BattleTestFixture.BuildUnit("batch_runtime_far_ally", "player", new(11, 8), currentHp: 1000);
            foreach (BattleUnitState unit in new[] { Enemy, SecondEnemy, Ally, FarAlly })
            {
                BonusStepRuntimeFixture.EnsureCombatAttributes(unit);
                unit.attribute_snapshot.SetValue("armor_class", 10);
            }
            State = BattleTestFixture.BuildFlatState("sets_31_35_runtime", new(14, 12));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor, Ally, FarAlly }, new[] { Enemy, SecondEnemy });
            Runtime.SetupStateForTests(State); Begin();
        }

        internal void Begin()
        {
            Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges(); Actor.SetCurrentAp(8);
            Actor.SetCurrentStamina(100); Actor.SetCurrentMovePoints(4);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);
        }
        internal void Next() { Runtime.OnEquipmentActivationEnded(Actor); Begin(); }
        internal IReadOnlyList<BattleAvailableSkillEntry> Entries() => new BattleSkillAvailabilityService(
            Content.Skills, Content.EquipmentAbilityBindings, Content.Items).BuildView(new BattleSkillAvailabilityQuery
            { User = Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries;
        internal BattleAvailableSkillEntry Entry(StringName id) => Entries().Single(value => value.EntryRef.SkillId == id);
        internal BattleCommand Unit(StringName id, BattleUnitState target) =>
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Actor, target, Entry(id), id);
        internal BattleCommand Ground(StringName id, Vector2I target) => new()
        { CommandKind = BattleCommandKind.Skill, unit_id = Actor.unit_id, skill_entry_id = Entry(id).EntryRef.SkillEntryId,
            skill_id = id, target_coord = target };
        internal int Remaining(StringName id)
        {
            BattleAvailableSkillEntry entry = Entry(id);
            StringName usage = EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(entry);
            int used = entry.EquipmentUsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
                ? State.GetEquipmentPeriodUses(EquipmentAbilityUsageRuntime.ResolveOwner(Actor, entry), usage)
                : EquipmentAbilityUsageRuntime.GetUsedCount(EquipmentAbilityUsageRuntime.FindEquipmentInstance(Actor,
                    entry.EntryRef.SourceEquipmentInstanceId), usage, entry.EquipmentUsagePeriodKind,
                    EquipmentAbilityUsageRuntime.ResolvePeriodIndex(entry.EquipmentUsagePeriodKind, 0));
            return entry.EquipmentMaxUsesPerPeriod - used;
        }
        internal void SetPieces(int pieces)
        {
            Actor.SetEquipmentView(BuildEquipment(pieces));
            Runtime._unit_factory.RefreshEquipmentProjection(Actor); Runtime.ReconcileEquipmentTemporalState();
        }
        internal void Remove(StringName slot)
        {
            EquipmentState equipment = Actor.GetEquipmentView().DuplicateState(); equipment.ClearSlot(slot);
            Actor.SetEquipmentView(equipment); Runtime._unit_factory.RefreshEquipmentProjection(Actor);
            Runtime.ReconcileEquipmentTemporalState();
        }
        private EquipmentState BuildEquipment(int pieces)
        {
            GearSetDefinition set = Content.GearSets[_setId];
            var equipment = new EquipmentState();
            IEnumerable<StringName> selected = set.Thresholds.Where(value => value.RequiredPieceCount <= pieces)
                .SelectMany(value => value.MandatoryMemberItemIds).Concat(set.MemberItemIds).Distinct().Take(pieces);
            foreach (StringName id in selected)
            {
                ItemDefinition item = Content.Items[id];
                StringName slot = item.GetEquipmentSlotIdsTyped().First(candidate => item.GetFinalOccupiedSlotIdsTyped(candidate)
                    .All(occupied => equipment.GetEquippedItemId(occupied) == ""));
                var instance = EquipmentInstanceState.CreateInstance(id, "batch_runtime:" + id);
                instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
                instance.current_durability = EquipmentDurabilityRules.GetDefaultCurrentDurability(instance.rarity);
                if (!equipment.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot), instance))
                    throw new InvalidOperationException("Could not equip production member " + id);
            }
            return equipment;
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
