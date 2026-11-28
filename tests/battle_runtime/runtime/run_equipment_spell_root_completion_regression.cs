using System;
using System.Linq;
using Godot;

public partial class run_equipment_spell_root_completion_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestCompletionAfterLateReaction(false, false);
            TestCompletionAfterLateReaction(false, true);
            TestCompletionAfterLateReaction(true, false);
            TestCompletionAfterLateReaction(true, true);
            TestRootCompletionGeneratedReactionsDrainBeforeSettlement();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Equipment spell root completion regression"));
    }

    private void TestCompletionAfterLateReaction(bool survives, bool consumed)
    {
        var wearer = BattleTestFixture.BuildUnit("wearer", "player", new(1, 1), currentHp: 100);
        var witness = BattleTestFixture.BuildUnit("witness", "player", new(0, 1), currentHp: 100);
        var enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(2, 1), currentHp: 100);
        using var fixture = BattleTestFixture.CreateFlatBattle("spell_root", new(5, 5), new[] { wearer, witness }, new[] { enemy });
        var runtime = fixture.Runtime;
        var insight = new EquipmentSpellModifierDefinition { ModifierId = "insight", InsightDurationTu = 120 };
        var refund = new EquipmentSpellModifierDefinition
        {
            ModifierId = "refund", RefundTrigger = EquipmentSpellRefundTrigger.InsightConsumed,
            RefundPaidMpPercent = 20, RefundCapKind = EquipmentSpellRefundCapKind.PaidCostPercentOnly,
            RefundCooldownTu = 60, RefundMaxUsesPerBattle = 3,
        };
        BattleTestFixture.PublishEquipmentAbilityBinding(runtime, new EquipmentAbilityBindingDefinition
        { BindingId = "binding", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { insight, refund })});
        wearer.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = "source", SourceEquipmentInstanceId = "instance",
            SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
            EquipmentDefId = "probe", AbilityIds = new() { "binding" },
        } }, null);
        wearer.attribute_snapshot.SetValue("mp_max", 1000);
        wearer.SetCurrentMp(0);
        wearer.EquipmentRitualState = new BattleEquipmentRitualState
        {
            Phase = BattleEquipmentRitualPhase.Active, ExpiresAtTu = 300,
            FrozenSaveAbilityValue = 10,
            Profile = new EquipmentRitualProfileDefinition
            {
                EndSaveAbility = "constitution", EndSaveDc = 15, HpMaxPenalty = 10,
                PreparationDurationTu = 80, PreparationMaxUses = 3, PreparationCooldownTu = 60,
                PreparationDiceCount = 3, PreparationDiceSides = 6, PreparationDamageTag = "psychic",
            },
        };
        var refundSource = new BattleEquipmentSpellSource(refund, "binding", "instance", "source");
        var cast = new BattleEquipmentSpellCast
        {
            SkillId = "probe", IsSpell = true, Committed = true, ResolutionCompleted = true,
            PaidMp = 200, InsightConsumed = consumed, InsightProfile = insight,
            Sources = new[] { new BattleEquipmentSpellSource(insight, "binding", "instance", "source"), refundSource },
        };
        cast.InsightAffectedTargets.Add(enemy.unit_id);
        wearer.EquipmentInsightState.Marks[witness.unit_id] = 120;
        witness.EquipmentInsightState.Marks[wearer.unit_id] = 120;
        var service = runtime.GetEquipmentAbilityRuntimeService();
        var originalComplete = runtime._attackActionCoordinator.RootCompleted;
        runtime._attackActionCoordinator.RootCompleted = (root, eventBatch) =>
        {
            originalComplete?.Invoke(root, eventBatch);
            _test.False(cast.CompletionSettled, "Root reactions must run before spell completion settles.");
            _test.Eq(wearer.GetCurrentMp(), 0, "No MP may be refunded before the late root reaction.");
            _test.False(wearer.EquipmentInsightState.Marks.ContainsKey(enemy.unit_id), "No new mark may precede the root reaction.");
            _test.Eq(wearer.EquipmentRitualState.PreparationsGranted, 0, "No preparation may precede the root reaction.");
            if (!survives)
            {
                using (runtime.EffectExecutionContext.Push(BattleEffectOrigin.EquipmentDirectReaction()))
                    runtime.GetDamageResolver().ResolveEffects(enemy, wearer,
                        new[] { BattleRuntimeEffectDefinitions.Create("damage", power: 1000, damageTag: "psychic") },
                        DamageResolutionContext.Empty().WithBattleState(fixture.State)
                            .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction));
                _test.False(wearer.IsAlive(), "The late root damage must actually defeat the wearer.");
                runtime.HandleUnitDefeatedByRuntimeEffect(wearer, enemy, eventBatch, "late root defeat", new BattleDefeatHandlingOptions());
                _test.Eq(wearer.EquipmentInsightState.Marks.Count, 0, "Death immediately clears the wearer's marks.");
                _test.False(witness.EquipmentInsightState.Marks.ContainsKey(wearer.unit_id), "Death immediately clears other owners' marks on the victim.");
            }
        };
        using var batch = new BattleEventBatch();
        using (var boundary = runtime.BeginReactionBoundary(batch))
        using (runtime.EffectExecutionContext.Push(BattleEffectOrigin.PlayerCommand()))
        {
            wearer.EquipmentSpellCast = cast;
            BattleEquipmentSpellRules.Complete(service, wearer, 0);
            BattleEquipmentSpellRules.Complete(service, wearer, 0);
            var detachedPending = runtime._attackActionCoordinator.CurrentRootDamageState.Clone().TakeSpellCompletions();
            _test.Eq(detachedPending.Length, 1, "Repeated completion notification registers one pending cast.");
            _test.False(ReferenceEquals(detachedPending[0].Cast, cast), "Detached root completion owns an independent cast clone.");
            detachedPending[0].Cast.InsightConsumed = !consumed;
            _test.Eq(cast.InsightConsumed, consumed, "Detached completion cannot mutate the live cast.");
            wearer.EquipmentSpellCast = null; // The production skill scope restores its previous value before root completion.
            boundary.Complete();
            _test.Eq(runtime._attackActionCoordinator.CurrentRootDamageState.TakeSpellCompletions().Length, 0,
                "Settlement releases all pending cast references from the root.");
        }
        _test.True(cast.CompletionSettled, "The frozen command cast settles once even after its unit scope is gone.");
        BattleEquipmentSpellRules.SettleCompletion(service, wearer, cast, 0);
        _test.Eq(wearer.GetCurrentMp(), survives && consumed ? 40 : 0, "Only a surviving consuming command refunds MP once.");
        _test.Eq(wearer.GetPerBattleChargeTyped(refundSource.StateKey("refund_uses")), survives && consumed ? 1 : 0,
            "Late death cannot consume a refund use.");
        _test.Eq(wearer.GetPerBattleChargeTyped(refundSource.StateKey("refund_cooldown")), survives && consumed ? 60 : 0,
            "Late death cannot start refund cooldown.");
        _test.Eq(wearer.EquipmentRitualState.PreparationsGranted, survives && consumed ? 1 : 0,
            "Only a surviving command grants a single ritual preparation.");
        _test.Eq(wearer.EquipmentInsightState.Marks.ContainsKey(enemy.unit_id), survives && !consumed,
            "Only a surviving non-consuming command publishes the new mark.");
        runtime._attackActionCoordinator.RootCompleted = originalComplete;
    }

    private void TestRootCompletionGeneratedReactionsDrainBeforeSettlement()
    {
        var effects = new BattleEffectExecutionContextService();
        using var coordinator = new BattleAttackActionCoordinator(effects, new BattleReactionBoundaryLimits(4, 20));
        var drain = new DeferredDrain();
        coordinator.BindDrainOwner(drain);
        bool survived = true;
        bool settled = false;
        coordinator.RootCompleted = (_, _) => drain.Pending = () => survived = false;
        coordinator.RootSettled = (_, _) =>
        {
            _test.False(survived, "A reaction queued by root retaliation/pursuit drains before rewards settle.");
            settled = true;
        };
        using var batch = new BattleEventBatch();
        using var boundary = coordinator.BeginReactionBoundary(batch);
        boundary.Complete();
        _test.True(settled, "The root reaches its final settlement stage.");
        _test.Eq(drain.Count, 2, "The root drains initial reactions and root-completion-generated reactions.");
    }

    private sealed class DeferredDrain : IBattleReactionDrainOwner
    {
        internal Action Pending;
        internal int Count;
        public void Drain(BattleEventBatch batch) { Count++; var action = Pending; Pending = null; action?.Invoke(); }
        public void AbortBoundary() { Pending = null; }
    }
}
