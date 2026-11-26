using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_status_replay_integrity_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestPeriodicDamageKeepsItsSourceAndSchedule();
            TestClaimedHealingKeepsItsActivation();
            TestHealingSuppressionKeepsIndependentWindows();
            TestSelectiveMitigationAndCommandLocksRoundTrip();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected status replay failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Status replay integrity regression"));
        }
    }

    private void TestPeriodicDamageKeepsItsSourceAndSchedule()
    {
        BattleStatusEffectState periodic = new() { status_id = "poisoned" };
        var source = BattleStatusSourceIdentity.Skill("caster", "poison_spell");
        periodic.SetSourceContributionTyped(new BattleStatusSourceContributionState
        {
            Identity = source,
            Power = 3,
            Stacks = 2,
            DurationTu = 40,
            TickIntervalTu = 10,
            NextTickAtTu = 15,
            TimelineDamageDiceCount = 2,
            TimelineDamageDiceSides = 6,
            TimelineDamageFlatBonus = 3,
            DamageTag = "poison",
            DispellableHarmful = true,
        });
        periodic.RebuildSourceContributionAggregateTyped();

        using var lease = periodic.ToDictionaryLease();
        BattleStatusEffectState restored = BattleStatusEffectState.FromDictionary(lease.Value);
        BattleStatusSourceContributionState restoredSource = restored?.GetSourceContributionTyped(source);
        _test.Eq(restoredSource?.Stacks, 2, "Resume must retain the original caster's stack count.");
        _test.Eq(restoredSource?.NextTickAtTu, 15, "Resume must retain the next scheduled tick.");
        _test.Eq(restoredSource?.TimelineDamageDiceCount, 2, "Resume must retain the source's damage dice.");
        _test.Eq(restoredSource?.TimelineDamageDiceSides, 6, "Resume must retain the source's dice size.");
        _test.Eq(restoredSource?.TimelineDamageFlatBonus, 3, "Resume must retain the source's damage bonus.");
        _test.True(restoredSource?.DispellableHarmful == true, "The restored source must remain eligible for harmful dispel.");

        AssertRejectedEdits(periodic, "status aggregate disagrees with its source",
            ("source_unit_id", "other_caster"), ("power", 4), ("stacks", 3), ("duration", 41),
            ("tick_interval_tu", 12), ("next_tick_at_tu", 16),
            ("timeline_damage_dice_count", 3), ("timeline_damage_dice_sides", 8),
            ("timeline_damage_flat_bonus", 4));
        AssertRejectedEdits(periodic, "invalid periodic damage configuration",
            ("timeline_damage_dice_count", null), ("timeline_damage_dice_count", "2"),
            ("timeline_damage_dice_count", 0), ("timeline_damage_dice_sides", 6.0),
            ("timeline_damage_dice_sides", 0), ("timeline_damage_flat_bonus", "3"),
            ("timeline_damage_flat_bonus", 0), ("source_contributions", "caster"),
            ("source_contributions", new List<Dictionary<string, object>>()));

        var valid = periodic.BuildSnapshotPlain();
        var contributions = (List<Dictionary<string, object>>)valid["source_contributions"];
        foreach (var (field, value) in new (string Field, object Value)[]
        {
            ("source_kind", "unknown_source"), ("source_unit_id", ""),
            ("source_definition_id", ""), ("power", -1), ("stacks", 0),
            ("duration_tu", -2), ("tick_interval_tu", -1), ("next_tick_at_tu", -1),
            ("timeline_damage_dice_count", -1), ("timeline_damage_dice_sides", -1),
            ("timeline_damage_flat_bonus", -1), ("spell_damage_percent_bonus", -1),
            ("skill_progression_eligibility", int.MaxValue), ("skill_progression_remaining_tu", -2),
            ("spell_ignore_half_resistance", 1), ("dispellable_harmful", 1), ("dispellable_beneficial", 0),
        })
        {
            var altered = new Dictionary<string, object>(contributions[0]) { [field] = value };
            var payload = new Dictionary<string, object>(valid)
            {
                ["source_contributions"] = new List<Dictionary<string, object>> { altered },
            };
            AssertRejected(payload, $"source contribution with invalid {field}");
        }
    }

    private void TestClaimedHealingKeepsItsActivation()
    {
        BattleStatusEffectState status = new()
        {
            status_id = "recovery",
            source_unit_id = "healer",
            completion_activation_key = "battle|ability|unit|1",
            completion_due_tu = 60,
            completion_claimed = true,
            completion_heal_dice_count = 2,
            completion_heal_dice_sides = 8,
            completion_heal_flat_bonus = 3,
        };

        using var lease = status.ToDictionaryLease();
        BattleStatusEffectState restored = BattleStatusEffectState.FromDictionary(lease.Value);
        _test.True(restored?.completion_claimed == true, "A claimed activation must not be armed again during resume.");
        _test.Eq(restored?.completion_activation_key, status.completion_activation_key, "Resume keeps the activation identity.");
        _test.Eq(restored?.completion_due_tu, 60, "Resume keeps the absolute completion time.");
        _test.Eq(restored?.completion_heal_flat_bonus, 3, "Resume keeps the completion heal bonus.");

        AssertRejectedEdits(status, "invalid completion healing transaction",
            ("completion_activation_key", null), ("completion_activation_key", " "),
            ("completion_activation_key", 1), ("completion_due_tu", "60"), ("completion_due_tu", -1),
            ("completion_claimed", false), ("completion_claimed", 1),
            ("completion_heal_dice_count", null), ("completion_heal_dice_count", 2.0),
            ("completion_heal_dice_count", 0), ("completion_heal_dice_sides", 8.0),
            ("completion_heal_dice_sides", 0), ("completion_heal_flat_bonus", "3"),
            ("completion_heal_flat_bonus", 0));
        AssertRejectedEdits(new BattleStatusEffectState { status_id = "recovery" },
            "partial completion healing transaction", ("completion_heal_flat_bonus", 3),
            ("completion_activation_key", "battle|ability|unit|1"));
    }

    private void TestSelectiveMitigationAndCommandLocksRoundTrip()
    {
        var status = new BattleStatusEffectState
        {
            status_id = "guarded",
            lock_guard = true,
            lock_counterattack = true,
            lock_dodge_bonus = true,
            lock_crit = true,
            incoming_attack_roll_disadvantage = true,
            CommandLockCategory = BattleCommandCategory.Spell,
            counts_as_debuff_override = true,
            counts_as_debuff = false,
            main_skill_lock_other_debuff_count = 2,
            MitigationBypassWeaponMaterial = WeaponMaterialKind.Silver,
            damage_category = "physical",
            mitigation_tier = "half",
        };
        using var lease = status.ToDictionaryLease();
        BattleStatusEffectState restored = BattleStatusEffectState.FromDictionary(lease.Value);
        _test.Eq(restored?.CommandLockCategory, BattleCommandCategory.Spell, "Resume retains the specific locked command category.");
        _test.True(restored?.lock_guard == true && restored.lock_counterattack, "Resume retains guard and counterattack locks.");
        _test.True(restored?.counts_as_debuff_override == true && !restored.counts_as_debuff, "Resume retains an explicit non-debuff override.");
        _test.Eq(restored?.main_skill_lock_other_debuff_count, 2, "Resume retains the minimum debuff count that activates the lock.");
        _test.Eq(restored?.MitigationBypassWeaponMaterial, WeaponMaterialKind.Silver, "Resume retains which physical weapon material bypasses mitigation.");

        AssertRejectedEdits(status, "invalid command lock",
            ("command_lock_category", 1), ("command_lock_category", ""), ("command_lock_category", "unknown"),
            ("lock_guard", false), ("lock_guard", 1), ("lock_counterattack", false), ("lock_counterattack", 1),
            ("lock_dodge_bonus", false), ("lock_dodge_bonus", 1), ("lock_crit", false), ("lock_crit", 1),
            ("incoming_attack_roll_disadvantage", false), ("incoming_attack_roll_disadvantage", 1),
            ("main_skill_lock_other_debuff_count", 0), ("main_skill_lock_other_debuff_count", "2"));
        AssertRejectedEdits(status, "invalid debuff classification override",
            ("counts_as_debuff_override", null), ("counts_as_debuff_override", false),
            ("counts_as_debuff_override", 1), ("counts_as_debuff", null), ("counts_as_debuff", "false"));
        AssertRejectedEdits(status, "invalid mitigation bypass material",
            ("mitigation_bypass_weapon_material", 1), ("mitigation_bypass_weapon_material", ""),
            ("mitigation_bypass_weapon_material", "unknown"));

        BattleStatusEffectState invalidCategory = status.DuplicateState();
        invalidCategory.damage_category = "magical";
        AssertRejected(invalidCategory.BuildSnapshotPlain(), "material bypass on non-physical damage");
        BattleStatusEffectState invalidTier = status.DuplicateState();
        invalidTier.mitigation_tier = "vulnerable";
        AssertRejected(invalidTier.BuildSnapshotPlain(), "material bypass on a non-reducing mitigation tier");
    }

    private void TestHealingSuppressionKeepsIndependentWindows()
    {
        BattleStatusEffectState wound = new() { status_id = "wound" };
        wound.SetPeriodicHealingSuppression(new("attacker", "weapon", 50, 10, 20));
        wound.SetPeriodicHealingSuppression(new("rival", "curse", 0, 15, 25));

        using var lease = wound.ToDictionaryLease();
        var restored = BattleStatusEffectState.FromDictionary(lease.Value);
        _test.Eq(restored?.PeriodicHealingSuppressions.Count, 2, "Resume keeps both wound sources.");
        if (restored != null)
        {
            _test.True(restored.RemoveExpiredPeriodicHealingSuppressions(20), "The first wound expires at its own boundary.");
            _test.Eq(restored.PeriodicHealingSuppressions.Count, 1, "The second wound is still active after the first expires.");
            _test.Eq(restored.PeriodicHealingSuppressions[0].SourceUnitId, "rival", "Expiry removes only the wound that ended.");
        }

        var field = "periodic_healing_suppressions";
        var snapshot = wound.BuildSnapshotPlain();
        var sources = (List<Dictionary<string, object>>)snapshot[field];
        AssertRejectedEdits(wound, "invalid healing suppression list",
            (field, "wound"), (field, new List<object>()), (field, new List<object> { 1 }),
            (field, new List<Dictionary<string, object>> { sources[0], sources[0] }));
        foreach (var (key, invalid) in new (string Key, object Invalid)[]
        {
            ("source_unit_id", 1), ("source_unit_id", " "), ("ability_source_key", 1),
            ("ability_source_key", " "), ("multiplier_percent", "50"), ("multiplier_percent", -1),
            ("multiplier_percent", 101), ("applied_at_tu", "10"), ("applied_at_tu", -1),
            ("expires_at_tu", "20"), ("expires_at_tu", 10),
        })
        {
            var invalidSource = new Dictionary<string, object>(sources[0]) { [key] = invalid };
            AssertRejectedEdits(wound, $"invalid suppression source {key} = {invalid}",
                (field, new List<Dictionary<string, object>> { invalidSource, sources[1] }));
        }
    }

    private void AssertRejectedEdits(
        BattleStatusEffectState status, string contract, params (string Field, object Value)[] edits
    )
    {
        foreach (var (field, value) in edits)
        {
            var payload = status.BuildSnapshotPlain();
            if (value == null)
                payload.Remove(field);
            else
                payload[field] = value;
            AssertRejected(payload, $"{contract}, {field} = {value ?? "(missing)"}");
        }
    }

    private void AssertRejected(Dictionary<string, object> payload, string description)
    {
        using GodotProjectionLease<GDictionary> lease = RuntimePlainPayload.ProjectDictionaryLease(
            payload, "status-replay-integrity", LifetimeDomain.Request, "status-replay-integrity"
        );
        _test.True(BattleStatusEffectState.FromDictionary(lease.Value) == null, $"Reject {description}.");
    }
}
