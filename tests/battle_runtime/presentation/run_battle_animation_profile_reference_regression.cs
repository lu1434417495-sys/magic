using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

public partial class run_battle_animation_profile_reference_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = Root
                .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .ContentHost.GetSnapshot();
            BattleAnimationProfiles profiles = BattleAnimationProfiles.Load(BattleAnimationProfiles.DefaultPath);
            IReadOnlyDictionary<StringName, SkillDefinition> skills = snapshot.Skills;

            CheckAssetReferenceValidation(profiles, skills, Root
                .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .ContentHost.EngineAssets);
            CheckProductionGroundMappings(profiles, skills);
            CheckFallbackBranches(profiles, skills);
            CheckPriorityAndUnknownStyles(profiles, skills);
            CheckSkipAndReferenceFailures(profiles, skills);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle animation profile reference regression"));
        }
    }

    private void CheckAssetReferenceValidation(
        BattleAnimationProfiles profiles,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        EngineAssetResolver assets
    )
    {
        _test.Eq(assets.LoadedContentAssetCount, 0, "Process startup does not resolve content assets.");
        profiles.ValidateReferences(skills, assets);
        _test.Eq(assets.LoadedContentAssetCount, 0, "Animation reference validation does not load media.");

        BattleAnimationProfiles WithAtlas(string atlasId) => profiles with
        {
            Fireball = profiles.Fireball with
            {
                Assets = profiles.Fireball.Assets with { Atlas = atlasId },
            },
        };
        void RejectReference(BattleAnimationProfiles candidate, string label)
        {
            try
            {
                candidate.ValidateReferences(skills, assets);
                _test.Fail(label + " | no exception");
            }
            catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException)
            {
                _test.True(true, label);
            }
        }

        RejectReference(WithAtlas("missing.animation.atlas"), "Missing atlas ID is rejected.");
        RejectReference(WithAtlas(profiles.Fireball.Assets.Sounds.Values.First()), "Audio ID in atlas slot is rejected.");
        _test.Eq(assets.LoadedContentAssetCount, 0, "Rejected references do not load media.");

        // The default icon is square and its height is not divisible into five atlas rows.
        Reject(() => WithAtlas("ui.item.icon.default").ValidateAssets(assets), "4 列 5 行", "Full validation rejects malformed atlas dimensions.");
        _test.True(assets.LoadedContentAssetCount > 0, "Full media validation resolves content assets.");
        Accept(() => profiles.ValidateAssets(assets), "Full media validation accepts production media.");
    }

    private void CheckProductionGroundMappings(
        BattleAnimationProfiles profiles,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        profiles.ValidateSkillReferences(skills);
        var profilesById = profiles.All.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        BattleGroundPresentationStyle[] expectedStyles = Enum
            .GetValues<BattleGroundPresentationStyle>()
            .Where(style => style != BattleGroundPresentationStyle.None)
            .ToArray();
        var candidatesByStyle = skills.Values
            .Where(skill => skill.CombatProfile is { GroundPresentationStyle: not BattleGroundPresentationStyle.None }
                && skill.CombatProfile.AnimationProfileId != "")
            .GroupBy(skill => skill.CombatProfile.GroundPresentationStyle)
            .ToDictionary(group => group.Key, group => group.ToArray());

        _test.Eq(expectedStyles.Length, 68, "Ground presentation enum exposes the 68 mapped production styles.");
        _test.True(
            new HashSet<BattleGroundPresentationStyle>(candidatesByStyle.Keys).SetEquals(expectedStyles),
            "Production skills with animation profiles cover every non-None ground presentation style."
        );

        foreach (BattleGroundPresentationStyle style in expectedStyles)
        {
            if (!candidatesByStyle.TryGetValue(style, out SkillDefinition[] candidates))
                continue;
            foreach (SkillDefinition skill in candidates)
            {
                string profileId = skill.CombatProfile.AnimationProfileId.ToString();
                if (!profilesById.TryGetValue(profileId, out BattleSpellVisualProfile authoredProfile))
                {
                    _test.Fail($"Production ground style {style} references missing profile {profileId}.");
                    continue;
                }

                Accept(
                    () => profiles.ValidateSkillReferences(Only(skill)),
                    $"Production ground style {style} resolves through ValidateSkillReferences."
                );
                Accept(
                    () => _test.Eq(
                        profiles.Resolve(profileId, authoredProfile.Template).Template,
                        authoredProfile.Template,
                        $"Production ground style {style} resolves the authored template."
                    ),
                    $"Production ground style {style} resolves its production profile."
                );
                Reject(
                    () => profiles.WithProfile(profileId, profiles.ChainLightning)
                        .ValidateSkillReferences(Only(skill)),
                    "不匹配",
                    $"Production ground style {style} rejects a chain-template profile."
                );
            }
        }
    }

    private void CheckFallbackBranches(
        BattleAnimationProfiles profiles,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        CheckFallback(
            profiles,
            RequiredSkill(skills, "mage_chain_lightning"),
            BattleAnimationTemplateKind.Chain,
            HasChainFacts,
            "chain effects"
        );
        CheckFallback(
            profiles,
            RequiredSkill(skills, "mage_bone_chill"),
            BattleAnimationTemplateKind.BoneChill,
            BattleUnitSpellContentRules.Supports,
            "unit spell"
        );
        CheckFallback(
            profiles,
            RequiredSkill(skills, "archer_aimed_shot"),
            BattleAnimationTemplateKind.RangedShot,
            BattleRangedShotContentRules.Supports,
            "ranged shot"
        );
        CheckFallback(
            profiles,
            RequiredSkill(skills, "saint_blade_combo"),
            BattleAnimationTemplateKind.AuraRepeatAttack,
            BattleAuraRepeatAttackContentRules.Supports,
            "aura repeat attack"
        );
        CheckFallback(
            profiles,
            RequiredSkill(skills, "warrior_aura_slash"),
            BattleAnimationTemplateKind.EnergySlash,
            BattleEnergySlashContentRules.Supports,
            "energy slash"
        );
        CheckFallback(
            profiles,
            RequiredSkill(skills, "mage_arcane_missile"),
            BattleAnimationTemplateKind.OrderedProjectiles,
            BattleOrderedProjectileContentRules.Supports,
            "ordered projectiles"
        );
        CheckFallback(
            profiles,
            RequiredSkill(skills, "mage_force_lance"),
            BattleAnimationTemplateKind.SequentialLance,
            BattleSequentialLanceContentRules.Supports,
            "sequential lance"
        );
        CheckFallback(
            profiles,
            RequiredSkill(skills, "mage_arcane_orbit"),
            BattleAnimationTemplateKind.Orbit,
            skill => IsOrbitCandidate(profiles, skill),
            "orbit reaction"
        );

        SkillDefinition energy = RequiredSkill(skills, "warrior_aura_slash");
        SkillDefinition unitSpellBeforeEnergy = BuildProbeSkill(
            "unit_spell_before_energy",
            energy.CombatProfile.EffectDefinitions,
            BattleGroundPresentationStyle.None,
            "bone_chill",
            maxLevel: energy.MaxLevel,
            projectileKind: "magical",
            attackResolutionMode: "fate_attack",
            attackDeliveryKind: BattleSpellAttackDeliveryKind.ProjectileSpell
        );
        _test.True(
            BattleUnitSpellContentRules.Supports(unitSpellBeforeEnergy),
            "The overlap satisfies the unit-spell rule."
        );
        _test.True(
            BattleEnergySlashContentRules.Supports(unitSpellBeforeEnergy),
            "The overlap also satisfies the later energy-slash rule."
        );
        Accept(
            () => profiles.ValidateSkillReferences(Only(unitSpellBeforeEnergy)),
            "Unit-spell selection remains ahead of energy-slash selection."
        );
    }

    private void CheckPriorityAndUnknownStyles(
        BattleAnimationProfiles profiles,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        SkillDefinition chain = RequiredSkill(skills, "mage_chain_lightning");
        IReadOnlyList<CombatEffectDefinition> chainEffects = chain.CombatProfile.EffectDefinitions;

        SkillDefinition mappedGroundWithChain = BuildProbeSkill(
            "mapped_ground_with_chain",
            chainEffects,
            BattleGroundPresentationStyle.Fireball,
            "fireball"
        );
        Accept(
            () => profiles.ValidateSkillReferences(Only(mappedGroundWithChain)),
            "A mapped ground style wins over otherwise valid chain facts."
        );

        SkillDefinition mappedGroundWrongTemplate = BuildProbeSkill(
            "mapped_ground_wrong_template",
            chainEffects,
            BattleGroundPresentationStyle.Fireball,
            "chain_lightning"
        );
        Reject(
            () => profiles.ValidateSkillReferences(Only(mappedGroundWrongTemplate)),
            "不匹配",
            "A mapped ground style does not fall back to chain when its profile has the chain template."
        );

        foreach (BattleGroundPresentationStyle style in new[]
                 {
                     BattleGroundPresentationStyle.None,
                     (BattleGroundPresentationStyle)999,
                 })
        {
            SkillDefinition chainFallback = BuildProbeSkill(
                $"chain_fallback_{(int)style}",
                chainEffects,
                style,
                "chain_lightning"
            );
            Accept(
                () => profiles.ValidateSkillReferences(Only(chainFallback)),
                $"Ground style {(int)style} continues to the chain fallback when chain facts are present."
            );

            SkillDefinition unsupported = BuildProbeSkill(
                $"unsupported_{(int)style}",
                Array.Empty<CombatEffectDefinition>(),
                style,
                "fireball"
            );
            Reject(
                () => profiles.ValidateSkillReferences(Only(unsupported)),
                "没有对应的动作事实模板",
                $"Ground style {(int)style} without fallback facts is rejected."
            );
        }
    }

    private void CheckSkipAndReferenceFailures(
        BattleAnimationProfiles profiles,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        SkillDefinition noCombat = TestSkillDefinitionProjection.BuildSkill("animation_reference_no_combat");
        SkillDefinition emptyProfile = BuildProbeSkill(
            "animation_reference_empty_profile",
            Array.Empty<CombatEffectDefinition>(),
            (BattleGroundPresentationStyle)999,
            ""
        );
        Accept(
            () => profiles.ValidateSkillReferences(new Dictionary<StringName, SkillDefinition>
            {
                [noCombat.SkillId] = noCombat,
                [emptyProfile.SkillId] = emptyProfile,
            }),
            "Missing combat profiles and empty animation profile IDs are skipped."
        );

        SkillDefinition variantGround = skills.Values.First(skill =>
            skill.CombatProfile is { } combat
            && combat.GroundPresentationStyle is not (
                BattleGroundPresentationStyle.None or BattleGroundPresentationStyle.Fireball
            )
            && profiles.Variants.ContainsKey(combat.AnimationProfileId.ToString()));
        string missingId = variantGround.CombatProfile.AnimationProfileId.ToString();
        var remainingVariants = new Dictionary<string, BattleSpellVisualProfile>(profiles.Variants, StringComparer.Ordinal);
        remainingVariants.Remove(missingId);
        BattleAnimationProfiles missingProfile = profiles with { Variants = remainingVariants };
        Reject(
            () => missingProfile.ValidateSkillReferences(Only(variantGround)),
            "未知动画预设",
            "A referenced profile missing from the profile catalog is rejected."
        );

        SkillDefinition fireball = skills.Values.First(skill =>
            skill.CombatProfile?.GroundPresentationStyle == BattleGroundPresentationStyle.Fireball
            && skill.CombatProfile.AnimationProfileId != "");
        string fireballProfileId = fireball.CombatProfile.AnimationProfileId.ToString();
        BattleAnimationProfiles wrongTemplate = profiles.WithProfile(fireballProfileId, profiles.ChainLightning);
        Reject(
            () => wrongTemplate.ValidateSkillReferences(Only(fireball)),
            "不匹配",
            "A ground style profile with the wrong template is rejected."
        );
    }

    private void CheckFallback(
        BattleAnimationProfiles profiles,
        SkillDefinition skill,
        BattleAnimationTemplateKind expectedTemplate,
        Func<SkillDefinition, bool> supports,
        string label
    )
    {
        _test.Eq(
            skill.CombatProfile.GroundPresentationStyle,
            BattleGroundPresentationStyle.None,
            $"The {label} sample reaches fallback selection."
        );
        _test.True(supports(skill), $"The production {label} sample satisfies its typed content rule.");
        BattleSpellVisualProfile profile = ProfileFor(profiles, skill);
        _test.Eq(profile.Template, expectedTemplate, $"The production {label} profile owns the expected template.");
        Accept(
            () => _test.Eq(
                profiles.Resolve(skill.CombatProfile.AnimationProfileId.ToString(), expectedTemplate).Template,
                expectedTemplate,
                $"The production {label} profile resolves through Resolve."
            ),
            $"The production {label} profile resolves."
        );
        Accept(
            () => profiles.ValidateSkillReferences(Only(skill)),
            $"The production {label} sample passes reference validation."
        );
    }

    private void Accept(Action action, string message)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            _test.Fail($"{message} | {exception.GetType().Name}: {exception.Message}");
        }
    }

    private void Reject(Action action, string messageFragment, string message)
    {
        try
        {
            action();
            _test.Fail(message + " | no exception");
        }
        catch (InvalidDataException exception)
        {
            _test.True(
                exception.Message.Contains(messageFragment, StringComparison.Ordinal),
                $"{message} | actual={exception.Message}"
            );
        }
        catch (Exception exception)
        {
            _test.Fail($"{message} | wrong exception={exception.GetType().Name}: {exception.Message}");
        }
    }

    private static SkillDefinition RequiredSkill(
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        StringName skillId
    ) => skills.TryGetValue(skillId, out SkillDefinition skill)
        ? skill
        : throw new InvalidDataException($"Missing production skill: {skillId}");

    private static BattleSpellVisualProfile ProfileFor(
        BattleAnimationProfiles profiles,
        SkillDefinition skill
    )
    {
        string profileId = skill.CombatProfile.AnimationProfileId.ToString();
        return profiles.All.FirstOrDefault(pair => pair.Key == profileId).Value
            ?? throw new InvalidDataException($"Missing production animation profile: {profileId}");
    }

    private static IReadOnlyDictionary<StringName, SkillDefinition> Only(SkillDefinition skill) =>
        new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill };

    private static bool HasChainFacts(SkillDefinition skill) =>
        skill.CombatProfile?.EffectDefinitions.Any(effect => effect.EffectKind == BattleEffectKind.ChainDamage) == true
        && skill.CombatProfile.EffectDefinitions.Any(effect =>
            effect.EffectKind == BattleEffectKind.Damage && effect.DamageTag == "lightning");

    private static bool IsOrbitCandidate(BattleAnimationProfiles profiles, SkillDefinition skill) =>
        skill.CombatProfile?.RangedWeaponReaction is { } reaction
        && profiles.OrbitStatusProfiles.TryGetValue(reaction.ReadinessStatusId, out string profileId)
        && profileId == skill.CombatProfile.AnimationProfileId;

    private static SkillDefinition BuildProbeSkill(
        StringName skillId,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleGroundPresentationStyle groundStyle,
        StringName animationProfileId,
        int maxLevel = 1,
        StringName projectileKind = default,
        StringName attackResolutionMode = default,
        BattleSpellAttackDeliveryKind attackDeliveryKind = BattleSpellAttackDeliveryKind.NonWeapon
    ) => TestSkillDefinitionProjection.BuildSkill(
        skillId,
        maxLevel: maxLevel,
        combatProfile: new CombatSkillDefinition(
            skillId: skillId,
            targetMode: "unit",
            targetTeamFilter: "enemy",
            rangePattern: "single",
            rangeValue: 1,
            areaPattern: "single",
            areaValue: 0,
            requiresLos: false,
            apCost: 0,
            mpCost: 0,
            staminaCost: 0,
            cooldownTu: 0,
            castingTimeTu: 0,
            castingMaintenanceDc: 0,
            castingSpellControlDc: 0,
            pendingCastBindingMode: "soft_anchor",
            attackRollBonus: 0,
            attackResolutionMode: attackResolutionMode,
            auraCost: 0,
            levelOverrides: new Dictionary<int, CombatSkillLevelOverrideImportModel>(),
            masteryTriggerMode: "",
            masteryAmountMode: "",
            spellFateMode: "",
            spellCriticalMode: "",
            spellCriticalMpRefundPercent: 0,
            fumbleProtectionCurve: Array.Empty<int>(),
            fumbleProtectionExtraMpPercent: 0,
            backlashMode: "",
            backlashTargetFilter: "",
            backlashOffsetRadius: 0,
            areaOriginMode: "",
            areaDirectionMode: "",
            aiTags: Array.Empty<StringName>(),
            deliveryCategories: Array.Empty<StringName>(),
            specialResolutionProfileId: "",
            targetSelectionMode: "single_unit",
            minTargetCount: 1,
            maxTargetCount: 1,
            allowRepeatTarget: false,
            maxHitsPerTarget: 1,
            selectionOrderMode: "",
            effectDefinitions: effects,
            passiveEffectDefinitions: Array.Empty<CombatEffectDefinition>(),
            castVariants: Array.Empty<CombatCastVariantDefinition>(),
            requiredWeaponFamilies: Array.Empty<StringName>(),
            excludedWeaponFamilies: Array.Empty<StringName>(),
            excludedWeaponTypeIds: Array.Empty<StringName>(),
            requiresEquippedShield: false,
            masteryLowHpBonusMultiplier: 0,
            masteryLowHpThresholdPercent: 0,
            projectileKind: projectileKind,
            groundPresentationStyle: groundStyle,
            animationProfileId: animationProfileId,
            attackDeliveryKind: attackDeliveryKind
        )
    );
}
