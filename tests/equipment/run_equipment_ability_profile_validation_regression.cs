using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_ability_profile_validation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => Run();

    private void Run()
    {
        try
        {
            TestBattleResourceProfiles();
            TestChargeFamilies();
            TestTemporarySkillProfiles();
            TestMovementAttackProfiles();
            TestStealthProfiles();
            TestRetaliationProfiles();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Equipment ability profile validation regression"));
    }

    private void TestBattleResourceProfiles()
    {
        AssertSectionValid(Binding(resourceProfiles: new[] { ResourceProfile() }, grants: new[] { Grant() }),
            "EQA_BATTLE_RESOURCE_INVALID", "A complete battle-resource profile is accepted.");
        AssertSectionInvalid(Binding(resourceProfiles: new EquipmentBattleResourceProfileImportModel[] { null }),
            "EQA_BATTLE_RESOURCE_INVALID", "Null resource profiles are rejected.");

        var profileCases = new (string Label, EquipmentBattleResourceProfileImportModel Profile)[]
        {
            ("blank id", ResourceProfile(profileId: "")),
            ("blank pool", ResourceProfile(poolId: "")),
            ("blank set", ResourceProfile(gearSetId: "")),
            ("blank display", ResourceProfile(displayName: "")),
            ("zero capacity", ResourceProfile(capacity: 0)),
            ("negative initial", ResourceProfile(initial: -1)),
            ("initial above capacity", ResourceProfile(initial: 7)),
            ("zero gain", ResourceProfile(gain: 0)),
            ("zero gain cooldown", ResourceProfile(gainCooldown: 0)),
            ("blank form trait", ResourceProfile(formTrait: "")),
            ("unknown form trait", ResourceProfile(formTrait: "trait.missing")),
            ("blank form status", ResourceProfile(formStatus: "")),
            ("unknown form status", ResourceProfile(formStatus: "status.missing")),
            ("blank immunity status", ResourceProfile(immunityStatus: "")),
            ("unknown immunity status", ResourceProfile(immunityStatus: "status.missing")),
            ("zero form duration", ResourceProfile(formDuration: 0)),
            ("zero cooling duration", ResourceProfile(coolingDuration: 0)),
            ("negative cost reduction", ResourceProfile(costReduction: -1)),
            ("zero minimum cost", ResourceProfile(minimumCost: 0)),
            ("minimum cost above capacity", ResourceProfile(minimumCost: 7)),
            ("negative AC", ResourceProfile(armorBonus: -1)),
            ("negative attack", ResourceProfile(attackBonus: -1)),
            ("zero temporary HP", ResourceProfile(tempHp: 0)),
            ("empty actions", ResourceProfile(actions: Array.Empty<EquipmentBattleResourceActionImportModel>())),
        };
        foreach (var value in profileCases)
            AssertSectionInvalid(Binding(resourceProfiles: new[] { value.Profile }, grants: new[] { Grant() }),
                "EQA_BATTLE_RESOURCE_INVALID", $"Resource profile rejects {value.Label}.");
        AssertSectionInvalid(Binding(resourceProfiles: new[] { ResourceProfile(), ResourceProfile() }, grants: new[] { Grant() }),
            "EQA_BATTLE_RESOURCE_INVALID", "Duplicate resource profile and pool ids are rejected.");

        var actionCases = new (string Label, EquipmentBattleResourceActionImportModel Action)[]
        {
            ("unknown kind", ResourceAction(kind: "unknown")),
            ("missing grant id", ResourceAction(grantId: "")),
            ("unknown required trait", ResourceAction(requiredTrait: "trait.missing")),
            ("negative cost", ResourceAction(cost: -1)),
            ("cost above capacity", ResourceAction(cost: 7)),
            ("negative gain", ResourceAction(gain: -1)),
            ("negative cooldown", ResourceAction(cooldown: -1)),
            ("negative amount", ResourceAction(amount: -1)),
            ("negative duration", ResourceAction(duration: -1)),
            ("negative range", ResourceAction(range: -1)),
            ("negative move bonus", ResourceAction(moveBonus: -1)),
            ("gain with cost", ResourceAction(cost: 1)),
            ("gain without gain", ResourceAction(gain: 0)),
        };
        foreach (var value in actionCases)
            AssertSectionInvalid(Binding(resourceProfiles: new[] { ResourceProfile(actions: new[] { value.Action }) }, grants: new[] { Grant() }),
                "EQA_BATTLE_RESOURCE_INVALID", $"Resource action rejects {value.Label}.");
        AssertSectionInvalid(Binding(resourceProfiles: new[] { ResourceProfile() }, grants: Array.Empty<EquipmentGrantedActionImportModel>()),
            "EQA_BATTLE_RESOURCE_INVALID", "Resource actions require a matching grant.");
        AssertSectionInvalid(Binding(resourceProfiles: new[] { ResourceProfile() }, grants: new[] { Grant(), Grant() }),
            "EQA_BATTLE_RESOURCE_INVALID", "Resource actions reject ambiguous grants.");
        AssertSectionInvalid(Binding(resourceProfiles: new[] { ResourceProfile() }, grants: new[] { Grant(kind: "world") }),
            "EQA_BATTLE_RESOURCE_INVALID", "Resource actions require skill grants.");
        AssertSectionInvalid(Binding(resourceProfiles: new[] { ResourceProfile() }, grants: new[] { Grant(level: 2) }),
            "EQA_BATTLE_RESOURCE_INVALID", "Resource actions require level-one grants.");
        AssertSectionInvalid(Binding(resourceProfiles: new[] { ResourceProfile() }, grants: new[] { Grant(skillId: "skill.missing") }),
            "EQA_BATTLE_RESOURCE_INVALID", "Resource actions require a known skill.");
        AssertSectionInvalid(Binding(resourceProfiles: new[] { ResourceProfile() }, grants: new[] { Grant(skillId: "skill.cast") }),
            "EQA_BATTLE_RESOURCE_INVALID", "Resource actions reject casting-time skills.");

        AssertSectionValid(Binding(resourceProfiles: new[] { ResourceProfile(actions: new[] {
            ResourceAction(kind: "temporary_hit_points", cost: 1, gain: 0, amount: 5, duration: 10) }) }, grants: new[] { Grant() }),
            "EQA_BATTLE_RESOURCE_INVALID", "Temporary-HP resource actions are accepted.");
        AssertSectionValid(Binding(resourceProfiles: new[] { ResourceProfile(actions: new[] {
            ResourceAction(kind: "movement_preparation", cost: 1, gain: 0, moveBonus: 1) }) }, grants: new[] { Grant() }),
            "EQA_BATTLE_RESOURCE_INVALID", "Movement-preparation resource actions are accepted.");
        AssertSectionValid(Binding(resourceProfiles: new[] { ResourceProfile(actions: new[] {
            ResourceAction(kind: "overdrive", cost: 1, gain: 0) }) }, grants: new[] { Grant(owner: "gear_set_battle", period: "per_battle", uses: 1) }),
            "EQA_BATTLE_RESOURCE_INVALID", "Bounded gear-set overdrive actions are accepted.");
    }

    private void TestChargeFamilies()
    {
        AssertSectionValid(Binding(charges: new[] { Charge() }), "EQA_CHARGE_PROFILE_INVALID", "A complete charge profile is accepted.");
        var chargeCases = new[]
        {
            Charge(profileId: ""), Charge(poolId: ""), Charge(capacity: 0), Charge(initial: -1), Charge(initial: 4),
            Charge(moveDistance: -1), Charge(moveCooldown: -1), Charge(moveDistance: 1, moveCooldown: 0),
            Charge(absorbChance: -1), Charge(absorbChance: 10001), Charge(gainOnDamage: true, incomingTag: "unknown"),
            Charge(allowsDischarge: true, dischargeCount: 0, dischargeSides: 6, dischargeTag: "fire"),
            Charge(allowsDischarge: true, dischargeCount: 1, dischargeSides: 1, dischargeTag: "fire"),
            Charge(allowsDischarge: true, dischargeCount: 1, dischargeSides: 6, dischargeTag: "unknown"),
        };
        foreach (var value in chargeCases)
            AssertSectionInvalid(Binding(charges: new[] { value }), "EQA_CHARGE_PROFILE_INVALID", "Invalid charge profile is rejected.");
        AssertSectionInvalid(Binding(charges: new[] { Charge(), Charge() }), "EQA_CHARGE_PROFILE_INVALID", "Duplicate charge profiles are rejected.");

        AssertSectionValid(Binding(meleeBursts: new[] { MeleeBurst() }), "EQA_CHARGE_PROFILE_INVALID", "A limited melee burst is accepted.");
        foreach (var value in new[] { MeleeBurst(id: ""), MeleeBurst(tag: "unknown"), MeleeBurst(count: 0),
            MeleeBurst(sides: 1), MeleeBurst(usageKey: ""), MeleeBurst(period: "unknown"), MeleeBurst(maxUses: 0) })
            AssertSectionInvalid(Binding(meleeBursts: new[] { value }), "EQA_CHARGE_PROFILE_INVALID", "Invalid melee burst is rejected.");

        AssertSectionValid(Binding(resonances: new[] { Resonance() }), "EQA_CHARGE_PROFILE_INVALID", "A complete damage resonance is accepted.");
        foreach (var value in new[] { Resonance(id: ""), Resonance(tag: "unknown"), Resonance(parentTag: "unknown"),
            Resonance(count: 0), Resonance(sides: 1), Resonance(environment: "") })
            AssertSectionInvalid(Binding(resonances: new[] { value }), "EQA_CHARGE_PROFILE_INVALID", "Invalid damage resonance is rejected.");

        AssertSectionValid(Binding(temporal: new[] { Temporal() }), "EQA_CHARGE_PROFILE_INVALID", "A complete temporal profile is accepted.");
        foreach (var value in new[] { Temporal(id: ""), Temporal(progress: -1), Temporal(preparedMove: -1),
            Temporal(capacityBonus: -1), Temporal(refillSkill: "skill.test", refillPool: ""),
            Temporal(preparedSkill: "skill.test", preparedMove: 0),
            Temporal(auraRadius: 1, auraCount: 0, auraSides: 6, auraTag: "fire", auraInterval: 5),
            Temporal(auraRadius: 1, auraCount: 1, auraSides: 6, auraTag: "unknown", auraInterval: 5),
            Temporal(auraRadius: 1, auraCount: 1, auraSides: 6, auraTag: "fire", auraInterval: 0) })
            AssertSectionInvalid(Binding(temporal: new[] { value }), "EQA_CHARGE_PROFILE_INVALID", "Invalid temporal profile is rejected.");

        AssertSectionValid(Binding(exploration: new[] { Exploration() }), "EQA_CHARGE_PROFILE_INVALID", "A supported ability-check modifier is accepted.");
        AssertSectionValid(Binding(exploration: new[] { Exploration(kind: "weather_forecast", check: "", bonus: 0, replacement: "") }),
            "EQA_CHARGE_PROFILE_INVALID", "A payload-free weather forecast is accepted.");
        foreach (var value in new[] { Exploration(id: ""), Exploration(kind: "unknown"), Exploration(bonus: 0),
            Exploration(check: "unknown"), Exploration(replacement: " "),
            Exploration(kind: "weather_forecast", check: "perception", bonus: 1) })
            AssertSectionInvalid(Binding(exploration: new[] { value }), "EQA_CHARGE_PROFILE_INVALID", "Invalid exploration modifier is rejected.");

        AssertSectionValid(Binding(saveModifiers: new[] { SaveModifier() }), "EQA_CHARGE_PROFILE_INVALID", "A bounded save modifier is accepted.");
        AssertSectionValid(Binding(saveModifiers: new[] { SaveModifier(advantage: false, reroll: true, period: "per_battle", maxUses: 1) }),
            "EQA_CHARGE_PROFILE_INVALID", "A limited failure reroll is accepted.");
        AssertSectionInvalid(Binding(saveModifiers: new EquipmentSaveModifierImportModel[] { null }),
            "EQA_CHARGE_PROFILE_INVALID", "Null save modifiers are rejected.");
        foreach (var value in new[] { SaveModifier(id: ""), SaveModifier(team: "unknown"),
            SaveModifier(advantage: true, reroll: true), SaveModifier(priority: -1), SaveModifier(period: "unknown"),
            SaveModifier(period: "", maxUses: -1), SaveModifier(advantage: false, reroll: true),
            SaveModifier(damageTags: new[] { "unknown" }), SaveModifier(saveTags: new[] { "" }),
            SaveModifier(saveTags: new[] { "poison", "poison" }), SaveModifier(saveTags: new[] { "unknown" }) })
            AssertSectionInvalid(Binding(saveModifiers: new[] { value }), "EQA_CHARGE_PROFILE_INVALID", "Invalid save modifier is rejected.");
    }

    private void TestTemporarySkillProfiles()
    {
        AssertTemporaryValid(SafeTemporarySkill("skill.safe"), "A supported spell can be observed temporarily.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad"), "Missing combat profiles are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", skillType: "passive",
            combatProfile: SafeCombat("skill.bad")), "Passive skills are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", learnSource: "internal",
            combatProfile: SafeCombat("skill.bad")), "Internal skills are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", runtimeBehaviorKind: SkillRuntimeBehaviorKind.DoomShift,
            combatProfile: SafeCombat("skill.bad")), "Special runtime behaviors are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("skill.bad", effects: new[] { SafeEffect() })),
            "Non-spell delivery is rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("skill.bad", effects: new[] { SafeEffect() },
                deliveryCategories: new StringName[] { "spell" }, castVariants: new[] {
                    TestSkillDefinitionProjection.BuildCastVariant("variant", 1, new[] { SafeEffect() }) })),
            "Cast variants are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("skill.bad", effects: new[] { SafeEffect() },
                deliveryCategories: new StringName[] { "spell" }, requiredWeaponFamilies: new StringName[] { "sword" })),
            "Weapon requirements are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("skill.bad", effects: new[] { SafeEffect() },
                deliveryCategories: new StringName[] { "spell" }, requiresEquippedShield: true)),
            "Shield requirements are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("skill.bad", effects: new[] { SafeEffect() },
                deliveryCategories: new StringName[] { "spell" }, specialResolutionProfileId: "special")),
            "Special resolution profiles are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("skill.bad", effects: new[] { SafeEffect() },
                deliveryCategories: new StringName[] { "spell" }, targetMode: "unknown")),
            "Unknown target modes are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("skill.bad", effects: new[] { SafeEffect() },
                deliveryCategories: new StringName[] { "spell" }, targetSelectionMode: "unknown")),
            "Unknown selection modes are rejected.");
        AssertTemporaryInvalid(TestSkillDefinitionProjection.BuildSkill("skill.bad", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("skill.bad", deliveryCategories: new StringName[] { "spell" })),
            "Effect-free temporary spells are rejected.");
        AssertTemporaryInvalid(SkillWithEffect("skill.bad", TestSkillDefinitionProjection.BuildEffect("heal",
            payload: EmptyCombatEffectPayloadDefinition.Instance)), "Unsupported effect types are rejected.");
        AssertTemporaryInvalid(SkillWithEffect("skill.bad", TestSkillDefinitionProjection.BuildEffect("damage",
            payload: EmptyCombatEffectPayloadDefinition.Instance, requiresWeapon: true)), "Weapon effects are rejected.");
        AssertTemporaryInvalid(SkillWithEffect("skill.bad", TestSkillDefinitionProjection.BuildEffect("damage",
            payload: EmptyCombatEffectPayloadDefinition.Instance, chainDamage: new CombatChainDamageDefinition(1, 1, 0))),
            "Chain behavior is rejected.");
        AssertTemporaryInvalid(SkillWithEffect("skill.bad", TestSkillDefinitionProjection.BuildEffect("forced_move",
            payload: EmptyCombatEffectPayloadDefinition.Instance, forcedMoveMode: "pull", forcedMoveDistance: 1)),
            "Non-blink movement behavior is rejected.");
        AssertTemporaryInvalid(SkillWithEffect("skill.bad", TestSkillDefinitionProjection.BuildEffect("status",
            payload: EmptyCombatEffectPayloadDefinition.Instance, skipTurn: true)), "Action-control effects are rejected.");
        AssertTemporaryInvalid(SkillWithEffect("skill.bad", TestSkillDefinitionProjection.BuildEffect("damage",
            payload: EmptyCombatEffectPayloadDefinition.Instance, triggerCondition: "after_hit")),
            "Triggered effects are rejected.");
        AssertTemporaryInvalid(SkillWithEffect("skill.bad", TestSkillDefinitionProjection.BuildEffect("status",
            statusId: "status.missing", payload: EmptyCombatEffectPayloadDefinition.Instance)),
            "Undeclared status ids are rejected.");

        var invalidProfileErrors = new List<string>();
        EquipmentAbilityBindingValidator.ValidateTemporarySkillProfiles(
            Binding(temporarySkills: new EquipmentTemporarySkillProfileImportModel[] { null }), Context(), invalidProfileErrors);
        AssertCode(invalidProfileErrors, "EQA_TEMPORARY_SKILL_PROFILE_INVALID", "Null temporary-skill profiles are rejected.");
        var duplicateErrors = new List<string>();
        EquipmentAbilityBindingValidator.ValidateTemporarySkillProfiles(
            Binding(temporarySkills: new[] { TemporaryProfile(), TemporaryProfile() }), Context(), duplicateErrors);
        AssertCode(duplicateErrors, "EQA_TEMPORARY_SKILL_PROFILE_INVALID", "Duplicate temporary-skill profile ids are rejected.");
    }

    private void TestMovementAttackProfiles()
    {
        AssertSectionValid(Binding(movementAttacks: new[] { MovementAttack() }), "EQA_MOVEMENT_ATTACK_INVALID",
            "A complete movement-attack profile is accepted.");
        AssertSectionInvalid(Binding(movementAttacks: new EquipmentMovementAttackProfileImportModel[] { null }),
            "EQA_MOVEMENT_ATTACK_INVALID", "Null movement-attack profiles are rejected.");
        foreach (var value in new[] { MovementAttack(id: ""), MovementAttack(group: ""), MovementAttack(minSteps: -1),
            MovementAttack(minSteps: 4), MovementAttack(agility: -1), MovementAttack(agility: 11),
            MovementAttack(maxFollowups: -1), MovementAttack(maxFollowups: 11), MovementAttack(maxMove: -1), MovementAttack(maxMove: 4),
            MovementAttack(minSteps: 0), MovementAttack(diceSides: 1), MovementAttack(diceSides: 101), MovementAttack(tag: "unknown"),
            MovementAttack(steps: new[] { Step(2, 1) }), MovementAttack(steps: new[] { Step(1, 0) }),
            MovementAttack(steps: new[] { Step(1, 1), Step(1, 2) }), MovementAttack(requiredStatus: "status.missing"),
            MovementAttack(locked: true, requiredStatus: ""), MovementAttack(bleedId: " "),
            MovementAttack(bleedId: "status.test"), MovementAttack(bleedStraight: 1) })
            AssertSectionInvalid(Binding(movementAttacks: new[] { value }), "EQA_MOVEMENT_ATTACK_INVALID",
                "Invalid movement-attack profile is rejected.");
        AssertSectionInvalid(Binding(movementAttacks: new[] { MovementAttack(), MovementAttack() }),
            "EQA_MOVEMENT_ATTACK_INVALID", "Duplicate movement-attack profile ids are rejected.");
        AssertSectionValid(Binding(movementAttacks: new[] { MovementAttack(steps: Array.Empty<EquipmentAbilityAmbushLevelStepImportModel>(),
            minSteps: 0, diceSides: 0, tag: "", sideStep: "skill.followup", maxMove: 1) }),
            "EQA_MOVEMENT_ATTACK_INVALID", "A non-damage side-step profile is accepted.");
        AssertSectionInvalid(Binding(movementAttacks: new[] { MovementAttack(steps: Array.Empty<EquipmentAbilityAmbushLevelStepImportModel>(),
            minSteps: 0, diceSides: 0, tag: "") }), "EQA_MOVEMENT_ATTACK_INVALID",
            "Non-damage profiles require a followup.");
    }

    private void TestStealthProfiles()
    {
        AssertSectionValid(Binding(stealth: new[] { Stealth() }), "EQA_STEALTH_PROFILE_INVALID", "A neutral stealth profile is accepted.");
        AssertSectionValid(Binding(stealth: new[] { Stealth(operation: "bonus_step", usageGroup: "step",
            bonusStep: new EquipmentBonusStepImportModel { max_distance = 1, cooldown_tu = 5 } ) }),
            "EQA_STEALTH_PROFILE_INVALID", "A bounded bonus-step profile is accepted.");
        AssertSectionInvalid(Binding(stealth: new EquipmentStealthProfileImportModel[] { null }),
            "EQA_STEALTH_PROFILE_INVALID", "Null stealth profiles are rejected.");
        foreach (var value in new[] { Stealth(id: ""), Stealth(operation: "unknown"), Stealth(duration: -1),
            Stealth(radius: -1), Stealth(perception: -1), Stealth(apOverride: -2), Stealth(rearBonus: -1),
            Stealth(hpPercent: -1), Stealth(hpPercent: 101), Stealth(once: true),
            Stealth(operation: "hide"), Stealth(operation: "hide", skillId: "skill.missing", duration: 5),
            Stealth(block: true), Stealth(ordinary: true, skillId: "skill.test"), Stealth(ends: true),
            Stealth(observedLanding: true), Stealth(operation: "see_invisible", skillId: "skill.test", duration: 5),
            Stealth(apOverride: 0), Stealth(operation: "smoke_hide", skillId: "skill.test", duration: 5, smokeDuration: 0),
            Stealth(smokeDuration: 5), Stealth(smokeSubgroup: "sub"), Stealth(ignoreSmokeGroup: "group", operation: "hide"),
            Stealth(operation: "bonus_step", usageGroup: "step", bonusStep: new EquipmentBonusStepImportModel()) })
            AssertSectionInvalid(Binding(stealth: new[] { value }), "EQA_STEALTH_PROFILE_INVALID", "Invalid stealth profile is rejected.");
        AssertSectionInvalid(Binding(stealth: new[] { Stealth(), Stealth() }), "EQA_STEALTH_PROFILE_INVALID",
            "Duplicate stealth profile ids are rejected.");
    }

    private void TestRetaliationProfiles()
    {
        AssertSectionValid(Binding(retaliations: new[] { Retaliation() }), "EQA_RETALIATION_INVALID",
            "A cooldown-backed retaliation is accepted.");
        AssertSectionValid(Binding(retaliations: new[] { Retaliation(period: "per_battle", usageKey: "retaliate", maxUses: 1, cooldown: 0) }),
            "EQA_RETALIATION_INVALID", "A ledger-backed retaliation is accepted.");
        AssertSectionInvalid(Binding(retaliations: null), "EQA_RETALIATION_LIST_MISSING", "Null retaliation lists are rejected.");
        AssertSectionInvalid(Binding(retaliations: new EquipmentRetaliationImportModel[] { null }), "EQA_RETALIATION_NULL", "Null retaliation entries are rejected.");
        foreach (var value in new[] { Retaliation(id: ""), Retaliation(group: ""), Retaliation(priority: -1),
            Retaliation(melee: false), Retaliation(radius: 0), Retaliation(team: "ally"), Retaliation(count: 0),
            Retaliation(count: 65), Retaliation(sides: 1), Retaliation(count: 64, sides: 1000), Retaliation(tag: "unknown"),
            Retaliation(period: "unknown"), Retaliation(cooldown: 0), Retaliation(period: "per_battle", usageKey: "", maxUses: 1, cooldown: 0),
            Retaliation(period: "per_battle", usageKey: "retaliate", maxUses: 0, cooldown: 0) })
            AssertSectionInvalid(Binding(retaliations: new[] { value }), "EQA_RETALIATION_INVALID", "Invalid retaliation is rejected.");
        AssertSectionInvalid(Binding(retaliations: new[] { Retaliation(bypassTrait: "trait.missing") }),
            "EQA_REFERENCE_UNKNOWN_RETALIATION_BYPASS_TRAIT", "Unknown retaliation bypass traits are rejected.");

        AssertSectionValid(Binding(attackRetaliations: new[] { AttackRetaliation() }), "EQA_ATTACK_ATTEMPT_RETALIATION_INVALID",
            "A static-DC attack-attempt retaliation is accepted.");
        AssertSectionValid(Binding(attackRetaliations: new[] { AttackRetaliation(saveDc: 0, saveDcMode: "caster_spell",
            saveDcSource: "willpower", saveDcBonus: 1) }), "EQA_ATTACK_ATTEMPT_RETALIATION_INVALID",
            "A caster-DC attack-attempt retaliation is accepted.");
        AssertSectionInvalid(Binding(attackRetaliations: null), "EQA_ATTACK_ATTEMPT_RETALIATION_LIST_MISSING",
            "Null attack-attempt retaliation lists are rejected.");
        AssertSectionInvalid(Binding(attackRetaliations: new EquipmentAttackAttemptRetaliationImportModel[] { null }),
            "EQA_ATTACK_ATTEMPT_RETALIATION_NULL", "Null attack-attempt retaliation entries are rejected.");
        foreach (var value in new[] { AttackRetaliation(id: ""), AttackRetaliation(priority: -1), AttackRetaliation(radius: 0),
            AttackRetaliation(team: "ally"), AttackRetaliation(chance: 0), AttackRetaliation(chance: 10001),
            AttackRetaliation(cooldown: 0), AttackRetaliation(saveDc: 0), AttackRetaliation(saveDcMode: "unknown"),
            AttackRetaliation(saveAbility: "unknown"), AttackRetaliation(saveTag: "unknown"), AttackRetaliation(count: 0),
            AttackRetaliation(count: 65), AttackRetaliation(sides: 1), AttackRetaliation(tag: "unknown"),
            AttackRetaliation(half: false) })
            AssertSectionInvalid(Binding(attackRetaliations: new[] { value }), "EQA_ATTACK_ATTEMPT_RETALIATION_INVALID",
                "Invalid attack-attempt retaliation is rejected.");
    }

    private void AssertTemporaryValid(SkillDefinition skill, string message)
    {
        var context = Context(new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
        var errors = new List<string>();
        EquipmentAbilityBindingValidator.ValidateTemporarySkillProfiles(
            Binding(temporarySkills: new[] { TemporaryProfile(skill.SkillId.ToString()) }), context, errors);
        _test.True(!HasCode(errors, "EQA_TEMPORARY_SKILL_CATALOG_INVALID") && !HasCode(errors, "EQA_TEMPORARY_SKILL_PROFILE_INVALID"),
            $"{message} errors={string.Join(" | ", errors)}");
    }

    private void AssertTemporaryInvalid(SkillDefinition skill, string message)
    {
        var context = Context(new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
        var errors = new List<string>();
        EquipmentAbilityBindingValidator.ValidateTemporarySkillProfiles(
            Binding(temporarySkills: new[] { TemporaryProfile(skill.SkillId.ToString()) }), context, errors);
        AssertCode(errors, "EQA_TEMPORARY_SKILL_CATALOG_INVALID", message);
    }

    private void AssertSectionValid(EquipmentAbilityBindingImportModel binding, string code, string message)
    {
        IReadOnlyList<string> errors = Validate(binding);
        _test.True(!HasCode(errors, code), $"{message} errors={string.Join(" | ", errors)}");
    }

    private void AssertSectionInvalid(EquipmentAbilityBindingImportModel binding, string code, string message)
    {
        IReadOnlyList<string> errors = Validate(binding);
        AssertCode(errors, code, message);
    }

    private void AssertCode(IReadOnlyList<string> errors, string code, string message) =>
        _test.True(HasCode(errors, code), $"{message} expected={code} errors={string.Join(" | ", errors)}");

    private static bool HasCode(IEnumerable<string> errors, string code) =>
        errors.Any(error => error.StartsWith(code + " ", StringComparison.Ordinal));

    private static IReadOnlyList<string> Validate(EquipmentAbilityBindingImportModel binding)
    {
        var validator = new EquipmentAbilityBindingValidator(
            EquipmentAbilityBuiltInHandlerSpecs.BuildConditionSpecs(),
            EquipmentAbilityBuiltInHandlerSpecs.BuildActionSpecs(),
            EquipmentAbilityBuiltInHandlerSpecs.BuildTriggerTimingSpecs());
        var errors = new List<string>();
        validator.ValidateBinding(binding, Context(), new Dictionary<StringName, EquipmentAbilityBindingDefinition>(), errors);
        return errors;
    }

    private static EquipmentAbilityContentValidationContext Context(
        IReadOnlyDictionary<StringName, SkillDefinition> skills = null) => new()
    {
        KnownTraitIds = new HashSet<StringName> { "trait.binding", "trait.form" },
        KnownStatusIds = new HashSet<StringName> { "status.form", "status.test", "poisoned", "burning" },
        KnownSkillDefinitions = skills ?? Skills(),
        WindupSkillIds = new HashSet<StringName>(),
    };

    private static IReadOnlyDictionary<StringName, SkillDefinition> Skills() =>
        new Dictionary<StringName, SkillDefinition>
        {
            ["skill.test"] = TestSkillDefinitionProjection.BuildSkill("skill.test", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("skill.test")),
            ["skill.followup"] = TestSkillDefinitionProjection.BuildSkill("skill.followup", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("skill.followup")),
            ["skill.cast"] = TestSkillDefinitionProjection.BuildSkill("skill.cast", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("skill.cast", castingTimeTu: 60)),
        };

    private static EquipmentAbilityBindingImportModel Binding(
        IReadOnlyList<EquipmentBattleResourceProfileImportModel> resourceProfiles = null,
        IReadOnlyList<EquipmentGrantedActionImportModel> grants = null,
        IReadOnlyList<EquipmentChargeProfileImportModel> charges = null,
        IReadOnlyList<EquipmentMeleeBurstImportModel> meleeBursts = null,
        IReadOnlyList<EquipmentDamageResonanceImportModel> resonances = null,
        IReadOnlyList<EquipmentTemporalProfileImportModel> temporal = null,
        IReadOnlyList<EquipmentExplorationModifierImportModel> exploration = null,
        IReadOnlyList<EquipmentSaveModifierImportModel> saveModifiers = null,
        IReadOnlyList<EquipmentTemporarySkillProfileImportModel> temporarySkills = null,
        IReadOnlyList<EquipmentMovementAttackProfileImportModel> movementAttacks = null,
        IReadOnlyList<EquipmentStealthProfileImportModel> stealth = null,
        IReadOnlyList<EquipmentRetaliationImportModel> retaliations = null,
        IReadOnlyList<EquipmentAttackAttemptRetaliationImportModel> attackRetaliations = null) => new()
    {
        binding_id = "binding.test",
        trait_id = "trait.binding",
        override_mode = "add",
        allowed_source_kinds = new[] { "equipment_fixed" },
        battle_resource_profiles = resourceProfiles ?? Array.Empty<EquipmentBattleResourceProfileImportModel>(),
        granted_actions = grants ?? Array.Empty<EquipmentGrantedActionImportModel>(),
        charge_profiles = charges ?? Array.Empty<EquipmentChargeProfileImportModel>(),
        melee_bursts = meleeBursts ?? Array.Empty<EquipmentMeleeBurstImportModel>(),
        damage_resonances = resonances ?? Array.Empty<EquipmentDamageResonanceImportModel>(),
        temporal_profiles = temporal ?? Array.Empty<EquipmentTemporalProfileImportModel>(),
        exploration_modifiers = exploration ?? Array.Empty<EquipmentExplorationModifierImportModel>(),
        save_modifiers = saveModifiers ?? Array.Empty<EquipmentSaveModifierImportModel>(),
        temporary_skill_profiles = temporarySkills ?? Array.Empty<EquipmentTemporarySkillProfileImportModel>(),
        movement_attack_profiles = movementAttacks ?? Array.Empty<EquipmentMovementAttackProfileImportModel>(),
        stealth_profiles = stealth ?? Array.Empty<EquipmentStealthProfileImportModel>(),
        retaliations = retaliations,
        attack_attempt_retaliations = attackRetaliations,
    };

    private static EquipmentBattleResourceProfileImportModel ResourceProfile(
        string profileId = "resource", string poolId = "pool", string gearSetId = "set", string displayName = "Resource",
        int capacity = 6, int initial = 2, int gain = 1, int gainCooldown = 5,
        string formTrait = "trait.form", string formStatus = "status.form", string immunityStatus = "poisoned",
        int formDuration = 10, int coolingDuration = 5, int costReduction = 0, int minimumCost = 1,
        int armorBonus = 0, int attackBonus = 0, int tempHp = 1,
        IReadOnlyList<EquipmentBattleResourceActionImportModel> actions = null) => new()
    {
        profile_id = profileId, pool_id = poolId, gear_set_id = gearSetId, display_name = displayName,
        capacity = capacity, initial_amount = initial, gain_amount = gain, gain_cooldown_tu = gainCooldown,
        form_required_trait_id = formTrait, form_status_id = formStatus, form_status_immunity_id = immunityStatus,
        form_duration_tu = formDuration, cooling_duration_tu = coolingDuration, form_cost_reduction = costReduction,
        minimum_cost = minimumCost, form_armor_class_bonus = armorBonus, form_attack_bonus = attackBonus,
        form_temp_hp = tempHp, actions = actions ?? new[] { ResourceAction() },
    };

    private static EquipmentBattleResourceActionImportModel ResourceAction(
        string grantId = "grant.test", string kind = "gain", string requiredTrait = "trait.form",
        int cost = 0, int gain = 2, int cooldown = 0, int amount = 0, int duration = 0,
        int range = 0, int moveBonus = 0) => new()
    {
        granted_action_id = grantId, kind = kind, required_trait_id = requiredTrait,
        resource_cost = cost, gain_amount = gain, cooldown_tu = cooldown,
        amount = amount, duration_tu = duration, range = range, move_bonus = moveBonus,
    };

    private static EquipmentGrantedActionImportModel Grant(string kind = "skill", int level = 1,
        string skillId = "skill.test", string owner = "equipment_instance", string period = "", int uses = 0) => new()
    {
        granted_action_id = "grant.test", granted_kind = kind, skill_id = skillId, skill_level = level,
        usage_owner_kind = owner, usage_period_kind = period, max_uses_per_period = uses,
    };

    private static EquipmentChargeProfileImportModel Charge(string profileId = "charge", string poolId = "pool",
        int capacity = 3, int initial = 0, int moveDistance = 0, int moveCooldown = 0,
        string incomingTag = "fire", bool gainOnDamage = false, int absorbChance = 0,
        bool allowsDischarge = false, int dischargeCount = 0, int dischargeSides = 0, string dischargeTag = "") => new()
    {
        profile_id = profileId, pool_id = poolId, capacity = capacity, initial_tokens = initial,
        move_min_distance = moveDistance, move_cooldown_tu = moveCooldown, incoming_damage_tag = incomingTag,
        gain_on_hp_damage = gainOnDamage, absorb_chance_basis_points = absorbChance,
        allows_discharge = allowsDischarge, discharge_dice_count = dischargeCount,
        discharge_dice_sides = dischargeSides, discharge_damage_tag = dischargeTag,
    };

    private static EquipmentMeleeBurstImportModel MeleeBurst(string id = "burst", string tag = "fire",
        int count = 1, int sides = 6, string usageKey = "burst", string period = "per_battle", int maxUses = 1) => new()
    { modifier_id = id, damage_tag = tag, dice_count = count, dice_sides = sides,
        usage_key = usageKey, usage_period = period, max_uses = maxUses };

    private static EquipmentDamageResonanceImportModel Resonance(string id = "resonance", string parentTag = "fire",
        string tag = "freeze", int count = 1, int sides = 6, string environment = "storm") => new()
    { modifier_id = id, parent_damage_tag = parentTag, damage_tag = tag, dice_count = count,
        dice_sides = sides, environment_tag = environment };

    private static EquipmentTemporalProfileImportModel Temporal(string id = "temporal", int progress = 0,
        string refillPool = "", string refillSkill = "", string preparedSkill = "", int preparedMove = 0,
        int capacityBonus = 0, int auraRadius = 0, int auraCount = 0, int auraSides = 0,
        string auraTag = "", int auraInterval = 0) => new()
    { profile_id = id, initial_action_progress = progress, refill_charge_pool_id = refillPool,
        refill_on_skill_id = refillSkill, prepared_move_skill_id = preparedSkill, prepared_move_bonus = preparedMove,
        movement_capacity_bonus = capacityBonus, damage_aura_radius = auraRadius, damage_aura_dice_count = auraCount,
        damage_aura_dice_sides = auraSides, damage_aura_tag = auraTag, damage_aura_interval_tu = auraInterval };

    private static EquipmentExplorationModifierImportModel Exploration(string id = "explore",
        string kind = "ability_check_bonus", string check = "perception", int bonus = 1,
        string replacement = "group") => new()
    { modifier_id = id, kind = kind, check_kind = check, bonus = bonus, replacement_group_id = replacement };

    private static EquipmentSaveModifierImportModel SaveModifier(string id = "save", string team = "enemy",
        bool advantage = true, bool reroll = false, int priority = 0, string period = "", int maxUses = 0,
        IReadOnlyList<string> damageTags = null, IReadOnlyList<string> saveTags = null) => new()
    { modifier_id = id, source_team_filter = team, grant_advantage = advantage, reroll_on_failure = reroll,
        priority = priority, usage_period = period, max_uses = maxUses,
        required_damage_tags = damageTags ?? Array.Empty<string>(), required_save_tags = saveTags ?? Array.Empty<string>() };

    private static EquipmentTemporarySkillProfileImportModel TemporaryProfile(string skillId = "skill.safe") => new()
    { profile_id = "temporary", observation_radius = 5, observation_capacity = 1,
        allowed_skill_ids = new[] { skillId }, actions = Array.Empty<EquipmentTemporarySkillActionImportModel>() };

    private static SkillDefinition SafeTemporarySkill(string id) =>
        TestSkillDefinitionProjection.LoadSkillDefinition("mage_cinder_bolt", "temporary-skill validation baseline");

    private static SkillDefinition SkillWithEffect(string id, CombatEffectDefinition effect) =>
        TestSkillDefinitionProjection.BuildSkill(id, combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile(id, effects: new[] { effect },
                deliveryCategories: new StringName[] { "spell" }));

    private static CombatSkillDefinition SafeCombat(string id) =>
        TestSkillDefinitionProjection.BuildCombatProfile(id, effects: new[] { SafeEffect() },
            deliveryCategories: new StringName[] { "spell" });

    private static CombatEffectDefinition SafeEffect() => TestSkillDefinitionProjection.BuildEffect(
        "damage", payload: EmptyCombatEffectPayloadDefinition.Instance);

    private static EquipmentAbilityAmbushLevelStepImportModel Step(int level, int count) => new(level, count);

    private static EquipmentMovementAttackProfileImportModel MovementAttack(string id = "movement", string group = "group",
        int minSteps = 1, int diceSides = 6, int agility = 0, string tag = "physical_slash",
        string requiredStatus = "", bool locked = false, string bleedId = "", int bleedStraight = 0,
        int maxFollowups = 0, int maxMove = 0, string sideStep = "",
        IReadOnlyList<EquipmentAbilityAmbushLevelStepImportModel> steps = null) => new()
    { profile_id = id, group_id = group, min_steps = minSteps, dice_sides = diceSides,
        agility_modifier_multiplier = agility, damage_tag = tag, required_status_id = requiredStatus,
        allow_locked_movement = locked, bleed_status_id = bleedId, bleed_straight_steps = bleedStraight,
        max_followups = maxFollowups, max_bonus_move_distance = maxMove, side_step_skill_id = sideStep,
        level_dice_steps = steps ?? new[] { Step(1, 1) } };

    private static EquipmentStealthProfileImportModel Stealth(string id = "stealth", string operation = "none",
        string skillId = "", int duration = 0, int radius = 0, int perception = 0, int apOverride = -1,
        int rearBonus = 0, int hpPercent = 0, bool once = false, string usageGroup = "", bool block = false,
        bool ordinary = false, bool ends = false, bool observedLanding = false, int smokeDuration = 0,
        string smokeSubgroup = "", string ignoreSmokeGroup = "", EquipmentBonusStepImportModel bonusStep = null) => new()
    { profile_id = id, operation = operation, skill_id = skillId, duration_tu = duration, radius = radius,
        perception_penalty = perception, ap_cost_override = apOverride, rear_attack_bonus = rearBonus,
        target_hp_percent_exclusive = hpPercent, once_per_accepted_action = once, usage_group_id = usageGroup,
        block_while_effect_active = block, ordinary_execution = ordinary, ends_after_next_action = ends,
        require_observed_landing = observedLanding, smoke_duration_tu = smokeDuration,
        smoke_subgroup_id = smokeSubgroup, ignore_own_smoke_group_id = ignoreSmokeGroup, bonus_step = bonusStep };

    private static EquipmentRetaliationImportModel Retaliation(string id = "retaliation", string group = "group",
        int priority = 0, bool melee = true, int radius = 1, string team = "enemy", int count = 1, int sides = 6,
        string tag = "fire", string period = "", string usageKey = "", int maxUses = 0, int cooldown = 5,
        string bypassTrait = "") => new()
    { reaction_id = id, replacement_group_id = group, priority = priority, requires_melee_hit = melee,
        radius = radius, target_team_filter = team, damage_dice_count = count, damage_dice_sides = sides,
        damage_tag = tag, usage_period_kind = period, usage_key = usageKey, max_uses_per_period = maxUses,
        target_cooldown_tu = cooldown, mitigation_bypass_required_trait_id = bypassTrait };

    private static EquipmentAttackAttemptRetaliationImportModel AttackRetaliation(string id = "attempt",
        int priority = 0, int radius = 1, string team = "enemy", int chance = 10000, int cooldown = 5,
        int saveDc = 12, string saveDcMode = "static", string saveDcSource = "", int saveDcBonus = 0,
        string saveAbility = "willpower", string saveTag = "willpower", int count = 1, int sides = 6,
        string tag = "fire", bool half = true) => new()
    { reaction_id = id, priority = priority, radius = radius, target_team_filter = team,
        chance_basis_points = chance, target_cooldown_tu = cooldown, save_dc = saveDc,
        save_dc_mode = saveDcMode, save_dc_source_ability = saveDcSource, save_dc_bonus = saveDcBonus,
        save_ability = saveAbility, save_tag = saveTag, damage_dice_count = count,
        damage_dice_sides = sides, damage_tag = tag, half_damage_on_save_success = half };
}
