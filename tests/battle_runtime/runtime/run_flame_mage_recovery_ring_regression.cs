using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// 烈焰法师转化戒指的正式内容链回归：装备入口、source-bound 准备、
// finalized HP 伤害恢复、状态消费、每日次数及卸装清理均走生产定义。
public partial class run_flame_mage_recovery_ring_regression : LifecycleTestSceneTree
{
    private static readonly StringName RingItemId = "acc_flame_mage_ring_2_4";
    private static readonly StringName RingBindingId = "binding.equipment.flame_mage.ring_2";
    private static readonly StringName ReadySkillId = "equipment_flame_mage_ring_2_ready";
    private static readonly StringName ReadyGrantId = "grant.flame_mage.ring_2_ready";
    private static readonly StringName ReadyStatusId = "flame_mage_ring_2_ready";
    private const int WorldStep = 27;

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestCanonicalPrepareRecoveryConsumptionAndDailyLimit();
            TestUnequipClearsSourceBoundPreparation();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Flame Mage recovery ring regression"));
    }

    private void TestCanonicalPrepareRecoveryConsumptionAndDailyLimit()
    {
        using RingFixture fixture = RingFixture.Build("recovery");
        BattleAvailableSkillEntry entry = fixture.FindReadyEntry();
        _test.True(entry.IsSelectable, "正式转化戒应提供可用的每日准备技能入口。");
        _test.Eq(entry.EquipmentBindingId, RingBindingId, "准备入口应来自正式转化戒 binding。");
        _test.Eq(entry.EquipmentGrantedActionId, ReadyGrantId, "准备入口应保留正式 grant id。");

        int mpBefore = fixture.Wearer.GetCurrentMp();
        BattlePreview preview = fixture.Runtime.PreviewCommand(fixture.BuildPrepareCommand(entry));
        _test.True(preview?.allowed == true, "1 AP/0 MP 的正式准备命令应通过 canonical preview。");
        using (BattleEventBatch batch = fixture.Runtime.IssueCommand(fixture.BuildPrepareCommand(entry)))
        {
            _test.True(batch != null, "正式准备命令应返回事件批次。");
        }
        _test.Eq(fixture.Wearer.GetCurrentAp(), 1, "准备技能应消耗 1 AP。");
        _test.Eq(fixture.Wearer.GetCurrentMp(), mpBefore, "准备技能应保持 0 MP 消耗。");

        BattleStatusEffectState prepared = fixture.Wearer.GetStatusEffect(ReadyStatusId);
        _test.True(prepared != null, "正式 on_granted_skill_used reaction 应施加准备状态。");
        if (prepared != null)
        {
            _test.Eq(prepared.duration, 120, "准备状态应持续 120 TU。");
            _test.True(prepared.remove_on_source_deactivated, "准备状态必须声明随装备来源失效清除。");
            _test.Eq(prepared.source_provenance_unit_id, fixture.Wearer.unit_id, "准备状态应记录持有者来源。");
            _test.Eq(prepared.source_provenance_source_kind, new StringName("player_persistent_equipment"), "准备状态应记录正式装备来源类型。");
            _test.Eq(prepared.source_provenance_binding_id, RingBindingId, "准备状态应记录正式转化戒 binding。");
            _test.Eq(prepared.source_provenance_action_id, new StringName("action.flame_mage.ring_2.prepare"), "准备状态应记录正式 apply action。");
        }

        AttackEffectResolutionResult first = fixture.DamageWearer(10, "force");
        _test.Eq(first.HpDamage, 10, "非火焰敌方伤害应记录 10 点实际 HP 损失。");
        _test.Eq(fixture.Wearer.GetCurrentHp(), 45, "10 点伤害应先结算，再由转化戒恢复 5 HP。");
        _test.False(fixture.Wearer.HasStatusEffect(ReadyStatusId), "第一次合格伤害后应消费准备状态。");

        AttackEffectResolutionResult second = fixture.DamageWearer(10, "force");
        _test.Eq(second.HpDamage, 10, "第二次敌方伤害仍应正常造成 10 点 HP 损失。");
        _test.Eq(fixture.Wearer.GetCurrentHp(), 35, "准备已消费后第二击不得再次恢复。");

        EquipmentInstanceState ring = fixture.Wearer
            .GetEquipmentView()
            .GetEquippedInstance("ring_2");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                ring,
                ReadyGrantId,
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
                    EquipmentAbilityUsagePeriodKind.PerWorldDay,
                    WorldStep
                )
            ),
            1,
            "正式准备命令应在戒指实例上消费当日一次额度。"
        );

        fixture.BeginNewAction();
        BattleAvailableSkillEntry exhausted = fixture.FindReadyEntry();
        _test.False(exhausted.IsSelectable, "同一世界日消费状态后也不得再次准备。");
        _test.Eq(exhausted.DisabledReason, new StringName("equipment_skill_usage_exhausted"), "跨行动回合后应报告每日次数耗尽。");
        BattlePreview exhaustedPreview = fixture.Runtime.PreviewCommand(
            fixture.BuildPrepareCommand(exhausted)
        );
        _test.False(exhaustedPreview?.allowed == true, "每日次数耗尽的正式命令应被 canonical preview 拒绝。");
    }

    private void TestUnequipClearsSourceBoundPreparation()
    {
        using RingFixture fixture = RingFixture.Build("unequip");
        BattleAvailableSkillEntry entry = fixture.FindReadyEntry();
        using (BattleEventBatch batch = fixture.Runtime.IssueCommand(fixture.BuildPrepareCommand(entry)))
        {
            _test.True(batch != null, "卸装用例前应能通过正式命令建立准备状态。");
        }
        _test.True(fixture.Wearer.HasStatusEffect(ReadyStatusId), "卸装前准备状态应存在。");

        EquipmentInstanceState removed = fixture.Wearer
            .GetEquipmentView()
            .PopEquippedInstance("ring_2");
        _test.True(removed != null && removed.item_id == RingItemId, "应从 battle-local 装备视图卸下正式转化戒实例。");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Wearer);

        _test.False(fixture.Wearer.HasStatusEffect(ReadyStatusId), "转化戒来源失效时应清除 source-bound 准备状态。");
        _test.False(
            fixture.Wearer.GetEquipmentAbilitySourcesReadViewTyped()
                .Any(source => source?.AbilityIds?.Contains(RingBindingId) == true),
            "卸下转化戒后正式装备能力来源应同步消失。"
        );
    }

    private sealed class RingFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters;
        private bool _disposed;

        private RingFixture(
            CharacterManagementModule characters,
            BattleRuntimeModule runtime,
            ContentSnapshot snapshot,
            BattleUnitState wearer,
            BattleUnitState enemy,
            BattleState state
        )
        {
            _characters = characters;
            Runtime = runtime;
            Snapshot = snapshot;
            Wearer = wearer;
            Enemy = enemy;
            State = state;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal ContentSnapshot Snapshot { get; }
        internal BattleUnitState Wearer { get; }
        internal BattleUnitState Enemy { get; }
        internal BattleState State { get; }

        internal static RingFixture Build(string label)
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            PartyState party = BuildParty(label);
            var characters = new CharacterManagementModule();
            BattleRuntimeModule runtime = null;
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
                    throw new InvalidOperationException("Recovery ring fixture must build one ally.");
                BattleUnitState wearer = allies[0];
                wearer.faction_id = "ally";
                wearer.SetAnchorCoord(new Vector2I(1, 1));
                wearer.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
                wearer.attribute_snapshot.SetValue(AttributeService.MP_MAX, 20);
                wearer.SetCombatResources(50, 20, 30, 0, 2, 4);

                BattleUnitState enemy = BattleTestFixture.BuildUnit(
                    $"flame_ring_enemy_{label}",
                    "enemy",
                    new Vector2I(2, 1),
                    currentHp: 100
                );
                enemy.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
                enemy.SetEquipmentView(new EquipmentState());

                BattleState state = BattleTestFixture.BuildFlatState(
                    $"flame_ring_{label}",
                    new Vector2I(6, 6)
                );
                state.ReplaceEnvironmentSnapshot(
                    BattleEnvironmentSnapshot.FromBattleStartContext(
                        new Godot.Collections.Dictionary { ["world_step"] = WorldStep }
                    )
                );
                BattleTestFixture.InstallUnits(state, new[] { wearer }, new[] { enemy });
                runtime.SetupStateForTests(state);
                Activate(wearer, state);
                return new RingFixture(
                    characters,
                    runtime,
                    snapshot,
                    wearer,
                    enemy,
                    state
                );
            }
            catch
            {
                BattleTestFixture.DisposeRuntime(runtime);
                characters.Dispose();
                throw;
            }
        }

        internal BattleAvailableSkillEntry FindReadyEntry()
        {
            BattleSkillAvailabilityView view = new BattleSkillAvailabilityService(
                Snapshot.Skills,
                Snapshot.EquipmentAbilityBindings,
                Snapshot.Items
            ).BuildView(
                new BattleSkillAvailabilityQuery
                {
                    User = Wearer,
                    IncludeKnownSkills = false,
                    IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                    WorldStep = WorldStep,
                    BattleState = State,
                }
            );
            return view.SkillEntries.Single(
                candidate => candidate?.EntryRef.SkillId == ReadySkillId
                    && candidate.EquipmentBindingId == RingBindingId
                    && candidate.EquipmentGrantedActionId == ReadyGrantId
            );
        }

        internal BattleCommand BuildPrepareCommand(BattleAvailableSkillEntry entry)
        {
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = Wearer.unit_id,
                skill_entry_id = entry.EntryRef.SkillEntryId,
                skill_id = entry.EntryRef.SkillId,
                target_unit_id = Wearer.unit_id,
                target_coord = Wearer.GetAnchorCoord(),
            };
            command.AddTargetUnitId(Wearer.unit_id);
            return command;
        }

        internal AttackEffectResolutionResult DamageWearer(int amount, StringName damageTag)
        {
            CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
                "damage",
                power: amount,
                damageTag: damageTag
            );
            return Runtime.GetDamageResolver().ResolveEffects(
                Enemy,
                Wearer,
                new[] { effect },
                DamageResolutionContext
                    .Create(
                        criticalHit: false,
                        attackSuccess: true,
                        secondaryHitSuccess: false,
                        skillId: "test_flame_ring_non_fire_hit"
                    )
                    .WithBattleState(State)
            );
        }

        internal void BeginNewAction()
        {
            Wearer.ResetPerTurnCharges();
            Activate(Wearer, State);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
            _characters.Dispose();
        }

        private static PartyState BuildParty(string label)
        {
            var equipment = new EquipmentState();
            equipment.SetEquippedEntry(
                "ring_2",
                RingItemId,
                new[] { new StringName("ring_2") },
                EquipmentInstanceState.CreateInstance(
                    RingItemId,
                    $"eq_flame_ring_2_{label}"
                )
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
            return party;
        }

        private static void Activate(BattleUnitState wearer, BattleState state)
        {
            wearer.SetCombatResources(
                wearer.GetCurrentHp(),
                wearer.GetCurrentMp(),
                30,
                0,
                2,
                4
            );
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = wearer.unit_id;
        }
    }
}
