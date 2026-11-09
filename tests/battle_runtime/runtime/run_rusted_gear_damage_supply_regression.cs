using System;
using Godot;

public partial class run_rusted_gear_damage_supply_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestDirectDamage();
            TestSupplementalDamageDoesNotSupply();
            TestRootDedupAtFullAndCooldown();
            TestAllyShieldAndRedirect();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Rusted gear damage supply regression"));
    }

    private void TestDirectDamage()
    {
        foreach (string mode in new[] { "hp", "temporary", "mixed", "shield" })
        {
            using var f = new RustedGearRuntimeFixture(3);
            if (mode == "temporary") GrantTemporary(f.Source, 20);
            if (mode == "mixed") GrantTemporary(f.Source, 2);
            if (mode == "shield") f.Source.ReplaceShieldStateTyped(30, 30, 300, "test", f.Source.unit_id, "test");
            int before = Pool(f).Amount;
            int hpBefore = f.Source.GetCurrentHp();
            var result = Apply(f, f.Source, Damage(8), Action(1));
            _test.Eq(Pool(f).Amount, before + (mode == "shield" ? 0 : 1), $"{mode}: only actual HP or temporary HP absorption produces resource.");
            if (mode == "temporary")
                _test.Eq(f.Source.GetCurrentHp(), hpBefore, "Temporary HP completely absorbs the qualifying hit.");
            if (mode == "mixed")
                _test.True(result.TemporaryHpAbsorbed > 0 && result.HpDamage > 0, "Mixed hit includes both actual temporary HP absorption and HP loss.");
        }
    }

    private void TestSupplementalDamageDoesNotSupply()
    {
        foreach (bool protectByTemporaryHp in new[] { false, true })
        {
            using var f = new RustedGearRuntimeFixture(3);
            f.Source.ReplaceShieldStateTyped(3, 3, 300, "test", f.Source.unit_id, "test");
            if (protectByTemporaryHp) GrantTemporary(f.Source, 20);
            int before = Pool(f).Amount;
            var result = Apply(f, f.Source, DamageWithSupplement(), Action(2));
            _test.Eq(result.DamageEvents.Length, 2, "Primary and inline supplemental segment were both resolved.");
            _test.Eq(Pool(f).Amount, before, "An ordinary shield absorbs the entire primary; a supplemental segment cannot supply resource.");
            if (protectByTemporaryHp)
                _test.True(result.TemporaryHpAbsorbed > 0, "Supplement actually consumed temporary HP in the protected case.");
            else
                _test.True(result.HpDamage > 0, "Supplement actually caused HP loss in the unprotected case.");
        }
    }

    private void TestRootDedupAtFullAndCooldown()
    {
        using var f = new RustedGearRuntimeFixture(3);
        var pool = Pool(f);
        pool.Gain(6, 6);
        var fullRoot = Action(3);
        Apply(f, f.Source, Damage(1), fullRoot);
        pool.Spend(1);
        f.Advance(30);
        Apply(f, f.Source, Damage(1), fullRoot);
        _test.Eq(pool.Amount, 5, "A full-pool first hit reserves the root and cannot retry after capacity opens.");
        Apply(f, f.Source, Damage(1), Action(4));
        _test.Eq(pool.Amount, 6, "A new root may gain when the pool is no longer full.");
        pool.Spend(2);
        var coolingRoot = Action(5);
        Apply(f, f.Source, Damage(1), coolingRoot);
        f.Advance(60);
        Apply(f, f.Source, Damage(1), coolingRoot);
        _test.Eq(pool.Amount, 4, "A root first checked during gain cooldown cannot retry when cooldown expires.");
        Apply(f, f.Source, Damage(1), Action(6));
        _test.Eq(pool.Amount, 5, "A fresh root at the exact cooldown boundary may gain.");
    }

    private void TestAllyShieldAndRedirect()
    {
        using (var f = new RustedGearRuntimeFixture(3))
        {
            GrantTemporary(f.Ally, 20);
            int before = Pool(f).Amount;
            Apply(f, f.Ally, Damage(8), Action(7));
            _test.Eq(Pool(f).Amount, before, "A shield on another ally never supplies the wearer's pool.");
        }
        using (var f = new RustedGearRuntimeFixture(3))
        {
            PrepareRedirect(f.Source, f.Ally);
            int before = Pool(f).Amount;
            Apply(f, f.Ally, Damage(8), Action(8));
            _test.Eq(Pool(f).Amount, before, "Redirected HP damage received by the protector cannot supply resource.");
        }
        using (var f = new RustedGearRuntimeFixture(3))
        {
            PrepareRedirect(f.Ally, f.Source);
            GrantTemporary(f.Source, 2);
            int before = Pool(f).Amount;
            var result = Apply(f, f.Source, Damage(8), Action(9));
            _test.True(result.TemporaryHpAbsorbed > 0, "Protected unit's own temporary HP absorbed part of the original packet.");
            _test.Eq(Pool(f).Amount, before + 1, "Protected wearer's own pre-transfer temporary HP absorption supplies once.");
        }
    }

    private static void PrepareRedirect(BattleUnitState protector, BattleUnitState protectedUnit)
    {
        var profile = new EquipmentDamageRedirectDefenseDefinition { ProfileId = "test.redirect", ReplacementGroupId = "test.redirect", TargetRadius = 2 };
        var source = new BattleEquipmentDefenseSource("test.redirect", "test.binding", profile);
        protector.EquipmentDefenseState.Sources = new[] { source };
        protector.EquipmentDefenseState.Preparations[source.Key] = new("test.redirect", protectedUnit.unit_id);
    }
    private static BattleEquipmentResourceState Pool(RustedGearRuntimeFixture f) =>
        f.State.GetOrCreateEquipmentResource(new(f.Source.unit_id, "rusted_gear_set", "rusted_gear_pressure"));
    private static void GrantTemporary(BattleUnitState unit, int amount) =>
        BattleTemporaryHitPointService.Grant(unit, amount, 300, BattleTemporaryHitPointSourceIdentity.None, 0);
    private static CombatEffectDefinition Damage(int amount) => TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_blunt", power: amount);
    private static CombatEffectDefinition DamageWithSupplement()
    {
        using var segment = new CombatDamageSegmentDef { damage_tag = "fire", power = 5 };
        segment.damage_tags.Add("fire");
        using var effect = new CombatEffectDef { effect_type = "damage", damage_tag = "physical_blunt", power = 3 };
        effect.extra_damage_segments.Add(segment);
        return CombatEffectDefinition.FromDiagnosticFixture(effect, "test://resource_supplement");
    }
    private static BattleAttackActionContext Action(long id) => new(new BattleAttackActionId(id), id,
        BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon);
    private static AttackEffectResolutionResult Apply(RustedGearRuntimeFixture f, BattleUnitState target,
        CombatEffectDefinition effect, BattleAttackActionContext action)
    {
        var context = DamageResolutionContext.Create(false, true, true, damageRollMode: "maximum")
            .WithBattleState(f.State).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
            .WithDamageApplicationHookContext(null, action.Origin).WithAttackAction(action);
        return f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, target, new[] { effect }, context);
    }
}
