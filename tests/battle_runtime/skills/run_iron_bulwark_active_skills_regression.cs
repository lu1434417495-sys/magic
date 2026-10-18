using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_iron_bulwark_active_skills_regression : LifecycleTestSceneTree
{
    private static readonly StringName RaiseGuard = "equipment_iron_bulwark_raise_guard";
    private static readonly StringName Cover = "equipment_iron_bulwark_cover";
    private static readonly StringName ShieldWall = "equipment_iron_bulwark_shield_wall";
    private static readonly StringName Sacrifice = "equipment_iron_bulwark_sacrifice";
    private static readonly StringName Rally = "equipment_iron_bulwark_rally";
    private static readonly StringName HoldGround = "equipment_iron_bulwark_hold_ground";
    private static readonly StringName Fortress = "equipment_iron_bulwark_fortress_form";

    private readonly TestHarness _test = new();
    private long _nextActionId = 1000;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestRaiseGuardCommandAndConsumption();
            TestCoverTargetingUsageAndConsumption();
            TestShieldWallAndRallyIndependentTimedGrants();
            TestSacrificeTargetingAndSourceRemoval();
            TestEightPieceGuardCommandConsumptionAndSourceRemoval();
            TestPreparedGuardPrioritySharedOpportunityAndCooldown();
            TestEightPieceCooldownDoesNotBlockFortressAutomaticGuard();
            TestTenPieceFortressCommandTimerAndAutomaticGuard();
            TestShieldWallAndFortressAuraTakeHighest();
            TestTenPieceFortressDynamicAuraAndExpiry();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Iron Bulwark active skill command regression"));
    }

    private void TestRaiseGuardCommandAndConsumption()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(2);
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("raise_enemy", "enemy", new Vector2I(4, 3));
        wearer.SetFacing(BattleFacing.East);
        fixture.Start(wearer, enemy);

        Issue(fixture, RaiseGuard, wearer, expectedApAfter: 2, "举铠格挡");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1, "举铠格挡正式命令应建立一次预备。");
        using BattleEquipmentDefenseEvent defense = BeginDefense(fixture, enemy, wearer);
        _test.Eq(BattleEquipmentDefenseEventRules.Reduce(defense, wearer, 100, BattleDamageOriginKind.MainDirectEffect), 50,
            "举铠格挡应把下一次合格近战主直接伤害减半。");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0, "成功减伤后举铠格挡预备应被消费。");
    }

    private void TestCoverTargetingUsageAndConsumption()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(4);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("cover_ally", "player", new Vector2I(4, 3));
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("cover_enemy", "enemy", new Vector2I(5, 3));
        fixture.Start(new[] { wearer, ally }, new[] { enemy });

        AssertRejectedWithoutCost(fixture, Cover, enemy, "掩护不能选择敌人");
        AssertRejectedWithoutCost(fixture, Cover, wearer, "掩护不能选择施放者自身");
        Issue(fixture, Cover, ally, expectedApAfter: 2, "斗篷·掩护");
        _test.Eq(DailyUsage(wearer, "cloak", "grant.iron_bulwark.cover"), 1, "掩护应消耗斗篷每日次数。");
        _test.True(wearer.EquipmentDefenseState.Preparations.Values.Any(value => value.TargetUnitId == ally.unit_id),
            "掩护预备应绑定被选择的其他友方。");

        var action = Action(BattleAttackDeliveryKind.RangedWeapon);
        _test.True(BattleEquipmentDefenseEventRules.TryCancelHit(
                fixture.State, fixture.Runtime.GetGridService(), enemy, ally, action, BattleDamageOriginKind.MainDirectEffect),
            "掩护应取消目标下一次敌方主直接命中。");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0, "取消命中后掩护预备应被消费。");
        fixture.ResetActivation();
        _test.False(fixture.EquipmentSkill(Cover)?.IsSelectable == true, "掩护同一世界日不得再次选择。");
    }

    private void TestShieldWallAndRallyIndependentTimedGrants()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(6, 8);
        BattleUnitState near = IronBulwarkBattleFixture.Unit("buff_near", "player", new Vector2I(4, 3));
        BattleUnitState far = IronBulwarkBattleFixture.Unit("buff_far", "player", new Vector2I(8, 3));
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("buff_enemy", "enemy", new Vector2I(9, 3));
        fixture.Start(new[] { wearer, near, far }, new[] { enemy });

        Issue(fixture, ShieldWall, wearer, expectedApAfter: 1, "坚守·盾墙号召");
        _test.Eq(DailyUsage(wearer, "ring_1", "grant.iron_bulwark.shield_wall"), 1, "盾墙应消耗坚守戒指每日次数。");
        fixture.ResetActivation();
        Issue(fixture, Rally, wearer, expectedApAfter: 1, "军旗·鼓舞");
        _test.Eq(DailyUsage(wearer, "special_trinket", "grant.iron_bulwark.rally"), 1, "鼓舞应消耗军旗每日次数。");

        _test.Eq(near.EquipmentDefenseState.TimedGrants.Count, 2, "范围内其他友方应分别保留盾墙与鼓舞两个独立状态。");
        _test.Eq(far.EquipmentDefenseState.TimedGrants.Count, 0, "3格外友方不应获得盾墙或鼓舞。");
        _test.Eq(wearer.EquipmentDefenseState.TimedGrants.Count, 0, "盾墙与鼓舞均不应授予施放者自身。");
        _test.True(near.EquipmentDefenseState.TimedGrants.Values.All(grant => grant.ExpiresAtTu == 300),
            "盾墙与鼓舞均应冻结为300 TU独立持续时间。");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, near, fixture.Runtime.GetGridService()), 1,
            "盾墙状态应为受益者提供AC+1。");
        _test.True(BattleEquipmentDefenseRules.ForcedMoveImmune(near, shove: true), "盾墙状态应令受益者免疫推搡。");
        _test.False(BattleEquipmentDefenseRules.ForcedMoveImmune(near, shove: false), "盾墙状态不应扩张为全部强制位移免疫。");
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(near, 0), 2, "鼓舞状态应提供攻击+2。");
        _test.Eq(BattleEquipmentDefenseRules.SaveBonus(near, 0, forcedMove: false, prone: false), 2,
            "鼓舞状态应提供通用六类属性豁免+2。");

        fixture.RemoveEquipment();
        _test.Eq(near.EquipmentDefenseState.TimedGrants.Count, 2, "施放后卸装不得取消已授予的盾墙与鼓舞。");
        near.SetAnchorCoord(new Vector2I(9, 9));
        fixture.Reconcile();
        _test.Eq(near.EquipmentDefenseState.TimedGrants.Count, 2, "受益者离开原范围后两个状态仍应持续。");
        fixture.State.timeline.current_tu = 299;
        fixture.Reconcile();
        _test.Eq(near.EquipmentDefenseState.TimedGrants.Count, 2, "盾墙与鼓舞在300 TU前不应提前到期。");
        fixture.State.timeline.current_tu = 300;
        fixture.Reconcile();
        _test.Eq(near.EquipmentDefenseState.TimedGrants.Count, 0, "盾墙与鼓舞应在300 TU到期。");
    }

    private void TestSacrificeTargetingAndSourceRemoval()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(7);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("sacrifice_ally", "player", new Vector2I(4, 3));
        BattleUnitState far = IronBulwarkBattleFixture.Unit("sacrifice_far", "player", new Vector2I(6, 3));
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("sacrifice_enemy", "enemy", new Vector2I(5, 4));
        fixture.Start(new[] { wearer, ally, far }, new[] { enemy });

        AssertRejectedWithoutCost(fixture, Sacrifice, far, "牺牲不能选择1格外友方");
        AssertRejectedWithoutCost(fixture, Sacrifice, wearer, "牺牲不能选择施放者自身");
        Issue(fixture, Sacrifice, ally, expectedApAfter: 2, "牺牲");
        _test.Eq(DailyUsage(wearer, "ring_2", "grant.iron_bulwark.sacrifice"), 1, "牺牲应消耗戒指每日次数。");
        _test.True(wearer.EquipmentDefenseState.Preparations.Values.Any(value => value.TargetUnitId == ally.unit_id),
            "牺牲正式命令应将预备绑定到所选其他友方。");

        fixture.Runtime.GetDamageResolver().ResolveEffects(
            enemy,
            ally,
            new[] { TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_blunt", power: 40) },
            DamageResolutionContext.Empty().WithBattleState(fixture.State)
        );
        _test.Eq(ally.GetCurrentHp(), 300, "牺牲应令原友方的正值父伤害包不进入生命。");
        _test.Eq(wearer.GetCurrentHp(), 260, "牺牲应让穿戴者一次承受原友方的完整40点入血伤害。");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0, "真实转移伤害后牺牲预备应被消费。");
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(wearer, 0), 2,
            "穿戴者因代伤实际损失生命后应获得攻击+2。");
        fixture.Runtime.OnEquipmentActivationAccepted(wearer);
        fixture.Runtime.OnEquipmentActivationEnded(wearer);
        _test.Eq(BattleEquipmentDefenseRules.TimedAttackBonus(wearer, 0), 0,
            "牺牲攻击+2应在触发后的下一次自身正常行动结束时清除。");

        fixture.ResetActivation();
        _test.False(fixture.EquipmentSkill(Sacrifice)?.IsSelectable == true, "牺牲同一世界日不得再次选择。");

        using var removalFixture = new IronBulwarkBattleFixture();
        BattleUnitState removalWearer = removalFixture.Equip(7);
        BattleUnitState removalAlly = IronBulwarkBattleFixture.Unit("sacrifice_removal_ally", "player", new Vector2I(4, 3));
        BattleUnitState removalEnemy = IronBulwarkBattleFixture.Unit("sacrifice_removal_enemy", "enemy", new Vector2I(5, 3));
        removalFixture.Start(new[] { removalWearer, removalAlly }, new[] { removalEnemy });
        Issue(removalFixture, Sacrifice, removalAlly, expectedApAfter: 2, "牺牲来源移除测试");
        removalFixture.RemoveEquipment();
        _test.Eq(removalWearer.EquipmentDefenseState.Preparations.Count, 0, "牺牲来源卸下后，尚未触发的预备应撤销。");
    }

    private void TestEightPieceGuardCommandConsumptionAndSourceRemoval()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("hold_ally", "player", new Vector2I(3, 4));
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("hold_enemy", "enemy", new Vector2I(4, 3));
        wearer.SetFacing(BattleFacing.East);
        fixture.Start(new[] { wearer, ally }, new[] { enemy });

        Issue(fixture, HoldGround, wearer, expectedApAfter: 2, "坚守阵地");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1, "八件套命令应建立一次前方保护预备。");
        using (BattleEquipmentDefenseEvent defense = BeginDefense(fixture, enemy, wearer, ally))
        {
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(defense, wearer, 100, BattleDamageOriginKind.MainDirectEffect), 50,
                "八件套应令穿戴者同次主直接伤害减半。");
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(defense, ally, 100, BattleDamageOriginKind.MainDirectEffect), 75,
                "八件套应令2格内同次受击友方减伤25%。");
        }
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 0, "八件套成功保护后应消费预备。");

        using var removalFixture = new IronBulwarkBattleFixture();
        BattleUnitState removalWearer = removalFixture.Equip(0, 1, 2, 3, 4, 5, 6, 7);
        BattleUnitState removalEnemy = IronBulwarkBattleFixture.Unit("hold_removal_enemy", "enemy", new Vector2I(4, 3));
        removalFixture.Start(removalWearer, removalEnemy);
        Issue(removalFixture, HoldGround, removalWearer, expectedApAfter: 2, "坚守阵地来源移除测试");
        removalFixture.RemoveEquipment();
        _test.Eq(removalWearer.EquipmentDefenseState.Preparations.Count, 0, "卸下套装来源后八件套未触发预备应撤销。");
    }

    private void TestPreparedGuardPrioritySharedOpportunityAndCooldown()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("priority_ally", "player", new Vector2I(3, 4));
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("priority_enemy", "enemy", new Vector2I(4, 3));
        wearer.SetFacing(BattleFacing.East);
        fixture.Start(new[] { wearer, ally }, new[] { enemy });

        Issue(fixture, RaiseGuard, wearer, expectedApAfter: 2, "共享组臂铠预备");
        Issue(fixture, HoldGround, wearer, expectedApAfter: 1, "共享组八件预备");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Count, 1,
            "八件套更高优先级预备应替换同组臂铠预备，而非并存。");
        _test.Eq(wearer.EquipmentDefenseState.Preparations.Values.Single().SkillId, HoldGround,
            "同组只应保留八件套团队保护预备。");
        AssertRejectedWithoutCost(fixture, RaiseGuard, wearer, "较弱臂铠不得覆盖已准备的八件套保护");

        using (BattleEquipmentDefenseEvent defense = BeginDefense(fixture, enemy, wearer, ally))
        {
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(defense, wearer, 100, BattleDamageOriginKind.MainDirectEffect), 50,
                "共享组应采用八件套较高优先级的自身50%保护。");
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(defense, ally, 100, BattleDamageOriginKind.MainDirectEffect), 75,
                "共享组应采用八件套较高优先级的友方25%保护。");
        }
        _test.True(wearer.EquipmentDefenseState.SpentOpportunityGroups.Contains("bulwark_defense_opportunity"),
            "八件套成功保护应消费与臂铠共享的防守机会。");
        BattleEquipmentDefenseSource holdSource = wearer.EquipmentDefenseState.Sources.Single(source =>
            source.Profile is EquipmentPreparedGuardDefenseDefinition guard
                && guard.ActivationSkillId == HoldGround);
        _test.Eq(
            wearer.EquipmentDefenseState.CooldownUntilTu.GetValueOrDefault(
                BattleEquipmentDefenseRules.CooldownKey(holdSource)
            ),
            120,
            "八件套成功保护应只为自己的稳定binding+profile冷却键写入120 TU。"
        );
        _test.False(fixture.EquipmentSkill(RaiseGuard)?.IsSelectable == true,
            "共享防守机会消费后臂铠不得在同一正常行动再次预备。");
        _test.False(fixture.EquipmentSkill(HoldGround)?.IsSelectable == true,
            "共享防守机会消费后八件套不得在同一正常行动再次预备。");

        EquipmentState originalEquipment = wearer.GetEquipmentView();
        fixture.RemoveEquipment();
        wearer.SetEquipmentView(originalEquipment);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(wearer);
        _test.False(fixture.EquipmentSkill(RaiseGuard)?.IsSelectable == true,
            "卸装再穿回不得刷新已经消费的共享防守机会。");
        _test.False(fixture.EquipmentSkill(HoldGround)?.IsSelectable == true,
            "换装投影重建不得刷新八件套共享机会或120 TU冷却。");

        fixture.State.timeline.current_tu = 60;
        fixture.ResetActivation();
        fixture.Runtime.OnEquipmentActivationAccepted(wearer);
        _test.False(fixture.EquipmentSkill(HoldGround)?.IsSelectable == true,
            "八件套成功保护后60 TU的新正常行动仍在120 TU冷却中。");
        _test.True(fixture.EquipmentSkill(RaiseGuard)?.IsSelectable == true,
            "下一次accepted正常行动应恢复臂铠共享机会，不受八件套自身剩余冷却锁定。");
        fixture.State.timeline.current_tu = 119;
        fixture.ResetActivation();
        fixture.Runtime.OnEquipmentActivationAccepted(wearer);
        _test.False(fixture.EquipmentSkill(HoldGround)?.IsSelectable == true,
            "八件套120 TU冷却在119 TU不得提前恢复。");
        fixture.State.timeline.current_tu = 120;
        fixture.ResetActivation();
        fixture.Runtime.OnEquipmentActivationAccepted(wearer);
        _test.True(fixture.EquipmentSkill(HoldGround)?.IsSelectable == true,
            "八件套应在120 TU边界的下一次accepted正常行动恢复可用。");
    }

    private void TestEightPieceCooldownDoesNotBlockFortressAutomaticGuard()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("fortress_after_hold_enemy", "enemy", new Vector2I(4, 3));
        wearer.SetFacing(BattleFacing.East);
        fixture.Start(wearer, enemy);

        Issue(fixture, HoldGround, wearer, expectedApAfter: 2, "移动要塞前的八件预备");
        using (BattleEquipmentDefenseEvent hold = BeginDefense(fixture, enemy, wearer))
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(hold, wearer, 100, BattleDamageOriginKind.MainDirectEffect), 50,
                "八件套应先成功保护并启动自己的120 TU冷却。");
        Issue(fixture, Fortress, wearer, expectedApAfter: 0, "八件触发后立即开启移动要塞");
        using (BattleEquipmentDefenseEvent fortress = BeginDefense(fixture, enemy, wearer))
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(fortress, wearer, 100, BattleDamageOriginKind.MainDirectEffect), 50,
                "八件套仍在120 TU冷却时，刚开启的十件形态应立即进行独立自动保护。");
    }

    private void TestTenPieceFortressCommandTimerAndAutomaticGuard()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("fortress_ally", "player", new Vector2I(3, 4));
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("fortress_enemy", "enemy", new Vector2I(4, 3));
        wearer.SetFacing(BattleFacing.East);
        fixture.Start(new[] { wearer, ally }, new[] { enemy });

        Issue(fixture, Fortress, wearer, expectedApAfter: 1, "移动要塞");
        _test.True(wearer.EquipmentDefenseState.FormExpiresAtTu.Values.SingleOrDefault() == 300,
            "移动要塞应从施放时刻持续300 TU。");
        _test.Eq(BattleEquipmentDefenseRules.GetCriticalDowngradeChance(fixture.State, wearer), 5000,
            "头盔与移动要塞形态的50%暴击降级应同组取最高5000，而非叠成7500。");
        fixture.ResetActivation();
        _test.False(fixture.EquipmentSkill(Fortress)?.IsSelectable == true, "移动要塞每场战斗只能使用一次。");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, ally, fixture.Runtime.GetGridService()), 1,
            "移动要塞应为2格内其他友方提供AC+1。");
        _test.True(BattleEquipmentDefenseRules.ForcedMoveImmune(ally), "移动要塞应令范围内其他友方免疫强制位移。");
        _test.True(BattleEquipmentDefenseRules.ProneImmune(ally), "移动要塞应令范围内其他友方免疫倒地。");

        using (BattleEquipmentDefenseEvent first = BeginDefense(fixture, enemy, wearer, ally))
        {
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(first, wearer, 100, BattleDamageOriginKind.MainDirectEffect), 50,
                "移动要塞每个自动防守窗口应令穿戴者主直接伤害减半。");
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(first, ally, 100, BattleDamageOriginKind.MainDirectEffect), 75,
                "移动要塞同次应令附近受击友方减伤25%。");
        }
        using (BattleEquipmentDefenseEvent blocked = BeginDefense(fixture, enemy, wearer))
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(blocked, wearer, 100, BattleDamageOriginKind.MainDirectEffect), 100,
                "同一60 TU窗口内后续攻击不应再次自动防守。");
        fixture.State.timeline.current_tu = 60;
        using (BattleEquipmentDefenseEvent refreshed = BeginDefense(fixture, enemy, wearer))
            _test.Eq(BattleEquipmentDefenseEventRules.Reduce(refreshed, wearer, 100, BattleDamageOriginKind.MainDirectEffect), 50,
                "60 TU后移动要塞自动防守应恢复。");

        fixture.RemoveEquipment();
        _test.Eq(wearer.EquipmentDefenseState.FormExpiresAtTu.Count, 0, "卸下十件套来源应结束移动要塞形态。");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, ally, fixture.Runtime.GetGridService()), 0,
            "来源移除后移动要塞光环不应继续生效。");
    }

    private void TestTenPieceFortressDynamicAuraAndExpiry()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("fortress_dynamic_ally", "player", new Vector2I(4, 3));
        ally.attribute_snapshot.SetValue(AttributeContentRules.MovePointCapacityBonus, 4);
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("fortress_dynamic_enemy", "enemy", new Vector2I(5, 3));
        fixture.Start(new[] { wearer, ally }, new[] { enemy });
        Issue(fixture, Fortress, wearer, expectedApAfter: 1, "移动要塞动态光环");

        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, ally, fixture.Runtime.GetGridService()), 1,
            "移动要塞生效时进入2格的其他友方应动态获得AC+1。");
        _test.Eq(ally.GetMovePointCapacity(), 6,
            "动态光环移动夹具必须提供足以完成3格往返的合法移动容量。");
        ally.SetCurrentMovePoints(6);
        MoveThroughProductionPath(fixture, ally, new Vector2I(4, 6));
        _test.Eq(ally.GetAnchorCoord(), new Vector2I(4, 6),
            "正式移动命令应把友方带出移动要塞2格光环。");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, ally, fixture.Runtime.GetGridService()), 0,
            "其他友方移出2格后应立即失去移动要塞动态AC光环。");
        _test.False(BattleEquipmentDefenseRules.ForcedMoveImmune(ally),
            "其他友方移出2格后应立即失去移动要塞强制位移免疫。");
        ally.ResetPerTurnCharges();
        ally.ResetTurnStateForTurnStartTyped();
        ally.SetCurrentMovePoints(6);
        MoveThroughProductionPath(fixture, ally, new Vector2I(4, 3));
        _test.Eq(ally.GetAnchorCoord(), new Vector2I(4, 3),
            "下一正常行动的正式移动命令应把友方带回移动要塞范围。");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, ally, fixture.Runtime.GetGridService()), 1,
            "其他友方重新进入2格后应重新获得移动要塞动态AC光环。");
        _test.True(BattleEquipmentDefenseRules.ProneImmune(ally),
            "其他友方重新进入2格后应重新获得移动要塞倒地免疫。");

        fixture.State.timeline.current_tu = 299;
        fixture.Reconcile();
        _test.Eq(wearer.EquipmentDefenseState.FormExpiresAtTu.Count, 1,
            "移动要塞形态在300 TU前不得提前到期。");
        fixture.State.timeline.current_tu = 300;
        fixture.Reconcile();
        _test.Eq(wearer.EquipmentDefenseState.FormExpiresAtTu.Count, 0,
            "移动要塞形态应在精确300 TU边界到期。");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, ally, fixture.Runtime.GetGridService()), 0,
            "形态到期后其他友方不得继续保留动态AC光环。");
        _test.False(BattleEquipmentDefenseRules.ProneImmune(ally),
            "形态到期后其他友方不得继续保留动态倒地免疫。");
        _test.Eq(BattleEquipmentDefenseRules.GetCriticalDowngradeChance(fixture.State, wearer), 5000,
            "移动要塞到期后头盔自身的50%暴击降级仍应保留。");
    }

    private void TestShieldWallAndFortressAuraTakeHighest()
    {
        using var fixture = new IronBulwarkBattleFixture();
        BattleUnitState wearer = fixture.Equip(0, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        BattleUnitState ally = IronBulwarkBattleFixture.Unit("aura_group_ally", "player", new Vector2I(4, 3));
        BattleUnitState enemy = IronBulwarkBattleFixture.Unit("aura_group_enemy", "enemy", new Vector2I(7, 3));
        fixture.Start(new[] { wearer, ally }, new[] { enemy });

        Issue(fixture, Fortress, wearer, expectedApAfter: 1, "移动要塞AC替换组");
        fixture.ResetActivation();
        Issue(fixture, ShieldWall, wearer, expectedApAfter: 1, "盾墙AC替换组");
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(fixture.State, ally, fixture.Runtime.GetGridService()), 1,
            "盾墙状态与移动要塞友方光环应在bulwark_aura_ac组只取最高+1，不得叠成+2。");
    }

    private static void MoveThroughProductionPath(
        IronBulwarkBattleFixture fixture,
        BattleUnitState unit,
        Vector2I destination
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = unit.unit_id,
            target_coord = destination,
        };
        try
        {
            using var batch = new BattleEventBatch();
            fixture.Runtime._movement_service.HandleMoveCommand(unit, command, batch);
        }
        finally
        {
            BattleTestFixture.DisposeBattleCommand(command);
        }
    }

    private void Issue(
        IronBulwarkBattleFixture fixture,
        StringName skillId,
        BattleUnitState target,
        int expectedApAfter,
        string label
    )
    {
        BattleAvailableSkillEntry entry = fixture.EquipmentSkill(skillId);
        _test.True(entry?.IsSelectable == true, $"{label}在正式装备技能列表中应可用。");
        BattleCommand command = fixture.Command(skillId, target);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview.allowed, $"{label}正式命令预览应通过：{string.Join(" | ", preview.log_lines)}");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.True(batch != null, $"{label}正式命令应返回事件批次。");
        _test.Eq(fixture.Wearer.GetCurrentAp(), expectedApAfter, $"{label}应扣除正确AP。");
    }

    private void AssertRejectedWithoutCost(
        IronBulwarkBattleFixture fixture,
        StringName skillId,
        BattleUnitState invalidTarget,
        string label
    )
    {
        int ap = fixture.Wearer.GetCurrentAp();
        int usageEntries = UsageEntryCount(fixture.Wearer);
        BattleCommand command = fixture.Command(skillId, invalidTarget);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.False(preview.allowed, label);
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.True(batch != null && batch.log_lines.Count > 0, $"{label}时正式提交应返回阻断反馈。");
        _test.Eq(fixture.Wearer.GetCurrentAp(), ap, $"{label}时不得扣AP。");
        _test.Eq(UsageEntryCount(fixture.Wearer), usageEntries,
            $"{label}时不得消耗装备次数。");
    }

    private BattleEquipmentDefenseEvent BeginDefense(
        IronBulwarkBattleFixture fixture,
        BattleUnitState attacker,
        params BattleUnitState[] targets
    )
    {
        var action = Action(BattleAttackDeliveryKind.MeleeWeapon);
        return BattleEquipmentDefenseEventRules.Begin(
            action,
            fixture.State,
            attacker,
            targets,
            fixture.Runtime.GetGridService()
        );
    }

    private BattleAttackActionContext Action(BattleAttackDeliveryKind delivery) => new(
        new BattleAttackActionId(_nextActionId++),
        _nextActionId,
        BattleEffectOrigin.PlayerCommand(),
        delivery,
        new BattleRootDamageCommandState()
    );

    private static int DailyUsage(BattleUnitState wearer, StringName slot, StringName usageId)
    {
        EquipmentInstanceState instance = wearer.GetEquipmentView().GetEquippedInstance(slot);
        return EquipmentAbilityUsageRuntime.GetUsedCount(
            instance,
            usageId,
            EquipmentAbilityUsagePeriodKind.PerWorldDay,
            EquipmentAbilityUsageRuntime.ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind.PerWorldDay, 3)
        );
    }

    private static int UsageEntryCount(BattleUnitState wearer)
    {
        EquipmentState equipment = wearer.GetEquipmentView();
        return equipment.GetEntrySlotIdsTyped()
            .Sum(slot => equipment.GetEquippedInstance(slot)?.ability_usage_periods?.Count ?? 0);
    }
}
