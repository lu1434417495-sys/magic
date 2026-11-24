using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Production ring projection and runtime bindings; small spells isolate command routes.
internal sealed class FlameMageSpellCommandFixture : IDisposable
{
    internal const string GroundId = "flame_command_ground";
    internal const string UnitId = "flame_command_unit";
    internal const string MultiId = "flame_command_multi";
    private readonly CharacterManagementModule _characters;
    internal ContentSnapshot Snapshot { get; }
    internal Dictionary<StringName, SkillDefinition> Skills { get; }
    internal BattleRuntimeModule Runtime { get; }
    internal BattleUnitState Actor { get; }
    internal BattleUnitState Target { get; }
    internal BattleState State => Runtime.GetState();

    internal FlameMageSpellCommandFixture(int targetHp = 15)
    {
        Snapshot = GameSessionTestFactory.GetProcessSnapshot();
        Skills = new Dictionary<StringName, SkillDefinition>(Snapshot.Skills);
        foreach (string route in new[] { GroundId, UnitId, MultiId })
        {
            CombatEffectDefinition damage = TestSkillDefinitionProjection.BuildEffect(
                "damage", damageTag: "fire", power: 10, effectTargetTeamFilter: "enemy");
            Skills[route] = TestSkillDefinitionProjection.BuildSkill(route, route,
                tags: new StringName[] { "magic", "fire" },
                combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(route,
                    effects: new[] { damage }, targetMode: route == GroundId ? "ground" : "unit",
                    targetTeamFilter: "enemy", rangeValue: 6, apCost: 1, mpCost: 5,
                    attackResolutionMode: "direct_effect", areaPattern: "single",
                    targetSelectionMode: route == GroundId ? "single_coord" : route == MultiId ? "multi_unit" : "single_unit",
                    minTargetCount: 1, maxTargetCount: route == MultiId ? 2 : 1));
        }
        var equipment = new EquipmentState();
        equipment.SetEquippedEntry("ring_1", "acc_flame_mage_ring_1_4", new StringName[] { "ring_1" },
            EquipmentInstanceState.CreateInstance("acc_flame_mage_ring_1_4", "flame_command_ring"));
        var party = new PartyState();
        party.SetMemberState(new PartyMemberState
        {
            member_id = "hero", display_name = "Flame command caster",
            progression = new UnitProgress { unit_id = "hero", display_name = "Flame command caster" },
            equipment_state = equipment,
        });
        party.active_member_ids.Add("hero");
        party.leader_member_id = "hero";
        _characters = new CharacterManagementModule();
        _characters.setup(party, Skills, Snapshot.Professions, Snapshot.Achievements,
            Snapshot.Items, Snapshot.Quests, Snapshot.Traits, null,
            new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime = new BattleRuntimeModule();
        Runtime.setup(_characters, Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Snapshot.EquipmentAbilityBindings);
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedHitMaxDamageResolver());
        Runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
        Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
        Actor.ControlModeKind = BattleUnitControlMode.Manual;
        Actor.faction_id = "ally";
        Actor.SetAnchorCoord(new Vector2I(1, 1));
        Actor.attribute_snapshot.SetValue("hp_max", 100);
        Actor.attribute_snapshot.SetValue("mp_max", 100);
        Actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        foreach (string id in new[] { GroundId, UnitId, MultiId })
        {
            Actor.AddKnownActiveSkill(id);
            Actor.SetKnownSkillLevelTyped(id, 1);
        }
        Actor.SetCombatResources(100, 100, 100, 0, 3, 4);
        Target = BattleTestFixture.BuildUnit("flame_command_target", "enemy", new Vector2I(4, 1), currentHp: targetHp);
        Target.attribute_snapshot.SetValue("hp_max", targetHp);
        Target.SetEquipmentView(new EquipmentState());
        BattleState state = BattleTestFixture.BuildFlatState("flame_command", new Vector2I(8, 4));
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), worldStep: 0));
        BattleTestFixture.InstallUnits(state, new[] { Actor }, new[] { Target });
        Runtime.SetupStateForTests(state);
        ResetActivation();
    }

    internal void ResetActivation()
    {
        Actor.ResetPerTurnCharges();
        Actor.ResetTurnStateForTurnStartTyped();
        Actor.SetCombatResources(Actor.GetCurrentHp(), 100, 100, 0, 3, 4);
        State.PhaseKind = BattlePhaseKind.UnitActing;
        State.active_unit_id = Actor.unit_id;
    }

    internal BattleEquipmentSpellOptionSnapshot Option(StringName skillId)
    {
        SkillDefinition skill = Skills[skillId];
        return BattleEquipmentSpellOptionRules.Query(Runtime._equipment_ability_runtime_service,
            Actor, skill, skill.CombatProfile.EffectDefinitions, Runtime.GetBattleWorldStep(), State.timeline.current_tu);
    }

    internal BattleCommand Command(StringName skillId, bool boosted = false)
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = Actor.unit_id,
            skill_id = skillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId),
            target_unit_id = skillId == GroundId ? new StringName("") : Target.unit_id,
            target_coord = Target.GetAnchorCoord(),
        };
        command.SetEquipmentSpellModifierId(boosted ? Option(skillId).ModifierId : new StringName(""));
        if (skillId == GroundId) command.AddTargetCoord(Target.GetAnchorCoord());
        else command.AddTargetUnitId(Target.unit_id);
        return command;
    }

    public void Dispose()
    {
        BattleTestFixture.DisposeBattleFixture(Runtime, State);
        _characters.Dispose();
    }
}
