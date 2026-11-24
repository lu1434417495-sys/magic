using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_viper_moving_domain_regression : LifecycleTestSceneTree
{
    private const string BindingId = "viper_moving_domain_binding";
    private const string SkillId = "equipment_viper_toxic_domain";
    private const string FullTraitId = "gear_set.vipers_kiss.10.one_with_all_venoms";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestHighestTierCadenceExpiryAndCapacity();
            TestSourceLossCleansActivationButPreservesCadence();
            TestSourceMovementSpawnFootprintAndWallContacts();
            TestPreviewAndDetachedCopyAreReadOnly();
            TestDynamicSaveDcFreezesFromConstitution();
        }
        catch (Exception ex)
        {
            _test.Fail($"Viper moving domain regression crashed: {ex}");
        }
        RequestTestExit(_test.Finish("Viper moving domain regression"));
    }

    private void TestHighestTierCadenceExpiryAndCapacity()
    {
        using var fixture = new Fixture(includeFullTrait: true);
        int baselineCapacity = fixture.Enemy.GetMovePointCapacity();
        fixture.Activate();

        BattleEquipmentMovingAreaActivationState activation = fixture.State
            .EquipmentMovingAreaState.Activations.Values.Single();
        _test.Eq(activation.Priority, 300, "提交时应从同一徽章来源选择最高的十件档。" );
        _test.Eq(activation.Radius, 3, "十件档领域半径应冻结为3格。" );
        _test.Eq(activation.ExpiresAtTu, 240, "十件档应冻结绝对240TU截止。" );
        _test.True(fixture.Holder.HasStatusEffect("viper_venom_avatar"), "十件激活应建立稳定化身marker。" );
        _test.Eq(
            BattleEquipmentDefenseRules.ArmorClassBonus(
                fixture.State,
                fixture.Holder,
                fixture.Runtime.GetGridService()
            ),
            2,
            "十件化身期间应由领域activation提供AC+2。"
        );
        _test.Eq(fixture.Enemy.GetCurrentHp(), 98, "激活时域内敌人应立即受到2D1接触伤害。" );
        _test.Eq(fixture.Enemy.GetMovePointCapacity(), baselineCapacity - 1, "高级领域内移动点上限应降低1。" );

        fixture.Move(fixture.Enemy, new Vector2I(8, 2));
        _test.Eq(fixture.Enemy.GetMovePointCapacity(), baselineCapacity, "离域后容量惩罚应立即结束且不回填已花点数。" );
        fixture.Move(fixture.Enemy, new Vector2I(3, 2));
        _test.Eq(fixture.Enemy.GetCurrentHp(), 98, "同TU离开重进不得绕过共享目标节流。" );

        using var timelineBatch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(fixture.Runtime, timelineBatch,
            BattleEffectOrigin.Timeline("timeline_tick"),
            () => fixture.Runtime._timeline_driver.ApplyTimelineStep(timelineBatch, 240));
        _test.Eq(fixture.Enemy.GetCurrentHp(), 92, "[0,240)只应在0/60/120/180结算四次，不补240端点跳。" );
        _test.Eq(fixture.State.EquipmentMovingAreaState.Activations.Count, 0, "240TU应先撤销领域。" );
        _test.False(fixture.Holder.HasStatusEffect("viper_venom_avatar"), "领域到期应精确清理化身marker。" );
        _test.Eq(
            BattleEquipmentDefenseRules.ArmorClassBonus(
                fixture.State,
                fixture.Holder,
                fixture.Runtime.GetGridService()
            ),
            0,
            "化身结束应清理AC grant。"
        );
        _test.Eq(fixture.Enemy.GetMovePointCapacity(), baselineCapacity, "领域到期应清理容量惩罚。" );
    }

    private void TestSourceLossCleansActivationButPreservesCadence()
    {
        using var fixture = new Fixture(includeFullTrait: true);
        fixture.Activate();
        string cadenceKey = BattleEquipmentMovingAreaState.CadenceKey(
            fixture.Enemy.unit_id,
            "viper_toxic_domain"
        );
        _test.Eq(fixture.State.EquipmentMovingAreaState.NextEligibleTuByTargetGroup[cadenceKey], 60,
            "初始接触应在伤害前领取共享60TU节流。" );

        BattleUnitState transferee = BattleTestFixture.BuildUnit(
            "viper_domain_transferee",
            "ally",
            new Vector2I(1, 4),
            currentHp: 100
        );
        fixture.State.SetUnit(transferee);
        fixture.State.ally_unit_ids.Add(transferee.unit_id);
        fixture.Runtime.GetGridService().PlaceUnit(
            fixture.State,
            transferee,
            transferee.GetAnchorCoord(),
            ignore_height: true,
            notifyPosition: false
        );
        fixture.Holder.ReplaceEquipmentAbilityProjectionTyped(
            Array.Empty<BattleEquipmentAbilitySourceState>(),
            null
        );
        fixture.InstallSource(transferee);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(fixture.State.EquipmentMovingAreaState.Activations.Count, 0,
            "徽章实例转移也应立即结束原佩戴者领域，不能沿相同effective key继续锚定旧单位。" );
        _test.False(fixture.Holder.HasStatusEffect("viper_venom_avatar"), "来源转移应清理原佩戴者化身。" );
        _test.Eq(fixture.State.EquipmentMovingAreaState.NextEligibleTuByTargetGroup[cadenceKey], 60,
            "来源丢失不得删除battle级目标+组节流。" );

        transferee.ReplaceEquipmentAbilityProjectionTyped(
            Array.Empty<BattleEquipmentAbilitySourceState>(),
            null
        );
        fixture.InstallSource();
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(fixture.State.EquipmentMovingAreaState.Activations.Count, 0,
            "重新佩戴只能恢复静态来源，不能复活旧领域或退还使用。" );
    }

    private void TestSourceMovementSpawnFootprintAndWallContacts()
    {
        using (var fixture = new Fixture(includeFullTrait: true))
        {
            fixture.Activate();
            fixture.Move(fixture.Enemy, new Vector2I(8, 2));
            fixture.State.timeline.current_tu = 60;
            fixture.Move(fixture.Holder, new Vector2I(6, 2));
            _test.Eq(
                fixture.Enemy.GetCurrentHp(),
                96,
                "领域来源移动后也应从提交位置扫描接触。"
            );

            BattleUnitState spawned = BattleTestFixture.BuildUnit(
                "viper_spawned_enemy",
                "enemy",
                new Vector2I(7, 3),
                currentHp: 100
            );
            using var batch = new BattleEventBatch();
            fixture.InBoundary(
                batch,
                () =>
                {
                    fixture.State.SetUnit(spawned);
                    fixture.State.enemy_unit_ids.Add(spawned.unit_id);
                    fixture.Runtime.GetGridService().PlaceUnit(
                        fixture.State,
                        spawned,
                        spawned.GetAnchorCoord(),
                        ignore_height: true
                    );
                }
            );
            _test.Eq(spawned.GetCurrentHp(), 98, "域内生成单位应在落位提交时立即结算接触。" );
        }

        using (var footprint = new Fixture(
            includeFullTrait: false,
            holderCoord: new Vector2I(2, 2),
            enemyCoord: new Vector2I(5, 2),
            holderBodySize: BattleUnitState.BodySizeLarge
        ))
        {
            footprint.Activate();
            _test.Eq(
                footprint.Enemy.GetCurrentHp(),
                99,
                "领域距离应使用完整source footprint，不能只看anchor。"
            );
        }

        using (var blocked = new Fixture(includeFullTrait: false))
        {
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "viper_domain_wall",
                ProfileId = "viper_domain_wall",
                SourceUnitId = "other",
                AnchorCoord = blocked.Holder.GetAnchorCoord(),
                RadiusCells = 0,
                AreaPattern = "diamond",
                RemainingTu = 240,
                CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(
                new[] { new BattleBarrierLayerState { LayerId = "wall", Order = 1 } }
            );
            blocked.State.PutLayeredBarrierField("viper_domain_wall", barrier);
            _test.Eq(
                BattleEquipmentMovingAreaRules.CoversCell(
                    blocked.State,
                    blocked.Runtime.GetGridService(),
                    blocked.Holder,
                    blocked.Enemy.GetAnchorCoord(),
                    2
                ),
                BattleEquipmentMovingAreaRules.CoversTarget(
                    blocked.State,
                    blocked.Runtime.GetGridService(),
                    blocked.Holder,
                    blocked.Enemy,
                    2
                ),
                "单格目标的cell overlay与runtime target墙判定应完全一致。"
            );
            blocked.Activate();
            _test.Eq(blocked.Enemy.GetCurrentHp(), 100, "完整墙边界应阻断领域接触。" );
            blocked.State.RemoveLayeredBarrierFieldPayload("viper_domain_wall");
            _test.Eq(
                BattleEquipmentMovingAreaRules.CoversCell(
                    blocked.State,
                    blocked.Runtime.GetGridService(),
                    blocked.Holder,
                    blocked.Enemy.GetAnchorCoord(),
                    2
                ),
                BattleEquipmentMovingAreaRules.CoversTarget(
                    blocked.State,
                    blocked.Runtime.GetGridService(),
                    blocked.Holder,
                    blocked.Enemy,
                    2
                ),
                "单格目标的cell overlay与runtime target通行判定应完全一致。"
            );
            blocked.Runtime.ProcessTimedEquipmentEffects(new BattleEventBatch());
            _test.Eq(blocked.Enemy.GetCurrentHp(), 99, "被墙阻断的尝试不得提前领取接触节流。" );
        }
    }

    private void TestPreviewAndDetachedCopyAreReadOnly()
    {
        using var fixture = new Fixture(includeFullTrait: true);
        fixture.Activate();
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(
            fixture.State,
            fixture.Holder
        );
        _test.Eq(detached.State.EquipmentMovingAreaState.Activations.Count, 1,
            "detached preview必须复制战斗级领域activation。" );
        _test.Eq(detached.State.EquipmentMovingAreaState.NextEligibleTuByTargetGroup.Count, 1,
            "detached preview必须复制共享cadence。" );

        int liveActivationCount = fixture.State.EquipmentMovingAreaState.Activations.Count;
        int liveCadenceCount = fixture.State.EquipmentMovingAreaState.NextEligibleTuByTargetGroup.Count;
        fixture.Runtime.OnEquipmentTemporalGrantedSkill(
            new BattleEquipmentAbilityGrantedSkillUsedContext
            {
                SourceUnit = fixture.Holder,
                BattleState = fixture.State,
                BindingId = BindingId,
                SkillId = SkillId,
                IsPreview = true,
            }
        );
        _test.Eq(fixture.State.EquipmentMovingAreaState.Activations.Count, liveActivationCount,
            "非detached preview必须fail closed且不得reconcile正式activation。" );
        _test.Eq(fixture.State.EquipmentMovingAreaState.NextEligibleTuByTargetGroup.Count, liveCadenceCount,
            "非detached preview不得写正式cadence。" );
        var previews = new List<BattleEquipmentAbilityActionPreviewResult>();
        fixture.Runtime.OnEquipmentTemporalGrantedSkill(
            new BattleEquipmentAbilityGrantedSkillUsedContext
            {
                SourceUnit = detached.GetUnit(fixture.Holder.unit_id),
                BattleState = detached.State,
                BindingId = BindingId,
                SkillId = SkillId,
                IsPreview = true,
                IsDetachedPreview = true,
                PreviewActionSink = previews.Add,
            }
        );
        _test.Eq(fixture.State.EquipmentMovingAreaState.Activations.Count, liveActivationCount,
            "领域preview不得改正式activation。" );
        _test.Eq(fixture.State.EquipmentMovingAreaState.NextEligibleTuByTargetGroup.Count, liveCadenceCount,
            "领域preview不得领取正式cadence。" );
        _test.True(previews.Any(result => result.ActionKind == "moving_area"),
            "领域preview应公开typed moving_area结果。" );
    }

    private void TestDynamicSaveDcFreezesFromConstitution()
    {
        BattleUnitState holder = BattleTestFixture.BuildUnit(
            "viper_dc_holder",
            "ally",
            new Vector2I(1, 1),
            currentHp: 100
        );
        holder.attribute_snapshot.SetValue("constitution", 18);
        holder.attribute_snapshot.SetValue("character_level", 10);
        holder.attribute_snapshot.SetValue(
            "spell_proficiency_bonus",
            AttributeSnapshot.CalculateSpellProficiencyBonus(10)
        );
        var definition = new EquipmentMovingAreaDefinition
        {
            ActivationSkillId = SkillId,
            RequiresSave = true,
            SaveDcMode = "caster_spell",
            SaveDcSourceAbility = "constitution",
            SaveAbility = "constitution",
            SaveTag = "poison",
            SaveDcBonus = 2,
            DamageTag = "poison",
            DamageDiceCount = 2,
            DamageDiceSides = 6,
        };
        int dc = BattleEquipmentMovingAreaActionResolver.ResolveFrozenSaveDc(holder, definition);
        _test.Eq(dc, 18, "10级、体质18、传奇毒术+2应冻结为DC18。" );
        holder.attribute_snapshot.SetValue("constitution", 10);
        _test.Eq(dc, 18, "已冻结DC值不应随后续属性变化被重算。" );
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Holder;
        internal readonly BattleUnitState Enemy;

        internal Fixture(
            bool includeFullTrait,
            Vector2I? holderCoord = null,
            Vector2I? enemyCoord = null,
            int holderBodySize = BattleUnitState.BodySizeMedium
        )
        {
            var definitions = new[]
            {
                new EquipmentMovingAreaDefinition
                {
                    AreaId = "viper_domain_base",
                    ActivationSkillId = SkillId,
                    ReplacementGroupId = "viper_toxic_domain",
                    Priority = 100,
                    Radius = 2,
                    DurationTu = 120,
                    ContactIntervalTu = 120,
                    TargetTeamFilter = "enemy",
                    DamageDiceCount = 1,
                    DamageDiceSides = 1,
                    DamageTag = "poison",
                },
                new EquipmentMovingAreaDefinition
                {
                    AreaId = "viper_domain_full",
                    ActivationSkillId = SkillId,
                    RequiredTraitId = FullTraitId,
                    ActivatedSourceStatusId = "viper_venom_avatar",
                    ReplacementGroupId = "viper_toxic_domain",
                    Priority = 300,
                    Radius = 3,
                    DurationTu = 240,
                    ContactIntervalTu = 60,
                    TargetTeamFilter = "enemy",
                    DamageDiceCount = 2,
                    DamageDiceSides = 1,
                    DamageTag = "poison",
                    MovementCapacityDelta = -1,
                    SourceArmorClassBonus = 2,
                },
            };
            Runtime.setup(
                equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                {
                    [BindingId] = new()
                    {
                        BindingId = BindingId,
                        Profiles = EquipmentAbilityBindingProfileSet.Of(definitions),
                    },
                }
            );
            Holder = BattleTestFixture.BuildUnit(
                "viper_holder",
                "ally",
                holderCoord ?? new Vector2I(2, 2),
                currentHp: 100
            );
            Holder.SetBodySizeProjection(holderBodySize);
            Enemy = BattleTestFixture.BuildUnit(
                "viper_enemy",
                "enemy",
                enemyCoord ?? new Vector2I(3, 2),
                currentHp: 100
            );
            if (includeFullTrait)
            {
                Holder.ReplaceEffectiveTraitsTyped(
                    TraitTestData.EffectiveTraits(
                        TraitTestData.EffectiveTrait(FullTraitId, FullTraitId, "", "", "")
                    )
                );
            }
            InstallSource();
            State = BattleTestFixture.BuildFlatState("viper_moving_domain", new Vector2I(10, 6));
            BattleTestFixture.InstallUnits(State, new[] { Holder }, new[] { Enemy });
            Runtime.SetupStateForTests(State);
        }

        internal void InstallSource(BattleUnitState unit = null)
        {
            (unit ?? Holder).ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = "instance:viper_badge",
                        EquipmentDefId = "acc_vipers_kiss_badge",
                        SourceEquipmentInstanceId = "instance:viper_badge",
                        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                        AbilityIds = new List<StringName> { BindingId },
                    },
                },
                null
            );
        }

        internal void Activate()
        {
            using var batch = new BattleEventBatch();
            InBoundary(
                batch,
                () => Runtime.OnEquipmentTemporalGrantedSkill(
                    new BattleEquipmentAbilityGrantedSkillUsedContext
                    {
                        SourceUnit = Holder,
                        BindingId = BindingId,
                        SkillId = SkillId,
                        BattleState = State,
                        Batch = batch,
                    }
                )
            );
        }

        internal void Move(BattleUnitState unit, Vector2I coord)
        {
            using var batch = new BattleEventBatch();
            InBoundary(batch, () => Runtime.GetGridService().MoveUnitForce(State, unit, coord));
        }

        internal void InBoundary(BattleEventBatch batch, Action action)
        {
            using var boundary = Runtime.BeginReactionBoundary(batch);
            using var origin = Runtime.EffectExecutionContext.Push(BattleEffectOrigin.PlayerCommand());
            action();
            boundary.Complete();
        }

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
