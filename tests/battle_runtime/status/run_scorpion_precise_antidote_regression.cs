using System;
using System.Linq;
using Godot;

public partial class run_scorpion_precise_antidote_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            using var registry = new ProgressionContentRegistry(loadDefaultContent: false);
            registry.Rebuild();
            var skill = registry.GetSkillDefinitionsTyped()["equipment_scorpion_antidote"];
            var dispel = skill.CombatProfile.EffectDefinitions.Single(e => e.EffectKind == BattleEffectKind.DispelMagic);
            _test.Eq(dispel.DispelRequiredStatusId, "poisoned", "Production antidote targets poisoned exactly.");
            var source = BattleTestFixture.BuildUnit("healer", "player", new Vector2I(1, 1), currentHp: 30);
            var target = BattleTestFixture.BuildUnit("patient", "player", new Vector2I(2, 1), currentHp: 30);
            var poison = BattleRuntimeEffectDefinitions.Status("poisoned", 1, 20, undispellable: true);
            var a = BattleStatusSourceIdentity.Skill("a", "poison_a");
            var b = BattleStatusSourceIdentity.Skill("b", "poison_b");
            var status = BattleStatusSemanticTable.MergeStatus(poison, "a", null, "poisoned", a);
            var longer = TestSkillDefinitionProjection.BuildEffect("status", statusId: "poisoned", durationTu: 40);
            status = BattleStatusSemanticTable.MergeStatus(longer, "b", status, "poisoned", b);
            using (var lease = status.ToDictionaryLease())
            {
                var restored = BattleStatusEffectState.FromDictionary(lease.Value);
                _test.True(restored?.GetSourceContributionTyped(a)?.DispellableHarmful == false && restored?.GetSourceContributionTyped(b)?.DispellableHarmful == true, "Strict battle codec preserves each source permission.");
                using var oldPayload = lease.Value.Duplicate(true);
                var sources = oldPayload["source_contributions"].AsGodotArray();
                sources[0].AsGodotDictionary().Remove("dispellable_harmful");
                _test.True(BattleStatusEffectState.FromDictionary(oldPayload) == null, "Old contribution payload without permissions is rejected.");
                status = restored;
            }
            target.SetStatusEffect(status);
            target.SetStatusEffect(new BattleStatusEffectState { status_id = "paralyzed", stacks = 1, power = 1, duration = 30 });
            _test.Eq(status.GetSourceContributionsTyped().Count, 2, "Poison preserves two sources.");
            _test.False(status.GetSourceContributionTyped(a).DispellableHarmful, "Protected source retains its own permission.");
            _test.True(status.GetSourceContributionTyped(b).DispellableHarmful, "Ordinary source remains removable.");
            _test.Eq(new BattleUnitReadView(target).GetAttackRollPenalty(), 2, "Overlapping poisons apply one attack penalty.");
            new BattleDamageResolver().ResolveEffects(source, target, new[] { dispel }, DamageResolutionContext.Empty());
            status = target.GetStatusEffect("poisoned");
            _test.True(status != null && status.GetSourceContributionsTyped().Count == 1, "Antidote removes one source and retains the other.");
            _test.True(status?.GetSourceContributionTyped(a) != null && status.GetSourceContributionTyped(b) == null, "Only the removable source is removed, even when the protected source sorts first.");
            _test.True(target.HasStatusEffect("paralyzed"), "Antidote does not remove paralysis.");
            _test.Eq(new BattleUnitReadView(target).GetAttackRollPenalty(), 2, "Remaining poison still applies one penalty.");
            var remaining = status?.GetSourceContributionsTyped().Single();
            int due = remaining?.DurationTu ?? 0;
            var advanced = BattleStatusSemanticTable.AdvanceTimelineDurationResult(status, due);
            _test.True(advanced.Expired, "Remaining source expires at its own duration.");
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Scorpion precise antidote regression"));
    }
}
