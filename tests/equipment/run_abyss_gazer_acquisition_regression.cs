using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_abyss_gazer_acquisition_regression : LifecycleTestSceneTree
{
    private const string TempName = "abyss-gazer-acquisition";
    private static readonly StringName SetId = "abyss_gazer_set";
    private static readonly StringName HeadItemId = "armor_abyss_gazer_head";
    private static readonly StringName MirrorItemId = "acc_abyss_gazer_trinket";
    private static readonly StringName BadgeItemId = "acc_abyss_gazer_badge";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string ownedDirectory = null;
        try
        {
            GameSessionPersistenceOptions options =
                GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(
                    TempName,
                    out ownedDirectory
                );
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq(
                (Error)session.CreateNewSave("test"),
                Error.Ok,
                "new save should initialize registered Abyss Gazer instances"
            );
            if (!session.HasActiveWorld())
                return;

            IReadOnlyDictionary<StringName, GearSetDefinition> gearSets = session
                .GetContentCatalogTyped()
                .GetGearSetDefinitionsTyped();
            _test.True(
                gearSets.TryGetValue(SetId, out GearSetDefinition set),
                "production content should publish the Abyss Gazer set"
            );
            if (set == null)
                return;

            _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "set baseline gate is rank 12");
            _test.Eq(set.MemberAcquisitionGates.Count, 4, "three rank-14 members and the rank-15 badge use typed overrides");
            _test.Eq(
                set.GetMinimumMainCharacterHighestProfessionRankForMember(HeadItemId),
                12,
                "unlisted first-wave members inherit the set baseline"
            );
            _test.Eq(
                set.GetMinimumMainCharacterHighestProfessionRankForMember(MirrorItemId),
                14,
                "mirror uses its member acquisition override"
            );
            _test.Eq(
                set.GetMinimumMainCharacterHighestProfessionRankForMember(BadgeItemId),
                15,
                "badge uses its member acquisition override"
            );
            TestArmorAndHandsPassives(session.GetTraitDefsTyped());
            TestEnvironmentalMovementPassives(session.GetTraitDefsTyped());
            TestExplorationCheckKinds();

            WorldUniqueEquipmentPoolState newSavePool = ReadSessionWorldData(session)
                ?.UniqueEquipmentPool;
            _test.True(newSavePool != null, "new save should own a typed unique pool");
            if (newSavePool == null)
                return;
            HashSet<StringName> memberIds = set.MemberItemIds.ToHashSet();
            EquipmentInstanceState[] instances = newSavePool.SnapshotInstances()
                .Where(instance => memberIds.Contains(instance.item_id))
                .ToArray();
            _test.Eq(instances.Length, 10, "new save should mint all ten Abyss Gazer instances");
            _test.Eq(
                instances.Select(instance => instance.item_id).Distinct().Count(),
                10,
                "each Abyss Gazer member should be minted exactly once"
            );
            TestTenPieceMpProjection(session, set, gearSets);

            PartyState party = session.GetPartyState();
            PartyMemberState mainCharacter = party.GetMemberState(
                party.GetResolvedMainCharacterMemberId()
            );
            _test.True(mainCharacter?.progression != null, "fixture should expose the main character progression");
            if (mainCharacter?.progression == null)
                return;
            var profession = new UnitProfessionProgress
            {
                profession_id = "mage",
                rank = 11,
            };
            mainCharacter.progression.SetProfessionProgress(profession);

            TestMemberGatesAndCrossSetMaximum(party, profession, set, gearSets);
            TestInvalidMemberGateValidation();

            party.gold = 1_000_000;
            mainCharacter.progression.unit_base_attributes.custom_stats[
                PartyWarehouseService.StorageSpaceAttributeId
            ] = 100;
            runtime = new GameRuntimeFacade();
            runtime.Setup(session);

            EquipmentInstanceState mirror = instances.Single(value => value.item_id == MirrorItemId);
            TestShopRefreshAndPurchase(
                runtime,
                session,
                party,
                profession,
                set,
                gearSets,
                mirror
            );
            EquipmentInstanceState badge = instances.Single(value => value.item_id == BadgeItemId);
            TestBattleLoot(runtime, profession, badge);

            runtime.Dispose();
            runtime = null;
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() =>
            {
                if (session?.HasActiveWorld() == true)
                    session.UnloadActiveWorld();
            });
            Cleanup(() => session?.Dispose());
            Cleanup(() =>
                GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(
                    TempName,
                    ownedDirectory
                )
            );
            RequestTestExit(_test.Finish("Abyss Gazer acquisition regression"));
        }

        void Cleanup(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                _test.Fail($"Acquisition fixture cleanup failed: {exception}");
            }
        }
    }

    private void TestExplorationCheckKinds()
    {
        _test.Eq(
            AbilityCheckService.Parse("insight"),
            AbilityCheckKind.Insight,
            "insight is a formal ability-check kind"
        );
        _test.Eq(
            AbilityCheckService.GetAttributeModifierId(AbilityCheckKind.Insight),
            AttributeService.PERCEPTION_MODIFIER,
            "insight uses the formal perception modifier"
        );
        _test.Eq(
            AbilityCheckService.Parse("deception"),
            AbilityCheckKind.Deception,
            "deception is a formal ability-check kind"
        );
        _test.Eq(
            AbilityCheckService.GetAttributeModifierId(AbilityCheckKind.Deception),
            AttributeService.WILLPOWER_MODIFIER,
            "deception uses the formal willpower modifier"
        );
    }

    private void TestTenPieceMpProjection(
        GameSession session,
        GearSetDefinition set,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets
    )
    {
        const int baseMpMax = 100;
        const int currentMp = 37;
        const int professionRank = 5;
        StringName memberId = "abyss_gazer_mp_fixture";
        StringName meditationSkillId = "basic_meditation";
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
            session.GetItemDefsTyped();

        int itemMpPercent = set.MemberItemIds.Sum(itemId =>
            itemDefinitions[itemId]
                .AttributeModifiers
                .Where(modifier =>
                    modifier.AttributeId == AttributeService.MP_MAX && modifier.IsPercent()
                )
                .Sum(modifier => modifier.Value)
        );
        GearSetThresholdDefinition threePiece = set.Thresholds.Single(threshold =>
            threshold.RequiredPieceCount == 3
        );
        int thresholdMpPercent = threePiece.AttributeModifiers
            .Where(modifier =>
                modifier.AttributeId == AttributeService.MP_MAX && modifier.IsPercent()
            )
            .Sum(modifier => modifier.Value);
        _test.Eq(itemMpPercent, 16, "ten production items should contribute 16% MP max");
        _test.Eq(thresholdMpPercent, 4, "the production three-piece threshold should contribute 4% MP max");

        UnitProgress progression = new()
        {
            unit_id = memberId,
            display_name = "Abyss MP Fixture",
            character_level = professionRank,
        };
        progression.unit_base_attributes.SetAttributeValue(AttributeService.HP_MAX, 20);
        progression.unit_base_attributes.SetAttributeValue(AttributeService.MP_MAX, baseMpMax);
        progression.unit_base_attributes.SetAttributeValue(AttributeService.AURA_MAX, 0);
        progression.unit_base_attributes.SetAttributeValue(
            UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence),
            10
        );
        progression.unit_base_attributes.SetAttributeValue(
            UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower),
            10
        );
        progression.unit_base_attributes.custom_stats[
            PartyWarehouseService.StorageSpaceAttributeId
        ] = 100;
        UnitProfessionProgress profession = new()
        {
            profession_id = "mage",
            rank = professionRank,
        };
        progression.SetProfessionProgress(profession);
        progression.UnlockCombatResource("mp");
        progression.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = meditationSkillId,
                is_learned = true,
                skill_level = 1,
            }
        );

        PartyMemberState member = new()
        {
            member_id = memberId,
            display_name = "Abyss MP Fixture",
            race_id = "human",
            subrace_id = "common_human",
            progression = progression,
        };
        member.SetAgeProjection(18, 18, 0, 0);
        member.SetVitals(20, currentMp, 0);
        PartyState party = new()
        {
            main_character_member_id = memberId,
            leader_member_id = memberId,
            active_member_ids = new StringNameList { memberId },
        };
        party.SetMemberState(member);

        using CharacterManagementModule manager = new();
        manager.setup(
            party,
            session.GetSkillDefinitionsTyped(),
            session.GetProfessionDefsTyped(),
            session.GetAchievementDefsTyped(),
            itemDefinitions,
            session.GetQuestDefsTyped(),
            session.GetTraitDefsTyped(),
            null,
            GameSessionTestFactory.GetProcessSnapshot().IdentityCatalog,
            gearSets
        );
        manager.ConfigurePractice(GameSessionTestFactory.GetProcessSnapshot().Practice);
        _test.True(
            session.GetSkillDefinitionsTyped().ContainsKey(meditationSkillId),
            "production content should publish the basic meditation skill used by daily growth"
        );
        _test.Eq(
            manager.GetMemberAttributeSnapshot(memberId).GetValue(AttributeService.MP_MAX),
            baseMpMax,
            "unequipped production projection should expose the accumulated meditation base"
        );

        using PartyWarehouseService warehouse = new();
        warehouse.Setup(party, itemDefinitions);
        PartyEquipmentService equipment = new();
        equipment.Setup(
            party,
            itemDefinitions,
            warehouse,
            requirementSnapshotProvider: manager.GetMemberAttributeSnapshotForEquipmentView
        );
        try
        {
            Dictionary<StringName, StringName> instanceIds = new();
            List<StringName> equippedSlots = new();
            foreach (StringName itemId in set.MemberItemIds)
            {
                StringName instanceId = $"eq_abyss_mp_{itemId}";
                instanceIds[itemId] = instanceId;
                _test.True(
                    warehouse.DepositEquipmentInstance(
                        EquipmentInstanceState.CreateInstance(itemId, instanceId)
                    ),
                    $"fixture should deposit production set member {itemId}"
                );
                PartyEquipmentService.EquipmentActionResult equipResult =
                    equipment.EquipItemTyped(memberId, itemId, "", instanceId);
                _test.True(
                    equipResult.Success,
                    $"production set member {itemId} should equip: {equipResult.ErrorCode}"
                );
                if (equipResult.Success)
                    equippedSlots.Add(equipResult.SlotId);
                manager.ClampMemberVitalsToCurrentAttributes(memberId);
            }

            int expectedFullSetMpMax = baseMpMax * (100 + itemMpPercent + thresholdMpPercent) / 100;
            AttributeSnapshot equippedSnapshot = manager.GetMemberAttributeSnapshot(memberId);
            _test.Eq(
                equippedSnapshot.GetValue(AttributeService.MP_MAX),
                expectedFullSetMpMax,
                "ten-piece production projection should apply 16% item MP plus the 4% three-piece threshold"
            );
            _test.Eq(member.GetCurrentMp(), currentMp, "equipping MP-max gear should not refill current MP");
            _test.Eq(
                progression.unit_base_attributes.GetAttributeValue(AttributeService.MP_MAX),
                baseMpMax,
                "equipping the set should not write its percentage bonus into accumulated base MP"
            );
            _test.Eq(profession.rank, professionRank, "equipping the set should not change profession rank");

            PracticeTrackSnapshot practice = manager.GetPracticeSnapshot(memberId, PracticeGrowthResource.Mp);
            _test.True(practice != null, "the learned meditation should resolve a production practice track");
            if (practice == null)
                return;
            progression.PracticeState.Mp.PricingThreshold = practice.Threshold;
            progression.PracticeState.Mp.InvestedWork = PracticeGrowthRules.Price(baseMpMax, practice.Threshold) - 1;
            manager.ApplyDailyPracticeGrowthTyped(1);
            int grownBaseMpMax = progression.unit_base_attributes.GetAttributeValue(
                AttributeService.MP_MAX
            );
            _test.True(
                grownBaseMpMax > baseMpMax,
                "formal daily meditation should grow accumulated base MP"
            );
            _test.Eq(
                manager.GetMemberAttributeSnapshot(memberId).GetValue(AttributeService.MP_MAX),
                grownBaseMpMax * (100 + itemMpPercent + thresholdMpPercent) / 100,
                "the equipped percentage projection should follow the newly grown meditation base"
            );
            _test.Eq(profession.rank, professionRank, "daily meditation should not change profession rank");

            int recoveredMp = member.GetCurrentMp();
            foreach (StringName slotId in equippedSlots)
            {
                PartyEquipmentService.EquipmentActionResult unequipResult =
                    equipment.UnequipItemTyped(memberId, slotId);
                _test.True(
                    unequipResult.Success,
                    $"production set slot {slotId} should unequip: {unequipResult.ErrorCode}"
                );
                manager.ClampMemberVitalsToCurrentAttributes(memberId);
            }
            _test.Eq(
                member.GetCurrentMp(),
                recoveredMp,
                "unequipping below the base cap should not refill or otherwise rewrite current MP"
            );
            _test.Eq(
                progression.unit_base_attributes.GetAttributeValue(AttributeService.MP_MAX),
                grownBaseMpMax,
                "unequipping should preserve the meditation-grown base MP"
            );

            equippedSlots.Clear();
            foreach (StringName itemId in set.MemberItemIds)
            {
                PartyEquipmentService.EquipmentActionResult equipResult =
                    equipment.EquipItemTyped(memberId, itemId, "", instanceIds[itemId]);
                _test.True(
                    equipResult.Success,
                    $"production set member {itemId} should re-equip: {equipResult.ErrorCode}"
                );
                if (equipResult.Success)
                    equippedSlots.Add(equipResult.SlotId);
                manager.ClampMemberVitalsToCurrentAttributes(memberId);
            }
            _test.Eq(member.GetCurrentMp(), recoveredMp, "re-equipping the set should not refill current MP");

            int grownFullSetMpMax = manager
                .GetMemberAttributeSnapshot(memberId)
                .GetValue(AttributeService.MP_MAX);
            member.SetCurrentMp(grownFullSetMpMax);
            foreach (StringName slotId in equippedSlots)
            {
                PartyEquipmentService.EquipmentActionResult unequipResult =
                    equipment.UnequipItemTyped(memberId, slotId);
                _test.True(
                    unequipResult.Success,
                    $"production set slot {slotId} should unequip for cap clamp: {unequipResult.ErrorCode}"
                );
                manager.ClampMemberVitalsToCurrentAttributes(memberId);
            }
            _test.Eq(
                member.GetCurrentMp(),
                grownBaseMpMax,
                "unequipping above the reduced cap should only clamp current MP to the grown base"
            );
            _test.Eq(
                progression.unit_base_attributes.GetAttributeValue(AttributeService.MP_MAX),
                grownBaseMpMax,
                "equip and unequip cycles should never make the percentage bonus permanent"
            );
            _test.Eq(profession.rank, professionRank, "equip and growth cycles should preserve profession rank");
        }
        finally
        {
            equipment.Dispose();
        }
    }

    private void TestArmorAndHandsPassives(
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions
    )
    {
        StringName bodyTraitId = "equipment.abyss_gazer.body";
        StringName handsTraitId = "equipment.abyss_gazer.hands";
        _test.True(
            traitDefinitions.TryGetValue(bodyTraitId, out TraitDefinition body),
            "production content should publish the Abyss Gazer armor trait"
        );
        _test.True(
            traitDefinitions.TryGetValue(handsTraitId, out TraitDefinition hands),
            "production content should publish the Abyss Gazer hands trait"
        );
        if (body == null || hands == null)
            return;

        TraitSaveTagBonusEntryDefinition frightenedPenalty = body.SaveTagBonusEntries.Single();
        _test.Eq(frightenedPenalty.SaveTag, new StringName("frightened"), "armor penalty targets frightened saves");
        _test.Eq(frightenedPenalty.Bonus, -1, "armor applies the authored frightened save penalty");
        _test.Eq(frightenedPenalty.StackMode, new StringName("add"), "negative save-tag values use additive stacking");
        _test.Eq(hands.DirectionalAcPenaltyReduction, 2, "hands cancel both side and rear facing AC penalties");
        _test.True(hands.AmbushQualificationImmunity, "hands block unseen and rear ambush bonus qualification");

        var unit = new BattleUnitState { unit_id = "abyss_gazer_passive_fixture" };
        unit.ReplaceEffectiveTraitsTyped(
            TraitTestData.EffectiveTraits(
                TraitTestData.EffectiveTrait(bodyTraitId, "abyss_body_fixture", "passive", "none", "none"),
                TraitTestData.EffectiveTrait(handsTraitId, "abyss_hands_fixture", "passive", "none", "none")
            )
        );
        BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(unit, traitDefinitions);
        _test.Eq(unit.GetSaveBonusByTagTyped("frightened"), -1, "runtime projection preserves the frightened save penalty");
        _test.Eq(
            BattleInnateTraitRules.GetDirectionalAcPenaltyReduction(unit),
            2,
            "runtime projection removes the full rear-facing AC penalty"
        );
        _test.True(
            BattleInnateTraitRules.HasAmbushQualificationImmunity(unit),
            "runtime projection exposes a separate ambush qualification immunity"
        );
    }

    private void TestEnvironmentalMovementPassives(
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions
    )
    {
        StringName feetTraitId = "equipment.abyss_gazer.feet";
        StringName badgeTraitId = "equipment.abyss_gazer.badge";
        TraitDefinition feet = traitDefinitions[feetTraitId];
        TraitDefinition badge = traitDefinitions[badgeTraitId];
        _test.True(feet.GrantedMovementTags.Contains(new StringName("water_walk")), "feet grant water-surface walking");
        _test.True(feet.GrantedMovementTags.Contains(new StringName("climb")), "feet grant climbing");
        _test.True(feet.GrantedMovementTags.Contains(new StringName("water_pressure_adapted")), "feet grant water-pressure adaptation");
        _test.True(badge.GrantedMovementTags.Contains(new StringName("swim")), "badge grants swimming");

        var unit = new BattleUnitState { unit_id = "abyss_environment_fixture" };
        unit.ReplaceEffectiveTraitsTyped(
            TraitTestData.EffectiveTraits(
                TraitTestData.EffectiveTrait(feetTraitId, "abyss_feet_fixture", "passive", "none", "none")
            )
        );
        BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(unit, traitDefinitions);
        _test.True(unit.HasMovementTag("climb"), "feet project climbing to the formal movement owner");
        _test.True(unit.HasMovementTag("water_walk"), "feet project water walking to the formal movement owner");
        _test.Eq(BattleTerrainRules.GetUnitMoveCost("deep_water", unit.GetMovementTagsReadViewTyped().Tags), 1, "water walking crosses deep water at normal cost");
        TestClimbableEdgeMovement(unit);
        TestAquaticEnvironmentFacts(unit);

        unit.ReplaceEffectiveTraitsTyped(
            TraitTestData.EffectiveTraits(
                TraitTestData.EffectiveTrait(badgeTraitId, "abyss_badge_fixture", "passive", "none", "none")
            )
        );
        BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(unit, traitDefinitions);
        _test.False(unit.HasMovementTag("water_walk"), "trait refresh removes unequipped water walking");
        _test.False(unit.HasMovementTag("climb"), "trait refresh removes unequipped climbing");
        _test.True(BattleTerrainRules.CanUnitEnterTerrain("deep_water", unit.GetMovementTagsReadViewTyped().Tags), "swimming permits deep-water entry");
        _test.Eq(BattleTerrainRules.GetUnitMoveCost("deep_water", unit.GetMovementTagsReadViewTyped().Tags), 2, "swimming keeps the formal deep-water movement cost");
    }

    private void TestClimbableEdgeMovement(BattleUnitState projectedUnit)
    {
        var climber = BattleTestFixture.BuildUnit("abyss_climber", "player", Vector2I.Zero);
        climber.ReplaceMovementTagsTyped(projectedUnit.GetMovementTagsReadViewTyped().Tags);
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "abyss_climbable_edge",
            new Vector2I(2, 1),
            new[] { climber },
            Array.Empty<BattleUnitState>()
        );
        fixture.State.GetCell(Vector2I.Right).SetBaseHeight(3);
        var climbableWall = BattleEdgeFeatureState.MakeWall();
        climbableWall.climbable = true;
        _test.True(
            fixture.State.PutTemporaryEdgeFeature(
                new BattleTemporaryEdgeFeatureState
                {
                    OriginCoord = Vector2I.Zero,
                    Direction = Vector2I.Right,
                    BindingId = "abyss_climb_fixture",
                    ActionId = "abyss_climb_fixture",
                    CreatedAtTu = 0,
                    ExpiresAtTu = 120,
                    Feature = climbableWall,
                },
                refreshExisting: false,
                maxActiveEdges: 0
            ),
            "fixture should install an explicitly climbable edge"
        );

        using var grid = new BattleGridService();
        climber.ReplaceMovementTagsTyped(Array.Empty<StringName>());
        _test.False(
            grid.CanUnitStepBetweenAnchors(fixture.State, climber, Vector2I.Zero, Vector2I.Right),
            "ordinary units cannot cross an explicitly climbable blocking edge"
        );
        climber.AddMovementTagTyped("climb");
        _test.True(
            grid.CanUnitStepBetweenAnchors(fixture.State, climber, Vector2I.Zero, Vector2I.Right),
            "climb-qualified units can cross the explicit climbable edge"
        );
        BattleMovePathResult path = grid.ResolveUnitMovePathTyped(
            fixture.State,
            climber,
            Vector2I.Zero,
            Vector2I.Right,
            1,
            null
        );
        _test.True(path.Allowed, "preview and AI pathfinding accept the same climbable edge");
        _test.Eq(path.Cost, 1, "climbing pays the normal destination movement cost");

        BattleEdgeFeatureState restored = BattleEdgeFeatureState.FromDictionary(
            climbableWall.ToDictionary()
        );
        _test.True(restored?.climbable == true, "climbable edge qualification survives the typed state codec");
    }

    private void TestAquaticEnvironmentFacts(BattleUnitState adaptedUnit)
    {
        BattleState state = BattleTestFixture.BuildFlatState(
            "abyss_aquatic_environment",
            new Vector2I(1, 1)
        );
        try
        {
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromGlobalTags(
                    new StringName[]
                    {
                        BattleAquaticEnvironmentRules.UnderwaterEnvironmentTag,
                        BattleAquaticEnvironmentRules.WaterPressureEnvironmentTag,
                    }
                )
            );
            BattleAquaticEnvironmentFacts adapted =
                BattleAquaticEnvironmentRules.Evaluate(
                    state,
                    adaptedUnit,
                    hasTemporaryUnderwaterBreathing: false
                );
            _test.True(adapted.IsUnderwater, "battle environment publishes the underwater fact");
            _test.True(adapted.HasWaterPressure, "battle environment publishes the water-pressure fact");
            _test.True(adapted.IsWaterPressureAdapted, "feet capability satisfies the formal pressure requirement");
            _test.False(adapted.HasWaterPressureRestriction, "pressure-adapted wearers avoid pressure restriction");
            _test.True(adapted.HasBreathingRestriction, "water-pressure adaptation does not grant breathing");

            adaptedUnit.ReplaceMovementTagsTyped(Array.Empty<StringName>());
            adaptedUnit.EquipmentRitualState = new BattleEquipmentRitualState
            {
                Phase = BattleEquipmentRitualPhase.Active,
                ExpiresAtTu = 100,
                Profile = new EquipmentRitualProfileDefinition
                {
                    UnderwaterBreathing = true,
                },
            };
            var ritualRuntime = new BattleEquipmentRitualRuntime(
                state,
                null,
                null,
                null
            );
            BattleAquaticEnvironmentFacts ritualBreathing =
                BattleAquaticEnvironmentRules.Evaluate(
                    state,
                    adaptedUnit,
                    ritualRuntime.HasActiveUnderwaterBreathing(adaptedUnit, 99)
                );
            _test.True(ritualBreathing.CanBreatheUnderwater, "active ritual breathing satisfies the breathing requirement");
            _test.False(ritualBreathing.HasBreathingRestriction, "active ritual breathing removes only the breathing restriction");
            _test.True(ritualBreathing.HasWaterPressureRestriction, "ritual breathing does not grant water-pressure adaptation");

            BattleAquaticEnvironmentFacts afterRitual =
                BattleAquaticEnvironmentRules.Evaluate(
                    state,
                    adaptedUnit,
                    ritualRuntime.HasActiveUnderwaterBreathing(adaptedUnit, 100)
                );
            _test.True(afterRitual.HasBreathingRestriction, "ending ritual breathing restores the environment restriction");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private void TestMemberGatesAndCrossSetMaximum(
        PartyState party,
        UnitProfessionProgress profession,
        GearSetDefinition set,
        IReadOnlyDictionary<StringName, GearSetDefinition> productionSets
    )
    {
        var cases = new[]
        {
            (ItemId: HeadItemId, RequiredRank: 12),
            (ItemId: MirrorItemId, RequiredRank: 14),
            (ItemId: BadgeItemId, RequiredRank: 15),
        };
        foreach ((StringName itemId, int requiredRank) in cases)
        {
            profession.rank = requiredRank - 1;
            WorldUniqueEquipmentAcquisitionGateResult blocked =
                WorldUniqueEquipmentAcquisitionRules.Evaluate(
                    itemId,
                    party,
                    productionSets,
                    new[] { SetId }
                );
            _test.False(blocked.Satisfied, $"{itemId} should remain sealed below rank {requiredRank}");
            _test.Eq(blocked.RequiredHighestProfessionRank, requiredRank, $"{itemId} reports its exact gate");
            profession.rank = requiredRank;
            _test.True(
                WorldUniqueEquipmentAcquisitionRules.Evaluate(
                    itemId,
                    party,
                    productionSets,
                    new[] { SetId }
                ).Satisfied,
                $"{itemId} should unlock at rank {requiredRank}"
            );
        }

        var stricterSet = new GearSetDefinition(
            "abyss_gazer_cross_set_fixture",
            "Cross-set fixture",
            "Exercises strict maximum aggregation.",
            new[] { HeadItemId },
            HeadItemId,
            16,
            Array.Empty<GearSetThresholdDefinition>()
        );
        var crossSetCatalog = productionSets.ToDictionary(
            pair => pair.Key,
            pair => pair.Value
        );
        crossSetCatalog[stricterSet.GearSetId] = stricterSet;
        profession.rank = 15;
        WorldUniqueEquipmentAcquisitionGateResult crossSetBlocked =
            WorldUniqueEquipmentAcquisitionRules.Evaluate(
                HeadItemId,
                party,
                crossSetCatalog,
                new[] { SetId, stricterSet.GearSetId }
            );
        _test.False(crossSetBlocked.Satisfied, "a lower Abyss baseline must not override a stricter cross-set gate");
        _test.Eq(crossSetBlocked.RequiredHighestProfessionRank, 16, "cross-set aggregation selects the maximum gate");
    }

    private void TestInvalidMemberGateValidation()
    {
        GearSetThresholdImportModel threshold = new(
            "one",
            1,
            "One",
            "Fixture threshold.",
            Array.Empty<string>(),
            Array.Empty<GearSetAttributeModifierImportModel>(),
            Array.Empty<string>()
        );
        var import = new GearSetImportModel(
            "invalid_member_gate_fixture",
            "Invalid gates",
            "Fixture.",
            new[] { "member_a", "member_b" },
            "member_a",
            12,
            new[] { threshold },
            new[]
            {
                new GearSetMemberAcquisitionGateImportModel("unknown_member", 14),
                new GearSetMemberAcquisitionGateImportModel("member_b", 11),
                new GearSetMemberAcquisitionGateImportModel("member_b", 14),
            }
        );
        IReadOnlyList<ContentJsonDiagnostic> diagnostics =
            GearSetContentJsonAuthoringDomain.ValidateDomainLocal(
                new JsonContentEntryContext(
                    "gear_sets",
                    import.GearSetId,
                    "member-gate-fixture.json#invalid_member_gate_fixture",
                    "/entries/0"
                ),
                import
            );
        _test.True(
            diagnostics.Any(value => value.RuleId == GearSetJsonRules.MemberAcquisitionGateItem),
            "unknown member override should reject publication"
        );
        _test.True(
            diagnostics.Any(value => value.RuleId == GearSetJsonRules.DuplicateMemberAcquisitionGate),
            "duplicate member override should reject publication"
        );
        _test.True(
            diagnostics.Any(value => value.RuleId == GearSetJsonRules.MemberAcquisitionGateRank),
            "override below the set baseline should reject publication"
        );
    }

    private void TestShopRefreshAndPurchase(
        GameRuntimeFacade runtime,
        GameSession session,
        PartyState party,
        UnitProfessionProgress profession,
        GearSetDefinition set,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets,
        EquipmentInstanceState mirror
    )
    {
        WorldUniqueEquipmentPoolState pool = CreatePool(mirror);
        var shopDefinition = new SettlementShopDefinition(
            "service_abyss_gazer_gate_test",
            "abyss_gazer_gate_shop",
            "Gate Shop",
            1,
            Array.Empty<SettlementShopItemDefinition>(),
            Array.Empty<SettlementShopItemDefinition>(),
            0,
            100,
            10000
        );
        using var shop = new SettlementShopService(
            new Dictionary<StringName, SettlementShopDefinition>
            {
                [shopDefinition.InteractionScriptId] = shopDefinition,
            }
        );
        shop.SetUniqueOfferRollRangeForTesting((minimum, _) => minimum);
        using var settlementRecord = new GDictionary
        {
            ["settlement_id"] = "abyss_gazer_gate_settlement",
            ["display_name"] = "Gate Settlement",
        };

        profession.rank = 13;
        SettlementShopWindowBuildResult lockedWindow = shop.BuildWindowDataTyped(
            shopDefinition.InteractionScriptId,
            settlementRecord,
            EmptySettlementState(),
            1,
            "",
            session.GetItemDefsTyped(),
            runtime.GetPartyWarehouseService(),
            party.GetGold(),
            session.GetTraitDefsTyped(),
            pool,
            party,
            gearSets,
            new[] { set.GearSetId }
        );
        _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop), 0, "rank-14 mirror stays in reserve during rank-13 refresh");
        _test.True(lockedWindow.StateChanged, "shop refresh still completes while the mirror is sealed");

        profession.rank = 14;
        SettlementShopWindowBuildResult unlockedWindow = shop.BuildWindowDataTyped(
            shopDefinition.InteractionScriptId,
            settlementRecord,
            EmptySettlementState(),
            2,
            "",
            session.GetItemDefsTyped(),
            runtime.GetPartyWarehouseService(),
            party.GetGold(),
            session.GetTraitDefsTyped(),
            pool,
            party,
            gearSets,
            new[] { set.GearSetId }
        );
        _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop), 1, "rank 14 releases the mirror to shop custody");
        _test.True(
            pool.TryGetShopOffer(
                "abyss_gazer_gate_settlement",
                shopDefinition.ShopId,
                MirrorItemId,
                out StringName offeredInstanceId
            ),
            "shop should hold the original mirror instance"
        );

        profession.rank = 13;
        SettlementShopTradeResult blockedPurchase = shop.BuyTyped(
            shopDefinition.InteractionScriptId,
            unlockedWindow.UpdatedSettlementState,
            2,
            session.GetItemDefsTyped(),
            runtime.GetPartyWarehouseService(),
            party,
            MirrorItemId,
            1,
            pool,
            "abyss_gazer_gate_settlement",
            gearSets,
            new[] { set.GearSetId }
        );
        _test.False(blockedPurchase.Success, "purchase submission rechecks the rank-14 member gate");

        profession.rank = 14;
        SettlementShopTradeResult purchase = shop.BuyTyped(
            shopDefinition.InteractionScriptId,
            unlockedWindow.UpdatedSettlementState,
            2,
            session.GetItemDefsTyped(),
            runtime.GetPartyWarehouseService(),
            party,
            MirrorItemId,
            1,
            pool,
            "abyss_gazer_gate_settlement",
            gearSets,
            new[] { set.GearSetId }
        );
        _test.True(purchase.Success, $"rank-14 mirror purchase should succeed: {purchase.Message}");
        _test.True(
            party.warehouse_state.GetNonEmptyEquipmentInstancesTyped().Any(value =>
                value.instance_id == offeredInstanceId && value.item_id == MirrorItemId),
            "purchase transfers the original stable mirror instance"
        );
    }

    private void TestBattleLoot(
        GameRuntimeFacade runtime,
        UnitProfessionProgress profession,
        EquipmentInstanceState badge
    )
    {
        IGameRuntimeBattleLootCommitPort loot = runtime;
        profession.rank = 14;
        runtime.GetActiveWorldRuntimeData().SetUniqueEquipmentPool(CreatePool(badge));
        _test.True(
            loot.TryRollBattleLootEquipment(BadgeItemId, 1, 0, out IReadOnlyList<EquipmentInstanceState> blocked),
            "specified badge loot request should resolve while gated"
        );
        _test.Eq(blocked.Count, 0, "rank-15 badge remains sealed at rank 14");

        profession.rank = 15;
        _test.True(
            loot.TryRollBattleLootEquipment(BadgeItemId, 1, 0, out IReadOnlyList<EquipmentInstanceState> awarded),
            "rank-15 specified badge loot request should resolve"
        );
        _test.True(
            awarded.Count == 1
                && awarded[0].item_id == BadgeItemId
                && awarded[0].instance_id == badge.instance_id,
            "loot transfers the registered stable badge instance"
        );
    }

    private static WorldUniqueEquipmentPoolState CreatePool(
        params EquipmentInstanceState[] instances
    ) => WorldUniqueEquipmentPoolState.CreateNew(
        "abyss_gazer_gate_test_pool",
        instances.Select(value => value.DuplicateState())
    );

    private static WorldMapSettlementStateData EmptySettlementState() =>
        WorldMapSettlementStateData.Create(
            true,
            0,
            Array.Empty<string>(),
            new Dictionary<string, int>(),
            new Dictionary<string, SettlementShopStateData>()
        );

    private static WorldRuntimeData ReadSessionWorldData(GameSession session)
    {
        using GodotProjectionLease<GDictionary> lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
}
