using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_hunt_capture_v3_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var omitted = System.Text.Json.JsonSerializer.Deserialize("{}",
                EquipmentAbilityJsonSerializerContext.Default.EquipmentHuntProfileJsonDto);
            var imported = EquipmentAbilityImportGraphMapper.FromDto(omitted);
            _test.Eq(imported.control_progress_status_id, "", "An omitted control-progress status is the current empty optional field.");
            _test.Eq(imported.progress_capacity, 0, "Omitting progress fields does not activate the mechanism.");
            CommandScopedPreviewRequiresActiveHuntSource();
            IncomeAndContinuity();
            NativeDamageAndStatusFacts();
            CaptureAndPreview();
            InvalidCaptureToolIsAtomic();
            FirstStageAndClone();
            FormalKillRetargetAndSourceLoss();
            FormalFirstStageMissCannotRetryCapture();
            FormalPendingCapture();
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally { RequestTestExit(_test.Finish("Hunt capture v3 regression")); }
    }

    private void CommandScopedPreviewRequiresActiveHuntSource()
    {
        using var f = new BountyHunterRuntimeFixture();
        var resolver = f.Runtime.GetDamageResolver();
        _test.True(BattleEquipmentHuntRules.GetActiveProfiles(f.State, f.Source)
                .Any(source => source.Profile.CaptureBattleLimit > 0),
            "The production bounty hunter has an active capture profile.");
        _test.True(resolver.RequiresCommandScopedPreview(f.Source, f.State),
            "An active capture profile requires command-scoped damage preview.");

        var detached = BattleDetachedPreviewState.Create(f.State, f.Source);
        try
        {
            var actor = detached.GetUnit(f.Source.unit_id);
            actor.ClearEquipmentAbilityProjectionTyped();
            _test.True(actor.EquipmentTemporalState.HuntBindings.Count > 0,
                "The inactive control retains the projected hunt catalog.");
            _test.False(BattleEquipmentHuntRules.GetActiveProfiles(detached.State, actor).Any(),
                "A hunt catalog without an equipped source has no active profile.");
            _test.False(resolver.RequiresCommandScopedPreview(actor, detached.State),
                "An inactive hunt catalog does not require command-scoped damage preview.");
        }
        finally { BattleTestFixture.DisposeBattleState(detached.State); }
    }

    private BattleCommand CompleteCapture(BountyHunterRuntimeFixture f, BattleCommand command = null)
    {
        f.SetPoints(3);
        command ??= WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Source, f.Prey);
        command.SetHuntCaptureAugment(
            EquipmentHuntCaptureMode.Complete,
            BattleEquipmentHuntRules.GetCaptureOptions(f.State, f.Runtime.GetGridService(), f.Source, f.Prey)
                .Single(q => q.Mode == EquipmentHuntCaptureMode.Complete));
        return command;
    }

    private void FormalKillRetargetAndSourceLoss()
    {
        foreach (bool removeSource in new[] { false, true })
        {
            using var f = new BountyHunterRuntimeFixture();
            // Final-death continuation requires a hit; the separate stage test covers misses.
            BattleTestFixture.ConfigureHitResolverForTests(f.Runtime, new FixedHitResolver(10));
            string group = f.Group;
            int originalDeadline = BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, group).ExpiresAtTu;
            f.State.timeline.current_tu = 40;
            f.Prey.SetCurrentHp(1);
            var command = CompleteCapture(f);
            using (f.Runtime.IssueCommand(command)) { }
            _test.False(f.Prey.IsAlive(), "A real paid capture command finishes the observed prey through canonical weapon damage.");
            _test.True(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(group),
                "The first original weapon stage's final kill publishes its continuation ticket after root settlement.");
            _test.Eq(f.Source.EquipmentTemporalState.HuntProgress[group].CapturesUsed, 1,
                "A final kill does not refund the accepted capture use.");
            f.Prime();
            if (removeSource)
            {
                var badge = f.Source.GetEquipmentView().GetEquippedInstance("badge");
                f.Source.GetEquipmentView().ClearSlot("badge");
                f.Runtime._unit_factory.RefreshEquipmentProjection(f.Source);
                f.Runtime.ReconcileEquipmentTemporalState();
                _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(group),
                    "The real equipment-refresh owner removes a settled ticket when ten-piece continuity is lost.");
                var item = f.Items[badge.item_id];
                f.Source.GetEquipmentView().SetEquippedEntry("badge", badge.item_id, item.GetEquipmentSlotIdsTyped(), badge);
                f.Runtime._unit_factory.RefreshEquipmentProjection(f.Source);
                f.Runtime.ReconcileEquipmentTemporalState();
                _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(group),
                    "Restoring the exact equipment instance cannot recreate the removed continuation.");
                _test.Eq(f.Source.EquipmentTemporalState.HuntProgress[group].CapturesUsed, 1,
                    "Source cycling preserves the battle capture ledger.");
                continue;
            }
            var transfer = f.Command("mark", f.OtherPrey);
            int apBefore = f.Source.GetCurrentAp();
            var preview = f.Runtime.PreviewCommand(transfer);
            _test.True(preview.allowed && preview.HuntDesignation?.ApCost == 0,
                "The real granted mark command previews the earned free transfer.");
            using (f.Runtime.IssueCommand(transfer)) { }
            var mark = BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, group);
            _test.Eq(mark?.TargetUnitId ?? new StringName(""), f.OtherPrey.unit_id,
                "The real free command installs the selected next prey.");
            _test.Eq(mark?.ExpiresAtTu ?? 0, originalDeadline,
                "Free transfer retains the old absolute deadline instead of restarting three hundred TU.");
            _test.Eq(f.Source.GetCurrentAp(), apBefore, "The earned transfer consumes no AP.");
            _test.Eq(BattleEquipmentHuntRules.GetProgress(f.State, f.Source, group).Points, 0,
                "A formal free transfer never carries the defeated prey's progress.");
            _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(group),
                "The successful transfer consumes exactly its settled ticket.");
        }
    }

    private void FormalFirstStageMissCannotRetryCapture()
    {
        int? ordinaryDamage = null;
        foreach (bool capture in new[] { false, true })
        {
            using var f = new BountyHunterRuntimeFixture();
            f.Source.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_profile_type_id = "capture_repeat_sword",
                weapon_range_type = "melee", weapon_family = "sword", weapon_current_grip = "one_handed",
                weapon_attack_range = 1, weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_physical_damage_tag = "physical_slash",
            });
            f.Source.AddKnownActiveSkill("warrior_double_strike");
            f.Source.SetKnownSkillLevelTyped("warrior_double_strike", 1);
            var resolver = new CaptureStageDamageResolver();
            f.Runtime.ConfigureDamageResolverForTests(resolver);
            f.SetPoints(3);
            var command = f.Command("warrior_double_strike", f.Prey);
            if (capture) CompleteCapture(f, command);
            _test.True(f.Runtime.PreviewCommand(command).allowed, "The production double-strike skill is legal with the same weapon and resources.");
            int hpBefore = f.Prey.GetCurrentHp();
            using (f.Runtime.IssueCommand(command)) { }
            int damage = hpBefore - f.Prey.GetCurrentHp();
            _test.True(resolver.Outcomes.Count == 2 && !resolver.Outcomes[0] && resolver.Outcomes[1],
                "Canonical stage results prove the first stage missed and the second hit, including advantage dice.");
            _test.True(damage > 0, "After its forced first-stage miss, the production fixed-repeat skill resolves a later real hit.");
            if (!capture) ordinaryDamage = damage;
            else
            {
                _test.Eq(damage, ordinaryDamage ?? -1,
                    "Capture adds no damage after the first stage misses; the later hit retains only the ordinary frozen-P base package.");
                var progress = BattleEquipmentHuntRules.GetProgress(f.State, f.Source, f.Group);
                _test.True(progress.Points == 0 && progress.CapturesUsed == 1,
                    "The missed first stage still spends its accepted capture and the later hit cannot earn replacement progress.");
                _test.False(f.Source.EquipmentTemporalState.RetargetTokens.ContainsKey(f.Group),
                    "A surviving later-hit target generates no capture continuation.");
            }
        }
    }

    private void InvalidCaptureToolIsAtomic()
    {
        using var f = new BountyHunterRuntimeFixture();
        var command = CompleteCapture(f, f.Command("equipment_bounty_hunter_rope", f.Prey));
        int apBefore = f.Source.GetCurrentAp();
        var usageBefore = f.State.CaptureEquipmentPeriodUses().ToArray();
        using (f.Runtime.IssueCommand(command)) { }
        var progress = BattleEquipmentHuntRules.GetProgress(f.State, f.Source, f.Group);
        _test.Eq(f.Source.GetCurrentAp(), apBefore, "An invalid capture/tool combination cannot consume AP.");
        _test.True(progress.Points == 3 && progress.CapturesUsed == 0,
            "An invalid capture/tool combination cannot spend progress or capture uses.");
        _test.True(usageBefore.SequenceEqual(f.State.CaptureEquipmentPeriodUses()),
            "An invalid capture/tool combination cannot spend the glove's equipment use.");
    }

    private void FormalPendingCapture()
    {
        int ordinaryDamage = 0;
        int capturedDamage = 0;
        // The third branch starts five TU before the real mark deadline, then lets
        // the canonical timeline expire it while the production bow skill winds up.
        for (int branch = 0; branch < 3; branch++)
        {
            using var f = new BountyHunterRuntimeFixture();
            // The damage delta isolates the frozen capture dice, so both attacks must use the same hit outcome.
            BattleTestFixture.ConfigureHitResolverForTests(f.Runtime, new FixedHitResolver(10));
            bool capture = branch != 0;
            bool expires = branch == 2;
            string group = f.Group;
            f.Source.ApplyWeaponProjectionTyped(new WeaponProjection
            {
                weapon_profile_kind = "equipped", weapon_profile_type_id = "capture_pending_bow",
                weapon_range_type = "ranged", weapon_family = "bow", weapon_current_grip = "two_handed",
                weapon_attack_range = 5, weapon_uses_two_hands = true,
                weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_physical_damage_tag = "physical_pierce",
            });
            f.Source.AddKnownActiveSkill("archer_long_draw");
            f.Source.SetKnownSkillLevelTyped("archer_long_draw", 1);
            foreach (var unit in new[] { f.Source, f.Prey, f.OtherPrey, f.Ally })
                unit.SetActionThresholdTyped(1_000_000);
            if (expires)
                f.State.timeline.current_tu = BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, group).ExpiresAtTu - 5;
            f.SetPoints(3);
            var command = f.Command("archer_long_draw", f.Prey);
            command.windup_tier = 1;
            if (capture) CompleteCapture(f, command);
            _test.True(f.Runtime.PreviewCommand(command).allowed, "The production bow windup accepts its capture choice before payment.");
            int hpBefore = f.Prey.GetCurrentHp();
            using (f.Runtime.IssueCommand(command)) { }
            var pending = f.Source.pending_cast;
            _test.True(pending?.IsWindup == true && pending.CostTransaction.HuntPlans.Count > 0,
                "A formal production command creates pending windup with its committed hunt plan.");
            if (pending == null) continue;
            var plan = pending.CostTransaction.HuntPlans.Single(p => p.GroupId == group);
            _test.True(plan.PointsBefore == 3 && pending.CostTransaction.HuntAcceptedCharacterLevels[f.Source.unit_id] == 20,
                "Pending state freezes the accepted P3 and level20 independently of current state.");
            if (capture)
                _test.True(plan.Capture?.DiceCount == 12 && f.Source.EquipmentTemporalState.HuntProgress[group].Points == 0,
                    "Capture pays immediately and stores its twelve-die quote before the timeline runs.");
            var copiedPending = f.Source.DuplicateForPreview().pending_cast;
            _test.True(copiedPending?.CostTransaction.HuntPlans.Single(p => p.GroupId == group).PointsBefore == 3,
                "Detached pending copies retain the accepted hunt plan.");
            f.Source.CharacterLevel = 1;
            f.SetPoints(0);
            int staminaPaid = f.Source.GetCurrentStamina();
            f.State.PhaseKind = BattlePhaseKind.TimelineRunning;
            f.State.active_unit_id = "";
            f.State.timeline.ready_unit_ids.Clear();
            using (f.Runtime.advance(pending.BaseCastingTimeTu / 5)) { }
            _test.False(f.Source.HasPendingCast(), "The real timeline completes and clears the paid windup.");
            _test.True(f.Source.GetCurrentStamina() >= staminaPaid,
                "Resumption does not pay the windup stamina a second time; timeline recovery remains active.");
            var ledger = f.Source.EquipmentTemporalState.HuntProgress[group];
            _test.Eq(ledger.CapturesUsed, capture ? 1 : 0, "Resumption neither refunds nor repeats capture-use payment.");
            int damage = hpBefore - f.Prey.GetCurrentHp();
            _test.True(damage > 0, "The resumed production windup resolves real weapon damage.");
            if (!capture) ordinaryDamage = damage;
            else if (!expires)
            {
                capturedDamage = damage;
                _test.Eq(damage - ordinaryDamage, 72,
                    "Resumption uses the frozen level20 twelve-die capture despite live P0 and level1.");
            }
            else
            {
                _test.True(BattleEquipmentHuntRules.GetActiveMark(f.State, f.Source, group) == null,
                    "The timeline expires the original mark before release.");
                _test.True(damage <= capturedDamage - 72,
                    "An expired mark suppresses the paid capture package on release.");
                _test.Eq(ledger.Points, 0, "Expiry does not refund the paid capture progress.");
            }
        }
    }

    private partial class CaptureStageDamageResolver : FixedRollDamageResolver
    {
        internal readonly List<bool> Outcomes = new();
        internal override AttackEffectResolutionResult ResolveAttackEffects(BattleUnitState source_unit,
            BattleUnitState target_unit, IEnumerable<CombatEffectDefinition> effect_definitions,
            AttackCheckInput attack_check, AttackContext attack_context)
        {
            int roll = Outcomes.Count == 0 ? 1 : 20;
            attack_context.AddAttackRollOverride(roll);
            attack_context.AddAttackRollOverride(roll);
            var result = base.ResolveAttackEffects(source_unit, target_unit, effect_definitions, attack_check, attack_context);
            Outcomes.Add(result.AttackSuccess);
            return result;
        }
    }

    private void NativeDamageAndStatusFacts()
    {
        using var f = new BountyHunterRuntimeFixture();
        using (f.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Source, f.Prey))) { }
        _test.Eq(BattleEquipmentHuntRules.GetProgress(f.State, f.Source, f.Group).Points, 1,
            "A formal weapon command credits its actual native HP loss after root settlement.");
        using (f.Runtime.IssueCommand(WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Source, f.Prey))) { }
        _test.Eq(BattleEquipmentHuntRules.GetProgress(f.State, f.Source, f.Group).Points, 1,
            "A second paid weapon root in the same normal action cannot earn a second weapon point.");
        f.Begin();
        f.SetPoints(0);
        var root = new BattleRootDamageCommandState(f.State);
        BattleEquipmentHuntRules.AcceptRoot(f.State, f.Source, root);
        var action = new BattleAttackActionContext(new(501), 501, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.NonWeapon, root);
        var context = DamageResolutionContext.ForSkill("test_personal_control")
            .WithBattleState(f.State).WithAttackAction(action).WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
        var status = BattleRuntimeEffectDefinitions.Status("rooted", 1, 60);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Source, f.Prey, new[] { status }, context);
        _test.Eq(BattleEquipmentHuntRules.GetProgress(f.State, f.Source, f.Group).Points, 0,
            "A successfully committed status fact remains pending until its root drains.");
        BattleEquipmentHuntRules.SettleProgress(f.State, root, null);
        _test.Eq(BattleEquipmentHuntRules.GetProgress(f.State, f.Source, f.Group).Points, 2,
            "A formal personal status contribution grants its one battle control credit.");
        _test.True(f.Prey.GetStatusEffect("rooted") != null, "The same test uses the canonical status owner.");
        var unchanged = new BattleRootDamageCommandState(f.State);
        BattleEquipmentHuntRules.AcceptRoot(f.State, f.Source, unchanged);
        var unchangedAction = new BattleAttackActionContext(new(502), 502, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.NonWeapon, unchanged);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Source, f.Prey, new[] { status }, context.WithAttackAction(unchangedAction));
        _test.False(unchanged.HuntPlans[(f.Source.unit_id, f.Group)].ControlFact,
            "A same-duration personal contribution refresh is not an actual extension.");
    }

    private void IncomeAndContinuity()
    {
        using var f = new BountyHunterRuntimeFixture();
        var actor = f.Source;
        var state = f.State;
        var ledger = actor.EquipmentTemporalState.HuntProgress[f.Group];
        BattleRootDamageCommandState Root()
        {
            var root = new BattleRootDamageCommandState(state);
            BattleEquipmentHuntRules.AcceptRoot(state, actor, root);
            return root;
        }
        var first = Root();
        var plan = first.HuntPlans[(actor.unit_id, f.Group)];
        plan.WeaponDamageFact = true; plan.ControlFact = true;
        _test.Eq(ledger.Points, 0, "Pending native/control facts do not change same-root offensive progress.");
        BattleEquipmentHuntRules.SettleProgress(state, first, null);
        _test.Eq(ledger.Points, 3, "Independent weapon and personal control facts settle together and clamp once.");
        _test.True(ledger.WeaponCreditActions.Contains(plan.AcceptedActionSerial)
            && ledger.ControlCreditTargets.Contains(f.Prey.unit_id), "Both income memories are recorded even at the cap.");
        ledger.Points = 0;
        var second = Root(); second.HuntPlans[(actor.unit_id, f.Group)].WeaponDamageFact = true;
        second.HuntPlans[(actor.unit_id, f.Group)].ControlFact = true;
        BattleEquipmentHuntRules.SettleProgress(state, second, null);
        _test.Eq(ledger.Points, 0, "Same action/target cannot collect again after spending.");

        f.Begin();
        var delayed = Root(); delayed.HuntPlans[(actor.unit_id, f.Group)].WeaponDamageFact = true;
        f.Begin();
        var newest = Root(); newest.HuntPlans[(actor.unit_id, f.Group)].WeaponDamageFact = true;
        BattleEquipmentHuntRules.SettleProgress(state, newest, null);
        BattleEquipmentHuntRules.SettleProgress(state, delayed, null);
        _test.Eq(ledger.Points, 2, "Distinct accepted actions may complete in reverse order.");
        delayed.HuntPlans[(actor.unit_id, f.Group)].WeaponDamageFact = true;
        BattleEquipmentHuntRules.SettleProgress(state, delayed, null);
        _test.Eq(ledger.Points, 2, "An old accepted action remains deduplicated after newer completion.");

        long epoch = ledger.MarkEpoch;
        _test.True(BattleEquipmentHuntRules.TryDesignate(state, f.Runtime.GetGridService(), actor, f.Prey,
            "equipment_bounty_hunter_mark", out _), "Paid same-target refresh is allowed.");
        _test.Eq(ledger.Points, 2, "Live same-target refresh preserves progress.");
        _test.Eq(ledger.MarkEpoch, epoch, "Live same-target refresh preserves continuity identity.");
        var stale = Root(); stale.HuntPlans[(actor.unit_id, f.Group)].WeaponDamageFact = true;
        _test.True(BattleEquipmentHuntRules.TryDesignate(state, f.Runtime.GetGridService(), actor, f.OtherPrey,
            "equipment_bounty_hunter_mark", out _), "A new prey can replace a live paid mark.");
        _test.True(ledger.MarkEpoch > epoch && ledger.Points == 0, "Changing prey advances epoch and removes old progress.");
        BattleEquipmentHuntRules.SettleProgress(state, stale, null);
        _test.Eq(ledger.Points, 0, "A stale root cannot credit the replacement mark.");
        _test.True(ledger.ControlCreditTargets.Contains(f.Prey.unit_id), "Changing prey preserves battle control memory.");
    }

    private void CaptureAndPreview()
    {
        using var f = new BountyHunterRuntimeFixture();
        var grid = f.Runtime.GetGridService();
        var command = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Source, f.Prey);
        _test.Eq(BattleEquipmentHuntRules.GetCaptureOptions(f.State, grid, f.Source, f.Prey).Count, 0,
            "Half HP is not a substitute for personal progress.");
        f.SetPoints(2);
        var quick = BattleEquipmentHuntRules.GetCaptureOptions(f.State, grid, f.Source, f.Prey).Single();
        _test.Eq(quick.Mode, EquipmentHuntCaptureMode.Quick, "P2 and exactly half HP permit only quick capture.");
        f.SetPoints(3);
        var quotes = BattleEquipmentHuntRules.GetCaptureOptions(f.State, grid, f.Source, f.Prey);
        _test.Eq(quotes.Count, 2, "P3 at half HP preserves both explicit choices.");
        command.SetHuntCaptureAugment(
            EquipmentHuntCaptureMode.Complete,
            quotes.Single(q => q.Mode == EquipmentHuntCaptureMode.Complete));
        string before = System.Text.Json.JsonSerializer.Serialize(f.Source.EquipmentTemporalState.ToPlainSnapshot());
        var preview = f.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "Canonical preview accepts the quoted single-target weapon command.");
        _test.True(preview.HuntCaptureExpectedAdditionalDamage > 0, "Canonical branching reports positive capture damage increment.");
        _test.Eq(System.Text.Json.JsonSerializer.Serialize(f.Source.EquipmentTemporalState.ToPlainSnapshot()), before,
            "Canonical capture preview cannot mutate the real ledger or quote.");
        f.SetPoints(2);
        int apBefore = f.Source.GetCurrentAp();
        using (f.Runtime.IssueCommand(command)) { }
        _test.Eq(f.Source.GetCurrentAp(), apBefore, "An expired P3 quote spends no ordinary AP.");
        _test.Eq(f.Source.EquipmentTemporalState.HuntProgress[f.Group].CapturesUsed, 0, "An expired quote spends no capture use.");
        f.SetPoints(3);
        using (f.Runtime.IssueCommand(command)) { }
        var paid = BattleEquipmentHuntRules.GetProgress(f.State, f.Source, f.Group);
        _test.Eq(paid.Points, 0, "Complete capture atomically pays three points and earns nothing from its root.");
        _test.Eq(paid.CapturesUsed, 1, "A committed capture spends one shared battle use.");
        _test.True(paid.CaptureUsedForTarget, "The target is permanently entered in the battle capture ledger.");
        _test.Eq(BattleEquipmentHuntRules.ArmorClassBonus(f.State, grid, f.Source, f.Prey), 0,
            "Real-time guard disappears immediately after paying progress.");
    }

    private void FirstStageAndClone()
    {
        using var f = new BountyHunterRuntimeFixture();
        f.SetPoints(3);
        var quote = BattleEquipmentHuntRules.GetCaptureOptions(f.State, f.Runtime.GetGridService(), f.Source, f.Prey)
            .Single(q => q.Mode == EquipmentHuntCaptureMode.Quick);
        var root = new BattleRootDamageCommandState(f.State);
        BattleEquipmentHuntRules.AcceptRoot(f.State, f.Source, root, quote);
        var first = new BattleAttackActionContext(new(101), 1, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon, root);
        var plan = root.HuntPlans[(f.Source.unit_id, f.Group)];
        BattleEquipmentHuntRules.BeginWeaponStage(f.Source, f.Prey, first, true);
        _test.True(plan.CaptureStageActive, "The first original stage owns capture before hit/cover resolution.");
        var later = new BattleAttackActionContext(new(102), 1, BattleEffectOrigin.PlayerCommand(), BattleAttackDeliveryKind.MeleeWeapon, root);
        BattleEquipmentHuntRules.BeginWeaponStage(f.Source, f.Prey, later, true);
        _test.False(plan.CaptureStageActive, "A missed first stage does not move capture to a later original stage.");
        _test.False(plan.BaseBonusConsumed, "A missed first stage still leaves the ordinary once-per-root package available.");
        plan.WeaponDamageFact = true; plan.ControlFact = true;
        BattleEquipmentHuntRules.SettleProgress(f.State, root, null);
        _test.Eq(f.Source.EquipmentTemporalState.HuntProgress[f.Group].Points, 1,
            "Quick capture keeps the unspent point and rejects every income fact in its root.");
        var clone = root.Clone(); clone.HuntPlans[(f.Source.unit_id, f.Group)].BaseBonusConsumed = true;
        _test.False(plan.BaseBonusConsumed, "Detached root state owns independent package reservations.");
        plan.CaptureLethalFact = true;
        root.RemovePreyDeathsForTarget(f.Prey.unit_id);
        _test.False(plan.CaptureLethalFact, "Revival clears frozen capture kill attribution before a possible later-stage death.");
        var actorClone = f.Source.DuplicateForPreview();
        actorClone.EquipmentTemporalState.HuntProgress[f.Group].CapturedTargets.Clear();
        _test.True(f.Source.EquipmentTemporalState.HuntProgress[f.Group].CapturedTargets.Contains(f.Prey.unit_id),
            "Detached actor state owns independent target memories.");
        var temporal = f.Source.EquipmentTemporalState;
        temporal.GrantRetargetToken(f.Group, f.Prey.unit_id, temporal.NormalActionSerial,
            EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry, 300, 300, true);
        temporal.EndHuntNormalAction();
        _test.True(temporal.RetargetTokens.ContainsKey(f.Group), "The issuing action's end does not expire its continuation window.");
        temporal.BeginHuntNormalAction(); temporal.EndHuntNormalAction();
        _test.False(temporal.RetargetTokens.ContainsKey(f.Group), "The next normal action's end expires a ticket even before its TU deadline.");
    }
}
