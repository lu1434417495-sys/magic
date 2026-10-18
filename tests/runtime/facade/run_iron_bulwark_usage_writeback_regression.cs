using System;
using System.Collections.Generic;
using Godot;

public partial class run_iron_bulwark_usage_writeback_regression : LifecycleTestSceneTree
{
    private static readonly StringName NecklaceItemId = "acc_iron_bulwark_necklace_9";
    private static readonly StringName NecklaceUsageId = "bulwark.necklace.unyielding_soul";
    private const int WorldStep = 27;
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestLowHpDailyUsageSurvivesWritebackAndSaveNormalization();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Iron Bulwark usage writeback regression"));
    }

    private void TestLowHpDailyUsageSurvivesWritebackAndSaveNormalization()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        PartyState initialParty = BuildNecklaceParty();
        PartyState writtenBack;

        using (NecklaceRuntimeFixture initial = NecklaceRuntimeFixture.Build(snapshot, initialParty, WorldStep))
        {
            initial.TriggerThresholdCrossing();
            _test.True(initial.Wearer.GetCurrentHp() >= 21 && initial.Wearer.GetCurrentHp() <= 39,
                "敌方正伤害从20%跨到20%以下且仍存活时，应在实际19 HP基础上恢复2D10。");
            _test.Eq(NecklaceUsageCount(initial.Wearer, WorldStep), 1,
                "低血恢复应把一次日次数记在物理项链实例上。");

            var port = new CaptureWritebackPort();
            using var writeback = new GameRuntimeBattleWritebackService();
            writeback.Setup(port);
            GameRuntimeBattleWritebackService.BattleLocalWritebackResult result =
                writeback.CommitBattleLocalViewsToPartyStateTyped(initial.State, initialParty);
            _test.True(result.Ok, $"铁壁低血日次数应通过正式战斗写回：{result.ErrorCode}");
            _test.True(port.CandidateParty != null, "成功写回应发布候选队伍状态。");
            writtenBack = port.CandidateParty;
        }

        var serializer = new SaveSerializer();
        PartyState restored = serializer.NormalizePartyState(writtenBack);
        _test.True(restored != null, "正式存档归一化应保留铁壁项链的日次数账本。");
        if (restored == null)
            return;

        using (NecklaceRuntimeFixture sameDay = NecklaceRuntimeFixture.Build(snapshot, restored, WorldStep))
        {
            sameDay.TriggerThresholdCrossing();
            _test.Eq(sameDay.Wearer.GetCurrentHp(), 19,
                "同一世界日重建战斗后，项链不得再次恢复生命。");
            _test.Eq(NecklaceUsageCount(sameDay.Wearer, WorldStep), 1,
                "同日耗尽状态应保留在归一化后的原项链实例上。");
        }

        using NecklaceRuntimeFixture nextDay = NecklaceRuntimeFixture.Build(snapshot, restored, WorldStep + 15);
        nextDay.TriggerThresholdCrossing();
        _test.True(nextDay.Wearer.GetCurrentHp() >= 21 && nextDay.Wearer.GetCurrentHp() <= 39,
            "进入下一世界日后，真实低血跨越应再次恢复2D10。");
        _test.Eq(NecklaceUsageCount(nextDay.Wearer, WorldStep + 15), 1,
            "下一世界日应在新周期记录一次使用。");
    }

    private static PartyState BuildNecklaceParty()
    {
        EquipmentInstanceState necklace = EquipmentInstanceState.CreateInstance(
            NecklaceItemId,
            "eq_iron_bulwark_usage_necklace"
        );
        necklace.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
        necklace.current_durability = 200;
        var equipment = new EquipmentState();
        equipment.SetEquippedEntry(
            "necklace",
            NecklaceItemId,
            new[] { new StringName("necklace") },
            necklace
        );
        var party = new PartyState();
        party.SetMemberState(
            new PartyMemberState
            {
                member_id = "hero",
                display_name = "Hero",
                progression = new UnitProgress
                {
                    unit_id = "hero",
                    display_name = "Hero",
                },
                equipment_state = equipment,
            }
        );
        party.active_member_ids.Add("hero");
        party.leader_member_id = "hero";
        party.main_character_member_id = "hero";
        return party;
    }

    private static int NecklaceUsageCount(BattleUnitState wearer, int worldStep)
    {
        EquipmentInstanceState necklace = wearer?.GetEquipmentView()?.GetEquippedInstance("necklace");
        return EquipmentAbilityUsageRuntime.GetUsedCount(
            necklace,
            NecklaceUsageId,
            EquipmentAbilityUsagePeriodKind.PerWorldDay,
            EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                worldStep
            )
        );
    }

    private sealed class CaptureWritebackPort : IGameRuntimeBattleWritebackPort
    {
        internal PartyState CandidateParty { get; private set; }

        public void ApplyBattleLocalPartyState(PartyState candidateParty) => CandidateParty = candidateParty;

        public void ReportBattleLocalWritebackInvariantFailure(string statusMessage, string contextJson) { }
    }

    private sealed class NecklaceRuntimeFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters;
        private bool _disposed;

        private NecklaceRuntimeFixture(
            CharacterManagementModule characters,
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState wearer,
            BattleUnitState enemy
        )
        {
            _characters = characters;
            Runtime = runtime;
            State = state;
            Wearer = wearer;
            Enemy = enemy;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Wearer { get; }
        internal BattleUnitState Enemy { get; }

        internal static NecklaceRuntimeFixture Build(ContentSnapshot snapshot, PartyState party, int worldStep)
        {
            var characters = new CharacterManagementModule();
            BattleRuntimeModule runtime = null;
            BattleState state = null;
            try
            {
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
                runtime = new BattleRuntimeModule();
                runtime.setup(
                    characters,
                    snapshot.Skills,
                    item_defs: snapshot.Items,
                    trait_defs: snapshot.Traits,
                    equipment_ability_bindings: snapshot.EquipmentAbilityBindings
                );
                IReadOnlyList<BattleUnitState> allies = runtime._unit_factory.BuildAllyUnits(party, null);
                if (allies.Count != 1)
                    throw new InvalidOperationException("Iron Bulwark usage fixture must build one ally.");
                BattleUnitState wearer = allies[0];
                wearer.faction_id = "heroes";
                wearer.SetAnchorCoord(new Vector2I(4, 4));
                wearer.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
                wearer.SetCurrentHp(20);

                BattleUnitState enemy = BattleTestFixture.BuildUnit(
                    "iron_bulwark_usage_enemy",
                    "enemies",
                    new Vector2I(5, 4),
                    currentHp: 100
                );
                enemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);

                state = BattleTestFixture.BuildFlatState($"iron_bulwark_usage_{worldStep}", new Vector2I(9, 9));
                state.ReplaceEnvironmentSnapshot(
                    BattleEnvironmentSnapshot.FromBattleStartContext(
                        new Godot.Collections.Dictionary { ["world_step"] = worldStep }
                    )
                );
                state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());
                BattleTestFixture.InstallUnits(state, new[] { wearer }, new[] { enemy });
                runtime.SetupStateForTests(state);
                return new NecklaceRuntimeFixture(characters, runtime, state, wearer, enemy);
            }
            catch
            {
                BattleTestFixture.DisposeBattleFixture(runtime, state);
                characters.Dispose();
                throw;
            }
        }

        internal void TriggerThresholdCrossing()
        {
            Wearer.SetCurrentHp(20);
            Runtime.GetDamageResolver().ResolveEffects(
                Enemy,
                Wearer,
                new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "damage",
                        damageTag: "physical_blunt",
                        power: 1
                    ),
                },
                DamageResolutionContext.Empty().WithBattleState(State)
            );
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
            _characters.Dispose();
        }
    }
}
