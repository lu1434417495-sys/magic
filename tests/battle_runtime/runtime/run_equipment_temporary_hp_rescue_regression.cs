using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_temporary_hp_rescue_regression : LifecycleTestSceneTree
{
    private const string BindingId = "binding.test.temporary_hp_rescue";
    private const string ScopeKey = "equipment_scope::dawn_rescue_set::rescue";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestExactCrossingSelectionAndLaterSegmentAbsorption();
            TestUsageReplacementAndNoImprovementContracts();
            TestChestExclusionAndDetachedTeamPreview();
            TestGrantedActionCanonicalPreviewAndAiValue();
        }
        catch (Exception ex)
        {
            _test.Fail($"Equipment temporary HP rescue regression crashed: {ex}");
        }
        RequestTestExit(_test.Finish("Equipment temporary HP rescue regression"));
    }

    private void TestExactCrossingSelectionAndLaterSegmentAbsorption()
    {
        BattleRuntimeModule runtime = Runtime(RescueProfile());
        BattleState state = BattleTestFixture.BuildFlatState("temporary_hp_selection", new(9, 9));
        try
        {
            BattleUnitState holder = Unit("holder", "player", new(3, 3), 100, BindingId);
            BattleUnitState hurt = Unit("hurt", "player", new(4, 3), 100);
            BattleUnitState low = Unit("low", "player", new(3, 4), 100);
            BattleUnitState middle = Unit("middle", "player", new(2, 3), 100);
            BattleUnitState high = Unit("high", "player", new(3, 2), 100);
            BattleUnitState fifth = Unit("fifth", "player", new(4, 4), 100);
            BattleUnitState outside = Unit("outside", "player", new(8, 8), 100);
            BattleUnitState enemy = Unit("enemy", "enemy", new(5, 3), 100);
            hurt.SetCurrentHp(30);
            low.SetCurrentHp(10);
            middle.SetCurrentHp(20);
            high.SetCurrentHp(40);
            fifth.SetCurrentHp(50);
            BattleTestFixture.InstallUnits(state,
                new[] { holder, hurt, low, middle, high, fifth, outside }, new[] { enemy });
            runtime.SetupStateForTests(state);

            AttackEffectResolutionResult result = runtime.GetDamageResolver().ResolveEffects(
                enemy,
                hurt,
                new[] { Damage(1), Damage(8) },
                DamageResolutionContext.Empty().WithBattleState(state)
                    .WithDamageOriginKind(BattleDamageOriginKind.TimelineUpkeep)
            );

            _test.Eq(hurt.GetCurrentHp(), 29,
                "An enemy periodic packet crossing exactly 30% should trigger before later segments.");
            _test.Eq(result.TemporaryHpAbsorbed, 8,
                "A later segment in the same root resolution should consume the newly granted pool.");
            _test.Eq(Temp(hurt, state), 4, "The triggering unit should be selected first and retain the remainder.");
            _test.Eq(Temp(low, state), 12, "The lowest HP ratio ally should be selected next.");
            _test.Eq(Temp(middle, state), 12, "The second-lowest HP ratio ally should be selected.");
            _test.Eq(Temp(high, state), 12, "The fourth slot should use deterministic HP-ratio ordering.");
            _test.Eq(Temp(fifth, state), 0, "The rescue should stop at four targets.");
            _test.Eq(Temp(holder, state), 0, "A healthier holder should not displace a lower-ratio ally.");
            _test.Eq(Temp(outside, state), 0, "Allies outside radius two should not receive the pool.");
            _test.Eq(holder.GetPerBattleChargeTyped(ScopeKey, 1), 0,
                "A successful group grant should consume the stable set-scoped battle use once.");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private void TestUsageReplacementAndNoImprovementContracts()
    {
        BattleRuntimeModule runtime = Runtime(RescueProfile(radius: 0, maxTargets: 1, selfOnly: true));
        BattleState state = BattleTestFixture.BuildFlatState("temporary_hp_usage", new(4, 4));
        try
        {
            BattleUnitState wearer = Unit("wearer", "player", new(1, 1), 100, BindingId, "instance_a");
            BattleUnitState enemy = Unit("enemy", "enemy", new(2, 1), 100);
            BattleTestFixture.InstallUnits(state, new[] { wearer }, new[] { enemy });
            runtime.SetupStateForTests(state);

            BattleTemporaryHitPointService.Grant(wearer, 20, 500,
                new(wearer.unit_id, "strong_source", "strong_pool"), 0);
            wearer.SetCurrentHp(30);
            Resolve(runtime, state, enemy, wearer, 1);
            _test.Eq(Temp(wearer, state), 19,
                "Canonical damage should be absorbed by the existing temporary HP pool before HP.");
            _test.Eq(wearer.GetPerBattleChargeTyped(ScopeKey, 1), 1,
                "A packet that never reaches HP should not consume threshold rescue usage.");

            BattleTemporaryHitPointService.Grant(wearer, 20, 500,
                new(wearer.unit_id, "strong_source", "strong_pool"), 0);
            wearer.SetCurrentHp(29);
            runtime.GetEquipmentAbilityRuntimeService().ResolveDamageTakenFinalized(
                new BattleEquipmentAbilityDamageAppliedContext
                {
                    SourceUnit = wearer,
                    TargetUnit = enemy,
                    BattleState = state,
                    RawDamage = 1,
                    HpDamage = 1,
                    HpBefore = 30,
                    DamageTag = "radiant",
                }
            );
            _test.Eq(Temp(wearer, state), 20,
                "A weaker rescue pool should not replace an existing stronger pool.");
            _test.Eq(wearer.GetPerBattleChargeTyped(ScopeKey, 1), 1,
                "A rescue with no improvable target should not consume its battle use.");

            BattleTemporaryHitPointService.Clear(wearer);
            wearer.ReplaceShieldStateTyped(5, 5, 100, "shield", wearer.unit_id, "shield");
            wearer.SetCurrentHp(30);
            Resolve(runtime, state, enemy, wearer, 1);
            _test.Eq(wearer.GetCurrentHp(), 30,
                "Shield-only contact should not count as an HP threshold crossing.");
            _test.Eq(wearer.GetPerBattleChargeTyped(ScopeKey, 1), 1,
                "A shield-only packet should leave threshold rescue usage available.");
            wearer.ClearShield();

            wearer.SetCurrentHp(30);
            Resolve(runtime, state, enemy, wearer, 1);
            _test.Eq(Temp(wearer, state), 12, "The first improving crossing should grant the pool.");
            _test.Eq(wearer.GetPerBattleChargeTyped(ScopeKey, 1), 0,
                "The successful crossing should consume the stable scope.");

            BattleTemporaryHitPointService.Clear(wearer);
            wearer.SetCurrentHp(30);
            wearer.ReplaceEquipmentAbilityProjectionTyped(
                new[] { Source("instance_b") }, Array.Empty<BattleTemporalProgressModifierState>());
            Resolve(runtime, state, enemy, wearer, 1);
            _test.Eq(Temp(wearer, state), 0,
                "Changing the equipment instance anchor must not refresh the set-scoped battle use.");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private void TestChestExclusionAndDetachedTeamPreview()
    {
        BattleRuntimeModule runtime = Runtime(
            RescueProfile(),
            RescueProfile("chest", radius: 0, maxTargets: 1, selfOnly: true,
                threshold: 20, amount: 10, priority: 200, scope: "none", usage: "chest_daily",
                period: EquipmentAbilityUsagePeriodKind.PerWorldDay)
        );
        BattleState state = BattleTestFixture.BuildFlatState("temporary_hp_preview", new(6, 6));
        try
        {
            BattleUnitState holder = Unit("holder", "player", new(2, 2), 100, BindingId);
            BattleUnitState ally = Unit("ally", "player", new(3, 2), 100);
            BattleUnitState enemy = Unit("enemy", "enemy", new(4, 2), 100);
            holder.SetCurrentHp(31);
            ally.SetCurrentHp(20);
            BattleTestFixture.InstallUnits(state, new[] { holder, ally }, new[] { enemy });
            runtime.SetupStateForTests(state);
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 27 }
            ));

            Resolve(runtime, state, enemy, holder, 12);
            _test.Eq(Temp(holder, state), 10,
                "On one transition crossing 30% and 20%, the higher-priority chest profile should win.");
            _test.Eq(Temp(ally, state), 0,
                "Mutually exclusive profiles must not also grant the eight-piece team pool.");
            _test.False(EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(
                    holder, "holder", "chest_daily",
                    EquipmentAbilityUsagePeriodKind.PerWorldDay, 1,
                    state.GetEnvironmentSnapshot().WorldStep),
                "The winning chest rescue should consume its persistent daily allowance.");

            BattleTemporaryHitPointService.Clear(holder);
            holder.SetCurrentHp(100);
            ally.SetCurrentHp(30);
            BattleDamagePreviewWorkingSet working =
                BattleDamagePreviewWorkingSet.CreateDetached(enemy, ally, state);
            runtime.GetDamageResolver().PreviewDamageEffectOnWorkingSetTyped(
                working,
                Damage(1),
                DamageResolutionContext.Empty().WithBattleState(working.BattleState)
            );
            working.BattleState.TryGetUnitTyped(holder.unit_id, out BattleUnitState previewHolder);
            working.BattleState.TryGetUnitTyped(ally.unit_id, out BattleUnitState previewAlly);
            _test.Eq(Temp(previewAlly, working.BattleState), 12,
                "Detached nonfatal preview should replay the threshold rescue on the target clone.");
            _test.Eq(Temp(previewHolder, working.BattleState), 12,
                "Detached preview should expose the full cloned team to rescue target selection.");
            _test.Eq(Temp(holder, state), 0, "Preview must not mutate the live holder.");
            _test.Eq(Temp(ally, state), 0, "Preview must not mutate the live target.");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private void TestGrantedActionCanonicalPreviewAndAiValue()
    {
        const string grantId = "grant.test.temporary_hp_avatar";
        const string skillId = "skill.test.temporary_hp_avatar";
        EquipmentTemporaryHitPointDefinition profile = new()
        {
            ProfileId = "avatar_pool",
            Trigger = EquipmentTemporaryHitPointTriggerKind.GrantedAction,
            GrantedActionId = grantId,
            Radius = 3,
            MaxTargets = 4,
            Minimum = 12,
            Maximum = 12,
            DurationTu = 300,
            ReplacementGroupId = "avatar_pool",
        };
        EquipmentAbilityBindingDefinition binding = new()
        {
            BindingId = BindingId,
            Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { profile }),
            GrantedActions = new[]
            {
                new EquipmentGrantedActionDefinition
                {
                    GrantedActionId = grantId,
                    GrantedKind = EquipmentGrantedActionKind.Skill,
                    SkillId = skillId,
                    SkillLevel = 1,
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay,
                    MaxUsesPerPeriod = 1,
                },
            },
        };
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
            skillId,
            "Temporary HP Avatar",
            TestSkillDefinitionProjection.BuildCombatProfile(
                skillId,
                effects: new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "status",
                        effectTargetTeamFilter: "self",
                        statusId: "test_temporary_hp_avatar",
                        durationTu: 300
                    ),
                },
                targetMode: "unit",
                targetTeamFilter: "self",
                rangeValue: 0,
                apCost: 0
            )
        );
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            [BindingId] = binding,
        };
        var skills = new Dictionary<StringName, SkillDefinition> { [skillId] = skill };
        BattleRuntimeModule runtime = new();
        BattleState state = BattleTestFixture.BuildFlatState("temporary_hp_avatar_preview", new(8, 8));
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 0 }
            )
        );
        BattlePreview preview = null;
        try
        {
            runtime.setup(skill_definitions: skills, equipment_ability_bindings: bindings);
            BattleUnitState holder = Unit("avatar_holder", "player", new(2, 2), 100, BindingId);
            BattleUnitState ally = Unit("avatar_ally", "player", new(4, 2), 100);
            BattleUnitState outside = Unit("avatar_outside", "player", new(7, 7), 100);
            BattleUnitState enemy = Unit("avatar_enemy", "enemy", new(5, 2), 100);
            BattleTestFixture.InstallUnits(state, new[] { holder, ally, outside }, new[] { enemy });
            state.active_unit_id = holder.unit_id;
            state.PhaseKind = BattlePhaseKind.UnitActing;
            runtime.SetupStateForTests(state);
            WeaponAbilityCommandTestSupport.PrimeActionResources(holder, ap: 2);
            holder.SetCurrentAp(2);

            BattleAvailableSkillEntry entry = FindEquipmentSkill(
                holder, state, skills, bindings, skillId, grantId);
            _test.True(
                entry.IsSelectable,
                $"The world-day granted action fixture should be selectable. reason={entry.DisabledReason}"
            );
            BattleCommand command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
                holder, holder, entry, skillId);
            preview = runtime.PreviewCommand(command);

            _test.True(preview?.allowed == true,
                $"The granted avatar action should use the canonical command preview path. log={string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}");
            BattleEquipmentAbilityCommandPreviewResult equipmentPreview =
                preview.EquipmentAbilityPreviewTyped;
            _test.True(equipmentPreview.Triggered,
                "Detached granted-action preview should report the temporary HP reaction.");
            _test.Eq(Temp(equipmentPreview.SourceUnitAfter, state), 12,
                "The detached source-after snapshot should contain the granted pool.");
            _test.Eq(equipmentPreview.Actions.Count, 1,
                "The temporary HP profile should project one typed equipment action.");
            if (equipmentPreview.Actions.Count == 1)
            {
                _test.Eq(equipmentPreview.Actions[0].TemporaryHitPointGrants.Count, 2,
                    "The typed preview should enumerate the in-range source and ally grants.");
            }
            _test.Eq(Temp(holder, state), 0, "Command preview must not mutate live source temporary HP.");
            _test.Eq(Temp(ally, state), 0, "Command preview must not mutate live ally temporary HP.");
            _test.Eq(Temp(outside, state), 0, "Out-of-range allies must remain absent from the grant.");

            using (GodotProjectionLease<Godot.Collections.Dictionary> lease =
                BattlePreviewProjection.BuildLease(preview))
            {
                Godot.Collections.Dictionary equipment = lease.Value[
                    "equipment_ability_preview"
                ].AsGodotDictionary();
                Godot.Collections.Array actions = equipment["actions"].AsGodotArray();
                _test.Eq(actions.Count, 1,
                    "Command projection should preserve the temporary HP action.");
                if (actions.Count == 1)
                {
                    Godot.Collections.Array grants = actions[0].AsGodotDictionary()[
                        "temporary_hit_point_grants"
                    ].AsGodotArray();
                    _test.Eq(grants.Count, 2,
                        "Command projection should preserve both typed temporary HP grants.");
                    if (grants.Count > 0)
                    {
                        _test.Eq(grants[0].AsGodotDictionary()["resulting_amount"].AsInt32(), 12,
                            "Projected grant details should expose the resulting pool amount.");
                    }
                }
            }

            using var scorer = new BattleAiScoreService();
            scorer.Setup(runtime.GetDamageResolver());
            BattleAiScoreInput score = scorer.BuildSkillScoreInput(
                new BattleAiContext
                {
                    state = state,
                    unit_state = holder,
                    grid_service = runtime.GetGridService(),
                },
                skill,
                command,
                preview,
                skill.CombatProfile.EffectDefinitions
            );
            _test.Eq(score?.estimated_temporary_hp_granted ?? -1, 24,
                "AI scoring should value the two real pool improvements through a distinct metric.");
            _test.Eq(score?.estimated_healing ?? -1, 0,
                "Temporary HP benefit must not be reported as healing.");
            _test.True((score?.hit_payoff_score ?? 0) > 0,
                "The canonical preview pool improvement should contribute positive defensive payoff.");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleFixture(runtime, state);
        }
    }

    private static EquipmentTemporaryHitPointDefinition RescueProfile(
        StringName id = default, int radius = 2, int maxTargets = 4, bool selfOnly = false,
        int threshold = 30, int amount = 12, int priority = 100,
        StringName scope = default, StringName usage = default,
        EquipmentAbilityUsagePeriodKind period = EquipmentAbilityUsagePeriodKind.PerBattle) => new()
    {
        ProfileId = id == default || id == "" ? "rescue" : id,
        Trigger = EquipmentTemporaryHitPointTriggerKind.DamageThreshold,
        Radius = radius,
        MaxTargets = maxTargets,
        ThresholdPercent = threshold,
        TriggerSelfOnly = selfOnly,
        Minimum = amount,
        Maximum = amount,
        DurationTu = 300,
        ReplacementGroupId = "dawn_rescue",
        Priority = priority,
        UsageKey = usage == default || usage == "" ? "rescue" : usage,
        UsagePeriod = period,
        MaxUses = 1,
        PerBattleScopeId = scope == "none" ? "" : scope == default ? "dawn_rescue_set" : scope,
    };

    private static BattleRuntimeModule Runtime(params EquipmentTemporaryHitPointDefinition[] profiles)
    {
        BattleRuntimeModule runtime = new();
        runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            [BindingId] = new() { BindingId = BindingId, Profiles = EquipmentAbilityBindingProfileSet.Of(profiles)},
        });
        return runtime;
    }

    private static AttackEffectResolutionResult Resolve(BattleRuntimeModule runtime, BattleState state,
        BattleUnitState source, BattleUnitState target, int damage) =>
        runtime.GetDamageResolver().ResolveEffects(source, target, new[] { Damage(damage) },
            DamageResolutionContext.Empty().WithBattleState(state));

    private static CombatEffectDefinition Damage(int amount) =>
        TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "radiant", power: amount);

    private static int Temp(BattleUnitState unit, BattleState state) =>
        BattleTemporaryHitPointService.Read(unit, state.timeline.current_tu).Remaining;

    private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord, int maxHp,
        StringName binding = default, StringName instance = default)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: maxHp);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, maxHp);
        unit.SetCurrentHp(maxHp);
        if (binding != default && binding != "")
        {
            StringName resolvedInstance = instance == default ? id : instance;
            EquipmentInstanceState item = EquipmentInstanceState.CreateInstance(
                "test_temporary_hp_item", resolvedInstance.ToString());
            EquipmentState equipment = new();
            equipment.SetEquippedEntry("head", "test_temporary_hp_item",
                new Godot.Collections.Array<StringName> { "head" }, item);
            unit.SetEquipmentView(equipment);
            unit.ReplaceEquipmentAbilityProjectionTyped(new[] { Source(instance == default ? id : instance) },
                Array.Empty<BattleTemporalProgressModifierState>());
        }
        return unit;
    }

    private static BattleEquipmentAbilitySourceState Source(StringName instance) => new()
    {
        EffectiveInstanceKey = "instance:" + instance,
        EquipmentDefId = "test_temporary_hp_item",
        SourceEquipmentInstanceId = instance.ToString(),
        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
        AbilityIds = new() { BindingId },
    };

    private static BattleAvailableSkillEntry FindEquipmentSkill(
        BattleUnitState holder,
        BattleState state,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        StringName skillId,
        StringName grantId)
    {
        BattleSkillAvailabilityView view = new BattleSkillAvailabilityService(
            skills,
            bindings,
            new Dictionary<StringName, ItemDefinition>())
            .BuildView(new BattleSkillAvailabilityQuery
            {
                User = holder,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                IncludeKnownSkills = false,
                IncludeEquipmentSkills = true,
                WorldStep = state.GetEnvironmentSnapshot().WorldStep,
                BattleState = state,
            });
        foreach (BattleAvailableSkillEntry entry in view.SkillEntries)
            if (entry?.EntryRef.SkillId == skillId
                && entry.EquipmentBindingId == BindingId
                && entry.EquipmentGrantedActionId == grantId)
                return entry;
        throw new InvalidOperationException("temporary HP granted skill entry missing");
    }
}
