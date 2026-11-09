using System;
using System.Linq;
using Godot;

public partial class run_blood_moon_borrow_form_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            using (var fixture = new Fixture())
            {
                var baseline = fixture.Unit.GetWeaponProjectionReadViewTyped().Values;
                _test.Eq(baseline.OneHandedDice.DiceSides, 4, "Cloak alone keeps ordinary unarmed damage.");
                fixture.Cast();
                _test.True(fixture.Unit.HasStatusEffect("bloodmoon_borrow_form"), "Production command activates borrowed form.");
                _test.Eq(fixture.Unit.GetWeaponProjectionReadViewTyped().Values.OneHandedDice.DiceSides, 8, "Active claws use 1D8.");
                fixture.State.timeline.current_tu = 120;
                fixture.Runtime.ReconcileEquipmentTemporalState();
                _test.False(fixture.Unit.HasStatusEffect("bloodmoon_borrow_form"), "Absolute 120 TU expiry removes the borrowed form.");
                _test.Eq(fixture.Unit.GetWeaponProjectionReadViewTyped().Values.OneHandedDice.DiceSides, 4, "Expiring form restores the original unarmed profile.");
                _test.False(fixture.Entry().IsSelectable, "Removing form does not refund cloak daily use.");
            }
            using (var fixture = new Fixture(equippedWeapon: true))
            {
                var baseline = fixture.Unit.GetWeaponProjectionReadViewTyped().Values;
                fixture.Cast();
                var active = fixture.Unit.GetWeaponProjectionReadViewTyped().Values;
                _test.Eq(active.ProfileTypeId, baseline.ProfileTypeId, "Borrowed claws keep the equipped weapon identity.");
                _test.Eq(active.OneHandedDice.DiceSides, baseline.OneHandedDice.DiceSides, "Claws do not replace equipped weapon dice.");
            }
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Blood moon borrowed form production command regression"));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ContentSnapshot _snapshot = GameSessionTestFactory.GetProcessSnapshot();
        private readonly CharacterManagementModule _characters = new();
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Unit;

        internal Fixture(bool equippedWeapon = false)
        {
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "bloodmoon_borrow", display_name = "Hunter",
                progression = new UnitProgress { unit_id = "bloodmoon_borrow" }, equipment_state = new EquipmentState() };
            Equip(member.equipment_state, "acc_blood_moon_hunter_cloak", "cloak");
            if (equippedWeapon) Equip(member.equipment_state, "curved_scimitar", "main_hand");
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, _snapshot.Skills, _snapshot.Professions, _snapshot.Achievements, _snapshot.Items,
                _snapshot.Quests, _snapshot.Traits, null, new ProgressionIdentityCatalogData(), _snapshot.GearSets);
            Runtime.setup(_characters, _snapshot.Skills, item_defs: _snapshot.Items, trait_defs: _snapshot.Traits,
                equipment_ability_bindings: _snapshot.EquipmentAbilityBindings);
            Unit = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Unit.SetAnchorCoord(new(2, 2)); Unit.faction_id = "player"; Unit.control_mode = "manual";
            State = BattleTestFixture.BuildFlatState("bloodmoon_borrow", new(7, 7));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Unit }, new[] { BattleTestFixture.BuildUnit("enemy", "enemy", new(5, 5), currentHp: 200) });
            Runtime.SetupStateForTests(State);
        }

        private void Equip(EquipmentState equipment, StringName id, StringName slot) => equipment.SetEquippedEntry(
            slot, id, _snapshot.Items[id].GetFinalOccupiedSlotIdsTyped(slot), EquipmentInstanceState.CreateInstance(id, "borrow:" + id));

        internal BattleAvailableSkillEntry Entry() => new BattleSkillAvailabilityService(_snapshot.Skills,
            _snapshot.EquipmentAbilityBindings, _snapshot.Items).BuildView(new BattleSkillAvailabilityQuery
            {
                User = Unit, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0,
            }).SkillEntries.Single(x => x.EntryRef.SkillId == "equipment_blood_moon_borrow_form");

        internal void Cast()
        {
            Unit.SetCurrentAp(3); State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Unit.unit_id;
            Runtime.OnEquipmentActivationAccepted(Unit);
            var entry = Entry();
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Unit, Unit, entry, entry.EntryRef.SkillId);
            BattlePreview preview = Runtime.PreviewCommand(command);
            if (!preview.allowed) throw new InvalidOperationException($"{entry.DisabledReason} / {entry.EntryRef.SourceEquipmentInstanceId}: {string.Join(" | ", preview.LogLinesTyped)}");
            using var batch = Runtime.IssueCommand(command);
        }

        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
