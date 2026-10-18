using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Production JSON, physical instances and the production ally factory are deliberately
// shared by the passive and command regressions; only combat resources/rolls are fixed.
internal sealed class IronBulwarkBattleFixture : IDisposable
{
    private readonly PartyState _party = new();
    private readonly CharacterManagementModule _characters = new();
    private readonly List<BattleCommand> _commands = new();
    internal ContentSnapshot Snapshot { get; } = GameSessionTestFactory.GetProcessSnapshot();
    internal BattleRuntimeModule Runtime { get; } = new();
    internal BattleUnitState Wearer { get; private set; }
    internal BattleState State => Runtime.GetState();
    internal IronBulwarkControlledDamageResolver Resolver { get; } = new();

    internal IronBulwarkBattleFixture()
    {
        _party.SetMemberState(new PartyMemberState { member_id = "hero", display_name = "铁誓守卫",
            progression = new UnitProgress { unit_id = "hero", display_name = "铁誓守卫" }, equipment_state = new() });
        _party.active_member_ids.Add("hero");
        _party.leader_member_id = "hero";
        _characters.setup(_party, Snapshot.Skills, Snapshot.Professions, Snapshot.Achievements,
            Snapshot.Items, Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime.setup(_characters, Snapshot.Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Snapshot.EquipmentAbilityBindings);
        BattleTestFixture.ConfigureDamageResolverForTests(Runtime, Resolver);
        Runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
    }

    internal BattleUnitState Equip(params int[] indexes)
    {
        var equipment = new EquipmentState();
        var ids = Snapshot.GearSets["iron_bulwark_set"].MemberItemIds;
        foreach (int index in indexes)
        {
            ItemDefinition item = Snapshot.Items[ids[index]];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(item.ItemId, "bulwark:" + item.ItemId);
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = 200;
            equipment.SetEquippedEntry(item.EquipmentSlotIds[0], item.ItemId, item.GetEquipmentSlotIdsTyped(), instance);
        }
        _party.GetMemberState("hero").equipment_state = equipment;
        Wearer = Runtime._unit_factory.BuildAllyUnits(_party, null).Single();
        Wearer.faction_id = "player";
        Wearer.SetAnchorCoord(new(3, 3));
        Wearer.attribute_snapshot.SetValue("hp_max", 300);
        Wearer.attribute_snapshot.SetValue("mp_max", 100);
        Wearer.attribute_snapshot.SetValue("stamina_max", 100);
        Wearer.SetCombatResources(300, 100, 100, 0, 3, 4);
        return Wearer;
    }

    internal BattleState Start(BattleUnitState wearer, BattleUnitState enemy) => Start(new[] { wearer }, new[] { enemy });
    internal BattleState Start(IReadOnlyList<BattleUnitState> allies, IReadOnlyList<BattleUnitState> enemies)
    {
        var state = BattleTestFixture.BuildFlatState("iron_bulwark_production", new(12, 12));
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
            new Godot.Collections.Dictionary { ["world_step"] = 3 }));
        BattleTestFixture.InstallUnits(state, allies, enemies);
        Runtime.SetupStateForTests(state);
        ResetActivation();
        return state;
    }

    internal void ResetActivation()
    {
        Wearer.ResetPerTurnCharges();
        Wearer.ResetTurnStateForTurnStartTyped();
        Wearer.SetCombatResources(Wearer.GetCurrentHp(), Wearer.GetCurrentMp(), 100, 0, 3, 4);
        State.PhaseKind = BattlePhaseKind.UnitActing;
        State.active_unit_id = Wearer.unit_id;
    }

    internal BattleAvailableSkillEntry EquipmentSkill(StringName skillId) =>
        new BattleSkillAvailabilityService(Snapshot.Skills, Snapshot.EquipmentAbilityBindings, Snapshot.Items)
            .BuildView(new BattleSkillAvailabilityQuery
            {
                User = Wearer, IncludeKnownSkills = false, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = State.GetEnvironmentSnapshot().WorldStep, BattleState = State,
            }).SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == skillId);

    internal BattleCommand Command(StringName skillId, BattleUnitState target = null)
    {
        target ??= Wearer;
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill, unit_id = Wearer.unit_id, skill_id = skillId,
            skill_entry_id = EquipmentSkill(skillId)?.EntryRef.SkillEntryId ?? new StringName(""),
            target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        _commands.Add(command);
        return command;
    }

    internal void RemoveEquipment()
    {
        Wearer.SetEquipmentView(new EquipmentState());
        Runtime._unit_factory.RefreshEquipmentProjection(Wearer);
    }

    internal AttackEffectResolutionResult Attack(BattleUnitState source, BattleUnitState target,
        CombatEffectDefinition[] effects, BattleAttackDeliveryKind delivery = BattleAttackDeliveryKind.MeleeWeapon,
        AttackCheckInput? check = null, BattleAttackActionContext action = null)
    {
        AttackEffectResolutionResult result = default;
        if (action != null)
            return Resolve(action, Runtime.CurrentEquipmentEventBatch);
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(Runtime, batch, () =>
        {
            using var attack = Runtime.BeginLogicalAttack(delivery);
            result = Resolve(attack.Context, batch);
            attack.Complete();
        });
        return result;

        AttackEffectResolutionResult Resolve(BattleAttackActionContext context, BattleEventBatch events) =>
            Resolver.ResolveAttackEffects(source, target, effects, check ?? new AttackCheckInput(skillId: "defense_probe"),
                new AttackContext { Action = context, BattleState = State, EventBatch = events,
                    DamageOriginKind = BattleDamageOriginKind.MainDirectEffect, SkillId = "defense_probe" });
    }

    internal void Reconcile() => BattleEquipmentDefenseRuntime.Reconcile(State,
        Runtime.GetEquipmentAbilityRuntimeService(), new BattleGridService());

    internal static BattleUnitState Unit(string id, string faction, Vector2I coord, int hp = 300)
    {
        var unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: hp);
        unit.attribute_snapshot.SetValue("hp_max", hp);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    public void Dispose()
    {
        foreach (var command in _commands) BattleTestFixture.DisposeBattleCommand(command);
        BattleTestFixture.DisposeBattleFixture(Runtime, Runtime.GetState());
        _characters.Dispose();
    }
}

internal partial class IronBulwarkControlledDamageResolver : FixedHitMaxDamageResolver
{
    internal int CriticalRoll { get; set; } = 1;
    internal int CriticalRollCount { get; private set; }
    protected override int RollDefenseCriticalBasisPoints() { CriticalRollCount++; return CriticalRoll; }
    protected override int RollDefenseRecovery(DiceExpressionDefinition dice) =>
        dice.FlatBonus + dice.Terms.Sum(term => term.DiceCount * term.DiceSides);
}
