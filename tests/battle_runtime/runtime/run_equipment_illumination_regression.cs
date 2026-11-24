using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_illumination_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { TestContent(); TestLight(); }
        catch (Exception error) { _test.Fail($"Equipment illumination crashed: {error}"); }
        RequestTestExit(_test.Finish("Equipment illumination regression"));
    }

    private void TestContent()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        var context = new EquipmentAbilityContentValidationContext
        {
            KnownTraitIds = new HashSet<StringName> { "trait.light" },
            KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
            KnownStatusIds = new HashSet<StringName>(),
        };
        EquipmentAbilityContentPackImportModel Pack(int radius, bool lineOfSight = true) => new()
        {
            pack_id = "pack.light", schema_version = 1,
            bindings = new[] { new EquipmentAbilityBindingImportModel
            {
                binding_id = "binding.light", trait_id = "trait.light", override_mode = "add",
                allowed_source_kinds = new[] { "equipment_fixed" },
                illumination_auras = new[] { new EquipmentIlluminationAuraImportModel
                { aura_id = "light", radius = radius, require_line_of_sight = lineOfSight, suppress_magical_darkness = true } },
            } },
        };
        string json = EquipmentAbilityImportCanonicalJson.WriteDocument("light-test", new[] { Pack(3) });
        var result = registry.RebuildFromJson("memory://light", new SourceReader(json), context);
        _test.True(result.Success, $"Strict light JSON publishes: {string.Join(" | ", result.Errors)}");
        if (result.Success)
        {
            var aura = registry.GetBindingDefinitionsTyped()["binding.light"].GetProfiles<EquipmentIlluminationAuraDefinition>()[0];
            _test.Eq(aura.Radius, 3, "Radius survives immutable projection.");
            _test.True(aura.SuppressMagicalDarkness, "Suppression survives immutable projection.");
        }
        _test.False(registry.Rebuild(new[] { Pack(0) }, context).Success, "Zero radius rejected.");
        _test.False(registry.Rebuild(new[] { Pack(3, false) }, context).Success, "Unclipped light rejected.");
    }

    private void TestLight()
    {
        using var grid = new BattleGridService();
        var state = new BattleState { map_size = new(10, 5), timeline = new() { current_tu = 0 } };
        state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" }));
        for (int y = 0; y < 5; y++) for (int x = 0; x < 10; x++)
        {
            var cell = new BattleCellState { coord = new(x, y) };
            cell.SetBaseTerrain("land"); state.SetCell(cell.coord, cell);
        }
        var source = Unit("light", new(1, 2));
        var observer = Unit("observer", new(8, 2));
        state.SetUnit(source); state.SetUnit(observer);
        var ordinary = Binding("ordinary", 3, false);
        var sacred = Binding("sacred", 3, true) with { ActivationStatusId = "test_domain" };
        var index = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        { [ordinary.BindingId] = ordinary, [sacred.BindingId] = sacred };
        BattleEquipmentIlluminationRules.ProjectBindings(source, index);
        InstallSource(source, ordinary.BindingId);
        Vector2I target = new(4, 2);
        BattleIlluminationKind Light(Vector2I cell) => BattleObservationRules.GetIllumination(state, grid, cell);
        _test.Eq(Light(target), BattleIlluminationKind.Bright, "Equipment illuminates radius boundary.");
        _test.Eq(Light(new(5, 2)), BattleIlluminationKind.Dim, "Outside radius remains dim.");
        _test.False(BattleLocalIlluminationRules.IsCellMoonlit(state, grid, target), "Ordinary light never grants moonlight.");
        _test.Eq(BattleLocalIlluminationRules.ResolveCellLight(state, grid, target).Kind,
            BattleLocalIlluminationKind.EquipmentLight, "Render projection distinguishes equipment light.");
        source.ConcealmentState.DarknessFields.Add(new()
        { SourceKey = "darkness", ExpiresAtTu = 500, Cells = new() { target, new(5, 2) } });
        _test.Eq(Light(target), BattleIlluminationKind.Dark, "Ordinary light cannot override magical darkness.");
        source.SetStatusEffect(new() { status_id = "test_domain", duration = 300, stacks = 1 });
        _test.Eq(Light(target), BattleIlluminationKind.Dark, "Forged status without equipment provenance cannot suppress darkness.");
        var domain = source.GetStatusEffect("test_domain");
        domain.source_provenance_unit_id = source.unit_id;
        domain.source_provenance_binding_id = ordinary.BindingId;
        domain.source_provenance_effective_key = "light-source";
        domain.source_provenance_source_kind = "player_persistent_equipment";
        source.EquipmentTemporalState.BoundStatuses["domain"] = new(ordinary.BindingId, "test_domain", "", "light-source",
            EquipmentAbilitySourceKind.PlayerPersistentEquipment, 300);
        _test.Eq(Light(target), BattleIlluminationKind.Bright, "Active sacred coverage suppresses magical darkness.");
        _test.Eq(Light(new(5, 2)), BattleIlluminationKind.Dark, "Darkness outside coverage remains active.");
        _test.Eq(source.ConcealmentState.DarknessFields.Count, 1, "Suppression does not delete the darkness field.");
        state.GetCell(new(2, 2)).SetPassable(false);
        _test.Eq(Light(target), BattleIlluminationKind.Dark, "Walls clip suppression and illumination.");
        state.GetCell(new(2, 2)).SetPassable(true);
        state.GetCell(target).SetBaseHeight(1);
        _test.Eq(Light(target), BattleIlluminationKind.Dark, "Different layers are not illuminated.");
        state.GetCell(target).SetBaseHeight(0);
        var detached = BattleDetachedPreviewState.Create(state);
        _test.Eq(BattleObservationRules.GetIllumination(detached.State, grid, target), Light(target),
            "Full detached state preserves typed light sources.");

        source.faction_id = "enemy";
        source.ConcealmentState.Invisible = new() { SourceKey = "veil", ExpiresAtTu = 500 };
        var observed = BattleObservationRules.CreateObservedPreviewState(state, grid, observer);
        _test.True(observed.GetUnit(source.unit_id) == null, "Unknown light emitter remains absent from observed roster.");
        _test.Eq(BattleObservationRules.GetIllumination(observed.State, grid, target), Light(target),
            "Anonymous observed cell coverage survives hidden emitter masking.");
        _test.False(BattleObservationRules.CanTarget(state, grid, observer, source), "Light does not reveal invisible identity.");
        observed.State.timeline.current_tu = 300;
        _test.Eq(BattleObservationRules.GetIllumination(observed.State, grid, target), BattleIlluminationKind.Dark,
            "Anonymous detached suppression preserves the exact expiry without hidden emitter identity.");

        source.SetAnchorCoord(new(8, 2));
        _test.Eq(Light(target), BattleIlluminationKind.Dark, "Teleport leaves no stale suppression at original cells.");
        source.SetAnchorCoord(new(1, 2));
        state.timeline.current_tu = 300;
        _test.Eq(Light(target), BattleIlluminationKind.Dark, "Absolute bound expiry disables still-present status at the exact TU.");
        state.timeline.current_tu = 0;
        source.ClearEquipmentAbilityProjectionTyped();
        _test.Eq(Light(target), BattleIlluminationKind.Dark, "Old bound status cannot survive removal of its exact equipment source.");
        InstallSource(source, ordinary.BindingId);
        source.GetStatusEffect("test_domain").duration = 0;
        _test.Eq(Light(target), BattleIlluminationKind.Dark, "Expired status disables suppression before removal.");
        source.EraseStatusEffect("test_domain");
        source.ConcealmentState.DarknessFields.Clear();
        source.ClearEquipmentAbilityProjectionTyped();
        _test.Eq(Light(target), BattleIlluminationKind.Dim, "Removed equipment source cannot illuminate from cached binding.");

        InstallSource(source, ordinary.BindingId);
        var second = Unit("second", new(5, 2)); state.SetUnit(second);
        BattleEquipmentIlluminationRules.ProjectBindings(second, index); InstallSource(second, ordinary.BindingId);
        state.RemoveUnit(source.unit_id);
        _test.Eq(Light(target), BattleIlluminationKind.Bright, "Union coverage survives removal of one overlapping source.");
        var boardBuilder = new BattleBoardSnapshotBuilder();
        var board = boardBuilder.Build(state);
        second.WithCombatResourcesForTest(isAlive: false);
        _test.Eq(Light(target), BattleIlluminationKind.Dim, "Dead emitter immediately stops illuminating.");
        board = board.ApplyUnitUpdate(boardBuilder.BuildUnitUpdate(state, new[] { second.unit_id }));
        _test.Eq(board.GetCell(target).LocalIllumination.Kind, BattleLocalIlluminationKind.None,
            "Units-only presentation update clears dead equipment light from the cell projection.");
    }

    private static EquipmentAbilityBindingDefinition Binding(string id, int radius, bool suppress) => new()
    {
        BindingId = id, Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { new EquipmentIlluminationAuraDefinition
        { AuraId = "light", Radius = radius, RequireLineOfSight = true, SuppressMagicalDarkness = suppress } }),
    };
    private static BattleUnitState Unit(string id, Vector2I coord)
    {
        var unit = new BattleUnitState { unit_id = id, display_name = id, faction_id = "player" }
            .WithCombatResourcesForTest(isAlive: true);
        unit.SetAnchorCoord(coord); return unit;
    }
    private static void InstallSource(BattleUnitState unit, StringName binding) => unit.ReplaceEquipmentAbilityProjectionTyped(
        new[] { new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = "light-source", EquipmentDefId = "light-item", SourceEquipmentInstanceId = "light-instance",
            SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment, AbilityIds = new() { binding },
        } }, Array.Empty<BattleTemporalProgressModifierState>());
    private sealed class SourceReader(string json) : IContentJsonSourceReader
    {
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) => new[] { new ContentJsonSourceText("light.json", json) };
    }
}
