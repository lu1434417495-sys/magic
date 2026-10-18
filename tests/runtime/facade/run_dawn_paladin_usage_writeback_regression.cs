using System;
using System.Collections.Generic;
using Godot;

public partial class run_dawn_paladin_usage_writeback_regression : LifecycleTestSceneTree
{
    private static readonly StringName BodyItemId = "armor_dawn_paladin_body";
    private static readonly StringName BodyUsageId = "dawn.body.rescue";
    private const int WorldStep = 27;
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestChestDailyUsageSurvivesWritebackAndSaveNormalization();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Dawn Paladin usage writeback regression"));
    }

    private void TestChestDailyUsageSurvivesWritebackAndSaveNormalization()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        PartyState initialParty = BuildChestParty();
        PartyState writtenBack;

        using (ChestRuntimeFixture initial = ChestRuntimeFixture.Build(
            snapshot,
            initialParty,
            WorldStep
        ))
        {
            initial.TriggerChestRescue();
            _test.Eq(
                initial.Wearer.GetCurrentHp(),
                74,
                "the initial battle should apply the triggering point of real HP damage."
            );
            _test.Eq(
                BattleTemporaryHitPointService.Read(
                    initial.Wearer,
                    initial.State.timeline.current_tu
                ).Remaining,
                44,
                "H300/W4 crossing 25% should grant the production chest pool of 44."
            );
            _test.Eq(
                ChestUsageCount(initial.Wearer, WorldStep),
                1,
                "The physical chest instance should own one used daily charge."
            );

            var port = new CaptureWritebackPort();
            using var writeback = new GameRuntimeBattleWritebackService();
            writeback.Setup(port);
            GameRuntimeBattleWritebackService.BattleLocalWritebackResult result =
                writeback.CommitBattleLocalViewsToPartyStateTyped(initial.State, initialParty);
            _test.True(
                result.Ok,
                $"battle-local Dawn usage writeback should succeed: {result.ErrorCode}"
            );
            _test.True(
                port.CandidateParty != null,
                "successful writeback should publish the candidate party."
            );
            writtenBack = port.CandidateParty;
        }

        var serializer = new SaveSerializer();
        PartyState restored = serializer.NormalizePartyState(writtenBack);
        _test.True(
            restored != null,
            "formal save normalization should preserve the written-back chest usage."
        );
        if (restored == null)
            return;

        using (ChestRuntimeFixture sameDay = ChestRuntimeFixture.Build(
            snapshot,
            restored,
            WorldStep
        ))
        {
            _test.Eq(
                BattleTemporaryHitPointService.Read(
                    sameDay.Wearer,
                    sameDay.State.timeline.current_tu
                ).Remaining,
                0,
                "temporary HP itself must not persist through party writeback or save normalization."
            );
            sameDay.TriggerChestRescue();
            _test.Eq(
                sameDay.Wearer.GetCurrentHp(),
                74,
                "the same-day battle should still apply the triggering point of real HP damage."
            );
            _test.Eq(
                BattleTemporaryHitPointService.Read(
                    sameDay.Wearer,
                    sameDay.State.timeline.current_tu
                ).Remaining,
                0,
                "same-day reload must not grant a second chest pool."
            );
            _test.Eq(
                ChestUsageCount(sameDay.Wearer, WorldStep),
                1,
                "same-day exhaustion should remain on the restored chest instance."
            );
        }

        using ChestRuntimeFixture nextDay = ChestRuntimeFixture.Build(
            snapshot,
            restored,
            WorldStep + 15
        );
        nextDay.TriggerChestRescue();
        _test.Eq(
            BattleTemporaryHitPointService.Read(
                nextDay.Wearer,
                nextDay.State.timeline.current_tu
            ).Remaining,
            44,
            "the next world day should make the chest rescue available again."
        );
        _test.Eq(
            ChestUsageCount(nextDay.Wearer, WorldStep + 15),
            1,
            "the next world day should record one use in a distinct period."
        );
    }

    private static PartyState BuildChestParty()
    {
        EquipmentInstanceState chest = EquipmentInstanceState.CreateInstance(
            BodyItemId,
            "eq_dawn_paladin_usage_body"
        );
        chest.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
        chest.current_durability = 200;
        var equipment = new EquipmentState();
        equipment.SetEquippedEntry(
            "body",
            BodyItemId,
            new[] { new StringName("body") },
            chest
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

    private static int ChestUsageCount(BattleUnitState wearer, int worldStep)
    {
        EquipmentInstanceState chest = wearer
            ?.GetEquipmentView()
            ?.GetEquippedInstance("body");
        return EquipmentAbilityUsageRuntime.GetUsedCount(
            chest,
            BodyUsageId,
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

    private sealed class ChestRuntimeFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters;
        private bool _disposed;

        private ChestRuntimeFixture(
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

        internal static ChestRuntimeFixture Build(
            ContentSnapshot snapshot,
            PartyState party,
            int worldStep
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
                    throw new InvalidOperationException("Dawn usage fixture must build one ally");
                BattleUnitState wearer = allies[0];
                wearer.faction_id = "heroes";
                wearer.SetAnchorCoord(new Vector2I(4, 4));
                wearer.attribute_snapshot.SetValue(AttributeService.HP_MAX, 300);
                wearer.attribute_snapshot.SetValue("willpower_modifier", 4);
                wearer.SetCurrentHp(75);

                BattleUnitState enemy = BattleTestFixture.BuildUnit(
                    "dawn_usage_enemy",
                    "enemies",
                    new Vector2I(5, 4),
                    currentHp: 100
                );
                enemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);

                state = BattleTestFixture.BuildFlatState(
                    $"dawn_usage_{worldStep}",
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
                    new[] { enemy }
                );
                runtime.SetupStateForTests(state);
                return new ChestRuntimeFixture(characters, runtime, state, wearer, enemy);
            }
            catch
            {
                BattleTestFixture.DisposeBattleFixture(runtime, state);
                characters.Dispose();
                throw;
            }
        }

        internal void TriggerChestRescue()
        {
            Wearer.SetCurrentHp(75);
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
