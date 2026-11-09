using System;
using System.Linq;
using Godot;

internal sealed class LightbringerHealingPreviewFixture : IDisposable
{
    private readonly CharacterManagementModule _characters = new();
    internal readonly BattleRuntimeModule Runtime = new();
    internal readonly ContentSnapshot Snapshot;
    internal readonly System.Collections.Generic.Dictionary<StringName, SkillDefinition> Skills;
    internal static readonly StringName NormalHealSkillId = "synthetic_normal_heal";
    internal static readonly StringName AuraThreatSkillId = "synthetic_aura_threat";
    internal static readonly StringName RevivalSkillId = "synthetic_healing_preview_revival";
    internal readonly BattleState State;
    internal readonly BattleUnitState Source;
    internal readonly BattleUnitState[] Allies;
    internal readonly BattleUnitState Fallen;
    internal readonly BattleUnitState Enemy;
    internal BattleUnitState Ally => Allies[0];

    internal LightbringerHealingPreviewFixture()
    {
        Snapshot = GameSessionTestFactory.GetProcessSnapshot();
        Skills = Snapshot.Skills.ToDictionary(pair => pair.Key, pair => pair.Value);
        using (var effect = new CombatEffectDef { effect_type = "heal_fatal", heal_fatal_dead_only = true, base_heal = 1 })
            Skills[RevivalSkillId] = TestSkillDefinitionProjection.BuildSkill(RevivalSkillId,
                combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(RevivalSkillId,
                    effects: new[] { CombatEffectDefinition.FromDiagnosticFixture(effect, "synthetic_healing_preview_revival") }, targetTeamFilter: "ally", rangeValue: 1, apCost: 1));
        Skills[AuraThreatSkillId] = TestSkillDefinitionProjection.BuildSkill(AuraThreatSkillId,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(AuraThreatSkillId,
                effects: new[] { TestSkillDefinitionProjection.BuildEffect("damage", power: 40, damageTag: "poison") },
                targetTeamFilter: "enemy", rangeValue: 4, apCost: 1));
        Skills[NormalHealSkillId] = TestSkillDefinitionProjection.BuildSkill(NormalHealSkillId,
            tags: new StringName[] { "magic" },
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(NormalHealSkillId,
                effects: new[] { TestSkillDefinitionProjection.BuildEffect("heal", power: 96) },
                targetTeamFilter: "ally", rangeValue: 3, apCost: 1, mpCost: 40));
        var party = new PartyState();
        var member = new PartyMemberState
        {
            member_id = "healing_preview_source", display_name = "圣光使者",
            progression = new UnitProgress { unit_id = "healing_preview_source", display_name = "圣光使者" },
            equipment_state = new EquipmentState(),
        };
        foreach (StringName itemId in Snapshot.GearSets["lightbringer_set"].MemberItemIds)
        {
            ItemDefinition item = Snapshot.Items[itemId];
            member.equipment_state.SetEquippedEntry(item.GetEquipmentSlotIdsTyped()[0], itemId,
                item.GetEquipmentSlotIdsTyped(), EquipmentInstanceState.CreateInstance(itemId, "healing-preview:" + itemId));
        }
        party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
        _characters.setup(party, Snapshot.Skills, Snapshot.Professions, Snapshot.Achievements, Snapshot.Items,
            Snapshot.Quests, Snapshot.Traits, null, new ProgressionIdentityCatalogData(), Snapshot.GearSets);
        Runtime.setup(_characters, Skills, item_defs: Snapshot.Items, trait_defs: Snapshot.Traits,
            equipment_ability_bindings: Snapshot.EquipmentAbilityBindings);
        Source = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
        Source.SetKnownActiveSkillIds(new[] { RevivalSkillId, NormalHealSkillId });
        Source.SetKnownSkillLevelTyped(NormalHealSkillId, 1);
        Source.SetKnownSkillLevelTyped(RevivalSkillId, 1);
        Source.SetAnchorCoord(new(3, 3)); Source.faction_id = "player"; Source.control_mode = "manual";
        Source.attribute_snapshot.SetValue("hp_max", 200); Source.SetCurrentHp(200);
        Source.attribute_snapshot.SetValue("willpower", 18); Source.attribute_snapshot.SetValue("willpower_modifier", 4);
        Source.battle_sprite_asset_id = "battle.unit.player.warrior";
        Vector2I[] coords = { new(4, 3), new(3, 4), new(3, 2), new(4, 4), new(4, 2) };
        string[] names = { "伤员甲", "伤员乙", "伤员丙", "伤员丁", "候补伤员" };
        Allies = coords.Select((coord, index) => Unit($"preview_ally_{index}", names[index], "player", coord,
            (index + 1) * 20)).ToArray();
        Fallen = Unit("preview_fallen", "倒下的守卫", "player", new(2, 3), 200);
        Fallen.MarkDead();
        Enemy = Unit("preview_enemy", "暗影敌人", "enemy", new(5, 3), 200);
        Enemy.SetKnownActiveSkillIds(new[] { AuraThreatSkillId });
        Enemy.SetKnownSkillLevelTyped(AuraThreatSkillId, 1);
        Enemy.ReplaceCreatureTypeTagsTyped(new StringName[] { "undead" });
        State = BattleTestFixture.BuildFlatState("lightbringer_healing_preview", new(10, 8));
        State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
        BattleTestFixture.InstallUnits(State, new[] { Source }.Concat(Allies).ToArray(), new[] { Enemy });
        State.SetUnit(Fallen); State.ally_unit_ids.Add(Fallen.unit_id);
        Runtime.SetupStateForTests(State);
        Source.SetCurrentAp(3); State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Source.unit_id;
        Runtime.OnEquipmentActivationAccepted(Source);
        Ally.SetStatusEffect(new BattleStatusEffectState { status_id = "poisoned", duration = 180, stacks = 1 });
        Ally.SetStatusEffect(new BattleStatusEffectState { status_id = "blind", duration = 180, stacks = 1, undispellable = true });
    }

    private BattleAvailableSkillEntry Entry(string shortId) =>
        new BattleSkillAvailabilityService(Skills, Snapshot.EquipmentAbilityBindings, Snapshot.Items)
            .BuildView(new BattleSkillAvailabilityQuery { User = Source, IncludeKnownSkills = true,
                IncludeEquipmentSkills = true, Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = 0, BattleState = State }).SkillEntries
            .Single(entry => entry.EntryRef.SkillId == SkillId(shortId));

    internal static StringName SkillId(string shortId) => shortId == "revive" ? RevivalSkillId : shortId == "normal_heal" ? NormalHealSkillId : new StringName("equipment_lightbringer_" + shortId);

    internal BattlePreview Preview(string shortId, BattleUnitState target) => CheckedPreview(Command(shortId, target));

    internal BattleCommand Command(string shortId, BattleUnitState target)
    {
        BattleAvailableSkillEntry entry = Entry(shortId);
        BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Source, target, entry, entry.EntryRef.SkillId);
        return command;
    }
    internal BattlePreview Preview(string shortId, Vector2I coord) => CheckedPreview(Command(shortId, coord));

    internal BattleCommand Command(string shortId, Vector2I coord)
    {
        BattleAvailableSkillEntry entry = Entry(shortId);
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = Source.unit_id,
            skill_entry_id = entry.EntryRef.SkillEntryId, skill_id = entry.EntryRef.SkillId, target_coord = coord };
        command.AddTargetCoord(coord);
        return command;
    }
    private BattlePreview CheckedPreview(BattleCommand command)
    {
        BattlePreview preview = Runtime.PreviewCommand(command);
        if (!preview.allowed) throw new InvalidOperationException($"{command.skill_id}: {string.Join(" | ", preview.LogLinesTyped)}");
        return preview;
    }
    internal BattleHoverSnapshot Hover(string shortId, Vector2I coord, BattlePreview preview)
    {
        using var adapter = new BattleHudAdapter();
        return adapter.BuildHoverPreview(State, coord, SkillId(shortId), "", new[] { coord }, preview);
    }
    private static BattleUnitState Unit(string id, string name, string faction, Vector2I coord, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: hp);
        unit.display_name = name; unit.battle_sprite_asset_id = "battle.unit.player.warrior";
        unit.attribute_snapshot.SetValue("hp_max", 200); unit.SetCurrentHp(hp);
        unit.attribute_snapshot.SetValue("armor_class", 10); unit.attribute_snapshot.SetValue("agility", 10);
        return unit;
    }
    public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
}
