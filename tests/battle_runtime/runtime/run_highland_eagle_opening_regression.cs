using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_highland_eagle_opening_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                ["ring"] = Binding("ring", Bonus("ring", 0, 1, 4)),
                ["three"] = Binding("three", Bonus("three", 0, 2)),
                ["six"] = Binding("six", Bonus("six", 2, 4)),
                ["nine"] = Binding("nine", Bonus("nine", 2, 4, marked: true)),
                ["ten"] = Binding("ten", Bonus("ten", 3, 6, marked: true)),
                ["attack_low"] = new EquipmentAbilityBindingDefinition { BindingId = "attack_low", Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
                { new EquipmentRangedModifierDefinition { ModifierId = "attack_low", AttackRollBonus = 1, MinimumHeightAdvantage = 2 } })},
                ["attack_high"] = new EquipmentAbilityBindingDefinition { BindingId = "attack_high", Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
                { new EquipmentRangedModifierDefinition { ModifierId = "attack_high", AttackRollBonus = 3, MinimumHeightAdvantage = 2 } })},
                ["mark"] = new EquipmentAbilityBindingDefinition { BindingId = "mark", Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
                { new EquipmentHuntProfileDefinition { ProfileId = "mark", LogicalGroupId = "opening_mark",
                    MarkBindingId = "mark", MarkStateKey = "prey" } })},
            };
            runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: bindings);
            state = BattleTestFixture.BuildFlatState("eagle_opening", new(8, 6));
            var source = BattleTestFixture.BuildUnit("source", "player", new(1, 1), currentHp: 1000);
            var target = BattleTestFixture.BuildUnit("target", "enemy", new(4, 1), currentHp: 1000);
            var other = BattleTestFixture.BuildUnit("other", "enemy", new(5, 1), currentHp: 1000);
            source.ApplyWeaponProjectionTyped(new WeaponProjection { weapon_profile_kind = "natural",
                weapon_profile_type_id = "eagle_test", weapon_range_type = "ranged", weapon_family = "bow",
                weapon_current_grip = "one_handed", weapon_attack_range = 8,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_physical_damage_tag = "physical_pierce" });
            BattleTestFixture.InstallUnits(state, new[] { source }, new[] { target, other });
            runtime.SetupStateForTests(state);
            BattleEquipmentHuntRules.ProjectBindings(source, bindings);
            var service = runtime.GetEquipmentAbilityRuntimeService();
            source.EquipmentDefenseState.ActivationAccepted();
            state.SetEquipmentTargetMark(new BattleEquipmentTargetMarkState { SourceUnitId = source.unit_id,
                TargetUnitId = target.unit_id, BindingId = "mark", StateKey = "prey", LogicalGroupId = "opening_mark",
                ExpiresAtTu = 300, Stacks = 1 }, true, out _);
            foreach (var row in new[] { ("ring", 0, 1, 0, 1), ("three", 0, 2, 0, 2),
                ("six", 2, 4, 2, 4), ("nine", 2, 4, 4, 6), ("ten", 3, 6, 5, 8) })
            {
                foreach (bool high in new[] { false, true })
                    foreach (bool marked in new[] { false, true })
                    {
                        Attach(source, "ring", row.Item1, "mark");
                        runtime.GetGridService().SetHeightOffset(state, source.GetAnchorCoord(), high ? 2 : 0);
                        source.EquipmentDefenseState.ActivationEnded(); source.EquipmentDefenseState.ActivationAccepted();
                        var packets = service.ConsumeNormalWeaponHitBonuses(source, marked ? target : other,
                            state, false, BattleAttackDeliveryKind.RangedWeapon);
                        int expected = high ? (marked ? row.Item5 : row.Item3) : (marked ? row.Item4 : row.Item2);
                        _test.Eq(packets.Sum(p => p.DiceCount), expected,
                            $"{row.Item1} high={high} marked={marked} chooses one complete candidate");
                        _test.Eq(packets.Count, expected > 0 ? 1 : 0, "ring and threshold share one replacement package");
                    }
            }
            Attach(source, "ring", "ten", "mark");
            runtime.GetGridService().SetHeightOffset(state, source.GetAnchorCoord(), 2);
            Next();
            _test.Eq(service.ConsumeNormalWeaponHitBonuses(source, other, state, false,
                BattleAttackDeliveryKind.RangedWeapon).Single().DiceCount, 6, "unmarked high hit claims six dice");
            _test.Eq(service.ConsumeNormalWeaponHitBonuses(source, target, state, false,
                BattleAttackDeliveryKind.RangedWeapon).Count, 0, "later marked target cannot claim eight dice in same action");
            Attach(source, "ten", "mark");
            _test.Eq(service.ConsumeNormalWeaponHitBonuses(source, target, state, false,
                BattleAttackDeliveryKind.RangedWeapon).Count, 0, "source rebind does not refresh allowance");
            Next();
            _test.Eq(service.ConsumeNormalWeaponHitBonuses(source, target, state, true,
                BattleAttackDeliveryKind.MeleeWeapon).Count, 0, "ranged-only profile rejects melee delivery");
            _test.Eq(state.CaptureNormalWeaponHitBonuses().Values.Max(), source.EquipmentDefenseState.NormalActivationSequence - 1,
                "rejected delivery spends no new allowance");

            using var resolver = new FixedRollDamageResolver();
            resolver.SetEquipmentAbilityPorts(service.DamageQuery, service);
            var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 1, damageTag: "physical_pierce");
            var noCheck = resolver.ResolveEffects(source, target, new[] { effect }, Context(true, 1).WithAttackCheck(false));
            _test.Eq(noCheck.DamageEvents.Count(e => e.IsEquipmentFollowup), 0, "fixed damage without formal attack check cannot claim opening");
            var miss = resolver.ResolveEffects(source, target, new[] { effect }, Context(false, 1));
            _test.Eq(miss.DamageEvents.Count(e => e.IsEquipmentFollowup), 0, "miss gives no opening package");
            target.SetDamageResistanceTyped("physical_pierce", "immune");
            var working = BattleDamagePreviewWorkingSet.CreateDetached(source, target, state);
            resolver.PreviewDamageEffectOnWorkingSetTyped(working, effect, Context(true, 2), BattleDamagePreviewRollMode.Maximum);
            _test.Eq(state.CaptureNormalWeaponHitBonuses().Values.Max(), source.EquipmentDefenseState.NormalActivationSequence - 1,
                "detached fixed-arrow preview leaves live allowance untouched");
            var hit = resolver.ResolveEffects(source, target, new[] { effect, effect }, Context(true, 3));
            var child = hit.DamageEvents.Where(e => e.IsEquipmentFollowup).ToArray();
            _test.Eq(child.Length, 1, "fixed arrow without W claims exactly one package across multiple segments");
            if (child.Length > 0) _test.Eq(child[0].BonusDamageDice.Count, 8, "marked high package is eight independent dice");
            _test.Eq(service.ConsumeNormalWeaponHitBonuses(source, other, state, false,
                BattleAttackDeliveryKind.RangedWeapon).Count, 0, "immune hit consumes allowance across later commands and targets");
            Next();
            var reaction = Context(true, 4).WithDamageApplicationHookContext(null, BattleEffectOrigin.PlayerCommand());
            var reactionAction = new BattleAttackActionContext(new(4), 4,
                BattleEffectOrigin.EquipmentAbility(), BattleAttackDeliveryKind.RangedWeapon);
            // A hook inherited from the parent command cannot turn a nested equipment action into a normal root hit.
            reaction = reaction.WithAttackAction(reactionAction);
            var nested = resolver.ResolveEffects(source, target, new[] { effect }, reaction);
            _test.Eq(nested.DamageEvents.Count(e => e.IsEquipmentFollowup), 0, "equipment reaction never claims opening package");
            Attach(source, "attack_low", "attack_high");
            using (var hitResolver = new BattleHitResolver())
            using (var grid = new BattleGridService())
            {
                var policy = new BattleAttackCheckPolicyService();
                policy.Setup(hitResolver, service.AttackCheckQuery, grid);
                var check = new BattleAttackCheckPolicyContext { battle_state = state, attacker = source, target = target,
                    attack_action = new BattleAttackActionContext(new(5), 5, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.RangedWeapon),
                    delivery_kind = BattleAttackDeliveryKind.RangedWeapon };
                grid.SetHeightOffset(state, source.GetAnchorCoord(), 1);
                _test.Eq(policy.BuildModifierBundle(check).TotalBonus, 0, "height difference one grants no attack bonus");
                grid.SetHeightOffset(state, source.GetAnchorCoord(), 2);
                _test.Eq(policy.BuildModifierBundle(check).TotalBonus, 3, "height difference two takes highest attack candidate once");
                var previewCheck = BattleAttackCheckPolicyService.AsPrimaryCommandPreview(new BattleAttackCheckPolicyContext
                { battle_state = state, attacker = source, target = target, delivery_kind = BattleAttackDeliveryKind.RangedWeapon });
                _test.Eq(policy.BuildModifierBundle(previewCheck).TotalBonus, 3, "canonical attack preview shares high-ground query");
                policy.Dispose();
            }
            TestHeight(runtime.GetGridService(), state, source, target);

            void Next() { source.EquipmentDefenseState.ActivationEnded(); source.EquipmentDefenseState.ActivationAccepted(); }
            DamageResolutionContext Context(bool success, long id) => DamageResolutionContext.Create(false, success, success,
                damageRollMode: "maximum").WithBattleState(state).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                .WithAttackCheck().WithAttackAction(new BattleAttackActionContext(new(id), id, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.RangedWeapon));
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
        RequestTestExit(_test.Finish("Highland eagle opening regression"));
    }

    private void TestHeight(BattleGridService grid, BattleState state, BattleUnitState source, BattleUnitState target)
    {
        source.RestoreBodyShapeProjection("large", 2, new(2, 1), new[] { new Vector2I(1, 1), new Vector2I(2, 1) });
        target.RestoreBodyShapeProjection("large", 2, new(2, 1), new[] { new Vector2I(4, 1), new Vector2I(5, 1) });
        Height(new(1, 1), 4); Height(new(2, 1), 2);
        Height(new(4, 1), 0); Height(new(5, 1), 1);
        _test.False(BattleEquipmentHeightRules.HasMinimumHeightAdvantage(state, source, target, 2), "best cell pair cannot override conservative difference one");
        Height(new(2, 1), 3);
        _test.True(BattleEquipmentHeightRules.HasMinimumHeightAdvantage(state, source, target, 2), "full footprints with minimum difference two qualify");
        Height(new(2, 1), 2);
        _test.False(BattleEquipmentHeightRules.HasMinimumHeightAdvantage(state, source, target, 2), "dynamic terrain change immediately removes high ground");
        _test.True(BattleEquipmentHeightRules.HasMinimumHeightAdvantage(state, target, source, 0), "zero requirement is unconditional even when lower");
        source.SetAnchorCoord(new(-1, 1));
        _test.False(BattleEquipmentHeightRules.HasMinimumHeightAdvantage(state, source, target, 2), "missing footprint cell fails closed");

        void Height(Vector2I coord, int height) => grid.SetHeightOffset(state, coord, height - state.GetCell(coord).base_height);
    }

    private static EquipmentAbilityBindingDefinition Binding(string id, EquipmentNormalWeaponHitBonusDefinition bonus) =>
        new() { BindingId = id, Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { bonus })};
    private static EquipmentNormalWeaponHitBonusDefinition Bonus(string id, int flat, int high, int sides = 8, bool marked = false) =>
        new() { ProfileId = id, DiceCount = flat, HighGroundDiceCount = high, DiceSides = sides, DamageTag = "physical_pierce",
            RangedOnly = true, RequireWeaponDice = false, ReplacementGroupId = "opening_group", MinimumHeightAdvantage = 2,
            MarkLogicalGroupId = marked ? "opening_mark" : "", MarkedBonusDiceCount = marked ? 2 : 0 };
    private static void Attach(BattleUnitState source, params StringName[] ids) => source.ReplaceEquipmentAbilityProjectionTyped(
        new[] { new BattleEquipmentAbilitySourceState { EffectiveInstanceKey = "opening:test", SourceEquipmentInstanceId = "opening:test",
            EquipmentDefId = "opening:test", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
            AbilityIds = ids.Distinct().ToList() } }, null);
}
