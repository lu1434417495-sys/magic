using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_flame_mage_usage_writeback_regression : LifecycleTestSceneTree
{
    private static readonly StringName BodyItemId = "armor_flame_mage_body";
    private static readonly StringName FullSetTraitId = "gear_set.flame_mage.10.undying_spark";
    private static readonly StringName PhoenixUsageId =
        "fatal_intercept:binding.equipment.flame_mage.body:flame_mage_phoenix";
    private const int WorldStep = 27;
    private readonly TestHarness _test = new();

    private static readonly (StringName ItemId, StringName SlotId)[] RemainingSetMembers =
    {
        ("armor_flame_mage_head", "head"),
        ("armor_flame_mage_hands", "hands"),
        ("armor_flame_mage_feet", "feet"),
        ("acc_flame_mage_cloak_4", "cloak"),
        ("acc_flame_mage_necklace_4", "necklace"),
        ("acc_flame_mage_ring_1_4", "ring_1"),
        ("acc_flame_mage_ring_2_4", "ring_2"),
        ("acc_flame_mage_trinket_4", "special_trinket"),
        ("acc_flame_mage_badge_4", "badge"),
    };

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionTenPieceRescueRelocatesAndBursts();
            TestRobeDailyUsageSurvivesWritebackSaveRoundTripAndSetUpgrade();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Flame Mage usage writeback regression"));
    }

    private void TestProductionTenPieceRescueRelocatesAndBursts()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        PartyState party = BuildSingleRobeParty();
        EquipRemainingSet(party);
        using RobeRuntimeFixture fixture = RobeRuntimeFixture.Build(
            snapshot,
            party,
            WorldStep,
            includeOriginEnemy: true
        );
        Vector2I origin = fixture.Wearer.GetAnchorCoord();
        int enemyHp = fixture.OriginEnemy?.GetCurrentHp() ?? -1;

        BattleFatalInterceptResult result = fixture.ResolveFatal(WorldStep);

        _test.True(result.Intercepted,
            "生产十件套应由法袍完成一次致死拦截。 ");
        _test.True(fixture.Wearer.GetCurrentHp() >= 10,
            "十件升级应至少恢复10 HP。 ");
        _test.True(fixture.Wearer.GetAnchorCoord() != origin,
            "十件升级应在同一正式拦截中完成安全位移。 ");
        _test.True(
            fixture.OriginEnemy != null && fixture.OriginEnemy.GetCurrentHp() < enemyHp,
            "生产原点爆发应在救援位移后伤害原位置附近敌人。"
        );
        _test.Eq(RobeUsageCount(fixture.Wearer, WorldStep), 1,
            "保命、位移与原点爆发组合只应消费一次法袍日额度。 ");
    }

    private void TestRobeDailyUsageSurvivesWritebackSaveRoundTripAndSetUpgrade()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        PartyState initialParty = BuildSingleRobeParty();
        PartyState writtenBack;

        using (RobeRuntimeFixture initial = RobeRuntimeFixture.Build(snapshot, initialParty, WorldStep))
        {
            BattleFatalInterceptResult first = initial.ResolveFatal(WorldStep);
            _test.True(first.Intercepted, "the production single robe should consume its first daily phoenix use.");
            _test.Eq(RobeUsageCount(initial.Wearer, WorldStep), 1, "the robe instance should own one used daily charge.");

            var port = new CaptureWritebackPort();
            using var writeback = new GameRuntimeBattleWritebackService();
            writeback.Setup(port);
            GameRuntimeBattleWritebackService.BattleLocalWritebackResult result =
                writeback.CommitBattleLocalViewsToPartyStateTyped(initial.State, initialParty);
            _test.True(result.Ok, $"battle-local equipment usage writeback should succeed: {result.ErrorCode}");
            _test.True(port.CandidateParty != null, "successful writeback should publish the candidate party.");
            writtenBack = port.CandidateParty;
        }

        var serializer = new SaveSerializer();
        PartyState restored = serializer.NormalizePartyState(writtenBack);
        _test.True(restored != null, "the formal save normalization round-trip should preserve the written-back party.");
        if (restored == null)
            return;

        EquipRemainingSet(restored);
        using RobeRuntimeFixture upgraded = RobeRuntimeFixture.Build(snapshot, restored, WorldStep);
        _test.True(
            upgraded.Wearer.HasEffectiveTrait(FullSetTraitId),
            "the restored wearer should project the ten-piece upgrade after equipping the remaining pieces."
        );
        _test.Eq(
            RobeUsageCount(upgraded.Wearer, WorldStep),
            1,
            "the upgraded robe should retain the same-day usage written before the set upgrade."
        );

        BattleFatalInterceptResult exhausted = upgraded.ResolveFatal(WorldStep);
        _test.False(exhausted.Intercepted, "same-day reload plus ten-piece upgrade must not grant a second phoenix use.");
        _test.True(
            exhausted.Attempts.Any(attempt => attempt.Outcome == BattleFatalInterceptAttemptOutcomeKind.Unavailable),
            "same-day exhaustion should remain explicit after writeback and save normalization."
        );

        BattleFatalInterceptResult nextDay = upgraded.ResolveFatal(WorldStep + 15);
        _test.True(nextDay.Intercepted, "the persisted robe use should become available on the next world day.");
        _test.Eq(
            RobeUsageCount(upgraded.Wearer, WorldStep + 15),
            1,
            "the next world day should append one distinct use instead of rewriting the prior day."
        );
    }

    private static PartyState BuildSingleRobeParty()
    {
        var equipment = new EquipmentState();
        equipment.SetEquippedEntry(
            "body",
            BodyItemId,
            new[] { new StringName("body") },
            EquipmentInstanceState.CreateInstance(BodyItemId, "eq_flame_mage_usage_body")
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

    private static void EquipRemainingSet(PartyState party)
    {
        EquipmentState equipment = party.GetMemberState("hero")?.equipment_state
            ?? throw new InvalidOperationException("restored hero equipment is missing");
        foreach ((StringName itemId, StringName slotId) in RemainingSetMembers)
        {
            equipment.SetEquippedEntry(
                slotId,
                itemId,
                new[] { slotId },
                EquipmentInstanceState.CreateInstance(itemId, $"eq_flame_mage_usage_{slotId}")
            );
        }
    }

    private static int RobeUsageCount(BattleUnitState wearer, int worldStep)
    {
        EquipmentInstanceState body = wearer
            ?.GetEquipmentView()
            ?.GetEquippedInstance("body");
        return EquipmentAbilityUsageRuntime.GetUsedCount(
            body,
            PhoenixUsageId,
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

        public void ApplyBattleLocalPartyState(PartyState candidateParty) =>
            CandidateParty = candidateParty;

        public void ReportBattleLocalWritebackInvariantFailure(
            string statusMessage,
            string contextJson
        ) { }
    }

    private sealed class RobeRuntimeFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters;
        private bool _disposed;

        private RobeRuntimeFixture(
            CharacterManagementModule characters,
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState wearer,
            BattleUnitState originEnemy
        )
        {
            _characters = characters;
            Runtime = runtime;
            State = state;
            Wearer = wearer;
            OriginEnemy = originEnemy;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Wearer { get; }
        internal BattleUnitState OriginEnemy { get; }

        internal static RobeRuntimeFixture Build(
            ContentSnapshot snapshot,
            PartyState party,
            int worldStep,
            bool includeOriginEnemy = false
        )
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
                IReadOnlyList<BattleUnitState> allies = runtime._unit_factory.BuildAllyUnits(
                    party,
                    null
                );
                if (allies.Count != 1)
                    throw new InvalidOperationException("flame usage fixture must build one ally");
                BattleUnitState wearer = allies[0];
                wearer.faction_id = "heroes";
                wearer.SetAnchorCoord(new Vector2I(4, 4));
                wearer.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
                wearer.SetCurrentHp(1);
                BattleUnitState originEnemy = null;
                if (includeOriginEnemy)
                {
                    originEnemy = BattleTestFixture.BuildUnit(
                        "flame_usage_origin_enemy",
                        "enemies",
                        wearer.GetAnchorCoord() + new Vector2I(1, 0),
                        currentHp: 100
                    );
                    originEnemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
                    originEnemy.SetEquipmentView(new EquipmentState());
                }

                state = BattleTestFixture.BuildFlatState(
                    $"flame_usage_{worldStep}",
                    new Vector2I(9, 9)
                );
                state.ReplaceEnvironmentSnapshot(
                    BattleEnvironmentSnapshot.FromBattleStartContext(
                        new Godot.Collections.Dictionary { ["world_step"] = worldStep }
                    )
                );
                state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());
                BattleTestFixture.InstallUnits(
                    state,
                    new[] { wearer },
                    originEnemy == null
                        ? Array.Empty<BattleUnitState>()
                        : new[] { originEnemy }
                );
                runtime.SetupStateForTests(state);
                return new RobeRuntimeFixture(
                    characters,
                    runtime,
                    state,
                    wearer,
                    originEnemy
                );
            }
            catch
            {
                BattleTestFixture.DisposeBattleFixture(runtime, state);
                characters.Dispose();
                throw;
            }
        }

        internal BattleFatalInterceptResult ResolveFatal(int worldStep)
        {
            Wearer.SetCurrentHp(1);
            return Runtime.GetEquipmentAbilityRuntimeService().ResolveFatalIntercept(
                new BattleFatalInterceptContext
                {
                    TargetUnit = Wearer,
                    BattleState = State,
                    DeathContext = BattleDeathResolutionRules.NormalFatalContext(),
                    HpBefore = 1,
                    HpDamage = 2,
                    ProjectedHp = -1,
                    WorldStep = worldStep,
                    DamageTag = "fire",
                    OriginalAnchor = Wearer.GetAnchorCoord(),
                }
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
