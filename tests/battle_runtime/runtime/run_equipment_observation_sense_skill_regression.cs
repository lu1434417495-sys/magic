using System;
using System.Linq;
using Godot;

public partial class run_equipment_observation_sense_skill_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        BattleRuntimeModule runtime = null;
        BattleState state = null;
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var binding = snapshot.EquipmentAbilityBindings.Values.Single(value => value.GetProfiles<EquipmentStealthProfileDefinition>().Any(profile =>
                profile.SkillId == "equipment_blood_moon_flute_track"));
            EquipmentStealthProfileDefinition profile = binding.GetProfiles<EquipmentStealthProfileDefinition>().Single(value => value.SkillId == "equipment_blood_moon_flute_track");
            _test.Eq(profile.Operation, EquipmentStealthOperationKind.SeeInvisible, "Production profile carries typed see-invisible operation.");
            _test.Eq(profile.DurationTu, 120, "Production tracking duration is 120 TU.");
            _test.Eq(profile.Radius, 4, "Production tracking radius is four cells.");
            var actor = BattleTestFixture.BuildUnit("flutist", "player", new(1, 1), currentAp: 4, currentHp: 100);
            var target = BattleTestFixture.BuildUnit("invisible_target", "enemy", new(5, 1), currentHp: 100);
            var ally = BattleTestFixture.BuildUnit("teammate", "player", new(1, 2), currentHp: 100);
            actor.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = "flute:source", SourceEquipmentInstanceId = "flute:instance",
                EquipmentDefId = "acc_blood_moon_hunter_trinket", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new() { binding.BindingId },
            } }, null);
            state = BattleTestFixture.BuildFlatState("observation_skill", new(10, 5));
            BattleTestFixture.InstallUnits(state, new[] { actor, ally }, new[] { target });
            state.active_unit_id = actor.unit_id;
            target.ConcealmentState.Invisible = new() { SourceKey = "invisibility", ExpiresAtTu = 500 };
            runtime = new BattleRuntimeModule();
            runtime.setup(skill_definitions: snapshot.Skills, item_defs: snapshot.Items, trait_defs: snapshot.Traits,
                equipment_ability_bindings: snapshot.EquipmentAbilityBindings);
            runtime.SetupStateForTests(state);
            using var grid = new BattleGridService();
            using var batch = new BattleEventBatch();
            _test.False(BattleObservationRules.CanSeeInvisibleWithObservationSense(state, grid, actor, target), "Tracking is absent before skill dispatch.");
            _test.True(runtime.ApplyEquipmentStealthSkill(actor,
                new BattleCommand { unit_id = actor.unit_id, skill_id = profile.SkillId, CommandKind = BattleCommandKind.Skill }, batch),
                "Production stealth profile dispatch grants canonical observation sense.");
            _test.True(BattleObservationRules.CanSeeInvisibleWithObservationSense(state, grid, actor, target), "The wearer sees an invisible target at radius four.");
            _test.False(BattleObservationRules.CanSeeInvisibleWithObservationSense(state, grid, ally, target), "The personal capability is not granted to allies.");
            target.SetAnchorCoord(new(6, 1));
            _test.False(BattleObservationRules.CanSeeInvisibleWithObservationSense(state, grid, actor, target), "Radius five is outside the authored sense.");
            target.SetAnchorCoord(new(5, 1));
            target.ConcealmentState.SmokeFields.Add(new() { SourceKey = "smoke", ExpiresAtTu = 500, Cells = new() { target.GetAnchorCoord() } });
            _test.False(BattleObservationRules.CanSeeInvisibleWithObservationSense(state, grid, actor, target), "Tracking keeps the canonical unobscured LOS requirement.");
            target.ConcealmentState.SmokeFields.Clear();
            _test.False(actor.ConcealmentState.ObservationSenses[0].IgnoreMagicalDarkness, "Tracking grants only its authored capability.");
            if (profile.BlockWhileEffectActive)
                _test.True(BattleEquipmentStealthRules.GetBlockReason(state, grid, actor, profile.SkillId) != "", "Configured active-effect guard blocks reactivation.");
            state.timeline.current_tu = 120;
            runtime.Concealment.AdvanceTime();
            _test.False(BattleObservationRules.CanSeeInvisibleWithObservationSense(state, grid, actor, target), "Tracking expires at exactly 120 TU.");
            state.timeline.current_tu = 130;
            runtime.ApplyEquipmentStealthSkill(actor,
                new BattleCommand { unit_id = actor.unit_id, skill_id = profile.SkillId, CommandKind = BattleCommandKind.Skill }, batch);
            actor.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
            runtime.ReconcileEquipmentTemporalState();
            _test.Eq(actor.ConcealmentState.ObservationSenses.Count, 0, "Removing the equipment source removes its active tracking sense.");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally
        {
            BattleTestFixture.DisposeBattleFixture(runtime, state);
            RequestTestExit(_test.Finish("Equipment observation-sense skill regression"));
        }
    }
}
