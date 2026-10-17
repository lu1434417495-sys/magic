using System;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class run_flame_mage_spell_facade_regression : LifecycleTestSceneTree
{
    private static readonly StringName FireballSkillId = "mage_fireball";
    private static readonly StringName RingItemId = "acc_flame_mage_ring_1_4";
    private static readonly StringName RingModifierId = "flame_ring_1_optional";
    private static readonly StringName RingUsageId = "flame_ring_1_command";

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
                "flame_mage_spell_facade",
                "test",
                BuildWorldData(),
                party,
                "flame_mage_spell_facade_test",
                "Flame Mage Spell Facade Test",
                new Vector2I(8, 4),
                TestWorldGenerationDefinitionFactory.Load("test")
            );
            session.SetBattleSaveLock(true);

            facade = new GameRuntimeFacade();
            facade.Setup(session);
            TestSelectedRingOptionExecutesThroughFacade(facade);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            facade?.Dispose();
            if (session != null && !session.IsClosed)
                session.Dispose();
            RequestTestExit(_test.Finish("Flame mage spell facade regression"));
        }
    }

    private void TestSelectedRingOptionExecutesThroughFacade(GameRuntimeFacade facade)
    {
        BattleRuntimeModule battleRuntime = facade.GetBattleRuntime();
        PartyState party = facade.GetPartyState();
        _test.True(party != null, "facade 应持有测试 session 的正式队伍态。");
        if (party == null)
            return;
        BattleUnitState actor = battleRuntime._unit_factory
            .BuildAllyUnits(party, null)
            .Single(unit => unit.source_member_id == "flame_facade_hero");
        actor.faction_id = "player";
        actor.ControlModeKind = BattleUnitControlMode.Manual;
        actor.SetAnchorCoord(new Vector2I(1, 1));
        actor.SetKnownActiveSkillIds(new[] { FireballSkillId });
        actor.SetKnownSkillLevelTyped(FireballSkillId, 1);
        actor.attribute_snapshot.SetValue(AttributeService.HP_MAX, 1000);
        actor.attribute_snapshot.SetValue(AttributeService.MP_MAX, 500);
        actor.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 500);
        actor.attribute_snapshot.SetValue(AttributeService.AURA_MAX, 0);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        actor.SetCombatResources(1000, 500, 500, 0, 3, 4);

        EquipmentInstanceState ring = actor.GetEquipmentView().GetEquippedInstance("ring_1");
        _test.True(
            ring != null && ring.item_id == RingItemId,
            "正式 ally 投影应保留燃烧戒指实例。"
        );
        _test.True(
            actor.GetEquipmentAbilitySourcesReadViewTyped().Any(
                source => source?.AbilityIds?.Contains("binding.equipment.flame_mage.ring_1") == true
            ),
            "正式 ally 投影应包含燃烧戒指 equipment ability source。"
        );

        BattleUnitState target = BattleTestFixture.BuildUnit(
            "flame_facade_target",
            "enemy",
            new Vector2I(3, 1),
            currentHp: 200
        );
        target.attribute_snapshot.SetValue(AttributeService.HP_MAX, 200);
        target.SetEquipmentView(new EquipmentState());

        BattleState state = BattleTestFixture.BuildFlatState(
            "flame_mage_spell_facade",
            new Vector2I(8, 4)
        );
        state.seed = 77;
        state.world_coord = Vector2I.Zero;
        state.encounter_anchor_id = "flame_mage_spell_facade_encounter";
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromBattleStartContext(
                new GDictionary { ["world_step"] = 0 }
            )
        );
        state.SetPartyBackpackView(party.warehouse_state ?? new WarehouseState());
        BattleTestFixture.InstallUnits(state, new[] { actor }, new[] { target });

        facade.PrepareBattleStart(
            new EncounterAnchorData
            {
                entity_id = state.encounter_anchor_id,
                display_name = "燃烧戒指 facade 测试",
                world_coord = state.world_coord,
            }
        );
        battleRuntime.SetupStateForTests(state);
        facade.SetRuntimeBattleState(state);
        BattleTestFixture.ConfigureDamageResolverForTests(
            battleRuntime,
            new FixedFailedSaveDamageResolver()
        );
        BattleTestFixture.ConfigureHitResolverForTests(
            battleRuntime,
            new FixedHitResolver(20)
        );

        actor.ResetPerTurnCharges();
        actor.ResetTurnStateForTurnStartTyped();
        actor.SetCombatResources(1000, 500, 500, 0, 3, 4);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = actor.unit_id;
        facade.RefreshBattleSelectionState();

        RuntimeCommandResult select = facade.CommandBattleSelectSkillTyped(0);
        _test.True(select.Ok, $"facade 应能选择正式火球术。message={select.Message}");
        BattleEquipmentSpellOptionSnapshot option = facade.GetSelectedEquipmentSpellOption();
        _test.Eq(option.ModifierId, RingModifierId, "正式选择应发布燃烧戒指 modifier。");
        _test.Eq(option.RemainingUses, 3, "首次施法前应保留三次当日额度。");
        _test.True(option.Available, "正式火球术应允许启用燃烧戒指。");
        _test.False(option.Selected, "燃烧戒指默认不应自动勾选。");

        RuntimeCommandResult enable = facade.CommandBattleSetEquipmentSpellOptionTyped(true);
        _test.True(enable.Ok, $"facade 应能启用燃烧戒指。message={enable.Message}");
        facade.RefreshBattleSelectionState();
        BattleEquipmentSpellOptionSnapshot selected = facade.GetSelectedEquipmentSpellOption();
        _test.True(
            selected.Selected && selected.ModifierId == RingModifierId,
            "facade 开关写入的正式 modifier 应在刷新后继续保留。"
        );

        BattlePreview preview = facade.PreviewSelectedBattleSkillAtCoord(target.GetAnchorCoord());
        try
        {
            _test.True(
                preview?.allowed == true,
                $"正式 facade 预览应允许该火球目标。logs={FormatPreviewLogs(preview)}"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        _test.Eq(GetRingUsage(ring), 0, "预览不得消耗燃烧戒指当日额度。");

        int hpBefore = target.GetCurrentHp();
        RuntimeCommandResult execute = facade.CommandBattleMoveToTyped(target.GetAnchorCoord());
        _test.True(execute.Ok, $"facade 目标点击应提交正式火球命令。message={execute.Message}");
        _test.Eq(
            target.GetCurrentHp(),
            hpBefore - 39,
            "正式火球应结算 5D6、戒指固定 +3 与已选 1D6。"
        );
        _test.Eq(GetRingUsage(ring), 1, "最终命令应恰好消耗一次燃烧戒指当日额度。");
    }

    private static int GetRingUsage(EquipmentInstanceState ring) =>
        EquipmentAbilityUsageRuntime.GetUsedCount(
            ring,
            RingUsageId,
            EquipmentAbilityUsagePeriodKind.PerWorldDay,
            EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                0
            )
        );

    private static string FormatPreviewLogs(BattlePreview preview) =>
        preview == null
            ? "<null>"
            : string.Join(" | ", preview.LogLinesTyped.Select(line => line?.ToString() ?? ""));

    private static PartyState BuildParty()
    {
        var progress = new UnitProgress
        {
            unit_id = "flame_facade_hero",
            display_name = "Flame Facade Hero",
        };
        progress.unit_base_attributes.SetAttributeValue(AttributeService.HP_MAX, 1000);
        progress.unit_base_attributes.SetAttributeValue(AttributeService.MP_MAX, 500);
        progress.unit_base_attributes.SetAttributeValue(AttributeService.STAMINA_MAX, 500);
        progress.unit_base_attributes.SetAttributeValue(AttributeService.AURA_MAX, 0);
        progress.unit_base_attributes.SetAttributeValue("action_points", 3);
        progress.unit_base_attributes.SetAttributeValue("intelligence", 20);
        progress.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = FireballSkillId,
                is_learned = true,
                skill_level = 1,
            }
        );
        progress.UnlockCombatResource(
            CombatResourceIds.ToStringName(CombatResourceIdKind.Mp)
        );

        var equipment = new EquipmentState();
        equipment.SetEquippedEntry(
            "ring_1",
            RingItemId,
            new StringName[] { "ring_1" },
            EquipmentInstanceState.CreateInstance(RingItemId, "flame_facade_ring")
        );
        var member = new PartyMemberState
        {
            member_id = "flame_facade_hero",
            display_name = "Flame Facade Hero",
            progression = progress,
            equipment_state = equipment,
            current_hp = 1000,
            current_mp = 500,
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
