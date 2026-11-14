using System;
using System.Linq;
using Godot;

public partial class run_blood_moon_retarget_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ProductionMarkFormAndContinuation();
            NormalActionExpiryAndDetachedConsumption();
            HiddenDeathAndRevivalCannotGrantContinuation();
            StandaloneDeathSettlesContinuation();
            ConditionalTrackingUsesOnlyPreviouslyVisibleIdentity();
            PendingContinuationCannotCrossSourceContinuityLoss();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Blood moon hunter retarget, preview and HUD regression"));
    }

    private void PendingContinuationCannotCrossSourceContinuityLoss()
    {
        foreach (bool loseEquipment in new[] { false, true })
        {
            using var f = new Fixture();
            f.Begin(f.Source);
            using (f.Runtime.IssueCommand(f.Command("designate_prey", f.Prey))) { }
            using var batch = new BattleEventBatch();
            using (var boundary = f.Runtime.BeginReactionBoundary(batch))
            {
                f.Prey.MarkDead();
                f.Runtime._clear_defeated_unit(f.Prey, batch);
                if (loseEquipment)
                {
                    foreach (string slot in new[] { "badge", "ring_1", "ring_2", "necklace" }) f.Remove(slot);
                    foreach (string slot in new[] { "badge", "ring_1", "ring_2", "necklace" }) f.Restore(slot);
                }
                else
                {
                    f.Source.MarkDead();
                    f.Runtime._clear_defeated_unit(f.Source, batch);
                    f.Source.ReviveWithHp(10, 200);
                }
                boundary.Complete();
            }
            _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group),
                loseEquipment ? "Losing and restoring seven pieces cannot publish an old pending token."
                    : "A source death and revival cannot publish its pre-death pending token.");
        }
    }

    private void ConditionalTrackingUsesOnlyPreviouslyVisibleIdentity()
    {
        foreach (bool initiallyHidden in new[] { false, true })
        {
            using var f = new Fixture(hidePreyInitially: initiallyHidden);
            var service = new BattleConcealmentService(f.State, f.Runtime.GetGridService(), () => 1,
                (unit, kind) => BattleStealthBenefitPreviewRules.CheckBonus(f.State, f.Runtime.GetGridService(), unit, kind));
            if (!initiallyHidden) service.GrantInvisibility(f.Prey, "known_prey_veil", 120);
            int basic = BattleStealthBenefitPreviewRules.CheckBonus(f.State, f.Runtime.GetGridService(), f.Source, AbilityCheckKind.Perception);
            int targeted = BattleStealthBenefitPreviewRules.CheckBonus(f.State, f.Runtime.GetGridService(), f.Source, AbilityCheckKind.Perception, f.Prey);
            _test.Eq(targeted - basic, initiallyHidden ? 0 : 3, "Conditional tracking only consumes identity learned from a real visible observation.");
            f.Prey.ConcealmentState.InvisibleSearchDc = basic + f.Source.attribute_snapshot.GetValue("perception_modifier") + 2;
            var result = service.Search(f.Source, consumeAp: false);
            _test.Eq(result.LocatedCount, initiallyHidden ? 0 : 1, "The formal search producer uses the target-specific perception bonus.");
            _test.Eq(result.Total, basic + f.Source.attribute_snapshot.GetValue("perception_modifier") + 1, "The aggregate search result does not expose target identity bonuses.");
            var memory = f.Prey.ConcealmentState.ForFaction(f.Source.faction_id);
            _test.Eq(memory.KnownCreatureTypeTags.Contains((StringName)"shapechanger"), !initiallyHidden, "Position knowledge alone cannot reveal a shapechanger identity.");
            var copied = memory.Clone();
            _test.True(copied.KnownCreatureTypeTags.SequenceEqual(memory.KnownCreatureTypeTags), "Detached observation retains the same known identity.");
        }
    }

    private void ProductionMarkFormAndContinuation()
    {
        using var f = new Fixture();
        // Continuation is conditional on final death, so both allied attacks must hit.
        BattleTestFixture.ConfigureHitResolverForTests(f.Runtime, new FixedHitResolver(10));
        f.Begin(f.Source);
        BattleCommand first = f.Command("designate_prey", f.Prey);
        int ap = f.Source.GetCurrentAp();
        BattlePreview ordinary = f.Runtime.PreviewCommand(first);
        _test.True(ordinary.allowed && ordinary.HuntDesignation?.ApCost == 1, "First production designation previews one AP.");
        _test.True(ordinary.HuntDesignation?.CreatesUsefulFocus == true, "Unmarked legal prey offers a real focus benefit to AI.");
        _test.Eq(f.Source.GetCurrentAp(), ap, "Preview does not spend AP.");
        using (f.Runtime.IssueCommand(first)) { }
        _test.Eq(f.Source.GetCurrentAp(), ap - 1, "Successful designation spends one AP.");
        var mark = BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, Fixture.Group);
        _test.Eq(mark?.ExpiresAtTu ?? 0, 300, "Ten pieces mark for 300 TU.");
        _test.True(BattleEquipmentHuntPresentation.Summary(f.State, f.Source).Contains("条件 AC +1", StringComparison.Ordinal), "HUD describes the conditional defense.");
        f.State.timeline.current_tu = 40;
        f.Prime(f.Source);
        using (f.Runtime.IssueCommand(f.Command("hunt_form", f.Source))) { }
        _test.True(f.Source.HasStatusEffect("bloodmoon_hunt_form"), "Production full form installs its bound status.");
        _test.Eq(BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, Fixture.Group)?.ExpiresAtTu ?? 0, 340, "Form extends the live mark to its own full window.");
        _test.Eq(f.Source.EquipmentTemporalState.CapacityBonus, 2, "Production full form applies its two movement capacity points.");
        var formAction = new BattleAttackActionContext(new(1), 1, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon);
        // The ten-piece set contains no weapon. An explicit weapon projection is
        // required: a melee delivery label alone must not qualify an unarmed owner.
        _test.False(BattleEquipmentHuntRules.IsQualifiedWeaponSegment(f.Source, f.Prey, formAction,
            formAction.DeliveryKind, BattleDamageOriginKind.MainDirectEffect), "The armor-only fixture is not a qualified weapon attacker.");
        f.Source.SetNaturalWeaponProjectionTyped("hunter_test_fang", "physical_pierce", 1,
            new WeaponDice { dice_count = 1, dice_sides = 6 }, "natural");
        _test.Eq(f.Source.CharacterLevel, 12, "Production character projection retains level twelve for scaled form damage.");
        _test.True(BattleEquipmentHuntRules.IsQualifiedWeaponSegment(f.Source, f.Prey, formAction,
            formAction.DeliveryKind, BattleDamageOriginKind.MainDirectEffect), "The explicit natural weapon qualifies the production form query.");
        var formDice = f.Runtime.GetEquipmentAbilityRuntimeService().CollectBonusDamageDiceForEffect(new BattleEquipmentAbilityDirectDamageContext
        {
            SourceUnit = f.Source, TargetUnit = f.Prey, BattleState = f.State, AttackAction = formAction,
            DeliveryKind = formAction.DeliveryKind, DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
            IsMainDirectEffect = true, HasAttackCheck = true, AttackSucceeded = true, IncludesWeaponDamage = true,
        }).Single(x => x.ReplacementGroupId == "bloodmoon_silver_die");
        _test.Eq(formDice.DiceCount, 4, "Level twelve full form replaces the lower silver tier with three dice plus the shapechanger die.");
        _test.Eq(formDice.FlatBonus, Math.Max(new BattleUnitReadView(f.Source).GetAttributeValue("perception_modifier", 0), 0), "Full form includes its nonnegative perception bonus.");
        f.State.timeline.current_tu = 41;
        for (int i = 0; i < 3; i++)
        {
            f.Runtime.ReconcileEquipmentTemporalState();
            BattleEquipmentHuntRules.ExtendMarkForActiveForm(f.State, f.Source);
        }
        _test.Eq(BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, Fixture.Group)?.ExpiresAtTu ?? 0, 340, "Repeated reconciliation and extension preserve the committed absolute form expiry.");
        _test.False(f.Entry("borrow_form").IsSelectable, "Full form consumes the single-cloak shared daily use.");
        f.Prime(f.Source);
        using (f.Runtime.IssueCommand(f.Command("hunting_domain", f.Source))) { }
        f.Ally.SetCurrentHp(50);
        f.KillWithAlly(f.Prey);
        _test.False(f.Prey.IsAlive(), "The allied production attack kills the current prey.");
        _test.True(f.Source.EquipmentTemporalState.HasRetargetToken(Fixture.Group), "Observed final allied kill grants a continuation token.");
        _test.True(f.Ally.GetCurrentHp() > 50 && f.Ally.GetCurrentHp() <= 56, "Active domain heals the actual nearby allied killer by one D6.");
        int healed = f.Ally.GetCurrentHp();
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(f.Ally.GetCurrentHp(), healed, "Reconciliation cannot pay the same death bounty again.");
        f.Prime(f.Source);
        var second = f.Command("designate_prey", f.NextPrey);
        long serial = f.Source.EquipmentTemporalState.NormalActionSerial;
        long nonce = f.State.attack_roll_nonce;
        for (int i = 0; i < 3; i++)
        {
            BattlePreview free = f.Runtime.PreviewCommand(second);
            _test.True(free.allowed && free.HuntDesignation?.ApCost == 0, "Repeated canonical preview reports the free designation.");
        }
        _test.True(f.Source.EquipmentTemporalState.HasRetargetToken(Fixture.Group), "Repeated preview preserves the real token.");
        _test.Eq(f.Source.EquipmentTemporalState.NormalActionSerial, serial, "Preview preserves normal action serial.");
        _test.Eq(f.State.attack_roll_nonce, nonce, "Preview preserves RNG position.");
        _test.True(BattleEquipmentHuntPresentation.Summary(f.State, f.Source).Contains("0 AP", StringComparison.Ordinal), "HUD shows the ready free lock.");
        int freeAp = f.Source.GetCurrentAp();
        var invalid = f.Command("designate_prey", f.Ally);
        _test.False(f.Runtime.PreviewCommand(invalid).allowed, "A free token cannot target an ally.");
        _test.True(f.Source.EquipmentTemporalState.HasRetargetToken(Fixture.Group), "Failed target preview preserves the token.");
        using (f.Runtime.IssueCommand(second)) { }
        _test.Eq(f.Source.GetCurrentAp(), freeAp, "Successful free designation spends no AP.");
        _test.False(f.Source.EquipmentTemporalState.HasRetargetToken(Fixture.Group), "Successful designation consumes exactly one token.");
        f.KillWithAlly(f.NextPrey);
        _test.False(f.NextPrey.IsAlive(), "The second allied production attack kills the newly designated prey.");
        f.Prime(f.Source);
        _test.True(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group), "A second final death can queue another token.");
        _test.False(BattleEquipmentRetargetRules.CanUse(f.State, f.Source, Fixture.Group), "The same normal action cannot spend a second token.");
        long consumed = f.Source.EquipmentTemporalState.RetargetLastConsumedAction[Fixture.Group];
        foreach (string slot in new[] { "badge", "ring_1", "ring_2", "necklace" }) f.Remove(slot);
        _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group), "Losing seven pieces clears queued continuation.");
        foreach (string slot in new[] { "badge", "ring_1", "ring_2", "necklace" }) f.Restore(slot);
        _test.Eq(f.Source.EquipmentTemporalState.RetargetLastConsumedAction[Fixture.Group], consumed, "Threshold cycling preserves the already consumed action allowance.");
    }

    private void HiddenDeathAndRevivalCannotGrantContinuation()
    {
        foreach (bool revive in new[] { false, true })
        {
            using var f = new Fixture();
            f.Begin(f.Source);
            using (f.Runtime.IssueCommand(f.Command("designate_prey", f.Prey))) { }
            if (!revive)
            {
                _test.True(f.Runtime.GetGridService().PlaceUnit(f.State, f.Ally, new(1, 8)),
                    "The hidden-death fixture moves the adjacent observer out of locating range.");
                new BattleConcealmentService(f.State, f.Runtime.GetGridService(), () => 20)
                    .GrantInvisibility(f.Prey, "unobserved_death", 120);
                _test.True(BattleEquipmentHuntPresentation.Summary(f.State, f.Source).Contains("失去视野", StringComparison.Ordinal), "Hidden prey HUD withholds its live details.");
            }
            using var batch = new BattleEventBatch();
            using (var boundary = f.Runtime.BeginReactionBoundary(batch))
            {
                f.Prey.MarkDead();
                f.Runtime._clear_defeated_unit(f.Prey, batch);
                if (revive) f.Prey.ReviveWithHp(10, 200);
                boundary.Complete();
            }
            _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group),
                revive ? "Revival before root settlement cancels continuation." : "A hidden non-command death cannot grant continuation.");
            _test.False(BattleEquipmentHuntPresentation.Summary(f.State, f.Source).Contains("0 AP", StringComparison.Ordinal), "Negative death outcomes expose no free-lock prompt.");
        }
    }

    private void StandaloneDeathSettlesContinuation()
    {
        using var f = new Fixture();
        f.Begin(f.Source);
        using (f.Runtime.IssueCommand(f.Command("designate_prey", f.Prey))) { }
        using var batch = new BattleEventBatch();
        f.Prey.MarkDead();
        f.Runtime._clear_defeated_unit(f.Prey, batch);
        _test.True(f.Source.EquipmentTemporalState.HasRetargetToken(Fixture.Group),
            "Standalone observed death completes its owned reaction boundary and publishes continuation.");
    }

    private void NormalActionExpiryAndDetachedConsumption()
    {
        using var f = new Fixture();
        f.Begin(f.Source);
        var temporal = f.Source.EquipmentTemporalState;
        _test.True(temporal.GrantRetargetToken(Fixture.Group, f.Prey.unit_id, temporal.NormalActionSerial), "Seed a settled-death token for lifecycle checks.");
        temporal.EndHuntNormalAction();
        _test.True(temporal.HasRetargetToken(Fixture.Group), "Generation action ending preserves the token.");
        var detached = BattleDetachedPreviewState.Create(f.State, f.Source);
        var copy = detached.GetUnit(f.Source.unit_id);
        _test.True(copy.EquipmentTemporalState.ConsumeRetargetToken(Fixture.Group), "Detached prediction can consume its own token.");
        _test.True(temporal.HasRetargetToken(Fixture.Group), "Detached consumption preserves the live token.");
        temporal.BeginHuntNormalAction();
        _test.True(temporal.HasRetargetToken(Fixture.Group), "The next normal action can still consume it.");
        f.Source.SetStatusEffect(new BattleStatusEffectState { status_id = "stunned", stacks = 1, duration = 60, skip_turn = true });
        _test.False(BattleEquipmentRetargetRules.CanUse(f.State, f.Source, Fixture.Group), "A skipped controlled action cannot spend the token.");
        temporal.EndHuntNormalAction();
        _test.False(temporal.RetargetTokens.ContainsKey(Fixture.Group), "Completing the next action, including a skip, expires the token.");
    }

    internal sealed class Fixture : IDisposable
    {
        internal const string Group = "bloodmoon_hunt";
        private readonly ContentSnapshot _snapshot = GameSessionTestFactory.GetProcessSnapshot();
        private readonly CharacterManagementModule _characters = new();
        private readonly System.Collections.Generic.Dictionary<string, EquipmentInstanceState> _removed = new();
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Source;
        internal readonly BattleUnitState Ally;
        internal readonly BattleUnitState Prey;
        internal readonly BattleUnitState NextPrey;

        internal Fixture(bool hidePreyInitially = false)
        {
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "bloodmoon", display_name = "Hunter",
                progression = new UnitProgress { unit_id = "bloodmoon", character_level = 12 }, equipment_state = new EquipmentState() };
            foreach (StringName id in _snapshot.GearSets["blood_moon_hunter_set"].MemberItemIds)
            {
                ItemDefinition item = _snapshot.Items[id];
                member.equipment_state.SetEquippedEntry(item.EquipmentSlotIds[0], id, item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(id, "retarget:" + id));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, _snapshot.Skills, _snapshot.Professions, _snapshot.Achievements, _snapshot.Items,
                _snapshot.Quests, _snapshot.Traits, null, new ProgressionIdentityCatalogData(), _snapshot.GearSets);
            Runtime.setup(_characters, _snapshot.Skills, item_defs: _snapshot.Items, trait_defs: _snapshot.Traits, equipment_ability_bindings: _snapshot.EquipmentAbilityBindings);
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedRollDamageResolver());
            Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single(); Source.SetAnchorCoord(new(2, 2)); Source.faction_id = "player"; Source.control_mode = "manual";
            Ally = Combatant("killer", "player", new(3, 2), 200); Ally.control_mode = "manual";
            Ally.SetNaturalWeaponProjectionTyped("hunter_test_fang", "physical_pierce", 1, new WeaponDice { dice_count = 1, dice_sides = 6, flat_bonus = 20 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Ally);
            Prey = Combatant("prey", "enemy", new(4, 2), 1);
            Prey.ReplaceCreatureTypeTagsTyped(_snapshot.EnemyTemplates["red_fang_shapechanger"].Tags);
            NextPrey = Combatant("next_prey", "enemy", new(3, 3), 1);
            var reserve = Combatant("reserve", "enemy", new(7, 7), 200);
            State = BattleTestFixture.BuildFlatState("bloodmoon_retarget", new(10, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Source, Ally }, new[] { Prey, NextPrey, reserve });
            if (hidePreyInitially)
            {
                Prey.ConcealmentState.Invisible = new BattleConcealmentSource { SourceKey = "initial_hidden_identity", ExpiresAtTu = 120 };
                Prey.ConcealmentState.InvisibleSearchDc = 100;
            }
            Runtime.SetupStateForTests(State);
        }

        private static BattleUnitState Combatant(string id, string faction, Vector2I coord, int currentHp)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: currentHp);
            // BuildUnit only seeds resources. Formal AC attack resolution also
            // requires an authored defense snapshot; match the neighboring
            // production-command fixtures' ordinary unarmored defense.
            unit.attribute_snapshot.SetValue("armor_class", 10);
            unit.attribute_snapshot.SetValue("agility", 10);
            unit.attribute_snapshot.SetValue("agility_modifier", 0);
            return unit;
        }

        internal void Begin(BattleUnitState unit) { Prime(unit); Runtime.OnEquipmentActivationStarted(unit); Runtime.OnEquipmentActivationAccepted(unit); }
        internal void Prime(BattleUnitState unit) { unit.SetCurrentAp(3); unit.ResetPerTurnCharges(); State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = unit.unit_id; }
        internal BattleAvailableSkillEntry Entry(string suffix) => new BattleSkillAvailabilityService(_snapshot.Skills, _snapshot.EquipmentAbilityBindings, _snapshot.Items)
            .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries.Single(x => x.EntryRef.SkillId == "equipment_blood_moon_" + suffix);
        internal BattleCommand Command(string suffix, BattleUnitState target) { var entry = Entry(suffix); return WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target, entry, entry.EntryRef.SkillId); }
        internal void KillWithAlly(BattleUnitState target)
        {
            Prime(Ally); Ally.SetCurrentStamina(30);
            var command = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(Ally, target);
            BattlePreview preview = Runtime.PreviewCommand(command);
            if (!preview.allowed) throw new InvalidOperationException(string.Join(" | ", preview.LogLinesTyped));
            using var batch = Runtime.IssueCommand(command);
        }
        internal void Remove(string slot)
        {
            var equipment = Source.GetEquipmentView(); _removed[slot] = equipment.GetEquippedInstance(slot); equipment.ClearSlot(slot);
            Runtime._unit_factory.RefreshEquipmentProjection(Source);
        }
        internal void Restore(string slot)
        {
            var instance = _removed[slot]; var item = _snapshot.Items[instance.item_id];
            Source.GetEquipmentView().SetEquippedEntry(slot, instance.item_id, item.GetEquipmentSlotIdsTyped(), instance);
            Runtime._unit_factory.RefreshEquipmentProjection(Source);
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
