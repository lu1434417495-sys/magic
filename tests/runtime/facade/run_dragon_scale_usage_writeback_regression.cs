using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_dragon_scale_usage_writeback_regression : LifecycleTestSceneTree
{
    private static readonly StringName BoilSkillId = "equipment_dragon_scale_dragon_blood_boil";
    private static readonly StringName BoilStatusId = "dragon_scale_dragon_blood_boil";
    private static readonly StringName BoilGrantId = "grant.dragon_scale.oath.dragon_blood_boil";
    private const int WorldStep = 27;
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDailySkillUsageSurvivesWritebackSaveAndDayTransition();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Dragon Scale usage writeback regression"));
    }

    private void TestDailySkillUsageSurvivesWritebackSaveAndDayTransition()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        PartyState initialParty = BuildFullSetParty(snapshot);
        PartyState writtenBack;

        using (BoilRuntimeFixture initial = BoilRuntimeFixture.Build(
            snapshot,
            initialParty,
            WorldStep
        ))
        {
            _test.True(initial.FindBoilEntry()?.IsSelectable == true,
                "四件套的龙血沸腾在初始世界日应可用。" );
            initial.ActivateBoil();
            _test.True(initial.Wearer.HasStatusEffect(BoilStatusId),
                "正式技能命令应施加龙血沸腾状态。" );
            _test.Eq(BoilUsageCount(initial.Wearer, WorldStep), 1,
                "正式技能命令应把日次数记录在套装头盔锚点实例。" );

            var port = new CaptureWritebackPort();
            using var writeback = new GameRuntimeBattleWritebackService();
            writeback.Setup(port);
            GameRuntimeBattleWritebackService.BattleLocalWritebackResult result =
                writeback.CommitBattleLocalViewsToPartyStateTyped(initial.State, initialParty);
            _test.True(result.Ok,
                $"龙血沸腾日次数应通过正式战斗写回：{result.ErrorCode}" );
            _test.True(port.CandidateParty != null, "成功写回应发布候选队伍状态。" );
            writtenBack = port.CandidateParty;
        }

        var serializer = new SaveSerializer();
        PartyState restored = serializer.NormalizePartyState(writtenBack);
        _test.True(restored != null, "正式存档归一化应保留龙血沸腾日次数。" );
        if (restored == null)
            return;

        using (BoilRuntimeFixture sameDay = BoilRuntimeFixture.Build(
            snapshot,
            restored,
            WorldStep
        ))
        {
            BattleAvailableSkillEntry entry = sameDay.FindBoilEntry();
            _test.True(entry != null && !entry.IsSelectable,
                "同日读档重建战斗后，龙血沸腾应保留在技能列表但不可再次使用。" );
            _test.Eq(BoilUsageCount(sameDay.Wearer, WorldStep), 1,
                "同日耗尽状态应保留在原头盔实例。" );
            _test.False(sameDay.Wearer.HasStatusEffect(BoilStatusId),
                "战斗内临时状态本身不得经队伍写回或存档归一化持久化。" );
        }

        using BoilRuntimeFixture nextDay = BoilRuntimeFixture.Build(
            snapshot,
            restored,
            WorldStep + 15
        );
        _test.True(nextDay.FindBoilEntry()?.IsSelectable == true,
            "进入下一世界日后，龙血沸腾应恢复可用。" );
        nextDay.ActivateBoil();
        _test.True(nextDay.Wearer.HasStatusEffect(BoilStatusId),
            "下一世界日的正式技能命令应再次施加龙血沸腾。" );
        _test.Eq(BoilUsageCount(nextDay.Wearer, WorldStep + 15), 1,
            "下一世界日应在新周期记录一次使用。" );
    }

    private static PartyState BuildFullSetParty(ContentSnapshot snapshot)
    {
        var equipment = new EquipmentState();
        foreach (StringName itemId in snapshot.GearSets["dragon_scale_set"].MemberItemIds)
        {
            ItemDefinition item = snapshot.Items[itemId];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                itemId,
                $"dragon_usage:{itemId}"
            );
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = 200;
            equipment.SetEquippedEntry(
                item.EquipmentSlotIds[0],
                itemId,
                item.GetEquipmentSlotIdsTyped(),
                instance
            );
        }
        var party = new PartyState();
        party.SetMemberState(new PartyMemberState
        {
            member_id = "hero",
            display_name = "Hero",
            progression = new UnitProgress
            {
                unit_id = "hero",
                display_name = "Hero",
            },
            equipment_state = equipment,
        });
        party.active_member_ids.Add("hero");
        party.leader_member_id = "hero";
        party.main_character_member_id = "hero";
        return party;
    }

    private static int BoilUsageCount(BattleUnitState wearer, int worldStep)
    {
        EquipmentInstanceState head = wearer
            ?.GetEquipmentView()
            ?.GetEquippedInstance("head");
        return EquipmentAbilityUsageRuntime.GetUsedCount(
            head,
            BoilGrantId,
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

    private sealed class BoilRuntimeFixture : IDisposable
    {
        private readonly ContentSnapshot _snapshot;
        private readonly CharacterManagementModule _characters;
        private readonly int _worldStep;
        private bool _disposed;

        private BoilRuntimeFixture(
            ContentSnapshot snapshot,
            CharacterManagementModule characters,
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState wearer,
            int worldStep
        )
        {
            _snapshot = snapshot;
            _characters = characters;
            Runtime = runtime;
            State = state;
            Wearer = wearer;
            _worldStep = worldStep;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Wearer { get; }

        internal static BoilRuntimeFixture Build(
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
                BattleUnitState wearer = runtime._unit_factory
                    .BuildAllyUnits(party, null)
                    .Single();
                wearer.faction_id = "heroes";
                wearer.SetAnchorCoord(new Vector2I(4, 4));
                wearer.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
                wearer.attribute_snapshot.SetValue("mp_max", 30);
                wearer.attribute_snapshot.SetValue("stamina_max", 30);
                wearer.SetCombatResources(100, 30, 30, 0, 3, 4);

                BattleUnitState enemy = BattleTestFixture.BuildUnit(
                    "dragon_usage_enemy",
                    "enemies",
                    new Vector2I(5, 4),
                    currentHp: 100
                );
                enemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);

                state = BattleTestFixture.BuildFlatState(
                    $"dragon_scale_usage_{worldStep}",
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
                state.PhaseKind = BattlePhaseKind.UnitActing;
                state.active_unit_id = wearer.unit_id;
                return new BoilRuntimeFixture(
                    snapshot,
                    characters,
                    runtime,
                    state,
                    wearer,
                    worldStep
                );
            }
            catch
            {
                BattleTestFixture.DisposeBattleFixture(runtime, state);
                characters.Dispose();
                throw;
            }
        }

        internal BattleAvailableSkillEntry FindBoilEntry() =>
            new BattleSkillAvailabilityService(
                _snapshot.Skills,
                _snapshot.EquipmentAbilityBindings,
                _snapshot.Items
            ).BuildView(new BattleSkillAvailabilityQuery
            {
                User = Wearer,
                IncludeKnownSkills = false,
                IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = _worldStep,
                BattleState = State,
            }).SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == BoilSkillId);

        internal void ActivateBoil()
        {
            BattleAvailableSkillEntry entry = FindBoilEntry();
            if (entry?.IsSelectable != true)
                throw new InvalidOperationException("dragon blood boil must be selectable");
            BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
                Wearer,
                Wearer,
                entry,
                BoilSkillId
            );
            try
            {
                BattlePreview preview = Runtime.PreviewCommand(command);
                if (preview?.allowed != true)
                {
                    throw new InvalidOperationException(
                        "dragon blood boil preview rejected: "
                            + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())
                    );
                }
                using BattleEventBatch batch = Runtime.IssueCommand(command);
                if (batch == null || !Wearer.HasStatusEffect(BoilStatusId))
                {
                    throw new InvalidOperationException(
                        "dragon blood boil execution failed: "
                            + string.Join(" | ", batch?.LogLinesTyped ?? Array.Empty<string>())
                    );
                }
            }
            finally
            {
                BattleTestFixture.DisposeBattleCommand(command);
            }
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
