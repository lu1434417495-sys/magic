using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_defensive_check_aura_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDefensiveAurasAndHostileCreatureFilter();
            TestExcludeSourceUnit();
            TestRequiredDefensiveStatusAndLineOfSight();
        }
        catch (Exception ex) { _test.Fail($"Defensive aura regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Equipment defensive check aura regression"));
    }

    private void TestExcludeSourceUnit()
    {
        const string bindingId = "binding.test.other_ally";
        BattleRuntimeModule runtime = new();
        BattleState state = BattleTestFixture.BuildFlatState("other_ally_aura", new(8, 5));
        try
        {
            var binding = new EquipmentAbilityBindingDefinition
            {
                BindingId = bindingId,
                Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { new EquipmentCheckAuraDefinition {
                    AuraId = "other_ally", ReplacementGroupId = "other_ally", Radius = 2,
                    ArmorClassBonus = 1, ExcludeSourceUnit = true,
                } }),
            };
            BattleUnitState holder = Unit("holder", "player", new(1, 1));
            BattleUnitState ally = Unit("ally", "player", new(2, 1));
            BattleUnitState enemy = Unit("enemy", "enemy", new(4, 1));
            InstallSource(holder, bindingId);
            BattleTestFixture.InstallUnits(state, new[] { holder, ally }, new[] { enemy });
            runtime.setup(equipment_ability_bindings:
                new Dictionary<StringName, EquipmentAbilityBindingDefinition> { [bindingId] = binding });
            runtime.SetupStateForTests(state);
            _test.Eq(ArmorClassBonus(runtime, state, enemy, holder), 0, "Excluded source does not grant itself the aura.");
            _test.Eq(ArmorClassBonus(runtime, state, enemy, ally), 1, "A different ally in range receives the aura.");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private void TestRequiredDefensiveStatusAndLineOfSight()
    {
        const string bindingId = "binding.test.defensive_form";
        const string statusId = "status.test.defensive_form";
        BattleRuntimeModule runtime = new();
        BattleState state = BattleTestFixture.BuildFlatState("defensive_form", new(8, 5));
        try
        {
            var binding = new EquipmentAbilityBindingDefinition
            {
                BindingId = bindingId,
                Profiles = new EquipmentAbilityBindingProfileSet.Builder()
                    .Add(new EquipmentCheckAuraDefinition
                    {
                        AuraId = "defensive_form", ReplacementGroupId = "form", Radius = 3,
                        ArmorClassBonus = 1, DamageReduction = 5, DamageTags = new StringName[] { "fire" },
                        RequiredStatusId = statusId, RequireLineOfSight = true,
                    })
                    .Add(new EquipmentTemporalProfileDefinition { ProfileId = "form", RequiredStatusId = statusId })
                    .Build(),
                GrantedActions = new[]
                {
                    new EquipmentGrantedActionDefinition
                    {
                        GrantedActionId = "grant.form", GrantedKind = EquipmentGrantedActionKind.Skill,
                        SkillId = "skill.form",
                    },
                },
                Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition
                    {
                        ReactionId = "activate", Trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
                        Timing = EquipmentAbilityTimingKind.AfterSkill,
                        Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition
                            {
                                ActionId = "status", Kind = EquipmentAbilityActionKind.ApplyStatus,
                                PayloadDefinition = new ApplyStatusActionPayloadDefinition
                                {
                                    TargetSelector = "source", StatusId = statusId, DurationTu = 300,
                                    StackDelta = 1, StackBehavior = "refresh", StackLimit = 1,
                                },
                            },
                        },
                    },
                },
            };
            BattleUnitState holder = Unit("form_holder", "player", new(1, 1));
            BattleUnitState ally = Unit("form_ally", "player", new(3, 1));
            BattleUnitState enemy = Unit("form_enemy", "enemy", new(5, 1));
            InstallSource(holder, bindingId);
            BattleTestFixture.InstallUnits(state, new[] { holder, ally }, new[] { enemy });
            runtime.setup(equipment_ability_bindings:
                new Dictionary<StringName, EquipmentAbilityBindingDefinition> { [bindingId] = binding });
            runtime.SetupStateForTests(state);
            holder.SetStatusEffect(new BattleStatusEffectState { status_id = statusId, stacks = 1, duration = 300 });
            _test.Eq(ArmorClassBonus(runtime, state, enemy, ally), 0,
                "A forged same-id status cannot activate friendly AC.");
            _test.Eq(AuraReduction(runtime, state, enemy, ally, "fire"), 0,
                "A forged same-id status cannot activate friendly DR.");
            holder.EraseStatusEffect(statusId);
            bool activated = runtime.GetEquipmentAbilityRuntimeService().ResolveGrantedSkillUsed(new()
            {
                SourceUnit = holder, TargetUnit = holder, BattleState = state, BindingId = bindingId,
                GrantedActionId = "grant.form", SkillId = "skill.form",
            });
            _test.True(activated, "The formal granted action installs an owned, absolute-expiry status.");
            _test.Eq(ArmorClassBonus(runtime, state, enemy, ally), 1,
                "A live owned status grants AC through clear line of sight.");
            _test.Eq(AuraReduction(runtime, state, enemy, ally, "fire"), 5,
                "A live owned status grants DR through clear line of sight.");
            _test.Eq(AuraReduction(runtime, state, enemy, ally, "cold"), 0,
                "A nonempty damage-tag filter rejects other main damage types.");
            var barrier = new BattleBarrierInstanceState
            {
                BarrierInstanceId = "aura_barrier", ProfileId = "aura_barrier", SourceUnitId = enemy.unit_id,
                AnchorCoord = ally.GetAnchorCoord(), RadiusCells = 0, AreaPattern = "diamond",
                RemainingTu = 100, CatchAllProjectedEffects = true,
            };
            barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "active" } });
            state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
            _test.Eq(ArmorClassBonus(runtime, state, enemy, ally), 0,
                "A newly raised projected-effect barrier removes AC at query time.");
            _test.Eq(AuraReduction(runtime, state, enemy, ally, "fire"), 0,
                "A newly raised projected-effect barrier removes DR at query time.");
            barrier.Layers[0].Broken = true;
            state.PutLayeredBarrierField(barrier.BarrierInstanceId, barrier);
            _test.Eq(AuraReduction(runtime, state, enemy, ally, "fire"), 5,
                "Breaking the blocking barrier restores the dynamic aura.");
            state.timeline.current_tu = 300;
            _test.Eq(ArmorClassBonus(runtime, state, enemy, ally), 0,
                "AC expires at its absolute TU even before duration reconciliation.");
            _test.Eq(AuraReduction(runtime, state, enemy, ally, "fire"), 0,
                "DR expires at its absolute TU even before duration reconciliation.");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private static int AuraReduction(BattleRuntimeModule runtime, BattleState state,
        BattleUnitState attacker, BattleUnitState target, StringName damageTag)
    {
        int total = 0;
        foreach (var reduction in runtime.GetEquipmentAbilityRuntimeService().DamageQuery.CollectDamageReductions(new()
        {
            BattleState = state, SourceUnit = attacker, TargetUnit = target, DamageTag = damageTag,
            DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
        })) total += reduction.Amount;
        return total;
    }

    private void TestDefensiveAurasAndHostileCreatureFilter()
    {
        const string bindingId = "binding.test.defensive_aura";
        BattleRuntimeModule runtime = new();
        BattleState state = BattleTestFixture.BuildFlatState("defensive_aura", new(12, 8));
        try
        {
            var binding = new EquipmentAbilityBindingDefinition
            {
                BindingId = bindingId,
                Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
                {
                    new EquipmentCheckAuraDefinition
                    {
                        AuraId = "blessing", ReplacementGroupId = "blessing", Radius = 3,
                        ArmorClassBonus = 1, DamageReduction = 5,
                    },
                    new EquipmentCheckAuraDefinition
                    {
                        AuraId = "ring", ReplacementGroupId = "blessing", Radius = 1,
                        ArmorClassBonus = 1, DamageReduction = 3,
                    },
                    new EquipmentCheckAuraDefinition
                    {
                        AuraId = "cloak", ReplacementGroupId = "hostile_cloak", Radius = 3,
                        HostileAttackPenalty = 2,
                        HostileCreatureTags = new StringName[] { "undead", "fiend" },
                    },
                }),
            };
            BattleUnitState holder = Unit("holder", "player", new(1, 1));
            BattleUnitState ally = Unit("ally", "player", new(2, 1));
            BattleUnitState undead = Unit("undead", "enemy", new(3, 1));
            BattleUnitState humanoid = Unit("humanoid", "enemy", new(3, 2));
            undead.ReplaceCreatureTypeTagsTyped(new StringName[] { "undead" });
            humanoid.ReplaceCreatureTypeTagsTyped(new StringName[] { "humanoid" });
            InstallSource(holder, bindingId);
            BattleTestFixture.InstallUnits(state, new[] { holder, ally }, new[] { undead, humanoid });
            runtime.setup(equipment_ability_bindings:
                new Dictionary<StringName, EquipmentAbilityBindingDefinition> { [bindingId] = binding });
            runtime.SetupStateForTests(state);

            _test.Eq(ArmorClassBonus(runtime, state, humanoid, ally), 1,
                "Ring and full-set same-group AC candidates contribute only the highest bonus.");
            _test.Eq(ArmorClassBonus(runtime, state, humanoid, holder), 1,
                "The source receives its own friendly defensive aura.");
            _test.Eq(ArmorClassBonus(runtime, state, holder, undead), 0,
                "Friendly AC never benefits an enemy.");
            _test.Eq(AttackPenalty(runtime, state, undead, ally), 2,
                "An undead attacker is suppressed when attacking an ordinary ally.");
            _test.Eq(AttackPenalty(runtime, state, humanoid, ally), 0,
                "An ordinary attacker is unaffected even while attacking inside the aura.");
            _test.Eq(AttackPenalty(runtime, state, humanoid, undead), 0,
                "The hostile-creature filter tests the attacker, not its undead attack target.");

            DamageResolutionContext main = DamageResolutionContext.Empty().WithBattleState(state)
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
            CombatEffectDefinition fire = Damage("fire", 10);
            BattleDamagePreviewResult preview = runtime.GetDamageResolver().PreviewDamageEffectTyped(
                humanoid, ally, fire, main);
            _test.Eq(preview.HpDamage, 5,
                "Detached canonical damage preview includes same-group max DR once.");
            _test.Eq(ally.GetCurrentHp(), 100, "Damage preview leaves the canonical beneficiary HP unchanged.");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, fire, main), 5,
                "Energy main direct damage shares the same DR budget as preview.");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, Damage("physical_slash", 10), main), 5,
                "An empty aura damage-tag list also includes physical main direct damage.");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, Damage("fire", 3), main), 1,
                "A check aura leaves one point from a positive main hit.");
            _test.Eq(runtime.GetDamageResolver().PreviewDamageEffectTyped(
                humanoid, ally, Damage("fire", 3), main).HpDamage, 1,
                "Canonical preview uses the same positive-damage floor.");
            var saveEffect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: 20,
                saveDc: 11, saveAbility: "constitution", saveTag: "magic", savePartialOnSuccess: true);
            ally.attribute_snapshot.SetValue("constitution", 10);
            _test.Eq(ResolveDamage(runtime, humanoid, ally, saveEffect, main.WithSaveRollOverrides(new[] { 20 })), 5,
                "Successful half save occurs before the aura DR5: 20 / 2 - 5 = 5.");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, saveEffect, main.WithSaveRollOverrides(new[] { 1 })), 15,
                "Failed save applies the same DR after the undivided damage.");
            ally.SetDamageResistanceTyped("fire", "half");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, saveEffect, main.WithSaveRollOverrides(new[] { 20 })), 1,
                "Resistance and successful save both precede DR and its positive floor.");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, Damage("fire", 10), main), 1,
                "Resistance is applied before the aura's positive-damage floor.");
            ally.SetDamageResistanceTyped("fire", "immune");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, fire, main), 0,
                "Damage immunity stays at zero with a fixed damage aura.");
            ally.SetDamageResistanceTyped("fire", "normal");
            var phantom = TestSkillDefinitionProjection.BuildEffect("graded_save_execute", effectTargetTeamFilter: "any", damageTag: "psychic",
                saveDcMode: "static", saveDc: 10, saveDcSourceAbility: "intelligence", saveAbility: "willpower",
                saveTag: "illusion", payload: new GradedSaveExecuteEffectPayloadDefinition(
                    profileId: "phantasmal_kill", failureExecuteThresholdFixed: 10,
                    failureExecuteThresholdMaxHpPercent: 10, failureDamageDiceCount: 6, failureDamageDiceSides: 6,
                    failureFrightenedDurationTu: 60, failureReactionLockDurationTu: 30,
                    criticalFailureExecuteThresholdMaxHpPercent: 10, criticalFailureDamageDiceCount: 10,
                    criticalFailureDamageDiceSides: 6, criticalFailureFrightenedDurationTu: 90,
                    criticalFailureStunnedDurationTu: 30, successAftershockDurationTu: 30));
            humanoid.attribute_snapshot.SetValue("intelligence", 10);
            humanoid.attribute_snapshot.SetValue("intelligence_modifier", 0);
            ally.attribute_snapshot.SetValue("willpower", 10);
            ally.attribute_snapshot.SetValue("willpower_modifier", 0);
            ally.SetCurrentHp(100);
            var phantomResult = runtime.GetDamageResolver().ResolveEffects(humanoid, ally, new[] { phantom },
                DamageResolutionContext.FromDictionary(new Godot.Collections.Dictionary
                    { ["save_roll_override"] = 5, ["skill_id"] = "test_phantasmal_kill" })
                    .WithBattleState(state).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithDamageRollMode("maximum"));
            _test.Eq(phantomResult.SaveResults.Length, 1, "Phantasmal failure fixture performs its graded save.");
            _test.Eq(phantomResult.SaveResults.Length == 1 ? phantomResult.SaveResults[0].Degree : "missing", "Failure",
                "Phantasmal fixture reaches the non-execute failure damage branch.");
            _test.Eq(phantomResult.DamageEvents.Length == 1 ? phantomResult.DamageEvents[0].BaseDamage : -1, 36,
                "Phantasmal failure rolls the configured six d6 at maximum before aura mitigation.");
            _test.Eq(phantomResult.Damage, 31, "Phantasmal failure damage applies post-save aura DR5 to 6D6 maximum.");
            _test.Eq(ally.GetCurrentHp(), 69, "Phantasmal post-save aura mitigation commits the same 31 HP damage.");

            foreach (BattleDamageOriginKind origin in Enum.GetValues<BattleDamageOriginKind>())
            {
                if (origin == BattleDamageOriginKind.MainDirectEffect) continue;
                IReadOnlyList<BattleEquipmentAbilityDamageReductionResult> reductions = runtime
                    .GetEquipmentAbilityRuntimeService().DamageQuery.CollectDamageReductions(new()
                    {
                        BattleState = state, SourceUnit = humanoid, TargetUnit = ally,
                        DamageTag = "fire", DamageOriginKind = origin,
                    });
                _test.Eq(reductions.Count, 0,
                    $"Non-main origin {origin} does not acquire aura fixed DR.");
            }

            BattleAttackCheckPolicyContext hitContext = Context(runtime, state, humanoid, ally);
            int armoredAc = runtime.GetAttackCheckPolicyService().BuildAttackCheck(hitContext, 0, 0).TargetArmorClass;
            int armoredPreviewRoll = runtime.GetAttackCheckPolicyService().BuildAttackPreview(hitContext).Stages[0].RequiredRoll;
            holder.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(),
                Array.Empty<BattleTemporalProgressModifierState>());
            BattleAttackCheckPolicyContext unarmoredContext = Context(runtime, state, humanoid, ally);
            _test.Eq(armoredAc - runtime.GetAttackCheckPolicyService().BuildAttackCheck(unarmoredContext, 0, 0).TargetArmorClass,
                1, "Canonical attack checks use the dynamic AC query.");
            _test.Eq(armoredPreviewRoll - runtime.GetAttackCheckPolicyService().BuildAttackPreview(unarmoredContext).Stages[0].RequiredRoll,
                1, "Canonical hit preview uses the same dynamic AC query.");
            InstallSource(holder, bindingId);
            ally.SetAnchorCoord(new(5, 1));
            _test.Eq(ArmorClassBonus(runtime, state, humanoid, ally), 0,
                "Movement outside the aura immediately removes AC.");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, fire, main), 10,
                "Movement outside the aura immediately removes DR.");
            holder.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
            _test.Eq(ArmorClassBonus(runtime, state, humanoid, ally), 1,
                "Defensive aura reach uses source and beneficiary footprints.");
            holder.SetBodySizeProjection(BattleUnitState.BodySizeMedium);
            ally.SetAnchorCoord(new(2, 1));
            holder.MarkDead();
            _test.Eq(ArmorClassBonus(runtime, state, humanoid, ally), 0,
                "A dead source immediately loses friendly AC.");
            _test.Eq(ResolveDamage(runtime, humanoid, ally, fire, main), 10,
                "A dead source immediately loses friendly DR.");
            holder.ReviveWithHp(100, 100);
            holder.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(),
                Array.Empty<BattleTemporalProgressModifierState>());
            _test.Eq(ArmorClassBonus(runtime, state, humanoid, ally), 0,
                "Removing the equipment projection leaves no stale defensive aura.");
            InstallSource(holder, bindingId);
            _test.Eq(ResolveDamage(runtime, humanoid, ally, fire, main), 5,
                "A newly installed live source restores the dynamic damage aura.");
            state.RemoveUnit(holder.unit_id);
            _test.Eq(ResolveDamage(runtime, humanoid, ally, fire, main), 10,
                "A source removed from the roster immediately loses DR.");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private static BattleAttackCheckPolicyContext Context(BattleRuntimeModule runtime, BattleState state,
        BattleUnitState attacker, BattleUnitState target) => runtime.GetAttackCheckPolicyService()
            .BuildSkillDefinitionAttackContext(state, attacker, target,
                TestSkillDefinitionProjection.BuildSkill("aura_attack", combatProfile:
                    TestSkillDefinitionProjection.BuildCombatProfile("aura_attack")),
                "aura", "aura", false);

    private static int ArmorClassBonus(BattleRuntimeModule runtime, BattleState state,
        BattleUnitState attacker, BattleUnitState target) => runtime.GetEquipmentAbilityRuntimeService()
            .AttackCheckQuery.CollectAttackDefenseAdjustment(Context(runtime, state, attacker, target)).ArmorClassBonus;

    private static int AttackPenalty(BattleRuntimeModule runtime, BattleState state,
        BattleUnitState attacker, BattleUnitState target) => runtime.GetAttackCheckPolicyService()
            .BuildModifierBundle(Context(runtime, state, attacker, target)).TotalPenalty;

    private static CombatEffectDefinition Damage(StringName tag, int power) =>
        TestSkillDefinitionProjection.BuildEffect("damage", damageTag: tag, power: power);

    private static int ResolveDamage(BattleRuntimeModule runtime, BattleUnitState source,
        BattleUnitState target, CombatEffectDefinition effect, DamageResolutionContext context)
    {
        target.SetCurrentHp(100);
        return runtime.GetDamageResolver().ResolveEffects(source, target, new[] { effect }, context).HpDamage;
    }

    private static BattleUnitState Unit(StringName id, StringName faction, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetCurrentHp(100);
        return unit;
    }

    private static void InstallSource(BattleUnitState unit, StringName binding) =>
        unit.ReplaceEquipmentAbilityProjectionTyped(new[]
        {
            new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "instance:" + unit.unit_id,
                EquipmentDefId = "test_aura_item", SourceEquipmentInstanceId = unit.unit_id,
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new() { binding },
            },
        }, Array.Empty<BattleTemporalProgressModifierState>());
}
