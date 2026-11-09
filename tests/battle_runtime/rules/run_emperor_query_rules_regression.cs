using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_emperor_query_rules_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ContentSnapshot _snapshot;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _snapshot = GameSessionTestFactory.GetProcessSnapshot();
            TestProductionBindingsProjectThroughFactoryAndQueries();
            TestChallengeRatingComparisonPreservesAbsenceAndFractions();
            TestArmorClassPenaltyUsesASeparateSignedChannel();
            TestRangedWeaponDefenseRejectsProjectileSpells();
            TestRequiredSaveTagsGateAdvantage();
            TestReplacementGroupsSelectIndependentlyPerQuery();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Ancient emperor query rules regression"));
    }

    private void TestChallengeRatingComparisonPreservesAbsenceAndFractions()
    {
        BattleUnitState source = Unit("source", "player");
        source.CharacterLevel = 15;
        BattleUnitState target = Unit("target", "enemy");

        target.ChallengeRating = null;
        _test.False(
            BattleChallengeRatingRules.IsLowerThanSourceLevel(target, source),
            "Missing challenge rating must not be treated as CR 0."
        );
        target.ChallengeRating = 0;
        _test.True(
            BattleChallengeRatingRules.IsLowerThanSourceLevel(target, source),
            "Explicit CR 0 remains a valid low-CR fact."
        );
        target.ChallengeRating = 14.5;
        _test.True(
            BattleChallengeRatingRules.IsLowerThanSourceLevel(target, source),
            "Fractional CR 14.5 remains lower than source level 15."
        );
        target.ChallengeRating = 15;
        _test.False(
            BattleChallengeRatingRules.IsLowerThanSourceLevel(target, source),
            "Equal CR is not lower than the source level."
        );
        BattleUnitState playerTarget = Unit("player_target", "player");
        playerTarget.ChallengeRating = null;
        _test.False(
            BattleChallengeRatingRules.IsLowerThanSourceLevel(playerTarget, source),
            "A player unit with undeclared CR also fails the low-CR gate."
        );
        source.CharacterLevel = 0;
        target.ChallengeRating = 0;
        _test.False(
            BattleChallengeRatingRules.IsLowerThanSourceLevel(target, source),
            "An undeclared source level fails closed."
        );
    }

    private void TestProductionBindingsProjectThroughFactoryAndQueries()
    {
        using (var five = EmperorQueryFixture.Build(_snapshot, pieceCount: 5))
        {
            BattleUnitState holder = five.BuildHolder(new Vector2I(1, 1));
            BattleUnitState ally = UnitAt("banner_ally", "player", new Vector2I(2, 1));
            BattleUnitState attacker = UnitAt("outside_attacker", "player", new Vector2I(7, 7));
            BattleUnitState enemy = UnitAt("banner_enemy", "enemy", new Vector2I(1, 2));
            holder.CharacterLevel = 15;
            enemy.ChallengeRating = 14.5;
            enemy.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 20);
            BattleState state = five.Start(new[] { holder, ally, attacker }, new[] { enemy });

            _test.Eq(ProductionAttackAura(five, state, ally, enemy), 1,
                "Five-piece production binding grants the nearby ally attack +1.");
            _test.Eq(ProductionSaveAura(five, state, ally, enemy, "agility"), 1,
                "Five-piece production binding grants the nearby ally save +1.");
            _test.Eq(ProductionTargetArmorClass(five, state, attacker, enemy), 19,
                "An enemy inside the banner loses 1 AC even when the attacker is outside the aura.");

            _test.Eq(ProductionAttackAura(five, state, holder, enemy), 3,
                "CR 14.5 activates the production hands +2 in addition to the five-piece banner +1.");
            enemy.ChallengeRating = 15;
            _test.Eq(ProductionAttackAura(five, state, holder, enemy), 1,
                "Equal CR 15 does not activate the production hands low-CR bonus.");
            enemy.ChallengeRating = null;
            _test.Eq(ProductionAttackAura(five, state, holder, enemy), 1,
                "Missing CR fails closed instead of behaving as CR 0.");
            enemy.ChallengeRating = 14.5;

            holder.SetAnchorCoord(new Vector2I(5, 1));
            ally.SetAnchorCoord(new Vector2I(1, 1));
            ally.SetBodySizeCategory("large");
            enemy.SetAnchorCoord(new Vector2I(5, 2));
            _test.Eq(ProductionAttackAura(five, state, ally, enemy), 1,
                "Banner range uses the full 2x2 beneficiary footprint when its anchor is outside radius 3.");
            holder.SetAnchorCoord(new Vector2I(1, 1));
            ally.SetBodySizeCategory("medium");
            ally.SetAnchorCoord(new Vector2I(2, 1));
            enemy.SetAnchorCoord(new Vector2I(1, 2));

            int projectileSpellArmorClassBonus =
                BattleEquipmentDefenseRules.ArmorClassBonus(
                    state,
                    holder,
                    five.Runtime.GetGridService(),
                    BattleAttackDeliveryKind.ProjectileSpell
                );
            int rangedWeaponArmorClassBonus =
                BattleEquipmentDefenseRules.ArmorClassBonus(
                    state,
                    holder,
                    five.Runtime.GetGridService(),
                    BattleAttackDeliveryKind.RangedWeapon
                );
            _test.Eq(
                projectileSpellArmorClassBonus,
                1,
                "The adjacent enemy contributes the production body's shared +1 AC baseline."
            );
            _test.Eq(
                rangedWeaponArmorClassBonus - projectileSpellArmorClassBonus,
                2,
                "The production cloak adds exactly +2 AC for ranged weapons and excludes projectile spells."
            );
            _test.True(ProductionSaveAdvantage(five, state, holder, enemy, "frightened"),
                "The production crown grants advantage against frightened saves.");
            _test.True(ProductionSaveAdvantage(five, state, holder, enemy, "charm"),
                "The production crown grants advantage against charm saves.");
            _test.False(ProductionSaveAdvantage(five, state, holder, enemy, "poison"),
                "The production crown does not grant advantage to unrelated save tags.");
        }

        using (var ten = EmperorQueryFixture.Build(_snapshot, pieceCount: 10))
        {
            BattleUnitState holder = ten.BuildHolder(new Vector2I(1, 1));
            BattleUnitState ally = UnitAt("domain_ally", "player", new Vector2I(2, 1));
            BattleUnitState attacker = UnitAt("domain_outside_attacker", "player", new Vector2I(7, 7));
            BattleUnitState enemy = UnitAt("domain_enemy", "enemy", new Vector2I(1, 2));
            holder.CharacterLevel = 15;
            enemy.ChallengeRating = 14.5;
            enemy.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 20);
            BattleState state = ten.Start(new[] { holder, ally, attacker }, new[] { enemy });

            _test.Eq(ProductionAttackAura(ten, state, ally, enemy), 2,
                "Ten-piece production query chooses banner attack +2 over five-piece +1.");
            _test.Eq(ProductionSaveAura(ten, state, ally, enemy, "agility"), 1,
                "Ten-piece production query keeps the shared-group save bonus at +1.");
            _test.Eq(ProductionTargetArmorClass(ten, state, attacker, enemy), 19,
                "The inactive domain keeps the shared-group hostile AC penalty at 1.");

            ten.ActivateDomain(holder, enemy, state);
            _test.Eq(ProductionAttackAura(ten, state, ally, enemy), 3,
                "The active domain independently chooses attack +3 from the shared group.");
            _test.Eq(ProductionSaveAura(ten, state, ally, enemy, "agility"), 2,
                "The active domain independently chooses save +2 from the shared group.");
            _test.Eq(ProductionTargetArmorClass(ten, state, attacker, enemy), 18,
                "The active domain independently chooses hostile AC penalty 2 from the shared group.");

            PutLosWall(state, new Vector2I(1, 1), Vector2I.Right, "right");
            PutLosWall(state, new Vector2I(1, 1), Vector2I.Down, "down");
            _test.Eq(ProductionAttackAura(ten, state, ally, enemy), 0,
                "A wall removes the banner attack aura when line of sight is blocked.");
            _test.Eq(ProductionSaveAura(ten, state, ally, enemy, "agility"), 0,
                "A wall removes the banner save aura when line of sight is blocked.");
            _test.Eq(ProductionTargetArmorClass(ten, state, attacker, enemy), 20,
                "A wall removes hostile AC penalties even though the attacker remains outside the aura.");
        }
    }

    private void TestArmorClassPenaltyUsesASeparateSignedChannel()
    {
        BattleUnitState attacker = Unit("attacker", "player");
        BattleUnitState target = Unit("target", "enemy");
        attacker.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 0);
        attacker.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 0);
        target.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 15);
        var adjustment = new EquipmentAttackDefenseAdjustment();
        adjustment.AddArmorClassBonus(1);
        adjustment.AddArmorClassPenalty(3);
        using var resolver = new BattleHitResolver();
        AttackCheckInput check = resolver.BuildSkillDefinitionAttackCheck(
            attacker,
            target,
            TestSkillDefinitionProjection.BuildSkill("emperor_ac_probe"),
            0,
            0,
            adjustment
        );
        _test.Eq(check.TargetArmorClass, 13,
            "Hostile AC penalty must survive the positive-bonus clamp and combine after defense bonuses.");
    }

    private void TestRangedWeaponDefenseRejectsProjectileSpells()
    {
        BattleUnitState target = Unit("target", "player");
        target.EquipmentDefenseState.Sources = new[]
        {
            new BattleEquipmentDefenseSource(
                "cloak",
                "binding.cloak",
                new EquipmentRangedWeaponArmorClassDefenseDefinition
                {
                    ProfileId = "emperor.cloak.arrows",
                    ReplacementGroupId = "emperor_arrow_ac",
                    ArmorClassBonus = 2,
                }
            ),
        };
        _test.Eq(
            BattleEquipmentDefenseRules.ArmorClassBonus(
                null, target, null, BattleAttackDeliveryKind.RangedWeapon),
            2,
            "Ranged weapon delivery receives the contextual AC bonus."
        );
        _test.Eq(
            BattleEquipmentDefenseRules.ArmorClassBonus(
                null, target, null, BattleAttackDeliveryKind.ProjectileSpell),
            0,
            "Projectile spells do not qualify as ranged weapon attacks."
        );
        _test.Eq(
            BattleEquipmentDefenseRules.ArmorClassBonus(
                null, target, null, BattleAttackDeliveryKind.MeleeWeapon),
            0,
            "Melee weapon attacks do not receive the ranged defense bonus."
        );
    }

    private void TestRequiredSaveTagsGateAdvantage()
    {
        BattleUnitState target = Unit("target", "player");
        var definition = new EquipmentSaveModifierDefinition
        {
            ModifierId = "emperor.crown.courage",
            RequiredSaveTags = new StringName[] { "frightened", "charm" },
            SourceTeamFilter = "any",
            GrantAdvantage = true,
        };
        var query = new SaveQuery(definition);
        BattleEquipmentSaveModifierResolution frightened =
            BattleEquipmentSaveModifierService.Resolve(
                new BattleEquipmentSaveModifierContext
                {
                    TargetUnit = target,
                    SaveTag = "frightened",
                    IsPreview = true,
                },
                alreadyHasAdvantage: false,
                query,
                sink: null,
                commitUsage: false
            );
        BattleEquipmentSaveModifierResolution unrelated =
            BattleEquipmentSaveModifierService.Resolve(
                new BattleEquipmentSaveModifierContext
                {
                    TargetUnit = target,
                    SaveTag = "poison",
                    IsPreview = true,
                },
                alreadyHasAdvantage: false,
                query,
                sink: null,
                commitUsage: false
            );
        _test.True(frightened.GrantsAdvantage,
            "Frightened saves receive the crown's typed advantage.");
        _test.False(unrelated.GrantsAdvantage,
            "An unrelated save tag must not receive crown advantage.");
    }

    private void TestReplacementGroupsSelectIndependentlyPerQuery()
    {
        IReadOnlyList<BattleEquipmentCheckAuraBonus> selected =
            BattleEquipmentCheckAuraRules.SelectHighestPerGroup(new[]
            {
                Aura("five", "emperor_banner", 1),
                Aura("ten", "emperor_banner", 2),
                Aura("domain", "emperor_banner", 3),
            });
        _test.Eq(selected.Count, 1,
            "One query channel selects one winner from the shared replacement group.");
        _test.Eq(selected[0].Bonus, 3,
            "The active domain tier replaces lower banner tiers instead of stacking them.");
    }

    private static int ProductionAttackAura(
        EmperorQueryFixture fixture,
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target
    )
    {
        BattleAttackCheckPolicyContext context = BuildAttackContext(
            fixture, state, attacker, target
        );
        return fixture.Runtime.GetAttackCheckPolicyService()
            .BuildModifierBundle(context)
            .Breakdown
            .Where(spec => spec.source_domain == "equipment_ability_aura")
            .Sum(spec => spec.modifier_delta);
    }

    private static int ProductionSaveAura(
        EmperorQueryFixture fixture,
        BattleState state,
        BattleUnitState target,
        BattleUnitState source,
        StringName saveTag
    )
    {
        IBattleEquipmentSaveModifierQuery query = fixture.Runtime
            .GetEquipmentAbilityRuntimeService()
            .SaveModifierQuery;
        return BattleEquipmentCheckAuraRules.CollectSaveBonus(
            new BattleEquipmentSaveModifierContext
            {
                SourceUnit = source,
                TargetUnit = target,
                BattleState = state,
                SaveAbility = "agility",
                SaveTag = saveTag,
                IsPreview = true,
            },
            query
        );
    }

    private static bool ProductionSaveAdvantage(
        EmperorQueryFixture fixture,
        BattleState state,
        BattleUnitState target,
        BattleUnitState source,
        StringName saveTag
    )
    {
        BattleEquipmentAbilityRuntimeService runtime =
            fixture.Runtime.GetEquipmentAbilityRuntimeService();
        return BattleEquipmentSaveModifierService.Resolve(
            new BattleEquipmentSaveModifierContext
            {
                SourceUnit = source,
                TargetUnit = target,
                BattleState = state,
                SaveAbility = "agility",
                SaveTag = saveTag,
                IsPreview = true,
            },
            alreadyHasAdvantage: false,
            query: runtime.SaveModifierQuery,
            sink: null,
            commitUsage: false
        ).GrantsAdvantage;
    }

    private static int ProductionTargetArmorClass(
        EmperorQueryFixture fixture,
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target
    ) => fixture.Runtime.GetAttackCheckPolicyService()
        .BuildAttackCheck(BuildAttackContext(fixture, state, attacker, target), 0, 0)
        .TargetArmorClass;

    private static BattleAttackCheckPolicyContext BuildAttackContext(
        EmperorQueryFixture fixture,
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target
    ) => fixture.Runtime.GetAttackCheckPolicyService().BuildSkillDefinitionAttackContext(
        state,
        attacker,
        target,
        TestSkillDefinitionProjection.BuildSkill("emperor_query_probe"),
        "emperor_query_probe",
        "emperor_query_probe",
        false
    );

    private static void PutLosWall(
        BattleState state,
        Vector2I origin,
        Vector2I direction,
        string suffix
    ) => state.PutTemporaryEdgeFeature(
        new BattleTemporaryEdgeFeatureState
        {
            OriginCoord = origin,
            Direction = direction,
            BindingId = "emperor_query_wall_" + suffix,
            ActionId = "emperor_query_wall_" + suffix,
            CreatedAtTu = state.timeline.current_tu,
            ExpiresAtTu = state.timeline.current_tu + 1000,
            Feature = BattleEdgeFeatureState.MakeWall(),
        },
        refreshExisting: false,
        maxActiveEdges: 0
    );

    private static BattleEquipmentCheckAuraBonus Aura(string id, string group, int bonus) => new()
    {
        SourceUnitId = "wearer",
        BindingId = "binding." + id,
        AuraId = id,
        ReplacementGroupId = group,
        Bonus = bonus,
    };

    private static BattleUnitState Unit(string id, string faction)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, Vector2I.Zero);
        unit.attribute_snapshot ??= new AttributeSnapshot();
        return unit;
    }

    private static BattleUnitState UnitAt(StringName id, StringName faction, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(
            id, faction, coord, currentAp: 4, currentHp: 200
        );
        unit.attribute_snapshot ??= new AttributeSnapshot();
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        return unit;
    }

    private sealed class SaveQuery : IBattleEquipmentSaveModifierQuery
    {
        private readonly IReadOnlyList<BattleEquipmentSaveModifierCandidate> _candidates;

        internal SaveQuery(EquipmentSaveModifierDefinition definition)
        {
            _candidates = new[]
            {
                new BattleEquipmentSaveModifierCandidate
                {
                    SourceKey = "crown",
                    BindingId = "binding.crown",
                    Definition = definition,
                },
            };
        }

        public IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(
            BattleEquipmentSaveModifierContext context
        ) => _candidates;
    }

    private sealed class EmperorQueryFixture : IDisposable
    {
        private const string SetId = "ancient_emperor_set";
        private const string DomainSkillId = "equipment_ancient_emperor_domain";
        private readonly CharacterManagementModule _characters;
        private readonly PartyState _party;
        private readonly ContentSnapshot _snapshot;

        private EmperorQueryFixture(
            CharacterManagementModule characters,
            PartyState party,
            BattleRuntimeModule runtime,
            ContentSnapshot snapshot
        )
        {
            _characters = characters;
            _party = party;
            Runtime = runtime;
            _snapshot = snapshot;
        }

        internal BattleRuntimeModule Runtime { get; }

        internal static EmperorQueryFixture Build(ContentSnapshot snapshot, int pieceCount)
        {
            PartyState party = new();
            PartyMemberState member = new()
            {
                member_id = "emperor_query_holder",
                display_name = "emperor_query_holder",
                progression = new UnitProgress
                {
                    unit_id = "emperor_query_holder",
                    display_name = "emperor_query_holder",
                },
                equipment_state = new EquipmentState(),
            };
            GearSetDefinition set = snapshot.GearSets[SetId];
            foreach (StringName itemId in set.MemberItemIds.Take(pieceCount))
            {
                ItemDefinition item = snapshot.Items[itemId];
                StringName slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(
                    slot,
                    itemId,
                    item.GetEquipmentSlotIdsTyped(),
                    EquipmentInstanceState.CreateInstance(itemId, $"emperor-query:{itemId}")
                );
            }
            party.SetMemberState(member);
            party.active_member_ids.Add(member.member_id);
            party.leader_member_id = member.member_id;
            party.main_character_member_id = member.member_id;

            CharacterManagementModule characters = new();
            characters.setup(
                party,
                snapshot.Skills,
                snapshot.Professions,
                snapshot.Achievements,
                snapshot.Items,
                snapshot.Quests,
                snapshot.Traits,
                null,
                new ProgressionIdentityCatalogData(),
                snapshot.GearSets
            );
            BattleRuntimeModule runtime = new();
            runtime.setup(
                characters,
                snapshot.Skills,
                item_defs: snapshot.Items,
                trait_defs: snapshot.Traits,
                equipment_ability_bindings: snapshot.EquipmentAbilityBindings
            );
            return new EmperorQueryFixture(characters, party, runtime, snapshot);
        }

        internal BattleUnitState BuildHolder(Vector2I coord)
        {
            BattleUnitState holder = Runtime._unit_factory.BuildAllyUnits(_party, null).Single();
            holder.faction_id = "player";
            holder.SetAnchorCoord(coord);
            holder.SetCombatResources(500, 100, 0, 0, 8, 2);
            holder.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 8);
            holder.SetCurrentHp(500);
            return holder;
        }

        internal BattleState Start(
            IReadOnlyList<BattleUnitState> allies,
            IReadOnlyList<BattleUnitState> enemies
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(
                "ancient_emperor_query", new Vector2I(10, 10)
            );
            BattleTestFixture.InstallUnits(state, allies, enemies);
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = 0 }
                )
            );
            Runtime.SetupStateForTests(state);
            state.active_unit_id = allies[0].unit_id;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            return state;
        }

        internal void ActivateDomain(
            BattleUnitState holder,
            BattleUnitState target,
            BattleState state
        )
        {
            BattleAvailableSkillEntry entry = new BattleSkillAvailabilityService(
                    _snapshot.Skills,
                    _snapshot.EquipmentAbilityBindings,
                    _snapshot.Items
                )
                .BuildView(
                    new BattleSkillAvailabilityQuery
                    {
                        User = holder,
                        IncludeKnownSkills = false,
                        IncludeEquipmentSkills = true,
                        Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                        BattleState = state,
                        WorldStep = 0,
                    }
                )
                .SkillEntries.Single(candidate => candidate.EntryRef.SkillId == DomainSkillId);
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = holder.unit_id,
                skill_entry_id = entry.EntryRef.SkillEntryId,
                skill_id = entry.EntryRef.SkillId,
                target_unit_id = target.unit_id,
                target_coord = target.GetAnchorCoord(),
            };
            command.AddTargetUnitId(target.unit_id);
            using (BattleEventBatch _ = Runtime.IssueCommand(command)) { }
            BattleTestFixture.DisposeBattleCommand(command);
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState());
            _characters?.Dispose();
        }
    }
}
