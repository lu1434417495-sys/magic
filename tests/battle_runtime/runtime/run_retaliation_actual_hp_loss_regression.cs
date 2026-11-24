using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_retaliation_actual_hp_loss_regression : LifecycleTestSceneTree
{
    private const string BindingId = "binding.test.retaliation_hp_loss";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestAuthoringProjection();
            TestShieldAndPositivePhysicalDamage();
            TestWholeAttackDamageAndSurvival();
            TestOriginAndPerAttackerCooldown();
        }
        catch (Exception exception) { _test.Fail($"Actual HP retaliation crashed: {exception}"); }
        RequestTestExit(_test.Finish("Retaliation actual HP loss regression"));
    }

    private void TestAuthoringProjection()
    {
        var dto = new EquipmentAbilityBindingJsonDto
        {
            BindingId = BindingId, TraitId = "trait.test.retaliation_hp_loss", OverrideMode = "add",
            AllowedSourceKinds = new[] { "equipment_fixed" },
            Retaliations = new[] { new EquipmentRetaliationJsonDto
            {
                ReactionId = "counter", ReplacementGroupId = "counter", RequiresMeleeHit = true,
                RequireActualHpLoss = true, Radius = 1, TargetTeamFilter = "enemy",
                DamageDiceCount = 1, DamageDiceSides = 6, DamageTag = "poison", TargetCooldownTu = 120,
            } },
        };
        var diagnostics = new List<ContentJsonDiagnostic>();
        var import = EquipmentAbilityImportGraphMapper.FromDto(dto,
            new JsonContentEntryContext("equipment_abilities", BindingId, "fixture.json", "/bindings/0"),
            "/bindings/0", diagnostics);
        _test.Eq(diagnostics.Count, 0, "Typed authoring maps without diagnostics.");
        var definition = EquipmentAbilityDefinitionProjection.ProjectBinding(import);
        _test.True(definition.GetProfiles<EquipmentRetaliationDefinition>().Single().RequireActualHpLoss,
            "Actual HP gate survives DTO/import/immutable definition projection.");
        _test.False(new EquipmentRetaliationJsonDto().RequireActualHpLoss,
            "Existing retaliations retain their default hit-only behavior.");
        using var registry = new EquipmentAbilityContentRegistry();
        var result = registry.Rebuild(new[] { new EquipmentAbilityContentPackImportModel
        {
            pack_id = "pack.test.retaliation_hp_loss", schema_version = 1, load_order = 10,
            bindings = new[] { import },
        } }, new EquipmentAbilityContentValidationContext
        {
            KnownTraitIds = new HashSet<StringName> { "trait.test.retaliation_hp_loss" },
            KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
            KnownStatusIds = new HashSet<StringName>(),
        });
        _test.True(result.Success, $"Actual HP retaliation passes production validation: {string.Join(" | ", result.Errors)}");
    }

    private void TestShieldAndPositivePhysicalDamage()
    {
        using var fixture = new Fixture();
        fixture.Wearer.ReplaceShieldStateTyped(10000, 10000, 120, "shield", fixture.Wearer.unit_id, "shield");
        fixture.Hit();
        _test.Eq(fixture.Wearer.GetCurrentHp(), 100, "Fully shielded weapon hit does not injure HP.");
        _test.Eq(fixture.Attacker.GetCurrentHp(), 100, "Shield-only hit does not trigger gated retaliation.");
        _test.Eq(fixture.CooldownCount, 0, "Rejected zero-HP hit does not consume attacker cooldown.");
        fixture.Wearer.SetCurrentShieldHpAndNormalizeTyped(0);
        fixture.Hit();
        _test.True(fixture.Wearer.GetCurrentHp() < 100, "Physical weapon hit reaches actual HP.");
        _test.True(fixture.Attacker.GetCurrentHp() < 100, "Positive actual HP damage triggers retaliation.");
        _test.Eq(fixture.CooldownCount, 1, "One successful retaliation claims the attacker cooldown.");
        using var legacy = new Fixture(requireHpLoss: false);
        legacy.Wearer.ReplaceShieldStateTyped(10000, 10000, 120, "shield", legacy.Wearer.unit_id, "shield");
        legacy.Hit();
        _test.True(legacy.Attacker.GetCurrentHp() < 100,
            "Opt-in gate preserves existing retaliation on a fully shielded successful hit.");
    }

    private void TestWholeAttackDamageAndSurvival()
    {
        using (var mixed = new Fixture())
        {
            mixed.Wearer.SetDamageResistanceTyped("physical_slash", "immune");
            mixed.Hit(addNativeFire: true);
            _test.True(mixed.Wearer.GetCurrentHp() < 100, "Native fire segment injures HP despite weapon immunity.");
            _test.True(mixed.Attacker.GetCurrentHp() < 100,
                "Actual HP gate observes the incoming whole attack, including its nonweapon native segment.");
        }
        using (var lethal = new Fixture())
        {
            lethal.Wearer.SetCurrentHp(1);
            lethal.Hit();
            _test.False(lethal.Wearer.IsAlive(), "Unprotected lethal hit defeats the wearer.");
            _test.Eq(lethal.Attacker.GetCurrentHp(), 100, "Defeated wearer cannot retaliate.");
            _test.Eq(lethal.CooldownCount, 0, "Dead wearer's rejected retaliation consumes no cooldown.");
        }
    }

    private void TestOriginAndPerAttackerCooldown()
    {
        using var fixture = new Fixture();
        fixture.Direct(BattleDamageOriginKind.EquipmentDirectReaction);
        _test.Eq(fixture.Attacker.GetCurrentHp(), 100, "Equipment reaction damage cannot recursively retaliate.");
        _test.Eq(fixture.CooldownCount, 0, "Excluded origin consumes no cooldown.");
        fixture.Direct(BattleDamageOriginKind.MainDirectEffect);
        int after = fixture.Attacker.GetCurrentHp();
        _test.True(after < 100, "Native adjacent enemy melee with actual HP loss qualifies.");
        fixture.Direct(BattleDamageOriginKind.MainDirectEffect);
        _test.Eq(fixture.Attacker.GetCurrentHp(), after, "Same attacker cannot retrigger before 120 TU.");
        fixture.State.timeline.current_tu = 120;
        fixture.Direct(BattleDamageOriginKind.MainDirectEffect);
        _test.True(fixture.Attacker.GetCurrentHp() < after, "Same attacker qualifies again at its absolute cooldown boundary.");
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleUnitState Wearer, Attacker;
        internal readonly BattleState State;
        internal int CooldownCount => State.EquipmentRetaliationState.NextEligibleTuBySourceReactionAttacker.Count;

        internal Fixture(bool requireHpLoss = true)
        {
            Runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [BindingId] = new() { BindingId = BindingId, Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
                {
                    new EquipmentRetaliationDefinition
                    {
                        ReactionId = "counter", ReplacementGroupId = "counter", RequiresMeleeHit = true,
                        RequireActualHpLoss = requireHpLoss, Radius = 1, TargetTeamFilter = "enemy",
                        DamageDiceCount = 1, DamageDiceSides = 6, DamageTag = "poison", TargetCooldownTu = 120,
                    },
                })},
            });
            Wearer = BattleTestFixture.BuildUnit("wearer", "ally", new(2, 2), currentHp: 100);
            Attacker = BattleTestFixture.BuildUnit("attacker", "enemy", new(3, 2), currentHp: 100);
            Attacker.SetUnarmedWeaponProjectionTyped("physical_slash", new WeaponDice { dice_count = 1, dice_sides = 4 }, attackRange: 1);
            Wearer.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "projected:counter", EquipmentDefId = "item.test.counter",
                SourceEquipmentInstanceId = "instance:counter", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName> { BindingId },
            } }, null);
            State = BattleTestFixture.BuildFlatState("retaliation_hp_loss", new(8, 6));
            BattleTestFixture.InstallUnits(State, new[] { Wearer }, new[] { Attacker });
            Runtime.SetupStateForTests(State);
        }

        internal void Hit(bool addNativeFire = false)
        {
            var effects = new List<CombatEffectDefinition>
            {
                TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 4, addWeaponDice: true),
            };
            if (addNativeFire) effects.Add(TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: 4));
            using var batch = new BattleEventBatch();
            BattleReactionRootTestHelper.ExecuteLogicalAttack(Runtime, batch, Attacker, effects,
                action => Runtime.GetDamageResolver().ResolveAttackEffects(Attacker, Wearer, effects,
                    new AttackCheckInput(forceHitNoCrit: true), new AttackContext
                    {
                        Action = action, EventBatch = batch, BattleState = State,
                        DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
                    }));
        }

        internal void Direct(BattleDamageOriginKind origin)
        {
            using var batch = new BattleEventBatch();
            Runtime.GetEquipmentAbilityRuntimeService().ResolveRetaliations(new()
            {
                SourceUnit = Wearer, TargetUnit = Attacker, BattleState = State,
                AttackSucceeded = true, DeliveryKind = BattleAttackDeliveryKind.MeleeWeapon,
                DamageOriginKind = origin, ActualAttackHpDamage = 1, Batch = batch,
            }, new());
        }

        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
