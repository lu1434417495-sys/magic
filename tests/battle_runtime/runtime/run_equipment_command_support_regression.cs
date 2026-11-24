using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_command_support_regression
    : LifecycleTestSceneTree
{
    private static readonly StringName GuardBinding = "test.command_support.guard";
    private static readonly StringName PursuitBinding = "test.command_support.pursuit";
    private static readonly StringName ConversionBinding =
        "test.command_support.conversion";
    private static readonly StringName ConversionUsage =
        "test.command_support.conversion.daily";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestGuardConsumesOnceForWholePacketAndNextPacketResolves();
            TestGuardWinsRedirectArbitrationWithoutConsumingRedirect();
            TestGuardWinsOneShotConversionWithoutDoubleConsumption();
            TestInvalidatedGuardFallsBackToConversion();
            TestGuardPreservesLayeredAbsorptionResources();
            TestInvalidatedGuardFallsBackToNormalAbsorption();
            TestZeroPostDefensePacketPreservesGuard();
            TestDetachedPreviewConsumesOnlyDetachedGuard();
            TestPursuitExecutesOnceWithEquipmentOrigin();
            TestPursuitRetentionAndCleanup();
            TestHudProjectsPreparationPurposeAndRemainingTu();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Equipment command support regression"));
    }

    private void TestGuardConsumesOnceForWholePacketAndNextPacketResolves()
    {
        using var fixture = new GuardFixture(withRedirect: false);
        int hpBefore = fixture.Target.GetCurrentHp();
        AttackEffectResolutionResult guarded = fixture.ResolveMixedPacket();

        _test.Eq(fixture.Target.GetCurrentHp(), hpBefore,
            "guard should immunize the whole mixed-type damage packet");
        _test.False(HasPreparation(fixture.Target, EquipmentCommandSupportKind.Guard),
            "one mixed packet should consume guard exactly once");
        DamageEventResult guardedEvent = guarded.DamageEvents.Single(value =>
            value.PacketSegments?.Count == 2);
        _test.True(
            guardedEvent.PacketSegments.Any(segment => segment.DamageTag == "poison")
            && guardedEvent.PacketSegments.Any(segment => segment.DamageTag == "physical_blunt"),
            "guarded packet should retain every original damage-type segment");

        fixture.ResolveMixedPacket();
        _test.True(fixture.Target.GetCurrentHp() < hpBefore,
            "the packet after consumed guard should resolve normally");
    }

    private void TestGuardWinsRedirectArbitrationWithoutConsumingRedirect()
    {
        using var fixture = new GuardFixture(withRedirect: true);
        int targetHp = fixture.Target.GetCurrentHp();
        int protectorHp = fixture.Protector.GetCurrentHp();
        fixture.ResolveMixedPacket();

        _test.Eq(fixture.Target.GetCurrentHp(), targetHp,
            "guard winner should protect the original target");
        _test.Eq(fixture.Protector.GetCurrentHp(), protectorHp,
            "guard winner should prevent redirect damage from starting");
        _test.Eq(fixture.Protector.EquipmentDefenseState.Preparations.Count, 1,
            "guard winner must leave the losing one-shot redirect preparation intact");

        fixture.ResolveMixedPacket();
        _test.True(fixture.Protector.GetCurrentHp() < protectorHp,
            "the preserved redirect should win the following packet");
        _test.Eq(fixture.Protector.EquipmentDefenseState.Preparations.Count, 0,
            "redirect should consume only when it actually wins a packet");
    }

    private void TestZeroPostDefensePacketPreservesGuard()
    {
        using var fixture = new GuardFixture(
            withRedirect: false,
            withConversion: true
        );
        var zeroHook = new ZeroDamageHook(() => ConversionUsed(fixture.Target));
        fixture.Runtime.GetDamageResolver().SetDamageApplicationHook(zeroHook);
        fixture.ResolvePhysicalPacket();

        _test.Eq(fixture.Target.GetCurrentHp(), 100,
            "a packet reduced to zero before absorption should deal no damage");
        _test.True(HasPreparation(fixture.Target, EquipmentCommandSupportKind.Guard),
            "a zero post-defense packet must not consume guard");
        _test.Eq(ConversionUsed(fixture.Target), 0,
            "a zero post-defense packet must not consume a prepared conversion");
        _test.True(zeroHook.CallCount > 0, "the zero-damage fixture must reach the canonical application hook");
        _test.Eq(zeroHook.ConversionUsesAtHook, 0,
            "incoming conversion must remain a reservation until the application hook has resolved");
        fixture.Runtime.GetDamageResolver().SetDamageApplicationHook(null);
        fixture.ResolvePhysicalPacket();
        _test.Eq(ConversionUsed(fixture.Target), 0, "the next direct-effect packet may spend guard without spending the losing conversion");
        fixture.ResolvePhysicalPacket();
        _test.Eq(ConversionUsed(fixture.Target), 1, "the following direct-effect packet may spend the preserved beneficial conversion");
        _test.Eq(fixture.Target.GetCurrentHp(), 95, "the direct-effect fallback retains the converted freeze immunity");
    }

    private void TestGuardPreservesLayeredAbsorptionResources()
    {
        using var fixture = new GuardFixture(withRedirect: false);
        fixture.Target.ReplaceShieldStateTyped(
            4,
            4,
            120,
            "test.command_support.shield",
            fixture.Target.unit_id,
            "test"
        );
        BattleTemporaryHitPointService.Grant(
            fixture.Target,
            5,
            120,
            new BattleTemporaryHitPointSourceIdentity(
                fixture.Target.unit_id,
                "test.command_support.temp_hp",
                "test.command_support.temp_hp"
            ),
            0
        );
        var absorption = new OneShotAbsorptionProbe();
        fixture.Runtime.GetDamageResolver().SetEquipmentAbilityPorts(
            absorption,
            reactionSink: null
        );
        fixture.ResolveMixedPacket();

        _test.Eq(fixture.Target.GetCurrentHp(), 100,
            "guard should immunize the packet before any absorption layer spends");
        _test.Eq(fixture.Target.GetShieldStateTyped().CurrentHp, 4,
            "guard winner must preserve the target shield");
        _test.Eq(
            BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining,
            5,
            "guard winner must preserve temporary HP"
        );
        _test.False(absorption.Consumed,
            "guard winner must preserve a one-shot equipment absorption");
        _test.Eq(absorption.Attempts, 0,
            "guarded damage must not reach one-shot absorption arbitration");
        _test.False(HasPreparation(fixture.Target, EquipmentCommandSupportKind.Guard),
            "positive post-defense damage should consume guard exactly once");
    }

    private void TestInvalidatedGuardFallsBackToNormalAbsorption()
    {
        using var fixture = new GuardFixture(withRedirect: false);
        fixture.Target.ReplaceShieldStateTyped(
            4,
            4,
            120,
            "test.command_support.fallback_shield",
            fixture.Target.unit_id,
            "test"
        );
        BattleTemporaryHitPointService.Grant(
            fixture.Target,
            5,
            120,
            new BattleTemporaryHitPointSourceIdentity(
                fixture.Target.unit_id,
                "test.command_support.fallback_temp_hp",
                "test.command_support.fallback_temp_hp"
            ),
            0
        );
        fixture.Runtime.GetDamageResolver().SetDamageApplicationHook(
            new RemoveGuardSourceHook(fixture.Target)
        );
        fixture.ResolveMixedPacket();

        _test.Eq(fixture.Target.GetShieldStateTyped().CurrentHp, 0,
            "a guard invalidated before activation should fall back through shield");
        _test.Eq(
            BattleTemporaryHitPointService.Read(fixture.Target, 0).Remaining,
            0,
            "invalid guard fallback should continue through temporary HP"
        );
        _test.Eq(fixture.Target.GetCurrentHp(), 98,
            "invalid guard fallback must apply the post-absorption remainder normally");
        _test.False(HasPreparation(fixture.Target, EquipmentCommandSupportKind.Guard),
            "source invalidation should reconcile the stale guard preparation");
    }

    private void TestGuardWinsOneShotConversionWithoutDoubleConsumption()
    {
        using var fixture = new GuardFixture(
            withRedirect: false,
            withConversion: true
        );
        BattleDamagePreviewWorkingSet working =
            BattleDamagePreviewWorkingSet.CreateDetached(
                fixture.Attacker,
                fixture.Target,
                fixture.State
            );
        fixture.Runtime.GetDamageResolver().PreviewDamageEffectOnWorkingSetTyped(
            working,
            GuardFixture.MixedDamageEffect(),
            DamageResolutionContext.ForSkill("test.command_support.conversion_preview")
                .WithBattleState(working.BattleState)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
        );
        _test.Eq(
            ConversionUsed(working.TargetPreview),
            0,
            "detached guard winner should suppress one-shot conversion usage"
        );

        fixture.ResolveMixedPacket();
        _test.False(HasPreparation(fixture.Target, EquipmentCommandSupportKind.Guard),
            "guard should be the stable winner for the first packet");
        _test.Eq(ConversionUsed(fixture.Target), 0,
            "a losing one-shot conversion must not be consumed with guard");

        fixture.ResolveMixedPacket();
        _test.Eq(ConversionUsed(fixture.Target), 1,
            "the preserved conversion should consume on the following eligible packet");
    }

    private void TestInvalidatedGuardFallsBackToConversion()
    {
        using var fixture = new GuardFixture(
            withRedirect: false,
            withConversion: true
        );
        fixture.Runtime.GetDamageResolver().SetDamageApplicationHook(
            new RemoveGuardKeepConversionHook(fixture.Target)
        );
        fixture.ResolvePhysicalPacket();

        _test.False(HasPreparation(fixture.Target, EquipmentCommandSupportKind.Guard),
            "removing only the guard binding should invalidate its preparation");
        _test.Eq(ConversionUsed(fixture.Target), 1,
            "guard invalidation should commit the retained beneficial conversion once");
        _test.Eq(fixture.Target.GetCurrentHp(), 95,
            "fallback should keep converted resistance results before applying normal HP damage");
    }

    private void TestDetachedPreviewConsumesOnlyDetachedGuard()
    {
        using var fixture = new GuardFixture(withRedirect: false);
        BattleDamagePreviewWorkingSet working =
            BattleDamagePreviewWorkingSet.CreateDetached(
                fixture.Attacker,
                fixture.Target,
                fixture.State
            );
        BattleDamagePreviewResult preview = fixture.Runtime.GetDamageResolver()
            .PreviewDamageEffectOnWorkingSetTyped(
                working,
                GuardFixture.MixedDamageEffect(),
                DamageResolutionContext.ForSkill("test.command_support.preview")
                    .WithBattleState(working.BattleState)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
            );

        _test.Eq(preview.HpDamage, 0,
            "canonical detached preview should include guard immunity");
        _test.True(HasPreparation(fixture.Target, EquipmentCommandSupportKind.Guard),
            "canonical preview must not consume the authoritative guard");
        _test.False(HasPreparation(working.TargetPreview, EquipmentCommandSupportKind.Guard),
            "the detached working set should advance its own one-shot state");
    }

    private void TestPursuitExecutesOnceWithEquipmentOrigin()
    {
        SkillDefinition basicAttack = BuildBasicAttack();
        BattleUnitState actor = ArmedUnit("pursuit_actor", "player", new Vector2I(1, 1));
        BattleUnitState target = ArmedUnit("pursuit_target", "enemy", new Vector2I(2, 1));
        AddEquipmentSource(actor, PursuitBinding);
        BattleState state = BattleTestFixture.BuildFlatState(
            "command_support_pursuit",
            new Vector2I(5, 4)
        );
        BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { target });
        using var runtime = new BattleRuntimeModule();
        runtime.setup(
            basic_attack_skill_id: basicAttack.SkillId,
            skill_definitions: new Dictionary<StringName, SkillDefinition>
            {
                [basicAttack.SkillId] = basicAttack,
            }
        );
        runtime.SetupStateForTests(state);
        var resolver = new RecordingFixedResolver();
        runtime.ConfigureDamageResolverForTests(resolver);
        AddPreparation(actor, EquipmentCommandSupportKind.Pursuit, PursuitBinding, 120);

        int hpBefore = target.GetCurrentHp();
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(runtime, batch, () =>
        {
            using BattleLogicalAttackScope attack = runtime.BeginLogicalAttack(
                BattleAttackDeliveryKind.MeleeWeapon
            );
            runtime.GetDamageResolver().ResolveAttackEffects(
                actor,
                target,
                basicAttack.CombatProfile.EffectDefinitions,
                new AttackCheckInput(skillId: basicAttack.SkillId),
                new AttackContext
                {
                    BattleState = state,
                    SkillId = basicAttack.SkillId,
                    EventBatch = batch,
                    Action = attack.Context,
                    DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
                }
            );
            attack.Complete();
        });

        _test.Eq(resolver.Origins.Count, 2,
            "one successful ordinary weapon command should add exactly one pursuit attack");
        _test.Eq(resolver.Origins[0], new StringName("player_command"),
            "the root command should retain player-command origin");
        _test.Eq(resolver.Origins[1], new StringName("equipment_ability"),
            "pursuit should execute through the canonical equipment origin");
        _test.True(target.GetCurrentHp() < hpBefore,
            "the original command and pursuit should both reach the target");
        _test.False(HasPreparation(actor, EquipmentCommandSupportKind.Pursuit),
            "pursuit should consume immediately before the canonical follow-up starts");
        BattleTestFixture.DisposeBattleFixture(runtime, state);
    }

    private void TestPursuitRetentionAndCleanup()
    {
        SkillDefinition basicAttack = BuildBasicAttack();
        BattleUnitState actor = ArmedUnit("retention_actor", "player", new Vector2I(1, 1));
        BattleUnitState target = ArmedUnit("retention_target", "enemy", new Vector2I(4, 1));
        AddEquipmentSource(actor, PursuitBinding);
        BattleState state = BattleTestFixture.BuildFlatState(
            "command_support_retention",
            new Vector2I(7, 4)
        );
        BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { target });
        using var runtime = new BattleRuntimeModule();
        runtime.setup(
            basic_attack_skill_id: basicAttack.SkillId,
            skill_definitions: new Dictionary<StringName, SkillDefinition>
            {
                [basicAttack.SkillId] = basicAttack,
            }
        );
        runtime.SetupStateForTests(state);
        AddPreparation(actor, EquipmentCommandSupportKind.Pursuit, PursuitBinding, 120);

        using var batch = new BattleEventBatch();
        BattleEquipmentCommandSupportRuntime.ResolvePursuitOnRootCompleted(
            runtime._moduleBorrowers.EquipmentAbilityBridge,
            RootWithFact(actor, target, attackSucceeded: false, BattleEffectOrigin.PlayerCommand()),
            batch
        );
        _test.True(HasPreparation(actor, EquipmentCommandSupportKind.Pursuit),
            "a missed command should retain pursuit");

        BattleEquipmentCommandSupportRuntime.ResolvePursuitOnRootCompleted(
            runtime._moduleBorrowers.EquipmentAbilityBridge,
            RootWithFact(actor, target, attackSucceeded: true, BattleEffectOrigin.PlayerCommand()),
            batch
        );
        _test.True(HasPreparation(actor, EquipmentCommandSupportKind.Pursuit),
            "an actual hit with no alive in-range LOS target should retain pursuit");

        target.SetAnchorCoord(new Vector2I(2, 1));
        actor.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = BattleStatusSemanticTable.STATUS_TIME_STASIS,
            stacks = 1,
            duration = 30,
        });
        BattleEquipmentCommandSupportRuntime.ResolvePursuitOnRootCompleted(
            runtime._moduleBorrowers.EquipmentAbilityBridge,
            RootWithFact(actor, target, attackSucceeded: true, BattleEffectOrigin.PlayerCommand()),
            batch
        );
        _test.True(HasPreparation(actor, EquipmentCommandSupportKind.Pursuit),
            "time stasis should block pursuit without consuming it");
        actor.EraseStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS);

        BattleEquipmentCommandSupportRuntime.ResolvePursuitOnRootCompleted(
            runtime._moduleBorrowers.EquipmentAbilityBridge,
            RootWithFact(actor, target, attackSucceeded: true, BattleEffectOrigin.EquipmentAbility()),
            batch
        );
        _test.True(HasPreparation(actor, EquipmentCommandSupportKind.Pursuit),
            "an equipment-origin hit must not recursively trigger pursuit");

        actor.ReplaceEquipmentAbilityProjectionTyped(
            Array.Empty<BattleEquipmentAbilitySourceState>(),
            Array.Empty<BattleTemporalProgressModifierState>()
        );
        BattleEquipmentCommandSupportRules.Reconcile(state);
        _test.False(HasPreparation(actor, EquipmentCommandSupportKind.Pursuit),
            "source removal or transfer should clear pursuit");

        AddEquipmentSource(actor, PursuitBinding);
        AddPreparation(actor, EquipmentCommandSupportKind.Pursuit, PursuitBinding, 120);
        state.timeline.current_tu = 120;
        BattleEquipmentCommandSupportRules.Reconcile(state);
        _test.False(HasPreparation(actor, EquipmentCommandSupportKind.Pursuit),
            "pursuit should expire exactly at its expiry TU");
        BattleTestFixture.DisposeBattleFixture(runtime, state);
    }

    private void TestHudProjectsPreparationPurposeAndRemainingTu()
    {
        using var fixture = new GuardFixture(withRedirect: false);
        fixture.State.timeline.current_tu = 25;
        IReadOnlyList<BattleHudStatusEffectSnapshot> statuses =
            BattleHudAdapter.BuildStatusEffectSnapshots(fixture.Target, fixture.State);
        BattleHudStatusEffectSnapshot guard = statuses.Single(value =>
            value.StatusId.StartsWith("equipment_command_support::", StringComparison.Ordinal));
        _test.Eq(guard.Label, "赦免准备", "HUD should expose the guard preparation label");
        _test.Eq(guard.RemainingTu, 95, "HUD should expose exact remaining TU");
        _test.True(guard.TooltipText.Contains("触发一次后消耗", StringComparison.Ordinal),
            "HUD should expose the preparation's one-trigger purpose");
    }

    private static BattleRootDamageCommandState RootWithFact(
        BattleUnitState actor,
        BattleUnitState target,
        bool attackSucceeded,
        BattleEffectOrigin origin
    )
    {
        var root = new BattleRootDamageCommandState();
        root.ObserveAttackResolution(
            new BattleAttackResolutionFact(
                new BattleAttackActionId(1),
                1,
                actor.unit_id,
                target.unit_id,
                actor.GetAnchorCoord(),
                target.GetAnchorCoord(),
                BattleAttackDeliveryKind.MeleeWeapon,
                attackSucceeded,
                false,
                true,
                origin
            )
        );
        return root;
    }

    private static bool HasPreparation(
        BattleUnitState unit,
        EquipmentCommandSupportKind kind
    ) => unit.EquipmentTemporalState.CommandSupportPreparations.Values.Any(
        preparation => preparation?.Kind == kind
    );

    private static int ConversionUsed(BattleUnitState unit) =>
        EquipmentAbilityUsageRuntime.GetUsedCount(
            unit?.GetEquipmentView().GetEquippedInstance("special_trinket"),
            ConversionUsage,
            EquipmentAbilityUsagePeriodKind.PerWorldDay,
            0
        );

    private static void AddPreparation(
        BattleUnitState target,
        EquipmentCommandSupportKind kind,
        StringName bindingId,
        int expiresAtTu
    )
    {
        StringName group = kind == EquipmentCommandSupportKind.Guard
            ? "test.command_support.guard_group"
            : "test.command_support.pursuit_group";
        target.EquipmentTemporalState.CommandSupportPreparations[group.ToString()] =
            new BattleEquipmentCommandSupportPreparation(
                kind,
                target.unit_id,
                target.unit_id,
                $"source:{bindingId}",
                $"instance:{bindingId}",
                "trait.test.command_support",
                bindingId,
                "action.test.command_support",
                group,
                expiresAtTu
            );
    }

    private static void AddEquipmentSource(BattleUnitState unit, StringName bindingId)
    {
        unit.ReplaceEquipmentAbilityProjectionTyped(
            new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = $"source:{bindingId}",
                    SourceEquipmentInstanceId = $"instance:{bindingId}",
                    EquipmentDefId = "item.test.command_support",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = new List<StringName> { bindingId },
                },
            },
            Array.Empty<BattleTemporalProgressModifierState>()
        );
    }

    private static BattleUnitState ArmedUnit(
        StringName id,
        StringName faction,
        Vector2I coord
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentHp: 100);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 20);
        unit.SetEquipmentView(new EquipmentState());
        unit.RestoreWeaponProjectionForMutationSnapshotExact(
            BattleUnitWeaponProjectionSnapshot.Present(
                new BattleWeaponProjectionValues(
                    "equipped",
                    "test_sword",
                    "test_sword_profile",
                    "melee",
                    "sword",
                    "one_handed",
                    1,
                    new BattleWeaponDiceValues(true, 1, 6, 0),
                    BattleWeaponDiceValues.PresentEmpty,
                    false,
                    false,
                    "physical_slash"
                )
            )
        );
        return unit;
    }

    private static SkillDefinition BuildBasicAttack() =>
        TestSkillDefinitionProjection.BuildSkill(
            "basic_attack",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                "basic_attack",
                new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "damage",
                        addWeaponDice: true,
                        useWeaponPhysicalDamageTag: true,
                        diceCount: 1,
                        diceSides: 1,
                        damageTag: "physical_slash"
                    ),
                },
                targetMode: "unit",
                targetTeamFilter: "enemy",
                rangeValue: 1,
                staminaCost: 0
            )
        );

    private sealed partial class RecordingFixedResolver
        : FixedSuccessOneDamageResolver
    {
        internal List<StringName> Origins { get; } = new();

        internal override AttackEffectResolutionResult ResolveAttackEffects(
            BattleUnitState source_unit,
            BattleUnitState target_unit,
            IEnumerable<CombatEffectDefinition> effect_definitions,
            AttackCheckInput attack_check,
            AttackContext attack_context
        )
        {
            Origins.Add(attack_context?.Action?.Origin?.OriginKind ?? "");
            return base.ResolveAttackEffects(
                source_unit,
                target_unit,
                effect_definitions,
                attack_check,
                attack_context
            );
        }
    }

    private sealed class ZeroDamageHook : IBattleDamageApplicationHook
    {
        private readonly Func<int> _conversionUses;
        internal int CallCount;
        internal int ConversionUsesAtHook;
        internal ZeroDamageHook(Func<int> conversionUses) => _conversionUses = conversionUses;
        public BattleDamageApplicationHookResult BeforeDamageResolved(
            BattleDamageApplicationHookContext context
        )
        {
            CallCount++;
            ConversionUsesAtHook = _conversionUses();
            return BattleDamageApplicationHookResult.ModifyResolvedDamage(0);
        }
    }

    private sealed class RemoveGuardSourceHook : IBattleDamageApplicationHook
    {
        private readonly BattleUnitState _target;

        internal RemoveGuardSourceHook(BattleUnitState target) => _target = target;

        public BattleDamageApplicationHookResult BeforeDamageResolved(
            BattleDamageApplicationHookContext context
        )
        {
            _target.ReplaceEquipmentAbilityProjectionTyped(
                Array.Empty<BattleEquipmentAbilitySourceState>(),
                Array.Empty<BattleTemporalProgressModifierState>()
            );
            return BattleDamageApplicationHookResult.StateChanged();
        }
    }

    private sealed class RemoveGuardKeepConversionHook : IBattleDamageApplicationHook
    {
        private readonly BattleUnitState _target;

        internal RemoveGuardKeepConversionHook(BattleUnitState target) => _target = target;

        public BattleDamageApplicationHookResult BeforeDamageResolved(
            BattleDamageApplicationHookContext context
        )
        {
            _target.ReplaceEquipmentAbilityProjectionTyped(
                new[]
                {
                    new BattleEquipmentAbilitySourceState
                    {
                        EffectiveInstanceKey = $"source:{GuardBinding}",
                        SourceEquipmentInstanceId = $"instance:{GuardBinding}",
                        EquipmentDefId = "item.test.command_support",
                        SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                        AbilityIds = new List<StringName> { ConversionBinding },
                    },
                },
                Array.Empty<BattleTemporalProgressModifierState>()
            );
            return BattleDamageApplicationHookResult.StateChanged();
        }
    }

    private sealed class OneShotAbsorptionProbe
        : IBattleEquipmentDamageQuery,
          IBattleEquipmentChargeDamagePort
    {
        internal int Attempts { get; private set; }
        internal bool Consumed { get; private set; }

        public bool HasAbsorptionSource(BattleUnitState target) => !Consumed;
        public bool HasSequentialDamageSource(BattleUnitState source) => false;
        public bool TryAbsorb(
            BattleUnitState source,
            BattleUnitState target,
            DamageResolutionContext context,
            StringName damageTag,
            int hpDamage
        )
        {
            Attempts++;
            if (Consumed)
                return false;
            Consumed = true;
            return true;
        }

        public void OnPrimaryHpDamage(
            BattleUnitState source,
            BattleUnitState target,
            DamageResolutionContext context,
            StringName damageTag,
            int hpDamage
        ) { }

        public BattleEquipmentDamagePacket TryDischarge(
            BattleUnitState source,
            BattleUnitState target,
            DamageResolutionContext context,
            int primaryHpDamage
        ) => null;

        public BattleEquipmentDamagePacket TryMeleeBurst(
            BattleUnitState source,
            BattleUnitState target,
            DamageResolutionContext context
        ) => null;

        public IReadOnlyList<BattleEquipmentDamagePacket> CollectResonances(
            BattleUnitState source,
            BattleState state,
            IReadOnlySet<StringName> submittedTags
        ) => Array.Empty<BattleEquipmentDamagePacket>();

        public bool IsPacketSourceActive(BattleUnitState source, string sourceKey) => false;

        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult>
            CollectBonusDamageDiceOnHit(BattleEquipmentAbilityBonusDamageDiceContext context) =>
                Array.Empty<BattleEquipmentAbilityBonusDamageDiceResult>();

        public StringName ResolveDamageRollModeOverride(
            BattleEquipmentAbilityDamageRollModeContext context
        ) => context?.CurrentRollMode ?? "";

        public IReadOnlyList<BattleEquipmentAbilityDamageReductionResult>
            CollectDamageReductions(BattleEquipmentAbilityDamageReductionContext context) =>
                Array.Empty<BattleEquipmentAbilityDamageReductionResult>();

        public IReadOnlyList<BattleEquipmentAbilityMitigationAuraResult>
            CollectMitigationAuras(BattleEquipmentAbilityMitigationAuraContext context) =>
                Array.Empty<BattleEquipmentAbilityMitigationAuraResult>();

        public IReadOnlyList<BattleEquipmentAbilityMitigationTierResult>
            CollectMitigationTiers(BattleEquipmentAbilityMitigationTierContext context) =>
                Array.Empty<BattleEquipmentAbilityMitigationTierResult>();

        public IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult>
            CollectBonusDamageDiceForEffect(BattleEquipmentAbilityDirectDamageContext context) =>
                Array.Empty<BattleEquipmentAbilityBonusDamageDiceResult>();
    }

    private sealed class GuardFixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Attacker = ArmedUnit(
            "guard_attacker", "enemy", new Vector2I(1, 1)
        );
        internal readonly BattleUnitState Target = ArmedUnit(
            "guard_target", "player", new Vector2I(3, 1)
        );
        internal readonly BattleUnitState Protector = ArmedUnit(
            "guard_protector", "player", new Vector2I(3, 2)
        );

        internal GuardFixture(bool withRedirect, bool withConversion = false)
        {
            var bindings = new Dictionary<
                StringName,
                EquipmentAbilityBindingDefinition
            >();
            if (withRedirect)
                bindings["test.command_support.redirect"] = RedirectBinding();
            if (withConversion)
                bindings[ConversionBinding] = ConversionAbilityBinding();
            Runtime.setup(
                equipment_ability_bindings: bindings
            );
            if (withConversion)
            {
                EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                    "item.test.command_support",
                    $"instance:{GuardBinding}"
                );
                Target.GetEquipmentView().SetEquippedEntry(
                    "special_trinket",
                    instance.item_id,
                    new StringName[] { "special_trinket" },
                    instance
                );
                Target.SetDamageResistanceTyped("freeze", "immune");
                Target.ReplaceEquipmentAbilityProjectionTyped(
                    new[]
                    {
                        new BattleEquipmentAbilitySourceState
                        {
                            EffectiveInstanceKey = $"source:{GuardBinding}",
                            SourceEquipmentInstanceId = $"instance:{GuardBinding}",
                            EquipmentDefId = "item.test.command_support",
                            SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                            AbilityIds = new List<StringName>
                            {
                                GuardBinding,
                                ConversionBinding,
                            },
                        },
                    },
                    Array.Empty<BattleTemporalProgressModifierState>()
                );
            }
            else
            {
                AddEquipmentSource(Target, GuardBinding);
            }
            if (withRedirect)
            {
                Protector.ReplaceEquipmentAbilityProjectionTyped(
                    new[]
                    {
                        new BattleEquipmentAbilitySourceState
                        {
                            EffectiveInstanceKey = "source:test.command_support.redirect",
                            SourceEquipmentInstanceId = "instance:test.command_support.redirect",
                            EquipmentDefId = "item.test.command_support.redirect",
                            SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                            AbilityIds = new List<StringName>
                            {
                                "test.command_support.redirect",
                            },
                        },
                    },
                    Array.Empty<BattleTemporalProgressModifierState>()
                );
            }
            State = BattleTestFixture.BuildFlatState(
                "command_support_guard",
                new Vector2I(6, 5)
            );
            State.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = 0 }
                )
            );
            BattleTestFixture.InstallUnits(
                State,
                new[] { Target, Protector },
                new[] { Attacker }
            );
            Runtime.SetupStateForTests(State);
            AddPreparation(Target, EquipmentCommandSupportKind.Guard, GuardBinding, 120);
            if (withRedirect)
            {
                BattleEquipmentDefenseSource source = Protector.EquipmentDefenseState.Sources
                    .Single(value => value.BindingId == new StringName("test.command_support.redirect"));
                Protector.EquipmentDefenseState.Preparations[source.Key] =
                    new BattleEquipmentDefensePreparation(
                        "test.command_support.redirect.prepare",
                        Target.unit_id
                    );
            }
        }

        internal AttackEffectResolutionResult ResolveMixedPacket()
        {
            CombatEffectDefinition effect = MixedDamageEffect();
            return ResolvePacket(effect, "test.command_support.guard_attack");
        }

        internal AttackEffectResolutionResult ResolvePhysicalPacket()
        {
            using var resource = new CombatEffectDef
            {
                effect_type = "damage",
                damage_tag = "physical_blunt",
                power = 10,
            };
            return ResolvePacket(
                CombatEffectDefinition.FromDiagnosticFixture(
                    resource,
                    "test://equipment_command_support"
                ),
                "test.command_support.guard_conversion_fallback"
            );
        }

        private AttackEffectResolutionResult ResolvePacket(
            CombatEffectDefinition effect,
            StringName skillId
        )
        {
            var root = new BattleRootDamageCommandState(State);
            var action = new BattleAttackActionContext(
                new BattleAttackActionId(1),
                1,
                BattleEffectOrigin.PlayerCommand(),
                BattleAttackDeliveryKind.MeleeWeapon,
                root
            );
            return Runtime.GetDamageResolver().ResolveEffects(
                Attacker,
                Target,
                new[] { effect },
                DamageResolutionContext.ForSkill(skillId)
                    .WithBattleState(State)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithAttackAction(action)
            );
        }

        internal static CombatEffectDefinition MixedDamageEffect()
        {
            using var physical = new CombatDamageSegmentDef
            {
                damage_tag = "physical_blunt",
                power = 10,
            };
            using var resource = new CombatEffectDef
            {
                effect_type = "damage",
                damage_tag = "poison",
                power = 1,
            };
            resource.extra_damage_segments.Add(physical);
            return CombatEffectDefinition.FromDiagnosticFixture(
                resource,
                "test://equipment_command_support"
            );
        }

        private static EquipmentAbilityBindingDefinition RedirectBinding() => new()
        {
            BindingId = "test.command_support.redirect",
            Profiles = EquipmentAbilityBindingProfileSet.Of(new EquipmentDefenseProfileDefinition[]
            {
                new EquipmentDamageRedirectDefenseDefinition
                {
                    ProfileId = "test.command_support.redirect.profile",
                    ReplacementGroupId = "test.command_support.redirect.group",
                    ActivationSkillId = "test.command_support.redirect.prepare",
                    TargetRadius = 1,
                },
            }),
        };

        private static EquipmentAbilityBindingDefinition
            ConversionAbilityBinding() => new()
        {
            BindingId = ConversionBinding,
            Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
            {
                new EquipmentIncomingDamageConversionDefinition
                {
                    ConversionId = "test.command_support.conversion.profile",
                    FromDamageTag = "physical_blunt",
                    ToDamageTag = "freeze",
                    ConvertedPercentBasisPoints = 5000,
                    Priority = 100,
                    MainDirectOnly = true,
                    ChanceBasisPoints = 10000,
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay,
                    MaxUsesPerPeriod = 1,
                    UsageKey = ConversionUsage,
                },
            }),
        };

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
