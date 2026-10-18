using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_command_start_equipment_damage_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestSnapshotAndRootAllowance();
            TestDamageExecutionAndDetachedPreview();
            TestAttackBonusRemainsForEveryCheck();
            TestOriginalTypeFactsAndPackageSurvival();
            TestSavingThrowStatusPreviewDoesNotRoll();
            TestWholeCommandPreviewSharesFirstTargetAllowance();
            TestLethalLaterAppendDiscardsEarlierFacts();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Command-start equipment damage regression"));
    }

    private void TestSnapshotAndRootAllowance()
    {
        using var f = new Fixture();
        Poison(f.Target);
        var root = new BattleRootDamageCommandState(f.State);
        f.Target.EraseStatusEffect("poisoned");
        _test.True(root.TargetHadStatus(f.Target.unit_id, "poisoned"), "Removing a status mid-command does not erase the start snapshot.");
        Poison(f.Other);
        _test.False(root.TargetHadStatus(f.Other.unit_id, "poisoned"), "A newly poisoned second target cannot acquire the conditional group in this command.");
        _test.True(root.TryConsumeReaction("instance", "binding", "injection"), "The first eligible target reserves the command reaction.");
        _test.False(root.TryConsumeReaction("instance", "binding", "injection"), "A save success still cannot grant a second target an attempt.");
        BattleRootDamageCommandState clone = root.Clone();
        _test.True(clone.TargetHadStatus(f.Target.unit_id, "poisoned"), "Detached branches retain start statuses.");
        _test.True(clone.IsReactionConsumed("instance", "binding", "injection"), "Detached branches retain consumed command reactions.");
        _test.True(clone.TryReserve(f.Other.unit_id, "base"), "A detached branch owns independent target allowance.");
        _test.True(root.TryReserve(f.Other.unit_id, "base"), "Reserving the clone does not mutate the source command.");
    }

    private void TestDamageExecutionAndDetachedPreview()
    {
        using var f = new Fixture();
        var root = new BattleRootDamageCommandState(f.State);
        var context = Context(f, root);
        CombatEffectDefinition damage = Damage(1);
        AttackEffectResolutionResult first = f.Resolver.ResolveEffects(f.Source, f.Target, new[] { damage }, context);
        _test.Eq(first.Damage, 5, "An initially clean target receives base 1D6 once (average 4) plus primary 1.");
        Poison(f.Target);
        AttackEffectResolutionResult second = f.Resolver.ResolveEffects(f.Source, f.Target, new[] { damage }, context);
        _test.Eq(second.Damage, 1, "The same command's second hit neither repeats base poison nor acquires conditional poison.");
        AttackEffectResolutionResult other = f.Resolver.ResolveEffects(f.Source, f.Other, new[] { damage }, context);
        _test.Eq(other.Damage, 5, "A second target has its own base allowance.");
        var nextRoot = new BattleRootDamageCommandState(f.State);
        var nextContext = Context(f, nextRoot);
        int before = f.Target.GetCurrentHp();
        BattleDamagePreviewResult preview = f.Resolver.PreviewDamageEffectTyped(f.Source, f.Target, damage,
            nextContext, BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected);
        _test.Eq(preview.Damage, 12, "A new command against starting poison previews 1+1D6+2D6.");
        _test.Eq(f.Target.GetCurrentHp(), before, "Preview cannot mutate target HP.");
        AttackEffectResolutionResult executed = f.Resolver.ResolveEffects(f.Source, f.Target, new[] { damage }, nextContext);
        _test.Eq(executed.Damage, preview.Damage, "Preview does not consume the live root allowance.");
        var equipmentAction = new BattleAttackActionContext(new BattleAttackActionId(4), 4,
            BattleEffectOrigin.EquipmentAbility(), BattleAttackDeliveryKind.MeleeWeapon, new BattleRootDamageCommandState(f.State));
        AttackEffectResolutionResult excluded = f.Resolver.ResolveEffects(f.Source, f.Target, new[] { damage },
            Context(f, equipmentAction.RootDamageState).WithAttackAction(equipmentAction));
        _test.Eq(excluded.Damage, 1, "Equipment generated attacks cannot borrow active-command append dice.");
    }

    private void TestOriginalTypeFactsAndPackageSurvival()
    {
        using var f = new Fixture();
        var sink = new RecordingSink();
        f.Resolver.SetEquipmentAbilityPorts(null, sink);
        var context = Context(f, new BattleRootDamageCommandState(f.State));
        AttackEffectResolutionResult poison = f.Resolver.ResolveEffects(f.Source, f.Target,
            new[] { Damage(9, "poison") }, context);
        _test.Eq(poison.DamageEvents.Single().OriginalTypeHpDamage, 9, "Original poison HP is measured after canonical application.");
        _test.Eq(sink.Facts.Single().OriginalTypeHpDamage, 9, "Command fact reports actual poison HP rather than a mixed total.");
        _test.True(sink.Facts.Single().PacketCompleted, "Qualified command facts publish after the parent package completes.");
        sink.Facts.Clear();
        f.Target.SetCurrentHp(1);
        f.Resolver.ResolveEffects(f.Source, f.Target, new[] { Damage(9, "poison") }, context);
        _test.Eq(sink.Facts.Count, 0, "A lethal poison segment never grants a surviving-target reaction.");
    }

    private void TestAttackBonusRemainsForEveryCheck()
    {
        using var f = new Fixture();
        Poison(f.Target);
        var context = Context(f, new BattleRootDamageCommandState(f.State));
        var check = new BattleAttackCheckPolicyContext
        {
            battle_state = f.State, attacker = f.Source, target = f.Target,
            delivery_kind = BattleAttackDeliveryKind.MeleeWeapon, attack_action = context.AttackAction,
        };
        int Bonus() => f.Runtime.GetEquipmentAbilityRuntimeService().AttackCheckQuery
            .CollectAttackRollModifierCandidates(check).Where(x => x.source_id == new StringName("test.command_poison"))
            .Sum(x => x.modifier_delta);
        _test.Eq(Bonus(), 2, "A starting-poison melee target grants +2 on the first check.");
        f.Resolver.ResolveEffects(f.Source, f.Target, new[] { Damage(1) }, context);
        f.Target.EraseStatusEffect("poisoned");
        _test.Eq(Bonus(), 2, "Consuming append dice and removing poison cannot remove +2 on later checks of the same root.");
        check.delivery_kind = BattleAttackDeliveryKind.RangedWeapon;
        _test.Eq(Bonus(), 0, "Ranged checks never receive the melee conditional attack bonus.");
    }

    private void TestSavingThrowStatusPreviewDoesNotRoll()
    {
        using var f = new Fixture();
        var resolver = new BattleEquipmentStatusActionResolver();
        resolver.Setup(f.Runtime, f.Runtime.GetEquipmentAbilityRuntimeService(), null, null);
        var binding = new EquipmentAbilityBindingDefinition { BindingId = "test.preview_status" };
        var action = new EquipmentAbilityActionDefinition { ActionId = "inject", Kind = EquipmentAbilityActionKind.ApplyStatus };
        var payload = new ApplyStatusActionPayloadDefinition
        {
            StatusId = "poisoned", TargetSelector = "target", DurationTu = 120, StackDelta = 1,
            SaveDc = 15, SaveDcMode = "static", SaveAbility = "constitution", SaveTag = "poison", ApplyOnSaveFailure = true,
        };
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(f.State);
        try
        {
            TrueRandomSeedService.ConfigureDeterministicForTests(553);
            long expectedNextSeed = TrueRandomSeedService.GenerateSeed();
            TrueRandomSeedService.ConfigureDeterministicForTests(553);
            BattleEquipmentAbilityActionPreviewResult preview = resolver.PreviewApplyStatusAction(null,
                binding, action, payload, detached.GetUnit(f.Source.unit_id), detached.GetUnit(f.Target.unit_id),
                detached.State, BattleSaveContext.Empty, 10000);
            _test.Eq(TrueRandomSeedService.GenerateSeed(), expectedNextSeed, "Saving-throw status preview consumes no RNG.");
            _test.True(preview.Conditional && preview.TriggerProbabilityBasisPoints > 0
                && preview.TriggerProbabilityBasisPoints < 10000, "A non-certain save failure is reported as a probability.");
            _test.False(detached.GetUnit(f.Target.unit_id).HasStatusEffect("poisoned"), "Conditional poison is not installed as guaranteed branch state.");
            _test.False(f.Target.HasStatusEffect("poisoned"), "Preview cannot change the live target.");
            _test.Eq(preview.StatusApplications.Single().ApplicationProbabilityBasisPoints,
                preview.TriggerProbabilityBasisPoints, "Typed status benefit exposes the same canonical probability.");
        }
        finally { TrueRandomSeedService.ClearDeterministicForTests(); resolver.DisposeRuntime(); }
    }

    private void TestWholeCommandPreviewSharesFirstTargetAllowance()
    {
        using var f = new Fixture(injection: true);
        var effect = Damage(1, "poison");
        var skill = TestSkillDefinitionProjection.BuildSkill("test_active_melee", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("test_active_melee", effects: new[] { effect, effect },
                targetSelectionMode: "multi_unit", maxTargetCount: 2,
                attackDeliveryKind: BattleSpellAttackDeliveryKind.MeleeWeapon));
        var ids = new StringName[] { f.Target.unit_id, f.Other.unit_id };
        BattleEquipmentDefenseCommandProjection Preview() => BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(
            f.State, f.Source, skill, new[] { effect, effect }, ids, f.Resolver, f.Runtime.GetGridService(), 1, true);
        var first = Preview();
        _test.Eq(first.Units[f.Target.unit_id].DirectHpDamage, 6, "Two effects share the first target base allowance and frozen initial clean status.");
        _test.Eq(first.Units[f.Other.unit_id].DirectHpDamage, 6, "A sibling target has its own base group, with the same root snapshot.");
        _test.Eq(first.Units[f.Target.unit_id].EquipmentHarmfulStatusProbabilityBasisPoints, 10000, "First eligible target receives the command status preview.");
        _test.Eq(first.Units[f.Other.unit_id].EquipmentHarmfulStatusProbabilityBasisPoints, 0, "Sibling target cannot consume a second root reaction.");
        var misses = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(f.State, f.Source, skill,
            new[] { effect, effect }, ids, f.Resolver, f.Runtime.GetGridService(), 1, true,
            hitProbabilities: new AttackPreviewData { HitRatePercent = 50, SuccessRatePercent = 50 });
        _test.Eq(misses.Units[f.Target.unit_id].EquipmentHarmfulStatusProbabilityBasisPoints, 5000,
            "First target status expectation includes the actual attack hit chance.");
        _test.Eq(misses.Units[f.Other.unit_id].EquipmentHarmfulStatusProbabilityBasisPoints, 2500,
            "Second target retains the opportunity in the first-target miss branch.");
        var again = Preview();
        _test.Eq(again.Units[f.Target.unit_id].EquipmentHarmfulStatusProbabilityBasisPoints, 10000, "A separate candidate query gets a fresh detached root.");
        _test.True(f.Target.GetStatusEffect("poisoned") == null && f.Other.GetStatusEffect("poisoned") == null,
            "Command preview status and quota remain detached from live targets.");
    }

    private void TestLethalLaterAppendDiscardsEarlierFacts()
    {
        using var f = new Fixture(injection: true);
        Poison(f.Target);
        var root = new BattleRootDamageCommandState(f.State);
        f.Target.EraseStatusEffect("poisoned");
        f.Target.SetCurrentHp(6);
        var preview = f.Resolver.PreviewDamageEffectTyped(f.Source, f.Target, Damage(1, "poison"),
            Context(f, root), BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected);
        _test.False(preview.EquipmentActionPreviews.Any(action => action.StatusApplications.Count > 0),
            "The compact preview also waits for lethal later appends before emitting a command status.");
        _test.Eq(f.Target.GetCurrentHp(), 6, "The compact lethal-package preview remains detached.");
        f.Resolver.ResolveEffects(f.Source, f.Target, new[] { Damage(1, "poison") }, Context(f, root));
        _test.False(f.Target.IsAlive(), "The later conditional poison append kills the target.");
        _test.False(root.IsReactionConsumed("", "test.command_poison", "injection"),
            "Earlier surviving segments cannot claim the quota before all appended packets complete.");
        f.Resolver.ResolveEffects(f.Source, f.Other, new[] { Damage(1, "poison") }, Context(f, root));
        _test.True(f.Other.GetStatusEffect("poisoned") != null, "The next surviving target receives the still-unused command status.");
    }

    private static DamageResolutionContext Context(Fixture f, BattleRootDamageCommandState root) =>
        DamageResolutionContext.ForSkill("test_active_melee").WithBattleState(f.State)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithDamageRollMode("average")
            .WithAttackAction(new BattleAttackActionContext(new BattleAttackActionId(1), 1,
                BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon, root));

    private static CombatEffectDefinition Damage(int amount, StringName tag = default) =>
        BattleRuntimeEffectDefinitions.Create(effectType: "damage", power: amount,
            damageTag: tag == null || tag == "" ? new StringName("physical_slash") : tag);

    private static void Poison(BattleUnitState target) => target.SetStatusEffect(
        new BattleStatusEffectState { status_id = "poisoned", stacks = 1, duration = 120 });

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Source = Unit("source", "player", new(1, 1));
        internal readonly BattleUnitState Target = Unit("target", "enemy", new(2, 1));
        internal readonly BattleUnitState Other = Unit("other", "enemy", new(1, 2));
        internal BattleDamageResolver Resolver => Runtime.GetDamageResolver();

        internal Fixture(bool injection = false)
        {
            Runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            { ["test.command_poison"] = Binding(injection) });
            Source.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "test:poison", EquipmentDefId = "test_poison",
                SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
                AbilityIds = new List<StringName> { "test.command_poison" },
            } }, Array.Empty<BattleTemporalProgressModifierState>());
            State = BattleTestFixture.BuildFlatState("command_poison", new Vector2I(5, 5));
            BattleTestFixture.InstallUnits(State, new[] { Source }, new[] { Target, Other });
            Runtime.SetupStateForTests(State);
        }

        private static EquipmentAbilityBindingDefinition Binding(bool injection) => new()
        {
            BindingId = "test.command_poison",
            Reactions = new[] { new EquipmentAbilityReactionDefinition
            {
                ReactionId = "append", Trigger = EquipmentAbilityTriggerKind.OnDamageRoll,
                Timing = EquipmentAbilityTimingKind.BeforeDamage,
                Actions = new[] { Append("base", 1, ""), Append("conditional", 2, "poisoned") },
            }, new EquipmentAbilityReactionDefinition
            {
                ReactionId = "accuracy", Trigger = EquipmentAbilityTriggerKind.OnHit,
                Timing = EquipmentAbilityTimingKind.BeforeHit,
                Actions = new[] { new EquipmentAbilityActionDefinition
                {
                    ActionId = "start_poison_accuracy", Kind = EquipmentAbilityActionKind.AttackRollBonus,
                    PayloadDefinition = new AttackRollBonusActionPayloadDefinition
                    {
                        TargetSelector = "target", Bonus = 2, MeleeOnly = true,
                        RequireActiveCommand = true, RequiredTargetStatusAtCommandStart = "poisoned",
                    },
                } },
            }, new EquipmentAbilityReactionDefinition
            {
                ReactionId = "injection", Trigger = EquipmentAbilityTriggerKind.OnQualifiedCommandDamage,
                Timing = EquipmentAbilityTimingKind.AfterDamage, OnceScope = "root_command",
                Actions = injection ? new[] { new EquipmentAbilityActionDefinition
                {
                    ActionId = "poison", Kind = EquipmentAbilityActionKind.ApplyStatus,
                    PayloadDefinition = new ApplyStatusActionPayloadDefinition
                    {
                        TargetSelector = "attack_target", StatusId = "poisoned", DurationTu = 120,
                        StackDelta = 1, StackLimit = 1, StackBehavior = "refresh",
                    },
                } } : Array.Empty<EquipmentAbilityActionDefinition>(),
            } },
        };
        private static EquipmentAbilityActionDefinition Append(string group, int count, StringName status) => new()
        {
            ActionId = group, Kind = EquipmentAbilityActionKind.AddDamageDice,
            PayloadDefinition = new AddDamageDiceActionPayloadDefinition
            {
                TargetSelector = "target", DamageType = "poison", DamageSourceGroup = "test_set",
                Dice = new DiceExpressionDefinition { Terms = new[] { new DiceExpressionTermDefinition { DiceCount = count, DiceSides = 6 } } },
                RequireWeaponDamage = false, RequireActiveCommand = true, MeleeOnly = true,
                OncePerCommandTarget = true, ReplacementGroupId = group,
                RequiredTargetStatusAtCommandStart = status,
            },
        };
        private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord)
        {
            var unit = new BattleUnitState { unit_id = id, display_name = id.ToString(), faction_id = faction };
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
            unit.SetCombatResources(1000, 0, 0, 0, 2, 2);
            unit.SetAnchorCoord(coord); unit.SetUnarmedWeaponProjectionTyped();
            unit.SetEquipmentView(new EquipmentState());
            return unit;
        }
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }

    private sealed class RecordingSink : IBattleEquipmentCombatReactionSink
    {
        internal readonly List<BattleEquipmentAbilityDamageAppliedContext> Facts = new();
        public bool ResolveQualifiedCommandDamage(BattleEquipmentAbilityDamageAppliedContext context) { Facts.Add(context); return true; }
        public bool ResolveAttackCheck(BattleEquipmentAbilityAttackCheckContext context) => false;
        public BattleEquipmentAbilityAfterHitResult ResolveAfterHit(BattleEquipmentAbilityAfterHitContext context) => null;
        public BattleEquipmentAbilityAfterHitResult ResolveHitReceived(BattleEquipmentAbilityAfterHitContext context) => null;
        public bool ResolveDamageApplied(BattleEquipmentAbilityDamageAppliedContext context) => false;
        public IReadOnlyList<StringName> RefreshEquipmentProjectionAfterDurabilityDestruction(BattleUnitState target, BattleEventBatch batch = null) => Array.Empty<StringName>();
    }
}
