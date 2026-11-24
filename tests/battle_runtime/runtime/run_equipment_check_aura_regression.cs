using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_check_aura_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionOwnedStatusProjection();
            TestRealRuntimeAuraSelectionAndLifecycle();
            TestRequiredFormStatusOwnershipAndAbsoluteExpiry();
        }
        catch (Exception ex)
        {
            _test.Fail($"Equipment check aura regression crashed: {ex}");
        }
        RequestTestExit(_test.Finish("Equipment check aura regression"));
    }

    private void TestProductionOwnedStatusProjection()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        _test.True(
            snapshot.EquipmentAbilityBindings.TryGetValue(
                "dawn_paladin_10_sun_avatar",
                out EquipmentAbilityBindingDefinition binding
            ),
            "The production avatar binding should load through strict content import."
        );
        int ownedStatusConditions = 0;
        foreach (
            EquipmentAbilityReactionDefinition reaction
            in binding?.Reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>()
        )
        {
            foreach (
                EquipmentAbilityConditionDefinition condition
                in reaction?.ConditionGroup?.Conditions
                    ?? Array.Empty<EquipmentAbilityConditionDefinition>()
            )
            {
                if (
                    condition?.Kind == EquipmentAbilityConditionKind.HasStatus
                    && condition.PayloadDefinition
                        is HasStatusConditionPayloadDefinition status
                    && status.StatusId == "dawn_paladin_avatar"
                    && status.RequireSourceBindingMatch
                )
                {
                    ownedStatusConditions++;
                }
            }
        }
        _test.Eq(
            ownedStatusConditions,
            2,
            "Both production avatar damage reactions should preserve the source-owned status flag through import and projection."
        );
    }

    private void TestRequiredFormStatusOwnershipAndAbsoluteExpiry()
    {
        const string bindingId = "binding.test.check_aura.form";
        const string grantId = "grant.test.check_aura.form";
        const string skillId = "skill.test.check_aura.form";
        const string statusId = "status.test.check_aura.form";
        EquipmentAbilityBindingDefinition binding = new()
        {
            BindingId = bindingId,
            Profiles = new EquipmentAbilityBindingProfileSet.Builder()
                .Add(new EquipmentCheckAuraDefinition
                {
                    AuraId = "form_aura",
                    ReplacementGroupId = "form_aura",
                    Radius = 2,
                    AttackBonus = 3,
                    RequiredStatusId = statusId,
                    AttackTargetCreatureTags = new StringName[] { "fiend" },
                })
                .Add(new EquipmentTemporalProfileDefinition
                {
                    ProfileId = "form_lifetime",
                    RequiredStatusId = statusId,
                })
                .Build(),
            GrantedActions = new[]
            {
                new EquipmentGrantedActionDefinition
                {
                    GrantedActionId = grantId,
                    GrantedKind = EquipmentGrantedActionKind.Skill,
                    SkillId = skillId,
                },
            },
            Reactions = new[]
            {
                new EquipmentAbilityReactionDefinition
                {
                    ReactionId = "form_activate",
                    Trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
                    Timing = EquipmentAbilityTimingKind.AfterSkill,
                    Actions = new[]
                    {
                        new EquipmentAbilityActionDefinition
                        {
                            ActionId = "form_status",
                            Kind = EquipmentAbilityActionKind.ApplyStatus,
                            PayloadDefinition = new ApplyStatusActionPayloadDefinition
                            {
                                TargetSelector = "source",
                                StatusId = statusId,
                                DurationTu = 300,
                                StackDelta = 1,
                                StackBehavior = "refresh",
                                StackLimit = 1,
                            },
                        },
                    },
                },
                new EquipmentAbilityReactionDefinition
                {
                    ReactionId = "form_damage",
                    Trigger = EquipmentAbilityTriggerKind.OnDamageRoll,
                    Timing = EquipmentAbilityTimingKind.BeforeDamage,
                    ConditionGroup = new EquipmentConditionGroupDefinition
                    {
                        Mode = "all",
                        Conditions = new[]
                        {
                            new EquipmentAbilityConditionDefinition
                            {
                                ConditionId = "form_owned_status",
                                Kind = EquipmentAbilityConditionKind.HasStatus,
                                PayloadDefinition = new HasStatusConditionPayloadDefinition
                                {
                                    Subject = "source",
                                    StatusId = statusId,
                                    RequireSourceBindingMatch = true,
                                },
                            },
                        },
                    },
                    Actions = new[]
                    {
                        new EquipmentAbilityActionDefinition
                        {
                            ActionId = "form_damage_die",
                            Kind = EquipmentAbilityActionKind.AddDamageDice,
                            PayloadDefinition = new AddDamageDiceActionPayloadDefinition
                            {
                                TargetSelector = "attack_target",
                                DamageType = "radiant",
                                RequireWeaponDamage = false,
                                Dice = new DiceExpressionDefinition
                                {
                                    Terms = new[]
                                    {
                                        new DiceExpressionTermDefinition
                                        {
                                            DiceCount = 1,
                                            DiceSides = 1,
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            },
        };
        BattleRuntimeModule runtime = new();
        BattleState state = BattleTestFixture.BuildFlatState("check_aura_form", new(6, 4));
        try
        {
            runtime.setup(equipment_ability_bindings:
                new Dictionary<StringName, EquipmentAbilityBindingDefinition> { [bindingId] = binding });
            BattleUnitState holder = Unit("form_holder", "player", new(1, 1), bindingId);
            BattleUnitState ally = Unit("form_ally", "player", new(3, 1));
            BattleUnitState enemy = Unit("form_fiend", "enemy", new(4, 1));
            enemy.ReplaceCreatureTypeTagsTyped(new StringName[] { "fiend" });
            BattleTestFixture.InstallUnits(state, new[] { holder, ally }, new[] { enemy });
            runtime.SetupStateForTests(state);

            holder.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = statusId,
                duration = 300,
                stacks = 1,
            });
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 0,
                "A same-id status without this equipment source provenance must not activate the form aura.");
            _test.Eq(FormDamage(runtime, state, holder, enemy), 1,
                "A forged same-id status must not make source-owned bonus damage a candidate.");
            holder.EraseStatusEffect(statusId);

            bool activated = runtime.GetEquipmentAbilityRuntimeService().ResolveGrantedSkillUsed(
                new BattleEquipmentAbilityGrantedSkillUsedContext
                {
                    SourceUnit = holder,
                    TargetUnit = holder,
                    BattleState = state,
                    BindingId = bindingId,
                    GrantedActionId = grantId,
                    SkillId = skillId,
                });
            _test.True(activated, "The real granted-action reaction should apply the owned form status.");
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 3,
                "The owned, live form status should activate the team aura.");
            _test.Eq(FormDamage(runtime, state, holder, enemy), 2,
                "The live source-owned form status should admit the bonus damage candidate.");

            state.timeline.current_tu = 300;
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 0,
                "At the absolute expiry TU the form aura must stop even before duration reconciliation.");
            _test.Eq(FormDamage(runtime, state, holder, enemy), 1,
                "At absolute expiry the source-owned status must stop bonus damage before reconciliation.");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private void TestRealRuntimeAuraSelectionAndLifecycle()
    {
        const string bindingId = "binding.test.check_aura";
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            [bindingId] = new()
            {
                BindingId = bindingId,
                Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
                {
                    Aura("day", bonus: 1, radius: 2),
                    Aura("dawn", bonus: 2, radius: 3, environmentTag: "dawn"),
                }),
            },
        };
        BattleRuntimeModule runtime = new();
        BattleState state = BattleTestFixture.BuildFlatState("check_aura", new Vector2I(8, 4));
        try
        {
            BattleUnitState holder = Unit("holder", "player", new Vector2I(1, 1), bindingId);
            BattleUnitState ally = Unit("ally", "player", new Vector2I(3, 1));
            BattleUnitState enemy = Unit("fiend", "enemy", new Vector2I(5, 1));
            BattleUnitState humanoid = Unit("humanoid", "enemy", new Vector2I(6, 1));
            enemy.ReplaceCreatureTypeTagsTyped(new StringName[] { "fiend" });
            humanoid.ReplaceCreatureTypeTagsTyped(new StringName[] { "humanoid" });
            BattleTestFixture.InstallUnits(state, new[] { holder, ally }, new[] { enemy, humanoid });
            runtime.setup(equipment_ability_bindings: bindings);
            runtime.SetupStateForTests(state);

            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 1 }
            ));
            _test.Eq(AttackBonus(runtime, state, holder, enemy), 1,
                "The holder should receive the ordinary radius-two aura outside dawn.");
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 1,
                "An ally on the radius boundary should receive the same dynamic aura.");
            _test.Eq(AttackBonus(runtime, state, ally, humanoid), 0,
                "The attack aura should reject targets outside the configured creature tags.");
            _test.Eq(SaveBonus(runtime, state, ally, enemy, "fear"), 1,
                "The ordinary aura should apply to every real save tag.");

            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 2 }
            ));
            _test.True(state.GetEnvironmentSnapshot().HasGlobalTag("dawn"),
                "Day step two should project the dawn environment tag.");
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 2,
                "Same-group day and dawn auras should take the higher +2 instead of stacking to +3.");
            _test.Eq(SaveBonus(runtime, state, ally, enemy, "charm"), 2,
                "The selected dawn aura should affect another save tag through the real resolver.");

            ally.SetAnchorCoord(new Vector2I(4, 1));
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 2,
                "The dawn-only radius-three aura should reach beyond the ordinary radius-two aura.");
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 3 }
            ));
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 0,
                "Outside dawn, the farther ally should lose both unavailable aura candidates.");
            holder.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 1,
                "Aura distance should use the source and beneficiary footprints, not anchor distance.");
            holder.SetBodySizeProjection(BattleUnitState.BodySizeMedium);
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 0,
                "Returning the source to one cell should remove footprint-only aura reach.");

            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 2 }
            ));
            holder.MarkDead();
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 0,
                "A dead aura source should stop contributing immediately.");
            holder.ReviveWithHp(30, 30);
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 2,
                "Reviving the still-equipped source should restore the dynamic aura.");

            holder.ReplaceEquipmentAbilityProjectionTyped(
                Array.Empty<BattleEquipmentAbilitySourceState>(),
                Array.Empty<BattleTemporalProgressModifierState>()
            );
            _test.Eq(AttackBonus(runtime, state, ally, enemy), 0,
                "Removing the source projection should remove the aura without stale cache state.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleFixture(runtime, state);
        }
    }

    private static EquipmentCheckAuraDefinition Aura(
        StringName id,
        int bonus,
        int radius,
        StringName environmentTag = default
    ) => new()
    {
        AuraId = id,
        ReplacementGroupId = "dawn_check_aura",
        Radius = radius,
        AttackBonus = bonus,
        SaveBonus = bonus,
        EnvironmentTag = environmentTag == default ? new StringName("") : environmentTag,
        AttackTargetCreatureTags = new StringName[] { "fiend", "undead" },
    };

    private static int AttackBonus(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target
    )
    {
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill("check_aura_attack");
        BattleAttackCheckPolicyContext context = runtime.GetAttackCheckPolicyService()
            .BuildSkillDefinitionAttackContext(
                state,
                attacker,
                target,
                skill,
                "check_aura_test",
                "check_aura_test",
                false
            );
        return runtime.GetAttackCheckPolicyService().BuildModifierBundle(context).TotalBonus;
    }

    private static int SaveBonus(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState target,
        BattleUnitState source,
        StringName saveTag
    )
    {
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "radiant",
            power: 1,
            saveDc: 20,
            saveAbility: "willpower",
            saveTag: saveTag,
            savePartialOnSuccess: true
        );
        AttackEffectResolutionResult result = runtime.GetDamageResolver().ResolveEffects(
            source,
            target,
            new[] { effect },
            DamageResolutionContext.Empty()
                .WithBattleState(state)
                .WithSaveRollOverrides(new[] { 10 })
        );
        return result.SaveResults.Length == 1 ? result.SaveResults[0].Bonus : -999;
    }

    private static int FormDamage(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState source,
        BattleUnitState target
    )
    {
        target.SetCurrentHp(30);
        AttackEffectResolutionResult result = runtime.GetDamageResolver().ResolveEffects(
            source,
            target,
            new[]
            {
                TestSkillDefinitionProjection.BuildEffect(
                    "damage",
                    effectTargetTeamFilter: "enemy",
                    power: 1,
                    damageTag: "physical_slash"
                ),
            },
            DamageResolutionContext.Empty()
                .WithBattleState(state)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
        );
        return result.HpDamage;
    }

    private static BattleUnitState Unit(
        StringName id,
        StringName faction,
        Vector2I coord,
        StringName binding = default
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 30);
        unit.attribute_snapshot.SetValue("willpower", 10);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetCurrentHp(30);
        if (binding != default && binding != "")
        {
            unit.ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = "instance:" + id,
                        EquipmentDefId = "test_check_aura_item",
                        SourceEquipmentInstanceId = id.ToString(),
                        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                        AbilityIds = new() { binding },
                    },
                },
                Array.Empty<BattleTemporalProgressModifierState>()
            );
        }
        return unit;
    }
}
