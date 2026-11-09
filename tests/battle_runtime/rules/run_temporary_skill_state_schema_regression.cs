using System;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_temporary_skill_state_schema_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var unit = new BattleUnitState { unit_id = "scholar", display_name = "Scholar", faction_id = "player", control_mode = "manual" }
                .WithCombatResourcesForTest(hp: 100, mp: 20, stamina: 20, ap: 2, isAlive: true);
            unit.attribute_snapshot.SetValue("hp_max", 100);
            unit.TemporarySkills.Observe("mage_blur", 3, 20, 4);
            var copy = unit.TemporarySkills.Add(new BattleTemporarySkillGrant
            {
                SkillId = "mage_blur", SkillLevel = 3, RemainingUses = 1, ExpiresAtTu = 300,
                Kind = EquipmentTemporarySkillActionKind.Copy, SourceBindingId = "binding.ring",
                SourceEquipmentInstanceId = "ring.instance", SourceEffectiveInstanceKey = "ring.source",
            });
            using var lease = unit.ToDictionaryLease(LifetimeDomain.Request, "temporary-skill-schema");
            var restored = BattleUnitState.FromDictionary(lease.Value);
            _test.True(restored != null, "Strict canonical payload round trips.");
            if (restored != null)
            {
                _test.Eq(restored.TemporarySkills.Observations.Count, 1, "Observed skill survives strict round trip.");
                _test.Eq(restored.TemporarySkills.Grants.Count, 1, "Only one signed page is carried.");
                restored.TemporarySkills.Consume(copy.GrantId);
                _test.Eq(unit.TemporarySkills.FindGrant(copy.GrantId).RemainingUses, 1, "Decoded state is isolated.");
                var next = restored.TemporarySkills.Add(new BattleTemporarySkillGrant { SkillId = "other", Kind = EquipmentTemporarySkillActionKind.Copy });
                _test.Eq(next.GrantId.ToString(), "temporary_grant_2", "Counter survives strict round trip without reuse.");
            }
            var detached = unit.DuplicateForPreview();
            detached.TemporarySkills.Consume(copy.GrantId);
            _test.Eq(unit.TemporarySkills.FindGrant(copy.GrantId).RemainingUses, 1, "Detached clone cannot mutate the live grant.");
            _test.True(detached.BuildPlainSnapshotDetached().ContainsKey("temporary_skills"), "Detached projection contains temporary state.");

            Reject(lease.Value, map => map.Remove("next_grant_id"), "missing counter");
            Reject(lease.Value, map => map["unexpected"] = 1, "unknown state key");
            Reject(lease.Value, map => map["next_grant_id"] = 0, "counter below issued ID");
            Reject(lease.Value, map => { var grants = map["grants"].AsGodotArray(); grants[0].AsGodotDictionary()["kind"] = "Review"; }, "unsupported grant kind");
            Reject(lease.Value, map => { var grants = map["grants"].AsGodotArray(); grants[0].AsGodotDictionary()["remaining_uses"] = 0; }, "exhausted grant");
            Reject(lease.Value, map => { var grants = map["grants"].AsGodotArray(); grants[0].AsGodotDictionary()["remaining_uses"] = 2; }, "multiple uses in one page");
            Reject(lease.Value, map => { var grants = map["grants"].AsGodotArray(); grants[0].AsGodotDictionary()["grant_id"] = "temporary_grant_01"; }, "noncanonical grant ID");
            Reject(lease.Value, map => { var grants = map["grants"].AsGodotArray(); grants.Add(grants[0]); }, "more than one page");
            Reject(lease.Value, map => { var notes = map["observations"].AsGodotArray(); for (int i = 0; i < 4; i++) notes.Add(notes[0]); }, "more than four observations");
            Reject(lease.Value, map => { var notes = map["observations"].AsGodotArray(); notes[0].AsGodotDictionary()["level"] = -1; }, "negative level");
            Reject(lease.Value, map => { var notes = map["observations"].AsGodotArray(); notes.Add(notes[0]); }, "duplicate observation");
            Reject(lease.Value, map => { var notes = map["observations"].AsGodotArray(); notes[0].AsGodotDictionary()["extra"] = 1; }, "unknown observation field");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Temporary skill strict codec regression"));
    }

    private void Reject(GDictionary original, Action<GDictionary> mutate, string description)
    {
        using var payload = original.Duplicate(true);
        mutate(payload["temporary_skills"].AsGodotDictionary());
        _test.True(BattleUnitState.FromDictionary(payload) == null, "Reject " + description);
    }
}
