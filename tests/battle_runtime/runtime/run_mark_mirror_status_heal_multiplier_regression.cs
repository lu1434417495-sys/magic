using System;
using System.Collections.Generic;
using Godot;

// §6.5：mark_target mirror_status_heal_multiplier_percent 通用 ABI 回归。
// 覆盖：mark 存活期间目标受到的技能治疗与装备治疗各按倍率减半一次；mark 过期恢复
// 全额治疗；多 mark 竞争取剩余 TU 最长者的字段；null（不声明）不写入倍率；
// validator（0..100 范围、必须伴随 mirror_status_id）与 DTO→import→projection 贯通。
public partial class run_mark_mirror_status_heal_multiplier_regression : LifecycleTestSceneTree
{
    private static readonly StringName MarkBindingId = "binding.test.mark_multiplier";
    private static readonly StringName CompeteShortBindingId =
        "binding.test.mark_multiplier_compete_short";
    private static readonly StringName CompeteLongBindingId =
        "binding.test.mark_multiplier_compete_long";
    private static readonly StringName NullMultiplierBindingId =
        "binding.test.mark_multiplier_null";
    private static readonly StringName EquipmentHealBindingId =
        "binding.test.mark_multiplier_equipment_heal";
    private static readonly StringName MirrorStatusId = "test_mirror_mark_status";
    private static readonly StringName MarkStateKey = "prey";
    private static readonly StringName TestSkillId = "test_mark_multiplier_skill";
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
            TestMirrorStatusHalvesSkillAndEquipmentHealing();
            TestMarkExpiryRestoresHealing();
            TestCompetingMarksPickLongestRemainingDuration();
            TestNullMultiplierLeavesHealUntouched();
        }
        catch (Exception ex)
        {
            _test.Fail($"Mark mirror status heal multiplier regression crashed: {ex}");
        }

        RequestTestExit(_test.Finish("Mark mirror status heal multiplier regression"));
    }

    private void TestContentProjectionAndValidation()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult accepted = registry.Rebuild(
            new[] { BuildAuthoringPack(50) },
            BuildValidationContext()
        );
        _test.True(
            accepted.Success,
            $"a mark with mirror_status_heal_multiplier_percent 50 should build: {FormatErrors(accepted.Errors)}"
        );
        MarkTargetActionPayloadDefinition projected =
            registry.GetBindingDefinitionsTyped()[MarkBindingId].Reactions[0].Actions[0]
                .PayloadDefinition as MarkTargetActionPayloadDefinition;
        _test.True(projected != null, "the projected payload should be a mark_target payload.");
        _test.Eq(
            projected?.MirrorStatusHealMultiplierPercent,
            50,
            "the projected payload should carry mirror_status_heal_multiplier_percent."
        );

        EquipmentAbilityRegistryBuildResult outOfRange = registry.Rebuild(
            new[] { BuildAuthoringPack(120) },
            BuildValidationContext()
        );
        _test.False(
            outOfRange.Success,
            "mirror_status_heal_multiplier_percent above 100 must be rejected."
        );
        AssertErrorContains(
            outOfRange.Errors,
            "EQA_MARK_MIRROR_HEAL_MULTIPLIER_INVALID",
            "mirror_status_heal_multiplier_percent"
        );

        EquipmentAbilityRegistryBuildResult belowZero = registry.Rebuild(
            new[] { BuildAuthoringPack(-10) },
            BuildValidationContext()
        );
        _test.False(
            belowZero.Success,
            "mirror_status_heal_multiplier_percent below 0 must be rejected."
        );

        EquipmentAbilityRegistryBuildResult withoutMirror = registry.Rebuild(
            new[] { BuildAuthoringPack(50, includeMirrorStatus: false) },
            BuildValidationContext()
        );
        _test.False(
            withoutMirror.Success,
            "mirror_status_heal_multiplier_percent without mirror_status_id must be rejected."
        );
        AssertErrorContains(
            withoutMirror.Errors,
            "EQA_ACTION_REQUIRED_FIELD_MISSING",
            "mirror_status_id"
        );
    }

    private void TestMirrorStatusHalvesSkillAndEquipmentHealing()
    {
        using MarkFixture fixture = MarkFixture.Create();
        BattleUnitState target = fixture.Target;
        target.SetCurrentHp(40);
        _test.Eq(
            BattleStatusModifierRules.ResolveHealMultiplierPercent(target),
            100,
            "before the mark the target should heal at full rate."
        );

        fixture.ApplyMark(fixture.Holder, MarkBindingId, target);
        _test.True(
            target.HasStatusEffect(MirrorStatusId),
            "the mirror status should be present on the marked target."
        );
        _test.Eq(
            target.GetStatusEffect(MirrorStatusId)?.heal_multiplier_percent,
            50,
            "the mirror status should carry the mark payload heal multiplier."
        );
        _test.Eq(
            BattleStatusModifierRules.ResolveHealMultiplierPercent(target),
            50,
            "the target heal multiplier should read the mirror status value."
        );

        // 技能治疗：经 canonical Heal effect 目标侧管道，按 50% 结算一次。
        fixture.ResolveSkillHeal(target, amount: 10);
        _test.Eq(
            target.GetCurrentHp(),
            45,
            "a skill heal on the marked target should be halved once by the mirror status."
        );

        // 装备治疗：同一目标侧管道，同样按 50% 结算（与技能治疗互不叠加）。
        fixture.ResolveEquipmentHeal(target);
        _test.Eq(
            target.GetCurrentHp(),
            49,
            "an equipment heal on the marked target should be halved once by the mirror status."
        );
    }

    private void TestMarkExpiryRestoresHealing()
    {
        using MarkFixture fixture = MarkFixture.Create();
        BattleUnitState target = fixture.Target;
        target.SetCurrentHp(40);

        fixture.ApplyMark(fixture.Holder, CompeteShortBindingId, target);
        fixture.ResolveSkillHeal(target, amount: 10);
        _test.Eq(target.GetCurrentHp(), 45, "the marked heal should be halved.");

        using var batch = new BattleEventBatch();
        fixture.Runtime._equipment_ability_runtime_service.AdvanceTargetMarkDurations(
            target,
            120,
            batch
        );
        _test.False(
            target.HasStatusEffect(MirrorStatusId),
            "the mirror status should be removed when the mark expires."
        );
        _test.Eq(
            BattleStatusModifierRules.ResolveHealMultiplierPercent(target),
            100,
            "the target heal multiplier should be back to full after mark expiry."
        );

        fixture.ResolveSkillHeal(target, amount: 10);
        _test.Eq(
            target.GetCurrentHp(),
            55,
            "healing should be full again after the mark expired."
        );
    }

    private void TestCompetingMarksPickLongestRemainingDuration()
    {
        using MarkFixture fixture = MarkFixture.Create();
        BattleUnitState target = fixture.Target;
        target.SetCurrentHp(40);

        // 竞争：同一目标、同一 mirror status id、同一 state key；
        // holder 的短 mark 50% 120 TU，secondHolder 的长 mark 30% 500 TU。
        // 剩余 TU 最长者（secondHolder）的字段生效。
        fixture.ApplyMark(fixture.Holder, CompeteShortBindingId, target);
        fixture.ApplyMark(fixture.SecondHolder, CompeteLongBindingId, target);
        _test.Eq(
            target.GetStatusEffect(MirrorStatusId)?.heal_multiplier_percent,
            30,
            "the competing mark with the longest remaining duration should win its multiplier."
        );
        fixture.ResolveSkillHeal(target, amount: 10);
        _test.Eq(
            target.GetCurrentHp(),
            43,
            "the winning mark multiplier (30%) should govern healing."
        );

        // 竞争败者（120 TU）到期：胜者字段继续生效，不回改竞争语义。
        using (var batch = new BattleEventBatch())
        {
            fixture.Runtime._equipment_ability_runtime_service.AdvanceTargetMarkDurations(
                target,
                120,
                batch
            );
        }
        _test.True(
            target.HasStatusEffect(MirrorStatusId),
            "the longer competing mark should keep the mirror status alive."
        );
        _test.Eq(
            target.GetStatusEffect(MirrorStatusId)?.heal_multiplier_percent,
            30,
            "the surviving mark should still provide its own multiplier."
        );

        // 胜者也到期：倍率清除。
        using (var batch = new BattleEventBatch())
        {
            fixture.Runtime._equipment_ability_runtime_service.AdvanceTargetMarkDurations(
                target,
                380,
                batch
            );
        }
        _test.False(
            target.HasStatusEffect(MirrorStatusId),
            "the mirror status should clear once every competing mark expired."
        );
        fixture.ResolveSkillHeal(target, amount: 10);
        _test.Eq(
            target.GetCurrentHp(),
            53,
            "healing should be full again after all competing marks expired."
        );
    }

    private void TestNullMultiplierLeavesHealUntouched()
    {
        using MarkFixture fixture = MarkFixture.Create();
        BattleUnitState target = fixture.Target;
        target.SetCurrentHp(40);

        fixture.ApplyMark(fixture.Holder, NullMultiplierBindingId, target);
        _test.True(
            target.HasStatusEffect(MirrorStatusId),
            "a mark without a heal multiplier should still apply its mirror status."
        );
        _test.Eq(
            target.GetStatusEffect(MirrorStatusId)?.heal_multiplier_percent,
            null,
            "a null multiplier should leave the mirror status heal multiplier unset."
        );
        _test.Eq(
            BattleStatusModifierRules.ResolveHealMultiplierPercent(target),
            100,
            "an unset mirror multiplier must not modify healing."
        );

        fixture.ResolveSkillHeal(target, amount: 10);
        _test.Eq(
            target.GetCurrentHp(),
            50,
            "healing should be unmodified when the mark declares no multiplier."
        );
    }

    private static EquipmentAbilityContentPackImportModel BuildAuthoringPack(
        int multiplierPercent,
        bool includeMirrorStatus = true
    )
    {
        return new EquipmentAbilityContentPackImportModel
        {
            pack_id = "pack.test.mark_multiplier",
            schema_version = 1,
            load_order = 10,
            bindings = new[]
            {
                new EquipmentAbilityBindingImportModel
                {
                    binding_id = MarkBindingId.ToString(),
                    trait_id = "trait.test.mark_multiplier",
                    override_mode = "add",
                    allowed_source_kinds = new[] { "equipment_fixed" },
                    state_schemas = new[]
                    {
                        new EquipmentAbilityStateSchemaImportModel
                        {
                            state_key = MarkStateKey.ToString(),
                        },
                    },
                    reactions = new[]
                    {
                        new EquipmentAbilityReactionImportModel
                        {
                            reaction_id = "reaction.mark_multiplier",
                            trigger = "on_granted_skill_used",
                            timing = "after_skill",
                            condition_group = new EquipmentAbilityConditionGroupImportModel(),
                            actions = new[]
                            {
                                new EquipmentAbilityActionImportModel
                                {
                                    action_id = "action.mark_multiplier",
                                    kind = "mark_target",
                                    payload = new MarkTargetActionPayloadImportModel
                                    {
                                        target_selector = "target",
                                        state_key = MarkStateKey.ToString(),
                                        stack_delta = 1,
                                        unique_per_source = true,
                                        remove_on_target_defeated = true,
                                        mirror_status_id = includeMirrorStatus
                                            ? MirrorStatusId.ToString()
                                            : "",
                                        mirror_status_duration_tu = 300,
                                        mirror_status_stack_behavior = "refresh",
                                        mirror_status_stack_limit = 1,
                                        mirror_status_heal_multiplier_percent = multiplierPercent,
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
            KnownTraitIds = new HashSet<StringName> { "trait.test.mark_multiplier" },
            KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>
            {
                ["known_skill"] = TestSkillDefinitionProjection.BuildSkill("known_skill"),
            },
            KnownStatusIds = new HashSet<StringName> { MirrorStatusId },
        };
    }

    private void AssertErrorContains(IReadOnlyList<string> errors, string code, string pathFragment)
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

    private sealed class MarkFixture : IDisposable
    {
        private MarkFixture(
            BattleRuntimeModule runtime,
            FixedRollDamageResolver resolver,
            BattleState state,
            BattleUnitState holder,
            BattleUnitState secondHolder,
            BattleUnitState target
        )
        {
            Runtime = runtime;
            Resolver = resolver;
            State = state;
            Holder = holder;
            SecondHolder = secondHolder;
            Target = target;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal FixedRollDamageResolver Resolver { get; }
        internal BattleState State { get; }
        internal BattleUnitState Holder { get; }
        internal BattleUnitState SecondHolder { get; }
        internal BattleUnitState Target { get; }

        internal static MarkFixture Create()
        {
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [MarkBindingId] = BuildMarkBinding(MarkBindingId, 50, 300),
                [CompeteShortBindingId] = BuildMarkBinding(CompeteShortBindingId, 50, 120),
                [CompeteLongBindingId] = BuildMarkBinding(CompeteLongBindingId, 30, 500),
                [NullMultiplierBindingId] = BuildMarkBinding(NullMultiplierBindingId, null, 300),
                [EquipmentHealBindingId] = BuildEquipmentHealBinding(),
            };
            var runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: bindings);
            var resolver = new FixedRollDamageResolver();
            BattleTestFixture.ConfigureDamageResolverForTests(runtime, resolver);
            BattleTestFixture.ConfigureHitResolverForTests(runtime, resolver.GetHitResolver());

            BattleUnitState holder = Unit("mark_holder", "heroes");
            BattleUnitState secondHolder = Unit("mark_holder_second", "heroes");
            BattleUnitState target = Unit("mark_target", "enemies");
            BattleState state = BattleTestFixture.BuildFlatState(
                "mark_mirror_multiplier_test",
                new Vector2I(8, 6)
            );
            BattleTestFixture.InstallUnits(
                state,
                new[] { holder, secondHolder },
                new[] { target }
            );
            runtime.SetupStateForTests(state);
            Attach(holder, MarkBindingId, CompeteShortBindingId, NullMultiplierBindingId, EquipmentHealBindingId);
            Attach(secondHolder, CompeteLongBindingId);
            return new MarkFixture(runtime, resolver, state, holder, secondHolder, target);
        }

        internal void ApplyMark(BattleUnitState source, StringName bindingId, BattleUnitState target)
        {
            using var batch = new BattleEventBatch();
            Runtime._equipment_ability_runtime_service.ResolveGrantedSkillUsed(
                new BattleEquipmentAbilityGrantedSkillUsedContext
                {
                    SourceUnit = source,
                    TargetUnit = target,
                    BattleState = State,
                    Batch = batch,
                    BindingId = bindingId,
                    GrantedActionId = "grant.mark_multiplier",
                    SkillId = "",
                }
            );
        }

        internal void ResolveSkillHeal(BattleUnitState target, int amount)
        {
            Resolver.ResolveEffects(
                Holder,
                target,
                new[] { TestSkillDefinitionProjection.BuildEffect("heal", power: amount) },
                DamageResolutionContext.ForSkill(TestSkillId).WithBattleState(State)
            );
        }

        internal void ResolveEquipmentHeal(BattleUnitState target)
        {
            // 装备 heal 动作（固定 8 点，无 dice）经同一目标侧管道结算。
            using var batch = new BattleEventBatch();
            Runtime._equipment_ability_runtime_service.ResolveGrantedSkillUsed(
                new BattleEquipmentAbilityGrantedSkillUsedContext
                {
                    SourceUnit = Holder,
                    TargetUnit = target,
                    BattleState = State,
                    Batch = batch,
                    BindingId = EquipmentHealBindingId,
                    GrantedActionId = "grant.equipment_heal",
                    SkillId = "",
                }
            );
        }

        private static void Attach(BattleUnitState unit, params StringName[] bindingIds)
        {
            unit.ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = $"projected:eq_{unit.unit_id}",
                        EquipmentDefId = "item.test.mark_multiplier",
                        SourceEquipmentInstanceId = $"eq_{unit.unit_id}",
                        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                        AbilityIds = new List<StringName>(bindingIds),
                    },
                },
                temporalProgressModifiers: null
            );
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
            return unit;
        }

        private static EquipmentAbilityBindingDefinition BuildMarkBinding(
            StringName bindingId,
            int? multiplierPercent,
            int durationTu
        )
        {
            return new EquipmentAbilityBindingDefinition
            {
                BindingId = bindingId,
                TraitId = "trait.test.mark_multiplier",
                GrantedActions = new[]
                {
                    new EquipmentGrantedActionDefinition
                    {
                        GrantedActionId = "grant.mark_multiplier",
                        GrantedKind = EquipmentGrantedActionKind.Skill,
                        SkillId = TestSkillId,
                    },
                },
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = $"reaction.{bindingId}",
                        Trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
                        Timing = EquipmentAbilityTimingKind.AfterSkill,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = $"action.{bindingId}.mark",
                                Kind = EquipmentAbilityActionKind.MarkTarget,
                                PayloadDefinition = new MarkTargetActionPayloadDefinition
                                {
                                    TargetSelector = "target",
                                    StateKey = MarkStateKey,
                                    StackDelta = 1,
                                    UniquePerSource = true,
                                    RemoveOnTargetDefeated = true,
                                    MirrorStatusId = MirrorStatusId,
                                    MirrorStatusDurationTu = durationTu,
                                    MirrorStatusStackBehavior = "refresh",
                                    MirrorStatusStackLimit = 1,
                                    MirrorStatusHealMultiplierPercent = multiplierPercent,
                                },
                            },
                        },
                    },
                },
            };
        }

        private static EquipmentAbilityBindingDefinition BuildEquipmentHealBinding()
        {
            return new EquipmentAbilityBindingDefinition
            {
                BindingId = EquipmentHealBindingId,
                TraitId = "trait.test.mark_multiplier",
                GrantedActions = new[]
                {
                    new EquipmentGrantedActionDefinition
                    {
                        GrantedActionId = "grant.equipment_heal",
                        GrantedKind = EquipmentGrantedActionKind.Skill,
                        SkillId = TestSkillId,
                    },
                },
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "reaction.mark_multiplier_equipment_heal",
                        Trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
                        Timing = EquipmentAbilityTimingKind.AfterSkill,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = "action.mark_multiplier_equipment_heal",
                                Kind = EquipmentAbilityActionKind.Heal,
                                PayloadDefinition = new HealActionPayloadDefinition
                                {
                                    TargetSelector = "target",
                                    Dice = new DiceExpressionDefinition
                                    {
                                        FlatBonus = 8,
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
