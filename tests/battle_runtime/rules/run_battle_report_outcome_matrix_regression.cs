using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_report_outcome_matrix_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestCurrentAttackOutcomeReports();
            TestCurrentSkillEventReports();
            TestCounterattackBlockedReports();
            TestCounterattackChanceFailureValidation();

            RequestTestExit(_test.Finish("Battle report outcome matrix regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure(
                $"Battle report outcome matrix regression crashed: {exception}"
            );
            RequestTestExit(_test.Finish("Battle report outcome matrix regression", 1));
        }
    }

    private void TestCurrentAttackOutcomeReports()
    {
        var formatter = new BattleReportFormatter();
        var attacker = BuildUnit("attacker", "施术者");
        var defender = BuildUnit("defender", "目标");

        AssertAttackReason(
            formatter,
            attacker,
            defender,
            new AttackResolutionMetadata
            {
                AttackResolution = "critical_hit",
                HitRoll = 20,
                CritThreshold = 19,
            },
            "high_threat",
            "critical_success_high_threat",
            "高位大成功区"
        );
        AssertAttackReason(
            formatter,
            attacker,
            defender,
            new AttackResolutionMetadata
            {
                AttackResolution = "critical_hit",
                CritGateDie = 20,
                CritGateRoll = 20,
            },
            "gate_die",
            "critical_success_gate_die",
            "这次大成功来自门骰"
        );
        AssertAttackReason(
            formatter,
            attacker,
            defender,
            new AttackResolutionMetadata
            {
                AttackResolution = "hit",
                HitRoll = 20,
                CritGateDie = 30,
            },
            "",
            "ordinary_hit_gate_die_pending",
            "仍只是普通命中"
        );
        AssertAttackReason(
            formatter,
            null,
            null,
            new AttackResolutionMetadata
            {
                AttackResolution = "miss",
                HitRoll = 1,
                FumbleLowEnd = 2,
                ReverseFateDowngraded = true,
            },
            "",
            "ordinary_miss_fumble_downgraded",
            "逆命护符降级"
        );
        AssertAttackReason(
            formatter,
            attacker,
            defender,
            new AttackResolutionMetadata
            {
                AttackResolution = "critical_fail",
                HitRoll = 2,
                FumbleLowEnd = 2,
            },
            "",
            "critical_fail_fumble_band",
            "直接判定为大失败"
        );
        AssertAttackReason(
            formatter,
            attacker,
            defender,
            new AttackResolutionMetadata
            {
                AttackResolution = "miss",
                HitRoll = 7,
                RequiredRoll = 12,
                DisplayRequiredRoll = 0,
                FumbleLowEnd = 1,
            },
            "",
            "ordinary_miss_threshold",
            "未达到命中线 12"
        );
        AssertAttackReason(
            formatter,
            attacker,
            defender,
            new AttackResolutionMetadata
            {
                AttackResolution = "miss",
                HitRoll = 7,
                RequiredRoll = 12,
                DisplayRequiredRoll = 14,
                FumbleLowEnd = 3,
            },
            "",
            "ordinary_miss_threshold",
            "大失败区 1-3"
        );

        using Godot.Collections.Dictionary ordinaryHit = formatter.BuildAttackReportEntry(
            attacker,
            defender,
            new AttackResolutionMetadata
            {
                AttackResolution = "hit",
                HitRoll = 15,
                CritGateDie = 20,
            },
            "",
            null
        );
        _test.Eq(ordinaryHit.Count, 0, "ordinary hits do not create fate report entries");
    }

    private void TestCurrentSkillEventReports()
    {
        var formatter = new BattleReportFormatter();
        Dictionary<string, object> missingReason = formatter.BuildSkillEventEntryPlain(
            null,
            null,
            "fixture_skill",
            "",
            null
        );
        _test.Eq(missingReason.Count, 0, "a skill event without a reason is omitted");

        Dictionary<string, object> fallbackLabels = formatter.BuildSkillEventEntryPlain(
            null,
            null,
            "fixture_skill",
            BattleReportFormatter.REASON_DOOM_SENTENCE_APPLIED,
            null
        );
        _test.Eq(
            ReadPlainString(fallbackLabels, "text"),
            "该单位 对 目标 落下厄命宣判。",
            "missing participants use stable report labels"
        );

        Dictionary<string, object> tagged = formatter.BuildSkillEventEntryPlain(
            BuildUnit("caster", "  施术者  "),
            BuildUnit("victim", "  目标  "),
            "fixture_skill",
            BattleReportFormatter.REASON_DOOM_SENTENCE_APPLIED,
            new StringName[] { "", "doom_sentence", "doom_sentence", "follow_up" }
        );
        _test.Eq(
            ReadPlainString(tagged, "text"),
            "施术者 对 目标 落下厄命宣判。 事件标签：doom_sentence, follow_up。",
            "skill report trims names and appends unique current event tags"
        );
        var tags = tagged["event_tags"] as List<string>;
        _test.Eq(tags?.Count ?? -1, 2, "skill report stores unique non-empty tags");

        Dictionary<string, object> unknownReason = formatter.BuildSkillEventEntryPlain(
            BuildUnit("caster", "施术者"),
            BuildUnit("victim", "目标"),
            "fixture_skill",
            "custom_current_reason",
            new StringName[] { "diagnostic" }
        );
        _test.Eq(
            ReadPlainString(unknownReason, "text"),
            "",
            "an unformatted current reason remains a structured report without invented prose"
        );
    }

    private void TestCounterattackBlockedReports()
    {
        var formatter = new BattleReportFormatter();
        BattleCounterattackQueueEntry entry = BuildCounterattackEntry();
        (BattleCounterattackBlockReason Reason, string Key, string Text)[] cases =
        {
            (BattleCounterattackBlockReason.InvalidFact, "invalid_fact", "反击请求已经失效。"),
            (BattleCounterattackBlockReason.CapabilityGone, "capability_gone", "反击能力已经失效。"),
            (BattleCounterattackBlockReason.DefenderDown, "defender_down", "反击者已无法行动。"),
            (BattleCounterattackBlockReason.AttackerGone, "attacker_gone", "反击目标已经失效。"),
            (BattleCounterattackBlockReason.NotHostile, "not_hostile", "当前目标不满足敌对关系。"),
            (BattleCounterattackBlockReason.TriggerMismatch, "trigger_mismatch", "本次攻击不再满足反击触发条件。"),
            (BattleCounterattackBlockReason.CounterattackLocked, "counterattack_locked", "反击被封锁。"),
            (BattleCounterattackBlockReason.HardControlled, "hard_controlled", "反击者受控制，无法反击。"),
            (BattleCounterattackBlockReason.NoReactionCharge, "no_reaction_charge", "反应次数不足，无法反击。"),
            (BattleCounterattackBlockReason.AttackUnavailable, "attack_unavailable", "当前武器动作不可用。"),
            (BattleCounterattackBlockReason.OutOfReach, "out_of_reach", "反击目标超出武器射程。"),
            (BattleCounterattackBlockReason.BarrierBlocked, "barrier_blocked", "反击路径被屏障阻挡。"),
            (BattleCounterattackBlockReason.InsufficientStamina, "insufficient_stamina", "体力不足，无法反击。"),
        };

        foreach ((BattleCounterattackBlockReason reason, string key, string text) in cases)
        {
            BattleCounterattackEligibility eligibility =
                BattleCounterattackEligibility.Blocked(reason);
            BattleImmediateWeaponAttackAvailability availability = AvailabilityFor(reason);
            Dictionary<string, object> report = formatter.BuildCounterattackBlockedEntry(
                entry,
                eligibility,
                availability
            );
            _test.Eq(ReadPlainString(report, "outcome"), "blocked", $"{reason} outcome");
            _test.Eq(ReadPlainString(report, "reason"), key, $"{reason} stable key");
            _test.Eq(ReadPlainString(report, "text"), text, $"{reason} player-facing text");
            _test.Eq(
                Convert.ToInt32(report["stamina_cost"]),
                availability.StaminaCost,
                $"{reason} stamina projection"
            );
        }

        BattleImmediateWeaponAttackAvailability allowed =
            BattleImmediateWeaponAttackAvailability.Allowed(1, 1, 2, 8);
        AssertThrows<ArgumentException>(
            () => formatter.BuildCounterattackBlockedEntry(
                entry,
                BattleCounterattackEligibility.Allowed,
                allowed
            ),
            "allowed eligibility is rejected by the blocked-report boundary"
        );
        AssertThrows<ArgumentException>(
            () => formatter.BuildCounterattackBlockedEntry(
                entry,
                new BattleCounterattackEligibility(false, BattleCounterattackBlockReason.None),
                allowed
            ),
            "a blocked report requires a concrete reason"
        );
    }

    private void TestCounterattackChanceFailureValidation()
    {
        var formatter = new BattleReportFormatter();
        BattleCounterattackQueueEntry entry = BuildCounterattackEntry();
        Dictionary<string, object> report = formatter.BuildCounterattackChanceFailedEntry(
            entry,
            chancePercent: 65,
            chanceRoll: 90,
            staminaCost: 3
        );
        _test.Eq(ReadPlainString(report, "outcome"), "chance_failed", "chance failure outcome");
        _test.Eq(Convert.ToInt32(report["chance_percent"]), 65, "chance percent projection");
        _test.Eq(Convert.ToInt32(report["chance_roll"]), 90, "chance roll projection");
        _test.Eq(Convert.ToInt32(report["stamina_cost"]), 3, "chance stamina projection");
        _test.Eq(
            Convert.ToInt64(report["triggering_attack_action_id"]),
            41L,
            "chance report retains the triggering action"
        );

        AssertThrows<ArgumentOutOfRangeException>(
            () => formatter.BuildCounterattackChanceFailedEntry(entry, -1, 50, 1),
            "negative chance percent is rejected"
        );
        AssertThrows<ArgumentOutOfRangeException>(
            () => formatter.BuildCounterattackChanceFailedEntry(entry, 101, 50, 1),
            "chance percent above 100 is rejected"
        );
        AssertThrows<ArgumentOutOfRangeException>(
            () => formatter.BuildCounterattackChanceFailedEntry(entry, 50, -1, 1),
            "negative chance roll is rejected"
        );
        AssertThrows<ArgumentOutOfRangeException>(
            () => formatter.BuildCounterattackChanceFailedEntry(entry, 50, 101, 1),
            "chance roll above 100 is rejected"
        );
        AssertThrows<ArgumentOutOfRangeException>(
            () => formatter.BuildCounterattackChanceFailedEntry(entry, 50, 50, -1),
            "negative stamina cost is rejected"
        );

        BattleCounterattackQueueEntry invalidFact = entry with
        {
            Fact = entry.Fact with { ActionId = default },
        };
        AssertThrows<ArgumentException>(
            () => formatter.BuildCounterattackChanceFailedEntry(invalidFact, 50, 50, 1),
            "report projection rejects an invalid action id"
        );
        BattleCounterattackQueueEntry invalidCapability = entry with
        {
            Capability = entry.Capability with { InstanceId = "" },
        };
        AssertThrows<ArgumentException>(
            () => formatter.BuildCounterattackChanceFailedEntry(invalidCapability, 50, 50, 1),
            "report projection rejects an empty capability id"
        );
    }

    private void AssertAttackReason(
        BattleReportFormatter formatter,
        BattleUnitState attacker,
        BattleUnitState defender,
        AttackResolutionMetadata metadata,
        StringName criticalSource,
        string expectedReason,
        string expectedTextFragment
    )
    {
        var eventTags = new Godot.Collections.Array<StringName>
        {
            "",
            "fate",
            "fate",
        };
        using Godot.Collections.Dictionary entry = formatter.BuildAttackReportEntry(
            attacker,
            defender,
            metadata,
            criticalSource,
            eventTags
        );
        _test.Eq(EntryString(entry, "reason_id"), expectedReason, $"{expectedReason} reason");
        string text = EntryString(entry, "text");
        _test.True(text.Contains(expectedTextFragment), $"{expectedReason} text explains the outcome");
        _test.True(text.Contains("事件标签：fate"), $"{expectedReason} carries normalized tags");
    }

    private static BattleCounterattackQueueEntry BuildCounterattackEntry()
    {
        var fact = new BattleAttackResolutionFact(
            new BattleAttackActionId(41),
            7,
            "attacker",
            "defender",
            Vector2I.Zero,
            new Vector2I(1, 0),
            BattleAttackDeliveryKind.MeleeWeapon,
            AttackSucceeded: true,
            CriticalHit: false,
            IncludesWeaponDamage: true,
            BattleEffectOrigin.PlayerCommand()
        );
        var capability = new BattleCounterattackCapability(
            "counter.fixture",
            BattleCounterattackTriggerKind.MeleeHitReceived,
            SelectionPriority: 1,
            ChancePercent: 65,
            AttackRollBonus: 2,
            WeaponActionDefinitionId: "counter_action"
        );
        return new BattleCounterattackQueueEntry(fact, capability);
    }

    private static BattleImmediateWeaponAttackAvailability AvailabilityFor(
        BattleCounterattackBlockReason reason
    ) => reason switch
    {
        BattleCounterattackBlockReason.AttackUnavailable =>
            BattleImmediateWeaponAttackAvailability.Blocked(
                BattleImmediateWeaponAttackBlockReason.AttackUnavailable,
                staminaCost: 3
            ),
        BattleCounterattackBlockReason.OutOfReach =>
            BattleImmediateWeaponAttackAvailability.Blocked(
                BattleImmediateWeaponAttackBlockReason.OutOfReach,
                effectiveRange: 1,
                currentDistance: 2,
                staminaCost: 3
            ),
        BattleCounterattackBlockReason.BarrierBlocked =>
            BattleImmediateWeaponAttackAvailability.Blocked(
                BattleImmediateWeaponAttackBlockReason.BarrierBlocked,
                effectiveRange: 1,
                currentDistance: 1,
                staminaCost: 3
            ),
        BattleCounterattackBlockReason.InsufficientStamina =>
            BattleImmediateWeaponAttackAvailability.Blocked(
                BattleImmediateWeaponAttackBlockReason.InsufficientStamina,
                effectiveRange: 1,
                currentDistance: 1,
                staminaCost: 3,
                currentStamina: 2
            ),
        _ => BattleImmediateWeaponAttackAvailability.Allowed(1, 1, 3, 8),
    };

    private void AssertThrows<TException>(Action action, string message)
        where TException : Exception
    {
        try
        {
            action();
            _test.Fail(message);
        }
        catch (TException)
        {
        }
    }

    private static BattleUnitState BuildUnit(StringName unitId, string displayName) =>
        new()
        {
            unit_id = unitId,
            source_member_id = unitId,
            faction_id = "player",
            display_name = displayName,
        };

    private static string EntryString(Godot.Collections.Dictionary entry, string key) =>
        entry.GetValueOrDefault(key, "").AsString();

    private static string ReadPlainString(Dictionary<string, object> entry, string key) =>
        entry.TryGetValue(key, out object value) ? value?.ToString() ?? "" : "";
}
