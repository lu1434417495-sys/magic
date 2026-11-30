using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;

public partial class run_p1_audit_fixes_regression : LifecycleTestSceneTree
{
    private const string TempNamePrefix = "p1-audit-fixes";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        RunCase("P1-1 broken and misplaced equipment disabled across all consumers", TestP1_1_BrokenAndMisplacedEquipmentDisabled);
        RunCase("P1-2/3 shop buy refresh rollback and unique warehouse/loot discard", TestP1_2_3_ShopRefreshRollbackAndUniqueDiscard);
        RunCase("P1-4 gear set usage anchor validation and per_battle ownership", TestP1_4_GearSetUsageAnchorAndPerBattleOwnership);
        RunCase("P1-5 period remaining uses accuracy", TestP1_5_PeriodRemainingUsesAccuracy);
        RunCase("P1-6 shared battle rules free of hardcoded set names and flavor", TestP1_6_SharedBattleRulesDataDriven);
        RunCase("P1-7 binding profile bag and dead fact cleanup", TestP1_7_BindingProfileBagAndDeadFacts);
        RequestTestExit(_test.Finish("P1 audit fixes regression"));
    }

    private void RunCase(string name, Action test)
    {
        try
        {
            test?.Invoke();
        }
        catch (Exception exception)
        {
            _test.Fail($"{name} threw {exception.GetType().Name}: {exception.Message}\n{exception.StackTrace}");
        }
    }

    private static EquipmentState BuildSingleSlotEquipment(
        StringName slotId,
        StringName itemId,
        StringName instanceId,
        int currentDurability
    )
    {
        var equipment = new EquipmentState();
        EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(itemId, instanceId);
        instance.current_durability = currentDurability;
        equipment.SetEquippedEntry(slotId, itemId, new[] { slotId }, instance);
        return equipment;
    }

    private static BattleEffectiveTraitProjection CloneProjectionWithSourceId(
        EffectiveTraitSet src,
        StringName newSourceId
    )
    {
        List<BattleEffectiveTraitInstanceState> original = src.ToBattleEffectiveInstances();
        var remapped = new List<BattleEffectiveTraitInstanceState>(original.Count);
        foreach (BattleEffectiveTraitInstanceState inst in original)
        {
            BattleEffectiveTraitInstanceState copy = inst.DuplicateState();
            copy.source_id = newSourceId;
            remapped.Add(copy);
        }
        return new BattleEffectiveTraitProjection(remapped);
    }

    private void TestP1_1_BrokenAndMisplacedEquipmentDisabled()
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        IReadOnlyDictionary<StringName, ItemDefinition> items = content.Items;
        IReadOnlyDictionary<StringName, TraitDefinition> traits = content.Traits;
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets = content.GearSets;
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
            content.EquipmentAbilityBindings;

        ItemDefinition headItem = items.Values.FirstOrDefault(item =>
            item != null
            && item.IsEquipment()
            && item.EquipmentSlotIds.Count == 1
            && item.EquipmentSlotIds[0] == "head"
            && item.TraitIds.Count > 0
            && item.AttributeModifiers.Count > 0
            && bindings.Values.Any(b => item.TraitIds.Contains(b.TraitId))
        );
        _test.True(headItem != null, "P1-1: found production head equipment with fixed traits, attributes, and ability binding.");
        if (headItem == null)
            return;

        EquipmentState intactEq = BuildSingleSlotEquipment("head", headItem.ItemId, "inst_intact", 10);
        EquipmentState brokenEq = BuildSingleSlotEquipment("head", headItem.ItemId, "inst_broken", 0);
        EquipmentState misplacedEq = BuildSingleSlotEquipment("body", headItem.ItemId, "inst_misplaced", 10);

        _test.True(
            EquipmentRules.IsActiveEquipmentEntry("head", intactEq, intactEq.GetEntry("head"), headItem),
            "P1-1: intact head item in head slot is active."
        );
        _test.False(
            EquipmentRules.IsActiveEquipmentEntry("head", brokenEq, brokenEq.GetEntry("head"), headItem),
            "P1-1: durability-0 item is inactive."
        );
        _test.False(
            EquipmentRules.IsActiveEquipmentEntry("body", misplacedEq, misplacedEq.GetEntry("body"), headItem),
            "P1-1: head item placed in body slot is inactive."
        );

        EffectiveTraitSet CollectTraits(EquipmentState eq)
        {
            var gateway = new SimpleTraitGateway(eq, items);
            var service = new CharacterTraitService(traits.Values, gateway, gearSets);
            return service.BuildEffectiveTraits("hero", eq);
        }

        EffectiveTraitSet intactTraits = CollectTraits(intactEq);
        EffectiveTraitSet brokenTraits = CollectTraits(brokenEq);
        EffectiveTraitSet misplacedTraits = CollectTraits(misplacedEq);
        _test.True(intactTraits.Instances.Count > 0, "P1-1: intact equipment projects fixed traits.");
        _test.Eq(brokenTraits.Instances.Count, 0, "P1-1: broken equipment must not project traits.");
        _test.Eq(misplacedTraits.Instances.Count, 0, "P1-1: misplaced equipment must not project traits.");

        var partyEquipmentService = new PartyEquipmentService();
        partyEquipmentService.Setup(new PartyState(), items);
        IReadOnlyList<AttributeModifierDefinition> intactAttrs = partyEquipmentService.BuildAttributeModifiersTyped(intactEq);
        IReadOnlyList<AttributeModifierDefinition> brokenAttrs = partyEquipmentService.BuildAttributeModifiersTyped(brokenEq);
        IReadOnlyList<AttributeModifierDefinition> misplacedAttrs = partyEquipmentService.BuildAttributeModifiersTyped(misplacedEq);
        _test.True(intactAttrs.Count > 0, "P1-1: intact equipment projects attribute modifiers.");
        _test.Eq(brokenAttrs.Count, 0, "P1-1: broken equipment must not project attribute modifiers.");
        _test.Eq(misplacedAttrs.Count, 0, "P1-1: misplaced equipment must not project attribute modifiers.");

        var intactUnit = BattleTestFixture.BuildUnit("u_intact", "ally", new Vector2I(1, 1));
        intactUnit.SetEquipmentView(intactEq);
        new BattleEffectiveTraitProjection(intactTraits.ToBattleEffectiveInstances()).ApplyTo(intactUnit);

        var brokenUnit = BattleTestFixture.BuildUnit("u_broken", "ally", new Vector2I(1, 2));
        brokenUnit.SetEquipmentView(brokenEq);
        CloneProjectionWithSourceId(intactTraits, "inst_broken").ApplyTo(brokenUnit);

        var misplacedUnit = BattleTestFixture.BuildUnit("u_misplaced", "ally", new Vector2I(1, 3));
        misplacedUnit.SetEquipmentView(misplacedEq);
        CloneProjectionWithSourceId(intactTraits, "inst_misplaced").ApplyTo(misplacedUnit);

        BattleEquipmentAbilityProjectionResult intactProj =
            BattleEquipmentAbilityProjectionService.ProjectPlayerPersistent(
                intactUnit, bindings, traits, items, gearSets);
        BattleEquipmentAbilityProjectionResult brokenProj =
            BattleEquipmentAbilityProjectionService.ProjectPlayerPersistent(
                brokenUnit, bindings, traits, items, gearSets);
        BattleEquipmentAbilityProjectionResult misplacedProj =
            BattleEquipmentAbilityProjectionService.ProjectPlayerPersistent(
                misplacedUnit, bindings, traits, items, gearSets);

        _test.True(intactProj.Sources.Count > 0, "P1-1: intact equipment projects battle ability sources.");
        _test.Eq(brokenProj.Sources.Count, 0, "P1-1: broken equipment must not project battle ability sources.");
        _test.Eq(misplacedProj.Sources.Count, 0, "P1-1: misplaced equipment must not project battle ability sources.");

        EquipmentAbilityBindingDefinition explorationBinding = bindings.Values.FirstOrDefault(b =>
            b.GetProfiles<EquipmentExplorationModifierDefinition>().Count > 0);
        ItemDefinition explorationItem = explorationBinding == null ? null : items.Values.FirstOrDefault(item =>
            item != null
            && item.IsEquipment()
            && item.EquipmentSlotIds.Count == 1
            && item.TraitIds.Contains(explorationBinding.TraitId));
        if (explorationItem != null)
        {
            StringName slot = explorationItem.EquipmentSlotIds[0];
            StringName wrongSlot = slot == "head" ? "body" : "head";
            EquipmentState expIntact = BuildSingleSlotEquipment(slot, explorationItem.ItemId, "exp_ok", 10);
            EquipmentState expBroken = BuildSingleSlotEquipment(slot, explorationItem.ItemId, "exp_broken", 0);
            EquipmentState expMisplaced = BuildSingleSlotEquipment(wrongSlot, explorationItem.ItemId, "exp_wrong", 10);

            EffectiveTraitSet okTraits = CollectTraits(expIntact);
            var okProjection = new BattleEffectiveTraitProjection(okTraits.ToBattleEffectiveInstances());
            BattleEffectiveTraitProjection brokenProjection = CloneProjectionWithSourceId(okTraits, "exp_broken");
            BattleEffectiveTraitProjection misplacedProjection = CloneProjectionWithSourceId(okTraits, "exp_wrong");

            EquipmentExplorationModifierSnapshot okSum = EquipmentExplorationModifierResolver.Resolve(
                okProjection, expIntact, bindings, traits, items);
            EquipmentExplorationModifierSnapshot brokenSum = EquipmentExplorationModifierResolver.Resolve(
                brokenProjection, expBroken, bindings, traits, items);
            EquipmentExplorationModifierSnapshot misplacedSum = EquipmentExplorationModifierResolver.Resolve(
                misplacedProjection, expMisplaced, bindings, traits, items);

            _test.True(
                okSum.AbilityCheckBonuses.Count > 0 || okSum.HasWeatherForecast,
                "P1-1: intact exploration equipment resolves active exploration modifiers."
            );
            _test.True(
                brokenSum.AbilityCheckBonuses.Count == 0 && !brokenSum.HasWeatherForecast,
                "P1-1: broken exploration equipment resolves zero modifiers."
            );
            _test.True(
                misplacedSum.AbilityCheckBonuses.Count == 0 && !misplacedSum.HasWeatherForecast,
                "P1-1: misplaced exploration equipment resolves zero modifiers."
            );
        }
    }

    private void TestP1_2_3_ShopRefreshRollbackAndUniqueDiscard()
    {
        const string tempName = TempNamePrefix + "-p1-2-3";
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string ownedDirectory = null;
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            GameSessionPersistenceOptions options =
                GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(tempName, out ownedDirectory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "P1-2/3: CreateNewSave succeeds.");
            if (!session.HasActiveWorld())
                return;

            PartyState party = session.GetPartyState();
            party.gold = 0;
            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            WorldRuntimeData activeWorld = runtime.GetActiveWorldRuntimeData();
            WorldUniqueEquipmentPoolState pool = activeWorld?.UniqueEquipmentPool;
            _test.True(pool != null, "P1-2/3: active world has unique equipment pool.");
            if (pool == null)
                return;

            GearSetDefinition randomSet = content.GearSets.Values.FirstOrDefault(s =>
                s != null && s.AllowRandomAcquisition && s.MemberItemIds.Count > 0
                && pool.TryPeekReserveByItem(s.MemberItemIds[0], out _));
            GearSetDefinition protectedSet = content.GearSets.Values.FirstOrDefault(s =>
                s != null && !s.AllowRandomAcquisition && s.MemberItemIds.Count > 0
                && pool.TryPeekReserveByItem(s.MemberItemIds[0], out _));
            _test.True(randomSet != null && protectedSet != null, "P1-2/3: found both random-acquisition and protected unique sets in Reserve.");
            if (randomSet == null || protectedSet == null)
                return;

            StringName randomItemId = randomSet.MemberItemIds[0];
            StringName protectedItemId = protectedSet.MemberItemIds[0];

            // P1-2: SettlementShopService.BuyTyped must roll back uniqueEquipmentPool on refresh + buy failure.
            WorldMapSettlementRecordData settlementRecord = activeWorld.Settlements.FirstOrDefault();
            _test.True(settlementRecord != null, "P1-2: active world has at least one settlement.");
            if (settlementRecord != null)
            {
                WorldUniqueEquipmentPoolState poolCopy = pool.DuplicateState();
                int reserveBefore = poolCopy.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve);
                int shopBefore = poolCopy.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop);
                SettlementShopService shopService = runtime._settlement_command_handler._shop_service;
                shopService.SetUniqueOfferRollRangeForTesting((min, _) => min);
                try
                {
                    SettlementShopTradeResult failedBuy = shopService.BuyTyped(
                        "service_local_trade",
                        WorldMapSettlementStateData.CreateDefault(visited: true),
                        currentWorldStep: 100_000,
                        content.Items,
                        runtime.GetPartyWarehouseService(),
                        party,
                        "nonexistent_item_id",
                        quantity: 1,
                        uniqueEquipmentPool: poolCopy,
                        settlementId: settlementRecord.SettlementId,
                        gearSetDefinitions: content.GearSets,
                        questDefinitions: content.Quests,
                        enemyTemplates: content.EnemyTemplates
                    );
                    _test.False(failedBuy.Success, "P1-2: buying missing item after refresh must fail.");
                }
                finally
                {
                    shopService.SetUniqueOfferRollRangeForTesting(null);
                }
                _test.Eq(
                    poolCopy.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve),
                    reserveBefore,
                    "P1-2: failed BuyTyped must roll back uniqueEquipmentPool Reserve count."
                );
                _test.Eq(
                    poolCopy.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop),
                    shopBefore,
                    "P1-2: failed BuyTyped must not leak any unique items into LocationKind.Shop."
                );
            }

            // P1-3: Warehouse discard blocks allow_random_acquisition:false unique items
            // and returns allow_random_acquisition:true unique items to Reserve.
            _test.True(
                pool.TryTakeReserveByItem(randomItemId, out EquipmentInstanceState claimedRandomInstance)
                && claimedRandomInstance != null,
                "P1-3: claimed random unique item from Reserve."
            );
            _test.True(
                pool.TryTakeReserveByItem(protectedItemId, out EquipmentInstanceState claimedProtectedInstance)
                && claimedProtectedInstance != null,
                "P1-3: claimed protected unique item from Reserve."
            );

            PartyWarehouseService warehouseService = runtime.GetPartyWarehouseService();
            warehouseService.AddEquipmentInstanceTyped(claimedRandomInstance);
            warehouseService.AddEquipmentInstanceTyped(claimedProtectedInstance);
            session.SetPartyState(party);
            session.SetWorldData(activeWorld);

            WarehouseDiscardMutationResult protDiscard = ((IGameRuntimeWarehousePort)runtime).DiscardOneAndStage(
                protectedItemId,
                claimedProtectedInstance.instance_id
            );
            _test.False(protDiscard.Success, "P1-3: warehouse must reject discarding non-random unique equipment.");
            _test.Eq(
                protDiscard.FailureKind,
                WarehouseDiscardFailureKind.UniqueEquipmentCannotDiscard,
                "P1-3: rejection uses UniqueEquipmentCannotDiscard failure kind."
            );
            _test.False(
                runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.TryPeekReserveByItem(protectedItemId, out _),
                "P1-3: rejected discard keeps protected item owned (not returned to Reserve)."
            );

            ((IGameRuntimeWarehousePort)runtime).OpenWarehouse("test");
            var randomDiscard = runtime.CommandWarehouseDiscardOneTyped(
                randomItemId,
                claimedRandomInstance.instance_id
            );
            _test.True(randomDiscard.Ok, $"P1-3: warehouse discard of random-acquisition unique succeeds ({randomDiscard.Message}).");
            _test.True(
                runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.TryPeekReserveByItem(randomItemId, out EquipmentInstanceState returnedInstance)
                && returnedInstance != null
                && returnedInstance.instance_id == claimedRandomInstance.instance_id,
                "P1-3: discarding owned random-acquisition unique equipment returns exact instance to Reserve."
            );

            // BattleLootSettlementService must also block discarding protected unique items.
            PendingBattleLootEntryState dropEntry = PendingBattleLootEntryState.CreateStack(
                "drop_1",
                PendingBattleLootOriginKind.BattleLoot,
                "enemy_1",
                "Test Enemy",
                "potion_small_hp",
                1
            );
            PendingBattleLootState pendingLoot = PendingBattleLootState.Create("test_battle", new[] { dropEntry });
            BattleLootSettlementOutcome lootOutcome = BattleLootSettlementService.Apply(
                warehouseService,
                pendingLoot,
                new StringName[] { "drop_1" },
                new[] { new BattleLootDiscardRef(protectedItemId, claimedProtectedInstance.instance_id) },
                content.GearSets
            );
            _test.False(lootOutcome.Ok, "P1-3: BattleLootSettlementService blocks discarding non-random unique equipment.");
            _test.Eq(
                lootOutcome.ErrorCode,
                BattleLootSettlementService.ErrorDiscardUniqueProtected,
                "P1-3: BattleLootSettlementService returns ErrorDiscardUniqueProtected."
            );
        }
        finally
        {
            try { runtime?.Dispose(); } catch { }
            try
            {
                if (session?.HasActiveWorld() == true)
                    session.UnloadActiveWorld();
            }
            catch { }
            try { session?.Dispose(); } catch { }
            try { GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(tempName, ownedDirectory); } catch { }
        }
    }

    private void TestP1_4_GearSetUsageAnchorAndPerBattleOwnership()
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();

        _test.True(
            content.EquipmentAbilityBindings.TryGetValue("binding.gear_set.death_reaper.6.harvest_mark", out var reaperBinding)
            && reaperBinding.GrantedActions.Any(g =>
                g.GrantedActionId == "grant.death_reaper.6.harvest_mark"
                && g.UsageOwnerKind == EquipmentAbilityUsageOwnerKind.GearSetBattle
                && g.UsageGroupId != ""),
            "P1-4: death_reaper_set 6/8 harvest_mark declares usage_owner_kind=gear_set_battle with explicit usage_group_id."
        );
        _test.True(
            content.EquipmentAbilityBindings.TryGetValue("binding.gear_set.blood_knight.6.blood_frenzy", out var bkBinding)
            && bkBinding.GrantedActions.Any(g =>
                g.GrantedActionId == "grant.blood_knight.blood_frenzy"
                && g.UsageOwnerKind == EquipmentAbilityUsageOwnerKind.GearSetBattle
                && g.UsageGroupId != ""),
            "P1-4: blood_knight_set 6/6 blood_frenzy declares usage_owner_kind=gear_set_battle with explicit usage_group_id."
        );

        ItemDefinition MakeArmor(string id, string slot) =>
            new TestItemDefinitionBuilder
            {
                item_id = id,
                display_name = id,
                CategoryKind = ItemCategoryKind.Equipment,
                EquipmentTypeKind = ItemEquipmentTypeKind.Armor,
                is_stackable = false,
                max_stack = 1,
                equipment_slot_ids = new Godot.Collections.Array<string> { slot },
            }.ToDefinition();

        var testItems = new Dictionary<StringName, ItemDefinition>
        {
            ["test_anchor_a"] = MakeArmor("test_anchor_a", "head"),
            ["test_anchor_b"] = MakeArmor("test_anchor_b", "body"),
            ["test_anchor_c"] = MakeArmor("test_anchor_c", "hands"),
        };

        TraitDefinition MakeTrait(StringName traitId) => new(
            traitId,
            traitId.ToString(),
            traitId.ToString(),
            new StringName[] { "equipment_ability" },
            new StringName[] { "gear_set_threshold" },
            "equipment_ability",
            "passive",
            "unique_by_trait",
            "none",
            "none",
            "",
            0,
            0,
            Array.Empty<AttributeModifierDefinition>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<TraitDamageResistanceEntryDefinition>(),
            Array.Empty<TraitSaveBonusEntryDefinition>(),
            Array.Empty<TraitSaveTagBonusEntryDefinition>(),
            Array.Empty<TraitPassiveStatusEffectDefinition>(),
            Array.Empty<TraitRollValueSchemaEntryDefinition>()
        );

        var testTraits = new Dictionary<StringName, TraitDefinition>
        {
            ["test_trait_month_fatal"] = MakeTrait("test_trait_month_fatal"),
            ["test_trait_month_reaction"] = MakeTrait("test_trait_month_reaction"),
            ["test_trait_per_battle_swap"] = MakeTrait("test_trait_per_battle_swap"),
        };
        var testBindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            ["b.month_fatal"] = new()
            {
                BindingId = "b.month_fatal",
                TraitId = "test_trait_month_fatal",
                FatalIntercepts = new[]
                {
                    new EquipmentFatalInterceptDefinition
                    {
                        InterceptId = "fatal.month",
                        UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldMonth,
                        MaxAttemptsPerPeriod = 1,
                    },
                },
            },
            ["b.month_reaction"] = new()
            {
                BindingId = "b.month_reaction",
                TraitId = "test_trait_month_reaction",
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "react.month",
                        OnceScope = "per_world_month",
                    },
                },
            },
            ["b.per_battle_swap"] = new()
            {
                BindingId = "b.per_battle_swap",
                TraitId = "test_trait_per_battle_swap",
                GrantedActions = new[]
                {
                    new EquipmentGrantedActionDefinition
                    {
                        GrantedActionId = "grant.swap",
                        GrantedKind = EquipmentGrantedActionKind.Skill,
                        SkillId = "basic_attack",
                        UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
                        UsageOwnerKind = EquipmentAbilityUsageOwnerKind.EquipmentInstance,
                        MaxUsesPerPeriod = 1,
                    },
                },
            },
        };

        GearSetDefinition BuildPartialSet(StringName setId, StringName traitId) => new(
            setId,
            setId.ToString(),
            "test",
            new StringName[] { "test_anchor_a", "test_anchor_b", "test_anchor_c" },
            "test_anchor_a",
            0,
            new[]
            {
                new GearSetThresholdDefinition(
                    "two_piece",
                    2,
                    "Two",
                    "Two",
                    Array.Empty<StringName>(),
                    Array.Empty<AttributeModifierDefinition>(),
                    new[] { traitId }
                ),
            }
        );

        IReadOnlyList<string> errMonthFatal = GearSetContentRegistry.ValidateDefinitionsTyped(
            new Dictionary<StringName, GearSetDefinition> { ["set_month_fatal"] = BuildPartialSet("set_month_fatal", "test_trait_month_fatal") },
            testItems, testTraits, testBindings);
        _test.True(errMonthFatal.Count > 0, "P1-4: GearSetContentRegistry rejects pre-full-set PerWorldMonth fatal intercept without mandatory anchor.");

        IReadOnlyList<string> errMonthReact = GearSetContentRegistry.ValidateDefinitionsTyped(
            new Dictionary<StringName, GearSetDefinition> { ["set_month_react"] = BuildPartialSet("set_month_react", "test_trait_month_reaction") },
            testItems, testTraits, testBindings);
        _test.True(errMonthReact.Count > 0, "P1-4: GearSetContentRegistry rejects pre-full-set PerWorldMonth reaction once_scope without mandatory anchor.");

        IReadOnlyList<string> errSwap = GearSetContentRegistry.ValidateDefinitionsTyped(
            new Dictionary<StringName, GearSetDefinition> { ["set_per_battle_swap"] = BuildPartialSet("set_per_battle_swap", "test_trait_per_battle_swap") },
            testItems, testTraits, testBindings);
        _test.True(errSwap.Count > 0, "P1-4: GearSetContentRegistry rejects pre-full-set instance-anchored per_battle grant without gear_set_battle.");
    }

    private void TestP1_5_PeriodRemainingUsesAccuracy()
    {
        var battleState = new BattleState();
        var unit = BattleTestFixture.BuildUnit("u_period", "ally", new Vector2I(1, 1));
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetRemainingPeriodUses(
                unit, "inst_1", "predet_pool", EquipmentAbilityUsagePeriodKind.PerBattle, 2, worldStep: 0, battleState),
            2,
            "P1-5: PerBattle remaining uses starts at maximum."
        );
        battleState.TryCommitEquipmentPeriodUse("inst_1", "predet_pool", 2);
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetRemainingPeriodUses(
                unit, "inst_1", "predet_pool", EquipmentAbilityUsagePeriodKind.PerBattle, 2, worldStep: 0, battleState),
            1,
            "P1-5: PerBattle remaining uses decrements via BattleState (not persistent EquipmentInstanceState)."
        );
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetRemainingPeriodUses(
                unit, "missing_inst", "daily_pool", EquipmentAbilityUsagePeriodKind.PerWorldDay, 1, worldStep: 0, battleState),
            0,
            "P1-5: missing equipment instance returns 0 remaining persistent period uses."
        );
    }

    private void TestP1_6_SharedBattleRulesDataDriven()
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();

        var unit = BattleTestFixture.BuildUnit("u_spatial", "ally", new Vector2I(1, 1));
        unit.EquipmentSpatialState.AuraGrants["grant_1"] = new BattleSpatialAuraGrant(
            "source_unit",
            "source_key",
            ExpiresAtTu: 100,
            StatusId: "status_custom_shelter"
        );
        _test.Eq(
            BattleEquipmentSpatialRules.ResolveForceShelterSourceId(unit, now: 10),
            new StringName("status_custom_shelter"),
            "P1-6: spatial shelter source ID is resolved from active grant StatusId."
        );
        _test.False(
            BattleEquipmentSpatialRules.ResolveForceShelterSourceId(null, now: 0).ToString().Contains("void_walker", StringComparison.OrdinalIgnoreCase),
            "P1-6: fallback spatial shelter source ID does not hardcode void_walker."
        );
        _test.False(
            BattleEquipmentSpatialRules.ResolveActiveFormSourceId(null, now: 0).ToString().Contains("void_walker", StringComparison.OrdinalIgnoreCase),
            "P1-6: fallback spatial form source ID does not hardcode void_walker."
        );
        _test.False(
            BattleEquipmentSpatialRules.ResolveActivePhaseSourceId(null, now: 0).ToString().Contains("void_walker", StringComparison.OrdinalIgnoreCase),
            "P1-6: fallback spatial phase source ID does not hardcode void_walker."
        );

        BattlePreparedMovementPlan plan = BattlePreparedMovementRules.BuildPlan(
            null, null, null, Vector2I.Zero, observed: true);
        _test.False(plan.Allowed, "P1-6: null prepared movement plan is disallowed.");
        _test.False(
            plan.Message.Contains("登船", StringComparison.Ordinal),
            $"P1-6: BattlePreparedMovementRules message must not hardcode pirate flavor (actual: {plan.Message})."
        );

        _test.True(
            content.EquipmentAbilityBindings.TryGetValue("binding.gear_set.silvermoon_ranger.9.moon_mark", out var moonMark)
            && moonMark.GetProfiles<EquipmentRangedModifierDefinition>().Any(m => m.MarkDisplayLabel == "月标"),
            "P1-6: silvermoon 9-piece projects data-driven mark_display_label."
        );
        _test.True(
            content.EquipmentAbilityBindings.TryGetValue("binding.gear_set.silvermoon_ranger.10.full_moon_hunt", out var moonVolley)
            && moonVolley.GetProfiles<EquipmentRangedModifierDefinition>().Any(m => m.VolleyDisplayLabel == "月神齐射"),
            "P1-6: silvermoon 10-piece projects data-driven volley_display_label."
        );
    }

    private void TestP1_7_BindingProfileBagAndDeadFacts()
    {
        PropertyInfo[] props = typeof(EquipmentAbilityBindingDefinition).GetProperties(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        _test.True(
            props.Length <= 20,
            $"P1-7: EquipmentAbilityBindingDefinition top-level properties reduced to core contract + Profiles bag (actual={props.Length})."
        );
        _test.False(
            EquipmentAbilityClosedVocabulary.IsKnownFactId("skill_moved_target_count"),
            "P1-7: dead fact skill_moved_target_count removed from closed vocabulary."
        );
        _test.False(
            EquipmentAbilityClosedVocabulary.IsKnownFactId("entered_unit_id"),
            "P1-7: dead fact entered_unit_id removed from closed vocabulary."
        );
    }

    private sealed class SimpleTraitGateway : CharacterTraitService.ICharacterTraitGateway
    {
        private readonly PartyMemberState _member = new() { member_id = "hero", display_name = "Hero" };
        private readonly EquipmentState _equipment;
        private readonly IReadOnlyDictionary<StringName, ItemDefinition> _items;

        internal SimpleTraitGateway(EquipmentState equipment, IReadOnlyDictionary<StringName, ItemDefinition> items)
        {
            _equipment = equipment;
            _items = items;
        }

        public OriginDefinition GetOriginDefForTraitAggregation(StringName memberId) => null;
        public RaceDefinition GetRaceDefForTraitAggregation(StringName memberId) => null;
        public SubraceDefinition GetSubraceDefForTraitAggregation(StringName memberId) => null;
        public BloodlineDefinition GetBloodlineDefForTraitAggregation(StringName memberId) => null;
        public BloodlineStageDefinition GetBloodlineStageDefForTraitAggregation(StringName memberId) => null;
        public AscensionDefinition GetAscensionDefForTraitAggregation(StringName memberId) => null;
        public AscensionStageDefinition GetAscensionStageDefForTraitAggregation(StringName memberId) => null;
        public PartyMemberState GetMemberStateForTraitAggregation(StringName memberId) => memberId == _member.member_id ? _member : null;
        public EquipmentState GetEquipmentStateForTraitAggregation(StringName memberId) => memberId == _member.member_id ? _equipment : null;
        public ItemDefinition GetItemDefForTraitAggregation(StringName itemId) => _items.TryGetValue(itemId, out var def) ? def : null;
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsForTraitAggregation() => _items;
    }
}
