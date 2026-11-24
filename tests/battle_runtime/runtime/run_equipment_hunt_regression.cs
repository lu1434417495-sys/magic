using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_hunt_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            var dto = System.Text.Json.JsonSerializer.Deserialize(
                "{\"profile_id\":\"test\",\"logical_group_id\":\"hunt\",\"mark_binding_id\":\"mark\",\"mark_state_key\":\"prey\"}",
                EquipmentAbilityJsonSerializerContext.Default.EquipmentHuntProfileJsonDto);
            var imported = EquipmentAbilityImportGraphMapper.FromDto(dto);
            _test.Eq(imported.designate_range, 8, "source-generated JSON omission uses current designation range default");
            _test.Eq(imported.bonus_dice_sides, 6, "source-generated JSON omission uses current dice sides default");
            _test.Eq(imported.wound_duration_tu, 120, "source-generated JSON omission uses current wound duration default");
            _test.Eq(imported.designate_skill_id, "", "omitted strings normalize to the current optional empty value");
            var mark = Profile("mark") with { DesignateSkillId = "designate", MarkDurationTu = 240, AttackBonus = 1 };
            var fire = Profile("fire") with { AttackBonus = 1, SpecializedAttackBonus = 2, BonusDiceCount = 1,
                DiceCountLevel11 = 2, DiceCountLevel17 = 3, SpecializedBonusDiceCount = 1,
                BonusReplacementGroup = "silver", BonusPriority = 200 };
            var wound = Profile("wound") with { PeriodicHealingStatusId = "silver_wound",
                PeriodicHealingMultiplierPercent = 50, SpecializedPeriodicHealingMultiplierPercent = 0 };
            var high = Profile("high") with { MarkDurationTu = 300, AttackBonus = 2,
                SpecializedAttackBonus = 3, ConditionalArmorClassBonus = 1 };
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                ["mark"] = Binding("mark", mark), ["fire"] = Binding("fire", fire),
                ["wound"] = Binding("wound", wound), ["high"] = Binding("high", high),
                ["single"] = new EquipmentAbilityBindingDefinition { BindingId = "single", Reactions = new[]
                {
                    new EquipmentAbilityReactionDefinition { ReactionId = "single.hit", Trigger = EquipmentAbilityTriggerKind.OnDamageRoll,
                        Timing = EquipmentAbilityTimingKind.BeforeDamage, Actions = new[]
                        {
                            new EquipmentAbilityActionDefinition { ActionId = "single.dice", Kind = EquipmentAbilityActionKind.AddDamageDice,
                                PayloadDefinition = new AddDamageDiceActionPayloadDefinition { TargetSelector = "holder",
                                    RequireWeaponDamage = false, RequireActiveCommand = true, RequirePrimaryAttackSegment = true,
                                    DamageType = "radiant", Dice = new DiceExpressionDefinition
                                    { Terms = new[] { new DiceExpressionTermDefinition { DiceCount = 1, DiceSides = 4 } } } } }
                        } }
                } },
            };
            runtime = new BattleRuntimeModule();
            runtime.setup(equipment_ability_bindings: bindings);
            state = BattleTestFixture.BuildFlatState("hunt", new(6, 6));
            var actor = Unit("actor", "allies", new(1, 1));
            var target = Unit("target", "enemies", new(2, 1));
            var other = Unit("other", "enemies", new(3, 1));
            BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { target, other });
            runtime.SetupStateForTests(state);
            Attach(actor, "mark", "fire", "wound");
            using var grid = new BattleGridService();
            _test.True(BattleEquipmentHuntRules.TryDesignate(state, grid, actor, target, "designate", out _), "valid enemy can be designated");
            _test.Eq(BattleEquipmentHuntRules.GetActiveMark(state, actor, "hunt").ExpiresAtTu, 240, "three-piece mark has absolute expiry");
            _test.False(BattleEquipmentHuntRules.TryDesignate(state, grid, actor, actor, "designate", out _), "failed designation preserves current prey");
            _test.Eq(BattleEquipmentHuntRules.GetActiveMark(state, actor, "hunt").TargetUnitId, target.unit_id, "failure does not replace the prey");

            using var resolver = new FixedRollDamageResolver();
            var service = runtime.GetEquipmentAbilityRuntimeService();
            resolver.SetEquipmentAbilityPorts(service.DamageQuery, service);
            var effect = TestSkillDefinitionProjection.BuildEffect("damage", power: 10, damageTag: "physical_slash");
            var action = new BattleAttackActionContext(new(1), 1, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon);
            DamageResolutionContext Context() => DamageResolutionContext.Create(false, true, false)
                .WithBattleState(state).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithAttackCheck().WithAttackAction(action);
            actor.CharacterLevel = 12;
            int before = target.GetCurrentHp();
            resolver.ResolveEffects(actor, target, new[] { effect, effect, effect }, Context());
            _test.Eq(before - target.GetCurrentHp(), 66, "three true main segments each receive two D6 radiant");
            _test.Eq(BattlePeriodicHealingSuppressionRules.ResolveMultiplier(target, BattleHealingOriginKind.RegenerationTick, 0), 50, "positive main HP damage applies independent periodic wound");
            _test.Eq(BattlePeriodicHealingSuppressionRules.ResolveMultiplier(target, BattleHealingOriginKind.Direct, 0), 100, "direct healing is unchanged");
            before = other.GetCurrentHp();
            resolver.ResolveEffects(actor, other, new[] { effect }, Context());
            _test.Eq(before - other.GetCurrentHp(), 10, "other enemy receives no prey bonus");
            using (action.EnterSegmentRole(BattleAttackSegmentRole.SkillMilestoneReward))
            {
                before = target.GetCurrentHp();
                resolver.ResolveEffects(actor, target, new[] { effect }, Context());
                _test.Eq(before - target.GetCurrentHp(), 10, "derived milestone attack retains primary damage but gains no hunt dice");
            }
            target.RemoveStatusEffect("silver_wound");
            target.ReplaceShieldStateTyped(10, 10, 120, "test_shield", actor.unit_id, "test_shield");
            before = target.GetCurrentHp();
            resolver.ResolveEffects(actor, target, new[] { effect }, Context());
            _test.Eq(before - target.GetCurrentHp(), 12, "silver bonus can damage HP after the shield absorbs the entire primary segment");
            _test.False(target.HasStatusEffect("silver_wound"), "bonus-only HP loss cannot qualify a shielded main segment for wound");
            BattlePeriodicHealingRules.Apply(target, "test_regeneration", target.unit_id,
                BattleHealingOriginKind.RegenerationTick, 10, 0, 300, 30);
            var conditionalPreview = resolver.PreviewDamageEffectTyped(actor, target, effect,
                DamageResolutionContext.ForSkill("test_hunt").WithBattleState(state)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect).WithAttackAction(action));
            _test.Eq(conditionalPreview.HpDamage, 17, "conditional-on-hit preview includes the average two D6 hunt bonus");
            _test.Eq(BattleAiPeriodicHealingDenialRules.Estimate(state, actor, target, conditionalPreview.TargetPreviewAfter), 5,
                "AI values only five denied HP from the next observed ten-HP regeneration tick");
            _test.False(target.HasStatusEffect("silver_wound"), "canonical preview does not wound the real target");
            target.RemoveStatusEffect("test_regeneration");
            _test.Eq(BattleAiPeriodicHealingDenialRules.Estimate(state, actor, target, conditionalPreview.TargetPreviewAfter), 0,
                "AI assigns zero periodic-denial value without an observed periodic recovery");
            target.AddCreatureTypeTagTyped("shapechanger");
            _test.Eq(BattleEquipmentHuntRules.AttackBonus(state, grid, actor, target, action, action.DeliveryKind), 2, "specialized five-piece focus is replacement plus two");
            before = target.GetCurrentHp();
            resolver.ResolveEffects(actor, target, new[] { effect }, Context());
            _test.Eq(before - target.GetCurrentHp(), 28, "specialized target receives one extra die");
            _test.Eq(BattlePeriodicHealingSuppressionRules.ResolveMultiplier(target, BattleHealingOriginKind.RegenerationTick, 0), 0, "specialized wound suppresses periodic recovery fully");

            Attach(actor, "mark", "fire", "wound", "high");
            _test.Eq(BattleEquipmentHuntRules.GetActiveMark(state, actor, "hunt").ExpiresAtTu, 240, "threshold gain does not refresh existing mark");
            _test.Eq(BattleEquipmentHuntRules.AttackBonus(state, grid, actor, target, action, action.DeliveryKind), 3, "ten-piece focus takes highest tier");
            using (var hit = new BattleHitResolver())
            {
                var policy = new BattleAttackCheckPolicyService();
                policy.Setup(hit, service.AttackCheckQuery, grid);
                var actualCheck = new BattleAttackCheckPolicyContext { battle_state = state, attacker = actor, target = target,
                    attack_action = action, delivery_kind = action.DeliveryKind };
                var previewCheck = BattleAttackCheckPolicyService.AsPrimaryCommandPreview(new BattleAttackCheckPolicyContext
                    { battle_state = state, attacker = actor, target = target, delivery_kind = action.DeliveryKind });
                _test.Eq(policy.BuildModifierBundle(actualCheck).TotalBonus, policy.BuildModifierBundle(previewCheck).TotalBonus,
                    "canonical command-preview and execution collect the same conditional attack bonus");
                policy.Dispose();
            }
            _test.Eq(BattleEquipmentHuntRules.ArmorClassBonus(state, grid, actor, target), 1, "observable prey receives conditional defensive bonus");
            _test.Eq(BattleEquipmentHuntRules.ArmorClassBonus(state, grid, actor, other), 0, "unmarked attacker does not trigger defensive bonus");
            _test.True(BattleEquipmentHuntRules.TryDesignate(state, grid, actor, target, "designate", out _), "paid refresh succeeds");
            _test.Eq(BattleEquipmentHuntRules.GetActiveMark(state, actor, "hunt").ExpiresAtTu, 300, "new ten-piece mark uses 300 TU");
            Attach(actor, "mark");
            BattleEquipmentHuntRules.ReconcileMarks(state);
            _test.Eq(BattleEquipmentHuntRules.GetActiveMark(state, actor, "hunt").ExpiresAtTu, 300, "threshold loss does not shorten already committed expiry");
            var detached = BattleDetachedPreviewState.Create(state, actor);
            _test.Eq(BattleEquipmentHuntRules.GetActiveMark(detached.State, detached.GetUnit(actor.unit_id), "hunt").ExpiresAtTu, 300, "detached transfer preserves logical mark and absolute expiry");
            Attach(actor);
            BattleEquipmentHuntRules.ReconcileMarks(state);
            _test.True(BattleEquipmentHuntRules.GetActiveMark(state, actor, "hunt") == null, "loss of mark source clears prey");
            _test.Eq(BattlePeriodicHealingSuppressionRules.ResolveMultiplier(target, BattleHealingOriginKind.RegenerationTick, 0), 0, "wound survives source removal independently");
            Attach(actor, "single");
            before = target.GetCurrentHp();
            resolver.ResolveEffects(actor, target, new[] { effect }, Context());
            _test.Eq(before - target.GetCurrentHp(), 14, "ordinary primary attack receives optional single-item dice");
            using (action.EnterSegmentRole(BattleAttackSegmentRole.SkillMilestoneReward))
            {
                before = target.GetCurrentHp();
                resolver.ResolveEffects(actor, target, new[] { effect }, Context());
                _test.Eq(before - target.GetCurrentHp(), 10, "primary-only generic dice cannot become a fallback on derived reward attacks");
            }
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
        RequestTestExit(_test.Finish("Equipment hunt regression"));
    }

    private static EquipmentHuntProfileDefinition Profile(string id) => new()
    { ProfileId = id, LogicalGroupId = "hunt", MarkBindingId = "mark", MarkStateKey = "prey", SpecializedCreatureTag = "shapechanger" };
    private static EquipmentAbilityBindingDefinition Binding(string id, EquipmentHuntProfileDefinition profile) => new()
    { BindingId = id, Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { profile })};
    private static BattleUnitState Unit(string id, string faction, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, faction_id = faction, display_name = id };
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.SetCombatResources(1000, 0, 0, 0, 10, 10);
        unit.SetAnchorCoord(coord);
        unit.SetNaturalWeaponProjectionTyped("test_claw", "physical_slash", 1, new WeaponDice { dice_count = 1, dice_sides = 4 });
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }
    private static void Attach(BattleUnitState actor, params StringName[] bindings) => actor.ReplaceEquipmentAbilityProjectionTyped(
        new[] { new BattleEquipmentAbilitySourceState { EffectiveInstanceKey = "test:hunt", SourceEquipmentInstanceId = "test:hunt",
            EquipmentDefId = "test_hunt", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment, AbilityIds = new(bindings) } }, null);
}
