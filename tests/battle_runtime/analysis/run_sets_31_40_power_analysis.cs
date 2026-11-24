using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

// Opt-in controlled power analysis. The *_analysis.cs suffix excludes this from
// the routine suite. Completion means measurements completed, never balance PASS.
public partial class run_sets_31_40_power_analysis : LifecycleTestSceneTree
{
    private static readonly int[] Ranks = { 1, 5, 10, 12, 15, 20 };
    private static readonly (int Rank, int Pieces)[] Stages = { (8, 2), (11, 4), (14, 6), (17, 8), (20, 10) };
    private static readonly string[] Professions = { "archer", "berserker", "mage", "paladin", "priest", "rogue", "warrior" };
    private static readonly (string Set, string Primary, string Secondary)[] Sets =
    {
        ("wind_whisperer_set", "archer", "mage"), ("wave_walker_set", "warrior", "mage"),
        ("earthquake_seer_set", "warrior", "mage"), ("night_bard_set", "mage", "priest"),
        ("white_raven_set", "rogue", "archer"), ("red_fox_set", "rogue", "warrior"),
        ("green_viper_set", "rogue", "warrior"), ("golden_butterfly_set", "mage", "priest"),
        ("amethyst_psychic_set", "mage", "priest"), ("black_iron_warlock_set", "mage", "priest"),
    };
    private readonly Dictionary<(string Profession, int Rank), PartyMemberState> _members = new();
    private readonly List<object> _attributes = new();
    private readonly List<object> _probes = new();
    private ContentSnapshot _content;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        int exit = 1;
        try
        {
            string directory = System.Environment.GetEnvironmentVariable("MAGIC_SETS_BALANCE_OUTPUT_DIR");
            if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
                throw new InvalidOperationException("Set MAGIC_SETS_BALANCE_OUTPUT_DIR to an absolute external task directory.");
            directory = Path.GetFullPath(directory);
            string checkout = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"));
            if (directory.StartsWith(checkout.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase) || directory.Equals(checkout, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Analysis artifacts must be outside the checkout.");
            _content = GameSessionTestFactory.GetProcessSnapshot();
            bool recheck = System.Environment.GetEnvironmentVariable("MAGIC_SETS_BALANCE_RECHECK") == "1";
            IEnumerable<string> professions = recheck ? new[] { "archer", "mage", "priest", "warrior" } : Professions;
            IEnumerable<int> ranks = recheck ? Stages.Skip(1).Select(stage => stage.Rank)
                : Ranks.Concat(Stages.Select(stage => stage.Rank)).Distinct();
            foreach (string profession in professions)
                foreach (int rank in ranks)
                    _members[(profession, rank)] = ProfessionRankProgressionTestFixture.BuildMember(_content, profession, rank);

            if (recheck)
            {
                _members[("rogue", 20)] = ProfessionRankProgressionTestFixture.BuildMember(_content, "rogue", 20);
                foreach (string profession in new[] { "rogue", "archer" })
                {
                    foreach (string set in new[] { "ordinary", "red_fox_set" })
                    {
                        using var fixture = NewFixture(profession, 20, set);
                        _attributes.Add(new { profession, rank = 20, set, pieces = set == "ordinary" ? 0 : 10, values = Values(fixture) });
                        Probe(profession, 20, set, "basic_attack", "center", 1, set == "ordinary" ? 0 : 10);
                    }
                    Probe(profession, 20, "red_fox_set", "basic_attack", "specialty", 1, 10);
                }
                foreach (var set in Sets.Take(4))
                    foreach (string profession in new[] { set.Primary, set.Secondary })
                        foreach (var stage in Stages.Skip(1))
                        {
                            using var inventory = NewFixture(profession, stage.Rank, set.Set, pieces: stage.Pieces);
                            var actions = inventory.Entries().Select(entry => entry.EntryRef.SkillId).Distinct()
                                .Where(id => id.ToString().StartsWith("equipment_", StringComparison.Ordinal)
                                    && _content.Skills[id].CombatProfile.TargetMode == "ground");
                            foreach (StringName action in actions)
                                foreach (int roll in new[] { 1, 20 })
                                {
                                    Probe(profession, stage.Rank, set.Set, action.ToString(), "center", roll, stage.Pieces);
                                    Probe(profession, stage.Rank, set.Set, action.ToString(), "counter", roll, stage.Pieces);
                                }
                        }
                Incoming("warrior", 17, "wave_walker_set", 8, "freeze");
                Incoming("warrior", 20, "wave_walker_set", 10, "freeze");
                Incoming("mage", 20, "ordinary", 0, "freeze");
            }
            else
            {
            foreach (string profession in Professions)
                foreach (int rank in Ranks)
                    {
                        using var fixture = NewFixture(profession, rank, "ordinary");
                        _attributes.Add(new { profession, rank, set = "ordinary", pieces = 0, values = Values(fixture),
                            skills = _members[(profession, rank)].progression.GetSortedSkillIdsTyped()
                                .ToDictionary(value => value.ToString(), value => _members[(profession, rank)].progression.GetSkillProgress(value).skill_level) });
                    }

            foreach (var set in Sets)
                foreach (string profession in new[] { set.Primary, set.Secondary })
                    foreach (var stage in Stages.Concat(new[] { (Rank: 1, Pieces: 10), (Rank: 5, Pieces: 10) }))
                    {
                        int rank = stage.Rank;
                        // The ordinary comparison uses the identical progressed character,
                        // weapon and opponent; it does not reroll promotion HP.
                        Probe(profession, rank, "ordinary", "basic_attack", "center", 1, 0);
                        Probe(profession, rank, set.Set, "basic_attack", "center", 1, stage.Pieces);
                        if (set.Set is "red_fox_set" or "green_viper_set")
                            Probe(profession, rank, set.Set, "basic_attack", "specialty", 1, stage.Pieces);
                        using var inventory = NewFixture(profession, rank, set.Set, pieces: stage.Pieces);
                        _attributes.Add(new { profession, rank, set = set.Set, pieces = stage.Pieces, values = Values(inventory) });
                        using (var ordinary = NewFixture(profession, rank, "ordinary"))
                            _attributes.Add(new { profession, rank, set = "ordinary", pieces = 0, values = Values(ordinary) });
                        foreach (string tag in new[] { "physical_slash", "fire", "freeze", "poison" })
                            Incoming(profession, rank, set.Set, stage.Pieces, tag);
                        string[] actions = inventory.Entries().Where(entry => entry.EntryRef.SkillId.ToString().StartsWith("equipment_", StringComparison.Ordinal))
                            .Select(entry => entry.EntryRef.SkillId.ToString()).Distinct().ToArray();
                        foreach (string action in actions)
                            foreach (int saveRoll in new[] { 1, 20 })
                            {
                                Probe(profession, rank, set.Set, action, "center", saveRoll, stage.Pieces);
                                Probe(profession, rank, set.Set, action, "counter", saveRoll, stage.Pieces);
                            }
                    }
            }
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, recheck ? "sets_31_40_power_recheck.json" : "sets_31_40_power.json");
            File.WriteAllText(path, JsonSerializer.Serialize(new { evidence = "controlled canonical preview/execute; maximum damage dice; save endpoints; no AI/full battle",
                ranks = Ranks, stages = Stages.Select(stage => new { rank = stage.Rank, pieces = stage.Pieces }),
                attributes = _attributes, probes = _probes }, new JsonSerializerOptions { WriteIndented = true }));
            ConsoleProcessOutput.WriteStandard($"SETS_POWER_ANALYSIS_COMPLETE attributes={_attributes.Count} probes={_probes.Count} output={path}");
            exit = 0;
        }
        catch (Exception error) { ConsoleProcessOutput.WriteFailure(error.ToString()); }
        finally { RequestTestExit(new TestResult("Sets 31-40 controlled analysis completion", exit == 0, exit, Array.Empty<string>())); }
    }

    private Fixture NewFixture(string profession, int rank, string set, int saveRoll = 1, int pieces = 10) =>
        new(_content, _members[(profession, rank)], _members[("warrior", rank)], profession, set, saveRoll, pieces);

    private void Probe(string profession, int rank, string set, string action, string scene, int saveRoll, int pieces)
    {
        using var f = NewFixture(profession, rank, set, saveRoll, pieces);
        if (scene == "specialty")
        {
            f.Enemies[0].SetFacing(BattleFacing.East);
            if (set == "green_viper_set")
                f.Enemies[0].SetStatusEffect(new BattleStatusEffectState { status_id = "poisoned", duration = 120, stacks = 1 });
        }
        if (scene == "counter")
        {
            // Dispersal is a concrete range/area counter; high save is a separate axis.
            if (!f.Runtime._grid_service.MoveUnit(f.State, f.Enemies[1], new(11, 7))
                || !f.Runtime._grid_service.MoveUnit(f.State, f.Enemies[2], new(11, 9))
                || !f.Runtime._grid_service.MoveUnit(f.State, f.Ally, new(11, 5)))
                throw new InvalidOperationException("Counter-scene placement failed.");
            if (set == "black_iron_warlock_set") f.Enemies[0].AddCreatureTypeTagTyped("undead");
            if (set == "green_viper_set") f.Enemies[0].SetDamageResistanceTyped("poison", "half");
            if (set == "amethyst_psychic_set") f.Enemies[0].SetDamageResistanceTyped("psychic", "half");
            if (set == "golden_butterfly_set") f.Enemies[0].AddSaveImmunityTagTyped("illusion");
        }
        if (action == "equipment_black_iron_warlock_siphon")
            f.Actor.SetCurrentHp(Math.Max(1, f.Actor.attribute_snapshot.GetValue("hp_max") / 2));
        BattleCommand command = f.Command(action);
        BattlePreview preview = f.Runtime.PreviewCommand(command);
        int[] beforeHp = f.Enemies.Select(value => value.GetCurrentHp()).ToArray();
        int ap = f.Actor.GetCurrentAp(), mp = f.Actor.GetCurrentMp(), stamina = f.Actor.GetCurrentStamina();
        int actorHp = f.Actor.GetCurrentHp(), allyAttack = BattleEquipmentDefenseRules.TimedAttackBonus(f.Ally, 0);
        var profile = _content.Skills[action].CombatProfile;
        var saves = profile.EffectDefinitions.Select(effect => BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
            f.Actor, f.Enemies[0], effect, BattleSaveContext.ForSkill(action))).Where(value => value.HasSave)
            .Select(value => new { value.Dc, ability = value.Ability.ToString(), value.AbilityValue,
                value.AbilityModifier, value.Bonus, value.SuccessProbabilityBasisPoints }).ToArray();
        if (preview.allowed) using (f.Runtime.IssueCommand(command)) { }
        _probes.Add(new { probeKind = "outgoing", profession, rank, set, pieces, action, scene, saveRoll, allowed = preview.allowed,
            reasons = preview.LogLinesTyped.ToArray(), actualAp = ap, nominalAp = profile.ApCost,
            minDamage = preview.DamagePreviewTyped?.MinDamage, maxDamage = preview.DamagePreviewTyped?.MaxDamage,
            hitRatePercent = preview.hit_preview?.HitRatePercent, saves,
            targetHp = beforeHp, realizedDamage = f.Enemies.Select((value, index) => beforeHp[index] - value.GetCurrentHp()).ToArray(),
            actorHpChange = f.Actor.GetCurrentHp() - actorHp,
            apSpent = ap - f.Actor.GetCurrentAp(), mpSpent = mp - f.Actor.GetCurrentMp(), staminaSpent = stamina - f.Actor.GetCurrentStamina(),
            statuses = f.Enemies.Select(value => value.GetStatusEffectsTyped().Select(status => new { id = status.status_id.ToString(), status.duration }).ToArray()).ToArray(),
            allyAttackDelta = BattleEquipmentDefenseRules.TimedAttackBonus(f.Ally, 0) - allyAttack,
            actorMoveCapacity = f.Actor.GetMovePointCapacity(), allyMoveCapacity = f.Ally.GetMovePointCapacity(),
            opportunityImmune = BattleEquipmentDefenseRules.OpportunityImmune(f.Actor) });
    }

    private void Incoming(string profession, int rank, string set, int pieces, string tag)
    {
        using var f = NewFixture(profession, rank, set, pieces: pieces);
        bool activatedStance = false;
        if (set == "earthquake_seer_set" && pieces == 10)
        {
            var command = f.Command("equipment_earthquake_seer_stance");
            if (f.Runtime.PreviewCommand(command).allowed)
            {
                using (f.Runtime.IssueCommand(command)) { }
                f.Runtime.OnEquipmentActivationEnded(f.Actor);
                activatedStance = true;
            }
        }
        int hp = f.Actor.GetCurrentHp();
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemies[0], f.Actor,
            new[] { TestSkillDefinitionProjection.BuildEffect("damage", damageTag: tag, power: 20) },
            DamageResolutionContext.Empty().WithBattleState(f.State).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect));
        _probes.Add(new { probeKind = "incoming_fixed_packet", profession, rank, set, pieces, tag,
            rawPacket = 20, realizedHpLost = hp - f.Actor.GetCurrentHp(), maximumHp = f.Actor.attribute_snapshot.GetValue("hp_max"),
            activatedStance, stationary = f.Actor.EquipmentDefenseState.Stationary,
            armorClass = f.Actor.attribute_snapshot.GetValue("armor_class") });
    }

    private static Dictionary<string, int> Values(Fixture fixture)
    {
        BattleUnitState unit = fixture.Actor;
        var result = unit.attribute_snapshot.GetAllValuesTyped().ToDictionary(pair => pair.Key.ToString(), pair => pair.Value);
        result["move_capacity"] = unit.GetMovePointCapacity();
        foreach (string ability in new[] { "strength", "agility", "constitution", "willpower" })
            result[ability + "_save_bonus"] = unit.GetSaveBonusByAbilityTyped(ability);
        result["incoming_melee_hit_percent"] = fixture.IncomingHitRate(false);
        result["incoming_ranged_hit_percent"] = fixture.IncomingHitRate(true);
        return result;
    }

    private sealed partial class EndpointResolver : FixedRollDamageResolver
    {
        private readonly int _roll;
        internal EndpointResolver(int roll) => _roll = roll;
        internal override AttackEffectResolutionResult ResolveAttackEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, AttackCheckInput attackCheck, AttackContext attackContext)
        {
            attackContext ??= new AttackContext();
            for (int i = 0; i < 8; i++) attackContext.AddSaveRollOverride(_roll);
            return base.ResolveAttackEffects(source, target, effects, attackCheck, attackContext);
        }
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context) =>
            base.ResolveEffects(source, target, effects, (context ?? DamageResolutionContext.Empty())
                .WithSaveRollOverrides(Enumerable.Repeat(_roll, 8).ToArray()));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly ContentSnapshot _content;
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Ally;
        internal readonly BattleUnitState[] Enemies;

        internal Fixture(ContentSnapshot content, PartyMemberState source, PartyMemberState target, string profession, string set, int saveRoll, int pieces)
        {
            _content = content;
            var party = new PartyState();
            Add(source, "power_actor", set, profession);
            Add(source, "power_ally", "ordinary", profession);
            for (int i = 0; i < 3; i++) Add(target, "power_enemy_" + i, "ordinary", "warrior");
            party.leader_member_id = "power_actor";
            _characters.setup(party, content.Skills, content.Professions, content.Achievements, content.Items,
                content.Quests, content.Traits, null, content.IdentityCatalog, content.GearSets);
            Runtime.setup(_characters, content.Skills, item_defs: content.Items, trait_defs: content.Traits,
                equipment_ability_bindings: content.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new EndpointResolver(saveRoll));
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(15));
            var units = Runtime._unit_factory.BuildAllyUnits(party, null).ToDictionary(unit => unit.unit_id.ToString());
            Actor = units["power_actor"]; Ally = units["power_ally"];
            Enemies = Enumerable.Range(0, 3).Select(i => units["power_enemy_" + i]).ToArray();
            Actor.SetAnchorCoord(new(4, 4)); Ally.SetAnchorCoord(new(4, 5));
            Vector2I[] enemyCoords = { new(5, 4), new(6, 4), new(5, 5) };
            for (int i = 0; i < 3; i++)
            {
                Enemies[i].faction_id = "enemy"; Enemies[i].SetAnchorCoord(enemyCoords[i]); Enemies[i].SetFacing(BattleFacing.West);
            }
            foreach (var unit in units.Values)
            {
                unit.AddKnownActiveSkill("basic_attack"); unit.SetKnownSkillLevelTyped("basic_attack", 1);
                unit.SetCurrentHp(unit.attribute_snapshot.GetValue("hp_max"));
                unit.SetCurrentMp(unit.attribute_snapshot.GetValue("mp_max"));
                unit.SetCurrentStamina(unit.attribute_snapshot.GetValue("stamina_max"));
                unit.SetCurrentAura(unit.attribute_snapshot.GetValue("aura_max"));
            }
            State = BattleTestFixture.BuildFlatState("sets_power_analysis", new(14, 12));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor, Ally }, Enemies);
            Runtime.SetupStateForTests(State);
            Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges();
            Actor.SetCurrentAp(Actor.attribute_snapshot.GetValue("action_points"));
            Actor.SetCurrentMovePoints(Actor.GetMovePointCapacity());
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);

            void Add(PartyMemberState template, string id, string equipmentSet, string role)
            {
                var member = template.DuplicateState(); member.member_id = id; member.progression.unit_id = id;
                member.faction_id = "player"; member.control_mode = "manual"; member.equipment_state = new();
                string basicBody = role is "warrior" or "paladin" or "priest" && template.progression.character_level >= 8
                    ? "iron_scale_mail" : "leather_jerkin";
                string[] slotOrder = { "head", "body", "hands", "feet", "badge", "cloak", "necklace", "ring_1", "ring_2", "special_trinket" };
                IEnumerable<StringName> armor = equipmentSet == "ordinary"
                    ? new StringName[] { "leather_cap", basicBody }
                    : content.GearSets[equipmentSet].MemberItemIds.OrderBy(itemId =>
                        Array.IndexOf(slotOrder, content.Items[itemId].GetEquipmentSlotIdsTyped()[0].ToString())).Take(pieces);
                string weapon = role switch { "archer" => "ash_longbow", "rogue" => "iron_dagger", "mage" => "oak_quarterstaff",
                    "berserker" => "raider_greataxe", _ => "steel_longsword" };
                foreach (StringName itemId in armor.Concat(new StringName[] { weapon }))
                {
                    ItemDefinition item = content.Items[itemId];
                    StringName slot = item.GetEquipmentSlotIdsTyped().First(candidate => item.GetFinalOccupiedSlotIdsTyped(candidate)
                        .All(occupied => member.equipment_state.GetEquippedItemId(occupied) == ""));
                    var instance = EquipmentInstanceState.CreateInstance(itemId, id + ":" + itemId);
                    if (equipmentSet != "ordinary" && itemId != new StringName(weapon))
                    {
                        instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
                        instance.current_durability = EquipmentDurabilityRules.GetDefaultCurrentDurability(instance.rarity);
                    }
                    if (!member.equipment_state.SetEquippedEntry(slot, itemId, item.GetFinalOccupiedSlotIdsTyped(slot), instance))
                        throw new InvalidOperationException("Could not equip " + itemId);
                }
                party.SetMemberState(member); party.active_member_ids.Add(id);
            }
        }

        internal IReadOnlyList<BattleAvailableSkillEntry> Entries() => new BattleSkillAvailabilityService(
            _content.Skills, _content.EquipmentAbilityBindings, _content.Items).BuildView(new BattleSkillAvailabilityQuery
            { User = Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true, Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                BattleState = State, WorldStep = 0 }).SkillEntries;

        internal int IncomingHitRate(bool ranged)
        {
            BattleUnitState source = Enemies[0];
            if (ranged)
            {
                var equipment = source.GetEquipmentView().DuplicateState();
                equipment.ClearSlot("main_hand");
                ItemDefinition bow = _content.Items["ash_longbow"];
                equipment.SetEquippedEntry("main_hand", "ash_longbow", bow.GetFinalOccupiedSlotIdsTyped("main_hand"),
                    EquipmentInstanceState.CreateInstance("ash_longbow", "incoming_bow"));
                source.SetEquipmentView(equipment); Runtime._unit_factory.RefreshEquipmentProjection(source);
            }
            State.active_unit_id = source.unit_id;
            source.ResetTurnStateForTurnStartTyped(); source.SetCurrentAp(source.attribute_snapshot.GetValue("action_points"));
            BattlePreview preview = Runtime.PreviewCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(source, Actor));
            State.active_unit_id = Actor.unit_id;
            return preview.hit_preview?.HitRatePercent ?? -1;
        }

        internal BattleCommand Command(string skill)
        {
            if (skill == "basic_attack") return WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(Actor, Enemies[0]);
            var entry = Entries().Single(value => value.EntryRef.SkillId == new StringName(skill));
            var profile = _content.Skills[skill].CombatProfile;
            BattleUnitState target = profile.TargetTeamFilter == "enemy" ? Enemies[0] : Actor;
            if (profile.TargetMode == "ground")
                return new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = Actor.unit_id,
                    skill_entry_id = entry.EntryRef.SkillEntryId, skill_id = skill,
                    target_coord = profile.AreaPattern == "line" ? new(7, 4)
                        : skill.Contains("step", StringComparison.Ordinal) ? new(3, 4) : target.GetAnchorCoord() };
            return WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Actor, target, entry, skill);
        }

        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
