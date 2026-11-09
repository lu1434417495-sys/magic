using System;
using System.Linq;
using Godot;

public partial class run_normal_weapon_hit_bonus_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestHitImmunityAndActivation();
            TestLethalPrimaryAndDetachedPreview();
            TestTemporaryHpPreviewAndOrderedCriticalFollowups();
            TestSynchronousRetaliationPrecedesBonus(attackerHp: 1, defenderHp: 240);
            TestSynchronousRetaliationPrecedesBonus(attackerHp: 40, defenderHp: 1);
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Normal weapon hit bonus runtime regression"));
    }

    private void TestSynchronousRetaliationPrecedesBonus(int attackerHp, int defenderHp)
    {
        using var fixture = new RustedGearRuntimeFixture(8);
        EquipWeapon(fixture.Source);
        const string itemId = "acc_vipers_kiss_cloak";
        const string instanceId = "normal-bonus:retaliation-cloak";
        var equipment = new EquipmentState();
        equipment.SetEquippedEntry("cloak", itemId, new Godot.Collections.Array<StringName> { "cloak" },
            EquipmentInstanceState.CreateInstance(itemId, instanceId));
        fixture.Enemy.SetEquipmentView(equipment);
        fixture.Enemy.ReplaceEquipmentAbilityProjectionTyped(new[]
        {
            new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = instanceId, EquipmentDefId = itemId,
                SourceEquipmentInstanceId = instanceId, SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new System.Collections.Generic.List<StringName> { "binding.gear.vipers_kiss.cloak" },
            },
        }, null);
        fixture.Source.SetCurrentHp(attackerHp);
        fixture.Enemy.SetCurrentHp(defenderHp);
        fixture.Enemy.SetDamageResistanceTyped("physical_slash", "immune");
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 1, addWeaponDice: true);
        var resolver = fixture.Runtime.GetDamageResolver();
        var working = BattleDamagePreviewWorkingSet.CreateDetached(fixture.Source, fixture.Enemy, fixture.State);
        // Match ResolveAttackEffects' accepted attack-check facts. Create() alone
        // describes damage results and deliberately does not imply an attack check.
        var previewContext = Context(fixture.State, true, 100).WithAttackCheck();
        _test.True(previewContext.HasAttackCheck && previewContext.AttackSuccess,
            "Retaliation parity compares two successful accepted weapon attack checks.");
        var preview = resolver.PreviewDamageEffectOnWorkingSetTyped(working, effect,
            previewContext, BattleDamagePreviewRollMode.Maximum);
        _test.Eq(fixture.Source.GetCurrentHp(), attackerHp, "Retaliation preview cannot damage the live attacker.");
        _test.Eq(fixture.State.CaptureNormalWeaponHitBonuses().Count, 0, "Retaliation preview cannot spend the live bonus allowance.");
        _test.Eq(fixture.State.EquipmentRetaliationState.NextEligibleTuBySourceReactionAttacker.Count, 0,
            "Retaliation preview cannot spend the live defender cooldown.");

        using var batch = new BattleEventBatch();
        var actual = BattleReactionRootTestHelper.ExecuteLogicalAttack(fixture.Runtime, batch, fixture.Source, new[] { effect },
            action => resolver.ResolveAttackEffects(fixture.Source, fixture.Enemy, new[] { effect },
                new AttackCheckInput(forceHitNoCrit: true, skillId: "normal_bonus_retaliation"),
                new AttackContext
                {
                    Action = action, EventBatch = batch, BattleState = fixture.State,
                    DamageOriginKind = BattleDamageOriginKind.MainDirectEffect, SkillId = "normal_bonus_retaliation",
                }));
        _test.True(fixture.Source.GetCurrentHp() < attackerHp,
            "The defender retaliates before an otherwise lethal acid bonus can remove it.");
        _test.Eq(working.SourcePreview.GetCurrentHp(), fixture.Source.GetCurrentHp(),
            "Detached preview resolves the same synchronous retaliation against the attacker.");
        _test.Eq(preview.HpDamage, actual.HpDamage, "Canonical preview and real attack agree after retaliation survival gating.");
        _test.Eq(working.TargetPreview.GetCurrentHp(), fixture.Enemy.GetCurrentHp(),
            "Preview and execution retain the same post-reaction target HP.");
        _test.Eq(actual.DamageEvents.Count(e => e.IsEquipmentFollowup), attackerHp == 1 ? 0 : 1,
            "A dead attacker cannot submit its reserved bonus; a survivor submits exactly one.");
        _test.True(fixture.State.CaptureNormalWeaponHitBonuses().Count > 0,
            "The successful immune hit spends its allowance even if retaliation kills the attacker.");
    }

    private void TestTemporaryHpPreviewAndOrderedCriticalFollowups()
    {
        using var fixture = new RustedGearRuntimeFixture(10);
        EquipWeapon(fixture.Source);
        fixture.Execute("prime");
        fixture.Execute("overdrive");
        BattleTemporaryHitPointService.Grant(fixture.Enemy, 100, 300, BattleTemporaryHitPointSourceIdentity.None, 0);
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 1, addWeaponDice: true);
        var resolver = fixture.Runtime.GetDamageResolver();
        var working = BattleDamagePreviewWorkingSet.CreateDetached(fixture.Source, fixture.Enemy, fixture.State);
        var preview = resolver.PreviewDamageEffectOnWorkingSetTyped(working, effect,
            Context(fixture.State, true, 20, critical: true), BattleDamagePreviewRollMode.Maximum);
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Enemy, 0).Remaining, 100,
            "Preview leaves the real target temporary HP intact.");
        var actual = resolver.ResolveEffects(fixture.Source, fixture.Enemy, new[] { effect },
            Context(fixture.State, true, 21, critical: true));
        var children = actual.DamageEvents.Where(e => e.IsEquipmentFollowup).ToArray();
        _test.Eq(children.Length, 2, "The ring and overdrive each submit one separate followup.");
        if (children.Length != 2) return;
        _test.Eq(children[0].DamageTag, new StringName("acid"), "Ring packet resolves first.");
        _test.Eq(children[1].DamageTag, new StringName("physical_blunt"), "Overdrive packet resolves after the ring.");
        _test.False(children[0].CriticalHit || children[1].CriticalHit, "Neither followup inherits critical doubling.");
        _test.Eq(children[0].BonusDamageDice.Count, 1, "Ring rolls exactly one independent die on a critical primary.");
        _test.Eq(children[0].BonusDamageDice.Sides, 4, "Ring die remains a d4.");
        _test.Eq(children[1].BonusDamageDice.Count, 2, "Overdrive rolls exactly two independent dice on a critical primary.");
        _test.Eq(children[1].BonusDamageDice.Sides, 8, "Overdrive dice remain d8s.");
        _test.True(actual.TemporaryHpAbsorbed > actual.DamageEvents[0].TemporaryHpAbsorbed,
            "Followups consume additional temporary HP beyond the primary packet.");
        _test.Eq(preview.TemporaryHpAbsorbed, actual.TemporaryHpAbsorbed,
            "Maximum-roll detached preview counts primary and both followup temporary HP absorption.");
    }

    private void TestHitImmunityAndActivation()
    {
        using var fixture = new RustedGearRuntimeFixture(8);
        EquipWeapon(fixture.Source);
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 1, addWeaponDice: true);
        var resolver = fixture.Runtime.GetDamageResolver();
        var miss = resolver.ResolveEffects(fixture.Source, fixture.Enemy, new[] { effect }, Context(fixture.State, false, 1));
        _test.Eq(fixture.State.CaptureNormalWeaponHitBonuses().Count, 0, "Miss does not spend the normal activation allowance.");
        fixture.Enemy.SetDamageResistanceTyped("physical_slash", "immune");
        var immune = resolver.ResolveEffects(fixture.Source, fixture.Enemy, new[] { effect }, Context(fixture.State, true, 2));
        _test.True(fixture.State.CaptureNormalWeaponHitBonuses().Count > 0, "Successful immune primary hit spends allowance.");
        _test.True(immune.DamageEvents.Length > miss.DamageEvents.Length, "Immune primary still submits the separate ring damage packet.");
        var later = resolver.ResolveEffects(fixture.Source, fixture.Enemy, new[] { effect }, Context(fixture.State, true, 3));
        _test.Eq(later.DamageEvents.Length, miss.DamageEvents.Length, "A later command in this activation does not submit another packet.");
        fixture.Source.EquipmentDefenseState.ActivationEnded();
        fixture.Source.EquipmentDefenseState.ActivationAccepted();
        var next = resolver.ResolveEffects(fixture.Source, fixture.Enemy, new[] { effect }, Context(fixture.State, true, 4));
        _test.True(next.DamageEvents.Length > later.DamageEvents.Length, "The next normal activation restores the allowance.");
    }

    private void TestLethalPrimaryAndDetachedPreview()
    {
        using var fixture = new RustedGearRuntimeFixture(8);
        EquipWeapon(fixture.Source);
        var effect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 1, addWeaponDice: true);
        var resolver = fixture.Runtime.GetDamageResolver();
        var working = BattleDamagePreviewWorkingSet.CreateDetached(fixture.Source, fixture.Enemy, fixture.State);
        var first = resolver.PreviewDamageEffectOnWorkingSetTyped(working, effect, Context(fixture.State, true, 10));
        var second = resolver.PreviewDamageEffectOnWorkingSetTyped(working, effect, Context(fixture.State, true, 11));
        _test.True(first.PostSaveDamage > second.PostSaveDamage, "Detached first hit previews the bonus only once.");
        _test.Eq(fixture.State.CaptureNormalWeaponHitBonuses().Count, 0, "Preview does not spend the live allowance.");
        fixture.Enemy.SetCurrentHp(1);
        var lethal = resolver.ResolveEffects(fixture.Source, fixture.Enemy, new[] { effect }, Context(fixture.State, true, 12));
        _test.Eq(lethal.DamageEvents.Length, 1, "A lethal primary does not apply a packet to the corpse.");
        _test.True(fixture.State.CaptureNormalWeaponHitBonuses().Count > 0, "A lethal successful primary still spends the allowance.");
    }

    private static DamageResolutionContext Context(BattleState state, bool hit, long id, bool critical = false)
    {
        var origin = BattleEffectOrigin.PlayerCommand();
        var action = new BattleAttackActionContext(new BattleAttackActionId(id), id, origin, BattleAttackDeliveryKind.MeleeWeapon);
        return DamageResolutionContext.Create(critical, hit, hit, damageRollMode: "maximum")
            .WithBattleState(state).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
            .WithDamageApplicationHookContext(null, origin).WithAttackAction(action);
    }

    private static void EquipWeapon(BattleUnitState source) => source.ApplyWeaponProjectionTyped(new WeaponProjection
    {
        weapon_profile_kind = "equipped", weapon_item_id = "test_weapon", weapon_instance_id = "test_weapon_instance",
        weapon_profile_type_id = "sword", weapon_range_type = "melee", weapon_family = "sword",
        weapon_current_grip = "one_handed", weapon_attack_range = 1,
        weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 2 },
        weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_slash",
    });
}
