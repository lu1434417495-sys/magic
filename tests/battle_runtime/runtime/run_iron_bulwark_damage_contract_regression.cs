using System;
using System.Linq;
using Godot;

public partial class run_iron_bulwark_damage_contract_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private long _actionId = 100;
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestHandsActualDamageAndExcludedOrigins();
            TestSkippedActivationDoesNotExpirePreparation();
            TestFrozenFieldSelectionAndCommit();
            TestOverlappingProtectorsUseHighestPerTarget();
            TestFieldRequiresWearerAndFront();
            TestCoverCancelsDamageAndControlOnlyAfterHit();
            TestSacrificeAggregatesInlineSegmentsWithoutSecondMitigation();
            TestSacrificeShieldLayersAndControlStaySeparate();
            TestSacrificePreservesPostShieldConversionShares();
            TestSacrificeTerrainAndFatalDamage();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Iron bulwark damage contracts regression"));
    }

    private void TestSkippedActivationDoesNotExpirePreparation()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(2);
        wearer.ControlModeKind = BattleUnitControlMode.Manual;
        var enemy = IronBulwarkBattleFixture.Unit("skip_enemy", "enemy", new(8, 3));
        f.Start(wearer, enemy);
        Cast(f, "equipment_iron_bulwark_raise_guard");
        wearer.SetStatusEffect(new BattleStatusEffectState { status_id = "paralyzed", duration = 60, stacks = 1 });
        f.State.PhaseKind = BattlePhaseKind.TimelineRunning;
        f.State.active_unit_id = "";
        f.State.timeline.ready_unit_ids.Add(wearer.unit_id);
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(f.Runtime, batch,
            BattleEffectOrigin.Timeline("ready_unit_activation"),
            () => f.Runtime._timeline_driver.ActivateNextReadyUnit(batch));
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1,
            "A real control-skipped timeline activation does not expire the prepared defense.");
        _test.Eq(wearer.EquipmentDefenseState.NormalActivationSequence, 0,
            "Control skip must not count as an accepted normal activation.");
        wearer.EraseStatusEffect("paralyzed");
        f.State.timeline.ready_unit_ids.Add(wearer.unit_id);
        using var acceptedBatch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(f.Runtime, acceptedBatch,
            BattleEffectOrigin.Timeline("ready_unit_activation"),
            () => f.Runtime._timeline_driver.ActivateNextReadyUnit(acceptedBatch));
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0,
            "The next accepted normal activation expires the unused preparation.");
        _test.Eq(wearer.EquipmentDefenseState.NormalActivationSequence, 1,
            "The accepted normal activation advances the defensive opportunity boundary once.");
    }

    private void TestHandsActualDamageAndExcludedOrigins()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(2);
        var enemy = IronBulwarkBattleFixture.Unit("hands_enemy", "enemy", new(2, 3));
        wearer.SetFacing(BattleFacing.East); // Incoming attack is from behind; hands have no facing restriction.
        f.Start(wearer, enemy);
        Cast(f, "equipment_iron_bulwark_raise_guard");
        Attack(f, enemy, wearer, Damage(20), BattleAttackDeliveryKind.RangedWeapon);
        _test.Eq(wearer.GetCurrentHp(), 280, "Hands do not reduce ranged main damage.");
        Attack(f, enemy, wearer, Damage(1));
        _test.Eq(wearer.GetCurrentHp(), 279, "One point rounds up to one and spends no guard opportunity.");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1, "No positive reduction leaves the hands prepared.");
        Attack(f, enemy, wearer, Damage(21));
        _test.Eq(wearer.GetCurrentHp(), 268, "Rear melee 21 damage is reduced to ceil(10.5)=11.");
        Attack(f, enemy, wearer, Damage(20));
        _test.Eq(wearer.GetCurrentHp(), 248, "The later hit no longer receives the consumed preparation.");
        f.ResetActivation();
        _test.False(f.EquipmentSkill("equipment_iron_bulwark_raise_guard")?.IsSelectable == true,
            "Resetting AP cannot recreate the shared normal-activation defense opportunity.");
    }

    private void TestFrozenFieldSelectionAndCommit()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(0, 1, 2, 3, 4, 5, 6, 7);
        wearer.SetFacing(BattleFacing.East);
        var a = IronBulwarkBattleFixture.Unit("a", "player", new(3, 4)); a.SetCurrentHp(90);
        var b = IronBulwarkBattleFixture.Unit("b", "player", new(3, 2)); b.SetCurrentHp(120);
        var c = IronBulwarkBattleFixture.Unit("c", "player", new(2, 3)); c.SetCurrentHp(150);
        var d = IronBulwarkBattleFixture.Unit("d", "player", new(2, 4)); d.SetCurrentHp(180);
        var enemy = IronBulwarkBattleFixture.Unit("field_enemy", "enemy", new(5, 3));
        f.Start(new[] { wearer, a, b, c, d }, new[] { enemy });
        Cast(f, "equipment_iron_bulwark_hold_ground");
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(f.Runtime, batch, () =>
        {
            using var logical = f.Runtime.BeginLogicalAttack(BattleAttackDeliveryKind.ProjectileSpell);
            var action = logical.Context;
            using var scope = BattleEquipmentDefenseEventRules.Begin(action, f.State, enemy,
                new[] { d, c, b, a, wearer }, f.Runtime.GetGridService());
            Attack(f, enemy, a, Damage(40), action: action);
            _test.Eq(a.GetCurrentHp(), 60, "An ally resolved before the wearer receives the frozen 25% field reduction.");
            wearer.MarkDead();
            Attack(f, enemy, b, Damage(40), action: action);
            Attack(f, enemy, c, Damage(40), action: action);
            Attack(f, enemy, d, Damage(40), action: action);
            _test.Eq(b.GetCurrentHp(), 90, "After the first committed benefit, source death does not cancel the same event's second protected ally.");
            _test.Eq(c.GetCurrentHp(), 120, "The third selected ally remains protected after source death.");
            _test.Eq(d.GetCurrentHp(), 140, "Only the lowest-health three allies are selected; the fourth receives full damage.");
            var first = action.AllocateDefenseEventId();
            var second = action.AllocateDefenseEventId();
            _test.False(first == second, "Repeat/chain occurrences sharing one ActionId still allocate distinct defense events.");
            scope.Dispose();
            logical.Complete();
        });
    }

    private void TestOverlappingProtectorsUseHighestPerTarget()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(0, 1, 2, 3, 4, 5, 6, 7);
        wearer.SetFacing(BattleFacing.East);
        // Synthetic second source tests the generic overlap rule; production unique acquisition
        // remains covered separately and is not bypassed by the game.
        var second = wearer.DuplicateForPreview();
        second.unit_id = "second_wall";
        second.SetAnchorCoord(new(3, 4));
        var ally = IronBulwarkBattleFixture.Unit("overlap_ally", "player", new(4, 3));
        var enemy = IronBulwarkBattleFixture.Unit("overlap_enemy", "enemy", new(5, 3));
        f.Start(new[] { wearer, second, ally }, new[] { enemy });
        Cast(f, "equipment_iron_bulwark_hold_ground");
        second.EquipmentDefenseState = wearer.EquipmentDefenseState.Clone();
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(f.Runtime, batch, () =>
        {
            using var logical = f.Runtime.BeginLogicalAttack(BattleAttackDeliveryKind.ProjectileSpell);
            using var scope = BattleEquipmentDefenseEventRules.Begin(logical.Context, f.State, enemy,
                new[] { ally, wearer, second }, f.Runtime.GetGridService());
            Attack(f, enemy, ally, Damage(40), action: logical.Context);
            Attack(f, enemy, wearer, Damage(40), action: logical.Context);
            Attack(f, enemy, second, Damage(40), action: logical.Context);
            _test.Eq(ally.GetCurrentHp(), 270, "Overlapping walls give the ally one 25% reduction.");
            _test.Eq(wearer.GetCurrentHp(), 280, "First protector receives its own 50% reduction.");
            _test.Eq(second.GetCurrentHp(), 280, "Second protector also receives its own 50%, not the first wall's ally 25%.");
            _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0, "The first beneficial source consumes its preparation.");
            _test.Eq(second.EquipmentDefenseState.Preparations.Count, 0, "The second source consumes its preparation only when it improves protection.");
            scope.Dispose();
            logical.Complete();
        });
    }

    private void TestFieldRequiresWearerAndFront()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(0, 1, 2, 3, 4, 5, 6, 7);
        wearer.SetFacing(BattleFacing.East);
        var ally = IronBulwarkBattleFixture.Unit("field_ally", "player", new(3, 4));
        var enemy = IronBulwarkBattleFixture.Unit("rear_enemy", "enemy", new(1, 3));
        f.Start(new[] { wearer, ally }, new[] { enemy });
        Cast(f, "equipment_iron_bulwark_hold_ground");
        var action = Action(BattleAttackDeliveryKind.ProjectileSpell);
        using (var rear = BattleEquipmentDefenseEventRules.Begin(action, f.State, enemy,
            new[] { wearer, ally }, f.Runtime.GetGridService()))
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(rear, wearer, 40, BattleDamageOriginKind.MainDirectEffect), 40,
                "Eight-piece guard does not cover rear attacks.");
        enemy.SetAnchorCoord(new(5, 3));
        using (var absent = BattleEquipmentDefenseEventRules.Begin(action, f.State, enemy,
            new[] { ally }, f.Runtime.GetGridService()))
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(absent, ally, 40, BattleDamageOriginKind.MainDirectEffect), 40,
                "An attack without wearer damage eligibility cannot trigger the field for an ally.");
        using (var excluded = BattleEquipmentDefenseEventRules.Begin(action, f.State, enemy,
            new[] { wearer, ally }, f.Runtime.GetGridService()))
        {
            foreach (var origin in new[] { BattleDamageOriginKind.TimelineUpkeep, BattleDamageOriginKind.EquipmentBonus,
                BattleDamageOriginKind.Terrain, BattleDamageOriginKind.EquipmentDirectReaction, BattleDamageOriginKind.SelfDamage })
                _test.Eq(BattleEquipmentDefenseEventRules.Reduce(excluded, wearer, 40, origin), 40,
                    $"Guard never reduces {origin}.");
            wearer.MarkDead();
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(excluded, ally, 40, BattleDamageOriginKind.MainDirectEffect), 40,
                "Source death before any positive benefit cancels the uncommitted frozen plan.");
        }
    }

    private void TestCoverCancelsDamageAndControlOnlyAfterHit()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(4);
        var ally = IronBulwarkBattleFixture.Unit("cover_ally", "player", new(4, 3));
        var enemy = IronBulwarkBattleFixture.Unit("cover_enemy", "enemy", new(5, 3));
        enemy.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped",
            weapon_item_id = "weapon_unique_longsword_smiths_regret",
            weapon_profile_type_id = "test_cover_charge_weapon",
            weapon_range_type = "melee",
            weapon_family = "sword",
            weapon_current_grip = "one_handed",
            weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
            weapon_two_handed_dice = new WeaponDice(),
            weapon_physical_damage_tag = "physical_slash",
        });
        enemy.ReplaceEquipmentAbilityProjectionTyped(new[]
        {
            new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "projected:cover_charge_probe",
                EquipmentDefId = "weapon_unique_longsword_smiths_regret",
                SourceEquipmentInstanceId = "cover_charge_probe",
                SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new()
                {
                    "dawn_paladin_feet_charge_radiance",
                    "binding.weapon.sword.smiths_regret.moradin_forgiveness",
                },
            },
        }, temporalProgressModifiers: null);
        enemy.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "smiths_regret_moradin_grace",
            duration = 60,
            stacks = 1,
            source_unit_id = enemy.unit_id,
        });
        f.Start(new[] { wearer, ally }, new[] { enemy });
        f.Runtime.GetEquipmentAbilityRuntimeService().GrantChargeOpportunities(enemy);
        _test.Eq(enemy.EquipmentChargeState.ChargeOpportunitySourceKeys.Count, 1,
            "The charge probe must begin with one first-melee opportunity.");
        Cast(f, "equipment_iron_bulwark_cover", ally);
        f.Resolver.ResolveEffects(enemy, ally, new[] { Damage(9) },
            DamageResolutionContext.Empty().WithBattleState(f.State).WithDamageOriginKind(BattleDamageOriginKind.TimelineUpkeep));
        _test.Eq(ally.GetCurrentHp(), 291, "Cover does not intercept DOT/save-only damage without a successful attack check.");
        var result = f.Attack(enemy, ally,
            new[] { WeaponDamage(25), TestSkillDefinitionProjection.BuildEffect("status", statusId: "prone", durationTu: 60) },
            BattleAttackDeliveryKind.MeleeWeapon);
        _test.False(result.AttackSuccess, "Cover turns the next successful direct hit into a cancelled hit.");
        _test.Eq(ally.GetCurrentHp(), 291, "Cover cancels all damage from that hit.");
        _test.False(ally.HasStatusEffect("prone"), "Cover also cancels that hit's attached harmful status.");
        _test.Eq(enemy.EquipmentChargeState.ChargeOpportunitySourceKeys.Count, 0,
            "The first melee attempt must consume its charge opportunity even when cover cancels a confirmed hit.");
        _test.Eq(enemy.GetStatusEffect("smiths_regret_moradin_grace")?.stacks ?? 0, 1,
            "Cover cancellation must not publish the attack-check miss reaction.");
        var laterHit = Attack(f, enemy, ally, WeaponDamage(25));
        _test.Eq(ally.GetCurrentHp(), 260,
            "The later hit deals only the fixed 25 plus maximum 1D6 weapon damage; the covered attempt already spent Dawn's charge bonus.");
        _test.False(laterHit.DamageEvents.Any(damageEvent => damageEvent.DamageTag == new StringName("radiant")),
            "The later hit must not receive Dawn radiant dice after cover consumed the first-melee opportunity.");
        _test.Eq(enemy.GetStatusEffect("smiths_regret_moradin_grace")?.stacks ?? 0, 0,
            "A later real hit should consume the attack-check grace after the covered hit skipped that reaction.");
    }

    private void TestSacrificeAggregatesInlineSegmentsWithoutSecondMitigation()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(7);
        wearer.SetStatusEffect(new BattleStatusEffectState { status_id = "damage_reduction_up", duration = 300, power = 1, stacks = 1 });
        var ally = IronBulwarkBattleFixture.Unit("sacrifice_ally", "player", new(4, 3));
        var enemy = IronBulwarkBattleFixture.Unit("sacrifice_enemy", "enemy", new(5, 3));
        f.Start(new[] { wearer, ally }, new[] { enemy });
        Cast(f, "equipment_iron_bulwark_sacrifice", ally);
        ApplySleeping(ally);
        using var segment = new CombatDamageSegmentDef { damage_tag = "fire", power = 13 };
        using var resource = new CombatEffectDef { effect_type = "damage", damage_tag = "physical_blunt", power = 7 };
        resource.extra_damage_segments.Add(segment);
        var definition = CombatEffectDefinition.FromDiagnosticFixture(resource, "test://bulwark_parent_packet");
        var result = Attack(f, enemy, ally, definition);
        _test.Eq(ally.GetCurrentHp(), 300, "Original target receives no HP damage from either declared inline segment.");
        _test.True(ally.HasStatusEffect("sleeping"),
            "A fully redirected packet with no original absorption must not wake the untouched original target.");
        _test.False(ally.HasStatusEffect("wakeful"),
            "A fully redirected packet must not synthesize wakeful on the untouched original target.");
        _test.Eq(wearer.GetCurrentHp(), 280, "The complete 7+13 parent packet transfers once, without guardian flat DR applied again.");
        _test.True(result.DamageEvents.Any(e => e.RedirectedToUnitId == wearer.unit_id && e.RedirectedDamage == 20),
            "The returned damage report identifies the actual redirected victim and full packet budget.");
        _test.Eq(wearer.EquipmentDefenseState.SacrificeAttackBonus, 2, "Real guardian HP loss grants the configured attack bonus once.");
        Attack(f, enemy, ally, Damage(10));
        _test.Eq(ally.GetCurrentHp(), 290, "A later parent packet stays with the original target after the redirect was consumed.");
    }

    private void TestSacrificeShieldLayersAndControlStaySeparate()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(7);
        var ally = IronBulwarkBattleFixture.Unit("shield_ally", "player", new(4, 3));
        var enemy = IronBulwarkBattleFixture.Unit("shield_enemy", "enemy", new(5, 3));
        f.Start(new[] { wearer, ally }, new[] { enemy });
        Cast(f, "equipment_iron_bulwark_sacrifice", ally);
        ally.ReplaceShieldStateTyped(20, 20, 300, "original_shield", ally.unit_id, "probe");
        ApplySleeping(ally);
        Attack(f, enemy, ally, Damage(10));
        _test.Eq(wearer.GetCurrentHp(), 300, "An entirely shield-absorbed hit creates no transfer budget.");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1, "No original HP budget preserves sacrifice preparation.");
        _test.False(ally.HasStatusEffect("sleeping"), "Positive shield absorption must wake the original target even when redirect budget is zero.");
        _test.True(ally.HasStatusEffect("wakeful"), "Shield absorption wake-up must keep the canonical wakeful successor.");
        ally.EraseStatusEffect("wakeful");
        ally.ClearShield();
        BattleTemporaryHitPointService.Grant(ally, 10, 300,
            new(ally.unit_id, "temporary_only_probe", "temporary_only_probe"), 0);
        ApplySleeping(ally);
        var temporaryOnlyResult = Attack(f, enemy, ally, Damage(10));
        _test.Eq(BattleTemporaryHitPointService.Read(ally, 0).Remaining, 0,
            "Temporary HP alone can absorb the complete parent packet.");
        _test.False(ally.HasStatusEffect("sleeping"),
            "Positive temporary-HP absorption must wake the original target even without shield absorption or redirect budget.");
        _test.True(temporaryOnlyResult.RemovedStatusEffectIds.Contains(new StringName("sleeping")),
            "The zero-budget temporary-HP path must report the removed sleep status.");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1,
            "A fully temporary-HP-absorbed packet still leaves sacrifice prepared because no redirect budget exists.");
        ally.EraseStatusEffect("wakeful");
        ally.ReplaceShieldStateTyped(3, 3, 300, "original_shield", ally.unit_id, "probe");
        BattleTemporaryHitPointService.Grant(ally, 4, 300,
            new(ally.unit_id, "original_temporary_probe", "original_temporary_probe"), 0);
        ApplySleeping(ally);
        wearer.ReplaceShieldStateTyped(4, 4, 300, "guardian_shield", wearer.unit_id, "probe");
        BattleTemporaryHitPointService.Grant(wearer, 5, 300,
            new(wearer.unit_id, "temporary_probe", "temporary_probe"), 0);
        var result = f.Attack(enemy, ally, new[] { Damage(20),
            TestSkillDefinitionProjection.BuildEffect("status", statusId: "prone", durationTu: 60) });
        _test.Eq(ally.GetCurrentHp(), 300, "The original target takes no HP damage after its shield reduces the parent budget.");
        _test.Eq(ally.GetShieldStateTyped().CurrentHp, 0, "Original shield is consumed before transferring the remaining 17.");
        _test.Eq(BattleTemporaryHitPointService.Read(ally, 0).Remaining, 0,
            "Original temporary HP is consumed before the remaining packet is redirected.");
        _test.False(ally.HasStatusEffect("sleeping"),
            "Positive original shield/temporary-HP absorption must wake before redirect returns early.");
        _test.True(ally.HasStatusEffect("wakeful"),
            "Redirected damage must preserve the original target's wakeful transition.");
        _test.True(result.RemovedStatusEffectIds.Contains(new StringName("sleeping")),
            "Redirected result must report sleep removed by original-target absorption.");
        _test.Eq(wearer.GetCurrentHp(), 296, "Guardian shield 4 then temporary HP 5 absorb the 13-point transfer before HP loses 4.");
        _test.Eq(wearer.GetShieldStateTyped().CurrentHp, 0, "Guardian shield is consumed by the transferred budget.");
        _test.Eq(BattleTemporaryHitPointService.Read(wearer, 0).Remaining, 0, "Guardian temporary HP is consumed after its shield.");
        _test.True(ally.HasStatusEffect("prone") && !wearer.HasStatusEffect("prone"),
            "Damage redirection leaves the original hit's attached control on the original target.");
        _test.True(result.DamageEvents.Any(e => e.RedirectedDamage == 13 && e.RedirectedHpDamage == 4
            && e.RedirectedShieldAbsorbed == 9), "Damage report separates transferred budget, absorption and actual guardian HP loss.");
    }

    private void TestSacrificePreservesPostShieldConversionShares()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(7);
        var ally = IronBulwarkBattleFixture.Unit("conversion_ally", "player", new(4, 3));
        var enemy = IronBulwarkBattleFixture.Unit("conversion_enemy", "enemy", new(5, 3));
        f.Start(new[] { wearer, ally }, new[] { enemy });
        // A synthetic source projection isolates the cross-set conversion/redirect contract;
        // the converter itself is the immutable production Frost Warden body definition.
        ally.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = "conversion_probe", SourceEquipmentInstanceId = "conversion_probe",
            EquipmentDefId = "armor_frost_warden_body", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
            AbilityIds = new() { "binding.equipment.frost_warden.body" },
        } }, Array.Empty<BattleTemporalProgressModifierState>());
        ally.SetDamageResistanceTyped("freeze", "half");
        Cast(f, "equipment_iron_bulwark_sacrifice", ally);
        ally.ReplaceShieldStateTyped(10, 10, 300, "conversion_shield", ally.unit_id, "probe");
        f.Runtime.GetEquipmentAbilityRuntimeService().ConfigureRollGateValuesForTests(new[] { 1 });
        var result = Attack(f, enemy, ally,
            TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: 20));
        var transferred = result.DamageEvents.FirstOrDefault(e => e.RedirectedToUnitId == wearer.unit_id);
        _test.Eq(wearer.GetCurrentHp(), 295, "The original shield removes ten from the converted parent packet before transfer.");
        _test.Eq(transferred.RedirectedDamage, 5, "Conversion transfer retains the post-shield total budget.");
        _test.True(transferred.PacketSegments != null, "The transferred packet exposes canonical component shares.");
        if (transferred.PacketSegments == null) return;
        _test.Eq(transferred.PacketSegments.Where(segment => segment.DamageTag == "fire").Sum(segment => segment.HpBudget), 0,
            "Original-type-first shield spending leaves no fire HP budget; it must not be re-proportioned from pre-shield amounts.");
        _test.Eq(transferred.PacketSegments.Where(segment => segment.DamageTag == "freeze").Sum(segment => segment.HpBudget), 5,
            "The surviving converted freeze component retains all five points of the transferred HP budget.");
    }

    private void TestSacrificeTerrainAndFatalDamage()
    {
        using var f = new IronBulwarkBattleFixture();
        var wearer = f.Equip(7);
        var ally = IronBulwarkBattleFixture.Unit("terrain_ally", "player", new(4, 3));
        var enemy = IronBulwarkBattleFixture.Unit("terrain_enemy", "enemy", new(8, 3));
        f.Start(new[] { wearer, ally }, new[] { enemy });
        Cast(f, "equipment_iron_bulwark_sacrifice", ally);
        wearer.SetCurrentHp(10);
        f.Resolver.ResolveEffects(enemy, ally, new[] { Damage(20) },
            DamageResolutionContext.Empty().WithBattleState(f.State).WithDamageOriginKind(BattleDamageOriginKind.Terrain));
        _test.False(wearer.IsAlive(), "Terrain's positive HP packet can kill the sacrificing wearer.");
        _test.True(ally.IsAlive() && ally.GetCurrentHp() == 300, "Transferred lethal damage must not kill or wound the original target.");
    }

    private void Cast(IronBulwarkBattleFixture f, StringName skill, BattleUnitState target = null)
    {
        var command = f.Command(skill, target);
        using var result = f.Runtime.IssueCommand(command);
        _test.True(f.Wearer.GetCurrentAp() < 3, $"Production grant {skill} must actually execute.");
    }
    private AttackEffectResolutionResult Attack(IronBulwarkBattleFixture f, BattleUnitState source,
        BattleUnitState target, CombatEffectDefinition effect,
        BattleAttackDeliveryKind delivery = BattleAttackDeliveryKind.MeleeWeapon, BattleAttackActionContext action = null)
        => f.Attack(source, target, new[] { effect }, delivery, action: action);
    private BattleAttackActionContext Action(BattleAttackDeliveryKind delivery) =>
        new(new BattleAttackActionId(++_actionId), _actionId, BattleEffectOrigin.PlayerCommand(), delivery);
    private static CombatEffectDefinition Damage(int amount) =>
        TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_blunt", power: amount);

    private static CombatEffectDefinition WeaponDamage(int amount)
    {
        using var resource = new CombatEffectDef
        {
            effect_type = "damage",
            damage_tag = "physical_slash",
            power = amount,
            add_weapon_dice = true,
            requires_weapon = true,
            use_weapon_physical_damage_tag = true,
        };
        return CombatEffectDefinition.FromDiagnosticFixture(resource, "test://iron_bulwark_cover_charge");
    }

    private static void ApplySleeping(BattleUnitState target)
    {
        target.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "sleeping",
            duration = 120,
            stacks = 1,
            skip_turn = true,
            break_on_positive_damage = true,
            on_removed_status_id = "wakeful",
            on_removed_status_save_immunity_tags = new() { "sleep" },
            on_removed_status_undispellable = true,
            on_removed_status_consume_after_normal_turn = true,
        });
    }
}
