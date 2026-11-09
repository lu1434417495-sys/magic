using System;
using System.Linq;
using Godot;

public partial class run_lightbringer_usage_lifecycle_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            RescuePersistsAcrossThresholdAndAnchorChanges();
            BurstAndDailyGroupsAreIndependent();
            DomainIsRemovedWithItsSource();
        }
        catch (Exception ex) { _test.Fail($"Lightbringer lifecycle regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Lightbringer usage lifecycle regression"));
    }

    private void RescuePersistsAcrossThresholdAndAnchorChanges()
    {
        using var f = new Fixture();
        f.Ally.SetCurrentHp(20);
        using (f.CastUnit("rescue", f.Ally)) { }
        var entry = f.Entry("rescue");
        var owner = EquipmentAbilityUsageRuntime.ResolveOwner(f.Source, entry);
        var usage = EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(entry);
        _test.Eq(f.State.GetEquipmentPeriodUses(owner, usage), 1, "First rescue consumes one set battle use.");
        _test.Eq(f.State.GetEquipmentPeriodCooldownUntilTu(owner, usage), 60, "Rescue records absolute ready TU.");
        _test.False(entry.IsSelectable, "Rescue is unavailable during cooldown.");
        foreach (string slot in new[] { "badge", "ring_1", "ring_2", "cloak", "necklace", "feet" }) f.Remove(slot);
        _test.True(f.EntryOrNull("rescue") == null, "Dropping below five removes rescue.");
        f.Restore("feet");
        var restored = f.Entry("rescue");
        _test.Eq(EquipmentAbilityUsageRuntime.ResolveOwner(f.Source, restored), owner, "Re-equipped threshold retains wearer/set ledger owner.");
        _test.Eq(f.State.GetEquipmentPeriodUses(owner, usage), 1, "Threshold loss does not restore allowance.");
        _test.Eq(f.State.GetEquipmentPeriodCooldownUntilTu(owner, usage), 60, "Threshold loss does not reset cooldown.");
        _test.False(restored.IsSelectable, "Re-equipping cannot bypass cooldown.");
        f.Restore("badge");
        var previousAnchor = f.Entry("rescue").EntryRef.SourceEquipmentInstanceId;
        var anchorSlot = f.SlotForInstance(previousAnchor);
        f.Remove(anchorSlot);
        var changed = f.Entry("rescue");
        _test.True(changed.EntryRef.SourceEquipmentInstanceId != previousAnchor, "Removing threshold anchor selects another equipped member.");
        _test.Eq(EquipmentAbilityUsageRuntime.ResolveOwner(f.Source, changed), owner, "Anchor change preserves set owner.");
        _test.False(changed.IsSelectable, "Anchor change preserves cooldown.");
        f.State.timeline.current_tu = 60;
        _test.True(f.Runtime._skill_turn_resolver.ConsumeTurnCooldownDelta(f.Source),
            "Formal turn cooldown owner advances the ordinary skill clock to 60 TU.");
        _test.Eq(f.Source.GetCooldownTyped("equipment_lightbringer_rescue"), 0,
            "The ordinary skill cooldown also expires at 60 TU.");
        f.Prime();
        _test.True(f.Entry("rescue").IsSelectable, "Rescue becomes available at ready TU.");
        using (f.CastUnit("rescue", f.Ally)) { }
        _test.Eq(f.State.GetEquipmentPeriodUses(owner, usage), 2, "Second rescue consumes final allowance.");
        f.State.timeline.current_tu = 120; f.Prime();
        _test.False(f.Entry("rescue").IsSelectable, "Exhausted rescue stays unavailable after cooldown.");
    }

    private void BurstAndDailyGroupsAreIndependent()
    {
        using var f = new Fixture();
        f.Remove("badge");
        using (f.CastGround("burst")) { }
        f.Restore("badge");
        _test.False(f.Entry("burst_exalted").IsSelectable, "Eight-piece use exhausts the ten-piece upgrade.");
        _test.True(f.Entry("domain").IsSelectable, "Battle burst leaves daily domain available.");
        _test.True(f.Entry("candle_heal").IsSelectable, "Battle burst leaves candle healing available.");
        using (f.CastGround("domain")) { }
        _test.False(f.Entry("candle_heal").IsSelectable, "Domain consumes the candle healing daily group.");
        f.Remove("badge");
        _test.False(f.Entry("burst").IsSelectable, "Downgrading does not refresh the same burst battle group.");

        using var other = new Fixture();
        other.Ally.SetCurrentHp(20);
        using (other.CastUnit("candle_heal", other.Ally)) { }
        _test.False(other.Entry("domain").IsSelectable, "Candle healing consumes domain daily use.");
        _test.True(other.Entry("burst_exalted").IsSelectable, "Candle healing does not consume battle burst.");
    }

    private void DomainIsRemovedWithItsSource()
    {
        using var f = new Fixture();
        using (f.CastGround("domain")) { }
        _test.True(f.Source.HasStatusEffect("lightbringer_domain"), "Accepted domain installs status.");
        f.Remove("badge");
        _test.False(f.Source.HasStatusEffect("lightbringer_domain"), "Threshold loss removes active domain.");
        f.Restore("badge");
        _test.False(f.Source.HasStatusEffect("lightbringer_domain"), "Re-equipping does not restore expired domain.");
        _test.False(f.Entry("domain").IsSelectable, "Re-equipping does not refund daily use.");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly System.Collections.Generic.Dictionary<string, (StringName itemId, EquipmentInstanceState instance)> _removed = new();
        private readonly ContentSnapshot _snapshot;
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Source;
        internal readonly BattleUnitState Ally;

        internal Fixture()
        {
            _snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "lightbringer_lifecycle", display_name = "Lightbringer",
                progression = new UnitProgress { unit_id = "lightbringer_lifecycle", display_name = "Lightbringer" }, equipment_state = new EquipmentState() };
            foreach (StringName id in _snapshot.GearSets["lightbringer_set"].MemberItemIds)
            {
                ItemDefinition item = _snapshot.Items[id];
                member.equipment_state.SetEquippedEntry(item.EquipmentSlotIds[0], id, item.GetEquipmentSlotIdsTyped(),
                    EquipmentInstanceState.CreateInstance(id, "lifecycle:" + id));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, _snapshot.Skills, _snapshot.Professions, _snapshot.Achievements, _snapshot.Items,
                _snapshot.Quests, _snapshot.Traits, null, new ProgressionIdentityCatalogData(), _snapshot.GearSets);
            Runtime.setup(_characters, _snapshot.Skills, item_defs: _snapshot.Items, trait_defs: _snapshot.Traits,
                equipment_ability_bindings: _snapshot.EquipmentAbilityBindings);
            Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Source.SetAnchorCoord(new(3, 3)); Source.faction_id = "player"; Source.control_mode = "manual";
            Source.attribute_snapshot.SetValue("hp_max", 200); Source.SetCurrentHp(200);
            Ally = BattleTestFixture.BuildUnit("ally", "player", new(4, 3), currentHp: 200);
            Ally.attribute_snapshot.SetValue("hp_max", 200);
            var enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(5, 3), currentHp: 200);
            State = BattleTestFixture.BuildFlatState("lightbringer_lifecycle", new(8, 8));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Source, Ally }, new[] { enemy });
            Runtime.SetupStateForTests(State); Prime();
        }
        internal void Prime()
        {
            Source.SetCurrentAp(3); Source.ResetPerTurnCharges();
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Source.unit_id;
            Runtime.OnEquipmentActivationAccepted(Source);
        }
        internal BattleAvailableSkillEntry EntryOrNull(string id) =>
            new BattleSkillAvailabilityService(_snapshot.Skills, _snapshot.EquipmentAbilityBindings, _snapshot.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection, WorldStep = 0, BattleState = State }).SkillEntries
                .SingleOrDefault(x => x.EntryRef.SkillId == "equipment_lightbringer_" + id);
        internal BattleAvailableSkillEntry Entry(string id) => EntryOrNull(id) ?? throw new InvalidOperationException("Missing skill " + id);
        internal void Remove(string slot)
        {
            var view = Source.GetEquipmentView();
            var instance = view.GetEquippedInstance(slot) ?? throw new InvalidOperationException("Missing slot " + slot);
            _removed[slot] = (instance.item_id, instance); view.ClearSlot(slot);
            Runtime._unit_factory.RefreshEquipmentProjection(Source); Prime();
        }
        internal void Restore(string slot)
        {
            var (id, instance) = _removed[slot]; var item = _snapshot.Items[id];
            Source.GetEquipmentView().SetEquippedEntry(slot, id, item.GetEquipmentSlotIdsTyped(), instance);
            _removed.Remove(slot); Runtime._unit_factory.RefreshEquipmentProjection(Source); Prime();
        }
        internal string SlotForInstance(StringName instanceId)
        {
            foreach (StringName id in _snapshot.GearSets["lightbringer_set"].MemberItemIds)
            {
                string slot = _snapshot.Items[id].EquipmentSlotIds[0].ToString();
                if (Source.GetEquipmentView().GetEquippedInstanceId(slot) == instanceId) return slot;
            }
            throw new InvalidOperationException("Anchor is not equipped: " + instanceId);
        }
        internal BattleEventBatch CastUnit(string id, BattleUnitState target)
        {
            Prime(); var entry = Entry(id);
            return Execute(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target, entry, entry.EntryRef.SkillId));
        }
        internal BattleEventBatch CastGround(string id)
        {
            Prime(); var entry = Entry(id); var coord = Source.GetAnchorCoord();
            var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = Source.unit_id,
                skill_entry_id = entry.EntryRef.SkillEntryId, skill_id = entry.EntryRef.SkillId, target_coord = coord };
            command.AddTargetCoord(coord); return Execute(command);
        }
        private BattleEventBatch Execute(BattleCommand command)
        {
            BattlePreview preview = Runtime.PreviewCommand(command);
            if (!preview.allowed) throw new InvalidOperationException($"{command.skill_id}: {string.Join(" | ", preview.LogLinesTyped)}");
            return Runtime.IssueCommand(command) ?? throw new InvalidOperationException("Command returned no event batch.");
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
