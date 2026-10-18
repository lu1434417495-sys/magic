using System;
using System.Collections.Generic;
using Godot;

// §6.1：装备 reaction TU 冷却（cooldown_tu）通用 ABI 回归。
// 覆盖：触发后冷却期内不再触发；恰在第 N TU 边界恢复；preview 走同一只读 gate 且不
// 写入冷却（冷却中 preview 不再投影该动作）；duplicate（battle-local 复制）后冷却
// 保留并按冷却 gate 结算；authoring 校验（负 cooldown 拒绝）与 DTO→import→projection
// 贯通。
public partial class run_equipment_reaction_cooldown_regression : LifecycleTestSceneTree
{
    private static readonly StringName CooldownBindingId = "binding.test.reaction_cooldown";
    private static readonly StringName FinalizedBindingId = "binding.test.finalized_cooldown";
    private static readonly StringName TestSkillId = "test_reaction_cooldown_skill";
    private const int CooldownTu = 40;
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestContentProjectionAndValidation();
            TestCooldownBlocksAndBoundaryRecovery();
            TestPreviewUsesReadOnlyGateAndDoesNotWrite();
            TestDuplicateStatePreservesCooldown();
        }
        catch (Exception ex)
        {
            _test.Fail($"Equipment reaction cooldown regression crashed: {ex}");
        }

        RequestTestExit(_test.Finish("Equipment reaction cooldown regression"));
    }

    private void TestContentProjectionAndValidation()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult accepted = registry.Rebuild(
            new[] { BuildAuthoringPack(CooldownTu) },
            BuildValidationContext()
        );
        _test.True(
            accepted.Success,
            $"a reaction with cooldown_tu should build: {FormatErrors(accepted.Errors)}"
        );
        EquipmentAbilityBindingDefinition definition =
            registry.GetBindingDefinitionsTyped()[CooldownBindingId];
        _test.Eq(
            definition?.Reactions?[0]?.CooldownTu,
            CooldownTu,
            "the projected reaction should carry cooldown_tu."
        );
        _test.Eq(
            definition?.Reactions?[0]?.CooldownTu >= 0,
            true,
            "projected cooldown_tu should stay non-negative."
        );

        EquipmentAbilityRegistryBuildResult negative = registry.Rebuild(
            new[] { BuildAuthoringPack(-5) },
            BuildValidationContext()
        );
        _test.False(negative.Success, "a negative cooldown_tu should be rejected.");
        AssertErrorContains(negative.Errors, "EQA_REACTION_COOLDOWN_INVALID", "cooldown_tu");

        EquipmentAbilityRegistryBuildResult zero = registry.Rebuild(
            new[] { BuildAuthoringPack(0) },
            BuildValidationContext()
        );
        _test.True(
            zero.Success,
            $"cooldown_tu 0 (no cooldown) should build: {FormatErrors(zero.Errors)}"
        );
    }

    private void TestCooldownBlocksAndBoundaryRecovery()
    {
        using CooldownFixture fixture = CooldownFixture.Create();
        fixture.Holder.SetCurrentHp(50);
        fixture.SetBattleTu(0);

        fixture.ResolveAttackHit();
        _test.Eq(fixture.Holder.GetCurrentHp(), 56, "the first trigger should heal 1D6 (fixed 6).");

        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            56,
            "a second trigger inside the cooldown window must not heal."
        );

        fixture.SetBattleTu(CooldownTu - 1);
        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            56,
            $"triggering at current_tu {CooldownTu - 1} must stay cooled down."
        );

        fixture.SetBattleTu(CooldownTu);
        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            62,
            $"triggering exactly at current_tu {CooldownTu} must recover (boundary is inclusive)."
        );

        fixture.SetBattleTu(CooldownTu + 20);
        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            62,
            "re-triggering 20 TU after the boundary must respect the new cooldown window."
        );

        fixture.SetBattleTu(CooldownTu * 2);
        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            68,
            $"triggering at current_tu {CooldownTu * 2} must recover again."
        );
    }

    private void TestPreviewUsesReadOnlyGateAndDoesNotWrite()
    {
        using CooldownFixture fixture = CooldownFixture.Create();
        fixture.Holder.SetCurrentHp(50);
        fixture.SetBattleTu(0);

        // Preview（与 AI 估值同一 IsPreview 只读 lane）在未冷却时应投影 heal 动作……
        List<BattleEquipmentAbilityActionPreviewResult> sink = new();
        fixture.PreviewFinalizedDamage(sink);
        _test.True(
            sink.Exists(entry =>
                entry.BindingId == FinalizedBindingId && entry.ActionKind == "heal"
            ),
            "preview should project the heal action through the same read-only cooldown gate."
        );
        _test.Eq(
            fixture.Holder.GetPerBattleChargeTyped(fixture.CooldownChargeKey(), -1),
            -1,
            "preview must not write the reaction cooldown charge."
        );
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            50,
            "preview must not heal the holder."
        );

        // 真实触发写冷却……
        fixture.ResolveFinalizedDamage();
        _test.Eq(fixture.Holder.GetCurrentHp(), 56, "the real trigger should heal once.");
        _test.Eq(
            fixture.Holder.GetPerBattleChargeTyped(fixture.FinalizedCooldownChargeKey(), -1),
            0,
            "a successful trigger should write last_triggered_tu into the battle-local charge."
        );
        fixture.ResolveFinalizedDamage();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            56,
            "a second real trigger inside the cooldown must not heal."
        );

        // ……冷却中 preview 必须被同一只读 gate 拦住（不再投影该动作）。
        sink.Clear();
        fixture.PreviewFinalizedDamage(sink);
        _test.False(
            sink.Exists(entry =>
                entry.BindingId == FinalizedBindingId && entry.ActionKind == "heal"
            ),
            "preview while on cooldown must be gated by the same read-only cooldown gate."
        );
        _test.Eq(
            fixture.Holder.GetPerBattleChargeTyped(fixture.FinalizedCooldownChargeKey(), -1),
            0,
            "a gated preview must still not touch the cooldown charge."
        );
    }

    private void TestDuplicateStatePreservesCooldown()
    {
        using CooldownFixture fixture = CooldownFixture.Create();
        fixture.Holder.SetCurrentHp(50);
        fixture.SetBattleTu(0);
        fixture.ResolveAttackHit();
        _test.Eq(fixture.Holder.GetCurrentHp(), 56, "baseline trigger should heal.");

        // battle-local 复制（与 preview/AI working set 同一 duplicate 通道）必须带上冷却。
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(
            fixture.State,
            fixture.Holder,
            fixture.Target
        );
        BattleUnitState detachedHolder = detached.GetUnit(fixture.Holder.unit_id);
        BattleUnitState detachedTarget = detached.GetUnit(fixture.Target.unit_id);
        _test.True(detachedHolder != null && detachedTarget != null, "detached clones should exist.");
        _test.Eq(
            detachedHolder.GetPerBattleChargeTyped(fixture.CooldownChargeKey(), -1),
            0,
            "DuplicateState must carry the reaction cooldown charge."
        );
        // 克隆继承原单位当前 HP（56）；归位以便观察冷却期内的拦截效果。
        detachedHolder.SetCurrentHp(50);

        fixture.Runtime.SetupStateForTests(detached.State);
        try
        {
            var service = fixture.Runtime._equipment_ability_runtime_service;
            var context = new BattleEquipmentAbilityAfterHitContext
            {
                SourceUnit = detachedHolder,
                TargetUnit = detachedTarget,
                BattleState = detached.State,
                AttackSucceeded = true,
                Batch = null,
            };
            service.ResolveAttackHit(context);
            _test.Eq(
                detachedHolder.GetCurrentHp(),
                50,
                "the duplicated battle state must keep the reaction on cooldown."
            );

            detached.State.timeline.current_tu = CooldownTu;
            service.ResolveAttackHit(context);
            _test.Eq(
                detachedHolder.GetCurrentHp(),
                56,
                "the duplicated battle state must recover exactly at the cooldown boundary."
            );
        }
        finally
        {
            fixture.Runtime.SetupStateForTests(fixture.State);
            BattleTestFixture.DisposeBattleState(detached.State);
        }
    }

    private static EquipmentAbilityContentPackImportModel BuildAuthoringPack(int cooldownTu)
    {
        return new EquipmentAbilityContentPackImportModel
        {
            pack_id = "pack.test.reaction_cooldown",
            schema_version = 1,
            load_order = 10,
            bindings = new[]
            {
                new EquipmentAbilityBindingImportModel
                {
                    binding_id = CooldownBindingId.ToString(),
                    trait_id = "trait.test.reaction_cooldown",
                    override_mode = "add",
                    allowed_source_kinds = new[] { "equipment_fixed" },
                    reactions = new[]
                    {
                        new EquipmentAbilityReactionImportModel
                        {
                            reaction_id = "reaction.cooldown_heal",
                            trigger = "on_attack_hit",
                            timing = "after_hit",
                            cooldown_tu = cooldownTu,
                            condition_group = new EquipmentAbilityConditionGroupImportModel(),
                            actions = new[]
                            {
                                new EquipmentAbilityActionImportModel
                                {
                                    action_id = "action.cooldown_heal",
                                    kind = "heal",
                                    payload = new HealActionPayloadImportModel
                                    {
                                        target_selector = "source",
                                        dice = new DiceExpressionImportModel
                                        {
                                            terms = new[]
                                            {
                                                new DiceExpressionTermImportModel
                                                {
                                                    dice_count = 1,
                                                    dice_sides = 6,
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            },
        };
    }

    private static EquipmentAbilityContentValidationContext BuildValidationContext()
    {
        return new EquipmentAbilityContentValidationContext
        {
            KnownTraitIds = new HashSet<StringName> { "trait.test.reaction_cooldown" },
            KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>
            {
                ["known_skill"] = TestSkillDefinitionProjection.BuildSkill("known_skill"),
            },
            KnownStatusIds = new HashSet<StringName>(),
        };
    }

    private void AssertErrorContains(
        IReadOnlyList<string> errors,
        string code,
        string pathFragment
    )
    {
        foreach (string error in errors)
        {
            if ((error ?? "").Contains(code) && (error ?? "").Contains(pathFragment))
                return;
        }
        _test.Fail(
            $"Expected error containing code={code} path={pathFragment}. errors={FormatErrors(errors)}"
        );
    }

    private static string FormatErrors(IEnumerable<string> errors)
    {
        List<string> values = new();
        foreach (string error in errors ?? Array.Empty<string>())
            values.Add(error ?? "");
        return values.Count == 0 ? "[]" : $"[{string.Join(" | ", values)}]";
    }

    private sealed class CooldownFixture : IDisposable
    {
        private readonly BattleEquipmentAbilitySourceState _sourceState;

        private CooldownFixture(
            BattleRuntimeModule runtime,
            FixedRollDamageResolver resolver,
            BattleState state,
            BattleUnitState holder,
            BattleUnitState target,
            BattleEquipmentAbilitySourceState sourceState
        )
        {
            Runtime = runtime;
            Resolver = resolver;
            State = state;
            Holder = holder;
            Target = target;
            _sourceState = sourceState;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal FixedRollDamageResolver Resolver { get; }
        internal BattleState State { get; }
        internal BattleUnitState Holder { get; }
        internal BattleUnitState Target { get; }

        internal static CooldownFixture Create()
        {
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [CooldownBindingId] = BuildCooldownBinding(),
                [FinalizedBindingId] = BuildFinalizedCooldownBinding(),
            };
            var runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: bindings);
            var resolver = new FixedRollDamageResolver();
            BattleTestFixture.ConfigureDamageResolverForTests(runtime, resolver);
            BattleTestFixture.ConfigureHitResolverForTests(runtime, resolver.GetHitResolver());

            BattleUnitState holder = Unit("cooldown_holder", "heroes");
            BattleUnitState target = Unit("cooldown_target", "enemies");
            BattleState state = BattleTestFixture.BuildFlatState(
                "equipment_reaction_cooldown_test",
                new Vector2I(8, 6)
            );
            BattleTestFixture.InstallUnits(state, new[] { holder }, new[] { target });
            runtime.SetupStateForTests(state);
            var sourceState = new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "projected:eq_reaction_cooldown",
                EquipmentDefId = "item.test.reaction_cooldown",
                SourceEquipmentInstanceId = "eq_reaction_cooldown",
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName> { CooldownBindingId, FinalizedBindingId },
            };
            holder.ReplaceEquipmentAbilityProjectionTyped(
                new[] { sourceState },
                temporalProgressModifiers: null
            );
            return new CooldownFixture(runtime, resolver, state, holder, target, sourceState);
        }

        internal void SetBattleTu(int currentTu)
        {
            State.timeline.current_tu = Math.Max(currentTu, 0);
        }

        internal StringName CooldownChargeKey()
        {
            EquipmentAbilityBindingDefinition binding = BuildCooldownBinding();
            EquipmentAbilityReactionDefinition reaction = binding.Reactions[0];
            EquipmentAbilityActionDefinition action = reaction.Actions[0];
            return BattleEquipmentAbilityStateResolver.BuildReactionCooldownChargeKey(
                new BattleEquipmentAbilitySourceReadView(_sourceState),
                binding,
                reaction,
                action
            );
        }

        internal StringName FinalizedCooldownChargeKey()
        {
            EquipmentAbilityBindingDefinition binding = BuildFinalizedCooldownBinding();
            EquipmentAbilityReactionDefinition reaction = binding.Reactions[0];
            EquipmentAbilityActionDefinition action = reaction.Actions[0];
            return BattleEquipmentAbilityStateResolver.BuildReactionCooldownChargeKey(
                new BattleEquipmentAbilitySourceReadView(_sourceState),
                binding,
                reaction,
                action
            );
        }

        internal void ResolveAttackHit()
        {
            using var batch = new BattleEventBatch();
            Runtime._equipment_ability_runtime_service.ResolveAttackHit(
                new BattleEquipmentAbilityAfterHitContext
                {
                    SourceUnit = Holder,
                    TargetUnit = Target,
                    BattleState = State,
                    AttackSucceeded = true,
                    Batch = batch,
                    SkillId = TestSkillId,
                }
            );
        }

        internal void ResolveFinalizedDamage()
        {
            Resolver.ResolveEffects(
                Holder,
                Target,
                new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "damage",
                        damageTag: "fire",
                        power: 4
                    ),
                },
                DamageResolutionContext
                    .ForSkill(TestSkillId)
                    .WithBattleState(State)
            );
        }

        internal void PreviewFinalizedDamage(
            List<BattleEquipmentAbilityActionPreviewResult> sink
        )
        {
            BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(
                State,
                Holder,
                Target
            );
            try
            {
                BattleUnitState previewHolder = detached.GetUnit(Holder.unit_id);
                BattleUnitState previewTarget = detached.GetUnit(Target.unit_id);
                Runtime._equipment_ability_runtime_service.ResolveDamageApplied(
                    new BattleEquipmentAbilityDamageAppliedContext
                    {
                        SourceUnit = previewHolder,
                        TargetUnit = previewTarget,
                        BattleState = detached.State,
                        RawDamage = 4,
                        HpDamage = 4,
                        HpBefore = 100,
                        IsPreview = true,
                        PreviewActionSink = entry =>
                        {
                            if (entry != null)
                                sink.Add(entry);
                        },
                    }
                );
            }
            finally
            {
                BattleTestFixture.DisposeBattleState(detached.State);
            }
        }

        private static BattleUnitState Unit(StringName unitId, StringName factionId)
        {
            BattleUnitState unit = new BattleUnitState
            {
                unit_id = unitId,
                display_name = unitId.ToString(),
                faction_id = factionId,
            }.WithCombatResourcesForTest(hp: 100, isAlive: true);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
            unit.attribute_snapshot.SetValue("agility", 10);
            return unit;
        }

        private static EquipmentAbilityBindingDefinition BuildCooldownBinding()
        {
            return new EquipmentAbilityBindingDefinition
            {
                BindingId = CooldownBindingId,
                TraitId = "trait.test.reaction_cooldown",
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "reaction.cooldown_heal",
                        Trigger = EquipmentAbilityTriggerKind.OnAttackHit,
                        Timing = EquipmentAbilityTimingKind.AfterHit,
                        CooldownTu = CooldownTu,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = "action.cooldown_heal",
                                Kind = EquipmentAbilityActionKind.Heal,
                                PayloadDefinition = new HealActionPayloadDefinition
                                {
                                    TargetSelector = "source",
                                    Dice = new DiceExpressionDefinition
                                    {
                                        Terms = new[]
                                        {
                                            new DiceExpressionTermDefinition
                                            {
                                                DiceCount = 1,
                                                DiceSides = 6,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        private static EquipmentAbilityBindingDefinition BuildFinalizedCooldownBinding()
        {
            return new EquipmentAbilityBindingDefinition
            {
                BindingId = FinalizedBindingId,
                TraitId = "trait.test.reaction_cooldown",
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "reaction.finalized_cooldown_heal",
                        Trigger = EquipmentAbilityTriggerKind.OnDamageApplied,
                        Timing = EquipmentAbilityTimingKind.AfterDamage,
                        CooldownTu = CooldownTu,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = "action.finalized_cooldown_heal",
                                Kind = EquipmentAbilityActionKind.Heal,
                                PayloadDefinition = new HealActionPayloadDefinition
                                {
                                    TargetSelector = "source",
                                    Dice = new DiceExpressionDefinition
                                    {
                                        Terms = new[]
                                        {
                                            new DiceExpressionTermDefinition
                                            {
                                                DiceCount = 1,
                                                DiceSides = 6,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
        }
    }
}
