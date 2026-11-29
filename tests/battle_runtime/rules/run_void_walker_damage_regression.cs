using System;
using Godot;

public partial class run_void_walker_damage_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDamageNatureClosedDomain();
            TestPreShieldAbsorptionCapsAndCommitsOnce();
            TestPassiveAbsorptionTakesOnlyFirstMatchingPositiveSegment();
            TestZeroDamageDoesNotConsumePreparation();
            TestStoredReleaseUsesExactDamageAndCannotCrit();
            TestSpatialPhysicalMitigationRequiresTypedNatureAndMainOrigin();
            TestForceShelterSharesTheHalfTier();
            TestResourceSiphonMpAndLifeBranches();
            TestResourceSiphonPreviewReportsTransferWithoutHpDamage();
        }
        catch (Exception ex)
        {
            _test.Fail(ex.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Void Walker damage regression"));
        }
    }

    private void TestDamageNatureClosedDomain()
    {
        BattleSkillDamagePreview emptyPreview = default;
        _test.False(
            emptyPreview.HasResourceTransfer,
            "default damage preview should have no resource transfer."
        );
        _test.Eq(
            emptyPreview.SummaryText,
            "",
            "default damage preview should format as an empty summary."
        );
        _test.True(
            DamageNatureContentRules.TryParse("", out DamageNatureKind unknown)
                && unknown == DamageNatureKind.Unknown,
            "empty damage nature should explicitly map to Unknown."
        );
        _test.True(
            DamageNatureContentRules.TryParse("nonmagical", out DamageNatureKind nonmagical)
                && nonmagical == DamageNatureKind.Nonmagical,
            "nonmagical should parse as a typed nature."
        );
        _test.True(
            DamageNatureContentRules.TryParse("magical", out DamageNatureKind magical)
                && magical == DamageNatureKind.Magical,
            "magical should parse as a typed nature."
        );
        _test.False(
            DamageNatureContentRules.TryParse("legendary", out _),
            "rarity-like values must fail closed instead of implying magical damage."
        );
    }

    private void TestPreShieldAbsorptionCapsAndCommitsOnce()
    {
        BattleUnitState source = MakeUnit("void_absorb_source", "enemy", 100);
        BattleUnitState target = MakeUnit("void_absorb_target", "ally", 100);
        target.ReplaceShieldStateTyped(10, 10, 100, "test", target.unit_id, "test.shield");
        BattleTemporaryHitPointService.Grant(
            target,
            5,
            100,
            new BattleTemporaryHitPointSourceIdentity(target.unit_id, "test", "test.temp_hp"),
            0
        );
        var port = new AbsorptionPort(capacity: 60);
        using var resolver = new BattleDamageResolver();
        resolver.SetEquipmentAbilityPorts(null, null, spellAbsorptionPort: port);
        try
        {
            AttackEffectResolutionResult result = resolver.ResolveEffects(
                source,
                target,
                new[] { Damage(power: 65, tag: "force") },
                QualifiedSpellContext("test.absorb")
            );
            _test.Eq(result.Damage, 0, "the five-point remainder should stop at the shield.");
            _test.Eq(target.GetCurrentHp(), 100, "pre-shield absorption should leave HP untouched.");
            _test.Eq(target.GetShieldStateTyped().CurrentHp, 5, "only the remainder after absorbing 60 should reach the shield.");
            _test.Eq(BattleTemporaryHitPointService.Read(target, 0).Remaining, 5, "temporary HP must remain after the shield stops the remainder.");
            _test.Eq(port.Commits, 1, "the parent damage packet should commit absorption exactly once.");
            _test.Eq(port.LastCommittedDamage, 60, "the committed stored energy should equal the exact absorbed amount.");
            _test.Eq(
                result.DamageEvents[0].PreShieldAbsorbedDamage,
                60,
                "the typed event should report pre-shield absorption separately."
            );
        }
        finally
        {
            resolver.SetEquipmentAbilityPorts(null, null);
            BattleTestFixture.DisposeBattleUnit(source);
            BattleTestFixture.DisposeBattleUnit(target);
        }
    }

    private void TestPassiveAbsorptionTakesOnlyFirstMatchingPositiveSegment()
    {
        BattleUnitState source = MakeUnit("passive_source", "enemy", 100);
        BattleUnitState target = MakeUnit("passive_target", "ally", 100);
        target.SetDamageResistanceTyped("psychic", "half");
        target.ReplaceShieldStateTyped(20, 20, 100, "test", target.unit_id, "test.shield");
        var port = new AbsorptionPort(int.MaxValue) { FirstMatchingDamageTag = "psychic" };
        using var resolver = new BattleDamageResolver();
        resolver.SetEquipmentAbilityPorts(null, null, spellAbsorptionPort: port);
        try
        {
            var result = resolver.ResolveEffects(source, target, new[]
            {
                Damage(5, "fire"), Damage(0, "psychic"), Damage(20, "psychic"), Damage(12, "psychic"),
            }, QualifiedSpellContext("test.passive_absorb"));
            _test.Eq(port.Commits, 1, "Only the first positive matching segment commits the daily absorption.");
            _test.Eq(port.LastCommittedDamage, 10, "The matching segment is absorbed after psychic resistance.");
            _test.Eq(target.GetShieldStateTyped().CurrentHp, 9, "Unmatched fire and the second psychic segment consume normal shield HP.");
            _test.Eq(target.GetCurrentHp(), 100, "The absorbed segment never consumes HP or shield.");
        }
        finally
        {
            resolver.SetEquipmentAbilityPorts(null, null);
            BattleTestFixture.DisposeBattleUnit(source);
            BattleTestFixture.DisposeBattleUnit(target);
        }
    }

    private void TestZeroDamageDoesNotConsumePreparation()
    {
        BattleUnitState source = MakeUnit("void_zero_source", "enemy", 100);
        BattleUnitState target = MakeUnit("void_zero_target", "ally", 100);
        var port = new AbsorptionPort(capacity: 60);
        using var resolver = new BattleDamageResolver();
        resolver.SetEquipmentAbilityPorts(null, null, spellAbsorptionPort: port);
        try
        {
            resolver.ResolveEffects(
                source,
                target,
                new[] { Damage(power: 0, tag: "force") },
                QualifiedSpellContext("test.zero")
            );
            _test.Eq(port.Commits, 0, "zero post-mitigation damage must not consume preparation.");
            _test.Eq(target.GetCurrentHp(), 100, "zero damage should not change HP.");
        }
        finally
        {
            resolver.SetEquipmentAbilityPorts(null, null);
            BattleTestFixture.DisposeBattleUnit(source);
            BattleTestFixture.DisposeBattleUnit(target);
        }
    }

    private void TestStoredReleaseUsesExactDamageAndCannotCrit()
    {
        BattleUnitState source = MakeUnit("void_release_source", "ally", 100);
        BattleUnitState target = MakeUnit("void_release_target", "enemy", 100);
        var port = new AbsorptionPort(capacity: 60) { StoredReleaseDamage = 37 };
        using var resolver = new BattleDamageResolver();
        resolver.SetEquipmentAbilityPorts(null, null, spellAbsorptionPort: port);
        try
        {
            DamageResolutionContext context = DamageResolutionContext.Create(
                    criticalHit: true,
                    attackSuccess: true,
                    secondaryHitSuccess: false,
                    skillId: "test.release"
                )
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithDamageSourceFacts(BattleDamageSourceFacts.Unknown.ExcludingSpellAbsorption());
            AttackEffectResolutionResult result = resolver.ResolveEffects(
                source,
                target,
                new[] { Damage(power: 0, tag: "force") },
                context
            );
            _test.Eq(result.Damage, 37, "stored release should deal exact A without another damage roll.");
            _test.False(result.DamageEvents[0].CriticalHit, "stored release must never become critical.");
            _test.Eq(port.ReleaseConsumes, 1, "release energy should be consumed once on submission.");
        }
        finally
        {
            resolver.SetEquipmentAbilityPorts(null, null);
            BattleTestFixture.DisposeBattleUnit(source);
            BattleTestFixture.DisposeBattleUnit(target);
        }
    }

    private void TestSpatialPhysicalMitigationRequiresTypedNatureAndMainOrigin()
    {
        _test.Eq(
            ResolveSpatialDamage(false, DamageNatureKind.Nonmagical, BattleDamageOriginKind.MainDirectEffect),
            5,
            "active phase should halve nonmagical physical main-direct damage."
        );
        _test.Eq(
            ResolveSpatialDamage(true, DamageNatureKind.Nonmagical, BattleDamageOriginKind.MainDirectEffect),
            0,
            "active form should make nonmagical physical main-direct damage immune."
        );
        _test.Eq(
            ResolveSpatialDamage(true, DamageNatureKind.Unknown, BattleDamageOriginKind.MainDirectEffect),
            10,
            "unknown damage nature must fail closed instead of gaining form immunity."
        );
        _test.Eq(
            ResolveSpatialDamage(true, DamageNatureKind.Magical, BattleDamageOriginKind.MainDirectEffect),
            10,
            "magical physical damage must bypass the nonmagical form immunity."
        );
        _test.Eq(
            ResolveSpatialDamage(true, DamageNatureKind.Nonmagical, BattleDamageOriginKind.TimelineUpkeep),
            10,
            "timeline damage must not inherit main-direct form immunity."
        );
        _test.Eq(
            ResolveSpatialDamage(true, DamageNatureKind.Nonmagical, BattleDamageOriginKind.EquipmentBonus),
            10,
            "other derived origins must not inherit main-direct form immunity."
        );
    }

    private int ResolveSpatialDamage(
        bool form,
        DamageNatureKind nature,
        BattleDamageOriginKind origin
    )
    {
        BattleUnitState source = MakeUnit("spatial_source", "enemy", 100);
        BattleUnitState target = MakeUnit("spatial_target", "ally", 100);
        target.EquipmentSpatialState.Permissions["test.phase"] =
            new BattleSpatialPermission("test.source", 120, form, 0, 0, 0);
        using var resolver = new BattleDamageResolver();
        try
        {
            AttackEffectResolutionResult result = resolver.ResolveEffects(
                source,
                target,
                new[] { Damage(power: 10, tag: "physical_slash") },
                DamageResolutionContext.ForSkill("test.spatial")
                    .WithDamageOriginKind(origin)
                    .WithDamageSourceFacts(
                        new BattleDamageSourceFacts(
                            nature,
                            IsNormalActiveSpell: false,
                            IsSingleUnitTarget: true,
                            IsNormalActiveRoot: true,
                            ExcludeFromSpellAbsorption: false
                        )
                    )
            );
            return result.Damage;
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(source);
            BattleTestFixture.DisposeBattleUnit(target);
        }
    }

    private void TestForceShelterSharesTheHalfTier()
    {
        BattleUnitState source = MakeUnit("force_source", "enemy", 100);
        BattleUnitState target = MakeUnit("force_target", "ally", 100);
        target.SetDamageResistanceTyped("force", "half");
        target.EquipmentSpatialState.AuraGrants["test.shelter"] =
            new BattleSpatialAuraGrant(target.unit_id, "test.source", 120, "test.force_shelter");
        using var resolver = new BattleDamageResolver();
        try
        {
            AttackEffectResolutionResult result = resolver.ResolveEffects(
                source,
                target,
                new[] { Damage(power: 10, tag: "force") },
                DamageResolutionContext.ForSkill("test.force_shelter")
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
            );
            _test.Eq(
                result.Damage,
                5,
                "force shelter and another force-half source must share one tier instead of quartering damage."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(source);
            BattleTestFixture.DisposeBattleUnit(target);
        }
    }

    private void TestResourceSiphonMpAndLifeBranches()
    {
        using var resolver = new BattleDamageResolver();
        CombatEffectDefinition siphon = ResourceSiphonDamage(10);
        _test.Eq(
            BattleDamageResolver.CapResourceSiphonHealingAfterModifiers(36, 18),
            18,
            "a positive healing adjustment must still respect the siphon's final 18 HP cap."
        );

        BattleUnitState source = MakeUnit("siphon_source", "ally", 50);
        source.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        source.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
        source.SetCurrentMp(0);
        BattleUnitState emptyMpTarget = MakeUnit("empty_mp_target", "enemy", 100);
        emptyMpTarget.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
        emptyMpTarget.SetCurrentMp(0);
        try
        {
            AttackEffectResolutionResult emptyResult = resolver.ResolveEffects(
                source,
                emptyMpTarget,
                new[] { siphon },
                DamageResolutionContext.ForSkill("test.siphon.empty")
            );
            _test.Eq(emptyMpTarget.GetCurrentHp(), 100, "an MP-bearing target with zero current MP must not fall back to HP damage.");
            _test.Eq(emptyResult.Damage, 0, "the empty-MP branch should still report zero HP damage.");

            BattleUnitState lowMpTarget = MakeUnit("low_mp_target", "enemy", 100);
            lowMpTarget.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
            lowMpTarget.SetCurrentMp(4);
            AttackEffectResolutionResult mpResult = resolver.ResolveEffects(
                source,
                lowMpTarget,
                new[] { siphon },
                DamageResolutionContext.ForSkill("test.siphon.mp")
            );
            _test.Eq(lowMpTarget.GetCurrentMp(), 0, "MP siphon should drain only the target's actual current MP.");
            _test.Eq(source.GetCurrentMp(), 4, "MP siphon should restore the source by the actual amount drained.");
            _test.Eq(lowMpTarget.GetCurrentHp(), 100, "MP siphon must not touch HP or shields.");
            _test.Eq(mpResult.DamageEvents[0].ResourceDrained, 4, "the typed event should report actual MP drained.");
            _test.Eq(mpResult.DamageEvents[0].ResourceRestored, 4, "the typed event should report actual MP restored.");
            BattleTestFixture.DisposeBattleUnit(lowMpTarget);

            source.SetCurrentMp(10);
            BattleUnitState fullSourceTarget = MakeUnit("full_source_target", "enemy", 100);
            fullSourceTarget.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
            fullSourceTarget.SetCurrentMp(4);
            AttackEffectResolutionResult fullSourceResult = resolver.ResolveEffects(
                source,
                fullSourceTarget,
                new[] { siphon },
                DamageResolutionContext.ForSkill("test.siphon.full_source")
            );
            _test.Eq(fullSourceTarget.GetCurrentMp(), 0, "a full source must still drain the target's actual MP.");
            _test.Eq(fullSourceResult.DamageEvents[0].ResourceDrained, 4, "drain reporting must not be capped by source capacity.");
            _test.Eq(fullSourceResult.DamageEvents[0].ResourceRestored, 0, "a full source should report zero MP restored.");
            BattleTestFixture.DisposeBattleUnit(fullSourceTarget);

            source.SetCurrentMp(0);
            BattleUnitState resistantTarget = MakeUnit("resistant_mp_target", "enemy", 100);
            resistantTarget.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
            resistantTarget.SetCurrentMp(4);
            resistantTarget.SetDamageResistanceTyped("negative_energy", "immune");
            resistantTarget.SetDamageResistanceTyped("force", "immune");
            AttackEffectResolutionResult resistantResult = resolver.ResolveEffects(
                source,
                resistantTarget,
                new[] { siphon },
                DamageResolutionContext.ForSkill("test.siphon.resistant")
            );
            _test.Eq(resistantTarget.GetCurrentMp(), 0, "negative-energy damage immunity must not block MP drain.");
            _test.Eq(resistantResult.DamageEvents[0].ResourceDrained, 4, "resistance-independent MP drain should remain typed.");
            BattleTestFixture.DisposeBattleUnit(resistantTarget);

            source.SetCurrentMp(0);
            BattleUnitState saveImmuneTarget = MakeUnit("save_immune_mp_target", "enemy", 100);
            saveImmuneTarget.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
            saveImmuneTarget.SetCurrentMp(4);
            saveImmuneTarget.AddSaveImmunityTagTyped("void_siphon");
            AttackEffectResolutionResult saveImmuneResult = resolver.ResolveEffects(
                source,
                saveImmuneTarget,
                new[] { ResourceSiphonDamage(10, saveDc: 20, saveTag: "void_siphon") },
                DamageResolutionContext.ForSkill("test.siphon.save_immune")
            );
            _test.Eq(saveImmuneTarget.GetCurrentMp(), 4, "save immunity must reduce MP drain to zero.");
            _test.Eq(saveImmuneResult.DamageEvents[0].ResourceDrained, 0, "save-immune MP drain should report zero.");
            BattleTestFixture.DisposeBattleUnit(saveImmuneTarget);

            BattleUnitState lifeTarget = MakeUnit("life_target", "enemy", 100);
            lifeTarget.attribute_snapshot.SetValue(AttributeService.MP_MAX, 0);
            bool usedBudgetPath = BattleSkillExpectedOutcomeCalculator.TryEstimateIncomingBudgetDamageForTarget(
                resolver, source, new[] { siphon }, lifeTarget, "test.siphon.life", null, out int lifeBudget
            );
            _test.True(usedBudgetPath, "The HP branch of a siphon uses ordinary incoming damage.");
            int fullBudget = BattleSkillExpectedOutcomeCalculator.EstimateDamageForTarget(
                resolver, source, new[] { siphon }, lifeTarget, "test.siphon.life", null
            ).IncomingBudgetDamage;
            _test.Eq(lifeBudget, fullBudget, "Healing the attacker does not change the target's damage budget.");
            AttackEffectResolutionResult lifeResult = resolver.ResolveEffects(
                source,
                lifeTarget,
                new[] { siphon },
                DamageResolutionContext.ForSkill("test.siphon.life")
            );
            _test.Eq(lifeResult.Damage, 10, "a target with no MP capacity should take canonical negative-energy HP damage.");
            _test.Eq(source.GetCurrentHp(), 55, "life siphon should heal half of actual HP damage.");
            BattleTestFixture.DisposeBattleUnit(lifeTarget);
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(source);
            BattleTestFixture.DisposeBattleUnit(emptyMpTarget);
        }
    }

    private void TestResourceSiphonPreviewReportsTransferWithoutHpDamage()
    {
        using var resolver = new BattleDamageResolver();
        BattleUnitState source = MakeUnit("siphon_preview_source", "ally", 100);
        source.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
        source.SetCurrentMp(0);
        BattleUnitState target = MakeUnit("siphon_preview_target", "enemy", 100);
        target.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
        target.SetCurrentMp(4);
            target.SetDamageResistanceTyped("negative_energy", "immune");
        BattleState state = BattleTestFixture.BuildFlatState("siphon_scenario", new Vector2I(4, 4));
        source.SetAnchorCoord(new Vector2I(1, 1));
        target.SetAnchorCoord(new Vector2I(2, 1));
        BattleTestFixture.InstallUnits(state, new[] { source }, new[] { target });
        try
        {
            BattleDamagePreviewResult preview = resolver.PreviewDamageEffectTyped(
                source,
                target,
                ResourceSiphonDamage(10),
                DamageResolutionContext.ForSkill("test.siphon.preview")
            );
            _test.Eq(preview.HpDamage, 0, "MP siphon preview must not project false HP damage.");
            _test.Eq(preview.ResourceTransferKind, new StringName("mp"), "preview should identify the transferred resource.");
            _test.Eq(preview.ResourceDrained, 4, "preview should cap drain at actual target MP.");
            _test.Eq(preview.ResourceRestored, 4, "preview should project the source's actual MP restoration.");
            _test.Eq(target.GetCurrentMp(), 4, "detached preview must not mutate live target MP.");
            _test.Eq(source.GetCurrentMp(), 0, "detached preview must not mutate live source MP.");
            CombatEffectDefinition siphon = ResourceSiphonDamage(10);
            bool usedBudgetFastPath =
                BattleSkillExpectedOutcomeCalculator.TryEstimateIncomingBudgetDamageForTarget(
                    resolver,
                    source,
                    new[] { siphon },
                    target,
                    "test.siphon.preview",
                    state,
                    out _
                );
            _test.False(
                usedBudgetFastPath,
                "MP siphon must fall back to the complete incoming-budget estimate path."
            );
            _test.Eq(
                BattleSkillExpectedOutcomeCalculator.EstimateDamageForTarget(
                    resolver,
                    source,
                    new[] { siphon },
                    target,
                    "test.siphon.preview",
                    state
                ).IncomingBudgetDamage,
                preview.IncomingBudgetDamage,
                "MP siphon fallback must preserve the complete preview incoming budget."
            );
            var skill = TestSkillDefinitionProjection.BuildSkill("test.siphon.scenario", combatProfile:
                TestSkillDefinitionProjection.BuildCombatProfile("test.siphon.scenario", effects: new[] { siphon },
                    targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 4));
            var scenario = BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(
                state, source, skill, new[] { siphon }, new[] { target.unit_id }, resolver,
                new BattleGridService(), BattleDamagePreviewRollMode.Maximum, hasAttackCheck: false);
            _test.Eq(scenario.ResourceTransfer.Kind, new StringName("mp"), "defense scenario retains MP transfer kind.");
            _test.Eq(scenario.ResourceTransfer.Drained, 4, "defense scenario caps MP drain at target MP.");
            _test.Eq(scenario.ResourceTransfer.Restored, 4, "defense scenario reports actual source restoration.");
            _test.Eq(scenario.DirectTargetHpDamage, 0, "defense scenario must not count MP drain as HP damage.");
            _test.Eq(target.GetCurrentMp(), 4, "defense scenario must not mutate live target MP.");
            _test.Eq(source.GetCurrentMp(), 0, "defense scenario must not mutate live source MP.");
            _test.Eq(target.GetCurrentHp(), 100, "defense scenario must not mutate live target HP.");
            BattleSkillDamagePreview hudPreview =
                BattleDamagePreviewRangeService.BuildSkillDamagePreview(
                    new BattleUnitReadView(source),
                    new[] { ResourceSiphonDamage(10) },
                    new BattleUnitReadView(target)
                );
            _test.False(hudPreview.HasDamage, "MP siphon HUD preview must not label the roll as HP damage.");
            _test.Eq(hudPreview.ResourceTransferKind, new StringName("mp"), "HUD preview should expose typed MP transfer.");
            _test.True(
                hudPreview.SummaryText.Contains("魔力流失 4", StringComparison.Ordinal)
                    && hudPreview.SummaryText.Contains("魔力恢复 4", StringComparison.Ordinal),
                "HUD summary should show expected MP loss and restoration even with zero HP damage."
            );

            target.AddSaveImmunityTagTyped("void_siphon");
            BattleDamagePreviewResult immunePreview = resolver.PreviewDamageEffectTyped(
                source,
                target,
                ResourceSiphonDamage(10, saveDc: 20, saveTag: "void_siphon"),
                DamageResolutionContext.ForSkill("test.siphon.preview_immune")
            );
            _test.Eq(immunePreview.ResourceDrained, 0, "save immunity must also zero detached MP-drain preview.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private static DamageResolutionContext QualifiedSpellContext(StringName skillId) =>
        DamageResolutionContext.Create(false, true, false, skillId: skillId)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
            .WithDamageSourceFacts(
                new BattleDamageSourceFacts(
                    DamageNatureKind.Magical,
                    IsNormalActiveSpell: true,
                    IsSingleUnitTarget: true,
                    IsNormalActiveRoot: true,
                    ExcludeFromSpellAbsorption: false
                )
            );

    private static CombatEffectDefinition Damage(int power, StringName tag) =>
        TestSkillDefinitionProjection.BuildEffect("damage", damageTag: tag, power: power);

    private static CombatEffectDefinition ResourceSiphonDamage(
        int power,
        int saveDc = 0,
        StringName saveTag = default
    )
    {
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "negative_energy",
            power: power,
            saveDc: saveDc,
            saveAbility: saveDc > 0 ? "willpower" : default,
            saveTag: saveTag
        );
        typeof(CombatEffectDefinition)
            .GetProperty(nameof(CombatEffectDefinition.ResourceSiphon))
            ?.SetValue(effect, new ResourceSiphonDefinition(ResourceSiphonKind.MpOrLife, 50, 18));
        return effect;
    }

    private static BattleUnitState MakeUnit(StringName id, StringName faction, int hp)
    {
        var unit = new BattleUnitState
        {
            unit_id = id,
            display_name = id.ToString(),
            faction_id = faction,
        }.WithCombatResourcesForTest(hp, 0, 10, 2, isAlive: true);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hp);
        unit.attribute_snapshot.SetValue(AttributeService.MP_MAX, 0);
        return unit;
    }

    private sealed class AbsorptionPort : IBattleEquipmentPreShieldSpellAbsorptionPort
    {
        private readonly int _capacity;
        internal int Commits;
        internal int LastCommittedDamage;
        internal int StoredReleaseDamage;
        internal int ReleaseConsumes;
        internal StringName FirstMatchingDamageTag = "";

        internal AbsorptionPort(int capacity) => _capacity = capacity;

        public BattlePreShieldSpellAbsorptionReservation TryReserveSpellAbsorption(
            BattlePreShieldSpellAbsorptionContext context
        ) => context.SourceFacts.QualifiesForSpellAbsorption && Commits == 0
            ? new("test.source", "test.binding", "test.item", _capacity, 120, FirstMatchingDamageTag, FirstMatchingDamageTag != "")
            : null;

        public bool CommitReservedSpellAbsorption(
            BattlePreShieldSpellAbsorptionContext context,
            BattlePreShieldSpellAbsorptionReservation reservation,
            int absorbedDamage
        )
        {
            Commits++;
            LastCommittedDamage = absorbedDamage;
            return true;
        }

        public bool TryConsumeStoredSpellRelease(
            BattleUnitState sourceUnit,
            StringName skillId,
            BattleState battleState,
            out BattleStoredSpellRelease release
        )
        {
            if (StoredReleaseDamage <= 0 || skillId != "test.release")
            {
                release = null;
                return false;
            }
            ReleaseConsumes++;
            release = new(
                "test.source",
                "test.binding",
                "test.item",
                StoredReleaseDamage,
                "force",
                "agility",
                20,
                4
            );
            StoredReleaseDamage = 0;
            return true;
        }
    }
}
