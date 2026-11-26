using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_skill_effect_validation_edges_regression : LifecycleTestSceneTree
{
    private const string SkillId = "skill_validation_fixture";
    private const string EffectPath = "combat_profile.effect_defs[0]";
    private readonly TestHarness _test = new();
    private readonly SkillDefinitionCombatProfileValidator _validator = new(
        new SkillDefinitionDamageEffectValidator(), new SkillDefinitionExecuteEffectValidator()
    );

    public override void _Initialize()
    {
        try
        {
            TestSaveFailureFollowUpHasOneOwner();
            TestWeightedOutcomeInheritsItsSavingThrow();
            TestStatusTickAdvanceCannotAddNewDamage();
            TestRecoveryPayloadStaysWithItsEffectKind();
        }
        catch (Exception exception)
        {
            _test.Fail($"Skill effect validation edges threw: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Skill effect validation edges regression"));
        }
    }

    private void TestSaveFailureFollowUpHasOneOwner()
    {
        CombatEffectDefinition damage = TestSkillDefinitionProjection.BuildEffect(
            "damage", damageTag: "force", power: 4, saveAbility: "strength", saveDc: 12
        );
        CombatEffectDefinition pull = FollowUp("pull_toward_source");
        const string oneSave = "damage_save_failed requires exactly one damage save and one follow-up effect";
        const string direct = "damage_save_failed requires an ordinary single enemy direct-effect skill";
        const string noSecondSave = "damage_save_failed requires a forced push/pull without a second save";

        _test.False(ProfileErrors(new[] { damage, pull }).Any(error => error.Contains("damage_save_failed")),
            "An ordinary enemy direct-effect skill can trigger one pull on its damage save failure.");
        _test.False(ProfileErrors(new[] { damage, FollowUp("pull_toward_coord") }, targetMode: "ground", selection: "single_coord")
            .Any(error => error.Contains(direct)), "Ground-targeted pulls can resolve toward their authored coordinate.");
        AssertDiagnostic(ProfileErrors(new[] { damage, pull }, targetMode: "ground", selection: "single_coord"), direct);
        AssertDiagnostic(ProfileErrors(new[] { damage, pull }, selection: "multi_unit"), direct);
        AssertDiagnostic(ProfileErrors(new[] { damage, pull }, team: "ally"), direct);
        AssertDiagnostic(ProfileErrors(new[] { damage, pull }, resolution: "attack_roll"), direct);
        AssertDiagnostic(ProfileErrors(new[] { damage, pull }, special: "other_resolution"), direct);
        AssertDiagnostic(ProfileErrors(new[] { pull }), oneSave);
        AssertDiagnostic(ProfileErrors(new[] { damage, damage, pull }), oneSave);
        AssertDiagnostic(ProfileErrors(new[] { damage, pull, pull }), oneSave);
        AssertDiagnostic(ProfileErrors(new[]
        {
            TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "force", power: 4), pull,
        }), oneSave);
        AssertDiagnostic(ProfileErrors(new[]
        {
            TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "force", power: 4, saveAbility: "strength"), pull,
        }), oneSave);
        AssertDiagnostic(ProfileErrors(new[] { damage, FollowUp("jump") }), noSecondSave);
        AssertDiagnostic(ProfileErrors(new[] { damage, FollowUp("knockback", distance: 0) }), noSecondSave);
        AssertDiagnostic(ProfileErrors(new[] { damage, FollowUp("knockback", saveDc: 12) }), noSecondSave);
        AssertDiagnostic(ProfileErrors(new[] { damage, FollowUp("knockback", saveAbility: "strength") }), noSecondSave);
        AssertDiagnostic(ProfileErrors(new[] { damage, FollowUp("knockback", saveDcMode: "caster_spell") }), noSecondSave);
    }

    private void TestWeightedOutcomeInheritsItsSavingThrow()
    {
        CombatEffectDefinition status = Effect(
            "apply_status", status: "burning", duration: 20, payload: new StatusEffectPayloadDefinition()
        );
        var valid = new CombatWeightedStatusOutcomeDefinition("burn", 1, status);
        CombatEffectDefinition conflictingOutcome = Effect(
            "apply_status", status: "rooted", team: "ally", duration: 10,
            triggerCondition: "damage_applied", maxSkillLevel: 2, saveAbility: "strength",
            payload: new StatusEffectPayloadDefinition()
        );
        IReadOnlyList<string> validErrors = EffectErrors(Effect(
            "damage", power: 4, damageTag: "force", saveDc: 12, saveAbility: "strength", saveTag: "magic",
            categories: new StringName[] { "force_effect" },
            outcomes: new[] { valid }
        ));
        _test.Eq(validErrors.Count, 0,
            $"A status with no second save or target can inherit the parent damage save. {string.Join(" | ", validErrors)}");
        AssertDiagnostic(EffectErrors(Effect("damage", outcomes: new[] { valid })),
            "save_failure_status_outcomes requires save_dc");
        IReadOnlyList<string> malformed = EffectErrors(Effect("damage", outcomes: new[]
        {
            new CombatWeightedStatusOutcomeDefinition("burn", int.MaxValue, status),
            new CombatWeightedStatusOutcomeDefinition("burn", 1, conflictingOutcome),
            new CombatWeightedStatusOutcomeDefinition("no_status", -1, null),
            new CombatWeightedStatusOutcomeDefinition("wrong_kind", 1, Effect("heal")),
        }));
        AssertDiagnostic(malformed, "outcome_id burn is duplicated");
        AssertDiagnostic(malformed, "must inherit the already-resolved target");
        AssertDiagnostic(malformed, "cannot define an independent level window");
        AssertDiagnostic(malformed, "cannot define an independent trigger");
        AssertDiagnostic(malformed, "cannot define a nested save or failure outcome");
        AssertDiagnostic(malformed, "weight must be > 0");
        AssertDiagnostic(malformed, "status_effect must be non-null");
        AssertDiagnostic(malformed, "status_effect must be status or apply_status");
        AssertDiagnostic(malformed, "save_failure_status_outcomes total weight exceeds");
        AssertDiagnostic(EffectErrors(Effect("heal", outcomes: new[] { valid })),
            "save_failure_status_outcomes is only supported on damage effects");
    }

    private void TestStatusTickAdvanceCannotAddNewDamage()
    {
        const string source = "advance_status_ticks requires a source-scoped status";
        const string tickOnly = "advance_status_ticks cannot add base damage";
        const string gate = "advance_status_ticks requires its own status at one stack";
        var payload = new AdvanceStatusTicksEffectPayloadDefinition(2, 1, "spell");
        var valid = Effect("advance_status_ticks", status: "burning", requiredStatus: "burning", requiredStacks: 1, team: "enemy", payload: payload);
        IReadOnlyList<string> validErrors = EffectErrors(valid);
        foreach (string message in new[] { source, tickOnly, gate })
            _test.False(validErrors.Any(error => error.Contains(message)), $"The valid source-scoped tick advance satisfies '{message}'.");

        foreach (AdvanceStatusTicksEffectPayloadDefinition invalidPayload in new AdvanceStatusTicksEffectPayloadDefinition[]
        {
            new(0, 1, "spell"), new(33, 1, "spell"), new(2, 0, "spell"),
            new(2, 9, "spell"), new(2, 1, ""),
        })
            AssertDiagnostic(EffectErrors(Effect("advance_status_ticks", status: "burning", payload: invalidPayload)), source);
        AssertDiagnostic(EffectErrors(Effect("advance_status_ticks", status: "slowed", payload: payload)), source);
        AssertDiagnostic(EffectErrors(Effect("advance_status_ticks", status: "burning")), source);
        foreach (CombatEffectDefinition invalid in new[]
        {
            Effect("advance_status_ticks", power: 1, payload: payload),
            Effect("advance_status_ticks", diceCount: 1, payload: payload),
            Effect("advance_status_ticks", saveDc: 12, payload: payload),
            Effect("advance_status_ticks", saveAbility: "strength", payload: payload),
            Effect("advance_status_ticks", requiresWeapon: true, payload: payload),
            Effect("advance_status_ticks", addWeaponDice: true, payload: payload),
            Effect("advance_status_ticks", duration: 5, payload: payload),
            Effect("advance_status_ticks", tickInterval: 5, payload: payload),
            Effect("advance_status_ticks", damageTag: "fire", payload: payload),
            Effect("advance_status_ticks", ratio: 50, payload: payload),
        })
            AssertDiagnostic(EffectErrors(invalid), tickOnly);
        AssertDiagnostic(EffectErrors(Effect("advance_status_ticks", status: "burning", requiredStatus: "rooted", requiredStacks: 1, team: "enemy", payload: payload)), gate);
        AssertDiagnostic(EffectErrors(Effect("advance_status_ticks", status: "burning", requiredStatus: "burning", requiredStacks: 2, team: "enemy", payload: payload)), gate);
        AssertDiagnostic(EffectErrors(Effect("advance_status_ticks", status: "burning", requiredStatus: "burning", requiredStacks: 1, team: "ally", payload: payload)), gate);
    }

    private void TestRecoveryPayloadStaysWithItsEffectKind()
    {
        const string willpower = "heal_willpower_modifier_coefficient requires max-HP heal";
        const string cleanse = "cleanse_exact_status_ids requires cleanse_harmful";
        var explicitStatus = new StringName[] { "burning" };

        _test.False(EffectErrors(Effect("heal", maxHpHeal: 30, willpowerCoefficient: 50))
            .Any(error => error.Contains(willpower)), "Max-HP healing can use the optional Willpower coefficient.");
        AssertDiagnostic(EffectErrors(Effect("heal", maxHpHeal: 30, willpowerCoefficient: -1)), willpower);
        AssertDiagnostic(EffectErrors(Effect("heal", maxHpHeal: 30, willpowerCoefficient: 101)), willpower);
        AssertDiagnostic(EffectErrors(Effect("heal", willpowerCoefficient: 50)), willpower);
        AssertDiagnostic(EffectErrors(Effect("damage", maxHpHeal: 30, willpowerCoefficient: 50)), willpower);
        AssertDiagnostic(EffectErrors(Effect("heal", maxHpHeal: 30, willpowerCoefficient: 50, missingHpHeal: 10)), willpower);
        AssertDiagnostic(EffectErrors(Effect("heal", maxHpHeal: 30, willpowerCoefficient: 50, floorHeal: 10)), willpower);

        _test.False(EffectErrors(Effect("cleanse_harmful", cleanseIds: explicitStatus, cleanseExact: true))
            .Any(error => error.Contains(cleanse)), "A cleanse can name the exact statuses it removes.");
        AssertDiagnostic(EffectErrors(Effect("cleanse_harmful", cleanseExact: true)), cleanse);
        AssertDiagnostic(EffectErrors(Effect("cleanse_harmful", cleanseIds: explicitStatus, cleanseExact: true, cleanseMax: 1)), cleanse);
        AssertDiagnostic(EffectErrors(Effect("heal", cleanseIds: explicitStatus, cleanseExact: true)), cleanse);
        AssertDiagnostic(EffectErrors(Effect("cleanse_harmful", cleanseMax: -1)), "cleanse selector requires cleanse_harmful");
        AssertDiagnostic(EffectErrors(Effect("heal", cleanseMax: 1)), "cleanse selector requires cleanse_harmful");
        AssertDiagnostic(EffectErrors(Effect("heal", revivalOnly: true)), "heal_fatal_dead_only requires heal_fatal");
        AssertDiagnostic(EffectErrors(Effect("heal", dispelStatus: "burning")), "dispel_required_status_id is only supported on dispel_magic");
        AssertDiagnostic(EffectErrors(Effect("heal", dispelSaveTag: "magic")), "dispel_required_save_tag is only supported on dispel_magic");
    }

    private IReadOnlyList<string> ProfileErrors(
        IReadOnlyList<CombatEffectDefinition> effects,
        string targetMode = "unit",
        string selection = "single_unit",
        string team = "enemy",
        string resolution = "direct_effect",
        string special = ""
    )
    {
        var errors = new List<string>();
        _validator.AppendCombatProfileValidationErrors(errors, SkillId,
            TestSkillDefinitionProjection.BuildCombatProfile(SkillId, effects, targetMode, team,
                targetSelectionMode: selection, attackResolutionMode: resolution, specialResolutionProfileId: special));
        return errors;
    }

    private IReadOnlyList<string> EffectErrors(CombatEffectDefinition effect)
    {
        var errors = new List<string>();
        _validator.AppendEffectValidationErrors(errors, SkillId, effect, EffectPath);
        return errors;
    }

    private void AssertDiagnostic(IReadOnlyList<string> errors, string fragment) =>
        _test.True(errors.Any(error => error.Contains(fragment, StringComparison.Ordinal)),
            $"Expected validation of '{fragment}'. Actual: {string.Join(" | ", errors)}");

    private static CombatEffectDefinition FollowUp(
        string forcedMove, int distance = 2, int saveDc = 0, string saveAbility = "", string saveDcMode = ""
    ) => TestSkillDefinitionProjection.BuildEffect("forced_move", forcedMoveMode: forcedMove, forcedMoveDistance: distance,
        saveDc: saveDc, saveAbility: saveAbility, saveDcMode: saveDcMode, triggerEvent: "damage_save_failed");

    private static CombatEffectDefinition Effect(
        string kind,
        string status = "",
        string team = "",
        string requiredStatus = "",
        int requiredStacks = 0,
        int power = 0,
        int diceCount = 0,
        int saveDc = 0,
        string saveAbility = "",
        string saveTag = "",
        int duration = 0,
        int tickInterval = 0,
        string damageTag = "",
        IReadOnlyList<StringName> categories = null,
        int ratio = 100,
        bool requiresWeapon = false,
        bool addWeaponDice = false,
        ICombatEffectPayloadDefinition payload = null,
        IReadOnlyList<CombatWeightedStatusOutcomeDefinition> outcomes = null,
        int maxHpHeal = 0,
        int willpowerCoefficient = 0,
        int missingHpHeal = 0,
        int floorHeal = 0,
        IReadOnlyList<StringName> cleanseIds = null,
        bool cleanseExact = false,
        int cleanseMax = 0,
        bool revivalOnly = false,
        string dispelStatus = "",
        string dispelSaveTag = "",
        string triggerCondition = "",
        int maxSkillLevel = -1
    ) => new(
        effectType: kind, effectTargetTeamFilter: team, statusId: status, saveFailureStatusId: "",
        terrainEffectId: "", terrainReplaceTo: "", heightDelta: 0, requiresWeapon: requiresWeapon, addWeaponDice: addWeaponDice,
        preventRepeatTarget: true, forcedMoveMode: "", minSkillLevel: 0, maxSkillLevel: maxSkillLevel, damageTag: damageTag,
        damageRatioPercent: ratio, preResistanceDamageMultiplier: 1, bonusCondition: "", hpRatioThresholdPercent: 0,
        damageCategory: "", drBypassTag: "", diceCount: diceCount, diceSides: 0, diceBonus: 0, bonusDamageDiceCount: 0,
        bonusDamageDiceSides: 0, bonusDamageDiceBonus: 0, saveDc: saveDc, saveDcMode: "static", saveDcSourceAbility: "",
        saveAbility: saveAbility, savePartialOnSuccess: false, saveTag: saveTag, thresholdBaseValue: 0, thresholdLevelAnchor: 0,
        thresholdLevelBonusPerDelta: 0, thresholdMaxHpRatioPercent: 0, thresholdCapMaxHpRatioPercent: 0, soulFractureDurationTu: 0,
        healMultiplierPercent: 0, shieldGainMultiplierPercent: 0, appliedStatusDurationTu: 0, durationTu: duration,
        tickIntervalTu: tickInterval, effectTags: Array.Empty<StringName>(), triggerCondition: triggerCondition,
        triggerEvent: "", power: power, payload: payload, mitigationTier: "", effectCategories: categories,
        bonusConditionCreatureTypeTag: "",
        requiredTargetStatusId: requiredStatus, requiredTargetStatusMinStacks: requiredStacks, saveFailureStatusOutcomes: outcomes,
        healMaxHpPercent: maxHpHeal, healWillpowerModifierCoefficient: willpowerCoefficient,
        healMissingHpPercent: missingHpHeal, healToHpPercentFloor: floorHeal, cleanseAllowedStatusIds: cleanseIds,
        cleanseExactStatusIds: cleanseExact, cleanseMaxStatusKinds: cleanseMax, healFatalDeadOnly: revivalOnly,
        dispelRequiredStatusId: dispelStatus, dispelRequiredSaveTag: dispelSaveTag
    );
}
