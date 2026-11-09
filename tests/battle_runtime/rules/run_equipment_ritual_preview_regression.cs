using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_ritual_preview_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var catalog = Root.GetNode<GameSession>("GameSession").GetContentCatalogTyped();
            var skill = catalog.GetSkillDefinitionsTyped()["equipment_abyss_gazer_tentacle"];
            StringName basicAttackId = "basic_attack";
            StringName ritualBindingId = "binding.test.ritual_preview";
            StringName ritualInstanceId = "instance.test.ritual_preview";
            _test.True(skill.SkillId != basicAttackId, "Production tentacle is distinct from the global basic attack.");
            var skills = new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill };
            runtime = new BattleRuntimeModule();
            runtime.setup(skill_definitions: skills, basic_attack_skill_id: basicAttackId,
                equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
                {
                    [ritualBindingId] = new() { BindingId = ritualBindingId },
                });
            var summon = BattleTestFixture.BuildUnit("summon", "ally", new(1, 1), currentAp: 2);
            summon.SetNaturalWeaponProjectionTyped("aberration_tentacle", "physical_blunt", 2,
                new WeaponDice { dice_count = 2, dice_sides = 8 }, "natural");
            summon.AddKnownActiveSkill(skill.SkillId); summon.SetKnownSkillLevelTyped(skill.SkillId, 1);
            summon.attribute_snapshot.SetValue("base_attack_bonus", 10);
            var owner = BattleTestFixture.BuildUnit("owner", "ally", new(0, 0));
            owner.ReplaceEquipmentAbilityProjectionTyped(new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "source:test.ritual_preview",
                    EquipmentDefId = "item.test.ritual_preview",
                    SourceEquipmentInstanceId = ritualInstanceId,
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = new List<StringName> { ritualBindingId },
                },
            }, null);
            var target = BattleTestFixture.BuildUnit("target", "enemy", new(2, 1));
            target.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
            state = BattleTestFixture.BuildFlatState("ritual_preview", new(4, 4));
            BattleTestFixture.InstallUnits(state, new[] { summon, owner }, new[] { target });
            runtime.SetupStateForTests(state);
            summon.ResetPerTurnCharges();
            summon.ResetTurnStateForTurnStartTyped();
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = summon.unit_id;
            summon.ai_blackboard.summoned = true;
            summon.ai_blackboard.summon_source_unit_id = owner.unit_id;
            var profile = new EquipmentRitualProfileDefinition
            {
                OrdinaryAttackSkillId = skill.SkillId,
                PreparationDiceCount = 3, PreparationDiceSides = 6, PreparationDamageTag = "psychic",
                OnHitStatusId = "restrained", OnHitSaveAbility = "constitution", OnHitStatusDurationTu = 60, OnHitCooldownTu = 120,
            };
            owner.EquipmentRitualState = new BattleEquipmentRitualState
            {
                Phase = BattleEquipmentRitualPhase.Active, Token = "equipment_ritual:test:1",
                SourceEquipmentInstanceId = ritualInstanceId, BindingId = ritualBindingId,
                Profile = profile, SummonUnitId = summon.unit_id,
                ExpiresAtTu = 300, PreparationExpiresAtTu = -1, NextOnHitSaveAtTu = 120, FrozenOnHitSaveDc = 16,
            };
            var command = new BattleCommand { command_type = "skill", unit_id = summon.unit_id,
                skill_id = skill.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
                target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord() };
            using var scores = new BattleAiScoreService(); scores.Setup(runtime.GetDamageResolver());
            var context = new BattleAiContext();
            context.ResetForDecision(state, summon, runtime.GetGridService(), null, skills, false, basicAttackSkillId: basicAttackId);
            var baseline = runtime.PreviewCommand(command);
            _test.True(baseline.allowed, "The production tentacle attack is canonically legal.");
            var baseScore = scores.BuildSkillScoreInput(context, skill, command, baseline, skill.CombatProfile.EffectDefinitions);
            owner.EquipmentRitualState.PreparationExpiresAtTu = 80;
            owner.EquipmentRitualState.NextOnHitSaveAtTu = 0;
            var guard = new BattleAiMutationGuard(); guard.Capture(context);
            var prepared = runtime.PreviewCommand(command);
            var preparedScore = scores.BuildSkillScoreInput(context, skill, command, prepared, skill.CombatProfile.EffectDefinitions);
            var row = prepared.RitualAttackPreview?.Targets.FirstOrDefault();
            _test.True(row != null && row.PreparationExpectedHpDamage > 0, "Canonical preview includes the prepared psychic rider.");
            _test.True(row != null && row.OnHitStatusProbabilityBasisPoints > 0, "Canonical save probability includes the available restraint rider.");
            _test.True(preparedScore.estimated_enemy_damage > baseScore.estimated_enemy_damage, "AI values the same prepared damage facts.");
            _test.True(preparedScore.estimated_control_probability_basis_points > baseScore.estimated_control_probability_basis_points,
                "AI values the same on-hit control probability.");
            _test.Eq(guard.ValidateTyped(context).Count, 0, "Preview and AI do not mutate owner preparation, cooldown, units or RNG owners.");
            _test.True(BattleEquipmentRitualAttackPreviewRules.Capture(state, summon, target, 0, basicAttackId).Preparation == null,
                "The global basic attack cannot consume another authored ordinary attack's preparation.");
            var resolver = new RitualHitResolver();
            runtime.ConfigureDamageResolverForTests(resolver);
            runtime.ConfigureHitResolverForTests(new FixedHitResolver());
            target.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
            target.SetCurrentHp(1000);
            using var batch = runtime.IssueCommand(command);
            _test.Eq(owner.EquipmentRitualState.PreparationExpiresAtTu, -1,
                "The real tentacle execution commits and consumes preparation before resolving its hit.");
            _test.Eq(resolver.PreparedHpDamage, 18, "The prepared 3D6 is a separate canonical psychic segment after the ordinary hit.");
            _test.True(target.GetCurrentHp() <= 982, "The successful tentacle hit applies the prepared 3D6 psychic damage.");
            _test.Eq(owner.EquipmentRitualState.NextOnHitSaveAtTu, 120,
                "The real tentacle hit starts the frozen Con rider cooldown.");
            _test.True(target.HasStatusEffect("restrained"), "A failed Con save applies the real restrained status.");
            owner.EquipmentRitualState.PreparationExpiresAtTu = 0;
            owner.EquipmentRitualState.NextOnHitSaveAtTu = 120;
            var unavailable = BattleEquipmentRitualAttackPreviewRules.Capture(state, summon, target, 0, skill.SkillId);
            _test.True(unavailable.Preparation == null && unavailable.OnHitStatus == null, "Exact expiry and cooldown suppress both preview riders.");
            _test.True(BattleEquipmentRitualAttackPreviewRules.Capture(state, summon, target, 300, skill.SkillId).Preparation == null,
                "Ended rituals never advertise preparation.");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
        RequestTestExit(_test.Finish("Equipment ritual preview regression"));
    }

    private partial class RitualHitResolver : FixedHitMaxDamageResolver
    {
        internal int PreparedHpDamage;
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target,
            IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
        {
            var list = effects.ToArray();
            var result = base.ResolveEffects(source, target, list, context.WithSaveRollOverrides(new[] { 1 }));
            if (list.Any(effect => effect.EffectKind == BattleEffectKind.Damage && effect.DamageTag == "psychic"))
                PreparedHpDamage += result.HpDamage;
            return result;
        }
    }
}
