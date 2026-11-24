using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Controlled runtime contract coverage: real production offers, encounter spawning,
// roster projection, defeat-loot collection, victory events, claim and disk reload.
// Fixed test damage drives real deaths; this does not establish difficulty or a played journey.
public partial class run_sets_31_40_quest_loot_regression : LifecycleTestSceneTree
{
    private const string TempName = "sets-31-40-quest-loot";
    private static readonly string[] SetKeys =
    {
        "wind_whisperer", "wave_walker", "earthquake_seer", "night_bard", "white_raven",
        "red_fox", "green_viper", "golden_butterfly", "amethyst_psychic", "black_iron_warlock",
    };
    private static readonly int[] HuntLevels = { 8, 11, 14, 17, 20 };
    private static readonly int[] MemberOrder = { 0, 1, 2, 3, 9, 4, 5, 6, 7, 8 };
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string directory = null;
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            AssertProductionAcquisitionGraph(content);
            var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(TempName, out directory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq((Error)session.CreateNewSave("small"), Error.Ok, "Create an isolated production world with land outside the starting protection area.");
            if (!session.HasActiveWorld()) return;
            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            PartyState party = runtime.GetPartyState();
            // Only the already-completed tutorial and storage capacity are fixture setup;
            // no set item is inserted and no profession rank is changed.
            party.AddCompletedQuestId("tutorial_wolf_alpha");
            party.GetMemberState(party.GetResolvedMainCharacterMemberId()).progression
                .unit_base_attributes.custom_stats["storage_space"] = 128;
            runtime.GetCharacterManagement().SetPartyState(party);
            WorldMapSettlementRecordData town = FindContractSettlement(runtime, content.Quests["wind_whisperer_hunt_1"]);
            _test.True(town != null, "The real generated world contains a listed settlement with a contract board.");
            if (town == null) return;
            EnterContractSettlement(runtime, town);
            var originals = runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.SnapshotInstances()
                .Where(value => SetKeys.Any(key => content.GearSets[key + "_set"].MemberItemIds.Contains(value.item_id)))
                .ToDictionary(value => value.item_id, value => value.instance_id);
            _test.Eq(originals.Count, 100, "A real new world owns exactly one original for each batch item.");
            AssertRandomChannelsExcludeHuntOriginals(runtime, content, originals.Keys.ToHashSet());

            using var rosterBuilder = new EncounterRosterBuilder();
            rosterBuilder.Setup(content.BattleEncounters, content.EncounterRosters, content.EnemyTemplates, "basic_attack");
            foreach (string key in SetKeys)
            {
                for (int stage = 1; stage <= 5; stage++)
                {
                    StringName questId = $"{key}_hunt_{stage}";
                    QuestDefinition quest = content.Quests[questId];
                    EnterContractSettlement(runtime, town);
                    RuntimeCommandResult accepted = runtime.CommandAcceptQuestTyped(questId, false);
                    _test.True(accepted.Ok, $"{questId}: a real listed contract can be accepted. {accepted.Message}");
                    if (!accepted.Ok) return;
                    _test.False(runtime.CommandAcceptQuestTyped(questId, false).Ok, $"{questId}: accepting twice is refused.");
                    EncounterAnchorData anchor = runtime._world_map_data_context.GetEncounterAnchorById(QuestEncounterIdentity.BuildStableAnchorId(questId));
                    _test.True(anchor != null && !anchor.is_cleared, $"{questId}: acceptance creates a live map encounter.");
                    if (anchor == null) return;
                    CompleteControlledHunt(runtime, content, rosterBuilder, quest, anchor);
                    if (!runtime.GetPartyState().HasClaimableQuest(questId)) return;
                    EnterContractSettlement(runtime, town);
                    if (key == SetKeys[0] && stage == 1)
                        AssertClaimRollback(session, runtime, quest, originals);
                    RuntimeCommandResult claimed = runtime.CommandClaimQuestTyped(questId);
                    _test.True(claimed.Ok, $"{questId}: official claim transfers the reserved quest reward. {claimed.Message}");
                    if (!claimed.Ok) return;
                    _test.False(runtime.CommandClaimQuestTyped(questId).Ok, $"{questId}: repeated claims cannot give a second item.");
                    _test.False(runtime.CommandAcceptQuestTyped(questId, false).Ok, $"{questId}: completed contracts cannot restart.");
                    GearSetDefinition set = content.GearSets[key + "_set"];
                    foreach (StringName itemId in MemberOrder.Skip((stage - 1) * 2).Take(2).Select(index => set.MemberItemIds[index]))
                    {
                        EquipmentInstanceState[] owned = runtime.GetPartyState().warehouse_state.GetNonEmptyEquipmentInstancesTyped()
                            .Where(value => value.item_id == itemId).ToArray();
                        _test.Eq(owned.Length, 1, $"{itemId}: monster and quest routes each award exactly one item.");
                        if (owned.Length == 1)
                            _test.Eq(owned[0].instance_id, originals[itemId], $"{itemId}: the awarded item is the original world instance.");
                    }
                }
            }
            string saveId = session.GetActiveSaveId();
            runtime.Dispose(); runtime = null;
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "Reload the durably committed party and unique pool.");
            runtime = new GameRuntimeFacade(); runtime.Setup(session);
            EquipmentInstanceState[] reloaded = runtime.GetPartyState().warehouse_state.GetNonEmptyEquipmentInstancesTyped()
                .Where(value => originals.ContainsKey(value.item_id)).ToArray();
            _test.Eq(reloaded.Length, 100, "All one hundred acquired original items survive disk reload.");
            _test.Eq(reloaded.Select(value => value.instance_id).Distinct().Count(), 100, "Reload contains no duplicate physical identities.");
            foreach (EquipmentInstanceState item in reloaded)
                _test.Eq(item.instance_id, originals[item.item_id], $"{item.item_id}: disk reload retains its original identity.");
            _test.False(runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.SnapshotInstances().Any(value => originals.ContainsKey(value.item_id)),
                "Claimed originals are absent from the reloaded reserve.");
            foreach (string key in SetKeys)
                for (int stage = 1; stage <= 5; stage++)
                    _test.True(runtime.GetPartyState().HasCompletedQuest($"{key}_hunt_{stage}"), "Reload retains the terminal claimed quest state.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            Cleanup(() => { if (session != null) session.fail_payload_write = false; });
            Cleanup(() => runtime?.Dispose());
            Cleanup(() => { if (session?.HasActiveWorld() == true) session.UnloadActiveWorld(); });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempName, directory));
            RequestTestExit(_test.Finish("Sets 31-40 quest and monster loot regression"));
        }
        void Cleanup(Action action) { try { action(); } catch (Exception exception) { _test.Fail(exception.ToString()); } }
    }

    private void AssertProductionAcquisitionGraph(ContentSnapshot content)
    {
        var awarded = new HashSet<StringName>();
        foreach (string key in SetKeys)
        {
            GearSetDefinition set = content.GearSets[key + "_set"];
            for (int stage = 1; stage <= 5; stage++)
            {
                StringName questId = $"{key}_hunt_{stage}";
                QuestDefinition quest = content.Quests[questId];
                _test.Eq(quest.ProviderInteractionId, new StringName("service_contract_board"), $"{questId}: uses the real contract provider.");
                _test.True(QuestListingScopeRules.IsListed(quest, "small", "template_town"), $"{questId}: listed at a production town.");
                _test.False(quest.IsRepeatable, $"{questId}: one-time unique reward.");
                _test.True(quest.CanRestartAfterFailure, $"{questId}: failure does not permanently strand its unique reward.");
                _test.Eq(quest.AcceptRequirements.Single().QuestId, new StringName(stage == 1 ? "tutorial_wolf_alpha" : $"{key}_hunt_{stage - 1}"),
                    $"{questId}: requires the previous claimed milestone.");
                QuestObjectiveDefinition objective = quest.Objectives.Single();
                _test.Eq(objective.ObjectiveKind, QuestObjectiveKind.EncounterSuccess, $"{questId}: requires whole bound encounter victory.");
                BattleEncounterDefinition encounter = content.BattleEncounters[objective.EncounterProfileId];
                WildEncounterRosterDefinition roster = content.EncounterRosters[encounter.RosterProfileId];
                IReadOnlyList<WildEncounterRosterUnitEntryDefinition> units = roster.GetStageUnitEntries(objective.EncounterGrowthStage);
                _test.Eq(units.Sum(value => value.Count), 3, $"{questId}: one guardian and two guards are reachable through the roster.");
                var drops = units.SelectMany(unit => content.EnemyTemplates[unit.TemplateId].DropEntries).ToArray();
                _test.Eq(drops.Length, 1, $"{questId}: precisely one explicit unique monster drop.");
                if (drops.Length == 1)
                {
                    _test.Eq(drops[0].ItemId, set.MemberItemIds[MemberOrder[(stage - 1) * 2]], $"{questId}: the monster carries the intended member.");
                    _test.Eq(drops[0].DropType, new StringName("random_equipment"), $"{questId}: uses original-instance loot materialization.");
                    _test.Eq(drops[0].Quantity, 1, $"{questId}: one original monster reward.");
                    _test.True(awarded.Add(drops[0].ItemId), $"{questId}: no other hunt targets that original.");
                }
                foreach (WildEncounterRosterUnitEntryDefinition unit in units)
                    _test.Eq(content.EnemyTemplates[unit.TemplateId].CreatureLevel, HuntLevels[stage - 1], $"{questId}: encounter difficulty advances with its stage.");
                QuestRewardDefinition reward = quest.Rewards.Single(value => value.RewardKind == QuestRewardKind.Item);
                _test.Eq(reward.ItemId, set.MemberItemIds[MemberOrder[(stage - 1) * 2 + 1]], $"{questId}: claim awards the complementary member.");
                _test.Eq(reward.ItemQuantity, 1, $"{questId}: one original quest reward.");
                _test.True(awarded.Add(reward.ItemId), $"{questId}: quest rewards never overlap monster rewards.");
            }
        }
        _test.Eq(awarded.Count, 100, "The reachable production quest/monster graph accounts for all one hundred members.");
    }

    private void AssertRandomChannelsExcludeHuntOriginals(GameRuntimeFacade runtime, ContentSnapshot content,
        HashSet<StringName> huntItems)
    {
        // This isolated channel-policy check temporarily leaves only hunt originals
        // in the real reserve. The later hunt chain starts with the complete restored pool.
        WorldUniqueEquipmentPoolState pool = runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool;
        WorldUniqueEquipmentPoolState checkpoint = pool.DuplicateState();
        try
        {
            foreach (EquipmentInstanceState other in pool.SnapshotInstances().Where(value => !huntItems.Contains(value.item_id)))
                pool.TryTakeReserveByItem(other.item_id, out _);
            _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve), 100,
                "Channel fixture isolates the hundred hunt originals in the real reserve.");
            runtime.SetUniqueEquipmentDropRollRangeForTesting((minimum, _) => minimum);
            IGameRuntimeBattleLootCommitPort loot = runtime;
            bool rolled = loot.TryRollBattleLootEquipment("bronze_sword", 1, 0, out IReadOnlyList<EquipmentInstanceState> ordinary);
            _test.True(rolled && ordinary.Count == 1 && ordinary[0].item_id == new StringName("bronze_sword"),
                "A forced successful generic unique-roll attempt falls back to the requested ordinary item when only hunt originals remain.");
            _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve), 100,
                "The generic random drop path cannot consume any hunt original.");

            SettlementShopDefinition definition = content.GameplayConfiguration.SettlementShops
                .First(value => value.UniqueEquipmentOfferChancePercent > 0);
            using var shop = new SettlementShopService(content.GameplayConfiguration.SettlementShopsByInteractionId);
            shop.SetUniqueOfferRollRangeForTesting((minimum, _) => minimum);
            using var record = new Godot.Collections.Dictionary { ["settlement_id"] = "hunt_channel_filter_fixture", ["display_name"] = "Channel filter fixture" };
            WorldMapSettlementStateData emptyState = WorldMapSettlementStateData.Create(true, 0, Array.Empty<string>(),
                new Dictionary<string, int>(), new Dictionary<string, SettlementShopStateData>());
            SettlementShopWindowBuildResult window = shop.BuildWindowDataTyped(definition.InteractionScriptId.ToString(), record,
                emptyState, 1, "", content.Items, runtime.GetPartyWarehouseService(), runtime.GetPartyState().GetGold(),
                content.Traits, pool, runtime.GetPartyState(), content.GearSets);
            _test.True(window.StateChanged, "A real production shop definition completes its forced refresh.");
            _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop), 0,
                "A forced shop unique-offer attempt cannot assign a hunt original to a shop.");
            _test.False(window.UpdatedSettlementState.GetShopState(definition.ShopId).CurrentInventory
                .Any(value => huntItems.Contains(new StringName(value.ItemId))),
                "The resulting real shop stock contains no hunt-set member.");
            _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve), 100,
                "The shop refresh leaves all hunt originals reserved for their authored sources.");
        }
        finally
        {
            pool.RestoreFrom(checkpoint);
            runtime.SetUniqueEquipmentDropRollRangeForTesting(null);
        }
    }

    private void CompleteControlledHunt(GameRuntimeFacade runtime, ContentSnapshot content, EncounterRosterBuilder builder,
        QuestDefinition quest, EncounterAnchorData anchor)
    {
        BattleRuntimeModule battle = runtime.GetBattleRuntime();
        BattleState state = BattleTestFixture.BuildFlatState(quest.QuestId, new Vector2I(9, 9));
        state.encounter_anchor_id = anchor.entity_id;
        PartyState party = runtime.GetPartyState();
        StringName leader = party.GetResolvedMainCharacterMemberId();
        var hero = new BattleUnitState { unit_id = "hunt_test_hero", source_member_id = leader, display_name = "狩猎验收队员", faction_id = "player", control_mode = "manual" }
            .WithCombatResourcesForTest(hp: 18, mp: 0, isAlive: true);
        hero.SetAnchorCoord(new Vector2I(1, 1));
        hero.SetEquipmentView(party.GetMemberState(leader).equipment_state);
        state.ally_unit_ids.Add(hero.unit_id); state.SetUnit(hero); state.SetPartyBackpackView(party.warehouse_state);
        IReadOnlyList<BattleUnitState> enemies = builder.BuildEnemyUnitStatesFromDefinitions(anchor, content.Skills,
            content.EnemyTemplates, content.EnemyBrains, content.Items, content.Traits, content.EquipmentAbilityBindings, generationSeed: 31040);
        _test.Eq(enemies.Count, 3, $"{quest.QuestId}: production roster projects three actual battle units.");
        for (int index = 0; index < enemies.Count; index++)
        {
            BattleUnitState enemy = enemies[index];
            enemy.SetAnchorCoord(new Vector2I(3 + index, 3));
            state.enemy_unit_ids.Add(enemy.unit_id); state.SetUnit(enemy);
        }
        runtime.PrepareBattleStart(anchor);
        battle.SetupStateForTests(state); runtime.SetRuntimeBattleState(state);
        battle._active_loot_entries.Clear(); battle._looted_defeated_unit_ids.Clear();
        using BattleEventBatch batch = new();
        CombatEffectDefinition controlledDamage = TestSkillDefinitionProjection.BuildEffect("damage", power: 10000, damageTag: "physical_blunt");
        foreach (BattleUnitState enemy in enemies)
        {
            battle.GetDamageResolver().ResolveEffects(hero, enemy, new[] { controlledDamage },
                DamageResolutionContext.Empty().WithBattleState(state));
            _test.False(enemy.IsAlive(), $"{quest.QuestId}: formal damage resolution causes the controlled defeat.");
            if (enemy.IsAlive()) return;
            battle.HandleUnitDefeatedByRuntimeEffect(enemy, hero, batch, "", new BattleDefeatHandlingOptions(collectLoot: true));
            // A duplicate notification after normal defeat handling must be harmless.
            battle._loot_resolver.CollectDefeatedUnitLoot(enemy, hero);
        }
        _test.Eq(battle._active_loot_entries.Count, 1, $"{quest.QuestId}: actual template defeat produces one drop despite duplicate kill notification.");
        _test.Eq(GameRuntimeFacade.BuildBattleQuestProgressEventsTyped(state, anchor, BattleOutcomeKind.PlayerFailure, runtime.GetWorldStep()).Count, 0,
            $"{quest.QuestId}: losing the fight cannot advance a bound victory objective.");
        battle.MarkObjectiveEvaluationDirty();
        battle.FlushBattleOutcomeEvaluation(batch);
        BattleResolutionResult result = battle.GetBattleResolutionResult();
        _test.True(result?.IsTerminal == true && result.outcome == BattleOutcomeKind.PlayerSuccess,
            $"{quest.QuestId}: normal elimination evaluation produces the terminal victory and collected loot.");
        if (result?.IsTerminal != true) return;
        _test.True(runtime.FinalizeBattleResolution(result), $"{quest.QuestId}: formal victory finalization succeeds. {runtime.GetStatusText()}");
        _test.True(runtime.GetPartyState().HasClaimableQuest(quest.QuestId), $"{quest.QuestId}: default victory events make the real journal claimable.");
        _test.True(runtime.GetPartyState().HasPendingBattleLoot, $"{quest.QuestId}: the original monster item awaits the real loot settlement.");
        RuntimeCommandResult settled = runtime.CommandConfirmBattleLootDefaultTyped();
        _test.True(settled.Ok, $"{quest.QuestId}: formal loot settlement confirms the original item. {settled.Message}");
    }

    private void AssertClaimRollback(GameSession session, GameRuntimeFacade runtime, QuestDefinition quest,
        IReadOnlyDictionary<StringName, StringName> originals)
    {
        StringName itemId = quest.Rewards.Single(value => value.RewardKind == QuestRewardKind.Item).ItemId;
        PartyState party = runtime.GetPartyState();
        WarehouseState before = party.warehouse_state.DuplicateState();
        int goldBefore = party.GetGold();
        using (var warehouse = new PartyWarehouseService())
        {
            warehouse.Setup(party);
            for (int index = warehouse.GetUsedSlots(); index < warehouse.GetTotalCapacity(); index++)
                party.warehouse_state.AddEquipmentInstance(EquipmentInstanceState.CreateInstance("bronze_sword", session.AllocateEquipmentInstanceId()));
        }
        _test.False(runtime.CommandClaimQuestTyped(quest.QuestId).Ok, "A full warehouse refuses the quest reward without partial payment.");
        _test.Eq(runtime.GetPartyState().GetGold(), goldBefore, "Full warehouse failure rolls gold back.");
        _test.True(runtime.GetPartyState().HasClaimableQuest(quest.QuestId), "Full warehouse failure preserves claimability.");
        _test.True(PoolHasOriginal(runtime, itemId, originals[itemId]), "Full warehouse failure leaves the original in reserve.");
        runtime.GetPartyState().warehouse_state = before;
        runtime.GetCharacterManagement().SetPartyState(runtime.GetPartyState());
        session.fail_payload_write = true;
        RuntimeCommandResult failed;
        try { failed = runtime.CommandClaimQuestTyped(quest.QuestId); }
        finally { session.fail_payload_write = false; }
        _test.False(failed.Ok, "A failed durable payload write refuses the claim.");
        _test.Eq(runtime.GetPartyState().GetGold(), goldBefore, "Failed durable commit rolls gold back.");
        _test.True(runtime.GetPartyState().HasClaimableQuest(quest.QuestId), "Failed durable commit restores claimability for retry.");
        _test.True(PoolHasOriginal(runtime, itemId, originals[itemId]), "Failed durable commit restores the same original to reserve.");
        _test.False(runtime.GetPartyState().warehouse_state.GetNonEmptyEquipmentInstancesTyped().Any(value => value.item_id == itemId),
            "Failed durable commit removes the provisional reward from the warehouse.");
    }

    private static bool PoolHasOriginal(GameRuntimeFacade runtime, StringName itemId, StringName instanceId) =>
        runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.SnapshotInstances().Any(value => value.item_id == itemId && value.instance_id == instanceId);

    private static WorldMapSettlementRecordData FindContractSettlement(GameRuntimeFacade runtime, QuestDefinition quest)
    {
        foreach (WorldMapSettlementRecordData settlement in runtime.GetActiveWorldRuntimeData().Settlements)
        {
            IReadOnlyDictionary<string, object> snapshot = settlement.BuildSaveSnapshotPlain();
            StringName templateId = new(snapshot["template_id"].ToString());
            if (!QuestListingScopeRules.IsListed(quest, "small", templateId)) continue;
            using var lease = runtime.GetSettlementRecordLease(settlement.SettlementId);
            using Godot.Collections.Array services = QuestCommandDataReader.ReadArray(lease.Value, "available_services");
            foreach (Godot.Collections.Dictionary service in QuestCommandDataReader.ReadDictionaryItems(services))
                using (service)
                    if (QuestCommandDataReader.ReadStringName(service, "interaction_script_id") == quest.ProviderInteractionId)
                        return settlement;
        }
        return null;
    }

    private static void EnterContractSettlement(GameRuntimeFacade runtime, WorldMapSettlementRecordData settlement)
    {
        runtime.SetPlayerCoord(settlement.Origin);
        runtime.SetActiveSettlementId(settlement.SettlementId);
    }
}
