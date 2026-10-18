using System;
using System.Collections.Generic;
using Godot;

// §6.3：装备 heal 动作 attribute_modifier_id / clamp_attribute_bonus_at_zero 通用 ABI 回归。
// 覆盖：正/负/零修正；clamp true 时负修正按 0；仅 attribute_modifier_id（无 dice）；
// 目标侧治疗倍率管道（mirror status）对含修正值的治疗量生效；preview 期望值路径；
// authoring 校验（dice 与 attribute_modifier_id 至少其一；空 payload 拒绝）与
// DTO→import→projection 贯通。
public partial class run_equipment_heal_attribute_modifier_regression : LifecycleTestSceneTree
{
    private static readonly StringName HealBindingId = "binding.test.heal_attribute";
    private static readonly StringName TestSkillId = "test_heal_attribute_skill";
    private static readonly StringName MirrorStatusId = "test_heal_attribute_mirror";
    private const int FixedDiceHeal = 6; // FixedRollDamageResolver 固定掷满 1D6。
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
            TestPositiveNegativeZeroAttributeBonus();
            TestClampAttributeBonusAtZero();
            TestAttributeModifierOnlyHeal();
            TestAttributeBonusFlowsThroughTargetHealMultiplier();
            TestExpectedHealPreviewIncludesAttributeBonus();
        }
        catch (Exception ex)
        {
            _test.Fail($"Equipment heal attribute modifier regression crashed: {ex}");
        }

        RequestTestExit(_test.Finish("Equipment heal attribute modifier regression"));
    }

    private void TestContentProjectionAndValidation()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult accepted = registry.Rebuild(
            new[] { BuildAuthoringPack(includeDice: true, includeAttribute: true) },
            BuildValidationContext()
        );
        _test.True(
            accepted.Success,
            $"a heal with dice + attribute_modifier_id should build: {FormatErrors(accepted.Errors)}"
        );
        HealActionPayloadDefinition projected =
            registry.GetBindingDefinitionsTyped()[HealBindingId].Reactions[0].Actions[0]
                .PayloadDefinition as HealActionPayloadDefinition;
        _test.True(projected != null, "the projected payload should be a heal payload.");
        _test.Eq(
            projected?.AttributeModifierId,
            new StringName("willpower_modifier"),
            "the projected heal payload should carry attribute_modifier_id."
        );
        _test.Eq(
            projected?.ClampAttributeBonusAtZero,
            true,
            "the projected heal payload should carry clamp_attribute_bonus_at_zero."
        );

        EquipmentAbilityRegistryBuildResult attributeOnly = registry.Rebuild(
            new[] { BuildAuthoringPack(includeDice: false, includeAttribute: true) },
            BuildValidationContext()
        );
        _test.True(
            attributeOnly.Success,
            $"a heal with only attribute_modifier_id should build: {FormatErrors(attributeOnly.Errors)}"
        );

        EquipmentAbilityRegistryBuildResult empty = registry.Rebuild(
            new[] { BuildAuthoringPack(includeDice: false, includeAttribute: false) },
            BuildValidationContext()
        );
        _test.False(
            empty.Success,
            "a heal payload with neither dice nor attribute_modifier_id must be rejected."
        );
        AssertErrorContains(empty.Errors, "EQA_ACTION_REQUIRED_FIELD_MISSING", "heal");
    }

    private void TestPositiveNegativeZeroAttributeBonus()
    {
        using HealFixture fixture = HealFixture.Create();
        fixture.Holder.SetCurrentHp(50);

        fixture.SetHolderModifier(3);
        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            50 + FixedDiceHeal + 3,
            "a positive attribute modifier should add to the heal amount."
        );

        using HealFixture negative = HealFixture.Create();
        negative.Holder.SetCurrentHp(50);
        negative.SetHolderModifier(-2);
        negative.ResolveAttackHit();
        _test.Eq(
            negative.Holder.GetCurrentHp(),
            50 + FixedDiceHeal - 2,
            "a negative attribute modifier (clamp=false) should reduce the heal amount."
        );

        using HealFixture zero = HealFixture.Create();
        zero.Holder.SetCurrentHp(50);
        zero.SetHolderModifier(0);
        zero.ResolveAttackHit();
        _test.Eq(
            zero.Holder.GetCurrentHp(),
            50 + FixedDiceHeal,
            "a zero attribute modifier should leave the dice heal unchanged."
        );
    }

    private void TestClampAttributeBonusAtZero()
    {
        using HealFixture fixture = HealFixture.Create(clampAtZero: true);
        fixture.Holder.SetCurrentHp(50);
        fixture.SetHolderModifier(-4);
        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            50 + FixedDiceHeal,
            "clamp_attribute_bonus_at_zero=true should count a negative modifier as 0."
        );
    }

    private void TestAttributeModifierOnlyHeal()
    {
        using HealFixture fixture = HealFixture.Create(includeDice: false);
        fixture.Holder.SetCurrentHp(50);
        fixture.SetHolderModifier(3);
        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            53,
            "an attribute-only heal (no dice) should heal exactly the modifier value."
        );

        using HealFixture negativeOnly = HealFixture.Create(includeDice: false);
        negativeOnly.Holder.SetCurrentHp(50);
        negativeOnly.SetHolderModifier(-3);
        negativeOnly.ResolveAttackHit();
        _test.Eq(
            negativeOnly.Holder.GetCurrentHp(),
            50,
            "a negative attribute-only heal must not deal damage or heal."
        );
    }

    private void TestAttributeBonusFlowsThroughTargetHealMultiplier()
    {
        // 目标侧治疗倍率管道：mark mirror status（50%）对 dice+修正值的总治疗量生效。
        using HealFixture fixture = HealFixture.Create();
        fixture.Holder.SetCurrentHp(50);
        fixture.SetHolderModifier(4);
        fixture.ApplyTargetMirrorStatus(fixture.Holder);
        _test.Eq(
            BattleStatusModifierRules.ResolveHealMultiplierPercent(fixture.Holder),
            50,
            "the mirror status should set the target heal multiplier to 50."
        );

        fixture.ResolveAttackHit();
        _test.Eq(
            fixture.Holder.GetCurrentHp(),
            50 + (FixedDiceHeal + 4) / 2,
            "the mirror status should halve the dice+attribute heal through the shared target pipe."
        );
    }

    private void TestExpectedHealPreviewIncludesAttributeBonus()
    {
        using HealFixture fixture = HealFixture.Create();
        fixture.Holder.SetCurrentHp(50);
        fixture.SetHolderModifier(2);

        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(
            fixture.State,
            fixture.Holder,
            fixture.Target
        );
        try
        {
            BattleUnitState previewHolder = detached.GetUnit(fixture.Holder.unit_id);
            BattleUnitState previewTarget = detached.GetUnit(fixture.Target.unit_id);
            fixture.Runtime._equipment_ability_runtime_service.ResolveGrantedSkillUsed(
                new BattleEquipmentAbilityGrantedSkillUsedContext
                {
                    SourceUnit = previewHolder,
                    TargetUnit = previewTarget,
                    BattleState = detached.State,
                    BindingId = HealBindingId,
                    GrantedActionId = "grant.heal_attribute",
                    SkillId = "",
                    IsPreview = true,
                }
            );
            _test.Eq(
                previewHolder.GetCurrentHp(),
                50 + 4 + 2,
                "the preview expected heal (1D6 average 4) should include the attribute modifier bonus."
            );
            _test.Eq(
                fixture.Holder.GetCurrentHp(),
                50,
                "the preview must not heal the real holder."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(detached.State);
        }
    }

    private static EquipmentAbilityContentPackImportModel BuildAuthoringPack(
        bool includeDice,
        bool includeAttribute
    )
    {
        return new EquipmentAbilityContentPackImportModel
        {
            pack_id = "pack.test.heal_attribute",
            schema_version = 1,
            load_order = 10,
            bindings = new[]
            {
                new EquipmentAbilityBindingImportModel
                {
                    binding_id = HealBindingId.ToString(),
                    trait_id = "trait.test.heal_attribute",
                    override_mode = "add",
                    allowed_source_kinds = new[] { "equipment_fixed" },
                    reactions = new[]
                    {
                        new EquipmentAbilityReactionImportModel
                        {
                            reaction_id = "reaction.heal_attribute",
                            trigger = "on_attack_hit",
                            timing = "after_hit",
                            condition_group = new EquipmentAbilityConditionGroupImportModel(),
                            actions = new[]
                            {
                                new EquipmentAbilityActionImportModel
                                {
                                    action_id = "action.heal_attribute",
                                    kind = "heal",
                                    payload = new HealActionPayloadImportModel
                                    {
                                        target_selector = "source",
                                        dice = includeDice
                                            ? new DiceExpressionImportModel
                                            {
                                                terms = new[]
                                                {
                                                    new DiceExpressionTermImportModel
                                                    {
                                                        dice_count = 1,
                                                        dice_sides = 6,
                                                    },
                                                },
                                            }
                                            : null,
                                        attribute_modifier_id = includeAttribute
                                            ? "willpower_modifier"
                                            : "",
                                        clamp_attribute_bonus_at_zero = true,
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
            KnownTraitIds = new HashSet<StringName> { "trait.test.heal_attribute" },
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

    private sealed class HealFixture : IDisposable
    {
        internal HealFixture(
            BattleRuntimeModule runtime,
            FixedRollDamageResolver resolver,
            BattleState state,
            BattleUnitState holder,
            BattleUnitState target
        )
        {
            Runtime = runtime;
            Resolver = resolver;
            State = state;
            Holder = holder;
            Target = target;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal FixedRollDamageResolver Resolver { get; }
        internal BattleState State { get; }
        internal BattleUnitState Holder { get; }
        internal BattleUnitState Target { get; }

        internal static HealFixture Create(bool includeDice = true, bool clampAtZero = false)
        {
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [HealBindingId] = BuildBinding(includeDice, clampAtZero),
            };
            var runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: bindings);
            var resolver = new FixedRollDamageResolver();
            BattleTestFixture.ConfigureDamageResolverForTests(runtime, resolver);
            BattleTestFixture.ConfigureHitResolverForTests(runtime, resolver.GetHitResolver());

            BattleUnitState holder = Unit("heal_attr_holder", "heroes");
            BattleUnitState target = Unit("heal_attr_target", "enemies");
            BattleState state = BattleTestFixture.BuildFlatState(
                "equipment_heal_attribute_test",
                new Vector2I(8, 6)
            );
            BattleTestFixture.InstallUnits(state, new[] { holder }, new[] { target });
            runtime.SetupStateForTests(state);
            holder.ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = "projected:eq_heal_attribute",
                        EquipmentDefId = "item.test.heal_attribute",
                        SourceEquipmentInstanceId = "eq_heal_attribute",
                        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                        AbilityIds = new List<StringName> { HealBindingId },
                    },
                },
                temporalProgressModifiers: null
            );
            return new HealFixture(runtime, resolver, state, holder, target);
        }

        internal void SetHolderModifier(int modifier)
        {
            Holder.attribute_snapshot.SetValue("willpower_modifier", modifier);
        }

        internal void ApplyTargetMirrorStatus(BattleUnitState unit)
        {
            unit.SetStatusEffect(
                new BattleStatusEffectState
                {
                    status_id = MirrorStatusId,
                    source_unit_id = unit.unit_id,
                    stacks = 1,
                    duration = 200,
                    heal_multiplier_percent = 50,
                }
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

        private static HealActionPayloadDefinition BuildHealPayload(bool includeDice, bool clampAtZero)
        {
            return new HealActionPayloadDefinition
            {
                TargetSelector = "source",
                Dice = includeDice
                    ? new DiceExpressionDefinition
                    {
                        Terms = new[]
                        {
                            new DiceExpressionTermDefinition
                            {
                                DiceCount = 1,
                                DiceSides = 6,
                            },
                        },
                    }
                    : null,
                AttributeModifierId = "willpower_modifier",
                ClampAttributeBonusAtZero = clampAtZero,
            };
        }

        private static EquipmentAbilityBindingDefinition BuildBinding(bool includeDice, bool clampAtZero)
        {
            return new EquipmentAbilityBindingDefinition
            {
                BindingId = HealBindingId,
                TraitId = "trait.test.heal_attribute",
                GrantedActions = new[]
                {
                    new EquipmentGrantedActionDefinition
                    {
                        GrantedActionId = "grant.heal_attribute",
                        GrantedKind = EquipmentGrantedActionKind.Skill,
                        SkillId = TestSkillId,
                    },
                },
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "reaction.heal_attribute",
                        Trigger = EquipmentAbilityTriggerKind.OnAttackHit,
                        Timing = EquipmentAbilityTimingKind.AfterHit,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = "action.heal_attribute",
                                Kind = EquipmentAbilityActionKind.Heal,
                                PayloadDefinition = BuildHealPayload(includeDice, clampAtZero),
                            },
                        },
                    },
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "reaction.heal_attribute_granted",
                        Trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
                        Timing = EquipmentAbilityTimingKind.AfterSkill,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = "action.heal_attribute_granted",
                                Kind = EquipmentAbilityActionKind.Heal,
                                PayloadDefinition = BuildHealPayload(includeDice, clampAtZero),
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
