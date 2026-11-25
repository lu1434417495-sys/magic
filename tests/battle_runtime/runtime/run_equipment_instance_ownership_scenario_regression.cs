using System;
using System.Collections.Generic;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

// This protects the production change-equipment transaction against a corrupt
// battle-local ownership graph.  It deliberately moves through rejected,
// repaired, stale, and successful command states instead of testing the
// resolver helpers in isolation.
public partial class run_equipment_instance_ownership_scenario_regression : LifecycleTestSceneTree
{
    private static readonly StringName OldHelmId = "ownership_old_helm";
    private static readonly StringName NewHelmId = "ownership_new_helm";
    private static readonly StringName OldHelmInstanceId = "ownership_old_helm_001";
    private static readonly StringName NewHelmInstanceId = "ownership_new_helm_001";
    private static readonly StringName StrayInstanceId = "ownership_stray_001";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        BattleRuntimeModule runtime = null;
        CharacterManagementModule gateway = null;
        BattleState state = null;
        try
        {
            runtime = BuildRuntime(out gateway);
            state = BuildState();
            BattleUnitState hero = BuildUnit("ownership_hero", Vector2I.Zero, 4);
            hero.source_member_id = "ownership_hero";
            hero.SetEquipmentView(new EquipmentState());
            hero.GetEquipmentView().SetEquippedEntry(
                "head",
                OldHelmId,
                new[] { new StringName("head") },
                MakeInstance(OldHelmInstanceId, OldHelmId, 17)
            );
            BattleUnitState enemy = BuildUnit("ownership_enemy", new Vector2I(2, 0), 0);
            enemy.faction_id = "enemy";
            InstallUnits(runtime, state, hero, enemy);
            state.GetPartyBackpackView().equipment_instances = new List<EquipmentInstanceState>
            {
                MakeInstance(OldHelmInstanceId, OldHelmId, 17),
                MakeInstance(NewHelmInstanceId, NewHelmId, 29),
            };
            runtime.SetupStateForTests(state);

            BattleCommand replace = BuildEquipCommand(hero.unit_id, NewHelmId);
            AssertDisplacedDuplicateRejectsAtomically(runtime, state, hero, replace);

            // The fixture repair stands in for a load-time/state-repair owner.  The
            // next three steps prove the normal command remains strict after it sees
            // a coherent graph: the global duplicate-owner invariant rejects an
            // unrelated malformed pair, a stale item claim is rejected, then the
            // canonical instance claim succeeds and swaps the actual instances.
            state.GetPartyBackpackView().RemoveEquipmentInstanceAt(0);
            AssertGlobalDuplicateOwnerRejectsAtomically(runtime, state, hero, replace);
            state.GetPartyBackpackView().ReplaceEquipmentInstances(new[]
            {
                MakeInstance(NewHelmInstanceId, NewHelmId, 29),
            });
            AssertStaleItemClaimRejectsWithoutMutation(runtime, state, hero);
            AssertReplacementTransfersWholeInstances(runtime, state, hero, replace);
        }
        catch (Exception ex)
        {
            _test.Fail($"Equipment instance ownership scenario crashed: {ex}");
        }
        finally
        {
            runtime?.Dispose();
            gateway?.Dispose();
        }
        RequestTestExit(_test.Finish("Equipment instance ownership scenario regression"));
    }

    private void AssertDisplacedDuplicateRejectsAtomically(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState hero,
        BattleCommand replace
    )
    {
        BattlePreview preview = runtime.PreviewCommand(replace);
        _test.False(preview.allowed, "A duplicate displaced instance blocks the canonical preview.");
        BattleEventBatch batch = runtime.IssueCommand(replace);
        IReadOnlyDictionary<string, object> report = FindReport(batch.report_entries);
        _test.Eq(DictString(report, "error_code"), "equipment_instance_already_in_backpack",
            "The attempted replacement rejects before returning an already-backpacked displaced instance.");
        _test.Eq(hero.GetCurrentAp(), 4, "Rejected duplicate ownership does not spend AP.");
        _test.Eq(hero.GetEquipmentView().GetEquippedInstanceId("head").ToString(), OldHelmInstanceId.ToString(),
            "Rejected duplicate ownership leaves the equipped instance untouched.");
        AssertBackpackIds(state, OldHelmInstanceId, NewHelmInstanceId);
    }

    private void AssertGlobalDuplicateOwnerRejectsAtomically(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState hero,
        BattleCommand replace
    )
    {
        state.GetPartyBackpackView().AddEquipmentInstance(MakeInstance(StrayInstanceId, OldHelmId, 3));
        state.GetPartyBackpackView().AddEquipmentInstance(MakeInstance(StrayInstanceId, OldHelmId, 4));
        BattleEventBatch batch = runtime.IssueCommand(replace);
        IReadOnlyDictionary<string, object> report = FindReport(batch.report_entries);
        _test.Eq(DictString(report, "error_code"), "equipment_instance_duplicate_owner",
            "Unrelated duplicate backpack ownership reaches the global owner invariant.");
        _test.Eq(hero.GetCurrentAp(), 4, "Global ownership rejection does not spend AP.");
        _test.Eq(hero.GetEquipmentView().GetEquippedInstanceId("head").ToString(), OldHelmInstanceId.ToString(),
            "Global ownership rejection leaves the equipped owner untouched.");
        AssertBackpackIds(state, NewHelmInstanceId, StrayInstanceId, StrayInstanceId);
    }

    private void AssertStaleItemClaimRejectsWithoutMutation(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState hero
    )
    {
        BattleCommand stale = BuildEquipCommand(hero.unit_id, OldHelmId);
        stale.equipment_instance_id = NewHelmInstanceId;
        BattleEventBatch batch = runtime.IssueCommand(stale);
        IReadOnlyDictionary<string, object> report = FindReport(batch.report_entries);
        _test.Eq(DictString(report, "error_code"), "equipment_instance_item_mismatch",
            "A command cannot relabel a live backpack instance as a different item.");
        _test.Eq(hero.GetCurrentAp(), 4, "Stale item claim does not spend AP.");
        _test.Eq(hero.GetEquipmentView().GetEquippedInstanceId("head").ToString(), OldHelmInstanceId.ToString(),
            "Stale item claim retains the currently equipped instance.");
        AssertBackpackIds(state, NewHelmInstanceId);
    }

    private void AssertReplacementTransfersWholeInstances(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState hero,
        BattleCommand replace
    )
    {
        BattlePreview preview = runtime.PreviewCommand(replace);
        _test.True(preview.allowed, "The repaired ownership graph allows the same replacement preview.");
        _test.Eq(hero.GetCurrentAp(), 4, "Preview remains detached from AP state.");
        AssertBackpackIds(state, NewHelmInstanceId);

        BattleEventBatch batch = runtime.IssueCommand(replace);
        IReadOnlyDictionary<string, object> report = FindReport(batch.report_entries);
        _test.True(DictBool(report, "ok"), "Coherent ownership commits the replacement command.");
        _test.Eq(DictString(report, "instance_id"), NewHelmInstanceId.ToString(),
            "Success report identifies the exact acquired instance.");
        _test.Eq(hero.GetCurrentAp(), 2, "Successful replacement pays the standard two AP exactly once.");
        _test.Eq(hero.GetEquipmentView().GetEquippedInstanceId("head").ToString(), NewHelmInstanceId.ToString(),
            "The requested instance becomes the equipped head item.");
        EquipmentInstanceState equipped = hero.GetEquipmentView().GetEquippedInstance("head");
        _test.Eq(equipped?.current_durability ?? -1, 29,
            "Replacement keeps the incoming instance durability rather than reminting it.");
        AssertBackpackIds(state, OldHelmInstanceId);
        EquipmentInstanceState returned = FindBackpackInstance(state.GetPartyBackpackView(), OldHelmInstanceId);
        _test.Eq(returned?.current_durability ?? -1, 17,
            "The displaced instance returns to the backpack with its own durability intact.");
    }

    private static BattleRuntimeModule BuildRuntime(out CharacterManagementModule gateway)
    {
        var party = new PartyState();
        var member = new PartyMemberState
        {
            member_id = "ownership_hero",
            display_name = "Ownership Hero",
            progression = new UnitProgress
            {
                unit_id = "ownership_hero",
                display_name = "Ownership Hero",
                unit_base_attributes = new UnitBaseAttributes(),
            },
        };
        member.progression.unit_base_attributes.custom_stats["storage_space"] = 6;
        party.SetMemberState(member);
        party.active_member_ids = new GStringNameArray { member.member_id };
        party.leader_member_id = member.member_id;
        party.main_character_member_id = member.member_id;
        var itemDefs = new Dictionary<StringName, ItemDefinition>
        {
            [OldHelmId] = BuildHelm(OldHelmId, "Old ownership helm"),
            [NewHelmId] = BuildHelm(NewHelmId, "New ownership helm"),
        };
        gateway = new CharacterManagementModule();
        gateway.setup(party, item_defs: itemDefs);
        var runtime = new BattleRuntimeModule();
        runtime.setup(gateway, item_defs: itemDefs);
        return runtime;
    }

    private static ItemDefinition BuildHelm(StringName id, string name) => new(
        id, name, "", "", false, 0, 0, 0, true, 1,
        ItemDefinition.ToStringName(ItemCategoryKind.Equipment),
        Array.Empty<StringName>(), Array.Empty<StringName>(), Array.Empty<StringName>(),
        Array.Empty<StringName>(), Array.Empty<TraitRollGroupDefinition>(), new[] { "head" },
        Array.Empty<AttributeModifierDefinition>(), "", Array.Empty<string>(), null,
        ItemDefinition.ToStringName(ItemEquipmentTypeKind.Armor), null, -1);

    private static BattleState BuildState()
    {
        var state = new BattleState
        {
            battle_id = "equipment_instance_ownership_scenario",
            phase = "unit_acting",
            map_size = new Vector2I(3, 1),
            timeline = new BattleTimelineState(),
        };
        for (int x = 0; x < state.map_size.X; x++)
        {
            var cell = new BattleCellState { coord = new Vector2I(x, 0), base_terrain = "land", base_height = 4 };
            cell.RecalculateRuntimeValues();
            state.SetCell(cell.coord, cell);
        }
        state.RebuildCellColumns();
        return state;
    }

    private static BattleUnitState BuildUnit(StringName id, Vector2I coord, int ap)
    {
        var unit = new BattleUnitState { unit_id = id, display_name = id.ToString(), faction_id = "player" }
            .WithCombatResourcesForTest(
                hp: 20,
                ap: ap,
                movePoints: BattleUnitState.DefaultMovePointsPerTurn,
                isAlive: true
            );
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 20);
        unit.SetAnchorCoord(coord);
        return unit;
    }

    private void InstallUnits(BattleRuntimeModule runtime, BattleState state, BattleUnitState hero, BattleUnitState enemy)
    {
        state.SetUnit(hero);
        state.ally_unit_ids.Add(hero.unit_id);
        state.SetUnit(enemy);
        state.enemy_unit_ids.Add(enemy.unit_id);
        state.active_unit_id = hero.unit_id;
        _test.True(runtime._grid_service.PlaceUnit(state, hero, hero.GetAnchorCoord(), true), "Hero enters the scenario grid.");
        _test.True(runtime._grid_service.PlaceUnit(state, enemy, enemy.GetAnchorCoord(), true), "Enemy enters the scenario grid.");
    }

    private static BattleCommand BuildEquipCommand(StringName unitId, StringName itemId) => new()
    {
        command_type = BattleTypedNames.ToStringName(BattleCommandKind.ChangeEquipment),
        unit_id = unitId,
        target_unit_id = unitId,
        equipment_operation = BattleTypedNames.ToStringName(BattleEquipmentOperationKind.Equip),
        equipment_slot_id = "head",
        equipment_item_id = itemId,
        equipment_instance_id = NewHelmInstanceId,
        equipment_instance = MakeInstance(NewHelmInstanceId, NewHelmId, 29),
    };

    private static EquipmentInstanceState MakeInstance(StringName instanceId, StringName itemId, int durability) => new()
    {
        instance_id = instanceId,
        item_id = itemId,
        current_durability = durability,
    };

    private static IReadOnlyDictionary<string, object> FindReport(IEnumerable<IReadOnlyDictionary<string, object>> entries)
    {
        foreach (IReadOnlyDictionary<string, object> entry in entries ?? Array.Empty<IReadOnlyDictionary<string, object>>())
            if (DictString(entry, "type") == "change_equipment") return entry;
        return new Dictionary<string, object>();
    }

    private void AssertBackpackIds(BattleState state, params StringName[] expected)
    {
        var actual = new List<string>();
        foreach (EquipmentInstanceState instance in state.GetPartyBackpackView().GetNonEmptyEquipmentInstancesTyped())
            actual.Add(instance.instance_id.ToString());
        actual.Sort(StringComparer.Ordinal);
        var wanted = new List<string>();
        foreach (StringName instanceId in expected) wanted.Add(instanceId.ToString());
        wanted.Sort(StringComparer.Ordinal);
        _test.Eq(string.Join(",", actual), string.Join(",", wanted), "Battle-local backpack instance ownership remains exact.");
    }

    private static EquipmentInstanceState FindBackpackInstance(WarehouseState backpack, StringName id)
    {
        foreach (EquipmentInstanceState instance in backpack.GetNonEmptyEquipmentInstancesTyped())
            if (instance.instance_id == id) return instance;
        return null;
    }

    private static string DictString(IReadOnlyDictionary<string, object> values, string key) =>
        values != null && values.TryGetValue(key, out object value) ? value?.ToString() ?? "" : "";

    private static bool DictBool(IReadOnlyDictionary<string, object> values, string key) =>
        values != null && values.TryGetValue(key, out object value) && value is bool flag && flag;
}
