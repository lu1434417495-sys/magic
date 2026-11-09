using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class TemporarySkillRuntimeFixture : IDisposable
{
    private readonly CharacterManagementModule _characters = new();
    private readonly List<BattleCommand> _commands = new();
    internal ContentSnapshot Snapshot { get; } = GameSessionTestFactory.GetProcessSnapshot();
    internal BattleRuntimeModule Runtime { get; } = new();
    internal BattleState State { get; }
    internal BattleUnitState Actor { get; }
    internal BattleUnitState Target { get; }
    internal BattleUnitState Observer { get; }
    internal InspectResolver Resolver { get; } = new();
    internal IReadOnlyDictionary<StringName, SkillDefinition> Skills => Snapshot.Skills;
    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings => Snapshot.EquipmentAbilityBindings;

    internal TemporarySkillRuntimeFixture(bool fullSetAtStart = true)
    {
        var party = new PartyState();
        var member = new PartyMemberState
        {
            member_id = "apprentice", display_name = "Apprentice",
            progression = new UnitProgress { unit_id = "apprentice", display_name = "Apprentice" },
            equipment_state = new EquipmentState(),
        };
        foreach (StringName itemId in Snapshot.GearSets["eternal_apprentice_set"].MemberItemIds)
        {
            if (!fullSetAtStart && Snapshot.Items[itemId].GetEquipmentSlotIdsTyped().Contains((StringName)"badge")) continue;
            ItemDefinition item = Snapshot.Items[itemId];
            member.equipment_state.SetEquippedEntry(item.GetEquipmentSlotIdsTyped()[0], itemId,
                item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(itemId, "temporary-test:" + itemId));
        }
        party.SetMemberState(member);
        party.active_member_ids.Add(member.member_id);
        party.leader_member_id = member.member_id;
        _characters.setup(party, Skills, Snapshot.Professions, Snapshot.Achievements, Snapshot.Items,
            Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime.setup(_characters, Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Bindings);
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime, Resolver);
        var hitResolver = new FixedHitResolver(10);
        BattleTestFixture.ConfigureHitResolverForTests(Runtime, hitResolver);
        Resolver.CommandHitResolver = hitResolver;
        Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
        Actor.faction_id = "player";
        Actor.control_mode = "manual";
        Actor.SetAnchorCoord(new(2, 2));
        InitializeResources(Actor);

        Target = BattleTestFixture.BuildUnit("enemy_caster", "enemy", new(4, 2), currentHp: 500);
        Target.control_mode = "manual";
        InitializeResources(Target);
        Target.AddKnownActiveSkill("mage_blur");
        Target.SetKnownSkillLevelTyped("mage_blur", 7);
        Observer = Actor.DuplicateForPreview();
        Observer.unit_id = "enemy_observer";
        Observer.source_member_id = "";
        Observer.faction_id = "enemy";
        Observer.SetAnchorCoord(new(4, 3));
        State = BattleTestFixture.BuildFlatState("temporary_skills", new(16, 16));
        State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
        BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Target, Observer });
        Runtime.SetupStateForTests(State);
        Prime();
    }

    private static void InitializeResources(BattleUnitState unit)
    {
        unit.attribute_snapshot.SetValue("hp_max", 500);
        unit.attribute_snapshot.SetValue("mp_max", 500);
        unit.attribute_snapshot.SetValue("stamina_max", 100);
        unit.attribute_snapshot.SetValue("intelligence", 18);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetCombatResources(500, 500, 100, 0, 4, 8);
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
    }

    internal void Prime(BattleUnitState unit = null, int ap = 4)
    {
        unit ??= Actor;
        unit.ResetPerTurnCharges();
        unit.ResetTurnStateForTurnStartTyped();
        unit.SetCurrentAp(ap);
        State.PhaseKind = BattlePhaseKind.UnitActing;
        State.active_unit_id = unit.unit_id;
        Runtime.OnEquipmentActivationAccepted(unit);
    }

    internal IReadOnlyList<BattleAvailableSkillEntry> Entries(BattleUnitState unit = null) =>
        new BattleSkillAvailabilityService(Skills, Bindings, Snapshot.Items).BuildView(
            new BattleSkillAvailabilityQuery
            {
                User = unit ?? Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                IncludeTemporarySkills = true, Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = 0, BattleState = State,
            }).SkillEntries;

    internal BattleAvailableSkillEntry EquipmentEntry(string shortId) => Entries().Single(entry =>
        entry.EntryRef.SkillId == "equipment_eternal_apprentice_" + shortId);
    internal BattleAvailableSkillEntry TemporaryEntry(string skillId) => Entries().Single(entry =>
        entry.EntryRef.SkillId == skillId && entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy);

    internal BattleCommand UnitCommand(BattleUnitState unit, BattleAvailableSkillEntry entry, BattleUnitState target)
    {
        var command = new BattleCommand
        {
            CommandKind = entry.IsTemporaryPreparation ? BattleCommandKind.PrepareTemporarySkill : BattleCommandKind.Skill, unit_id = unit.unit_id,
            skill_id = entry.EntryRef.SkillId, skill_entry_id = entry.EntryRef.SkillEntryId,
            target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        _commands.Add(command);
        return command;
    }

    internal BattleEventBatch Execute(BattleCommand command)
    {
        BattlePreview preview = Runtime.PreviewCommand(command);
        if (!preview.allowed)
            throw new InvalidOperationException($"{command.skill_id}: {string.Join(" | ", preview.LogLinesTyped)}");
        return Runtime.IssueCommand(command) ?? throw new InvalidOperationException("No command result batch.");
    }

    internal void RemoveSlot(StringName slot)
    {
        Actor.GetEquipmentView().ClearSlot(slot);
        Runtime._unit_factory.RefreshEquipmentProjection(Actor);
        InitializeResources(Actor);
        Prime();
    }

    public void Dispose()
    {
        foreach (BattleCommand command in _commands) BattleTestFixture.DisposeBattleCommand(command);
        BattleTestFixture.DisposeBattleFixture(Runtime, State);
        _characters.Dispose();
    }

    internal sealed class InspectResolver : FixedRollDamageResolver
    {
        internal Action<BattleUnitState, BattleUnitState> AfterResolution;
        internal FixedHitResolver CommandHitResolver;
        internal void SetAttackRoll(int roll)
        {
            if (CommandHitResolver != null) CommandHitResolver.fixed_roll = roll;
            using var rolls = new Godot.Collections.Array { roll, roll, roll, roll };
            SetRolls(null, rolls);
        }
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
        {
            var result = base.ResolveEffects(source, target, effects,
                (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { 1 }));
            AfterResolution?.Invoke(source, target);
            return result;
        }
    }
}
