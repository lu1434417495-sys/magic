using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;

public partial class run_preview_read_boundary_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ReadInterfacesDoNotReturnOwners();
            BonusStepViewFreezesBorrowedCoordinates();
            UnitCopiesFreezeSpellCollections();
            QueriesAndNestedPreviewsKeepOwnersUnchanged();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Preview read boundary regression"));
    }

    private void ReadInterfacesDoNotReturnOwners()
    {
        foreach (Type surface in new[] { typeof(IBattleSkillPreviewRuntimePort), typeof(IBattleCommandPreviewRuntimePort), typeof(IBattleSkillBarrierPreviewQuery),
            typeof(IBattleSkillResolutionPreviewQuery), typeof(BattleStateReadView),
            typeof(BattleUnitReadView), typeof(BattleStatusReadView), typeof(BattleCellReadView),
            typeof(BattleSequentialLineHitPreviewPlan), typeof(BattleLineThroughAttackPreviewPlan),
            typeof(BattleDirectionalPiercingPreviewPlan) })
        {
            foreach (MethodInfo member in surface.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (member.Name.StartsWith("Duplicate", StringComparison.Ordinal)) continue;
                _test.False(ContainsMutableOwner(member.ReturnType),
                    $"Read surface {surface.Name}.{member.Name} must not return a writable gameplay owner.");
            }
        }
    }

    private static bool ContainsMutableOwner(Type type)
    {
        if (type == typeof(BattleRuntimeModule) || type == typeof(BattleChargeResolver)
            || type == typeof(BattleLayeredBarrierService) || type == typeof(BattleAttackCheckPolicyService)
            || type == typeof(BattleRepeatAttackResolver) || type == typeof(BattleSkillResolutionRules)
            || type == typeof(BattleGridService)
            || type == typeof(BattleState) || type == typeof(BattleUnitState)
            || type == typeof(BattleCellState) || type == typeof(BattleStatusEffectState)) return true;
        if (type.IsArray) return ContainsMutableOwner(type.GetElementType());
        return type.IsGenericType && type.GetGenericArguments().Any(ContainsMutableOwner);
    }

    private void BonusStepViewFreezesBorrowedCoordinates()
    {
        var coords = new List<Vector2I> { new(2, 3) };
        var state = new BattleState
        {
            BonusStep = new BattleBonusStepOpportunity("actor", "anchor", "source", "usage", null, coords),
        };
        BattleBonusStepOpportunity captured = state.AsReadView().BonusStep;
        coords[0] = new(9, 9);
        _test.Eq(captured.FrozenTargetCoords[0], new Vector2I(2, 3),
            "Bonus-step read projection freezes externally supplied coordinate storage.");
        if (captured.FrozenTargetCoords is IList<Vector2I> list)
            _test.True(list.IsReadOnly, "Bonus-step coordinates cannot be cast back to a writable owner collection.");
    }

    private void UnitCopiesFreezeSpellCollections()
    {
        var observations = new[] { new BattleTemporarySkillObservationFact("observer", "spell", 2, 10) };
        var unit = BattleTestFixture.BuildUnit("spell_clone", "player", Vector2I.Zero);
        unit.EquipmentSpellCast = new BattleEquipmentSpellCast { TemporarySkillObservations = observations };
        using var scope = new BattleDetachedUnitPreviewScope(unit);
        observations[0] = observations[0] with { Level = 9 };
        _test.Eq(scope.Actor.EquipmentSpellCast.TemporarySkillObservations[0].Level, 2,
            "A detached actor must not retain writable collection aliases from its source spell cast.");
        BattleTestFixture.DisposeBattleUnit(unit);
    }

    private void QueriesAndNestedPreviewsKeepOwnersUnchanged()
    {
        var actor = BattleTestFixture.BuildUnit("read_actor", "player", new(1, 1), currentAp: 4, currentHp: 80);
        var target = BattleTestFixture.BuildUnit("read_target", "enemy", new(2, 1), currentHp: 60);
        using var fixture = BattleTestFixture.CreateFlatBattle("read_boundary", new(6, 5), new[] { actor }, new[] { target });
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 3);
        var skill = TestSkillDefinitionProjection.BuildSkill("read_boundary_skill", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("read_boundary_skill", effects: new[] { effect },
                targetMode: "unit", targetTeamFilter: "enemy", rangeValue: 4));
        var skills = new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill };
        fixture.Runtime.setup(skill_definitions: skills);
        fixture.Runtime.SetupStateForTests(fixture.State);
        actor.AddKnownActiveSkill(skill.SkillId);
        actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
        fixture.State.active_unit_id = actor.unit_id;
        target.SetStatusEffect(new BattleStatusEffectState { status_id = "poisoned", stacks = 1, power = 2, duration = 30 });
        var context = new BattleAiContext { state = fixture.State, unit_state = actor, grid_service = fixture.Runtime.GetGridService() };
        context.SetSkillDefinitions(skills);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        IBattleSkillPreviewRuntimePort port = fixture.Runtime._moduleBorrowers.SkillPreviewBridge;
        BattleStateReadView state = port.GetStateView();
        BattleUnitReadView actorView = state.GetUnit(actor.unit_id);
        BattleUnitReadView targetView = state.GetUnit(target.unit_id);
        _test.True(port.CanObserveTarget(actorView, targetView), "Canonical observation is reachable through the narrow query.");
        port.EstimateSave(actorView, targetView, effect, BattleSaveContext.ForSkill(skill.SkillId));
        _ = state.Units().Select(unit => unit.CurrentHp).ToArray();
        _ = targetView.StatusEffects().Select(status => status.Power).ToArray();

        var copies = new BattlePreviewUnitCopies(state);
        BattleUnitState copy = copies.Get(actorView);
        _test.True(ReferenceEquals(copy, copies.GetUnit(actor.unit_id)), "A self-target rule shares one detached unit owner.");
        copy.SetCurrentHp(7);
        _test.Eq(actor.GetCurrentHp(), 80, "Mutating a rule-local unit copy never reaches the battle owner.");
        BattleUnitState targetCopy = copies.Get(targetView);
        targetCopy.GetStatusEffect("poisoned").power = 99;
        _test.Eq(targetView.GetStatusPower("poisoned"), 2, "Nested status data is isolated in an explicit unit copy.");

        using (var outer = new BattleDetachedUnitPreviewScope(actorView))
        {
            outer.Actor.SetCurrentHp(23);
            using (var inner = new BattleDetachedUnitPreviewScope(outer.ReadView))
            {
                _test.Eq(inner.Actor.GetCurrentHp(), 23, "Nested actor preview starts from its parent projection.");
                inner.Actor.SetCurrentHp(5);
                _test.Eq(outer.Actor.GetCurrentHp(), 23, "Nested actor preview cannot mutate its parent.");
            }
            _test.Eq(actor.GetCurrentHp(), 80, "Disposing a nested preview cannot mutate the live actor.");
        }

        BattleDetachedPreviewState detached = port.CreateDetachedAttackPreview(actorView, actorView);
        _test.True(ReferenceEquals(detached.GetUnit(actor.unit_id), detached.State.GetUnit(actor.unit_id)),
            "A detached self-attack resolves through one state owner.");
        detached.GetUnit(actor.unit_id).SetCurrentHp(19);
        using (var nestedRuntime = new BattleRuntimeModule())
        {
            nestedRuntime.SetupStateForTests(detached.State);
            IBattleSkillPreviewRuntimePort nestedPort = nestedRuntime._moduleBorrowers.SkillPreviewBridge;
            BattleUnitReadView nestedActor = nestedPort.GetStateView().GetUnit(actor.unit_id);
            var nested = nestedPort.CreateDetachedAttackPreview(nestedActor, nestedActor);
            _test.Eq(nested.GetUnit(actor.unit_id).GetCurrentHp(), 19, "Nested detached state reads the current parent projection.");
            nested.GetUnit(actor.unit_id).SetCurrentHp(1);
            _test.Eq(detached.GetUnit(actor.unit_id).GetCurrentHp(), 19, "Nested detached writes stay in their scope.");
        }

        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id,
            skill_id = skill.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
            target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord() };
        command.AddTargetUnitId(target.unit_id);
        BattlePreview first = null;
        BattlePreview second = null;
        try
        {
            first = fixture.Runtime.PreviewCommand(command);
            second = fixture.Runtime.PreviewCommand(command);
            _test.True(first.allowed && second.allowed, "Both canonical command previews remain legal.");
            _test.Eq(first.DamagePreviewTyped?.MaxDamage ?? -1, second.DamagePreviewTyped?.MaxDamage ?? -2,
                "Repeated command preview keeps the same damage facts.");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(first);
            BattleTestFixture.DisposeBattlePreview(second);
            BattleTestFixture.DisposeBattleCommand(command);
        }
        var differences = before.CompareCurrentState(context);
        _test.Eq(differences.Count, 0, $"Queries, detached copies and canonical previews must leave exact live state unchanged: {string.Join(" | ", differences)}");
    }
}
