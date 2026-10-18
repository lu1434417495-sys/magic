using System;
using System.Linq;
using Godot;

public partial class run_iron_bulwark_passives_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestHelmetCriticalOutcomeAndPreview();
            TestAdjacentArmorClassAndDeadUnits();
            TestStationaryMovementAndReplacement();
            TestBootsAndFourPieceControlSave();
            TestNecklaceThresholdDailyAndDetached();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Iron bulwark production passives regression"));
    }

    private void TestHelmetCriticalOutcomeAndPreview()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(0);
        var enemy = IronBulwarkBattleFixture.Unit("enemy", "enemy", new(5, 3));
        var state = f.Start(wearer, enemy);
        var check = new AttackCheckInput(forceCriticalOnHit: true, skillId: "critical_probe");
        var diceDamage = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_blunt",
            diceCount: 1, diceSides: 8);
        f.Resolver.CriticalRoll = 5000;
        var downgraded = f.Attack(enemy, wearer, new[] { diceDamage }, check: check);
        _test.True(downgraded.AttackSuccess && !downgraded.CriticalHit, "Head: successful 50% downgrade preserves the hit and clears critical outcome.");
        _test.Eq(300 - wearer.GetCurrentHp(), 8, "Head: a downgraded forced critical rolls normal damage, not doubled dice.");
        f.Resolver.CriticalRoll = 5001;
        int before = wearer.GetCurrentHp();
        var retained = f.Attack(enemy, wearer, new[] { diceDamage }, check: check);
        _test.True(retained.CriticalHit, "Head: the other 50% preserves the forced critical.");
        _test.True(before - wearer.GetCurrentHp() > 8, "Head: preserved critical still receives the normal critical damage treatment.");
        int rolls = f.Resolver.CriticalRollCount;
        f.Resolver.FinalizeDefenseCriticalMetadata(new AttackResolutionMetadata { AttackSuccess = true }, state, wearer);
        _test.Eq(f.Resolver.CriticalRollCount, rolls, "Ordinary hit does not roll the critical downgrade chance.");
        var policy = f.Runtime.GetAttackCheckPolicyService();
        var policyContext = policy.BuildSkillDefinitionAttackContext(state, enemy, wearer,
            TestSkillDefinitionProjection.BuildSkill("critical_preview"), "critical_preview", "critical_preview", false);
        var preview = policy.BuildAttackPreview(policyContext);
        _test.Eq(preview.DefenderCriticalDowngradeBasisPoints, 5000, "Head: canonical hit preview exposes the defender's 50% branch.");
        _test.Eq(f.Resolver.CriticalRollCount, rolls, "Critical preview consumes no real downgrade roll.");
        wearer.ClearEquipmentAbilityProjectionTyped();
        wearer.SetEquipmentView(new EquipmentState());
        f.Reconcile();
        _test.Eq(BattleEquipmentDefenseRules.GetCriticalDowngradeChance(state, wearer), 0, "Removing the helmet removes critical defense.");
    }

    private void TestAdjacentArmorClassAndDeadUnits()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(1, 4);
        var ally1 = IronBulwarkBattleFixture.Unit("ally1", "player", new(3, 4));
        var ally2 = IronBulwarkBattleFixture.Unit("ally2", "player", new(2, 3));
        var ally3 = IronBulwarkBattleFixture.Unit("ally3", "player", new(3, 2));
        var enemy1 = IronBulwarkBattleFixture.Unit("enemy1", "enemy", new(4, 3));
        var enemy2 = IronBulwarkBattleFixture.Unit("enemy2", "enemy", new(4, 4));
        var enemy3 = IronBulwarkBattleFixture.Unit("enemy3", "enemy", new(4, 2));
        var enemy4 = IronBulwarkBattleFixture.Unit("enemy4", "enemy", new(2, 4));
        var state = f.Start(new[] { wearer, ally1, ally2, ally3 }, new[] { enemy1, enemy2, enemy3, enemy4 });
        _test.Eq(AcBonus(state, wearer), 2, "Body caps at two of three adjacent allies; diagonal enemies are outside one-cell range.");
        ally1.MarkDead(); ally2.MarkDead();
        enemy2.SetAnchorCoord(new(3, 4));
        _test.Eq(AcBonus(state, wearer), 3, "Exactly two adjacent enemies activate cloak +2 beside the remaining ally's body +1.");
        enemy3.SetAnchorCoord(new(2, 3));
        _test.Eq(AcBonus(state, wearer), 4, "Three adjacent enemies grant cloak +3 beside body +1.");
        ally3.SetAnchorCoord(new(8, 8));
        enemy4.SetAnchorCoord(new(3, 2));
        _test.Eq(AcBonus(state, wearer), 3, "Four adjacent enemies remain capped at cloak +3.");
        ally3.SetAnchorCoord(new(3, 2));
        enemy2.MarkDead(); enemy3.MarkDead(); enemy4.MarkDead();
        _test.Eq(AcBonus(state, wearer), 1, "Dead units stop counting; a single enemy does not trigger the cloak.");
        ally3.SetAnchorCoord(new(8, 8));
        _test.Eq(AcBonus(state, wearer), 0, "Moving the last ally out of range removes the wearer's body AC bonus.");
        var policy = f.Runtime.GetAttackCheckPolicyService();
        var skill = TestSkillDefinitionProjection.BuildSkill("ac_probe");
        int without = policy.BuildAttackCheck(policy.BuildSkillDefinitionAttackContext(state, enemy1, wearer, skill, "ac_probe", "ac_probe", false), 0, 0).TargetArmorClass;
        ally3.SetAnchorCoord(new(3, 2));
        int with = policy.BuildAttackCheck(policy.BuildSkillDefinitionAttackContext(state, enemy1, wearer, skill, "ac_probe", "ac_probe", false), 0, 0).TargetArmorClass;
        _test.Eq(with - without, 1, "The actual attack-check consumer includes the dynamic body AC.");
    }

    private void TestStationaryMovementAndReplacement()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(0, 2, 4, 5, 6, 9);
        var enemy = IronBulwarkBattleFixture.Unit("enemy", "enemy", new(8, 3));
        var state = f.Start(wearer, enemy);
        _test.Eq(AcBonus(state, wearer), 0, "Ring/six pieces do not start stationary on battle entry.");
        wearer.EquipmentDefenseState.ActivationAccepted();
        wearer.EquipmentDefenseState.ActivationEnded();
        _test.Eq(AcBonus(state, wearer), 1, "Ring and six-piece stationary AC use the higher shared value, not +2.");
        _test.True(BattleEquipmentDefenseRules.ForcedMoveImmune(wearer), "Six pieces grant forced-move immunity while stationary.");
        _test.True(BattleEquipmentDefenseRules.ProneImmune(wearer), "Six pieces grant prone immunity while stationary.");
        wearer.SetAnchorCoord(wearer.GetAnchorCoord());
        _test.Eq(AcBonus(state, wearer), 1, "A failed/no-op coordinate write does not break stationary.");
        wearer.EquipmentDefenseState.ActivationAccepted();
        Vector2I origin = wearer.GetAnchorCoord();
        wearer.SetAnchorCoord(origin + Vector2I.Right);
        wearer.SetAnchorCoord(origin);
        wearer.EquipmentDefenseState.ActivationEnded();
        _test.Eq(AcBonus(state, wearer), 0, "Leaving and returning during one action still breaks stationary.");
        _test.False(BattleEquipmentDefenseRules.ProneImmune(wearer), "Without boots, moving removes the six-piece prone immunity.");
        wearer.EquipmentDefenseState.ActivationAccepted();
        wearer.EquipmentDefenseState.ActivationEnded();
        _test.Eq(AcBonus(state, wearer), 1, "A later complete unmoved normal activation restores stationary.");
        var detached = BattleDetachedPreviewState.Create(state);
        detached.GetUnit(wearer.unit_id).SetAnchorCoord(new(9, 9));
        _test.Eq(AcBonus(state, wearer), 1, "Detached movement cannot clear live stationary state.");
    }

    private void TestBootsAndFourPieceControlSave()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(3);
        var enemy = IronBulwarkBattleFixture.Unit("enemy", "enemy", new(5, 3));
        var state = f.Start(wearer, enemy);
        wearer.SetAnchorCoord(new(4, 3));
        _test.True(BattleEquipmentDefenseRules.ForcedMoveImmune(wearer), "Boots preserve forced-move immunity after real movement.");
        using var movementBatch = new BattleEventBatch();
        foreach (string mode in new[] { "knockback", "wind_push", "airborne_pull" })
        {
            Vector2I before = wearer.GetAnchorCoord();
            var move = TestSkillDefinitionProjection.BuildEffect("forced_move", forcedMoveMode: mode, forcedMoveDistance: 2);
            int moved = f.Runtime._special_skill_resolver.ApplyForcedMoveEffect(enemy, wearer, move,
                movementBatch, BattleForcedMoveContext.Empty);
            _test.Eq(moved, 0, $"Boots prevent actual hostile {mode} movement.");
            _test.Eq(wearer.GetAnchorCoord(), before, $"Hostile {mode} leaves the wearer in place.");
        }
        f.Resolver.ResolveEffects(enemy, wearer,
            new[] { TestSkillDefinitionProjection.BuildEffect("status", statusId: "prone", durationTu: 60) },
            DamageResolutionContext.Empty().WithBattleState(state));
        _test.False(wearer.HasStatusEffect("prone"), "Boots block actual no-save prone application.");
        f.Resolver.ResolveEffects(enemy, wearer,
            new[] { Damage(11), TestSkillDefinitionProjection.BuildEffect("status", statusId: "prone", durationTu: 60) },
            DamageResolutionContext.Empty().WithBattleState(state));
        _test.Eq(wearer.GetCurrentHp(), 289, "Boots do not cancel independent damage beside the blocked prone status.");
        using var four = new IronBulwarkBattleFixture();
        var fourWearer = four.Equip(0, 1, 2, 4);
        four.Start(fourWearer, IronBulwarkBattleFixture.Unit("opponent", "enemy", new(8, 3)));
        _test.Eq(BattleEquipmentDefenseRules.SaveBonus(fourWearer, 0, true, true), 2,
            "Four-piece bonus applies once when a save has both forced-move and prone semantics.");
        _test.Eq(BattleEquipmentDefenseRules.SaveBonus(fourWearer, 0, false, false), 0,
            "Four pieces do not improve an unrelated save.");
        var ports = four.Runtime.GetEquipmentAbilityRuntimeService();
        var saveContext = BattleSaveContext.WithSaveRollOverride(10).WithEquipmentSaveModifierPorts(
            four.State, ports.SaveModifierQuery, ports.SaveModifierSink, false);
        var plain = BattleSaveResolver.ResolveSaveResult(enemy, fourWearer,
            TestSkillDefinitionProjection.BuildEffect("status", statusId: "pinned", durationTu: 60,
                saveDc: 20, saveAbility: "strength"), saveContext);
        var control = BattleSaveResolver.ResolveSaveResult(enemy, fourWearer,
            TestSkillDefinitionProjection.BuildEffect("forced_move", forcedMoveMode: "knockback", forcedMoveDistance: 2,
                saveDc: 20, saveAbility: "strength", saveFailureStatusId: "prone"), saveContext);
        _test.Eq(control.Bonus - plain.Bonus, 2,
            "The actual save resolver adds four-piece +2 once for combined displacement and prone effects.");
    }

    private void TestNecklaceThresholdDailyAndDetached()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(5);
        var enemy = IronBulwarkBattleFixture.Unit("enemy", "enemy", new(5, 3));
        var state = f.Start(wearer, enemy);
        wearer.SetCurrentHp(60);
        var recoverySkill = TestSkillDefinitionProjection.BuildSkill("recovery_preview",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("recovery_preview",
                targetMode: "unit", targetTeamFilter: "enemy", targetSelectionMode: "single_unit"));
        foreach (var scenario in new[]
        {
            (Mode: BattleDamagePreviewRollMode.Minimum, Healing: 20),
            (Mode: BattleDamagePreviewRollMode.Maximum, Healing: 2),
            (Mode: BattleDamagePreviewRollMode.Average, Healing: 11),
        })
        {
            var projection = BattleEquipmentDefenseCommandPreviewRules.ResolveScenario(state, enemy,
                recoverySkill, new[] { Damage(1) }, new[] { wearer.unit_id }, f.Resolver,
                f.Runtime.GetGridService(), scenario.Mode, hasAttackCheck: false);
            var row = projection.Units[wearer.unit_id];
            _test.Eq(row.DirectHpDamage, 1, "Recovery preview retains actual damage separately from healing.");
            _test.Eq(row.RecoveryHealing, scenario.Healing, "Independent healing dice oppose the damage scenario bound.");
            _test.Eq(row.HpAfter, 59 + scenario.Healing, "Recovery preview exposes the post-healing HP for its stated scenario.");
            _test.Eq(wearer.GetCurrentHp(), 60, "Every recovery preview leaves live HP untouched.");
        }
        var detached = BattleDetachedPreviewState.Create(state);
        var copy = detached.GetUnit(wearer.unit_id);
        f.Resolver.ResolveEffects(detached.GetUnit(enemy.unit_id), copy, new[] { Damage(1) },
            DamageResolutionContext.Empty().WithBattleState(detached.State));
        _test.Eq(copy.GetCurrentHp(), 79, "Necklace triggers from exactly 20% to below it and rolls its configured 2D10.");
        _test.Eq(wearer.GetCurrentHp(), 60, "Detached recovery does not mutate live HP.");
        Hit(f, enemy, wearer, 1);
        _test.Eq(wearer.GetCurrentHp(), 79, "Detached daily use does not consume the live physical necklace's use.");
        wearer.SetCurrentHp(60); Hit(f, enemy, wearer, 1);
        _test.Eq(wearer.GetCurrentHp(), 59, "A second same-day threshold crossing cannot heal again.");
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
            new Godot.Collections.Dictionary { ["world_step"] = 1000 }));
        wearer.SetCurrentHp(50); Hit(f, enemy, wearer, 1);
        _test.Eq(wearer.GetCurrentHp(), 49, "Already-low wearer does not trigger a crossing heal.");
        wearer.SetCurrentHp(60); Hit(f, wearer, wearer, 1);
        _test.Eq(wearer.GetCurrentHp(), 59, "Self damage cannot trigger the necklace or spend its next-day use.");
        wearer.SetCurrentHp(60); Hit(f, enemy, wearer, 1);
        _test.Eq(wearer.GetCurrentHp(), 79, "A new world day refreshes the physical necklace allowance.");
        wearer.SetCurrentHp(60); Hit(f, enemy, wearer, 1000);
        _test.False(wearer.IsAlive(), "Necklace never resurrects a lethal-hit wearer.");
    }

    private static int AcBonus(BattleState state, BattleUnitState unit) =>
        BattleEquipmentDefenseRules.ArmorClassBonus(state, unit, new BattleGridService());
    private static CombatEffectDefinition Damage(int amount) =>
        TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_blunt", power: amount);
    private static void Hit(IronBulwarkBattleFixture f, BattleUnitState source, BattleUnitState target, int amount) =>
        f.Resolver.ResolveEffects(source, target, new[] { Damage(amount) },
            DamageResolutionContext.Empty().WithBattleState(f.State).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect));
}
