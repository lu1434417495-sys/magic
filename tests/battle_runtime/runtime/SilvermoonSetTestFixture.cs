using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Uses published item/trait/set definitions and the production ally factory.
// Only random rolls and combat resources are controlled by the fixture.
internal sealed class SilvermoonSetTestFixture : IDisposable
{
    internal static readonly (StringName ItemId, StringName SlotId)[] Members =
    {
        ("armor_silvermoon_ranger_head", "head"),
        ("armor_silvermoon_ranger_body", "body"),
        ("armor_silvermoon_ranger_hands", "hands"),
        ("armor_silvermoon_ranger_feet", "feet"),
        ("acc_silvermoon_ranger_cloak", "cloak"),
        ("acc_silvermoon_ranger_necklace", "necklace"),
        ("acc_silvermoon_ranger_ring_1", "ring_1"),
        ("acc_silvermoon_ranger_ring_2", "ring_2"),
        ("acc_silvermoon_ranger_trinket", "special_trinket"),
        ("acc_silvermoon_ranger_badge", "badge"),
    };
    private readonly CharacterManagementModule _characters;
    private readonly PartyState _party;
    private bool _disposed;
    internal BattleRuntimeModule Runtime { get; }
    internal ContentSnapshot Snapshot { get; }
    internal BattleUnitState Source { get; }
    internal BattleState State => Runtime.GetState();
    internal SilvermoonControlledDamageResolver Resolver => (SilvermoonControlledDamageResolver)Runtime.GetDamageResolver();
    internal IReadOnlyDictionary<StringName, SkillDefinition> Skills => Snapshot.Skills;
    internal IReadOnlyDictionary<StringName, ItemDefinition> Items => Snapshot.Items;
    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings => Snapshot.EquipmentAbilityBindings;

    internal SilvermoonSetTestFixture(int pieces = 10, StringName weaponId = default)
    {
        Snapshot = GameSessionTestFactory.GetProcessSnapshot();
        _party = new PartyState();
        var equipment = new EquipmentState();
        foreach (var member in Members.Take(pieces))
            equipment.SetEquippedEntry(member.SlotId, member.ItemId, new[] { member.SlotId },
                EquipmentInstanceState.CreateInstance(member.ItemId, $"silvermoon_test_{member.SlotId}"));
        if (weaponId == default || weaponId == "") weaponId = "ash_longbow";
        equipment.SetEquippedEntry("main_hand", weaponId, new StringName[] { "main_hand", "off_hand" },
            EquipmentInstanceState.CreateInstance(weaponId, "silvermoon_test_weapon"));
        _party.SetMemberState(new PartyMemberState
        {
            member_id = "hero", display_name = "银月游侠",
            progression = new UnitProgress { unit_id = "hero", display_name = "银月游侠" },
            equipment_state = equipment,
        });
        _party.active_member_ids.Add("hero");
        _party.leader_member_id = "hero";
        _characters = new CharacterManagementModule();
        _characters.setup(_party, Skills, Snapshot.Professions, Snapshot.Achievements, Items,
            Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime = new BattleRuntimeModule();
        Runtime.setup(_characters, Skills, item_defs: Items, trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Bindings);
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new SilvermoonControlledDamageResolver());
        Runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
        Source = Runtime._unit_factory.BuildAllyUnits(_party, null).Single();
        Learn("basic_attack");
        Source.faction_id = "ally";
        Source.SetAnchorCoord(new Vector2I(1, 3));
        Source.attribute_snapshot.SetValue("hp_max", 1000);
        Source.attribute_snapshot.SetValue("mp_max", 500);
        Source.attribute_snapshot.SetValue("stamina_max", 500);
        Source.attribute_snapshot.SetValue("aura_max", 100);
        Source.attribute_snapshot.SetValue("constitution", 22);
        Source.attribute_snapshot.SetValue("attack_bonus", 8);
        Source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        Source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        Source.SetCombatResources(1000, 500, 500, 100, 3, 4);
    }

    internal BattleState Setup(bool night = false, params BattleUnitState[] enemies)
    {
        var state = BattleTestFixture.BuildFlatState("silvermoon_formal", new Vector2I(12, 10));
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
            new Godot.Collections.Dictionary { ["world_step"] = night ? 12 : 7 }));
        BattleTestFixture.InstallUnits(state, new[] { Source }, enemies);
        Runtime.SetupStateForTests(state);
        ResetActivation();
        return state;
    }

    internal void ResetActivation(StringName skillId = default)
    {
        Source.ResetPerTurnCharges();
        Source.ResetTurnStateForTurnStartTyped();
        Source.SetCombatResources(Source.GetCurrentHp(), Source.GetCurrentMp(), 500, 100, 3, 4);
        if (skillId != default && skillId != "") Source.SetCooldownTyped(skillId, 0);
        State.PhaseKind = BattlePhaseKind.UnitActing;
        State.active_unit_id = Source.unit_id;
    }

    internal void Learn(StringName skillId, int level = 1)
    {
        _party.GetMemberState("hero").progression.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = skillId, skill_level = level, is_learned = true,
        });
        Source.AddKnownActiveSkill(skillId);
        Source.SetKnownSkillLevelTyped(skillId, level, preserveZero: level == 0);
    }

    internal BattleAvailableSkillEntry EquipmentSkill(StringName skillId) =>
        new BattleSkillAvailabilityService(Skills, Bindings, Items).BuildView(new BattleSkillAvailabilityQuery
        {
            User = Source, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
            WorldStep = State.GetEnvironmentSnapshot().WorldStep, BattleState = State,
        }).SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == skillId);

    internal BattleCommand Command(StringName skillId, BattleUnitState target, bool equipment = false)
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = Source.unit_id, skill_id = skillId,
            skill_entry_id = equipment ? EquipmentSkill(skillId)?.EntryRef.SkillEntryId ?? new StringName("")
                : BattleSkillEntryIds.KnownSkill(skillId),
            target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        return command;
    }

    internal BattleEventBatch Advance(int tu)
    {
        State.phase = "timeline_running"; State.active_unit_id = "";
        State.timeline.ready_unit_ids.Clear(); State.timeline.tu_per_tick = 5;
        foreach (var unit in State.GetUnitsTyped()) unit.SetActionThresholdTyped(1_000_000);
        return Runtime.advance(tu / 5);
    }

    internal static BattleUnitState Enemy(string id = "enemy", int hp = 2000, Vector2I? coord = null)
    {
        var unit = BattleTestFixture.BuildUnit(id, "enemy", coord ?? new Vector2I(4, 3), currentHp: hp);
        unit.attribute_snapshot.SetValue("hp_max", hp);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        BattleTestFixture.DisposeBattleFixture(Runtime, Runtime.GetState());
        _characters.Dispose();
    }
}

internal partial class SilvermoonControlledDamageResolver : FixedHitMaxDamageResolver
{
    internal int SaveRoll { get; set; } = 1;
    internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source,
        BattleUnitState target, IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context) =>
        base.ResolveEffects(source, target, effects,
            (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { SaveRoll }));
}
