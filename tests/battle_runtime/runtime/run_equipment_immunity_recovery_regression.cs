using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_immunity_recovery_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestExistingRecoveryBoundaries();
            TestLethalExtraSegmentCompletesBeforeRecovery();
            TestSuccessfulSaveReducesPreventedBudgetBeforeRecovery();
            TestHealingModifierAppliesAfterRecoveryCap();
            TestNativeTimelinePoisonCanRecover();
            TestDelayedEquipmentPoisonKeepsItsOrigin();
            TestOwnedSummonCannotRecoverItsOwner();
            TestConvertedIntoPoisonDoesNotRecover();
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        RequestTestExit(_test.Finish("Equipment immunity recovery regression"));
    }

    private void TestExistingRecoveryBoundaries()
    {
        using var f = new Fixture();
        f.Target.SetDamageResistanceTyped("poison", "half");
        f.Target.SetCurrentHp(100);
        f.Hit(20);
        _test.Eq(f.Target.GetCurrentHp(), 105, "Only immunity's marginal budget counts: 20 poison, retained half -> 10 prevented -> 5 healing.");
        f.Hit(300);
        _test.Eq(f.Target.GetCurrentHp(), 130, "Final max HP500 caps base healing at25 per parent packet.");
        f.Target.attribute_snapshot.SetValue(AttributeService.HP_MAX, 300);
        f.Hit(300);
        _test.Eq(f.Target.GetCurrentHp(), 145, "Changing current max HP to300 changes the cap to15.");
        f.Target.SetDamageResistanceTyped("poison", "immune");
        f.Hit(300);
        _test.Eq(f.Target.GetCurrentHp(), 145, "Another independent immunity leaves no marginal prevented damage.");
        f.Target.SetDamageResistanceTyped("poison", "half");
        f.Hit(300, BattleDamageOriginKind.EquipmentDirectReaction);
        _test.Eq(f.Target.GetCurrentHp(), 145, "Equipment-generated poison never heals.");
        f.Source.faction_id = "player";
        f.Hit(300);
        _test.Eq(f.Target.GetCurrentHp(), 145, "Friendly poison never heals.");
        f.Source.faction_id = "enemy";
        f.Target.SetCurrentHp(100);
        var context = f.Context();
        int nonce = f.State.attack_roll_nonce;
        var preview = f.Resolver.PreviewDamageEffectTyped(f.Source, f.Target, Damage(20), context);
        _test.Eq(f.Target.GetCurrentHp(), 100, "Detached immunity recovery preview leaves real HP untouched.");
        _test.Eq(f.State.attack_roll_nonce, nonce, "Preview leaves real RNG nonce untouched.");
        _test.Eq(preview.ExpectedSurvivalHp, 105, "Immune poison preview reports the actual detached HP after recovery.");
        var healing = preview.EquipmentActionPreviews.SelectMany(action => action.HealingGrants).ToArray();
        _test.Eq(healing.Where(grant => grant.TargetUnitId == f.Target.unit_id).Sum(grant => grant.ExpectedAmount), 5,
            "The canonical preview exposes the five recovered HP as typed healing for this target.");
        _test.True(healing.All(grant => grant.Amount == 5 && grant.ExpectedAmount == 5),
            "A deterministic recovery keeps its raw and expected healing amounts equal.");
        f.Target.EraseStatusEffect("recovery_form");
        f.Hit(300);
        _test.Eq(f.Target.GetCurrentHp(), 100, "Immunity remains permanent but recovery requires the active form.");
        _test.Eq(EquipmentHealingCapRules.ResolveCap(EquipmentHealingCapKind.MaximumHpPercent, 0, 500, 10, 301), 16,
            "Percentage cap rounds upward before applying the minimum.");
    }

    private void TestLethalExtraSegmentCompletesBeforeRecovery()
    {
        using var f = new Fixture();
        f.Target.SetDamageResistanceTyped("poison", "half");
        f.Target.SetCurrentHp(5);
        f.Resolve(PoisonWithPhysicalExtraSegment(20, 10));
        _test.False(f.Target.IsAlive(),
            "A lethal physical extra segment in the same parent packet resolves before poison immunity recovery.");
        _test.Eq(f.Target.GetCurrentHp(), 0,
            "Poison recovery cannot heal first and rescue a target killed by a later segment in the packet.");
    }

    private void TestSuccessfulSaveReducesPreventedBudgetBeforeRecovery()
    {
        using var f = new Fixture();
        f.Target.SetDamageResistanceTyped("poison", "half");
        f.Target.SetCurrentHp(100);
        AttackEffectResolutionResult result = f.Resolve(SavedPoison(20),
            f.Context().WithSaveRollOverrides(new[] { 20 }));
        _test.True(result.SaveResults is { Length: 1 } && result.SaveResults[0].Success,
            "The controlled poison save succeeds.");
        _test.Eq(f.Target.GetCurrentHp(), 102,
            "Recovery uses the post-save prevented budget: retained half10, successful save5, then 50% recovery floors to2.");
    }

    private void TestHealingModifierAppliesAfterRecoveryCap()
    {
        using var f = new Fixture();
        f.Target.SetDamageResistanceTyped("poison", "half");
        f.Target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "test_healing_suppression", duration = 240, stacks = 1,
            heal_multiplier_percent = 50,
        });
        f.Target.SetCurrentHp(100);
        f.Hit(300);
        _test.Eq(f.Target.GetCurrentHp(), 112,
            "The HP500 recovery cap produces25 before the canonical 50% healing modifier rounds12.5 to12.");
    }

    private void TestNativeTimelinePoisonCanRecover()
    {
        using var f = new Fixture();
        f.Target.SetDamageResistanceTyped("poison", "half");
        f.Target.SetCurrentHp(100);
        int applied = f.Resolver.ApplyFrozenStatusSpellDamageToTargetTyped(
            f.Target, 20, "poison", false, f.Source, f.State);
        _test.Eq(applied, 0, "Native timeline poison remains fully immune after the equipment tier is applied.");
        _test.Eq(f.Target.GetCurrentHp(), 105,
            "Native TimelineUpkeep poison may recover the eligible marginal prevented budget.");
    }

    private void TestDelayedEquipmentPoisonKeepsItsOrigin()
    {
        foreach (bool equipmentGenerated in new[] { false, true })
        {
            using var f = new Fixture();
            f.Target.SetDamageResistanceTyped("poison", "half");
            f.Target.SetCurrentHp(100);
            f.Source.EquipmentSpellCast = new BattleEquipmentSpellCast
            {
                SkillId = "test_poison", IsEquipmentTriggered = equipmentGenerated,
            };
            CombatEffectDefinition status = TestSkillDefinitionProjection.BuildEffect(
                "status", statusId: "test_delayed_poison", damageTag: "poison",
                durationTu: 120, tickIntervalTu: 60, diceCount: 1, diceSides: 1, diceBonus: 19,
                healMultiplierPercent: 100, shieldGainMultiplierPercent: 100);
            f.Resolve(status);
            BattleStatusEffectState appliedStatus = f.Target.GetStatusEffect("test_delayed_poison");
            _test.Eq(appliedStatus?.timeline_equipment_generated ?? !equipmentGenerated,
                equipmentGenerated, "Status application must freeze whether its source was equipment-generated.");
            _test.Eq(appliedStatus?.source_unit_id ?? new StringName(""), f.Source.unit_id,
                "The delayed poison must retain its real source unit for hostile-source checks.");
            _test.Eq(appliedStatus?.next_tick_at_tu ?? -1, 60, "The first poison tick must be due at60TU.");
            _test.Eq(appliedStatus?.timeline_damage_flat_bonus ?? -1, 19, "The authored1D1+19 tick must retain its flat component.");
            _test.Eq(appliedStatus?.heal_multiplier_percent ?? -1, 100,
                "This poison fixture must not suppress the recovery it is testing.");
            f.Source.EquipmentSpellCast = null;
            f.State.timeline.current_tu = 60;
            var turns = new BattleRuntimeSkillTurnResolver();
            turns.Setup(f.Runtime._moduleBorrowers.SkillTurnBridge);
            using var batch = new BattleEventBatch();
            turns.ApplyUnitStatusPeriodicTicksResult(f.Target, 60, batch);
            _test.Eq(f.Target.GetStatusEffect("test_delayed_poison")?.next_tick_at_tu ?? -1, 120,
                "The real periodic tick must advance exactly once before recovery is inspected.");
            _test.Eq(f.Target.GetCurrentHp(), equipmentGenerated ? 100 : 105,
                "Native delayed poison may heal, but equipment-generated poison remains excluded after its cast context expires.");
        }
    }

    private void TestOwnedSummonCannotRecoverItsOwner()
    {
        using var f = new Fixture();
        f.Target.SetDamageResistanceTyped("poison", "half");
        f.Source.SummonState.SourceUnitId = f.Target.unit_id;
        f.Target.SetCurrentHp(100);
        f.Hit(20);
        _test.Eq(f.Target.GetCurrentHp(), 100,
            "A unit's own summon cannot fuel immunity recovery even when its current faction is enemy.");
    }

    private void TestConvertedIntoPoisonDoesNotRecover()
    {
        using var f = new Fixture();
        f.Target.SetCurrentHp(100);
        f.Resolve(Damage(20, "fire"));
        _test.Eq(f.Target.GetCurrentHp(), 90,
            "Damage converted into poison may be prevented, but that converted-in budget does not become recovery.");
    }

    private static CombatEffectDefinition Damage(int amount) =>
        BattleRuntimeEffectDefinitions.Damage("poison", 0, 0, 0, power: amount);

    private static CombatEffectDefinition Damage(int amount, StringName damageTag) =>
        BattleRuntimeEffectDefinitions.Damage(damageTag, 0, 0, 0, power: amount);

    private static CombatEffectDefinition SavedPoison(int amount) =>
        BattleRuntimeEffectDefinitions.Create("damage", damageTag: "poison", power: amount,
            saveDc: 11, saveDcMode: "static", saveAbility: "constitution",
            savePartialOnSuccess: true, saveTag: "poison");

    private static CombatEffectDefinition PoisonWithPhysicalExtraSegment(int poison, int physical)
    {
        using var segment = new CombatDamageSegmentDef { damage_tag = "physical_blunt", power = physical };
        using var resource = new CombatEffectDef { effect_type = "damage", damage_tag = "poison", power = poison };
        resource.extra_damage_segments.Add(segment);
        return CombatEffectDefinition.FromDiagnosticFixture(resource,
            "test://equipment_immunity_recovery_parent_packet");
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleUnitState Source = Unit("enemy", "enemy", new(2, 1));
        internal readonly BattleUnitState Target = Unit("holder", "player", new(1, 1));
        internal readonly BattleState State;
        internal BattleDamageResolver Resolver => Runtime.GetDamageResolver();
        internal Fixture()
        {
            const string bindingId = "test.immunity_recovery";
            Runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [bindingId] = new()
                {
                    BindingId = bindingId,
                    Profiles = new EquipmentAbilityBindingProfileSet.Builder()
                        .Add(new EquipmentImmunityRecoveryDefinition
                        {
                            RecoveryId = "recover", DamageTag = "poison", RequiredStatusId = "recovery_form",
                            ImmunityBindingIds = new StringName[] { bindingId }, MultiplierPercent = 50,
                            CapKind = EquipmentHealingCapKind.MaximumHpPercent, MaxHpPercentBasisPoints = 500, MinimumCap = 10,
                        })
                        .Add(new EquipmentIncomingDamageConversionDefinition
                        {
                            ConversionId = "fire_to_poison", FromDamageTag = "fire", ToDamageTag = "poison",
                            ConvertedPercentBasisPoints = 5000, Priority = 100, ChanceBasisPoints = 10000,
                        })
                        .Build(),
                    Reactions = new[] { new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "immune", Trigger = EquipmentAbilityTriggerKind.OnDamageRoll,
                        Timing = EquipmentAbilityTimingKind.BeforeDamage,
                        Actions = new[] { new EquipmentAbilityActionDefinition
                        {
                            ActionId = "immune", Kind = EquipmentAbilityActionKind.GrantMitigationTier,
                            PayloadDefinition = new GrantMitigationTierActionPayloadDefinition
                            { TargetSelector = "holder", DamageTags = new StringName[] { "poison" }, MitigationTier = "immune" },
                        } },
                    } },
                },
            });
            Target.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "test:recovery", EquipmentDefId = "test_recovery",
                SourceEquipmentInstanceId = "test:recovery",
                SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
                AbilityIds = new List<StringName> { bindingId },
            } }, Array.Empty<BattleTemporalProgressModifierState>());
            Target.SetStatusEffect(new BattleStatusEffectState { status_id = "recovery_form", duration = 240, stacks = 1 });
            State = BattleTestFixture.BuildFlatState("recovery", new(5, 5));
            BattleTestFixture.InstallUnits(State, new[] { Target }, new[] { Source });
            Runtime.SetupStateForTests(State);
        }
        internal DamageResolutionContext Context(BattleDamageOriginKind origin = BattleDamageOriginKind.MainDirectEffect) =>
            DamageResolutionContext.ForSkill("test_poison").WithBattleState(State).WithDamageOriginKind(origin)
                .WithDamageRollMode("average");
        internal void Hit(int amount, BattleDamageOriginKind origin = BattleDamageOriginKind.MainDirectEffect) =>
            Resolver.ResolveEffects(Source, Target, new[] { Damage(amount) }, Context(origin));
        internal AttackEffectResolutionResult Resolve(CombatEffectDefinition effect,
            DamageResolutionContext context = null)
        {
            AttackEffectResolutionResult result =
                Resolver.ResolveEffects(Source, Target, new[] { effect }, context ?? Context());
            Runtime.MarkAppliedStatusesForTurnTiming(Target, result.StatusEffectIds);
            return result;
        }
        private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord)
        {
            var unit = new BattleUnitState { unit_id = id, display_name = id.ToString(), faction_id = faction };
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 500);
            unit.SetCombatResources(500, 0, 0, 0, 2, 2); unit.SetAnchorCoord(coord);
            unit.SetUnarmedWeaponProjectionTyped(); unit.SetEquipmentView(new EquipmentState());
            return unit;
        }
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
