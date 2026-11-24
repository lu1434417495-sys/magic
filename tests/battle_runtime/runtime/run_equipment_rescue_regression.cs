using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class run_equipment_rescue_regression : LifecycleTestSceneTree
{
    private static readonly StringName PhoenixBindingId = "binding.test.rescue.phoenix";
    private static readonly StringName ShoesBindingId = "binding.test.rescue.shoes";
    private static readonly StringName FullSetTraitId = "trait.test.rescue.full_set";
    private static readonly StringName BurstSkillId = "skill.test.rescue.origin_burst";
    private static readonly StringName PhoenixUsageKey = "flame_mage_phoenix";
    private static readonly StringName ShoesUsageKey = "flame_mage_shoes_rescue";
    private const int WorldStep = 100;
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestSingleAndUpgradedRecoveryFormula();
            TestSingleLogicalCandidateSharesRobeDailyUsage();
            TestBlockedPriorityDoesNotConsume();
            TestShoesConsumeOnlyAfterFireRescueActuallyMoves();
            TestFullSetRelocatesBeforeShoesWithoutShoeUse();
            TestFullSetFallsBackToShoesBeyondUpgradeRadius();
            TestOtherFatalProtectionTriggersShoesWithoutRobeUse();
            TestNoSafeCandidateKeepsRecoveryAndOrigin();
            TestSafeCellOrderingAndHazardAvoidance();
            TestLargeFootprintAndBarrierAvoidance();
            TestOriginBurstShapeAndOldOriginExecution();
            TestDetachedPreviewKeepsCanonicalUsageAndBarrierGeometry();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Equipment rescue regression"));
    }

    private void TestSingleAndUpgradedRecoveryFormula()
    {
        using Fixture rounded = Fixture.Create(maxHp: 6, includeShoes: false);
        BattleFatalInterceptResult single = rounded.ResolveFatal("fire");
        _test.True(single.Intercepted, "single robe should deterministically intercept normal fatal damage.");
        _test.Eq(rounded.Wearer.GetCurrentHp(), 1, "20% of 6 should round half-up to 1 and respect min 1.");

        using Fixture minimum = Fixture.Create(maxHp: 40, includeShoes: false, fullSet: true);
        BattleFatalInterceptResult upgradedMinimum = minimum.ResolveFatal("fire");
        _test.True(upgradedMinimum.Intercepted, "full-set robe candidate should intercept normally.");
        _test.Eq(minimum.Wearer.GetCurrentHp(), 10, "full set should raise 8 HP to its 10 HP minimum.");

        using Fixture uncapped = Fixture.Create(maxHp: 200, includeShoes: false, fullSet: true);
        BattleFatalInterceptResult upgradedHighHp = uncapped.ResolveFatal("fire");
        _test.True(upgradedHighHp.Intercepted, "high-HP full-set candidate should intercept normally.");
        _test.Eq(uncapped.Wearer.GetCurrentHp(), 40, "full-set 20% recovery must not retain the obsolete 30 HP cap.");
    }

    private void TestSingleLogicalCandidateSharesRobeDailyUsage()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100, includeShoes: false);
        BattleFatalInterceptResult first = fixture.ResolveFatal("force");
        _test.True(first.Intercepted, "single robe version should spend the robe daily candidate.");
        fixture.ApplyFullSetTrait();
        fixture.Wearer.SetCurrentHp(1);
        BattleFatalInterceptResult second = fixture.ResolveFatal("force");
        _test.False(second.Intercepted, "upgrading to full set on the same day must not create a second candidate.");
        _test.Eq(fixture.RobeUsageCount(), 1, "single and upgraded effects should share one robe-instance daily ledger.");
    }

    private void TestBlockedPriorityDoesNotConsume()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100, includeShoes: false);
        BattleFatalInterceptResult result = fixture.ResolveFatal(
            "force",
            BattleDeathResolutionRules.PowerWordKillExecuteContext()
        );
        _test.False(result.Intercepted, "normal-priority phoenix must not stop a high-priority execution.");
        _test.Eq(
            result.Attempts[0].Outcome,
            BattleFatalInterceptAttemptOutcomeKind.BlockedByPriority,
            "priority rejection should stay explicit."
        );
        _test.Eq(fixture.RobeUsageCount(), 0, "priority rejection must not consume the daily robe use.");
    }

    private void TestShoesConsumeOnlyAfterFireRescueActuallyMoves()
    {
        using Fixture nonFire = Fixture.Create(maxHp: 100, includePhoenix: false, includeShoes: true);
        Vector2I origin = nonFire.Wearer.GetAnchorCoord();
        bool nonFireMoved = nonFire.ResolveShoes("force");
        _test.False(nonFireMoved, "shoes should ignore non-fire rescued fatal events.");
        _test.Eq(nonFire.Wearer.GetAnchorCoord(), origin, "non-fire rescue should retain the origin.");
        _test.Eq(nonFire.ShoesUsageCount(), 0, "non-fire rescue should not consume shoes.");

        using Fixture noCandidate = Fixture.Create(
            maxHp: 100,
            includePhoenix: false,
            includeShoes: true,
            mapSize: Vector2I.One,
            origin: Vector2I.Zero
        );
        bool failedMove = noCandidate.ResolveShoes("fire");
        _test.False(failedMove, "fire rescue with no safe cell should keep the wearer in place.");
        _test.Eq(noCandidate.ShoesUsageCount(), 0, "failed relocation must not consume shoes.");

        using Fixture moved = Fixture.Create(maxHp: 100, includePhoenix: false, includeShoes: true);
        bool didMove = moved.ResolveShoes("fire");
        _test.True(didMove, "fire rescue should use shoes when a safe destination exists.");
        _test.True(moved.Wearer.GetAnchorCoord() != moved.Origin, "successful shoes rescue must actually move.");
        _test.Eq(moved.ShoesUsageCount(), 1, "only an actual shoes move should consume its daily use.");
    }

    private void TestFullSetRelocatesBeforeShoesWithoutShoeUse()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100, includeShoes: true, fullSet: true);
        BattleFatalInterceptResult result = fixture.ResolveFatal("fire");
        _test.True(result.Intercepted, "full-set phoenix should recover the wearer.");
        _test.True(fixture.Wearer.GetAnchorCoord() != fixture.Origin, "full set should perform its three-cell relocation.");
        _test.Eq(fixture.ShoesUsageCount(), 0, "a successful full-set relocation must leave shoes unused.");
    }

    private void TestFullSetFallsBackToShoesBeyondUpgradeRadius()
    {
        using Fixture fixture = Fixture.Create(
            maxHp: 100,
            includeShoes: true,
            fullSet: true,
            mapSize: new Vector2I(11, 11),
            origin: new Vector2I(5, 5)
        );
        BattleGridService grid = fixture.Runtime.GetGridService();
        for (int y = 0; y < fixture.State.map_size.Y; y++)
        for (int x = 0; x < fixture.State.map_size.X; x++)
        {
            var coord = new Vector2I(x, y);
            int distance = grid.GetDistance(fixture.Origin, coord);
            if (distance > 0 && distance <= 3)
                fixture.SetImpassable(coord);
        }

        BattleFatalInterceptResult result = fixture.ResolveFatal("fire");
        int landingDistance = grid.GetDistance(fixture.Origin, fixture.Wearer.GetAnchorCoord());

        _test.True(result.Intercepted, "full-set phoenix should still recover before relocation fallback.");
        _test.True(
            landingDistance > 3 && landingDistance <= 6,
            "when radius three has no safe cell, shoes should continue the same rescue at radius six."
        );
        _test.Eq(fixture.RobeUsageCount(), 1, "successful phoenix recovery should consume the robe daily use.");
        _test.Eq(fixture.ShoesUsageCount(), 1, "only the successful radius-six fallback should consume shoes.");
    }

    private void TestOtherFatalProtectionTriggersShoesWithoutRobeUse()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100, includeShoes: true);
        fixture.ApplyRelentlessEnduranceTrait();
        fixture.Wearer.SetCurrentHp(5);

        AttackEffectResolutionResult result = fixture.DamageWearer(10, "fire");

        _test.Eq(
            result.HpDamage,
            5,
            "damage telemetry should retain the fatal incoming hit even when relentless endurance clamps survival HP."
        );
        _test.Eq(fixture.Wearer.GetCurrentHp(), 1, "the earlier fatal protection should remain the winning recovery.");
        _test.True(
            fixture.Wearer.GetAnchorCoord() != fixture.Origin,
            "post-protection fire rescue should still allow the shoes to relocate the survivor."
        );
        _test.Eq(fixture.RobeUsageCount(), 0, "an earlier fatal protection must leave the robe daily use untouched.");
        _test.Eq(fixture.ShoesUsageCount(), 1, "the successful post-protection shoes relocation should consume once.");
    }

    private void TestNoSafeCandidateKeepsRecoveryAndOrigin()
    {
        using Fixture fixture = Fixture.Create(
            maxHp: 40,
            includeShoes: false,
            fullSet: true,
            mapSize: Vector2I.One,
            origin: Vector2I.Zero
        );
        BattleFatalInterceptResult result = fixture.ResolveFatal("fire");
        _test.True(result.Intercepted, "lack of a safe cell must not roll back successful phoenix recovery.");
        _test.True(fixture.Wearer.IsAlive(), "the wearer should remain alive when relocation fails.");
        _test.Eq(fixture.Wearer.GetCurrentHp(), 10, "failed relocation should preserve upgraded recovery HP.");
        _test.Eq(fixture.Wearer.GetAnchorCoord(), Vector2I.Zero, "failed relocation should preserve the origin.");
        _test.Eq(fixture.RobeUsageCount(), 1, "successful recovery remains consumed when relocation fails.");
    }

    private void TestSafeCellOrderingAndHazardAvoidance()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100, includePhoenix: false, includeShoes: false);
        BattleGridService grid = fixture.Runtime.GetGridService();
        _test.True(
            BattleSafeRescueRelocationRules.TryFind(
                fixture.State,
                grid,
                fixture.Wearer,
                fixture.Origin,
                2,
                out Vector2I first
            ),
            "an open map should provide a rescue destination."
        );
        _test.Eq(first, fixture.Origin + new Vector2I(0, -1), "equal-distance cells should sort by Y then X.");

        fixture.SetImpassable(first);
        Vector2I secondExpected = fixture.Origin + new Vector2I(-1, 0);
        BattleCellState hazardous = fixture.State.GetCell(secondExpected);
        hazardous.timed_terrain_effects.Add(new BattleTerrainEffectState
        {
            field_instance_id = "test_rescue_hazard",
            effect_id = "test_rescue_hazard",
            effect_type = "damage",
            lifetime_policy = "battle",
            target_team_filter = "any",
            stack_behavior = "refresh",
            power = 1,
        });
        Vector2I spikeCoord = fixture.Origin + new Vector2I(1, 0);
        fixture.SetTerrain(spikeCoord, BattleTerrainKind.Spike);

        BattleUnitState melee = Fixture.Unit("rescue_melee", "enemies", 100, fixture.Origin + new Vector2I(0, 2));
        Fixture.SetMeleeWeapon(melee);
        fixture.AddUnit(melee, isEnemy: true);
        _test.True(
            BattleSafeRescueRelocationRules.TryFind(
                fixture.State,
                grid,
                fixture.Wearer,
                fixture.Origin,
                2,
                out Vector2I safe
            ),
            "query should skip obstacle, damaging terrain, spike and enemy melee threat."
        );
        _test.Eq(
            safe,
            fixture.Origin + new Vector2I(0, -2),
            "after unsafe distance-one cells, deterministic ordering should select the first safe Y/X cell."
        );
    }

    private void TestLargeFootprintAndBarrierAvoidance()
    {
        using Fixture large = Fixture.Create(
            maxHp: 100,
            includePhoenix: false,
            includeShoes: false,
            largeFootprint: true
        );
        Vector2I first = large.Origin + new Vector2I(0, -1);
        large.SetImpassable(first + new Vector2I(1, 1));
        _test.True(
            BattleSafeRescueRelocationRules.TryFind(
                large.State,
                large.Runtime.GetGridService(),
                large.Wearer,
                large.Origin,
                2,
                out Vector2I largeLanding
            ),
            "large unit should still find a destination when one full footprint is safe."
        );
        _test.True(
            largeLanding != first,
            "one blocked footprint cell should reject the entire large-unit landing."
        );

        using Fixture barrier = Fixture.Create(maxHp: 100, includePhoenix: false, includeShoes: false);
        barrier.State.LayeredBarrierStore.Put("test_rescue_barrier", BuildOriginBarrier(barrier));
        _test.False(
            BattleSafeRescueRelocationRules.TryFind(
                barrier.State,
                barrier.Runtime.GetGridService(),
                barrier.Wearer,
                barrier.Origin,
                2,
                out _
            ),
            "an active boundary enclosing only the origin should reject every crossing candidate."
        );
    }

    private void TestOriginBurstShapeAndOldOriginExecution()
    {
        SkillDefinition burst = BuildBurstSkill();
        CombatEffectDefinition effect = burst.CombatProfile.EffectDefinitions[0];
        _test.Eq(effect.DiceCount, 3, "origin burst should use three damage dice.");
        _test.Eq(effect.DiceSides, 6, "origin burst should use D6 damage dice.");
        _test.Eq(effect.SaveDc, 16, "origin burst should use fixed DC16.");
        _test.Eq(effect.SaveDcMode, new StringName("static"), "origin burst DC must be fixed.");
        _test.Eq(effect.DamageTag, new StringName("fire"), "origin burst should deal fire damage.");

        using Fixture single = Fixture.Create(maxHp: 100, includeShoes: false, includeBurst: true);
        BattleUnitState singleEnemy = Fixture.Unit("single_burst_enemy", "enemies", 100, single.Origin + new Vector2I(1, 0));
        single.AddUnit(singleEnemy, isEnemy: true);
        int singleHp = singleEnemy.GetCurrentHp();
        single.ResolveFatal("fire");
        _test.True(
            singleEnemy.GetCurrentHp() < singleHp,
            "the single logical robe candidate should burst once even without the full-set upgrade."
        );

        using Fixture full = Fixture.Create(maxHp: 100, includeShoes: false, includeBurst: true, fullSet: true);
        BattleUnitState oldOriginEnemy = Fixture.Unit("old_origin_enemy", "enemies", 100, full.Origin + new Vector2I(1, 0));
        BattleUnitState landingEnemy = Fixture.Unit("landing_enemy", "enemies", 100, full.Origin + new Vector2I(0, -4));
        full.AddUnit(oldOriginEnemy, isEnemy: true);
        full.AddUnit(landingEnemy, isEnemy: true);
        int oldHp = oldOriginEnemy.GetCurrentHp();
        int landingHp = landingEnemy.GetCurrentHp();
        full.ResolveFatal("fire");
        _test.True(oldOriginEnemy.GetCurrentHp() < oldHp, "full-set burst should resolve from the pre-teleport origin.");
        _test.Eq(landingEnemy.GetCurrentHp(), landingHp, "burst must not recenter on the rescue landing cell.");
    }

    private void TestDetachedPreviewKeepsCanonicalUsageAndBarrierGeometry()
    {
        using Fixture fixture = Fixture.Create(maxHp: 100, includeShoes: true, fullSet: true,
            includeBurst: true, includeSuccessStatus: true);
        BattleUnitState oldOriginEnemy = Fixture.Unit(
            "preview_old_origin_enemy",
            "enemies",
            100,
            fixture.Origin + new Vector2I(1, 0)
        );
        BattleUnitState landingAreaEnemy = Fixture.Unit(
            "preview_landing_area_enemy",
            "enemies",
            100,
            fixture.Origin + new Vector2I(0, -4)
        );
        BattleUnitState nestedFatalEnemy = Fixture.Unit(
            "preview_nested_fatal_enemy",
            "enemies",
            1,
            fixture.Origin + new Vector2I(-1, 0)
        );
        fixture.AttachPhoenixProtection(nestedFatalEnemy);
        fixture.AddUnit(oldOriginEnemy, isEnemy: true);
        fixture.AddUnit(landingAreaEnemy, isEnemy: true);
        fixture.AddUnit(nestedFatalEnemy, isEnemy: true);
        int oldOriginCanonicalHp = oldOriginEnemy.GetCurrentHp();
        int landingAreaCanonicalHp = landingAreaEnemy.GetCurrentHp();
        int nestedCanonicalHp = nestedFatalEnemy.GetCurrentHp();
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(fixture.State, fixture.Wearer);
        BattleUnitState clone = detached.GetUnit(fixture.Wearer.unit_id);
        var preview = fixture.Service.PreviewFatalIntercept(new BattleFatalInterceptContext
        {
            TargetUnit = clone, BattleState = detached.State, HpBefore = 100, HpDamage = 120,
            ProjectedHp = -20, WorldStep = WorldStep, DamageTag = "fire", OriginalAnchor = fixture.Origin,
            IsDetachedPreview = true,
        });
        _test.True(preview.GuaranteedIntercept, "detached full-set rescue should be deterministic.");
        _test.Eq(preview.ContinuationBranches.Count, 1, "deterministic rescue should have one continuation.");
        if (preview.ContinuationBranches.Count > 0)
        {
            _test.True(preview.ContinuationBranches[0].TargetUnit.GetAnchorCoord() != fixture.Origin,
                "preview continuation should carry the safe relocation.");
            _test.Eq(preview.ContinuationBranches[0].TargetUnit.GetStatusEffect("test_rescue_success")?.stacks ?? 0,
                1, "fatal summary and continuation must not apply success stacks twice.");
        }
        _test.False(clone.HasStatusEffect("test_rescue_success"),
            "fatal summary must not apply success actions to the input preview state.");
        BattleEquipmentAbilityActionPreviewResult burst = preview.SuccessActionPreviews.SingleOrDefault(
            action => action?.ActionId == "origin_burst"
        );
        _test.True(burst != null, "fatal preview should expose the configured origin burst action.");
        _test.True(
            burst != null && !burst.Supported
                && burst.UnsupportedReason == "origin_burst_nested_fatal_preview_frontier_limit",
            "a nested fatal branch inside the origin burst must stay explicitly unsupported."
        );
        _test.True(
            burst != null && burst.DamagePreviews.Count >= 2,
            "origin burst preview should include old-origin targets even when one target opens a nested fatal frontier."
        );
        if (preview.ContinuationBranches.Count > 0)
        {
            BattleState continuation = preview.ContinuationBranches[0].BattleState;
            _test.True(
                continuation.GetUnit(oldOriginEnemy.unit_id).GetCurrentHp() < oldOriginCanonicalHp,
                "detached continuation should apply origin-burst damage around the pre-teleport origin."
            );
            _test.Eq(
                continuation.GetUnit(landingAreaEnemy.unit_id).GetCurrentHp(),
                landingAreaCanonicalHp,
                "detached continuation must not recenter the burst on the rescue landing."
            );
        }
        _test.Eq(fixture.Wearer.GetAnchorCoord(), fixture.Origin, "preview must not move canonical wearer.");
        _test.Eq(oldOriginEnemy.GetCurrentHp(), oldOriginCanonicalHp, "preview must not damage canonical old-origin targets.");
        _test.Eq(landingAreaEnemy.GetCurrentHp(), landingAreaCanonicalHp, "preview must not damage canonical landing-area targets.");
        _test.Eq(nestedFatalEnemy.GetCurrentHp(), nestedCanonicalHp, "nested preview must not mutate canonical fatal targets.");
        _test.Eq(fixture.RobeUsageCount(), 0, "preview must not consume canonical robe usage.");
        _test.Eq(fixture.ShoesUsageCount(), 0, "preview must not consume canonical shoes usage.");
        fixture.State.PutLayeredBarrierField("test_rescue_barrier", BuildOriginBarrier(fixture));
        BattleDetachedPreviewState blocked = BattleDetachedPreviewState.Create(fixture.State, fixture.Wearer);
        _test.False(BattleSafeRescueRelocationRules.TryFind(blocked.State, fixture.Runtime.GetGridService(),
            blocked.GetUnit(fixture.Wearer.unit_id), fixture.Origin, 3, out _),
            "detached preview must retain barrier geometry when selecting safe landings.");
    }

    private static BattleBarrierInstanceState BuildOriginBarrier(Fixture fixture)
    {
        var layer = new BattleBarrierLayerState
        {
            LayerId = "test_rescue_barrier_layer",
            DisplayName = "Rescue barrier",
            Order = 1,
            Broken = false,
        };
        layer.SetBlockedCategories(new[] { new StringName("magic") });
        var barrier = new BattleBarrierInstanceState
        {
            BarrierInstanceId = "test_rescue_barrier",
            ProfileId = "test_rescue_barrier",
            SourceUnitId = "other_barrier_owner",
            AnchorCoord = fixture.Origin,
            RadiusCells = 0,
            AreaPattern = "diamond",
            RemainingTu = 120,
        };
        barrier.SetLayers(new[] { layer });
        return barrier;
    }

    private static EquipmentAbilityBindingDefinition BuildPhoenixBinding(bool includeBurst, bool includeSuccessStatus) => new()
    {
        BindingId = PhoenixBindingId,
        TraitId = "trait.test.rescue.phoenix",
        FatalIntercepts = new[]
        {
            new EquipmentFatalInterceptDefinition
            {
                InterceptId = "phoenix",
                ResolutionOrder = 450,
                ProtectionPriority = 100,
                UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay,
                MaxAttemptsPerPeriod = 1,
                ConsumeOnAttempt = true,
                RecoveryKind = EquipmentFatalInterceptRecoveryKind.MaxHpPercent,
                RecoveryPercentBasisPoints = 2000,
                RecoveryMinimumHp = 1,
                UpgradeTraitId = FullSetTraitId,
                UpgradedRecoveryMinimumHp = 10,
                UpgradedSafeTeleportRadius = 3,
                OriginBurstSkillId = includeBurst ? BurstSkillId : new StringName(""),
                SuccessActions = includeSuccessStatus ? new[]
                {
                    new EquipmentAbilityActionDefinition
                    {
                        ActionId = "test_rescue_success", Kind = EquipmentAbilityActionKind.ApplyStatus,
                        PayloadDefinition = new ApplyStatusActionPayloadDefinition
                        {
                            TargetSelector = "source", StatusId = "test_rescue_success",
                            DurationTu = 120, StackDelta = 1, StackBehavior = "add", StackLimit = 3,
                        },
                    },
                } : Array.Empty<EquipmentAbilityActionDefinition>(),
            },
        },
    };

    private static EquipmentAbilityBindingDefinition BuildShoesBinding() => new()
    {
        BindingId = ShoesBindingId,
        TraitId = "trait.test.rescue.shoes",
        Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
        {
            new EquipmentRescueRelocationDefinition
            {
                RelocationId = "fire_rescue",
                DamageTag = "fire",
                Radius = 6,
                UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay,
                MaxUsesPerPeriod = 1,
                UsageKey = ShoesUsageKey,
            },
        }),
    };

    private static SkillDefinition BuildBurstSkill()
    {
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            diceCount: 3,
            diceSides: 6,
            damageTag: "fire",
            saveDc: 16,
            saveDcMode: "static",
            saveAbility: "agility",
            saveTag: "magic",
            savePartialOnSuccess: true
        );
        return TestSkillDefinitionProjection.BuildSkill(
            BurstSkillId,
            displayName: "Test origin burst",
            tags: new[] { new StringName("spell"), new StringName("fire") },
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                BurstSkillId,
                effects: new[] { effect },
                targetMode: "ground",
                targetTeamFilter: "enemy",
                rangeValue: 0,
                areaPattern: "diamond",
                areaValue: 3
            )
        );
    }

    private sealed class Fixture : IDisposable
    {
        private Fixture(
            BattleRuntimeModule runtime,
            BattleState state,
            BattleUnitState wearer,
            Vector2I origin
        )
        {
            Runtime = runtime;
            State = state;
            Wearer = wearer;
            Origin = origin;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal BattleState State { get; }
        internal BattleUnitState Wearer { get; }
        internal Vector2I Origin { get; }
        internal BattleEquipmentAbilityRuntimeService Service =>
            Runtime.GetEquipmentAbilityRuntimeService();

        internal static Fixture Create(
            int maxHp,
            bool includePhoenix = true,
            bool includeShoes = false,
            bool includeBurst = false,
            bool fullSet = false,
            Vector2I? mapSize = null,
            Vector2I? origin = null,
            bool largeFootprint = false,
            bool includeSuccessStatus = false
        )
        {
            EquipmentAbilityBindingDefinition phoenix = BuildPhoenixBinding(includeBurst, includeSuccessStatus);
            EquipmentAbilityBindingDefinition shoes = BuildShoesBinding();
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>();
            if (includePhoenix) bindings[PhoenixBindingId] = phoenix;
            if (includeShoes) bindings[ShoesBindingId] = shoes;
            var skills = new Dictionary<StringName, SkillDefinition>();
            if (includeBurst) skills[BurstSkillId] = BuildBurstSkill();
            var runtime = new BattleRuntimeModule();
            runtime.setup(skill_definitions: skills, equipment_ability_bindings: bindings);

            Vector2I resolvedSize = mapSize ?? new Vector2I(9, 9);
            Vector2I resolvedOrigin = origin ?? new Vector2I(4, 4);
            BattleState state = BuildState(resolvedSize);
            runtime.SetupStateForTests(state);
            BattleUnitState wearer = Unit("rescue_wearer", "heroes", maxHp, resolvedOrigin);
            if (largeFootprint)
                wearer.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            EquipmentInstanceState robeInstance = null;
            EquipmentInstanceState shoesInstance = null;
            var sourceStates = new List<BattleEquipmentAbilitySourceState>();
            var equipment = new EquipmentState();
            if (includePhoenix)
            {
                robeInstance = EquipmentInstanceState.CreateInstance("item.test.rescue.robe", "instance.test.rescue.robe");
                equipment.SetEquippedEntry("body", "item.test.rescue.robe", new GStringNameArray { "body" }, robeInstance);
                sourceStates.Add(Source("item.test.rescue.robe", "instance.test.rescue.robe", PhoenixBindingId));
            }
            if (includeShoes)
            {
                shoesInstance = EquipmentInstanceState.CreateInstance("item.test.rescue.shoes", "instance.test.rescue.shoes");
                equipment.SetEquippedEntry("feet", "item.test.rescue.shoes", new GStringNameArray { "feet" }, shoesInstance);
                sourceStates.Add(Source("item.test.rescue.shoes", "instance.test.rescue.shoes", ShoesBindingId));
            }
            wearer.SetEquipmentView(equipment);
            wearer.ReplaceEquipmentAbilityProjectionTyped(sourceStates, temporalProgressModifiers: null);
            if (fullSet)
                ApplyTrait(wearer);
            state.SetUnit(wearer);
            state.ally_unit_ids.Add(wearer.unit_id);
            runtime.GetGridService().PlaceUnit(state, wearer, resolvedOrigin, true);
            return new Fixture(runtime, state, wearer, resolvedOrigin);
        }

        internal BattleFatalInterceptResult ResolveFatal(
            StringName damageTag,
            DeathResolutionContext? deathContext = null
        ) => Service.ResolveFatalIntercept(new BattleFatalInterceptContext
        {
            SourceUnit = null,
            TargetUnit = Wearer,
            BattleState = State,
            DeathContext = deathContext ?? BattleDeathResolutionRules.NormalFatalContext(),
            HpBefore = Math.Max(Wearer.GetCurrentHp(), 1),
            HpDamage = Math.Max(Wearer.GetCurrentHp(), 1) + 1,
            ProjectedHp = -1,
            WorldStep = WorldStep,
            DamageTag = damageTag,
            OriginalAnchor = Origin,
        });

        internal bool ResolveShoes(StringName damageTag) =>
            Service.ResolvePostProtectionRelocations(new BattleFatalInterceptContext
            {
                TargetUnit = Wearer,
                BattleState = State,
                WorldStep = WorldStep,
                DamageTag = damageTag,
                OriginalAnchor = Origin,
            });

        internal void ApplyFullSetTrait() => ApplyTrait(Wearer);

        internal void ApplyRelentlessEnduranceTrait()
        {
            StringName relentless = TraitContentRules.ToStringName(
                TraitEffectKind.RelentlessEndurance
            );
            Wearer.ReplaceEffectiveTraitsTyped(
                TraitTestData.EffectiveTraits(
                    TraitTestData.EffectiveTrait(
                        relentless,
                        relentless,
                        TraitTriggerContentRules.ToStringName(
                            TraitTriggerKind.OnFatalDamage
                        ),
                        "per_battle",
                        "battle_start",
                        effectType: relentless
                    )
                )
            );
        }

        internal AttackEffectResolutionResult DamageWearer(int amount, StringName damageTag)
        {
            BattleUnitState attacker = Unit(
                "rescue_damage_source",
                "enemies",
                100,
                Origin + new Vector2I(1, 0)
            );
            AddUnit(attacker, isEnemy: true);
            CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
                "damage",
                power: amount,
                damageTag: damageTag
            );
            return Runtime.GetDamageResolver().ResolveEffects(
                attacker,
                Wearer,
                new[] { effect },
                DamageResolutionContext
                    .Create(
                        criticalHit: false,
                        attackSuccess: true,
                        secondaryHitSuccess: false,
                        skillId: "test_rescue_other_protection"
                    )
                    .WithBattleState(State)
            );
        }

        internal void AttachPhoenixProtection(BattleUnitState unit)
        {
            StringName instanceId = $"instance.test.rescue.preview.{unit.unit_id}";
            var equipment = new EquipmentState();
            equipment.SetEquippedEntry(
                "body",
                "item.test.rescue.robe",
                new GStringNameArray { "body" },
                EquipmentInstanceState.CreateInstance("item.test.rescue.robe", instanceId)
            );
            unit.SetEquipmentView(equipment);
            unit.ReplaceEquipmentAbilityProjectionTyped(
                new[] { Source("item.test.rescue.robe", instanceId, PhoenixBindingId) },
                temporalProgressModifiers: null
            );
        }

        internal int RobeUsageCount() => UsageCount(
            Wearer.GetEquipmentView()?.GetEquippedInstance("body"),
            $"fatal_intercept:{PhoenixBindingId}:phoenix"
        );

        internal int ShoesUsageCount() => UsageCount(
            Wearer.GetEquipmentView()?.GetEquippedInstance("feet"),
            ShoesUsageKey
        );

        internal void SetImpassable(Vector2I coord) =>
            SetTerrain(coord, BattleTerrainKind.DeepWater);

        internal void SetTerrain(Vector2I coord, BattleTerrainKind terrain)
        {
            bool changed = Runtime.GetGridService().SetBaseTerrain(
                State,
                coord,
                BattleTerrainRules.ToStringName(terrain)
            );
            if (!changed)
                throw new InvalidOperationException($"Unable to set rescue fixture terrain at {coord}.");
        }

        internal void AddUnit(BattleUnitState unit, bool isEnemy)
        {
            State.SetUnit(unit);
            if (isEnemy) State.enemy_unit_ids.Add(unit.unit_id);
            else State.ally_unit_ids.Add(unit.unit_id);
            Runtime.GetGridService().PlaceUnit(State, unit, unit.GetAnchorCoord(), true);
        }

        internal static BattleUnitState Unit(
            StringName id,
            StringName faction,
            int maxHp,
            Vector2I coord
        )
        {
            BattleUnitState unit = new BattleUnitState
            {
                unit_id = id,
                display_name = id.ToString(),
                faction_id = faction,
            }.WithCombatResourcesForTest(hp: Math.Max(maxHp, 1), isAlive: true);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, Math.Max(maxHp, 1));
            unit.SetAnchorCoord(coord);
            return unit;
        }

        internal static void SetMeleeWeapon(BattleUnitState unit)
        {
            unit.RestoreWeaponProjectionForMutationSnapshotExact(
                BattleUnitWeaponProjectionSnapshot.Present(
                    new BattleWeaponProjectionValues(
                        "equipped",
                        "item.test.rescue.melee",
                        "profile.test.rescue.melee",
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
        }

        private static BattleState BuildState(Vector2I size)
        {
            var state = new BattleState
            {
                battle_id = "equipment_rescue_test",
                map_size = size,
                timeline = new BattleTimelineState(),
            };
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = WorldStep }
                )
            );
            for (int y = 0; y < size.Y; y++)
            for (int x = 0; x < size.X; x++)
            {
                var cell = new BattleCellState
                {
                    coord = new Vector2I(x, y),
                    base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.Land),
                    passable = true,
                };
                cell.RecalculateRuntimeValues();
                state.SetCell(cell.coord, cell);
            }
            state.RebuildCellColumns();
            return state;
        }

        private static BattleEquipmentAbilitySourceState Source(
            StringName itemId,
            StringName instanceId,
            StringName bindingId
        ) => new()
        {
            EffectiveInstanceKey = $"projected:{instanceId}",
            EquipmentDefId = itemId,
            SourceEquipmentInstanceId = instanceId,
            SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
            AbilityIds = new List<StringName> { bindingId },
        };

        private static void ApplyTrait(BattleUnitState unit)
        {
            unit.ReplaceEffectiveTraitsTyped(
                TraitTestData.EffectiveTraits(
                    TraitTestData.EffectiveTrait(
                        FullSetTraitId,
                        FullSetTraitId,
                        "",
                        "",
                        ""
                    )
                )
            );
        }

        private static int UsageCount(EquipmentInstanceState instance, StringName key)
        {
            if (instance == null) return 0;
            return EquipmentAbilityUsageRuntime.GetUsedCount(
                instance,
                key,
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
                    EquipmentAbilityUsagePeriodKind.PerWorldDay,
                    WorldStep
                )
            );
        }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, State);
        }
    }
}
