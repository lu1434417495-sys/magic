using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_smoke_hide_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestCompositeAttemptAndPreview();
            TestRecognitionAndTransfer();
            TestReadViewAttackPolicyUsesObservationOwners();
            TestSmokeSubgroupReplacementIsCreatorScoped();
        }
        catch (Exception exception) { _test.Fail($"Smoke Hide crashed: {exception}"); }
        RequestTestExit(_test.Finish("Equipment Smoke Hide regression"));
    }

    private void TestCompositeAttemptAndPreview()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "player", new(1, 1));
        var enemy = Unit(state, "enemy", "red", new(5, 1));
        state.active_unit_id = actor.unit_id;
        state.PhaseKind = BattlePhaseKind.UnitActing;
        actor.EquipmentStealthState.Sources = new[]
        {
            Source("sand", new() { Operation = EquipmentStealthOperationKind.SmokeHide,
                SkillId = "composite", Radius = 1, SmokeDurationTu = 60, DurationTu = 120,
                SmokeGroupId = "sand", SmokeSubgroupId = "cloak" }),
            Source("hide", new() { Operation = EquipmentStealthOperationKind.Hide,
                SkillId = "hide", DurationTu = 120, ApCostOverride = 0 }),
        };
        _test.True(BattleEquipmentStealthRules.GetBlockReason(state, grid, actor, "hide") != "",
            "Bright ground refuses plain Hide before payment.");
        _test.Eq(BattleEquipmentStealthRules.GetBlockReason(state, grid, actor, "composite"), "",
            "Composite Hide can establish its own environmental cover.");
        var before = actor.ConcealmentState.Clone();
        var benefit = BattleStealthBenefitPreviewRules.ForSkill(state, grid, actor, "composite");
        _test.True(benefit.ProbabilityBasisPoints > 0 && benefit.ProbabilityBasisPoints < 10000,
            "Preview evaluates Hide after smoke, preserving the possibility of a failed check.");
        _test.Eq(benefit.DurationTu, 120, "Preview reports the Hide lifetime separately from smoke.");
        _test.Eq(actor.ConcealmentState.SmokeFields.Count, 0, "Preview does not place live smoke.");
        _test.Eq(actor.ConcealmentState.HideAttemptActionSerial, before.HideAttemptActionSerial,
            "Preview does not consume an attempt.");
        int rolls = 0;
        var service = new BattleConcealmentService(state, grid, () => { rolls++; return 1; });
        var result = service.TrySmokeHide(actor, "sand", 1, 60, 120, "sand", "cloak");
        _test.True(result.Attempted, "Composite places cover before the formal Hide attempt.");
        _test.Eq(result.UndetectedFactions, 0, "A low roll can still fail inside the new smoke.");
        _test.Eq(actor.ConcealmentState.SmokeFields.Count, 1, "Failed Hide retains its placed smoke.");
        _test.Eq(actor.ConcealmentState.Hidden.ExpiresAtTu, 120, "Hide uses its independent lifetime.");
        _test.Eq(actor.ConcealmentState.SmokeFields[0].ExpiresAtTu, 60, "Smoke keeps its shorter lifetime.");
        _test.True(BattleEquipmentStealthRules.GetBlockReason(state, grid, actor, "hide") != "",
            "Badge Hide shares the normal-action attempt budget.");
        _test.False(service.TrySmokeHide(actor, "second", 1, 60, 120).Attempted,
            "A second composite attempt cannot create another field or roll.");
        _test.Eq(rolls, 1, "Exactly one formal d20 was consumed.");
        _test.Eq(actor.ConcealmentState.SmokeFields.Count, 1, "Rejected retry does not place smoke.");
        service.OnAcceptedActionStart(actor);
        actor.SetCurrentAp(0);
        _test.True(BattleEquipmentStealthRules.GetBlockReason(state, grid, actor, "hide") != "",
            "Zero effective AP cost does not authorize Hide after AP is exhausted.");
        actor.SetCurrentAp(1);
        _test.Eq(BattleEquipmentStealthRules.ApCost(actor, "hide", 1), 0,
            "Existing cost override applies while AP remains.");
        _test.Eq(BattleEquipmentStealthRules.GetBlockReason(state, grid, actor, "hide"), "",
            "A new normal action restores the Hide attempt budget.");
        state.GetCell(actor.GetAnchorCoord()).SetPassable(false);
        _test.False(service.TrySmokeHide(actor, "invalid", 1, 60, 120).Attempted,
            "Invalid placement is rejected without creating a field.");
        _test.Eq(rolls, 1, "Failed placement never rolls Hide.");
    }

    private void TestRecognitionAndTransfer()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "actor", "player", new(1, 1));
        var ally = Unit(state, "ally", "player", new(1, 2));
        var enemy = Unit(state, "enemy", "red", new(5, 1));
        var recognize = Source("recognize", new() { IgnoreOwnSmokeGroupId = "sand" });
        actor.EquipmentStealthState.Sources = new[] { recognize };
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.PlaceSmoke(actor, "sand", actor.GetAnchorCoord(), 1, 60, "sand", "cloak");
        _test.False(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, actor, enemy),
            "The creator recognizes its authored smoke group.");
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, ally, enemy),
            "Allies do not inherit recognition.");
        var clone = actor.DuplicateForPreview();
        var field = clone.ConcealmentState.SmokeFields[0];
        _test.Eq(field.CreatorUnitId, actor.unit_id, "Detached transfer retains original creator identity.");
        _test.Eq(field.SmokeGroupId, (StringName)"sand", "Detached transfer retains group.");
        _test.Eq(field.SmokeSubgroupId, (StringName)"cloak", "Detached transfer retains subgroup.");
        field.Cells.Clear();
        _test.True(actor.ConcealmentState.SmokeFields[0].Cells.Count > 0, "Cloned cells do not alias live fields.");
        var snapshot = actor.ConcealmentState.ToPlainSnapshot();
        var fields = (List<object>)snapshot["smoke_fields"];
        _test.Eq(((Dictionary<string, object>)fields[0])["creator_unit_id"], actor.unit_id,
            "Diagnostic codec preserves smoke provenance.");
        actor.EquipmentStealthState.Sources = Array.Empty<BattleEquipmentStealthSource>();
        ally.EquipmentStealthState.Sources = new[] { recognize };
        service.RemoveSource(actor, "sand");
        _test.True(BattleObservationRules.IsSmokeCell(state, actor.GetAnchorCoord()),
            "Source removal preserves the thrown field until its own expiry.");
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, actor, enemy),
            "Source removal immediately removes recognition permission.");
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, ally, enemy),
            "New wearer cannot recognize the previous creator's field.");
        actor.EquipmentStealthState.Sources = new[] { recognize };
        service.PlaceSmoke(enemy, "foreign", actor.GetAnchorCoord(), 0, 60, "sand", "cloak");
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, actor, enemy),
            "Foreign smoke in the same authored group still obstructs the creator.");
        enemy.ConcealmentState.SmokeFields.Clear();
        service.PlaceSmoke(actor, "different", actor.GetAnchorCoord(), 0, 60, "other", "other");
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, actor, enemy),
            "Other authored groups still obstruct even their creator.");
        actor.ConcealmentState.SmokeFields.RemoveAt(1);
        service.GrantInvisibility(enemy, "invisible");
        _test.False(BattleObservationRules.CanTarget(state, grid, actor, enemy),
            "Smoke recognition does not reveal an Unknown invisible enemy.");
        _test.True(BattleObservationRules.HasVisualAttackDisadvantage(state, grid, actor, enemy),
            "Smoke recognition does not remove invisibility disadvantage.");
        state.timeline.current_tu = 60;
        service.AdvanceTime();
        _test.False(BattleObservationRules.IsSmokeCell(state, actor.GetAnchorCoord()),
            "Independent smoke lifetime is not extended by source transfer.");
    }

    private static BattleEquipmentStealthSource Source(string key, EquipmentStealthProfileDefinition profile)
        => new(key, key, key, profile);

    private void TestSmokeSubgroupReplacementIsCreatorScoped()
    {
        using var grid = new BattleGridService();
        var state = Board();
        var actor = Unit(state, "replacement_actor", "player", new(1, 1));
        var other = Unit(state, "other_creator", "red", new(5, 1));
        var service = new BattleConcealmentService(state, grid, () => 20);
        service.PlaceSmoke(actor, "cloak", new(1, 1), 0, 60, "sand", "cloak");
        service.PlaceSmoke(actor, "old_retreat", new(2, 1), 0, 120, "sand", "retreat", replaceSameSubgroup: true);
        service.PlaceSmoke(other, "other_retreat", new(6, 1), 0, 120, "sand", "retreat", replaceSameSubgroup: true);
        service.PlaceSmoke(actor, "new_retreat", new(3, 1), 0, 120, "sand", "retreat", replaceSameSubgroup: true);
        _test.False(BattleObservationRules.IsSmokeCell(state, new(2, 1)),
            "A successful retreat field replaces the same creator's old retreat subgroup.");
        _test.True(BattleObservationRules.IsSmokeCell(state, new(3, 1)), "The new retreat field covers its actual endpoint.");
        _test.True(BattleObservationRules.IsSmokeCell(state, new(1, 1)), "Retreat replacement preserves the independent cloak subgroup.");
        _test.True(BattleObservationRules.IsSmokeCell(state, new(6, 1)), "Retreat replacement never removes another creator's same subgroup.");
        _test.Eq(actor.ConcealmentState.SmokeFields.Count, 2, "One cloak field and one replacement retreat field remain for this creator.");
        state.GetCell(new(3, 2)).SetPassable(false);
        _test.Eq(service.PlaceSmoke(actor, "invalid_retreat", new(3, 2), 0, 120, "sand", "retreat",
            replaceSameSubgroup: true).Count, 0, "Invalid new placement is rejected.");
        _test.True(BattleObservationRules.IsSmokeCell(state, new(3, 1)), "A failed replacement leaves the prior valid field intact.");
    }

    private void TestReadViewAttackPolicyUsesObservationOwners()
    {
        using var grid = new BattleGridService();
        using var hit = new BattleHitResolver();
        var state = Board();
        var actor = Unit(state, "view_actor", "player", new(1, 1));
        var target = Unit(state, "view_target", "red", new(5, 1));
        actor.SetUnarmedWeaponProjectionTyped();
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 1, addWeaponDice: true);
        var skill = TestSkillDefinitionProjection.BuildSkill("view_melee", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("view_melee", new[] { effect },
                attackDeliveryKind: BattleSpellAttackDeliveryKind.MeleeWeapon));
        var policy = new BattleAttackCheckPolicyService();
        policy.Setup(hit, observationGrid: grid);
        try
        {
            var context = policy.BuildSkillDefinitionAttackContext(state, new BattleUnitReadView(actor),
                new BattleUnitReadView(target), skill, "skill_attack_preview", "read_view_regression", false,
                new[] { effect });
            var service = new BattleConcealmentService(state, grid, () => 20);
            service.PlaceSmoke(actor, "view_sand", actor.GetAnchorCoord(), 1, 60, "sand", "cloak");
            _test.True(policy.BuildModifierBundle(context).HasDisadvantage,
                "The real read-view policy path reads smoke obstruction from its authoritative unit views.");
            actor.EquipmentStealthState.Sources = new[] { Source("view_recognition", new() { IgnoreOwnSmokeGroupId = "sand" }) };
            _test.False(policy.BuildModifierBundle(context).HasDisadvantage,
                "The same read-view policy path recognizes its creator's authorized smoke.");
            service.PlaceSmoke(target, "foreign", actor.GetAnchorCoord(), 0, 60, "sand", "cloak");
            _test.True(policy.BuildModifierBundle(context).HasDisadvantage,
                "Foreign smoke still reaches the read-view policy's visual disadvantage modifier.");
        }
        finally { policy.Dispose(); }
    }

    private static BattleState Board()
    {
        var state = new BattleState { map_size = new(8, 5), timeline = new() };
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "day" }));
        for (int y = 0; y < 5; y++)
        for (int x = 0; x < 8; x++)
        {
            var cell = new BattleCellState { coord = new(x, y) };
            cell.SetBaseTerrain("land");
            state.SetCell(cell.coord, cell);
        }
        return state;
    }

    private static BattleUnitState Unit(BattleState state, string id, string faction, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = faction, display_name = id }
            .WithCombatResourcesForTest(hp: 100, ap: 3, isAlive: true);
        unit.SetAnchorCoord(coord);
        state.SetUnit(unit);
        return unit;
    }
}
