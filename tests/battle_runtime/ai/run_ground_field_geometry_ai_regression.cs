using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_ground_field_geometry_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { CheckIndependentGeometry(); }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Ground field geometry AI regression"));
    }
    private void CheckIndependentGeometry()
    {
        var skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_rime_burst");
        var source = BattleUnitTestBuilder.Create("caster").At(new Vector2I(6,2))
            .WithVitals(100,100).WithResources(ap: 2, mp: 100).Build();
        source.AddKnownActiveSkill(skill.SkillId);
        source.SetKnownSkillLevelTyped(skill.SkillId, 7);
        source.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        var owner = BattleUnitTestBuilder.Create("sphere_owner").InFaction("enemy").At(new Vector2I(2,2))
            .WithVitals(100,100).WithResources(ap: 2, mp: 100).Build();
        using var fixture = BattleTestFixture.CreateFlatBattle("ground_geometry", new Vector2I(8,5),
            new[] { source }, new[] { owner });
        fixture.Runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill },
            barrier_profile_definitions: BarrierDefinitionTestContent.LoadValidated());
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.active_unit_id = source.unit_id;
        var sphereSkill = TestSkillDefinitionProjection.BuildSkill("mage_prismatic_sphere", "sphere",
            tags: new[] { new StringName("mage"), new StringName("magic") });
        var sphereEffect = TestSkillDefinitionProjection.BuildEffect("layered_barrier", durationTu: 120,
            saveDc: 15, saveDcMode: "static", saveAbility: "willpower", saveTag: "magic",
            payload: new LayeredBarrierEffectPayloadDefinition(areaPattern: "diamond", profileId: "prismatic_sphere",
                radiusCells: 2, saveDc: 0));
        using var batch = new BattleEventBatch();
        fixture.Runtime._layered_barrier_service.ApplyLayeredBarrierEffectResult(owner, owner, sphereSkill, sphereEffect, batch);
        foreach (StringName id in fixture.State.LayeredBarrierStore.SortedKeys())
        {
            fixture.State.LayeredBarrierStore.TryGet(id, out BattleBarrierInstanceState barrier);
            var layers = barrier.GetLayersTyped();
            foreach (var layer in layers) layer.Broken = layer.LayerId != new StringName("yellow");
            barrier.SetLayers(layers);
            fixture.State.LayeredBarrierStore.Put(id, barrier);
        }
        var command = new BattleCommand { command_type = BattleTypedNames.ToStringName(BattleCommandKind.Skill),
            unit_id = source.unit_id, skill_id = skill.SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId), target_coord = new Vector2I(5,2) };
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "outside-center frost command remains legal across gas-only barrier");
        _test.True(preview.HasGroundTerrainEffectCoords, "canonical preview explicitly freezes terrain geometry");
        _test.True(preview.TargetCoordsTyped.Contains(new Vector2I(4,2)), "spell damage remains visible inside yellow barrier");
        _test.False(preview.GroundTerrainEffectCoords.Contains(new Vector2I(4,2)), "gas terrain is clipped independently of spell damage");
        _test.True(preview.GroundTerrainEffectCoords.Count > 0, "outside gas cells survive clipping");
        var context = new BattleAiContext { state = fixture.State, unit_state = source,
            grid_service = fixture.Runtime._grid_service };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
        using var scorer = new BattleAiScoreService();
        scorer.Setup(fixture.Runtime._damage_resolver);
        var effects = skill.CombatProfile.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(7)).ToArray();
        var input = scorer.BuildSkillScoreInput(context, skill, command, preview, effects);
        _test.True(input.has_ground_terrain_effect_coords, "AI retains explicit terrain presence");
        _test.True(input.ground_terrain_effect_coords.SequenceEqual(preview.GroundTerrainEffectCoords), "AI consumes canonical gas geometry");
        var clone = BattleAiDecisionResult.CloneScoreInput(input);
        input.ground_terrain_effect_coords.Clear();
        _test.True(clone.ground_terrain_effect_coords.Count > 0, "detached decision owns independent terrain cells");
        _test.True(clone.has_ground_terrain_effect_coords, "detached decision retains terrain presence");
        preview.SetGroundTerrainEffectCoords(Array.Empty<Vector2I>());
        var empty = scorer.BuildSkillScoreInput(context, skill, command, preview, effects);
        _test.True(empty.has_ground_terrain_effect_coords && empty.ground_terrain_effect_coords.Count == 0,
            "explicitly empty terrain survives score projection despite nonempty visible cells");
        _test.Eq(scorer.EstimateMarginalTerrainFieldScore(context, empty, effects), 0,
            "fully clipped terrain gives no field value and cannot reuse damage cells");
        empty.has_ground_terrain_effect_coords = false;
        _test.Eq(scorer.EstimateMarginalTerrainFieldScore(context, empty, effects), 0,
            "missing formal terrain facts cannot fabricate a candidate field");
    }
}
