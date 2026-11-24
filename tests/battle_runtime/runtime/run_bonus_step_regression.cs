using System;
using System.Linq;
using Godot;

public partial class run_bonus_step_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { ExhaustedActionAndSmoke(); OptionalAndSkip(); FrozenFootprintAndPartialPath(); CloneAndAiReadOnly();
            MissAndLostSource(); TerrainStopsAndFirstStepConsumption(); PreparationBadgeLedgerTransfer(); ScopedOpportunityImmunity(); }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Bonus step command regression"));
    }
    private void ExhaustedActionAndSmoke()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Hit();
        _test.Eq(f.Actor.GetCurrentAp(), 0, "The paid attack exhausts AP.");
        _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingBonusStep, "Bonus-step selection precedes facing at zero AP.");
        _test.True(f.State.BonusStep != null, "Poison immunity does not suppress the normal melee-hit opportunity.");
        var opportunity = f.State.BonusStep;
        if (opportunity == null) return;
        _test.Eq(opportunity.AnchorInstanceId, new StringName("bonus-step:acc_desert_scorpion_badge"),
            "The retreat cooldown is anchored to the original badge instance.");
        _test.True(opportunity.Definition.SmokeDurationTu > 0, "The ten-piece source wins as a whole package.");
        _test.Eq(f.State.GetEquipmentPeriodCooldownRemainingTu(
            BattleEquipmentUsageOwnerKey.EquipmentInstance(opportunity.AnchorInstanceId), opportunity.UsageGroupId, 0), 60,
            "Generation starts the stable badge-instance cooldown before any move.");
        var ordinary = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Enemy);
        _test.False(f.Runtime.PreviewCommand(ordinary).allowed, "The exclusive selection phase does not open ordinary skills.");
        using (var ignored = f.Runtime.IssueCommand(ordinary)) { }
        _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingBonusStep, "Rejected ordinary commands leave the exclusive stage intact.");
        int mp = f.Actor.GetCurrentMovePoints();
        f.Step(new(3, 4));
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(3, 4), "The actor walks two orthogonal cells away.");
        _test.Eq(f.Actor.GetCurrentMovePoints(), mp, "Bonus walking spends no ordinary movement points.");
        _test.True(f.Actor.IsNormalMovementLockedThisTurnTyped(), "Bonus walking preserves the paid attack's movement lock.");
        _test.True(f.State.BonusStep == null, "The first real step consumes the opportunity.");
        _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "Movement resumes the original completion exactly once.");
        AssertLandingSmoke(f, new(3, 4), opportunity.Definition);
    }
    private void OptionalAndSkip()
    {
        using var f = new BonusStepRuntimeFixture(9);
        f.Begin(2); f.Hit();
        _test.Eq(f.State.PhaseKind, BattlePhaseKind.UnitActing, "Positive AP retains normal command choice.");
        var opportunity = f.State.BonusStep;
        _test.True(opportunity != null, "The nine-piece badge source grants an optional step.");
        if (opportunity == null) return;
        _test.Eq(opportunity.Definition.SmokeDurationTu, 0, "Nine pieces do not borrow the ten-piece smoke package.");
        using (var wait = f.Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = f.Actor.unit_id })) { }
        _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingBonusStep, "Wait handles an existing step before facing.");
        using (var skip = f.Runtime.IssueCommand(new BattleCommand { CommandKind = BattleCommandKind.SkipBonusStep, unit_id = f.Actor.unit_id })) { }
        _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingFacing, "Skip resumes the pending end request even with positive AP.");
        _test.Eq(f.State.GetEquipmentPeriodCooldownRemainingTu(
            BattleEquipmentUsageOwnerKey.EquipmentInstance(opportunity.AnchorInstanceId), opportunity.UsageGroupId, 0), 60,
            "Skip does not refund the generated opportunity cooldown.");
    }
    private void FrozenFootprintAndPartialPath()
    {
        using var f = new BonusStepRuntimeFixture();
        f.Hit();
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Enemy, new(1, 4));
        _test.True(f.Runtime.PreviewCommand(new BattleCommand { CommandKind = BattleCommandKind.BonusStep,
            unit_id = f.Actor.unit_id, target_coord = new(3, 4) }).allowed,
            "A later target displacement does not change the frozen away direction.");
        var blocker = BattleTestFixture.BuildUnit("bonus_step_blocker", "enemy", new(3, 4), currentHp: 100);
        BonusStepRuntimeFixture.EnsureCombatAttributes(blocker);
        f.State.SetUnit(blocker);
        f.Runtime.GetGridService().PlaceUnit(f.State, blocker, new(3, 4));
        var preview = f.Runtime.PreviewCommand(new BattleCommand { CommandKind = BattleCommandKind.BonusStep,
            unit_id = f.Actor.unit_id, target_coord = new(3, 4) });
        _test.True(preview.allowed, "A blocked second cell retains the first reachable step.");
        _test.Eq(preview.resolved_anchor_coord, new Vector2I(4, 4), "Preview publishes the reachable endpoint.");
        f.Step(new(3, 4));
        _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(4, 4), "The second-cell obstacle stops movement after its first step.");
        _test.True(f.State.BonusStep == null, "Partial movement still consumes the opportunity.");
    }
    private void CloneAndAiReadOnly()
    {
        using var f = new BonusStepRuntimeFixture(); f.Hit();
        var clone = BattleDetachedPreviewState.Create(f.State).State;
        _test.True(clone.BonusStep != null && !ReferenceEquals(clone.BonusStep, f.State.BonusStep),
            "Detached previews own an independent typed opportunity.");
        _test.True(
            clone.ObjectiveRuntimeState != null
            && !ReferenceEquals(clone.ObjectiveRuntimeState, f.State.ObjectiveRuntimeState),
            "Detached previews own an independent ObjectiveRuntimeState clone."
        );
        clone.ClearBonusStep();
        _test.True(f.State.BonusStep != null, "Clearing a detached opportunity does not mutate the live stage.");
        int nonce = f.State.attack_roll_nonce;
        var usage = f.State.CaptureEquipmentPeriodUses().ToArray();
        for (int i = 0; i < 3; i++)
        {
            var command = f.Runtime.ChooseBonusStepCommand(f.Actor);
            _test.True(command != null && f.Runtime.PreviewCommand(command).allowed, "AI selects from canonical step/skip candidates at zero AP.");
        }
        _test.Eq(f.State.attack_roll_nonce, nonce, "AI candidate queries do not consume production hit RNG.");
        _test.True(usage.SequenceEqual(f.State.CaptureEquipmentPeriodUses()), "AI queries do not spend another cooldown allowance.");
        using var adapter = new BattleHudAdapter(); adapter.SetupRuntimeContext(f.HudContext());
        var hud = adapter.BuildSnapshot(f.State, f.Actor.GetAnchorCoord(), "", "", "", Array.Empty<Vector2I>(), 0,
            Array.Empty<StringName>(), "", "沙漠之蝎", null);
        _test.True(hud.CommandDock.BonusStep?.Choosing == true, "Typed HUD exposes the exclusive zero-AP selection.");
        _test.True(hud.CommandDock.BonusStep.Choices.Any(c => c.Allowed), "HUD choices use canonical legal endpoints.");
    }
    private void MissAndLostSource()
    {
        using (var f = new BonusStepRuntimeFixture())
        {
            BattleTestFixture.ConfigureHitResolverForTests(f.Runtime, new FixedMissResolver());
            f.Hit();
            _test.True(f.State.BonusStep == null, "A real miss grants no step.");
            _test.False(f.State.CaptureEquipmentPeriodUses().Any(u => u.CooldownUntilTu == 60),
                "A miss cannot start the step's sixty-TU cooldown.");
        }
        using (var f = new BonusStepRuntimeFixture())
        {
            f.Hit();
            f.Actor.SetStatusEffect(new BattleStatusEffectState { status_id = "rooted", stacks = 1, duration = 60 });
            _test.False(f.Runtime.PreviewCommand(new BattleCommand { CommandKind = BattleCommandKind.BonusStep,
                unit_id = f.Actor.unit_id, target_coord = new(4, 4) }).allowed, "Movement control also blocks free steps.");
            f.Actor.EraseStatusEffect("rooted");
            f.Actor.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
            f.Step(new(4, 4));
            _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(5, 4), "Losing the bound source cancels the pending step.");
            _test.True(f.State.BonusStep == null, "A lost anchor cannot retain the opportunity.");
        }
    }
    private void TerrainStopsAndFirstStepConsumption()
    {
        using (var f = new BonusStepRuntimeFixture())
        {
            f.Hit();
            var smokeDefinition = f.State.BonusStep.Definition;
            AddStop(f, new(4, 4), recheck: false);
            f.Runtime._terrain_effect_system.ConfigureMovementContactSaveRollOverridesForTests(new[] { 1 });
            var preview = f.Runtime.PreviewCommand(new BattleCommand { CommandKind = BattleCommandKind.BonusStep,
                unit_id = f.Actor.unit_id, target_coord = new(3, 4) });
            _test.True(preview.BonusStepPath?.Endpoints.Any(e => e.Coord == new Vector2I(4, 4)) == true,
                "Canonical preview exposes the first-cell stop branch before the requested second cell.");
            f.Step(new(3, 4));
            _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(4, 4), "Failed terrain save stops actual walking at the first cell.");
            _test.True(f.State.BonusStep == null, "A terrain-interrupted real first step consumes the opportunity.");
            AssertLandingSmoke(f, new(4, 4), smokeDefinition);
        }
        using (var f = new BonusStepRuntimeFixture())
        {
            f.Hit(); AddStop(f, new(5, 4), recheck: true);
            f.Runtime._terrain_effect_system.ConfigureMovementContactSaveRollOverridesForTests(new[] { 1 });
            f.Step(new(3, 4));
            _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(5, 4), "A failed starting-inside save stops before the first step.");
            _test.True(f.State.BonusStep != null, "No actual step preserves the pending opportunity.");
            _test.Eq(f.State.PhaseKind, BattlePhaseKind.ChoosingBonusStep, "The exclusive stage remains available for move or skip.");
        }
    }
    private static void AddStop(BonusStepRuntimeFixture f, Vector2I coord, bool recheck) =>
        f.State.GetCell(coord).timed_terrain_effects.Add(new BattleTerrainEffectState
        {
            field_instance_id = "bonus_step_tripwire", effect_id = "bonus_step_tripwire", effect_type = "terrain_effect",
            source_unit_id = f.Enemy.unit_id, target_team_filter = "enemy", remaining_tu = 120,
            terrain_contact_mode = "interrupt_movement_on_failed_save", terrain_remaining_effective_triggers = 1,
            terrain_requires_ground_contact = true, terrain_recheck_from_inside = recheck,
            contact_save_dc = 99, contact_save_ability = "agility", contact_save_tag = "movement",
        });
    private void PreparationBadgeLedgerTransfer()
    {
        using var f = new BonusStepRuntimeFixture(); f.Begin(3);
        var entry = f.Entry(f.Actor, "equipment_scorpion_prepare");
        var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(f.Actor, f.Actor, entry, entry.EntryRef.SkillId);
        _test.True(f.Runtime.PreviewCommand(command).allowed, "The actual ten-piece preparation command is available.");
        using (var batch = f.Runtime.IssueCommand(command)) { }
        var owner = BattleEquipmentUsageOwnerKey.EquipmentInstance(entry.EntryRef.SourceEquipmentInstanceId);
        _test.Eq(entry.EntryRef.SourceEquipmentInstanceId, new StringName("bonus-step:acc_desert_scorpion_badge"),
            "The preparation uses the original badge instance as its stable anchor.");
        var usageId = EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(entry);
        _test.Eq(f.State.GetEquipmentPeriodUses(owner, usageId), 1, "Preparation consumes the stable badge-instance battle ledger.");
        _test.Eq(f.State.GetEquipmentPeriodCooldownRemainingTu(owner, usageId, 0), 120,
            "The authored skill cooldown also commits to the stable badge-instance ledger.");
        var equipment = f.Actor.GetEquipmentView().DuplicateState();
        f.Actor.SetEquipmentView(new EquipmentState()); f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor);
        f.Actor.SetEquipmentView(equipment); f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor);
        f.Actor.EraseStatusEffect("scorpion_prepared"); f.Actor.SetCooldownTyped("equipment_scorpion_prepare", 0);
        var restored = f.Entry(f.Actor, "equipment_scorpion_prepare");
        _test.Eq(f.State.GetEquipmentPeriodUses(owner, usageId), 1, "Unequip and re-equip cannot refill preparation uses.");
        _test.Eq(EquipmentAbilityUsageRuntime.GetPerBattleCooldownRemainingTu(f.Actor, restored, f.State), 120,
            "Re-equipping reads cooldown from the same anchor even after the unit skill clock is cleared.");
        var recipient = f.Actor.clone(); recipient.unit_id = "bonus_step_recipient";
        recipient.SetAnchorCoord(new(2, 2)); recipient.EraseStatusEffect("scorpion_prepared");
        recipient.SetCooldownTyped("equipment_scorpion_prepare", 0);
        f.Actor.SetEquipmentView(new EquipmentState()); f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor);
        f.State.SetUnit(recipient); f.Runtime.GetGridService().PlaceUnit(f.State, recipient, new(2, 2));
        f.State.ally_unit_ids.Add(recipient.unit_id); f.State.active_unit_id = recipient.unit_id;
        f.State.PhaseKind = BattlePhaseKind.UnitActing;
        var transferred = f.Entry(recipient, "equipment_scorpion_prepare");
        _test.Eq(transferred.EntryRef.SourceEquipmentInstanceId, entry.EntryRef.SourceEquipmentInstanceId,
            "The recipient holds the original stable badge instance.");
        _test.Eq(EquipmentAbilityUsageRuntime.GetPerBattleCooldownRemainingTu(recipient, transferred, f.State), 120,
            "A new holder cannot bypass the badge's existing cooldown.");
        _test.Eq(f.State.GetEquipmentPeriodUses(owner, usageId), 1, "Holder transfer retains the original battle allowance.");
    }
    private void ScopedOpportunityImmunity()
    {
        using var f = new BonusStepRuntimeFixture(9);
        f.Enemy.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped", weapon_item_id = "bonus_step_threat_spear", weapon_instance_id = "bonus_step_threat_spear",
            weapon_profile_type_id = "spear", weapon_range_type = "melee", weapon_family = "spear",
            weapon_current_grip = "one_handed", weapon_attack_range = 2,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 4, flat_bonus = 40 },
            weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_pierce",
        });
        WeaponAbilityCommandTestSupport.PrimeBasicAttack(f.Enemy);
        f.Hit(); f.Step(new(3, 4));
        _test.True(f.Enemy.EquipmentStealthState.OpportunityAvailable,
            "Only this bonus step crosses a two-cell melee threat without spending the enemy opportunity.");
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Actor, new(4, 4));
        int hpBefore = f.Actor.GetCurrentHp();
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(f.Runtime, batch, () =>
            f.Runtime._movement_service.MoveUnitAlongValidatedPathTyped(f.Actor,
                new[] { new Vector2I(4, 4), new Vector2I(3, 4) }, new(3, 4), batch));
        _test.False(f.Enemy.EquipmentStealthState.OpportunityAvailable,
            "A later ordinary walk is no longer protected by the prior step's temporary exemption.");
        _test.True(f.Actor.GetCurrentHp() < hpBefore, "The later ordinary departure resolves the enemy's canonical opportunity attack.");
    }
    private void AssertLandingSmoke(BonusStepRuntimeFixture f, Vector2I endpoint, EquipmentBonusStepDefinition definition)
    {
        var fields = f.Actor.ConcealmentState.SmokeFields.Where(field => field.CreatorUnitId == f.Actor.unit_id
            && field.SmokeGroupId == definition.SmokeGroupId && field.SmokeSubgroupId == definition.SmokeSubgroupId).ToArray();
        _test.Eq(fields.Length, 1, "The actual concealment owner contains exactly one retreat smoke field for this creator/subgroup.");
        if (fields.Length != 1) return;
        var expectedCells = f.State.Cells().Where(cell => BattleGridDistanceService.GetDistance(endpoint, cell.coord) <= definition.SmokeRadius
            && BattleObservationRules.HasClearCellPath(f.State, f.Runtime.GetGridService(), endpoint, cell.coord, blockBarriers: true))
            .Select(cell => cell.coord).ToHashSet();
        _test.True(expectedCells.SetEquals(fields[0].Cells), "Retreat smoke coverage is centered on the actual walking endpoint, including terrain interruption.");
        _test.Eq(fields[0].ExpiresAtTu, (f.State.timeline?.current_tu ?? 0) + definition.SmokeDurationTu,
            "The winning source package supplies the complete landing-smoke lifetime.");
    }
}
