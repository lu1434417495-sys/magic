using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_attack_attempt_retaliation_regression : LifecycleTestSceneTree
{
    private static readonly StringName BindingId = "binding.test.attack_attempt_retaliation";
    private static readonly StringName ReactionId = "reaction.test.attack_attempt_retaliation";
    private static readonly StringName TestSkillId = "skill.test.attack_attempt_retaliation";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDtoProjectionAndValidation();
            TestMissQualifiesAndFailedChanceConsumesCooldown();
            TestRootCompletionHookExecutesAfterMiss();
            TestRootDeduplicatesSegmentsAndExecutesSavedDamage();
            TestOnlyOrdinaryEnemyWeaponAttemptsQualify();
            TestPreviewIsReadOnly();
            TestRetaliationLedgerClonesExactly();
        }
        catch (Exception exception)
        {
            _test.Fail($"Equipment attack-attempt retaliation regression crashed: {exception}");
        }
        RequestTestExit(_test.Finish("Equipment attack-attempt retaliation regression"));
    }

    private void TestDtoProjectionAndValidation()
    {
        var dto = new EquipmentAbilityBindingJsonDto
        {
            BindingId = BindingId.ToString(),
            TraitId = "trait.test.attack_attempt_retaliation",
            OverrideMode = "add",
            AllowedSourceKinds = new[] { "equipment_fixed" },
            RequiredTraitCategories = Array.Empty<string>(),
            RequiredEffectiveTraitIds = Array.Empty<string>(),
            RequiredItemTags = Array.Empty<string>(),
            SupportedEquipmentTypeIds = Array.Empty<string>(),
            ActivationStatusId = "",
            StateSchemas = Array.Empty<EquipmentAbilityStateSchemaJsonDto>(),
            Reactions = Array.Empty<EquipmentAbilityReactionJsonDto>(),
            FatalIntercepts = Array.Empty<EquipmentFatalInterceptJsonDto>(),
            AttackAttemptRetaliations = new[]
            {
                new EquipmentAttackAttemptRetaliationJsonDto
                {
                    ReactionId = ReactionId.ToString(),
                    Priority = 100,
                    Radius = 6,
                    TargetTeamFilter = "enemy",
                    ChanceBasisPoints = 2500,
                    TargetCooldownTu = 60,
                    SaveDcMode = "caster_spell",
                    SaveDcSourceAbility = "intelligence",
                    SaveAbility = "willpower",
                    SaveTag = "willpower",
                    DamageDiceCount = 2,
                    DamageDiceSides = 10,
                    DamageTag = "psychic",
                    HalfDamageOnSaveSuccess = true,
                },
            },
        };
        var diagnostics = new List<ContentJsonDiagnostic>();
        EquipmentAbilityBindingImportModel import = EquipmentAbilityImportGraphMapper.FromDto(
            dto,
            new JsonContentEntryContext("equipment_abilities", BindingId, "fixture.json", "/bindings/0"),
            "/bindings/0",
            diagnostics
        );
        _test.Eq(diagnostics.Count, 0, "attack-attempt retaliation DTO mapping should be diagnostic-free.");
        EquipmentAbilityBindingDefinition projected = EquipmentAbilityDefinitionProjection.ProjectBinding(import);
        EquipmentAttackAttemptRetaliationDefinition profile = projected.GetProfiles<EquipmentAttackAttemptRetaliationDefinition>().Single();
        _test.Eq(profile.ChanceBasisPoints, 2500, "projection should retain the authored 25% chance.");
        _test.Eq(profile.TargetCooldownTu, 60, "projection should retain the per-attacker cooldown.");
        _test.True(profile.HalfDamageOnSaveSuccess, "projection should retain successful-save half damage.");

        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult accepted = registry.Rebuild(
            new[] { Pack(import) },
            ValidationContext()
        );
        _test.True(accepted.Success, $"valid attack-attempt retaliation should register: {string.Join(" | ", accepted.Errors)}");

        EquipmentAbilityBindingImportModel invalid = ImportProfile(chanceBasisPoints: 0);
        EquipmentAbilityRegistryBuildResult rejected = registry.Rebuild(
            new[] { Pack(invalid, "pack.test.attack_attempt_retaliation.invalid") },
            ValidationContext()
        );
        _test.False(rejected.Success, "zero trigger chance should fail strict validation.");
        _test.True(rejected.Errors.Any(error => error.Contains("EQA_ATTACK_ATTEMPT_RETALIATION_INVALID")),
            "invalid trigger chance should report the typed retaliation rule.");
    }

    private void TestMissQualifiesAndFailedChanceConsumesCooldown()
    {
        using var fixture = new Fixture();
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 10_000, 1 });
        using var firstBatch = new BattleEventBatch();
        fixture.Resolve(fixture.Root(attackSucceeded: false), firstBatch);
        _test.Eq(fixture.Attacker.GetCurrentHp(), 100, "failed 25% roll should not deal damage.");
        _test.Eq(fixture.NextEligibleTu(), 60, "qualified miss should start cooldown before the chance roll.");

        using var blockedBatch = new BattleEventBatch();
        fixture.Resolve(fixture.Root(attackSucceeded: false), blockedBatch);
        _test.Eq(fixture.Attacker.GetCurrentHp(), 100, "same attacker should not roll again during 60 TU cooldown.");

        fixture.State.timeline.current_tu = 60;
        using var readyBatch = new BattleEventBatch();
        fixture.Resolve(fixture.Root(attackSucceeded: false), readyBatch);
        _test.True(fixture.Attacker.GetCurrentHp() < 100, "cooldown expiry should allow a miss-triggered retaliation to deal damage.");
        _test.Eq(fixture.NextEligibleTu(), 120, "successful chance roll should refresh the same attacker cooldown.");
    }

    private void TestRootDeduplicatesSegmentsAndExecutesSavedDamage()
    {
        using var fixture = new Fixture();
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 1, 1 });
        BattleRootDamageCommandState root = fixture.Root(attackSucceeded: false);
        fixture.AddFact(root, attackSucceeded: true);
        using var batch = new BattleEventBatch();
        fixture.Resolve(root, batch);
        _test.Eq(batch.log_lines.Count(line => line.Contains("回应了")), 1,
            "multiple attack segments in one root should produce at most one retaliation roll.");
        _test.True(fixture.Attacker.GetCurrentHp() < 100,
            "the selected retaliation should execute canonical saved psychic damage.");
    }

    private void TestRootCompletionHookExecutesAfterMiss()
    {
        using var fixture = new Fixture();
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 1 });
        fixture.ResolveMissThroughRootHook();
        _test.True(fixture.Attacker.GetCurrentHp() < 100,
            "the composed root-completion hook should retaliate after a missed ordinary weapon attack.");
        _test.Eq(fixture.NextEligibleTu(), 60,
            "the composed root-completion hook should claim the per-attacker cooldown.");
    }

    private void TestOnlyOrdinaryEnemyWeaponAttemptsQualify()
    {
        using (var nonWeapon = new Fixture())
        {
            nonWeapon.Service.ConfigureRollGateValuesForTests(new[] { 1 });
            using var batch = new BattleEventBatch();
            nonWeapon.Resolve(nonWeapon.Root(false, BattleAttackDeliveryKind.NonWeapon), batch);
            _test.Eq(nonWeapon.Attacker.GetCurrentHp(), 100, "non-weapon attack checks must not retaliate.");
            _test.Eq(nonWeapon.CooldownCount(), 0, "ineligible non-weapon checks must not claim cooldown.");
        }
        using (var generated = new Fixture())
        {
            generated.Service.ConfigureRollGateValuesForTests(new[] { 1 });
            using var batch = new BattleEventBatch();
            generated.Resolve(generated.Root(false, origin: BattleEffectOrigin.EquipmentDirectReaction()), batch);
            _test.Eq(generated.Attacker.GetCurrentHp(), 100, "equipment-generated attacks must not recurse.");
            _test.Eq(generated.CooldownCount(), 0, "recursive equipment attempts must not claim cooldown.");
        }
        using (var ally = new Fixture(attackerFaction: "ally"))
        {
            ally.Service.ConfigureRollGateValuesForTests(new[] { 1 });
            using var batch = new BattleEventBatch();
            ally.Resolve(ally.Root(false), batch);
            _test.Eq(ally.CooldownCount(), 0, "same-faction weapon attempts must not qualify.");
        }
        using (var distant = new Fixture(attackerCoord: new Vector2I(9, 2)))
        {
            distant.Service.ConfigureRollGateValuesForTests(new[] { 1 });
            using var batch = new BattleEventBatch();
            distant.Resolve(distant.Root(false), batch);
            _test.Eq(distant.CooldownCount(), 0, "attackers beyond the authored radius must not qualify.");
        }
    }

    private void TestPreviewIsReadOnly()
    {
        using var fixture = new Fixture();
        int hpBefore = fixture.Attacker.GetCurrentHp();
        IReadOnlyList<BattleEquipmentAttackAttemptRetaliationPreview> previews =
            fixture.Service.PreviewAttackAttemptRetaliations(fixture.Root(attackSucceeded: false));
        _test.Eq(previews.Count, 1, "qualified attack attempt should expose one retaliation preview.");
        _test.Eq(previews[0].TriggerChanceBasisPoints, 2500, "preview should expose the 25% trigger chance.");
        _test.Eq(previews[0].DamageOnSaveFailure, 11, "2D10 average failure damage should be 11.");
        _test.Eq(previews[0].DamageOnSaveSuccess, 5, "successful save preview should use integer half damage.");
        _test.Eq(fixture.Attacker.GetCurrentHp(), hpBefore, "preview must not mutate HP.");
        _test.Eq(fixture.CooldownCount(), 0, "preview must not claim per-attacker cooldown.");
    }

    private void TestRetaliationLedgerClonesExactly()
    {
        using var fixture = new Fixture();
        fixture.Service.ConfigureRollGateValuesForTests(new[] { 10_000 });
        using var batch = new BattleEventBatch();
        fixture.Resolve(fixture.Root(false), batch);
        BattleDetachedPreviewState detached = BattleDetachedPreviewState.Create(fixture.State);
        _test.Eq(
            Snapshot(detached.State.EquipmentRetaliationState),
            Snapshot(fixture.State.EquipmentRetaliationState),
            "detached preview clone should preserve the typed per-attacker cooldown ledger exactly."
        );
    }

    private static EquipmentAbilityContentPackImportModel Pack(
        EquipmentAbilityBindingImportModel binding,
        string packId = "pack.test.attack_attempt_retaliation"
    ) => new()
    {
        pack_id = packId,
        schema_version = 1,
        load_order = 10,
        bindings = new[] { binding },
    };

    private static EquipmentAbilityBindingImportModel ImportProfile(int chanceBasisPoints = 2500) => new()
    {
        binding_id = BindingId.ToString(),
        trait_id = "trait.test.attack_attempt_retaliation",
        override_mode = "add",
        allowed_source_kinds = new[] { "equipment_fixed" },
        attack_attempt_retaliations = new[]
        {
            new EquipmentAttackAttemptRetaliationImportModel
            {
                reaction_id = ReactionId.ToString(),
                priority = 100,
                radius = 6,
                target_team_filter = "enemy",
                chance_basis_points = chanceBasisPoints,
                target_cooldown_tu = 60,
                save_dc_mode = "caster_spell",
                save_dc_source_ability = "intelligence",
                save_ability = "willpower",
                save_tag = "willpower",
                damage_dice_count = 2,
                damage_dice_sides = 10,
                damage_tag = "psychic",
                half_damage_on_save_success = true,
            },
        },
    };

    private static EquipmentAbilityContentValidationContext ValidationContext() => new()
    {
        KnownTraitIds = new HashSet<StringName> { "trait.test.attack_attempt_retaliation" },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
        KnownStatusIds = new HashSet<StringName>(),
    };

    private static string Snapshot(BattleEquipmentRetaliationState state) =>
        string.Join("|", state.ToPlainSnapshot().Select(pair => $"{pair.Key}={pair.Value}"));

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime;
        internal readonly BattleEquipmentAbilityRuntimeService Service;
        internal readonly BattleState State;
        internal readonly BattleUnitState Wearer;
        internal readonly BattleUnitState Attacker;

        internal Fixture(
            string attackerFaction = "enemy",
            Vector2I? attackerCoord = null
        )
        {
            Runtime = new BattleRuntimeModule();
            Runtime.setup(equipment_ability_bindings:
                new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                {
                    [BindingId] = new EquipmentAbilityBindingDefinition
                    {
                        BindingId = BindingId,
                        Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { Definition() }),
                    },
                });
            Service = Runtime.GetEquipmentAbilityRuntimeService();
            Wearer = BattleTestFixture.BuildUnit("attack_attempt_wearer", "ally", new Vector2I(2, 2), currentHp: 100);
            Attacker = BattleTestFixture.BuildUnit("attack_attempt_attacker",
                new StringName(attackerFaction),
                attackerCoord ?? new Vector2I(3, 2), currentHp: 100);
            Attacker.SetUnarmedWeaponProjectionTyped(
                "physical_slash",
                new WeaponDice { dice_count = 1, dice_sides = 4 },
                attackRange: 1
            );
            Wearer.attribute_snapshot.SetValue(AttributeService.INTELLIGENCE_MODIFIER, 10);
            Wearer.attribute_snapshot.SetValue(AttributeService.SPELL_PROFICIENCY_BONUS, 5);
            Attacker.attribute_snapshot.SetValue(AttributeService.WILLPOWER_MODIFIER, -10);
            Wearer.ReplaceEquipmentAbilityProjectionTyped(new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "projected:attack_attempt_cloak",
                    EquipmentDefId = "item.test.attack_attempt_cloak",
                    SourceEquipmentInstanceId = "instance:attack_attempt_cloak",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = new List<StringName> { BindingId },
                },
            }, null);
            State = BattleTestFixture.BuildFlatState("attack_attempt_retaliation", new Vector2I(12, 8));
            BattleTestFixture.InstallUnits(State, new[] { Wearer }, new[] { Attacker });
            Runtime.SetupStateForTests(State);
        }

        internal BattleRootDamageCommandState Root(
            bool attackSucceeded,
            BattleAttackDeliveryKind delivery = BattleAttackDeliveryKind.MeleeWeapon,
            BattleEffectOrigin origin = null
        )
        {
            var root = new BattleRootDamageCommandState(State);
            AddFact(root, attackSucceeded, delivery, origin);
            return root;
        }

        internal void AddFact(
            BattleRootDamageCommandState root,
            bool attackSucceeded,
            BattleAttackDeliveryKind delivery = BattleAttackDeliveryKind.MeleeWeapon,
            BattleEffectOrigin origin = null
        ) => root.ObserveAttackResolution(new BattleAttackResolutionFact(
            new BattleAttackActionId(1),
            1,
            Attacker.unit_id,
            Wearer.unit_id,
            Attacker.GetAnchorCoord(),
            Wearer.GetAnchorCoord(),
            delivery,
            attackSucceeded,
            CriticalHit: false,
            IncludesWeaponDamage: delivery is BattleAttackDeliveryKind.MeleeWeapon
                or BattleAttackDeliveryKind.RangedWeapon,
            Origin: origin ?? BattleEffectOrigin.PlayerCommand()
        ));

        internal void Resolve(BattleRootDamageCommandState root, BattleEventBatch batch) =>
            Service.ResolveAttackAttemptRetaliations(root, batch);

        internal void ResolveMissThroughRootHook()
        {
            CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
                "damage",
                damageTag: "physical_slash",
                power: 4,
                addWeaponDice: true
            );
            using var batch = new BattleEventBatch();
            BattleReactionRootTestHelper.ExecuteLogicalAttack(
                Runtime,
                batch,
                Attacker,
                new[] { effect },
                actionContext => Runtime.GetDamageResolver().ResolveAttackEffects(
                    Attacker,
                    Wearer,
                    new[] { effect },
                    new AttackCheckInput(
                        requiredRoll: 21,
                        naturalOneAutoMiss: true,
                        naturalTwentyAutoHit: false,
                        critLocked: true,
                        skillId: TestSkillId
                    ),
                    new AttackContext
                    {
                        Action = actionContext,
                        EventBatch = batch,
                        DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
                        BattleState = State,
                        SkillId = TestSkillId,
                    }
                )
            );
        }

        internal int CooldownCount() => State.EquipmentRetaliationState
            .NextEligibleTuBySourceReactionAttacker.Count;

        internal int NextEligibleTu() => State.EquipmentRetaliationState
            .NextEligibleTuBySourceReactionAttacker.Values.Single();

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);

        private static EquipmentAttackAttemptRetaliationDefinition Definition() => new()
        {
            ReactionId = ReactionId,
            Priority = 100,
            Radius = 6,
            TargetTeamFilter = "enemy",
            ChanceBasisPoints = 2500,
            TargetCooldownTu = 60,
            SaveDcMode = "caster_spell",
            SaveDcSourceAbility = "intelligence",
            SaveAbility = "willpower",
            SaveTag = "willpower",
            DamageDiceCount = 2,
            DamageDiceSides = 10,
            DamageTag = "psychic",
            HalfDamageOnSaveSuccess = true,
        };
    }
}
