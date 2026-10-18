using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_aura_movement_regression : LifecycleTestSceneTree
{
    private static readonly StringName RerollBindingId = "terrain_save_reroll_binding";
    private static readonly StringName RerollModifierId = "terrain_save_reroll";
    private static readonly StringName RerollInstanceId = "terrain_save_reroll_instance";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestOrdinaryMoveCommitsLandingBeforeAuraDefeat();
            TestPositionReactionRelocationStopsOriginalPath();
            TestChargeStopsBeforeTerrainContactAfterAuraDefeat();
            TestTerrainContactUsesEquipmentRerollAndCommitsBattleLedger();
            TestDoomShiftKeepsSwapButSkipsMarkedAfterAuraDefeat();
        }
        catch (Exception ex)
        {
            _test.Fail($"Equipment aura movement regression crashed: {ex}");
        }

        RequestTestExit(_test.Finish("Equipment aura movement regression"));
    }

    private void TestTerrainContactUsesEquipmentRerollAndCommitsBattleLedger()
    {
        BattleUnitState mover = BattleTestFixture.BuildUnit(
            "terrain_reroll_mover",
            "enemy",
            new Vector2I(4, 2),
            currentHp: 100
        );
        mover.attribute_snapshot.SetValue("agility", 10);
        using var fixture = new Fixture(Array.Empty<BattleUnitState>(), new[] { mover });
        fixture.AttachSaveReroll(mover);
        BattleTerrainEffectState contact = AddContactSentinel(
            fixture.State,
            mover.GetAnchorCoord()
        );
        contact.contact_save_dc = 15;

        using var batch = new BattleEventBatch();
        BattleTerrainMovementContactResult result = default;
        fixture.InBoundary(
            batch,
            () => result = fixture.Runtime._terrain_effect_system.ResolveMovementContactForUnit(
                mover,
                BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 }, "movement"),
                batch
            )
        );

        _test.True(result.Checked, "the formal terrain contact entry should resolve its save.");
        _test.False(
            result.MovementBlocked,
            "the forced second result should be adopted and allow movement contact to pass."
        );
        _test.Eq(
            contact.terrain_remaining_effective_triggers,
            1,
            "a successful adopted reroll should not consume the terrain trap trigger."
        );
        _test.Eq(
            fixture.State.GetEquipmentPeriodUses(RerollInstanceId, RerollModifierId),
            1,
            "the first failed terrain save should consume the real equipment instance battle ledger."
        );
        _test.True(
            batch.LogLinesTyped.Any(
                line => line.Contains("初次总值 2（失败）")
                    && line.Contains("第二次总值 18（成功）")
                    && line.Contains("采用第二次结果")
            ),
            "the terrain entry should expose both rolls and the adopted successful result."
        );
    }

    private void TestPositionReactionRelocationStopsOriginalPath()
    {
        BattleUnitState mover = BattleTestFixture.BuildUnit(
            "rescued_mover",
            "enemy",
            new Vector2I(5, 2),
            currentHp: 10
        );
        using var fixture = new Fixture(Array.Empty<BattleUnitState>(), new[] { mover });
        BattleTerrainEffectState contact = AddContactSentinel(fixture.State, new Vector2I(4, 2));
        BattleGridService grid = fixture.Runtime.GetGridService();
        bool relocating = false;
        grid.UnitPositionCommitted += (state, unit) =>
        {
            if (
                relocating
                || !ReferenceEquals(unit, mover)
                || mover.GetAnchorCoord() != new Vector2I(4, 2)
            )
            {
                return;
            }
            relocating = true;
            grid.MoveUnitForce(state, mover, new Vector2I(8, 2));
            relocating = false;
        };

        using var batch = new BattleEventBatch();
        BattleValidatedMoveExecutionResult result = new();
        fixture.InBoundary(
            batch,
            () => result = fixture.Runtime._movement_service.MoveUnitAlongValidatedPathTyped(
                mover,
                new[] { new Vector2I(5, 2), new Vector2I(4, 2), new Vector2I(3, 2) },
                new Vector2I(3, 2),
                batch
            )
        );

        _test.True(result.Executed, "落点反应转移前提交的移动步仍应记为执行。" );
        _test.False(result.ReachedTarget, "救援转移后不得沿旧路径继续到原目标。" );
        _test.Eq(result.ExecutedPath.Count, 2, "执行路径应只包含起点和反应后的真实锚点。" );
        _test.Eq(result.ExecutedPath[1], new Vector2I(8, 2), "路径事实应记录救援后的实际位置。" );
        _test.Eq(mover.GetAnchorCoord(), new Vector2I(8, 2), "救援位置不得被旧移动路径覆盖。" );
        _test.True(mover.IsAlive(), "位置反应转移分支应保留存活单位。" );
        _test.Eq(contact.terrain_remaining_effective_triggers, 1, "单位已被转移离开时不得结算旧落点接触。" );
        _test.True(
            batch.LogLinesTyped.Any(line => line.Contains("原移动路径中断")),
            "日志应报告同步位置反应中断了原路径。"
        );
    }

    private void TestOrdinaryMoveCommitsLandingBeforeAuraDefeat()
    {
        BattleUnitState mover = BattleTestFixture.BuildUnit(
            "ordinary_mover",
            "enemy",
            new Vector2I(5, 2),
            currentHp: 1
        );
        using var fixture = new Fixture(Array.Empty<BattleUnitState>(), new[] { mover });
        BattleTerrainEffectState contact = AddContactSentinel(fixture.State, new Vector2I(4, 2));
        fixture.ActivateAura();

        using var batch = new BattleEventBatch();
        BattleValidatedMoveExecutionResult result = new();
        fixture.InBoundary(
            batch,
            () => result = fixture.Runtime._movement_service.MoveUnitAlongValidatedPathTyped(
                mover,
                new[] { new Vector2I(5, 2), new Vector2I(4, 2), new Vector2I(3, 2) },
                new Vector2I(3, 2),
                batch
            )
        );

        _test.True(result.Executed, "光环致死前已经提交的第一步仍应记为执行。" );
        _test.False(result.ReachedTarget, "移动者在首个落点死亡后不得继续走到原目标。" );
        _test.Eq(result.ExecutedPath.Count, 2, "执行路径应保留起点和真实致死落点。" );
        _test.Eq(mover.GetAnchorCoord(), new Vector2I(4, 2), "死亡不会把已经提交的落点回滚成起点。" );
        _test.False(mover.IsAlive(), "进入光环后应由正式光环伤害击倒移动者。" );
        _test.Eq(contact.terrain_remaining_effective_triggers, 1, "落点光环已致死时不得再消费同格地形接触。" );
        _test.True(
            batch.LogLinesTyped.Any(line => line.Contains("移动在已提交位置中断")),
            "战斗日志应明确区分已提交落点与后续移动中断。"
        );
    }

    private void TestChargeStopsBeforeTerrainContactAfterAuraDefeat()
    {
        BattleUnitState charger = BattleTestFixture.BuildUnit(
            "charge_mover",
            "enemy",
            new Vector2I(5, 2),
            currentHp: 1
        );
        using var fixture = new Fixture(Array.Empty<BattleUnitState>(), new[] { charger });
        BattleTerrainEffectState contact = AddContactSentinel(fixture.State, new Vector2I(4, 2));
        fixture.ActivateAura();
        SkillDefinition skill = BuildChargeSkill();
        CombatCastVariantDefinition variant = skill.CombatProfile.CastVariants[0];

        using var batch = new BattleEventBatch();
        bool handled = false;
        fixture.InBoundary(
            batch,
            () => handled = fixture.Runtime._charge_resolver.handle_charge_skill_command_result(
                charger,
                skill,
                variant,
                BattleGroundSkillValidationResult.AllowedResult(
                    "可施放。",
                    new[] { new Vector2I(3, 2) },
                    direction: Vector2I.Left,
                    distance: 2,
                    resolvedAnchorCoord: new Vector2I(3, 2)
                ),
                batch
            )
        );

        _test.True(handled, "已提交一步的冲锋应作为已处理命令返回。" );
        _test.Eq(charger.GetAnchorCoord(), new Vector2I(4, 2), "冲锋应停在触发致死光环的真实落点。" );
        _test.False(charger.IsAlive(), "冲锋者进入光环后应被击倒。" );
        _test.Eq(contact.terrain_remaining_effective_triggers, 1, "冲锋落点光环已致死时不得继续结算地形接触。" );
        _test.True(
            batch.LogLinesTyped.Any(line => line.Contains("冲锋在已提交位置中断")),
            "冲锋日志应报告落点已提交后发生的中断。"
        );
        _test.False(
            batch.LogLinesTyped.Any(line => line.Contains("向左冲锋 1 格")),
            "落点致死后不得再写入活体冲锋成功日志。"
        );
    }

    private void TestDoomShiftKeepsSwapButSkipsMarkedAfterAuraDefeat()
    {
        BattleUnitState swapTarget = BattleTestFixture.BuildUnit(
            "swap_target",
            "ally",
            new Vector2I(4, 2),
            currentHp: 20
        );
        BattleUnitState actor = BattleTestFixture.BuildUnit(
            "swap_actor",
            "enemy",
            new Vector2I(7, 2),
            currentHp: 1
        );
        using var fixture = new Fixture(new[] { swapTarget }, new[] { actor });
        fixture.ActivateAura();

        using var batch = new BattleEventBatch();
        BattleSpecialSkillResult result = default;
        fixture.InBoundary(
            batch,
            () => result = fixture.Runtime._special_skill_resolver.ApplyDoomShiftEffectResult(
                actor,
                swapTarget,
                batch
            )
        );

        _test.True(result.Applied, "换位已提交时特殊效果应报告已应用。" );
        _test.Eq(actor.GetAnchorCoord(), new Vector2I(4, 2), "施术者死亡也不得回滚已提交的换位落点。" );
        _test.Eq(swapTarget.GetAnchorCoord(), new Vector2I(7, 2), "另一单位应保留原子换位后的落点。" );
        _test.False(actor.IsAlive(), "换位进入光环的施术者应被击倒。" );
        _test.False(actor.HasStatusEffect("marked"), "施术者在落点反应中死亡后不得继续施加 marked。" );
        _test.True(
            result.LogLines.Any(line => line.Contains("marked 不再施加")),
            "特殊技能结果应报告换位已提交但后续状态中断。"
        );
    }

    private static BattleTerrainEffectState AddContactSentinel(
        BattleState state,
        Vector2I coord
    )
    {
        var effect = new BattleTerrainEffectState
        {
            field_instance_id = $"contact_sentinel_{coord.X}_{coord.Y}",
            effect_id = "contact_sentinel",
            effect_type = "terrain_effect",
            display_name = "接触哨兵",
            target_team_filter = "any",
            terrain_contact_mode = "interrupt_movement_on_failed_save",
            terrain_remaining_effective_triggers = 1,
            contact_save_dc = 99,
            contact_save_ability = "agility",
            contact_save_tag = "movement",
            remaining_tu = 100,
        };
        state.GetCell(coord).timed_terrain_effects.Add(effect);
        return effect;
    }

    private static SkillDefinition BuildChargeSkill()
    {
        StringName skillId = "equipment_aura_movement_charge_probe";
        CombatCastVariantDefinition variant = TestSkillDefinitionProjection.BuildCastVariant(
            "charge_line",
            0,
            new[] { TestSkillDefinitionProjection.BuildEffect("charge") },
            targetMode: "ground",
            requiredCoordCount: 1
        );
        return TestSkillDefinitionProjection.BuildSkill(
            skillId,
            displayName: "光环移动冲锋测试",
            tags: new[] { new StringName("melee"), new StringName("charge") },
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                skillId,
                targetMode: "ground",
                targetTeamFilter: "any",
                rangeValue: 3,
                castVariants: new[] { variant }
            )
        );
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Holder;

        internal Fixture(
            IReadOnlyList<BattleUnitState> additionalAllies,
            IReadOnlyList<BattleUnitState> enemies
        )
        {
            var profiles = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                ["aura_binding"] = new()
                {
                    BindingId = "aura_binding",
                    TemporalProfiles = new[]
                    {
                        new EquipmentTemporalProfileDefinition
                        {
                            ProfileId = "aura_profile",
                            RequiredStatusId = "aura_form",
                            DamageAuraRadius = 2,
                            DamageAuraDiceCount = 1,
                            DamageAuraDiceSides = 1,
                            DamageAuraTag = "lightning",
                            DamageAuraIntervalTu = 120,
                        }
                    }
                },
                [RerollBindingId] = new()
                {
                    BindingId = RerollBindingId,
                    SaveModifiers = new[]
                    {
                        new EquipmentSaveModifierDefinition
                        {
                            ModifierId = RerollModifierId,
                            RequiredDamageTags = Array.Empty<StringName>(),
                            SourceTeamFilter = "any",
                            RerollOnFailure = true,
                            Priority = 100,
                            UsagePeriod = EquipmentAbilityUsagePeriodKind.PerBattle,
                            MaxUses = 1,
                        },
                    },
                },
            };
            Runtime.setup(equipment_ability_bindings: profiles);
            Holder = BattleTestFixture.BuildUnit("aura_holder", "ally", new Vector2I(2, 2), currentHp: 100);
            Holder.ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = "instance:aura_binding",
                        EquipmentDefId = "item:aura_binding",
                        SourceEquipmentInstanceId = "instance:aura_binding",
                        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                        AbilityIds = new List<StringName> { "aura_binding" },
                    }
                },
                null
            );
            var allies = new List<BattleUnitState> { Holder };
            if (additionalAllies != null)
                allies.AddRange(additionalAllies);
            State = BattleTestFixture.BuildFlatState("equipment_aura_movement", new Vector2I(10, 6));
            BattleTestFixture.InstallUnits(State, allies, enemies ?? Array.Empty<BattleUnitState>());
            Runtime.SetupStateForTests(State);
        }

        internal void AttachSaveReroll(BattleUnitState unit)
        {
            unit.ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = $"projected:{RerollInstanceId}",
                        EquipmentDefId = "item.test.terrain_save_reroll",
                        SourceEquipmentInstanceId = RerollInstanceId,
                        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                        AbilityIds = new List<StringName> { RerollBindingId },
                    },
                },
                null
            );
        }

        internal void ActivateAura()
        {
            Holder.SetStatusEffect(
                new BattleStatusEffectState
                {
                    status_id = "aura_form",
                    duration = 240,
                    stacks = 1,
                    remove_on_source_deactivated = true,
                    source_provenance_unit_id = Holder.unit_id,
                    source_provenance_binding_id = "aura_binding",
                    source_provenance_effective_key = "instance:aura_binding",
                    source_provenance_source_kind = "player_persistent_equipment",
                }
            );
            using var batch = new BattleEventBatch();
            InBoundary(
                batch,
                () => Runtime.OnEquipmentTemporalGrantedSkill(
                    new BattleEquipmentAbilityGrantedSkillUsedContext
                    {
                        SourceUnit = Holder,
                        BindingId = "aura_binding",
                        SkillId = "activate_aura",
                        BattleState = State,
                        Batch = batch,
                    }
                )
            );
        }

        internal void InBoundary(BattleEventBatch batch, Action action)
        {
            using var boundary = Runtime.BeginReactionBoundary(batch);
            using var originScope = Runtime.EffectExecutionContext.Push(
                BattleEffectOrigin.PlayerCommand()
            );
            try
            {
                action();
                boundary.Complete();
            }
            catch
            {
                Runtime.AbortActiveReactionBoundary();
                throw;
            }
        }

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
