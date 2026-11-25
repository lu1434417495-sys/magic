using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class run_skill_multi_target_facade_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName MissileId = "mage_arcane_missile";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade facade = null;
        try
        {
            session = GameSessionTestFactory.CreateSyntheticFromProcessSnapshot(_ => { });
            PartyState party = BuildParty();
            session.ConfigureRuntimeWorldForTests(
                "multi_target_facade_scenario",
                "test",
                BuildWorldData(),
                party,
                "multi_target_facade_test",
                "Multi Target Facade Test",
                new Vector2I(8, 4),
                TestWorldGenerationDefinitionFactory.Load("test")
            );
            session.SetBattleSaveLock(true);

            facade = new GameRuntimeFacade();
            facade.Setup(session);
            RunFacadeSelectionScenario(facade);
        }
        catch (Exception exception)
        {
            _test.Fail($"Multi-target facade scenario: {exception}");
        }
        finally
        {
            facade?.Dispose();
            if (session != null && !session.IsClosed)
                session.Dispose();
            RequestTestExit(_test.Finish("Multi-target facade scenario regression"));
        }
    }

    private void RunFacadeSelectionScenario(GameRuntimeFacade facade)
    {
        BattleRuntimeModule battleRuntime = facade.GetBattleRuntime();
        PartyState party = facade.GetPartyState();
        _test.True(party != null, "facade 应持有正式测试队伍态。");
        if (party == null)
            return;

        BattleUnitState actor = battleRuntime._unit_factory
            .BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == "multi_target_facade_hero");
        ConfigureActor(actor);
        BattleUnitState enemyA = BuildEnemy("facade_target_a", new Vector2I(3, 1));
        BattleUnitState enemyB = BuildEnemy("facade_target_b", new Vector2I(3, 2));
        BattleUnitState enemyC = BuildEnemy("facade_target_c", new Vector2I(3, 3));

        BattleState state = BattleTestFixture.BuildFlatState(
            "multi_target_facade_scenario",
            new Vector2I(9, 7)
        );
        state.seed = 81;
        state.world_coord = Vector2I.Zero;
        state.encounter_anchor_id = "multi_target_facade_encounter";
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new GDictionary { ["world_step"] = 0 }
            )
        );
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());
        BattleTestFixture.InstallUnits(
            state,
            new[] { actor },
            new[] { enemyA, enemyB, enemyC }
        );

        facade.PrepareBattleStart(
            new EncounterAnchorData
            {
                entity_id = state.encounter_anchor_id,
                display_name = "多目标 facade 测试",
                world_coord = state.world_coord,
            }
        );
        battleRuntime.SetupStateForTests(state);
        facade.SetRuntimeBattleState(state);
        BattleTestFixture.ConfigureDamageResolverForTests(
            battleRuntime,
            new FixedHitMaxDamageResolver()
        );
        BattleTestFixture.ConfigureHitResolverForTests(
            battleRuntime,
            new FixedHitResolver(20)
        );

        RunRepeatQueueAndAutoCommit(facade, state, actor, enemyA, enemyB);
        RunEmptyCellConfirmation(facade, state, actor, enemyC);
    }

    private void RunRepeatQueueAndAutoCommit(
        GameRuntimeFacade facade,
        BattleState state,
        BattleUnitState actor,
        BattleUnitState enemyA,
        BattleUnitState enemyB
    )
    {
        PrepareActivation(facade, state, actor);
        SelectViaFacade(facade, MissileId);
        int hpABefore = enemyA.GetCurrentHp();
        int hpBBefore = enemyB.GetCurrentHp();
        int apBefore = actor.GetCurrentAp();
        int mpBefore = actor.GetCurrentMp();
        int staminaBefore = actor.GetCurrentStamina();

        facade.SelectBattleCellTyped(actor.GetAnchorCoord());
        AssertQueueCleared(facade, "尝试选择非法自身目标");
        facade.SelectBattleCellTyped(enemyA.GetAnchorCoord());
        AssertQueuedTargets(facade, new[] { enemyA.unit_id }, "合法目标进入待确认队列");
        RuntimeCommandResult cleared = facade.CommandBattleClearSkillTyped();
        _test.True(cleared.Ok, $"待确认的多目标动作可以取消。message={cleared.Message}");
        AssertQueueCleared(facade, "主动取消未提交的目标");
        _test.Eq(enemyA.GetCurrentHp(), hpABefore, "取消未确认技能不造成伤害。");
        _test.Eq(actor.GetCurrentAp(), apBefore, "取消未确认技能不消耗 AP。");
        _test.Eq(actor.GetCurrentMp(), mpBefore, "取消未确认技能不消耗 MP。");
        SelectViaFacade(facade, MissileId);

        facade.SelectBattleCellTyped(enemyA.GetAnchorCoord());
        facade.SelectBattleCellTyped(enemyA.GetAnchorCoord());
        AssertQueuedTargets(
            facade,
            new[] { enemyA.unit_id, enemyA.unit_id },
            "奥术飞弹允许同一目标重复占据两个有序槽位"
        );
        RuntimeCommandResult commit = facade.SelectBattleCellTyped(enemyB.GetAnchorCoord());

        _test.True(commit.Ok, $"第三个槽位应自动提交正式奥术飞弹。message={commit.Message}");
        _test.Eq(enemyA.GetCurrentHp(), hpABefore - 10,
            "重复目标按两个正式 1D4+1 最大伤害槽位结算。");
        _test.Eq(enemyB.GetCurrentHp(), hpBBefore - 5,
            "独立目标按一个正式 1D4+1 最大伤害槽位结算。");
        _test.Eq(actor.GetCurrentAp(), apBefore - 1, "三槽飞弹正式提交 1 AP。");
        _test.Eq(actor.GetCurrentMp(), mpBefore - 27,
            "三槽飞弹按生产逐槽规则扣除 27 MP。");
        _test.Eq(actor.GetCurrentStamina(), staminaBefore - 33,
            "三槽飞弹按生产逐槽规则扣除 33 体力。");
        AssertQueueCleared(facade, "奥术飞弹满额提交");
    }

    private void RunEmptyCellConfirmation(
        GameRuntimeFacade facade,
        BattleState state,
        BattleUnitState actor,
        BattleUnitState target
    )
    {
        PrepareActivation(facade, state, actor);
        SelectViaFacade(facade, MissileId);
        int hpBefore = target.GetCurrentHp();
        int apBefore = actor.GetCurrentAp();
        int mpBefore = actor.GetCurrentMp();
        int staminaBefore = actor.GetCurrentStamina();

        facade.SelectBattleCellTyped(target.GetAnchorCoord());
        AssertQueuedTargets(facade, new[] { target.unit_id },
            "最低数量达标但未满额时保留一个待确认槽位");
        RuntimeCommandResult commit = facade.SelectBattleCellTyped(new Vector2I(8, 6));

        _test.True(commit.Ok, $"达标后点击空格应确认当前队列。message={commit.Message}");
        _test.Eq(target.GetCurrentHp(), hpBefore - 5,
            "空格确认提交一个正式 1D4+1 最大伤害槽位。");
        _test.Eq(actor.GetCurrentAp(), apBefore - 1, "一槽飞弹正式提交 1 AP。");
        _test.Eq(actor.GetCurrentMp(), mpBefore - 9, "一槽确认只支付 9 MP。");
        _test.Eq(actor.GetCurrentStamina(), staminaBefore - 11,
            "一槽确认只支付 11 体力。");
        AssertQueueCleared(facade, "空格确认提交");
    }

    private void SelectViaFacade(GameRuntimeFacade facade, StringName expectedSkillId)
    {
        facade.CommandBattleClearSkillTyped();
        for (int slot = 0; slot < 12; slot++)
        {
            RuntimeCommandResult result = facade.CommandBattleSelectSkillTyped(slot);
            if (result.Ok && facade.GetSelectedBattleSkillId() == expectedSkillId)
                return;
            facade.CommandBattleClearSkillTyped();
        }
        _test.Fail($"无法通过 GameRuntimeFacade 选择正式技能 {expectedSkillId}。");
    }

    private static void PrepareActivation(
        GameRuntimeFacade facade,
        BattleState state,
        BattleUnitState actor
    )
    {
        actor.ResetPerTurnCharges();
        actor.ResetTurnStateForTurnStartTyped();
        actor.SetCombatResources(500, 100, 100, 0, 2, 4);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = actor.unit_id;
        facade.CommandBattleClearSkillTyped();
        facade.RefreshBattleSelectionState();
    }

    private void AssertQueuedTargets(
        GameRuntimeFacade facade,
        IReadOnlyList<StringName> expected,
        string label
    )
    {
        IReadOnlyList<StringName> actual = facade.GetSelectedBattleSkillTargetUnitIds();
        _test.True(
            actual.SequenceEqual(expected),
            $"{label}。actual=[{string.Join(",", actual)}] expected=[{string.Join(",", expected)}]"
        );
    }

    private void AssertQueueCleared(GameRuntimeFacade facade, string label)
    {
        _test.Eq(facade.GetSelectedBattleSkillTargetUnitIds().Count, 0,
            label + " 后清除目标单位队列。");
        _test.Eq(facade.GetSelectedBattleSkillTargetCoords().Count, 0,
            label + " 后清除目标坐标队列。");
    }

    private static void ConfigureActor(BattleUnitState actor)
    {
        actor.faction_id = "player";
        actor.ControlModeKind = BattleUnitControlMode.Manual;
        actor.SetAnchorCoord(new Vector2I(1, 2));
        actor.SetKnownActiveSkillIds(new[] { MissileId });
        actor.SetKnownSkillLevelTyped(MissileId, 1);
        actor.attribute_snapshot.SetValue(AttributeService.HP_MAX, 500);
        actor.attribute_snapshot.SetValue(AttributeService.MP_MAX, 100);
        actor.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 100);
        actor.attribute_snapshot.SetValue(AttributeService.AURA_MAX, 0);
        actor.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 2);
        actor.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 100);
        actor.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 100);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        actor.SetCombatResources(500, 100, 100, 0, 2, 4);
    }

    private static BattleUnitState BuildEnemy(StringName id, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, "enemy", coord, 2, 500);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 500);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    private static PartyState BuildParty()
    {
        var progress = new UnitProgress
        {
            unit_id = "multi_target_facade_hero",
            display_name = "Multi Target Facade Hero",
        };
        progress.unit_base_attributes.SetAttributeValue(AttributeService.HP_MAX, 500);
        progress.unit_base_attributes.SetAttributeValue(AttributeService.MP_MAX, 100);
        progress.unit_base_attributes.SetAttributeValue(AttributeService.STAMINA_MAX, 100);
        progress.unit_base_attributes.SetAttributeValue(AttributeService.AURA_MAX, 0);
        progress.unit_base_attributes.SetAttributeValue("action_points", 2);
        progress.unit_base_attributes.SetAttributeValue("agility", 20);
        progress.unit_base_attributes.SetAttributeValue("intelligence", 20);
        progress.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = MissileId,
                is_learned = true,
                skill_level = 1,
            }
        );
        progress.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        progress.UnlockCombatResource(
            CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina)
        );

        var member = new PartyMemberState
        {
            member_id = "multi_target_facade_hero",
            display_name = "Multi Target Facade Hero",
            progression = progress,
            equipment_state = new EquipmentState(),
            current_hp = 500,
            current_mp = 100,
            current_aura = 0,
        };
        var party = new PartyState
        {
            leader_member_id = member.member_id,
            main_character_member_id = member.member_id,
            active_member_ids = new GStringNameArray { member.member_id },
            warehouse_state = new WarehouseState(),
        };
        party.SetMemberState(member);
        return party;
    }

    private static GDictionary BuildWorldData() =>
        new()
        {
            ["map_seed"] = 1,
            ["world_step"] = 0,
            ["next_equipment_instance_serial"] = 1,
            ["active_submap_id"] = "",
            ["submap_return_stack"] = new GArray(),
            ["settlements"] = new GArray(),
            ["world_events"] = new GArray(),
            ["encounter_anchors"] = new GArray(),
            ["mounted_submaps"] = new GDictionary(),
            ["world_npcs"] = new GArray(),
            ["player_start_coord"] = Vector2I.Zero,
            ["player_start_settlement_id"] = "",
            ["player_start_settlement_name"] = "",
            ["fog_states"] = new GDictionary
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion,
                ["factions"] = new GDictionary(),
            },
        };
}
