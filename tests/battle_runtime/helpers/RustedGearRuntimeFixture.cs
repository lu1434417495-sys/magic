using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>Controlled production equipment projection and formal command runtime.</summary>
internal sealed class RustedGearRuntimeFixture : IDisposable
{
    private readonly CharacterManagementModule _characters = new();
    private readonly List<BattleCommand> _commands = new();
    internal ContentSnapshot Snapshot { get; } = GameSessionTestFactory.GetProcessSnapshot();
    internal BattleRuntimeModule Runtime { get; } = new();
    internal BattleState State { get; }
    internal BattleUnitState Source { get; }
    internal BattleUnitState Ally { get; }
    internal BattleUnitState Enemy { get; }
    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings => Snapshot.EquipmentAbilityBindings;

    internal RustedGearRuntimeFixture(int pieces = 10)
    {
        var party = new PartyState();
        var member = new PartyMemberState
        {
            member_id = "rusted_gear_wearer", display_name = "不息机心",
            progression = new UnitProgress { unit_id = "rusted_gear_wearer", character_level = 12 },
            equipment_state = new EquipmentState(),
        };
        foreach (StringName itemId in Snapshot.GearSets["rusted_gear_set"].MemberItemIds.Take(pieces))
        {
            ItemDefinition item = Snapshot.Items[itemId];
            member.equipment_state.SetEquippedEntry(item.GetEquipmentSlotIdsTyped()[0], itemId,
                item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(itemId, "rusted-fixture:" + itemId));
        }
        party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
        _characters.setup(party, Snapshot.Skills, Snapshot.Professions, Snapshot.Achievements, Snapshot.Items,
            Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime.setup(_characters, Snapshot.Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Bindings);
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedRollDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(20));
        Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
        Source.SetAnchorCoord(new(3, 3)); Source.faction_id = "player"; Source.control_mode = "manual";
        Source.battle_sprite_asset_id = "battle.unit.player.warrior";
        Source.attribute_snapshot.SetValue("hp_max", 240); Source.SetCurrentHp(240);
        Ally = Unit("rusted_gear_ally", "护板受益者", "player", new(4, 4));
        Enemy = Unit("rusted_gear_enemy", "敌方攻击者", "enemy", new(4, 3));
        Enemy.SetNaturalWeaponProjectionTyped("fixture_weapon", "physical_blunt", 1,
            new WeaponDice { dice_count = 1, dice_sides = 6, flat_bonus = 5 }, "natural");
        WeaponAbilityCommandTestSupport.PrimeBasicAttack(Enemy);
        State = BattleTestFixture.BuildFlatState("rusted_gear_consumers", new(12, 10));
        State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
        BattleTestFixture.InstallUnits(State, new[] { Source, Ally }, new[] { Enemy });
        Runtime.SetupStateForTests(State);
        foreach (BattleUnitState unit in State.GetUnitsTyped()) unit.EnsureCooldownAnchorTyped(0);
        Begin();
    }

    private static BattleUnitState Unit(string id, string name, string faction, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 240);
        unit.display_name = name; unit.battle_sprite_asset_id = "battle.unit.player.warrior";
        unit.attribute_snapshot.SetValue("hp_max", 240); unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.attribute_snapshot.SetValue("agility", 10); unit.control_mode = "manual";
        return unit;
    }

    internal void Prime(BattleUnitState unit = null, int ap = 8)
    {
        unit ??= Source;
        unit.ResetPerTurnCharges(); unit.ResetTurnStateForTurnStartTyped(); unit.SetCurrentAp(ap);
        State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = unit.unit_id;
    }
    internal void Begin(BattleUnitState unit = null)
    {
        unit ??= Source; Prime(unit); Runtime.OnEquipmentActivationStarted(unit); Runtime.OnEquipmentActivationAccepted(unit);
    }
    internal void Advance(int now)
    {
        if (now < State.timeline.current_tu) throw new ArgumentOutOfRangeException(nameof(now));
        int elapsed = now - State.timeline.current_tu;
        State.timeline.current_tu = now;
        foreach (BattleUnitState unit in State.GetUnitsTyped())
        {
            BattleStatusDurationRules.AdvanceUnitProjection(unit, elapsed);
            unit.AdvanceCooldownClockToTyped(now, 1);
        }
        Runtime.ReconcileEquipmentTemporalState();
        Prime();
    }
    internal BattleAvailableSkillEntry Entry(string suffix) => new BattleSkillAvailabilityService(Snapshot.Skills, Bindings, Snapshot.Items)
        .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries
        .Single(entry => entry.EquipmentGrantedActionId == suffix || entry.EntryRef.SkillId == suffix
            || entry.EntryRef.SkillId == "equipment_rusted_gear_" + suffix);

    internal BattleCommand Command(string suffix, BattleUnitState target = null)
    {
        BattleAvailableSkillEntry entry = Entry(suffix);
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target ?? Source, entry, entry.EntryRef.SkillId);
        _commands.Add(command); return command;
    }
    internal BattleCommand Command(string suffix, Vector2I coord)
    {
        BattleAvailableSkillEntry entry = Entry(suffix);
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = Source.unit_id,
            skill_id = entry.EntryRef.SkillId, skill_entry_id = entry.EntryRef.SkillEntryId, target_coord = coord };
        command.AddTargetCoord(coord); _commands.Add(command); return command;
    }
    internal void Execute(string suffix, BattleUnitState target = null)
    {
        BattleCommand command = Command(suffix, target);
        BattlePreview preview = Runtime.PreviewCommand(command);
        if (!preview.allowed) throw new InvalidOperationException($"{command.skill_id}: {string.Join(" | ", preview.LogLinesTyped)}");
        using var batch = Runtime.IssueCommand(command);
    }
    internal SnapshotTestRuntime HudContext() => new()
    {
        BattleState = State, BattleRuntime = Runtime, SkillDefinitions = Snapshot.Skills,
        ItemDefinitions = Snapshot.Items, GearSetDefinitions = Snapshot.GearSets, TraitDefinitions = Snapshot.Traits,
        EquipmentAbilityBindings = Bindings, WorldStep = 0,
    };
    public void Dispose()
    {
        foreach (BattleCommand command in _commands) BattleTestFixture.DisposeBattleCommand(command);
        BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose();
    }
}
