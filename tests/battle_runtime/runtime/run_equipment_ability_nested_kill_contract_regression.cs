using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

// Stage 0a baseline EA-D06 for docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md:
// a real basic attack kills A, Glory's Curtain Call (OnKill immediate_weapon_attack) kills B
// inside the same caller batch, and each defeated unit's loot is collected exactly once.
public partial class run_equipment_ability_nested_kill_contract_regression : LifecycleTestSceneTree
{
    private static readonly StringName GloryItemId = "weapon_unique_sword_glory_261";
    private static readonly StringName CurtainCallBindingId = "binding.weapon.sword.glory.curtain_call";
    private static readonly StringName LootTemplateA = "nested_kill_loot_a";
    private static readonly StringName LootTemplateB = "nested_kill_loot_b";
    private static readonly StringName LootItemA = "beast_hide";
    private static readonly StringName LootItemB = "iron_ore";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestNestedKillSharesBatchAndCollectsLootOnce();
            TestRepeatedLootCollectionInsideReactionRootIsIgnored();
        }
        catch (Exception exception)
        {
            _test.Fail($"Equipment ability nested kill contract regression crashed: {exception}");
        }

        RequestTestExit(_test.Finish("Equipment ability nested kill contract regression"));
    }

    private void TestNestedKillSharesBatchAndCollectsLootOnce()
    {
        using KillFixture fixture = KillFixture.Build();
        _test.True(
            fixture.Bindings.ContainsKey(CurtainCallBindingId),
            "正式内容应包含 Glory 谢幕斩 binding。"
        );
        BattleUnitState holder = fixture.BuildGloryUnit("nested");
        BattleUnitState first = Enemy("nested_a", LootTemplateA, new Vector2I(1, 0));
        BattleUnitState second = Enemy("nested_b", LootTemplateB, new Vector2I(2, 0));
        BattleState state = fixture.Install(
            "nested_kill_contract",
            holder,
            first,
            second,
            Ally("nested_w1", new Vector2I(0, 2)),
            Ally("nested_w2", new Vector2I(0, 3)),
            Ally("nested_w3", new Vector2I(1, 3)),
            Ally("nested_w4", new Vector2I(2, 3))
        );

        using BattleEventBatch batch = fixture.IssueBasicAttack(holder, first);

        _test.True(
            !first.IsAlive() && !second.IsAlive(),
            $"真实攻击击杀 A 后，谢幕斩应在同一命令内击杀相邻的 B。 a={first.GetCurrentHp()} b={second.GetCurrentHp()} logs={JoinLogs(batch)}"
        );
        _test.True(
            batch.ChangedUnitIdsTyped.Contains(first.unit_id)
                && batch.ChangedUnitIdsTyped.Contains(second.unit_id),
            "同一 caller batch 应同时包含 A 与 B 的 changed unit。"
        );

        List<BattleMeleeStrikePresentation> topLevel =
            batch.Presentations<BattleMeleeStrikePresentation>().ToList();
        int totalMelee = CountMeleePresentations(batch.ActionPresentations);
        _test.True(
            topLevel.Count == 1 && totalMelee == 1,
            $"嵌套近战应聚合到唯一的父 melee 表现，不另出现嵌套 melee replay。 top={topLevel.Count} total={totalMelee}"
        );
        BattlePresentationParticipantTimeline participants = topLevel.FirstOrDefault()?.Participants;
        BattleActionUnitSnapshot secondAtContact = participants
            ?.At(BattlePresentationCheckpointKind.Contact)
            .FirstOrDefault(unit => unit.UnitId == second.unit_id);
        BattleActionUnitSnapshot secondAtTerminal = participants
            ?.At(BattlePresentationCheckpointKind.Terminal)
            .FirstOrDefault(unit => unit.UnitId == second.unit_id);
        _test.True(
            secondAtContact?.IsAlive == true && secondAtTerminal?.IsAlive == false,
            "父 participant timeline 中 B 在 Contact 仍存活，在 Terminal 已死亡。"
        );

        _test.True(
            CountLoot(fixture.Runtime._active_loot_entries, LootItemA, first.unit_id) == 1
                && CountLoot(fixture.Runtime._active_loot_entries, LootItemB, second.unit_id) == 1,
            "嵌套击杀的两个目标各自只收集一次掉落。"
        );
        BattleResolutionResult resolution = fixture.Resolve(state);
        _test.True(
            CountLoot(resolution.loot_entries, LootItemA, first.unit_id) == 1
                && CountLoot(resolution.loot_entries, LootItemB, second.unit_id) == 1
                && resolution.loot_entries.Count == 2,
            $"战斗结算的 loot_entries 应恰为两种物品各 1。 count={resolution.loot_entries.Count}"
        );
    }

    private void TestRepeatedLootCollectionInsideReactionRootIsIgnored()
    {
        using KillFixture fixture = KillFixture.Build();
        BattleUnitState holder = fixture.BuildGloryUnit("repeat");
        BattleUnitState first = Enemy("repeat_a", LootTemplateA, new Vector2I(1, 0));
        BattleUnitState survivor = Enemy("repeat_survivor", LootTemplateB, new Vector2I(7, 7), hp: 100);
        BattleState state = fixture.Install("nested_kill_repeat", holder, first, survivor);

        using (BattleEventBatch batch = fixture.IssueBasicAttack(holder, first))
        {
            _test.True(!first.IsAlive() && survivor.IsAlive(), "第二组只击杀 A，保留存活敌人。");
        }

        using (var batch = new BattleEventBatch())
        {
            BattleReactionRootTestHelper.ExecuteInReactionRoot(
                fixture.Runtime,
                batch,
                () => fixture.Runtime._loot_resolver.CollectDefeatedUnitLoot(first, holder, batch)
            );
        }

        BattleResolutionResult resolution = fixture.Resolve(state);
        _test.Eq(
            CountLoot(resolution.loot_entries, LootItemA, first.unit_id),
            1,
            "在 reaction boundary 中重复提交已死亡 A 的掉落收集，结算仍只有一份 A 掉落。"
        );
    }

    private static int CountMeleePresentations(IEnumerable<BattleActionPresentation> presentations)
    {
        int count = 0;
        foreach (BattleActionPresentation presentation in presentations ?? Array.Empty<BattleActionPresentation>())
        {
            if (presentation is BattleMeleeStrikePresentation)
                count++;
            count += CountMeleePresentations(presentation.FollowUps);
        }
        return count;
    }

    private static int CountLoot(
        IEnumerable<BattleLootEntry> entries,
        StringName itemId,
        StringName sourceId
    )
    {
        int total = 0;
        foreach (BattleLootEntry entry in entries ?? Array.Empty<BattleLootEntry>())
        {
            if (
                entry != null
                && entry.DropKind == BattleLootDropKind.Item
                && entry.ItemId == itemId
                && entry.SourceId == sourceId
            )
            {
                total += entry.Quantity;
            }
        }
        return total;
    }

    private static string JoinLogs(BattleEventBatch batch) =>
        string.Join(" | ", batch?.LogLinesTyped ?? Array.Empty<string>());

    private static BattleUnitState Enemy(
        StringName unitId,
        StringName templateId,
        Vector2I coord,
        int hp = 1
    )
    {
        BattleUnitState unit = Unit(unitId, "enemy", coord, hp);
        unit.enemy_template_id = templateId;
        return unit;
    }

    private static BattleUnitState Ally(StringName unitId, Vector2I coord) =>
        Unit(unitId, "player", coord, 30);

    private static BattleUnitState Unit(StringName unitId, StringName factionId, Vector2I coord, int hp)
    {
        BattleUnitState unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = factionId,
            control_mode = "manual",
        }.WithCombatResourcesForTest(hp: hp, stamina: 30, ap: 2, isAlive: true);
        unit.SetAnchorCoord(coord);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, Math.Max(hp, 30));
        unit.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 2);
        unit.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 20);
        unit.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 20);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.AddCreatureTypeTagTyped("humanoid");
        return unit;
    }

    private sealed class KillFixture : IDisposable
    {
        private readonly CharacterManagementModule _characterManagement;
        private readonly PartyState _partyState;

        private KillFixture(
            CharacterManagementModule characterManagement,
            PartyState partyState,
            BattleRuntimeModule runtime,
            ContentSnapshot snapshot
        )
        {
            _characterManagement = characterManagement;
            _partyState = partyState;
            Runtime = runtime;
            Bindings = snapshot.EquipmentAbilityBindings;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings { get; }

        internal static KillFixture Build()
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var enemyTemplates = new Dictionary<StringName, EnemyTemplateDefinition>
            {
                [LootTemplateA] = LootTemplate(LootTemplateA, LootItemA, snapshot.Items),
                [LootTemplateB] = LootTemplate(LootTemplateB, LootItemB, snapshot.Items),
            };
            PartyState partyState = new();
            partyState.SetMemberState(
                new PartyMemberState
                {
                    member_id = "hero",
                    display_name = "hero",
                    progression = new UnitProgress(),
                    equipment_state = new EquipmentState(),
                }
            );
            partyState.active_member_ids.Add("hero");
            CharacterManagementModule characterManagement = new();
            characterManagement.setup(
                partyState,
                snapshot.Skills,
                snapshot.Professions,
                snapshot.Achievements,
                snapshot.Items,
                snapshot.Quests,
                snapshot.Traits,
                null,
                new ProgressionIdentityCatalogData()
            );
            BattleRuntimeModule runtime = new();
            runtime.setup(
                characterManagement,
                snapshot.Skills,
                enemy_templates: enemyTemplates,
                item_defs: snapshot.Items,
                trait_defs: snapshot.Traits,
                equipment_ability_bindings: snapshot.EquipmentAbilityBindings
            );
            runtime.ConfigureDamageResolverForTests(
                new FixedRollDamageResolver(new GArray { 5, 5, 5, 5, 5, 5 })
            );
            runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
            return new KillFixture(characterManagement, partyState, runtime, snapshot);
        }

        internal BattleUnitState BuildGloryUnit(string label)
        {
            PartyMemberState member = _partyState.GetMemberState("hero");
            member.equipment_state = new EquipmentState();
            member.equipment_state.SetEquippedEntry(
                "main_hand",
                GloryItemId,
                new GStringNameArray { "main_hand" },
                EquipmentInstanceState.CreateInstance(GloryItemId, $"eq_glory_{label}")
            );
            IReadOnlyList<BattleUnitState> units =
                Runtime._unit_factory.BuildAllyUnits(_partyState, new GDictionary());
            if (units.Count != 1)
                throw new InvalidOperationException($"{label} should build exactly one ally unit.");
            BattleUnitState holder = units[0];
            holder.SetAnchorCoord(Vector2I.Zero);
            // A facing lock makes the real attack path capture its melee presentation.
            holder.SetStatusEffect(
                new BattleStatusEffectState
                {
                    status_id = "nested_kill_facing_locked",
                    source_unit_id = holder.unit_id,
                    stacks = 1,
                    duration = 600,
                    lock_facing = true,
                }
            );
            return holder;
        }

        internal BattleState Install(
            StringName battleId,
            BattleUnitState holder,
            BattleUnitState firstTarget,
            params BattleUnitState[] others
        )
        {
            BattleState state = WeaponAbilityCommandTestSupport.BuildFlatState(
                battleId,
                holder,
                firstTarget,
                mapSize: new Vector2I(8, 8)
            );
            foreach (BattleUnitState unit in others)
            {
                state.SetUnit(unit);
                if (unit.faction_id == "player")
                    state.ally_unit_ids.Add(unit.unit_id);
                else
                    state.enemy_unit_ids.Add(unit.unit_id);
                foreach (Vector2I coord in unit.GetOccupiedCoordsReadViewTyped())
                    state.GetCell(coord)?.SetOccupant(unit.unit_id);
            }
            Runtime.SetupStateForTests(state);
            return state;
        }

        internal BattleEventBatch IssueBasicAttack(BattleUnitState attacker, BattleUnitState target)
        {
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(attacker);
            BattleState state = Runtime.GetState();
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = attacker.unit_id;
            return Runtime.IssueCommand(
                WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(attacker, target)
            );
        }

        internal BattleResolutionResult Resolve(BattleState state)
        {
            if (state.FinalDecision == null)
                BattleObjectiveTestFactory.SetEliminationDecision(state, "player");
            return Runtime._loot_resolver.BuildBattleResolutionResult();
        }

        public void Dispose()
        {
            Runtime?.dispose();
            _characterManagement?.Dispose();
        }

        private static EnemyTemplateDefinition LootTemplate(
            StringName templateId,
            StringName itemId,
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions
        )
        {
            var template = new TestEnemyTemplateDefinitionBuilder
            {
                TemplateId = templateId,
                DisplayName = templateId.ToString(),
            };
            template.DropEntries.Add(new DropEntryDefinition($"{templateId}_drop", "item", itemId, 1));
            return template.Build(itemDefinitions);
        }
    }
}
