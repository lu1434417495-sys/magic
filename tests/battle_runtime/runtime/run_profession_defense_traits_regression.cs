using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_profession_defense_traits_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestPhysicalBoundsAndInterval();
            TestOriginsAndShield();
            TestRootRecoveryAndPreview();
            TestIssueCommandRecovery();
            TestFinalStateAndDeath();
            TestHealingLimitsAndBudgets();
            TestDefenseClone();
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        RequestTestExit(_test.Finish("Profession defense traits regression"));
    }

    private void TestPhysicalBoundsAndInterval()
    {
        foreach (int amount in new[] { 1, 2, 3 })
        foreach (int power in new[] { 0, 1, 2, 3, 4, 8, 20, 40 })
        {
            using var f = new Fixture();
            f.Features(new ProfessionPhysicalReductionEffect(amount, 80));
            int expected = power - Math.Min(amount, power / 2);
            var result = f.Hit(power);
            _test.Eq(result.Damage, expected, $"P={power}, cap={amount} uses floor(P/2).");
            _test.Eq(f.Target.ProfessionDefenseNextEligibleTu, power > 1 ? 80 : 0,
                "Only an actual reduction consumes the shared interval.");
        }
        using var t = new Fixture();
        t.Features(new ProfessionPhysicalReductionEffect(3, 80));
        var root = new BattleRootDamageCommandState(t.State);
        _test.Eq(t.Hit(8, root: root).Damage, 5, "First direct segment reduces three.");
        t.State.timeline.current_tu = 80;
        _test.Eq(t.Hit(8, root: root).Damage, 8, "One root cannot trigger again even after its TU advances.");
        t.State.timeline.current_tu = 79;
        _test.Eq(t.Hit(8).Damage, 8, "79TU is still on cooldown.");
        t.Features(new ProfessionPhysicalReductionEffect(2, 80));
        _test.Eq(t.Hit(8).Damage, 8, "Source projection changes do not reset the shared cooldown.");
        t.State.timeline.current_tu = 80;
        _test.Eq(t.Hit(8).Damage, 6, "80TU is eligible again at the new active tier.");
        using var m = new Fixture(); m.Features(new ProfessionPhysicalReductionEffect(3, 80));
        var mixed = m.Resolver.ResolveEffects(m.Source, m.Target, new[] { Damage(8), Damage(8, "physical_pierce"), Damage(8, "fire") },
            m.Context(new BattleRootDamageCommandState(m.State)));
        _test.Eq(mixed.Damage, 21, "Mixed tags in one package share one profession reduction; fire is unchanged.");
        using var r = new Fixture(); r.Features(new ProfessionPhysicalReductionEffect(3, 80));
        r.Target.SetDamageResistanceTyped("physical_slash", "half");
        _test.Eq(r.Hit(8).Damage, 2, "Ordinary half resistance precedes the physical half-damage cap.");
        using var immune = new Fixture(); immune.Features(new ProfessionPhysicalReductionEffect(3, 80));
        immune.Target.SetDamageResistanceTyped("physical_slash", "immune");
        _test.Eq(immune.Hit(8).Damage, 0, "Ordinary immunity prevents the packet.");
        _test.Eq(immune.Target.ProfessionDefenseNextEligibleTu, 0, "Immunity consumes no profession interval.");
    }

    private void TestOriginsAndShield()
    {
        foreach (var origin in new[] { BattleDamageOriginKind.TimelineUpkeep, BattleDamageOriginKind.Reflection,
            BattleDamageOriginKind.Terrain, BattleDamageOriginKind.SelfDamage, BattleDamageOriginKind.EquipmentAura })
        {
            using var f = new Fixture(); f.Features(new ProfessionPhysicalReductionEffect(3, 80));
            _test.Eq(f.Hit(8, damageOrigin: origin).Damage, 8, $"{origin} is excluded.");
            _test.Eq(f.Target.ProfessionDefenseNextEligibleTu, 0, "Excluded sources preserve budget.");
        }
        foreach (var origin in new[] { BattleEffectOrigin.Counterattack(new BattleAttackActionId(2), "counter"), BattleEffectOrigin.OpportunityAttack() })
        {
            using var f = new Fixture(); f.Features(new ProfessionPhysicalReductionEffect(3, 80));
            _test.Eq(f.Hit(8, effectOrigin: origin).Damage, 5, "Counter and opportunity direct physical hits qualify for defense.");
        }
        using var s = new Fixture(); s.Features(new ProfessionPhysicalReductionEffect(3, 80));
        s.Target.ReplaceShieldStateTyped(20, 20, 200, "holy_barrier", s.Target.unit_id, "test");
        var hit = s.Hit(8);
        _test.Eq(hit.Damage, 0, "Shield absorbs the remaining physical damage.");
        _test.Eq(s.Target.GetShieldStateTyped().CurrentHp, 15, "Profession defense protects shield before absorption.");
        _test.Eq(s.Target.ProfessionDefenseNextEligibleTu, 80, "Shielded effective reduction still consumes interval.");
        using var a = new Fixture(); a.Features(new ProfessionPhysicalReductionEffect(3, 80));
        a.Source.faction_id = a.Target.faction_id;
        _test.Eq(a.Hit(8).Damage, 8, "Friendly damage cannot consume profession defense.");
        _test.Eq(a.Hit(8, tag: "fire").Damage, 8, "Nonphysical damage does not qualify.");
    }

    private void TestRootRecoveryAndPreview()
    {
        using var f = new Fixture(); f.Features(new ProfessionLowHealthRecoveryEffect(35, 40, 40));
        f.Target.SetCurrentHp(40); f.Target.SetCurrentStamina(35);
        var effect = Damage(5);
        var skill = TestSkillDefinitionProjection.BuildSkill("profession_preview",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("profession_preview", effects: new[] { effect }));
        foreach (int pass in new[] { 1, 2 })
        {
            var preview = BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(f.State, f.Source, skill,
                new[] { effect }, new[] { f.Target.unit_id }, f.Resolver, f.Runtime.GetGridService(),
                BattleDamagePreviewRollMode.Average, hasAttackCheck: false);
            _test.Eq(preview.Units[f.Target.unit_id].HpAfter, 75, "Scenario preview includes root-end recovery at exactly 35%.");
            var expected = BattleEquipmentDefenseCommandPreviewRules.ResolveExpected(f.State, f.Source, skill,
                new[] { effect }, new[] { f.Target.unit_id }, f.Resolver, f.Runtime.GetGridService(), 1, false);
            _test.Eq(expected.Units[f.Target.unit_id].HpAfter, 75, "Expected preview includes the same recovery.");
            _test.Eq(f.Target.GetCurrentHp(), 40, "Repeated preview leaves live HP untouched.");
            _test.Eq(f.Target.UsedProfessionRecoveryFeatureIds.Count, 0, "Repeated preview cannot consume a live recovery.");
        }
        f.Command(5, beforeSettle: () => _test.Eq(f.Target.GetCurrentHp(), 35, "No recovery occurs before root settlement."));
        _test.Eq(f.Target.GetCurrentHp(), 75, "Canonical root callback restores fixed raw40 HP.");
        _test.Eq(f.Target.GetCurrentStamina(), 75, "Canonical root callback restores40 stamina.");
        _test.Eq(f.Target.UsedProfessionRecoveryFeatureIds.Count, 1, "Successful recovery consumes one battle use.");
        f.Target.SetCurrentHp(30); f.Command(1);
        _test.Eq(f.Target.GetCurrentHp(), 29, "A later root cannot reuse the recovery.");
    }

    private void TestFinalStateAndDeath()
    {
        using (var f = new Fixture())
        {
            f.Features(new ProfessionLowHealthRecoveryEffect(35, 40, 40)); f.Target.SetCurrentHp(40);
            f.Command(10, beforeSettle: () => f.Target.SetCurrentHp(36));
            _test.Eq(f.Target.GetCurrentHp(), 36, "Final synchronous healing above threshold suppresses recovery.");
            _test.Eq(f.Target.UsedProfessionRecoveryFeatureIds.Count, 0, "Suppressed recovery remains unused.");
        }
        using (var f = new Fixture())
        {
            f.Features(new ProfessionLowHealthRecoveryEffect(35, 40, 40)); f.Target.SetCurrentHp(40);
            f.Command(10, beforeSettle: () => { f.Target.MarkDead(); f.Target.ReviveWithHp(20, 100); });
            _test.Eq(f.Target.GetCurrentHp(), 20, "Death then synchronous revive cannot qualify from final alive state.");
            _test.Eq(f.Target.UsedProfessionRecoveryFeatureIds.Count, 0, "Death suppression preserves unused budget.");
        }
        foreach (var origin in new[] { BattleEffectOrigin.OpportunityAttack(), BattleEffectOrigin.Counterattack(new BattleAttackActionId(2), "counter") })
        {
            using var f = new Fixture(); f.Features(new ProfessionLowHealthRecoveryEffect(35, 40, 40)); f.Target.SetCurrentHp(30);
            f.Command(1, origin: origin);
            _test.Eq(f.Target.GetCurrentHp(), 29, "Enemy reaction roots cannot trigger low-health recovery.");
        }
        using (var f = new Fixture())
        {
            f.Features(new ProfessionLowHealthRecoveryEffect(35, 40, 40)); f.Target.SetCurrentHp(30);
            f.Target.ReplaceShieldStateTyped(20, 20, 200, "holy_barrier", f.Target.unit_id, "test");
            f.Command(1);
            _test.Eq(f.Target.GetCurrentHp(), 30, "Shield-only damage supplies no actual HP-loss fact.");
        }
    }

    private void TestIssueCommandRecovery()
    {
        using var f = new Fixture();
        var effect = Damage(5);
        var skill = TestSkillDefinitionProjection.BuildSkill("profession_formal_attack", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("profession_formal_attack", effects: new[] { effect },
                targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 3, apCost: 1, attackResolutionMode: "direct_effect"));
        f.Runtime.setup(null, new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
        f.Runtime.SetupStateForTests(f.State);
        f.Features(new ProfessionLowHealthRecoveryEffect(35, 40, 40));
        f.Target.SetCurrentHp(40); f.Target.SetCurrentStamina(35);
        f.Source.AddKnownActiveSkill(skill.SkillId); f.Source.SetKnownSkillLevelTyped(skill.SkillId, 1);
        f.Source.SetCurrentAp(2); f.State.active_unit_id = f.Source.unit_id;
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = f.Source.unit_id,
            skill_id = skill.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
            target_unit_id = f.Target.unit_id, target_coord = f.Target.GetAnchorCoord() };
        command.AddTargetUnitId(f.Target.unit_id);
        var preview = f.Runtime.PreviewCommand(command);
        try { _test.True(preview.allowed, "Formal ordinary enemy command is legal before execution."); }
        finally { BattleTestFixture.DisposeBattlePreview(preview); }
        _test.Eq(f.Target.GetCurrentHp(), 40, "Formal command preview preserves live HP.");
        _test.Eq(f.Target.UsedProfessionRecoveryFeatureIds.Count, 0, "Formal command preview preserves live recovery budget.");
        _test.Eq(f.Source.GetCurrentAp(), 2, "Formal command preview preserves the attacker's real AP.");
        _test.True(ReferenceEquals(f.Runtime.GetState(), f.State)
            && ReferenceEquals(f.State.GetUnit(f.Source.unit_id), f.Source)
            && ReferenceEquals(f.State.GetUnit(f.Target.unit_id), f.Target), "Formal command fixture retains canonical state and unit references.");
        _test.Eq(f.State.PhaseKind, BattlePhaseKind.UnitActing, "Formal command fixture is in the acting phase.");
        using var result = f.Runtime.IssueCommand(command);
        _test.Eq(f.Source.GetCurrentAp(), 1,
            $"Formal command pays one AP. phase={f.State.PhaseKind}, active={f.State.active_unit_id}, logs={string.Join(" | ", result.LogLinesTyped)}");
        _test.Eq(f.Target.GetCurrentHp(), 75, "IssueCommand reaches the shared RootSettled recovery automatically.");
        _test.Eq(f.Target.GetCurrentStamina(), 75, "IssueCommand restores both resources in its root completion.");
        _test.Eq(f.Target.UsedProfessionRecoveryFeatureIds.Count, 1, "IssueCommand records the actual battle use.");
    }

    private void TestHealingLimitsAndBudgets()
    {
        foreach (int multiplier in new[] { 0, 50, 100 })
        {
            using var f = new Fixture(); f.Features(new ProfessionLowHealthRecoveryEffect(35, 40, 40));
            f.Target.SetCurrentHp(20); f.Target.SetCurrentStamina(95);
            f.Target.SetStatusEffect(new BattleStatusEffectState { status_id = "healing_limit", stacks = 1, duration = 200, heal_multiplier_percent = multiplier });
            f.Command(1);
            _test.Eq(f.Target.GetCurrentHp(), 19 + 40 * multiplier / 100, "Target healing limits apply to fixed raw recovery.");
            _test.Eq(f.Target.GetCurrentStamina(), 100, "Stamina restoration clips to deficit independently.");
            _test.Eq(f.Target.UsedProfessionRecoveryFeatureIds.Count, 1, "Stamina-only restoration consumes the use even under heal prohibition.");
        }
        using var z = new Fixture(); z.Features(new ProfessionLowHealthRecoveryEffect(35, 40, 40));
        z.Target.SetCurrentHp(20); z.Target.SetCurrentStamina(100);
        z.Target.SetStatusEffect(new BattleStatusEffectState { status_id = "heal_block", stacks = 1, duration = 200, heal_multiplier_percent = 0 });
        z.Command(1);
        _test.Eq(z.Target.UsedProfessionRecoveryFeatureIds.Count, 0, "Zero actual recovery of both resources consumes nothing.");
        z.Target.EraseStatusEffect("heal_block"); z.Command(1);
        _test.Eq(z.Target.GetCurrentHp(), 58, "A later eligible root may use the preserved recovery.");
    }

    private void TestDefenseClone()
    {
        using var f = new Fixture(); f.Features(new ProfessionPhysicalReductionEffect(3, 80));
        var root = new BattleRootDamageCommandState(f.State);
        var context = f.Context(root);
        var preview = f.Resolver.PreviewDamageEffectTyped(f.Source, f.Target, Damage(8), context,
            BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected);
        _test.Eq(preview.Damage, 5, "Canonical compact preview consumes a detached defense.");
        _test.Eq(f.Target.ProfessionDefenseNextEligibleTu, 0, "Compact preview leaves live defense interval unchanged.");
        _test.False(root.HasProfessionDefenseUse(f.Target.unit_id), "Compact preview leaves live root facts unchanged.");
        _test.Eq(f.Hit(8, root: root).Damage, 5, "Live command still has the defense after preview.");
        _test.True(root.Clone().HasProfessionDefenseUse(f.Target.unit_id), "Detached root clone preserves once-per-root facts.");
    }

    private static CombatEffectDefinition Damage(int amount, StringName tag = default) => BattleRuntimeEffectDefinitions.Create(
        effectType: "damage", power: amount, damageTag: tag == null || tag == "" ? new StringName("physical_slash") : tag,
        maxSkillLevel: -1);

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleUnitState Source = BattleTestFixture.BuildUnit("source", "enemy", new(1, 1), currentHp: 1000);
        internal readonly BattleUnitState Target = BattleTestFixture.BuildUnit("target", "player", new(2, 1), currentHp: 100);
        private readonly BattleTestFixture _fixture;
        internal BattleRuntimeModule Runtime => _fixture.Runtime;
        internal BattleState State => _fixture.State;
        internal BattleDamageResolver Resolver => Runtime.GetDamageResolver();
        internal Fixture()
        {
            Source.SetUnarmedWeaponProjectionTyped(); Target.SetUnarmedWeaponProjectionTyped();
            Target.attribute_snapshot.SetValue("stamina_max", 100);
            _fixture = BattleTestFixture.CreateFlatBattle("profession_defense", new(5, 5), new[] { Target }, new[] { Source });
        }
        internal void Features(params ProfessionFeatureEffect[] effects) => Target.SetProfessionFeaturesTyped(effects.Select((e, i) =>
            new ActiveProfessionFeature("test_profession", $"feature_{i}", "Test feature", "", 20, e)).ToArray());
        internal DamageResolutionContext Context(BattleRootDamageCommandState root, BattleEffectOrigin origin = null) =>
            DamageResolutionContext.ForSkill("test_attack").WithBattleState(State).WithDamageRollMode("average")
                .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithAttackAction(new BattleAttackActionContext(new BattleAttackActionId(1), 1,
                    origin ?? BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon, root));
        internal AttackEffectResolutionResult Hit(int power, BattleRootDamageCommandState root = null,
            BattleDamageOriginKind damageOrigin = BattleDamageOriginKind.MainDirectEffect,
            BattleEffectOrigin effectOrigin = null, StringName tag = default) => Resolver.ResolveEffects(Source, Target,
                new[] { Damage(power, tag) }, Context(root ?? new BattleRootDamageCommandState(State), effectOrigin).WithDamageOriginKind(damageOrigin));
        internal void Command(int power, Action beforeSettle = null, BattleEffectOrigin origin = null)
        {
            using var batch = new BattleEventBatch();
            using var boundary = Runtime.BeginReactionBoundary(batch);
            using var originScope = Runtime.EffectExecutionContext.Push(origin ?? BattleEffectOrigin.PlayerCommand());
            using (var attack = Runtime.BeginLogicalAttack(BattleAttackDeliveryKind.MeleeWeapon))
            {
                Resolver.ResolveEffects(Source, Target, new[] { Damage(power) },
                    Context(attack.Context.RootDamageState).WithAttackAction(attack.Context));
                attack.Complete();
            }
            beforeSettle?.Invoke();
            boundary.Complete();
        }
        public void Dispose() => _fixture.Dispose();
    }
}
