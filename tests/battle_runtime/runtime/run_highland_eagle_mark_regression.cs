using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_highland_eagle_mark_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            FirstDesignationUsesItsBattleAllowance();
            ObservedDeathPublishesAfterRootAndPreservesAbsoluteExpiry();
            TokenUsesAbsoluteDeadlineAcrossNormalActions();
            RevivalCannotRestoreAnOldTicket();
            AnAlliedWeaponKillAllowsTransfer();
            InvalidTargetsAndPersonalObservation();
            DeathAndSourceContinuityCancellation();
            DetachedTokenIsolationAndDiagnosticFields();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Highland eagle first mark and remaining-time retarget regression"));
    }

    private void FirstDesignationUsesItsBattleAllowance()
    {
        using var f = new Fixture();
        f.Begin();
        int ap = f.Source.GetCurrentAp();
        for (int i = 0; i < 2; i++)
        {
            var preview = f.Runtime.PreviewCommand(f.Command(f.Prey));
            _test.True(preview.allowed && preview.HuntDesignation?.ApCost == 0,
                "The first legal production mark previews zero AP without consuming its use.");
        }
        using (f.Runtime.IssueCommand(f.Command(f.Prey))) { }
        var mark = BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, Fixture.Group);
        _test.Eq(mark?.ExpiresAtTu ?? -1, 300, "First designation starts one 300 TU absolute window.");
        _test.Eq(f.Source.GetCurrentAp(), ap, "First mark spends no AP.");
        _test.False(f.Entry().IsSelectable, "The first mark spends its wearer/set battle allowance.");
        _test.False(BattleEquipmentHuntRules.CanDesignate(f.State, f.Grid, f.Source, f.NextPrey, f.Profile),
            "A live mark cannot be replaced by a fresh designation.");
        _test.False(BattleEquipmentHuntRules.TryDesignate(f.State, f.Grid, f.Source, f.NextPrey, Fixture.MarkSkill, out _),
            "The canonical designation writer also rejects replacement before the prey dies.");
        _test.Eq(BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, Fixture.Group)?.TargetUnitId ?? new StringName(""),
            f.Prey.unit_id, "A rejected live-mark replacement preserves the original prey.");
        f.State.RemoveEquipmentTargetMark(mark.SourceUnitId, mark.SourceEquipmentInstanceId, mark.BindingId, mark.StateKey);
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.False(f.Entry().IsSelectable, "Ordinary mark removal cannot refund the first designation.");
        _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group),
            "Ordinary removal never creates a death ticket.");
    }

    private void ObservedDeathPublishesAfterRootAndPreservesAbsoluteExpiry()
    {
        using var f = new Fixture();
        f.Begin(); f.Mark(); f.State.timeline.current_tu = 40;
        using (var batch = new BattleEventBatch())
        using (var boundary = f.Runtime.BeginReactionBoundary(batch))
        {
            f.Prey.MarkDead(); f.Runtime._clear_defeated_unit(f.Prey, batch);
            _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group),
                "Continuation is unavailable until the complete root reaction boundary settles.");
            boundary.Complete();
        }
        var token = f.Source.EquipmentTemporalState.RetargetTokens[Fixture.Group];
        _test.Eq(token.ExpiresAtTu, 100, "Death TU40 limits the ticket to TU100.");
        _test.Eq(token.OriginalMarkExpiresAtTu, 300, "The ticket retains the original mark deadline.");
        f.State.timeline.current_tu = 50;
        f.Prime();
        _test.True(f.Entry().IsSelectable, "A valid continuation bypasses only the spent first-designation usage.");
        for (int i = 0; i < 2; i++)
        {
            var preview = f.Runtime.PreviewCommand(f.Command(f.NextPrey));
            _test.True(preview.allowed && preview.HuntDesignation?.DurationTu == 250,
                "Continuation preview shows the remaining 250 TU without refreshing it.");
        }
        _test.True(f.Source.EquipmentTemporalState.HasRetargetToken(Fixture.Group), "Repeated preview leaves the real ticket intact.");
        using (f.Runtime.IssueCommand(f.Command(f.NextPrey))) { }
        _test.Eq(BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, Fixture.Group)?.ExpiresAtTu ?? -1,
            300, "Successful transfer retains TU300 rather than restarting a 300 TU timer.");
        _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group), "Mark and ticket remain mutually exclusive.");
        _test.False(f.Entry().IsSelectable, "A successful transfer leaves the first-designation battle allowance spent.");
        f.State.timeline.current_tu = 60; f.Death(f.NextPrey); f.Prime();
        _test.True(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group), "The next death can queue another transfer.");
        _test.False(BattleEquipmentRetargetRules.CanUse(f.State, f.Source, Fixture.Group), "Only one transfer succeeds in a normal action.");
        f.Begin();
        _test.True(BattleEquipmentRetargetRules.CanUse(f.State, f.Source, Fixture.Group), "The next normal action can use a still-unexpired ticket.");
    }

    private void AnAlliedWeaponKillAllowsTransfer()
    {
        using var f = new Fixture();
        BattleTestFixture.ConfigureHitResolverForTests(f.Runtime, new FixedHitResolver(10));
        f.Begin(); f.Mark(); f.Prey.SetCurrentHp(1);
        f.Ally.control_mode = "manual";
        f.Ally.SetNaturalWeaponProjectionTyped("eagle_test_fang", "physical_pierce", 1,
            new WeaponDice { dice_count = 1, dice_sides = 6, flat_bonus = 20 }, "natural");
        f.Ally.SetCurrentAp(3); f.Ally.SetCurrentStamina(30);
        WeaponAbilityCommandTestSupport.PrimeBasicAttack(f.Ally);
        f.State.active_unit_id = f.Ally.unit_id;
        using (f.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Ally, f.Prey))) { }
        _test.False(f.Prey.IsAlive(), "The allied production attack really kills the marked target.");
        _test.True(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group),
            "A personal observed kill by an ally grants the same continuation.");
    }

    private void RevivalCannotRestoreAnOldTicket()
    {
        using var f = new Fixture();
        f.Begin(); f.Mark(); f.State.timeline.current_tu = 20; f.Death(f.Prey);
        f.Prey.ReviveWithHp(10, 200);
        BattleRevivalRules.CompleteRevival(f.State, f.Prey);
        f.Death(f.Prey);
        _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group),
            "A later second death cannot restore the ticket cancelled by canonical revival.");
        var root = new BattleRootDamageCommandState();
        root.RegisterPreyDeath(new(f.Source.unit_id, Fixture.Group, f.Prey.unit_id, 0, 0,
            EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry, 300, 80));
        root.RegisterPreyDeath(new(f.Ally.unit_id, "other_group", f.Prey.unit_id, 0, 0));
        f.Prey.ReviveWithHp(10, 200);
        BattleRevivalRules.CompleteRevival(f.State, f.Prey, root);
        var remaining = root.TakePreyDeaths();
        _test.True(remaining.Length == 1 && remaining[0].Policy == EquipmentHuntRetargetPolicyKind.NextNormalAction,
            "Revival cancels this target's remaining-time pending transfer while preserving other policies.");
    }

    private void TokenUsesAbsoluteDeadlineAcrossNormalActions()
    {
        foreach (int deathTu in new[] { 40, 290 })
        {
            using var f = new Fixture();
            f.Begin(); f.Mark(); f.State.timeline.current_tu = deathTu; f.Death(f.Prey);
            int deadline = Math.Min(300, deathTu + 60);
            _test.Eq(f.Source.EquipmentTemporalState.RetargetTokens[Fixture.Group].ExpiresAtTu, deadline,
                "The transfer deadline is capped by both the original mark and sixty TU.");
            f.Source.EquipmentTemporalState.EndHuntNormalAction();
            f.Source.EquipmentTemporalState.BeginHuntNormalAction();
            f.Source.EquipmentTemporalState.EndHuntNormalAction();
            f.Source.EquipmentTemporalState.BeginHuntNormalAction();
            _test.True(BattleEquipmentRetargetRules.CanUse(f.State, f.Source, Fixture.Group),
                "An unused absolute-time ticket survives more than one normal action.");
            f.State.timeline.current_tu = deadline;
            _test.False(BattleEquipmentRetargetRules.CanUse(f.State, f.Source, Fixture.Group), "The deadline is exclusive.");
            f.Runtime.ReconcileEquipmentTemporalState();
            _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group), "Reconciliation removes the expired ticket.");
            _test.False(f.Entry().IsSelectable, "Expiry never refunds first-designation usage.");
        }
    }

    private void InvalidTargetsAndPersonalObservation()
    {
        using var f = new Fixture();
        f.Begin();
        _test.False(f.Runtime.PreviewCommand(f.Command(f.Ally)).allowed, "A friendly first target is rejected before usage.");
        _test.True(f.Entry().IsSelectable, "Invalid first target preserves the initial use.");
        f.BlockPersonalObservation(true);
        _test.False(BattleObservationRules.CanPersonallyObserve(f.State, f.Grid, f.Source, f.Prey),
            "The raised intermediate cell really blocks the wearer's personal observation path.");
        _test.True(BattleObservationRules.CanPersonallyObserve(f.State, f.Grid, f.Ally, f.Prey),
            "The teammate still personally observes the prey without crossing that blocker.");
        _test.True(BattleObservationRules.CanTarget(f.State, f.Grid, f.Source, f.Prey),
            "The ordinary faction surface can know the prey from another observer.");
        _test.False(BattleEquipmentHuntRules.CanDesignate(f.State, f.Grid, f.Source, f.Prey, f.Profile),
            "A teammate's view cannot replace the wearer's blocked observation path.");
        _test.False(f.Runtime.PreviewCommand(f.Command(f.Prey)).allowed,
            "The public preview rejects a target observed only by an ally.");
        using (f.Runtime.IssueCommand(f.Command(f.Prey))) { }
        _test.True(f.Entry().IsSelectable && BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, Fixture.Group) == null,
            "A blocked production command spends no first use and installs no mark.");
        f.BlockPersonalObservation(false);
        var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "eagle_test_barrier", ProfileId = "test",
            AnchorCoord = f.Prey.GetAnchorCoord(), RadiusCells = 0, RemainingTu = 120, CatchAllProjectedEffects = true };
        barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "opaque" } });
        f.State.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
        _test.False(BattleEquipmentHuntRules.CanDesignate(f.State, f.Grid, f.Source, f.Prey, f.Profile),
            "The formal layered projected-effect barrier blocks designation.");
        _test.False(f.Runtime.PreviewCommand(f.Command(f.Prey)).allowed,
            "The public preview rejects a barrier-blocked designation.");
        using (f.Runtime.IssueCommand(f.Command(f.Prey))) { }
        _test.True(f.Entry().IsSelectable && BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, Fixture.Group) == null,
            "A barrier-blocked production command spends no first use and installs no mark.");
        f.State.RemoveLayeredBarrierFieldPayload(barrier.BarrierInstanceId);
        f.Mark(); f.State.timeline.current_tu = 10; f.Death(f.Prey); f.Prime();
        var before = f.Source.EquipmentTemporalState.RetargetTokens[Fixture.Group];
        using (f.Runtime.IssueCommand(f.Command(f.Ally))) { }
        _test.Eq(f.Source.EquipmentTemporalState.RetargetTokens[Fixture.Group], before,
            "Failed continuation selection does not consume or replace the ticket.");
        f.Grid.PlaceUnit(f.State, f.NextPrey, new(15, 2));
        _test.False(BattleEquipmentHuntRules.CanDesignate(f.State, f.Grid, f.Source, f.NextPrey, f.Profile), "Thirteen cells exceeds the fixed twelve-cell range.");
        f.Grid.PlaceUnit(f.State, f.NextPrey, new(14, 2));
        _test.True(BattleEquipmentHuntRules.CanDesignate(f.State, f.Grid, f.Source, f.NextPrey, f.Profile), "Exactly twelve cells remains legal.");
    }

    private void DeathAndSourceContinuityCancellation()
    {
        foreach (string cause in new[] { "blocked_observer", "invisible", "revived", "owner_death", "source_loss", "expired" })
        {
            using var f = new Fixture();
            f.Begin(); f.Mark();
            if (cause == "blocked_observer") f.BlockPersonalObservation(true);
            if (cause == "invisible")
                new BattleConcealmentService(f.State, f.Grid, () => 20).GrantInvisibility(f.Prey, "unseen_death", 120);
            f.State.timeline.current_tu = cause == "expired" ? 300 : 40;
            using (var batch = new BattleEventBatch())
            using (var boundary = f.Runtime.BeginReactionBoundary(batch))
            {
                f.Prey.MarkDead(); f.Runtime._clear_defeated_unit(f.Prey, batch);
                if (cause == "revived") f.Prey.ReviveWithHp(1, 20);
                if (cause == "owner_death")
                {
                    f.Source.MarkDead(); f.Runtime._clear_defeated_unit(f.Source, batch); f.Source.ReviveWithHp(10, 200);
                }
                if (cause == "source_loss") { f.RemoveThreshold(); f.RestoreThreshold(); }
                boundary.Complete();
            }
            _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(Fixture.Group),
                "No ticket survives disqualifying death condition: " + cause);
        }
    }

    private void DetachedTokenIsolationAndDiagnosticFields()
    {
        using var f = new Fixture();
        f.Begin(); f.Mark(); f.State.timeline.current_tu = 20; f.Death(f.Prey);
        var detached = BattleDetachedPreviewState.Create(f.State, f.Source);
        var copy = detached.GetUnit(f.Source.unit_id);
        var live = f.Source.EquipmentTemporalState.RetargetTokens[Fixture.Group];
        var cloned = copy.EquipmentTemporalState.RetargetTokens[Fixture.Group];
        _test.Eq(cloned, live, "Detached runtime transfer retains both absolute deadlines and policy.");
        copy.EquipmentTemporalState.RetargetTokens[Fixture.Group] = cloned with { ExpiresAtTu = 21 };
        _test.Eq(f.Source.EquipmentTemporalState.RetargetTokens[Fixture.Group], live,
            "Detached ticket edits leave the live temporal state untouched.");
        var hunt = (IReadOnlyDictionary<string, object>)f.Source.EquipmentTemporalState.ToPlainSnapshot()["hunt"];
        var tickets = (object[])hunt["retarget_tokens"];
        var facts = (IReadOnlyDictionary<string, object>)tickets.Single();
        _test.Eq((int)facts["original_mark_expires_at_tu"], 300, "Mutation diagnostics retain the original mark deadline.");
        _test.Eq((int)facts["expires_at_tu"], 80, "Mutation diagnostics retain the ticket deadline separately.");
        _test.Eq((int)facts["policy"], (int)EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry, "Mutation diagnostics retain the typed expiry policy.");
    }

    private sealed class Fixture : IDisposable
    {
        internal const string Group = "eagle_mark";
        internal const string MarkSkill = "gear_set_highland_eagle_mark";
        private readonly ContentSnapshot _snapshot = GameSessionTestFactory.GetProcessSnapshot();
        private readonly CharacterManagementModule _characters = new();
        private readonly Dictionary<string, EquipmentInstanceState> _removed = new();
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Source;
        internal readonly BattleUnitState Ally;
        internal readonly BattleUnitState Prey;
        internal readonly BattleUnitState NextPrey;
        internal BattleGridService Grid => Runtime.GetGridService();
        internal EquipmentHuntProfileDefinition Profile => _snapshot.EquipmentAbilityBindings["highland_eagle_set9"].GetProfiles<EquipmentHuntProfileDefinition>().Single();

        internal Fixture()
        {
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "eagle", display_name = "Eagle",
                progression = new UnitProgress { unit_id = "eagle", character_level = 12 }, equipment_state = new EquipmentState() };
            foreach (StringName id in _snapshot.GearSets["highland_eagle_set"].MemberItemIds)
            {
                var item = _snapshot.Items[id];
                member.equipment_state.SetEquippedEntry(item.EquipmentSlotIds[0], id, item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(id, "eagle_mark:" + id));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, _snapshot.Skills, _snapshot.Professions, _snapshot.Achievements, _snapshot.Items,
                _snapshot.Quests, _snapshot.Traits, null, new ProgressionIdentityCatalogData(), _snapshot.GearSets);
            Runtime.setup(_characters, _snapshot.Skills, item_defs: _snapshot.Items, trait_defs: _snapshot.Traits,
                equipment_ability_bindings: _snapshot.EquipmentAbilityBindings);
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedRollDamageResolver());
            Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Source.SetAnchorCoord(new(2, 2)); Source.faction_id = "player"; Source.control_mode = "manual";
            Ally = BattleTestFixture.BuildUnit("ally", "player", new(4, 3), currentHp: 200);
            Prey = BattleTestFixture.BuildUnit("prey", "enemy", new(4, 2), currentHp: 20);
            NextPrey = BattleTestFixture.BuildUnit("next", "enemy", new(6, 2), currentHp: 20);
            var reserve = BattleTestFixture.BuildUnit("reserve", "enemy", new(18, 8), currentHp: 200);
            foreach (var unit in new[] { Ally, Prey, NextPrey, reserve })
            {
                unit.attribute_snapshot.SetValue("armor_class", 10);
                unit.attribute_snapshot.SetValue("agility", 10);
                unit.attribute_snapshot.SetValue("agility_modifier", 0);
            }
            State = BattleTestFixture.BuildFlatState("highland_eagle_mark", new(20, 12));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Source, Ally }, new[] { Prey, NextPrey, reserve });
            Runtime.SetupStateForTests(State);
        }
        internal void Prime() { Source.SetCurrentAp(3); Source.ResetPerTurnCharges(); State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Source.unit_id; }
        internal void BlockPersonalObservation(bool blocked) => Grid.SetHeightOffset(State, new(3, 2), blocked ? 2 : 0);
        internal void Begin() { Prime(); Runtime.OnEquipmentActivationStarted(Source); Runtime.OnEquipmentActivationAccepted(Source); }
        internal BattleAvailableSkillEntry Entry() => new BattleSkillAvailabilityService(_snapshot.Skills, _snapshot.EquipmentAbilityBindings, _snapshot.Items)
            .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries.Single(x => x.EntryRef.SkillId == MarkSkill);
        internal BattleCommand Command(BattleUnitState target) { var entry = Entry(); return WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target, entry, MarkSkill); }
        internal void Mark() { using (Runtime.IssueCommand(Command(Prey))) { } }
        internal void Death(BattleUnitState prey) { using var batch = new BattleEventBatch(); prey.MarkDead(); Runtime._clear_defeated_unit(prey, batch); }
        internal void RemoveThreshold()
        {
            foreach (string slot in new[] { "badge", "ring_1" })
            {
                var equipment = Source.GetEquipmentView(); _removed[slot] = equipment.GetEquippedInstance(slot); equipment.ClearSlot(slot);
            }
            Runtime._unit_factory.RefreshEquipmentProjection(Source);
        }
        internal void RestoreThreshold()
        {
            foreach (var pair in _removed)
            {
                var item = _snapshot.Items[pair.Value.item_id];
                Source.GetEquipmentView().SetEquippedEntry(pair.Key, pair.Value.item_id, item.GetEquipmentSlotIdsTyped(), pair.Value);
            }
            Runtime._unit_factory.RefreshEquipmentProjection(Source);
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
