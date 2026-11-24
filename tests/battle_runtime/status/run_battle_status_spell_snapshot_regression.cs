using System;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_battle_status_spell_snapshot_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestSnapshotCloneAndCodecPreserveFrozenSpellModifier();
            TestAppliedStatusFreezesSpellSnapshotPerSource();
            TestMixedDamageTagsFreezeSnapshotFromNewContribution();
            TestNaturalTickUsesFrozenMultiplierAndHalfBypass();
            TestAdvanceTickExecutionAndPreviewUseSameFrozenModifier();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Battle status spell snapshot regression"));
    }

    private void TestAppliedStatusFreezesSpellSnapshotPerSource()
    {
        BattleUnitState spellSource = BattleTestFixture.BuildUnit(
            "applied_spell_source",
            "player",
            new Vector2I(1, 1),
            currentHp: 100
        );
        BattleUnitState physicalSource = BattleTestFixture.BuildUnit(
            "applied_physical_source",
            "player",
            new Vector2I(1, 2),
            currentHp: 100
        );
        BattleUnitState target = BattleTestFixture.BuildUnit(
            "applied_snapshot_target",
            "enemy",
            new Vector2I(2, 1),
            currentHp: 100
        );
        target.SetDamageResistanceTyped("fire", "half");
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "status_spell_snapshot_applied",
            new Vector2I(5, 3),
            new[] { spellSource, physicalSource },
            new[] { target }
        );
        var resolver = new FixedHitMaxDamageResolver();
        fixture.Runtime.ConfigureDamageResolverForTests(resolver);
        resolver.SetSkillDefinitions(
            new System.Collections.Generic.Dictionary<StringName, SkillDefinition>
            {
                ["test_applied_fire_spell"] = TestSkillDefinitionProjection.BuildSkill(
                    "test_applied_fire_spell",
                    tags: new[] { new StringName("fire") }
                ),
                ["test_physical_burning"] = TestSkillDefinitionProjection.BuildSkill(
                    "test_physical_burning",
                    tags: new[] { new StringName("fire") }
                ),
            }
        );

        CombatEffectDefinition burning = TestSkillDefinitionProjection.BuildEffect(
            "status",
            statusId: "burning",
            power: 4,
            durationTu: 100,
            tickIntervalTu: 10,
            damageTag: "fire"
        );
        spellSource.EquipmentSpellCast = BuildSpellCast(
            "test_applied_fire_spell",
            percentBonus: 50,
            ignoreHalf: true
        );
        resolver.ResolveEffects(
            spellSource,
            target,
            new[] { burning },
            DamageResolutionContext
                .ForSkill("test_applied_fire_spell")
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithBattleState(fixture.State)
        );
        physicalSource.EquipmentSpellCast = new BattleEquipmentSpellCast
        {
            SkillId = "test_physical_burning",
            IsSpell = false,
            Committed = true,
        };
        resolver.ResolveEffects(
            physicalSource,
            target,
            new[] { burning },
            DamageResolutionContext
                .ForSkill("test_physical_burning")
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithBattleState(fixture.State)
        );

        BattleStatusSourceIdentity spellIdentity = BattleStatusSourceIdentity.Skill(
            spellSource.unit_id,
            "test_applied_fire_spell"
        );
        BattleStatusSourceIdentity physicalIdentity = BattleStatusSourceIdentity.Skill(
            physicalSource.unit_id,
            "test_physical_burning"
        );
        BattleStatusEffectState applied = target.GetStatusEffect("burning");
        _test.Eq(applied?.GetSourceContributionsTyped().Count ?? -1, 2,
            "formal status application must retain independent burning sources.");
        _test.Eq(
            applied?.GetSourceContributionTyped(spellIdentity)?.SpellDamagePercentBonus ?? -1,
            50,
            "the originating spell contribution must freeze its equipment multiplier."
        );
        _test.True(
            applied?.GetSourceContributionTyped(spellIdentity)?.SpellIgnoreHalfResistance == true,
            "the originating spell contribution must freeze half-resistance bypass."
        );
        _test.Eq(
            applied?.GetSourceContributionTyped(physicalIdentity)?.SpellDamagePercentBonus ?? -1,
            0,
            "a physical source reusing burning must not inherit the spell multiplier."
        );
        _test.False(
            applied?.GetSourceContributionTyped(physicalIdentity)?.SpellIgnoreHalfResistance == true,
            "a physical source reusing burning must not inherit spell resistance bypass."
        );

        spellSource.EquipmentSpellCast = null;
        var turnResolver = new BattleRuntimeSkillTurnResolver();
        turnResolver.Setup(fixture.Runtime._moduleBorrowers.SkillTurnBridge);
        fixture.State.timeline.current_tu = 10;
        using var batch = new BattleEventBatch();
        turnResolver.ApplyUnitStatusPeriodicTicksResult(target, 10, batch);
        _test.Eq(target.GetCurrentHp(), 92,
            "frozen spell source must deal 6 through half while the physical source deals 2 after half.");

        CombatEffectDefinition advance = TestSkillDefinitionProjection.BuildEffect(
            "advance_status_ticks",
            statusId: "burning",
            payload: new AdvanceStatusTicksEffectPayloadDefinition(2, 2, "fire")
        );
        BattleStatusTickAdvancePreview preview = resolver.PreviewStatusTickAdvanceTyped(
            spellSource,
            target,
            advance,
            fixture.State,
            BattleStatusTickAdvancePreviewMode.Minimum
        );
        _test.Eq(preview.RawDamage, 10,
            "multi-source advance preview must sum one frozen spell tick and one physical tick.");
        _test.Eq(preview.HpDamage, 8,
            "multi-source advance preview must keep per-source half-resistance behavior.");
        _test.Eq(target.GetCurrentHp(), 92, "multi-source advance preview must remain detached.");

        AttackEffectResolutionResult result = resolver.ResolveEffects(
            spellSource,
            target,
            new[] { advance },
            DamageResolutionContext.Empty().WithBattleState(fixture.State)
        );
        _test.Eq(result.Damage, 8,
            "multi-source advance execution must match its frozen preview.");
        _test.Eq(target.GetCurrentHp(), 84,
            "multi-source advance execution must consume one tick from each source.");
    }

    private void TestMixedDamageTagsFreezeSnapshotFromNewContribution()
    {
        BattleUnitState coldSource = BattleTestFixture.BuildUnit(
            "mixed_cold_source",
            "player",
            new Vector2I(1, 1),
            currentHp: 100
        );
        BattleUnitState fireSource = BattleTestFixture.BuildUnit(
            "mixed_fire_source",
            "player",
            new Vector2I(1, 2),
            currentHp: 100
        );
        BattleUnitState target = BattleTestFixture.BuildUnit(
            "mixed_tag_target",
            "enemy",
            new Vector2I(2, 1),
            currentHp: 100
        );
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "status_spell_snapshot_mixed_tags",
            new Vector2I(5, 3),
            new[] { coldSource, fireSource },
            new[] { target }
        );
        var resolver = new FixedHitMaxDamageResolver();
        fixture.Runtime.ConfigureDamageResolverForTests(resolver);

        CombatEffectDefinition explicitCold = TestSkillDefinitionProjection.BuildEffect(
            "status",
            statusId: "burning",
            power: 4,
            durationTu: 100,
            tickIntervalTu: 10,
            damageTag: "cold"
        );
        resolver.ResolveEffects(
            coldSource,
            target,
            new[] { explicitCold },
            DamageResolutionContext
                .ForSkill("test_mixed_cold_burning")
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithBattleState(fixture.State)
        );

        CombatEffectDefinition defaultFire = TestSkillDefinitionProjection.BuildEffect(
            "status",
            statusId: "burning",
            power: 4,
            durationTu: 100,
            tickIntervalTu: 10
        );
        fireSource.EquipmentSpellCast = BuildSpellCast(
            "test_mixed_fire_burning",
            percentBonus: 50,
            ignoreHalf: true
        );
        resolver.ResolveEffects(
            fireSource,
            target,
            new[] { defaultFire },
            DamageResolutionContext
                .ForSkill("test_mixed_fire_burning")
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithBattleState(fixture.State)
        );

        BattleStatusEffectState applied = target.GetStatusEffect("burning");
        BattleStatusSourceIdentity fireIdentity = BattleStatusSourceIdentity.Skill(
            fireSource.unit_id,
            "test_mixed_fire_burning"
        );
        BattleStatusSourceContributionState fireContribution =
            applied?.GetSourceContributionTyped(fireIdentity);
        _test.Eq(applied?.damage_tag ?? new StringName(""), new StringName(""),
            "mixed source tags must leave the aggregate status damage tag empty.");
        _test.Eq(fireContribution?.DamageTag ?? new StringName(""), new StringName("fire"),
            "the newly applied default burning source must still own its fire tag.");
        _test.Eq(fireContribution?.SpellDamagePercentBonus ?? -1, 50,
            "mixed aggregate tags must not erase the new fire source's frozen spell bonus.");
        _test.True(fireContribution?.SpellIgnoreHalfResistance == true,
            "mixed aggregate tags must not erase the new fire source's frozen half bypass.");
    }

    private void TestSnapshotCloneAndCodecPreserveFrozenSpellModifier()
    {
        BattleStatusSourceIdentity identity = BattleStatusSourceIdentity.Skill(
            "caster",
            "mage_fireball"
        );
        BattleStatusEffectState status = BuildBurning(identity, percentBonus: 25, ignoreHalf: true);
        BattleStatusEffectState clone = status.DuplicateState();
        BattleStatusSourceContributionState cloneContribution =
            clone.GetSourceContributionTyped(identity);
        _test.Eq(cloneContribution?.SpellDamagePercentBonus ?? -1, 25,
            "detached status clone must preserve the frozen spell damage bonus.");
        _test.True(cloneContribution?.SpellIgnoreHalfResistance == true,
            "detached status clone must preserve frozen half-resistance bypass.");

        using GodotProjectionLease<GDictionary> lease = status.ToDictionaryLease();
        BattleStatusEffectState restored = BattleStatusEffectState.FromDictionary(lease.Value);
        BattleStatusSourceContributionState restoredContribution =
            restored?.GetSourceContributionTyped(identity);
        _test.Eq(restoredContribution?.SpellDamagePercentBonus ?? -1, 25,
            "strict status codec must round-trip the frozen spell damage bonus.");
        _test.True(restoredContribution?.SpellIgnoreHalfResistance == true,
            "strict status codec must round-trip frozen half-resistance bypass.");

        status.GetSourceContributionTyped(identity).SpellDamagePercentBonus = 50;
        _test.Eq(restoredContribution?.SpellDamagePercentBonus ?? -1, 25,
            "restored contribution must not alias the live contribution.");
    }

    private void TestNaturalTickUsesFrozenMultiplierAndHalfBypass()
    {
        using BattleTestFixture fixture = CreateFixture("natural");
        BattleUnitState source = fixture.State.GetUnit("natural_source");
        BattleUnitState target = fixture.State.GetUnit("natural_target");
        BattleStatusSourceIdentity identity = BattleStatusSourceIdentity.Skill(
            source.unit_id,
            "mage_fireball"
        );
        target.SetDamageResistanceTyped("fire", "half");
        target.SetStatusEffect(BuildBurning(identity, percentBonus: 25, ignoreHalf: true));

        var turnResolver = new BattleRuntimeSkillTurnResolver();
        turnResolver.Setup(fixture.Runtime._moduleBorrowers.SkillTurnBridge);
        fixture.State.timeline.current_tu = 10;
        using var batch = new BattleEventBatch();
        turnResolver.ApplyUnitStatusPeriodicTicksResult(target, 10, batch);

        _test.Eq(target.GetCurrentHp(), 95,
            "4 fire DOT with frozen +25% must become 5 once, then bypass half resistance.");
        _test.Eq(
            target.GetStatusEffect("burning")?.GetSourceContributionTyped(identity)?.NextTickAtTu ?? -1,
            20,
            "natural tick must consume exactly one source contribution tick.");
    }

    private void TestAdvanceTickExecutionAndPreviewUseSameFrozenModifier()
    {
        using BattleTestFixture fixture = CreateFixture("advance");
        BattleUnitState source = fixture.State.GetUnit("advance_source");
        BattleUnitState target = fixture.State.GetUnit("advance_target");
        BattleStatusSourceIdentity identity = BattleStatusSourceIdentity.Skill(
            source.unit_id,
            "mage_fireball"
        );
        target.SetDamageResistanceTyped("fire", "half");
        target.SetStatusEffect(BuildBurning(identity, percentBonus: 25, ignoreHalf: true));
        CombatEffectDefinition advance = BuildAdvanceEffect();
        using var resolver = new FixedHitMaxDamageResolver();
        SkillDefinition fireball = TestSkillDefinitionProjection.LoadSkillDefinition(
            "mage_fireball"
        );
        resolver.SetSkillDefinitions(
            new System.Collections.Generic.Dictionary<StringName, SkillDefinition>
            {
                [fireball.SkillId] = fireball,
            }
        );

        BattleStatusTickAdvancePreview preview = resolver.PreviewStatusTickAdvanceTyped(
            source,
            target,
            advance,
            fixture.State,
            BattleStatusTickAdvancePreviewMode.Minimum
        );
        _test.Eq(preview.RawDamage, 15,
            "advance preview must apply frozen +25% independently to each of three 4-damage ticks.");
        _test.Eq(preview.HpDamage, 15,
            "advance preview must use the frozen half-resistance bypass.");
        _test.Eq(target.GetCurrentHp(), 100, "advance preview must not mutate the live target.");

        var result = resolver.ResolveEffects(
            source,
            target,
            new[] { advance },
            DamageResolutionContext.Empty().WithBattleState(fixture.State)
        );
        _test.Eq(result.Damage, 15,
            "advance execution must match preview for the frozen spell modifier.");
        _test.Eq(target.GetCurrentHp(), 85,
            "advance execution must apply three independently rounded 5-damage ticks.");
        _test.Eq(
            target.GetStatusEffect("burning")?.GetSourceContributionTyped(identity)?.NextTickAtTu ?? -1,
            40,
            "advance execution must consume exactly the three planned ticks.");
    }

    private static BattleStatusEffectState BuildBurning(
        BattleStatusSourceIdentity identity,
        int percentBonus,
        bool ignoreHalf
    )
    {
        var status = new BattleStatusEffectState { status_id = "burning" };
        status.SetSourceContributionTyped(new BattleStatusSourceContributionState
        {
            Identity = identity,
            Power = 4,
            Stacks = 1,
            DurationTu = 100,
            TickIntervalTu = 10,
            NextTickAtTu = 10,
            TimelineDamageFlatBonus = 4,
            DamageTag = "fire",
            SpellDamagePercentBonus = percentBonus,
            SpellIgnoreHalfResistance = ignoreHalf,
        });
        status.RebuildSourceContributionAggregateTyped();
        return status;
    }

    private static CombatEffectDefinition BuildAdvanceEffect() =>
        TestSkillDefinitionProjection.BuildEffect(
            "advance_status_ticks",
            statusId: "burning",
            payload: new AdvanceStatusTicksEffectPayloadDefinition(3, 1, "fire")
        );

    private static BattleEquipmentSpellCast BuildSpellCast(
        StringName skillId,
        int percentBonus,
        bool ignoreHalf
    )
    {
        var modifier = new EquipmentSpellModifierDefinition
        {
            ModifierId = "test_applied_spell_snapshot",
            DamageTag = "fire",
            DamagePercentBonus = percentBonus,
            IgnoreHalfResistance = ignoreHalf,
        };
        return new BattleEquipmentSpellCast
        {
            SkillId = skillId,
            IsSpell = true,
            IsDirectSpell = true,
            Tags = new System.Collections.Generic.HashSet<StringName> { "fire" },
            DirectTags = new System.Collections.Generic.HashSet<StringName> { "fire" },
            Sources = new[]
            {
                new BattleEquipmentSpellSource(
                    modifier,
                    "test_applied_spell_binding",
                    "test_applied_spell_instance",
                    "test_applied_spell_source"
                ),
            },
            Committed = true,
        };
    }

    private static BattleTestFixture CreateFixture(string prefix)
    {
        BattleUnitState source = BattleTestFixture.BuildUnit(
            $"{prefix}_source",
            "player",
            new Vector2I(1, 1),
            currentHp: 100
        );
        BattleUnitState target = BattleTestFixture.BuildUnit(
            $"{prefix}_target",
            "enemy",
            new Vector2I(2, 1),
            currentHp: 100
        );
        BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            $"status_spell_snapshot_{prefix}",
            new Vector2I(5, 3),
            new[] { source },
            new[] { target }
        );
        fixture.Runtime.ConfigureDamageResolverForTests(new FixedHitMaxDamageResolver());
        return fixture;
    }
}
