using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BonusStepRuntimeFixture : IDisposable
{
    private readonly CharacterManagementModule _characters = new();
    internal ContentSnapshot Snapshot { get; } = GameSessionTestFactory.GetProcessSnapshot();
    internal BattleRuntimeModule Runtime { get; } = new();
    internal BattleState State { get; }
    internal BattleUnitState Actor { get; }
    internal BattleUnitState Enemy { get; }
    internal BonusStepRuntimeFixture(int pieces = 10)
    {
        var party = new PartyState();
        var member = new PartyMemberState { member_id = "bonus_step_actor", display_name = "沙漠之蝎",
            progression = new UnitProgress { unit_id = "bonus_step_actor", character_level = 12 }, equipment_state = new() };
        var members = Snapshot.GearSets["desert_scorpion_set"].MemberItemIds;
        foreach (var itemId in members.Where(id => pieces >= 10 || id != "armor_desert_scorpion_head"))
        {
            var item = Snapshot.Items[itemId];
            member.equipment_state.SetEquippedEntry(item.GetEquipmentSlotIdsTyped()[0], itemId,
                item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(itemId, "bonus-step:" + itemId));
        }
        party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
        _characters.setup(party, Snapshot.Skills, Snapshot.Professions, Snapshot.Achievements, Snapshot.Items,
            Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime.setup(_characters, Snapshot.Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Snapshot.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedRollDamageResolver());
        BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(20));
        Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
        Actor.SetAnchorCoord(new(5, 4)); Actor.faction_id = "player"; Actor.control_mode = "manual";
        Actor.battle_sprite_asset_id = "battle.unit.player.warrior";
        Actor.attribute_snapshot.SetValue("hp_max", 300); Actor.attribute_snapshot.SetValue("armor_class", 10); Actor.SetCurrentHp(300);
        EnsureCombatAttributes(Actor);
        Actor.SetNaturalWeaponProjectionTyped("bonus_step_weapon", "physical_blunt", 1,
            new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
        WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
        Enemy = BattleTestFixture.BuildUnit("bonus_step_enemy", "enemy", new(6, 4), currentHp: 1000);
        Enemy.attribute_snapshot.SetValue("armor_class", 10);
        EnsureCombatAttributes(Enemy);
        Enemy.display_name = "毒免测试目标"; Enemy.battle_sprite_asset_id = "battle.unit.player.warrior";
        Enemy.SetDamageResistanceTyped("poison", "immune");
        State = BattleTestFixture.BuildFlatState("bonus_step_runtime", new(12, 10));
        State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
        BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Enemy });
        Runtime.SetupStateForTests(State);
        Begin();
    }
    internal void Begin(int ap = 1)
    {
        Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges(); Actor.SetCurrentAp(ap);
        Actor.SetCurrentStamina(100); Actor.SetCurrentMovePoints(5);
        State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
        Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);
    }
    internal void Hit()
    {
        var command = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(Actor, Enemy);
        using var batch = Runtime.IssueCommand(command);
    }
    internal void Step(Vector2I destination)
    {
        using var batch = IssueStep(destination);
    }
    internal BattleEventBatch IssueStep(Vector2I destination) => Runtime.IssueCommand(new BattleCommand
        { CommandKind = BattleCommandKind.BonusStep, unit_id = Actor.unit_id, target_coord = destination });
    internal BattleAvailableSkillEntry Entry(BattleUnitState actor, StringName skillId) =>
        new BattleSkillAvailabilityService(Snapshot.Skills, Snapshot.EquipmentAbilityBindings, Snapshot.Items)
            .BuildView(new BattleSkillAvailabilityQuery { User = actor, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries
            .Single(entry => entry.EntryRef.SkillId == skillId);
    internal IBattleHudContext HudContext() => new LiveHudContext(this);
    internal static void EnsureCombatAttributes(BattleUnitState unit)
    {
        foreach (string attribute in new[] { "armor_class", "strength", "agility", "constitution", "willpower", "perception" })
            if (!unit.attribute_snapshot.HasValue(attribute)) unit.attribute_snapshot.SetValue(attribute, 10);
    }

    // SnapshotTestRuntime deliberately has no command preview. This fixture needs the
    // live canonical preview port for both native controls and command-dock assertions.
    private sealed class LiveHudContext : IBattleHudContext
    {
        private readonly BonusStepRuntimeFixture _fixture;
        private readonly IBattleHudContext _snapshot;
        internal LiveHudContext(BonusStepRuntimeFixture fixture)
        {
            _fixture = fixture;
            _snapshot = new SnapshotTestRuntime
            {
                BattleState = fixture.State, BattleRuntime = fixture.Runtime, SkillDefinitions = fixture.Snapshot.Skills,
                ItemDefinitions = fixture.Snapshot.Items, GearSetDefinitions = fixture.Snapshot.GearSets,
                TraitDefinitions = fixture.Snapshot.Traits, EquipmentAbilityBindings = fixture.Snapshot.EquipmentAbilityBindings,
                WorldStep = 0,
            };
        }
        public BattleState GetBattleState() => _fixture.State;
        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> GetEquipmentAbilityBindings() => _snapshot.GetEquipmentAbilityBindings();
        public int GetBattleWorldStep() => 0;
        public BattlePreview PreviewBattleCommand(BattleCommand command) => _fixture.Runtime.PreviewCommand(command);
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() => _snapshot.GetItemDefinitions();
        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() => _snapshot.GetSkillDefinitions();
        public ISkillCatalog GetSkillCatalog() => _snapshot.GetSkillCatalog();
        public PartyMemberState GetPartyMemberState(StringName id) => _snapshot.GetPartyMemberState(id);
        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(StringName id, EquipmentState view) =>
            _snapshot.GetMemberAttributeSnapshotForEquipmentView(id, view);
        public string GetBattleSkillCastBlockMessage(BattleUnitState actor, StringName id) => _snapshot.GetBattleSkillCastBlockMessage(actor, id);
        public string GetBattleSkillEntryCastBlockMessage(BattleUnitState actor, BattleAvailableSkillEntry entry) =>
            _snapshot.GetBattleSkillEntryCastBlockMessage(actor, entry);
        public BattleEquipmentSpellCast CaptureHudEquipmentSpellCast(BattleUnitState actor, SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects, BattleAvailableSkillEntry entry = null) =>
            _snapshot.CaptureHudEquipmentSpellCast(actor, skill, effects, entry);
        public GearSetEvaluationSnapshot EvaluateUnitGearSets(BattleUnitState actor) => _snapshot.EvaluateUnitGearSets(actor);
        public IReadOnlyDictionary<StringName, TraitDefinition> GetTraitDefinitions() => _snapshot.GetTraitDefinitions();
    }
    public void Dispose()
    {
        BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose();
    }
}
