using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

public partial class run_thunder_god_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "thunder_god_set";
    private static readonly StringName PulseId = "equipment_thunder_god_pulse";
    private static readonly StringName CataclysmId = "equipment_thunder_god_cataclysm";
    private static readonly (StringName ItemId, StringName SlotId)[] Members =
    {
        ("armor_thunder_god_head", "head"),
        ("armor_thunder_god_body", "body"),
        ("armor_thunder_god_hands", "hands"),
        ("armor_thunder_god_feet", "feet"),
        ("acc_thunder_god_cloak", "cloak"),
        ("acc_thunder_god_necklace", "necklace"),
        ("acc_thunder_god_ring_1", "ring_1"),
        ("acc_thunder_god_ring_2", "ring_2"),
        ("acc_thunder_god_trinket", "special_trinket"),
        ("acc_thunder_god_badge", "badge"),
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            TestFormalThresholds(content);
            TestProductionCommands(content);
            TestAcquisitionGate(content);
        }
        catch (Exception error)
        {
            _test.Fail($"Thunder God set regression crashed: {error}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Thunder God set production battle regression"));
        }
    }

    private void TestAcquisitionGate(ContentSnapshot content)
    {
        const string testName = "thunder-god-acquisition";
        var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(testName, out string directory);
        try
        {
            using GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "Create a new world with the expanded pool.");
            if (!session.HasActiveWorld())
                return;
            using var runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            TestUniquePool(content, runtime);
        }
        finally
        {
            GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(testName, directory);
        }
    }

    private void TestUniquePool(ContentSnapshot content, GameRuntimeFacade runtime)
    {
        PartyState party = runtime.GetPartyState();
        UnitProgress progress = party.GetMemberState(party.GetResolvedMainCharacterMemberId()).progression;
        IReadOnlyList<StringName> registeredSets = content.WorldUniqueGearSetIds;
        _test.Eq(registeredSets.Count(id => id == SetId), 1, "The set is registered once for new worlds.");
        IReadOnlyList<StringName> memberIds = content.GearSets[SetId].MemberItemIds;
        var originals = runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.SnapshotInstances()
            .Where(instance => memberIds.Contains(instance.item_id))
            .ToDictionary(instance => instance.item_id, instance => instance.instance_id);
        _test.Eq(originals.Count, 10, "A new world mints all ten original equipment instances.");

        StringName badge = content.GearSets[SetId].UsageAnchorItemId;
        IGameRuntimeBattleLootCommitPort loot = runtime;
        foreach (int rank in new[] { 11, 12 })
        {
            progress.SetProfessionProgress(new UnitProfessionProgress { profession_id = "warrior", rank = rank });
            foreach (StringName itemId in memberIds)
            {
                _test.True(
                    WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(content.Items[itemId])
                        && WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(
                            itemId, content.GearSets
                        ),
                    $"{itemId} belongs to the random world-unique pool."
                );
                _test.Eq(
                    WorldUniqueEquipmentAcquisitionRules.Evaluate(itemId, party, content.GearSets)
                        .Satisfied,
                    rank == 12,
                    $"{itemId}: main-character acquisition at rank {rank}."
                );
            }
            _test.True(loot.TryRollBattleLootEquipment(badge, 1, 0, out var awarded), "The loot request resolves.");
            _test.Eq(awarded.Count, rank == 12 ? 1 : 0, $"Loot transfers the badge at rank {rank}.");
            if (awarded.Count == 1 && originals.TryGetValue(badge, out StringName originalBadge))
                _test.Eq(awarded[0].instance_id, originalBadge, "Loot transfers the original badge identity.");
        }
        _test.True(loot.TryRollBattleLootEquipment(badge, 1, 0, out var duplicate), "A second loot request resolves.");
        _test.Eq(duplicate.Count, 0, "A claimed badge cannot be minted again.");
    }

    private void TestFormalThresholds(ContentSnapshot content)
    {
        GearSetDefinition set = content.GearSets[SetId];
        _test.True(
            set.Thresholds.Select(value => value.RequiredPieceCount).SequenceEqual(new[] { 2, 4, 7, 10 }),
            "Thunder God production thresholds are 2/4/7/10."
        );
        for (int count = 1; count <= Members.Length; count++)
        {
            GearSetActivationSummary summary = GearSetEvaluationService.Evaluate(
                BuildEquipment($"threshold_{count}", count), content.Items, content.GearSets
            ).ActiveSets.Single();
            foreach (int threshold in new[] { 2, 4, 7, 10 })
                _test.Eq(
                    summary.Thresholds.Single(value => value.RequiredPieceCount == threshold).IsActive,
                    count >= threshold,
                    $"{count} pieces must report the formal {threshold}-piece threshold accurately."
                );
        }

        using var four = new Fixture(content, pieceCount: 4);
        _test.Eq(
            four.Actor.GetDamageResistanceTyped("lightning"),
            new StringName("half"),
            "The four-piece threshold projects formal half lightning resistance."
        );
    }

    private void TestProductionCommands(ContentSnapshot content)
    {
        using var fixture = new Fixture(content, pieceCount: 10);
        CombatSkillDefinition pulseProfile = content.Skills[PulseId].CombatProfile;
        CombatSkillDefinition cataclysmProfile = content.Skills[CataclysmId].CombatProfile;
        CombatEffectDefinition pulseDamage = pulseProfile.EffectDefinitions.Single();
        CombatEffectDefinition cataclysmDamage = cataclysmProfile.EffectDefinitions.Single();
        _test.True(
            pulseProfile.TargetModeKind == BattleTargetMode.Unit
                && pulseProfile.RangeValue == 3
                && pulseProfile.ApCost == 1
                && pulseDamage.DiceCount == 2
                && pulseDamage.DiceSides == 8,
            "Pulse keeps its production unit-target 2D8/range-3/1-AP profile."
        );
        _test.True(
            cataclysmProfile.TargetModeKind == BattleTargetMode.Ground
                && cataclysmProfile.RangeValue == 3
                && cataclysmProfile.AreaValue == 1
                && cataclysmProfile.ApCost == 2
                && cataclysmDamage.DiceCount == 3
                && cataclysmDamage.DiceSides == 8,
            "Cataclysm keeps its production ground-radius-1 3D8/range-3/2-AP profile."
        );
        BattleAvailableSkillEntry pulseEntry = fixture.Entry(PulseId);
        BattleAvailableSkillEntry cataclysmEntry = fixture.Entry(CataclysmId);
        _test.True(
            pulseEntry.EquipmentUsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
                && pulseEntry.EquipmentUsageOwnerKind == EquipmentAbilityUsageOwnerKind.GearSetBattle
                && pulseEntry.EquipmentMaxUsesPerPeriod == 1,
            "Pulse uses one gear-set-owned battle allowance."
        );
        _test.Eq(
            cataclysmEntry.EquipmentUsagePeriodKind,
            EquipmentAbilityUsagePeriodKind.PerWorldDay,
            "Cataclysm uses a per-world-day allowance."
        );
        _test.Eq(cataclysmEntry.EquipmentMaxUsesPerPeriod, 1, "Cataclysm has one use per world day.");

        BattleCommand invalidPulse = fixture.Unit(PulseId, fixture.Actor);
        _test.False(fixture.Runtime.PreviewCommand(invalidPulse).allowed, "Pulse preview rejects an allied target.");

        BattleCommand pulse = fixture.Unit(PulseId, fixture.Enemy);
        int pulseHp = fixture.Enemy.GetCurrentHp();
        int pulseAp = fixture.Actor.GetCurrentAp();
        BattlePreview pulsePreview = fixture.Runtime.PreviewCommand(pulse);
        _test.True(pulsePreview.allowed, "Pulse previews through the production command path.");
        _test.True(pulsePreview.TargetUnitIdsTyped.Contains(fixture.Enemy.unit_id), "Pulse preview includes the enemy.");
        _test.False(pulsePreview.TargetUnitIdsTyped.Contains(fixture.Actor.unit_id), "Pulse preview excludes the caster.");
        _test.Eq(fixture.Enemy.GetCurrentHp(), pulseHp, "Pulse preview is pure.");
        using (fixture.Runtime.IssueCommand(pulse)) { }
        _test.Eq(pulseHp - fixture.Enemy.GetCurrentHp(), 1, "Pulse deals deterministic successful-save half of 2D8.");
        _test.Eq(pulseAp - fixture.Actor.GetCurrentAp(), 1, "Pulse spends 1 AP.");
        fixture.BeginActivation();
        _test.False(fixture.Entry(PulseId).IsSelectable, "Pulse is unavailable after its per-battle use.");

        BattleCommand cataclysm = fixture.Ground(CataclysmId, fixture.Enemy.GetAnchorCoord());
        int enemyHp = fixture.Enemy.GetCurrentHp();
        int secondHp = fixture.SecondEnemy.GetCurrentHp();
        int outsideHp = fixture.OutsideEnemy.GetCurrentHp();
        int allyHp = fixture.Actor.GetCurrentHp();
        int cataclysmAp = fixture.Actor.GetCurrentAp();
        BattlePreview cataclysmPreview = fixture.Runtime.PreviewCommand(cataclysm);
        _test.True(cataclysmPreview.allowed, "Cataclysm previews through the production command path.");
        _test.True(cataclysmPreview.TargetUnitIdsTyped.Contains(fixture.Enemy.unit_id), "Cataclysm preview includes the anchor enemy.");
        _test.True(cataclysmPreview.TargetUnitIdsTyped.Contains(fixture.SecondEnemy.unit_id), "Cataclysm preview includes enemies in radius one.");
        _test.False(cataclysmPreview.TargetUnitIdsTyped.Contains(fixture.Actor.unit_id), "Cataclysm preview excludes allies in radius.");
        using (fixture.Runtime.IssueCommand(cataclysm)) { }
        _test.Eq(enemyHp - fixture.Enemy.GetCurrentHp(), 1, "Cataclysm deals deterministic successful-save half of 3D8.");
        _test.Eq(secondHp - fixture.SecondEnemy.GetCurrentHp(), 1, "Cataclysm damages a second enemy in radius one.");
        _test.Eq(fixture.OutsideEnemy.GetCurrentHp(), outsideHp, "Cataclysm excludes enemies outside radius one.");
        _test.Eq(fixture.Actor.GetCurrentHp(), allyHp, "Cataclysm excludes the allied caster.");
        _test.Eq(cataclysmAp - fixture.Actor.GetCurrentAp(), 2, "Cataclysm spends 2 AP.");
        fixture.BeginActivation();
        _test.False(fixture.Entry(CataclysmId).IsSelectable, "Cataclysm is unavailable after its per-world-day use.");
    }

    private static EquipmentState BuildEquipment(string label, int count)
    {
        var equipment = new EquipmentState();
        for (int index = 0; index < count; index++)
        {
            (StringName itemId, StringName slotId) = Members[index];
            equipment.SetEquippedEntry(
                slotId,
                itemId,
                new[] { slotId },
                EquipmentInstanceState.CreateInstance(itemId, $"thunder_{label}_{itemId}")
            );
        }
        return equipment;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        private readonly ContentSnapshot _content;
        private bool _activationStarted;

        internal Fixture(ContentSnapshot content, int pieceCount)
        {
            _content = content;
            var party = new PartyState();
            var member = new PartyMemberState
            {
                member_id = "thunder_actor",
                display_name = "Thunder Actor",
                progression = new UnitProgress { unit_id = "thunder_actor", character_level = 20 },
                equipment_state = BuildEquipment("fixture", pieceCount),
            };
            party.SetMemberState(member);
            party.active_member_ids.Add(member.member_id);
            party.leader_member_id = member.member_id;
            _characters.setup(
                party, content.Skills, content.Professions, content.Achievements, content.Items,
                content.Quests, content.Traits, null, new ProgressionIdentityCatalogData(), content.GearSets
            );
            Runtime = new BattleRuntimeModule();
            Runtime.setup(
                _characters, content.Skills, enemy_ai_brains: content.EnemyBrains, item_defs: content.Items,
                trait_defs: content.Traits, equipment_ability_bindings: content.EquipmentAbilityBindings,
                basic_attack_skill_id: "basic_attack"
            );
            using var damageRolls = new GArray { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedSaveResolver(damageRolls, 20));

            Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Actor.faction_id = "player";
            Actor.control_mode = "manual";
            Prime(Actor, new Vector2I(2, 2));
            Actor.attribute_snapshot.SetValue("strength", 16);
            Actor.attribute_snapshot.SetValue("strength_modifier", 3);
            Enemy = BuildEnemy("thunder_enemy", new Vector2I(4, 2));
            SecondEnemy = BuildEnemy("thunder_second_enemy", new Vector2I(4, 3));
            OutsideEnemy = BuildEnemy("thunder_outside_enemy", new Vector2I(6, 2));
            State = BattleTestFixture.BuildFlatState("thunder_god_set", new Vector2I(10, 8));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 31));
            BattleTestFixture.InstallUnits(State, new[] { Actor }, new[] { Enemy, SecondEnemy, OutsideEnemy });
            Runtime.SetupStateForTests(State);
            BeginActivation();
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Actor { get; }
        internal BattleUnitState Enemy { get; }
        internal BattleUnitState SecondEnemy { get; }
        internal BattleUnitState OutsideEnemy { get; }

        internal void BeginActivation()
        {
            if (_activationStarted)
                Runtime.OnEquipmentActivationEnded(Actor);
            Actor.ResetTurnStateForTurnStartTyped();
            Actor.ResetPerTurnCharges();
            Actor.SetCurrentAp(6);
            State.PhaseKind = BattlePhaseKind.UnitActing;
            State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor);
            Runtime.OnEquipmentActivationAccepted(Actor);
            _activationStarted = true;
        }

        internal BattleAvailableSkillEntry Entry(StringName skillId) => new BattleSkillAvailabilityService(
            _content.Skills, _content.EquipmentAbilityBindings, _content.Items
        ).BuildView(new BattleSkillAvailabilityQuery
        {
            User = Actor,
            IncludeKnownSkills = true,
            IncludeEquipmentSkills = true,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
            BattleState = State,
            WorldStep = State.GetEnvironmentSnapshot().WorldStep,
        }).SkillEntries.Single(entry => entry.EntryRef.SkillId == skillId);

        internal BattleCommand Unit(StringName skillId, BattleUnitState target) =>
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Actor, target, Entry(skillId), skillId);

        internal BattleCommand Ground(StringName skillId, Vector2I target) => new()
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = Actor.unit_id,
            skill_entry_id = Entry(skillId).EntryRef.SkillEntryId,
            skill_id = skillId,
            target_coord = target,
        };

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
            _characters.Dispose();
        }

        private static void Prime(BattleUnitState unit, Vector2I coord)
        {
            unit.attribute_snapshot.SetValue("hp_max", 300);
            unit.attribute_snapshot.SetValue("armor_class", 10);
            unit.SetCombatResources(hp: 300, mp: 30, stamina: 100, aura: 0, ap: 6, movePoints: 5);
            unit.SetAnchorCoord(coord);
            BonusStepRuntimeFixture.EnsureCombatAttributes(unit);
        }

        private static BattleUnitState BuildEnemy(StringName id, Vector2I coord)
        {
            BattleUnitState unit = BattleTestFixture.BuildUnit(id, "enemy", coord, currentHp: 300);
            unit.attribute_snapshot.SetValue("hp_max", 300);
            unit.attribute_snapshot.SetValue("armor_class", 10);
            BonusStepRuntimeFixture.EnsureCombatAttributes(unit);
            return unit;
        }
    }

    private sealed partial class FixedSaveResolver : FixedRollDamageResolver
    {
        private readonly int _saveRoll;

        internal FixedSaveResolver(GArray damageRolls, int saveRoll) : base(damageRolls) => _saveRoll = saveRoll;

        internal override AttackEffectResolutionResult ResolveEffects(
            BattleUnitState source,
            BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects,
            DamageResolutionContext context
        ) => base.ResolveEffects(
            source,
            target,
            effects,
            (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(
                new[] { _saveRoll, _saveRoll, _saveRoll, _saveRoll }
            )
        );
    }
}
