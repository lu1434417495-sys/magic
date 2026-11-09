using System;
using System.Collections.Generic;
using Godot;

public partial class run_granted_skill_settlement_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            foreach (string scenario in new[] { "survive", "death", "removed", "replaced", "cancel", "ended" })
                CheckSettlement(scenario);
            CheckPreview();
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Granted skill final root settlement regression"));
    }

    private static EquipmentAbilityBindingDefinition Binding() => new()
    {
        BindingId = "settlement_probe",
        GrantedActions = new[] { new EquipmentGrantedActionDefinition { GrantedActionId = "grant", SkillId = "probe" } },
        Reactions = new[] { new EquipmentAbilityReactionDefinition
        {
            ReactionId = "activate", Trigger = EquipmentAbilityTriggerKind.OnGrantedSkillUsed,
            Timing = EquipmentAbilityTimingKind.AfterRootSettled,
            Actions = new[] { new EquipmentAbilityActionDefinition
            {
                ActionId = "status", Kind = EquipmentAbilityActionKind.ApplyStatus,
                PayloadDefinition = new ApplyStatusActionPayloadDefinition
                { TargetSelector = "source", StatusId = "settlement_status", DurationTu = 300, StackDelta = 1, StackLimit = 1 },
            } },
        } },
    };

    private static void Equip(BattleUnitState unit, string instance = "instance") =>
        unit.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = "source", SourceEquipmentInstanceId = instance,
            SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
            EquipmentDefId = "probe", AbilityIds = new() { "settlement_probe" },
        } }, null);

    private static bool HasStatus(BattleUnitState unit)
    {
        foreach (var status in unit.GetStatusEffectsTyped()) if (status.status_id == "settlement_status") return true;
        return false;
    }

    private void CheckSettlement(string scenario)
    {
        var owner = BattleTestFixture.BuildUnit("wearer", "player", new(1, 1), currentHp: 100);
        var enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(2, 1), currentHp: 100);
        using var fixture = BattleTestFixture.CreateFlatBattle("settlement", new(5, 5), new[] { owner }, new[] { enemy });
        var runtime = fixture.Runtime;
        runtime._equipmentAbilityBindingIndex["settlement_probe"] = Binding();
        Equip(owner);
        var service = runtime.GetEquipmentAbilityRuntimeService();
        var original = runtime._attackActionCoordinator.RootCompleted;
        runtime._attackActionCoordinator.RootCompleted = (root, batch) =>
        {
            original?.Invoke(root, batch);
            _test.False(HasStatus(owner), scenario + ": new status is absent during root reactions");
            if (scenario == "death")
            {
                runtime.GetDamageResolver().ResolveEffects(enemy, owner,
                    new[] { BattleRuntimeEffectDefinitions.Create("damage", power: 1000, damageTag: "psychic") },
                    DamageResolutionContext.Empty().WithBattleState(fixture.State)
                        .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction));
                runtime.HandleUnitDefeatedByRuntimeEffect(owner, enemy, batch, "late defeat", new BattleDefeatHandlingOptions());
            }
            if (scenario == "removed") owner.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
            if (scenario == "replaced") Equip(owner, "replacement");
            if (scenario == "ended") batch.battle_ended = true;
        };
        using var events = new BattleEventBatch();
        BattleRootDamageCommandState captured = null;
        using (var boundary = runtime.BeginReactionBoundary(events))
        using (runtime.EffectExecutionContext.Push(BattleEffectOrigin.PlayerCommand()))
        {
            service.ResolveGrantedSkillUsed(new BattleEquipmentAbilityGrantedSkillUsedContext
            { SourceUnit = owner, TargetUnit = enemy, BattleState = fixture.State, Batch = events,
              BindingId = "settlement_probe", GrantedActionId = "grant", SkillId = "probe" });
            captured = runtime._attackActionCoordinator.CurrentRootDamageState;
            _test.False(HasStatus(owner), scenario + ": no immediate activation");
            _test.Eq(captured.Clone().TakeGrantedSkillSettlements().Length, 0, "Detached root does not inherit pending activation");
            if (scenario == "cancel") runtime._attackActionCoordinator.AbortActiveBoundary();
            else boundary.Complete();
        }
        _test.Eq(HasStatus(owner), scenario == "survive", scenario + ": final activation outcome");
        _test.Eq(captured.TakeGrantedSkillSettlements().Length, 0, scenario + ": root releases queue");
        runtime._attackActionCoordinator.RootCompleted = original;
    }

    private void CheckPreview()
    {
        var owner = BattleTestFixture.BuildUnit("wearer", "player", new(1, 1), currentHp: 100);
        var enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(2, 1), currentHp: 100);
        using var fixture = BattleTestFixture.CreateFlatBattle("settlement_preview", new(5, 5), new[] { owner }, new[] { enemy });
        fixture.Runtime._equipmentAbilityBindingIndex["settlement_probe"] = Binding();
        Equip(owner);
        var actions = new List<BattleEquipmentAbilityActionPreviewResult>();
        fixture.Runtime.GetEquipmentAbilityRuntimeService().ResolveGrantedSkillUsed(new BattleEquipmentAbilityGrantedSkillUsedContext
        { SourceUnit = owner, TargetUnit = enemy, BattleState = fixture.State,
          BindingId = "settlement_probe", GrantedActionId = "grant", SkillId = "probe",
          IsPreview = true, IsDetachedPreview = true, PreviewActionSink = actions.Add });
        _test.False(HasStatus(owner), "Preview must not grant protection before unmodeled root reactions");
        _test.Eq(actions.Count, 1, "Preview exposes deferred activation");
        _test.True(actions[0].Conditional && !actions[0].Guaranteed && !actions[0].Supported,
            "Unknown final survival is explicit rather than falsely guaranteed");
    }
}
