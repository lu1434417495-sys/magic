using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_summon_placement_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "natures_whisper_set";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            foreach (StringName movementTag in new StringName[] { "fly", "swim" })
                TestCasterPermissionsDoNotTransfer(content, movementTag);
            TestPayloadFootprintAndMovementPermissions();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Equipment summon placement regression")); }
    }

    private void TestCasterPermissionsDoNotTransfer(ContentSnapshot content, StringName movementTag)
    {
        using var f = new CombatFixture(content);
        f.Actor.AddMovementTagTyped(movementTag);
        Vector2I origin = f.Actor.GetAnchorCoord();
        BattleGridService grid = f.Runtime.GetGridService();
        for (int y = origin.Y - 2; y <= origin.Y + 2; y++)
        for (int x = origin.X - 2; x <= origin.X + 2; x++)
        {
            var coord = new Vector2I(x, y);
            if (coord != origin && grid.GetDistance(origin, coord) <= 2)
                f.State.GetCell(coord)?.SetBaseTerrain("deep_water");
        }
        Vector2I candidate = origin + Vector2I.Down;
        _test.True(grid.CanPlaceUnit(f.State, f.Actor, candidate, ignore_height: true),
            $"{movementTag} caster should itself be able to stand on the candidate deep water");
        BattleAvailableSkillEntry blocked = f.Entry("equipment_natures_whisper_rite_10");
        _test.False(blocked.IsSelectable, "terrestrial summon must not inherit the caster's water permission");
        _test.Eq(blocked.DisabledReason, new StringName("summon_no_legal_space"),
            "terrain mismatch must fail through the ordinary summon availability gate");
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, blocked,
            "equipment_natures_whisper_rite_10");
        int ap = f.Actor.GetCurrentAp();
        _test.False(f.Runtime.PreviewCommand(command)?.allowed == true, "deep-water-only placement must be rejected in canonical preview");
        using (f.Runtime.IssueCommand(command)) { }
        _test.Eq(f.Actor.GetCurrentAp(), ap, "rejected placement must preserve AP");
        _test.False(f.State.GetUnitsTyped().Any(unit => unit.SummonState.IsSummoned && unit.IsAlive()),
            "rejected placement must not admit a summon");
        _test.Eq(f.Actor.EquipmentTemporalState.HealingAreas.Count, 0, "rejected placement must not create a healing area");

        f.State.GetCell(candidate).SetBaseTerrain("land");
        BattleAvailableSkillEntry allowed = f.Entry("equipment_natures_whisper_rite_10");
        _test.True(allowed.IsSelectable, "opening one legal land cell must prove the rejected attempt preserved daily usage");
        var valid = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, allowed,
            "equipment_natures_whisper_rite_10");
        _test.True(f.Runtime.PreviewCommand(valid)?.allowed == true, "the same summon should preview legally on ordinary land");
        _test.Eq(f.Actor.GetCurrentAp(), ap, "legal placement preview must preserve AP");
        using (f.Runtime.IssueCommand(valid)) { }
        BattleUnitState summoned = f.State.GetUnitsTyped().SingleOrDefault(unit => unit.SummonState.IsSummoned && unit.IsAlive());
        _test.True(summoned != null, "the real command should create the terrestrial guardian on land");
        if (summoned != null)
        {
            _test.Eq(summoned.GetAnchorCoord(), candidate, "the real summon must use the only legal land cell");
            _test.False(summoned.GetMovementTagsReadViewTyped().Tags.Contains(movementTag),
                "the admitted summon must retain only its own authored movement permissions");
        }
        _test.Eq(f.Actor.GetCurrentAp(), ap - 3, "only the successful rite should spend its three AP");
        f.Runtime.OnEquipmentActivationEnded(f.Actor);
        f.Actor.ResetTurnStateForTurnStartTyped(); f.Actor.ResetPerTurnCharges(); f.Actor.SetCurrentAp(6);
        f.State.PhaseKind = BattlePhaseKind.UnitActing; f.State.active_unit_id = f.Actor.unit_id;
        f.Runtime.OnEquipmentActivationStarted(f.Actor); f.Runtime.OnEquipmentActivationAccepted(f.Actor);
        _test.Eq(f.Entry("equipment_natures_whisper_rite_10").DisabledReason,
            new StringName("equipment_skill_usage_exhausted"), "successful placement must commit the shared daily use once");
    }

    private void TestPayloadFootprintAndMovementPermissions()
    {
        BattleState state = BattleTestFixture.BuildFlatState("summon_placement_geometry", new(4, 4));
        using var grid = new BattleGridService();
        Vector2I cell = new(1, 1);
        state.GetCell(cell + Vector2I.Right).SetBaseTerrain("deep_water");
        var largeWalker = new SummonUnitsActionPayloadDefinition { BodySizeCategory = "large" };
        _test.False(BattleEquipmentSummonAvailabilityRules.CanPlaceSummon(state, grid, largeWalker, cell),
            "large summon must validate every occupied cell rather than a one-cell proxy");
        var mediumWalker = new SummonUnitsActionPayloadDefinition { BodySizeCategory = "medium" };
        _test.True(BattleEquipmentSummonAvailabilityRules.CanPlaceSummon(state, grid, mediumWalker, cell),
            "one-cell summon should remain legal beside an unoccupied deep-water cell");
        var largeSwimmer = new SummonUnitsActionPayloadDefinition
            { BodySizeCategory = "large", MovementTags = new StringName[] { "swim" } };
        _test.True(BattleEquipmentSummonAvailabilityRules.CanPlaceSummon(state, grid, largeSwimmer, cell),
            "authored swimming belongs to the summon and must permit its full footprint on water");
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

        internal CombatFixture(ContentSnapshot content)
        {
            _content = content;
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "nature_actor", display_name = "Nature",
                progression = new UnitProgress { unit_id = "nature_actor", character_level = 20 }, equipment_state = new() };
            foreach (StringName id in content.GearSets[SetId].MemberItemIds)
            {
                var item = content.Items[id];
                var slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                    EquipmentInstanceState.CreateInstance(id, "nature:" + id));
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
            Actor.SetNaturalWeaponProjectionTyped("panther_test_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("panther_enemy", "enemy", new(4, 2), currentHp: 1000);
            Other = BattleTestFixture.BuildUnit("panther_other", "enemy", new(4, 3), currentHp: 1000);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Enemy); BonusStepRuntimeFixture.EnsureCombatAttributes(Other);
            Enemy.attribute_snapshot.SetValue("armor_class", 10); Other.attribute_snapshot.SetValue("armor_class", 10);
            State = BattleTestFixture.BuildFlatState("panther_runtime", new(12, 10));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Enemy, Other });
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
        internal void Move(Vector2I target)
        {
            using var batch = Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Move,
                unit_id = Actor.unit_id, target_coord = target });
        }
        internal BattleAvailableSkillEntry Entry(StringName skill)
        {
            var entries = new BattleSkillAvailabilityService(_content.Skills, _content.EquipmentAbilityBindings, _content.Items)
                .BuildView(new BattleSkillAvailabilityQuery { User = Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries;
            var matches = entries.Where(value => value.EntryRef.SkillId == skill).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException($"Expected one entry for {skill}, got {matches.Length}; available: "
                    + string.Join(", ", entries.Select(value => value.EntryRef.SkillId.ToString()))
                    + $"; actor={Actor.unit_id}, phase={State.PhaseKind}, active={State.active_unit_id}, "
                    + $"steps={Actor.MovementAttackState.Steps}, action={Actor.MovementAttackState.NormalActionSerial}");
            return matches[0];
        }
        internal BattleCommand Ground(BattleAvailableSkillEntry entry, Vector2I destination) => new()
        {
            CommandKind = BattleCommandKind.Skill, unit_id = Actor.unit_id, skill_entry_id = entry.EntryRef.SkillEntryId,
            skill_id = entry.EntryRef.SkillId, target_coord = destination,
        };
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }

}
