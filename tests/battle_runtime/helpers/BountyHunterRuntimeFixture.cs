using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>Production content with controlled P/HP. Does not claim natural rank-12 acquisition.</summary>
internal sealed class BountyHunterRuntimeFixture : IDisposable
{
    internal readonly ContentSnapshot Snapshot = GameSessionTestFactory.GetProcessSnapshot();
    private readonly CharacterManagementModule _characters = new();
    internal readonly BattleRuntimeModule Runtime = new();
    internal readonly BattleState State;
    internal readonly BattleUnitState Source;
    internal readonly BattleUnitState Prey;
    internal readonly BattleUnitState OtherPrey;
    internal BattleUnitState NextPrey => OtherPrey;
    internal readonly BattleUnitState Ally;
    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings => Snapshot.EquipmentAbilityBindings;
    internal IReadOnlyDictionary<StringName, SkillDefinition> Skills => Snapshot.Skills;
    internal IReadOnlyDictionary<StringName, ItemDefinition> Items => Snapshot.Items;
    internal string Group => BattleEquipmentHuntRules.GetActiveProfiles(State, Source)
        .Select(p => p.Profile).First(p => p.CaptureBattleLimit > 0).LogicalGroupId;

    internal BountyHunterRuntimeFixture()
    {
        var party = new PartyState();
        var member = new PartyMemberState { member_id = "bounty_hud", display_name = "锁链契约·赏金猎人",
            progression = new UnitProgress { unit_id = "bounty_hud", character_level = 20 }, equipment_state = new EquipmentState() };
        foreach (StringName id in Snapshot.GearSets["bounty_hunter_set"].MemberItemIds)
        {
            var item = Snapshot.Items[id];
            member.equipment_state.SetEquippedEntry(item.EquipmentSlotIds[0], id, item.GetEquipmentSlotIdsTyped(),
                EquipmentInstanceState.CreateInstance(id, "bounty-hud:" + id));
        }
        party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
        _characters.setup(party, Snapshot.Skills, Snapshot.Professions, Snapshot.Achievements, Snapshot.Items,
            Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime.setup(_characters, Snapshot.Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Snapshot.EquipmentAbilityBindings);
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedRollDamageResolver());
        Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
        Source.SetAnchorCoord(new(2, 2)); Source.faction_id = "player"; Source.control_mode = "manual";
        Prey = Enemy("bounty_prey", "当前猎物", new(3, 2));
        OtherPrey = Enemy("bounty_next", "另一目标", new(3, 3));
        Ally = Enemy("bounty_ally", "同伴", new(1, 2)); Ally.faction_id = "player";
        State = BattleTestFixture.BuildFlatState("bounty_hud_fixture", new(10, 10));
        State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
        BattleTestFixture.InstallUnits(State, new[] { Source, Ally }, new[] { Prey, OtherPrey });
        Runtime.SetupStateForTests(State);
        Prime(); Runtime.OnEquipmentActivationStarted(Source); Runtime.OnEquipmentActivationAccepted(Source);
        var entry = new BattleSkillAvailabilityService(Snapshot.Skills, Snapshot.EquipmentAbilityBindings, Snapshot.Items)
            .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 })
            .SkillEntries.Single(x => x.EntryRef.SkillId == "equipment_bounty_hunter_mark");
        using (Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, Prey, entry, entry.EntryRef.SkillId))) { }
        // Formal startup/equipment projection precedes this deliberate test weapon.
        Source.SetNaturalWeaponProjectionTyped("bounty_hud_weapon", "physical_pierce", 1,
            new WeaponDice { dice_count = 1, dice_sides = 6 }, "natural");
        WeaponAbilityCommandTestSupport.PrimeBasicAttack(Source);
        var weapon = Source.GetWeaponProjectionReadViewTyped().Values;
        if (weapon.ProfileKind != "natural" || weapon.OneHandedDice.DiceCount != 1 || weapon.OneHandedDice.DiceSides != 6)
            throw new InvalidOperationException("Bounty hunter fixture requires a live natural 1D6 weapon projection after startup.");
        Prime();
    }

    private static BattleUnitState Enemy(string id, string name, Vector2I position)
    {
        var unit = BattleTestFixture.BuildUnit(id, "enemy", position, currentHp: 500);
        unit.display_name = name; unit.attribute_snapshot.SetValue("hp_max", 1000);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.attribute_snapshot.SetValue("agility", 10); unit.attribute_snapshot.SetValue("agility_modifier", 0);
        unit.battle_sprite_asset_id = "battle.unit.player.warrior";
        return unit;
    }
    internal void Prime()
    {
        Source.SetCurrentAp(4); Source.SetCurrentStamina(Math.Max(Source.attribute_snapshot.GetValue("stamina_max"), 0)); Source.ResetPerTurnCharges();
        State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Source.unit_id;
    }
    internal void SetPoints(int value)
    {
        BattleEquipmentHuntRules.ReconcileProgress(State);
        Source.EquipmentTemporalState.HuntProgress[Group].Points = value;
    }
    internal void Begin(BattleUnitState unit = null)
    {
        unit ??= Source;
        unit.SetCurrentAp(4); unit.SetCurrentStamina(Math.Max(unit.attribute_snapshot.GetValue("stamina_max"), 0)); unit.ResetPerTurnCharges();
        State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = unit.unit_id;
        Runtime.OnEquipmentActivationStarted(unit); Runtime.OnEquipmentActivationAccepted(unit);
    }
    internal void ResetActivation() => Begin();
    internal BattleAvailableSkillEntry Entry(string skillId)
    {
        if (skillId == "mark") skillId = "equipment_bounty_hunter_mark";
        return new BattleSkillAvailabilityService(Skills, Bindings, Items)
            .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 })
            .SkillEntries.Single(x => x.EntryRef.SkillId.ToString() == skillId);
    }
    internal BattleCommand Command(string skillId, BattleUnitState target)
    {
        var entry = Entry(skillId);
        return WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target, entry, entry.EntryRef.SkillId);
    }
    internal BattleCommand Command(BattleAvailableSkillEntry entry, BattleUnitState target) =>
        WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target, entry, entry.EntryRef.SkillId);
    internal SnapshotTestRuntime HudContext() => new()
    {
        BattleState = State, BattleRuntime = Runtime, SkillDefinitions = Snapshot.Skills,
        ItemDefinitions = Snapshot.Items, GearSetDefinitions = Snapshot.GearSets,
        TraitDefinitions = Snapshot.Traits, EquipmentAbilityBindings = Snapshot.EquipmentAbilityBindings, WorldStep = 0,
    };
    public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
}
