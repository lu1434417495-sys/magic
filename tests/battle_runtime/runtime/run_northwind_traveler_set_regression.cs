using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_northwind_traveler_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "northwind_traveler_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            TestOptionalStatusListImport();
            TestFreedomSchema(content);
            TestMembersAndThresholds(content);
            TestWindBladeAndRing(content);
            TestPreparationAndProtection(content);
            TestActiveMovement(content);
            TestCleanseAndUsage(content);
            TestTeamFreedom(content);
            TestSourceBoundDefenseEndsBeforeReactionRootSettles(content);
            TestFatalDamageImmediatelyRevokesDefense(content);
            TestDetachedFatalDamageRevokesOnlyDetachedDefense(content);
            TestDefenseSourceObservationAndEquipmentLoss(content);
            TestSourceLossPreservesOtherSourceInSameGroup(content);
            TestDefenseRevocationPreservesGrantedLockedMovement(content);
            TestUnboundSnapshotLifetime(content);
            TestEscortAndDeparture(content);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Northwind Traveler production set regression")); }
    }

    private void TestOptionalStatusListImport()
    {
        const string pack = """
            {"pack_id":"schema.optional_lists","schema_version":1,"load_order":1,"bindings":[
            {"binding_id":"binding.optional_lists","trait_id":"trait.optional_lists","override_mode":"add",
            "required_trait_categories":["equipment_ability"],
            "defense_profiles":[{"profile_id":"optional_lists","replacement_group_id":"optional_lists",
            "kind":"temporary_ally_defense","payload":{"activation_skill_id":"skill.optional_lists",
            "status_id":"optional_lists","radius":1,"duration_tu":120,"armor_class_bonus":1,
            "forced_move_immune":false,"shove_only":false__LISTS__}}]}]}
            """;
        foreach (string lists in new[] { "", ",\"clear_status_ids\":[]", ",\"status_immunity_ids\":[]",
            ",\"clear_status_ids\":null", ",\"status_immunity_ids\":null" })
        {
            var result = EquipmentAbilityJsonImportParser.Parse(
                new JsonContentEntryContext("equipment_abilities", "", "<northwind-optional-lists>", ""),
                pack.Replace("__LISTS__", lists));
            bool expected = !lists.Contains("null", StringComparison.Ordinal);
            _test.Eq(result.HasValue, expected,
                "omitted status lists must import empty while authored null remains invalid: " + lists
                + "; diagnostics: " + string.Join(" | ", result.Diagnostics));
            if (result.HasValue)
            {
                var profile = (EquipmentTemporaryAllyDefenseImportModel)result.Value.bindings[0].defense_profiles[0];
                _test.Eq(profile.clear_status_ids.Count, 0, "omitted clear list should import the current schema empty default");
                _test.Eq(profile.status_immunity_ids.Count, 0, "omitted immunity list should import the current schema empty default");
                _test.False(profile.source_bound, "omitted source_bound should preserve independent snapshot lifetime");
            }
        }
    }

    private void TestFreedomSchema(ContentSnapshot content)
    {
        foreach (string fault in new[] { "valid_clear", "valid_timed", "unknown_status", "zero_duration_buff", "duplicate_status", "duration_without_buff" })
        {
            var profile = new EquipmentTemporaryAllyDefenseImportModel
            {
                profile_id = "schema_northwind", replacement_group_id = "schema_northwind",
                activation_skill_id = "gear_set_northwind_break_free", status_id = "schema_northwind",
                radius = 0, include_source = true,
                duration_tu = fault is "valid_timed" or "duration_without_buff" ? 240 : 0,
                movement_capacity_bonus = fault is "valid_timed" or "zero_duration_buff" ? 1 : 0,
                clear_status_ids = fault == "unknown_status" ? new[] { "northwind_unknown_control" }
                    : fault == "duplicate_status" ? new[] { "rooted", "rooted" } : new[] { "rooted" },
            };
            var binding = new EquipmentAbilityBindingImportModel
            {
                binding_id = "binding.schema.northwind", trait_id = "gear_set.northwind_traveler.3.bonus",
                override_mode = "add", allowed_source_kinds = new[] { "gear_set_threshold" },
                required_trait_categories = new[] { "equipment_ability" },
                defense_profiles = new EquipmentDefenseProfileImportModel[] { profile },
                granted_actions = new[] { new EquipmentGrantedActionImportModel
                {
                    granted_action_id = "grant.schema.northwind", granted_kind = "skill",
                    skill_id = "gear_set_northwind_break_free", skill_level = 1,
                    display_category = "equipment", display_priority = 1,
                } },
            };
            using var registry = new EquipmentAbilityContentRegistry();
            var result = registry.Rebuild(new[] { new EquipmentAbilityContentPackImportModel
            {
                pack_id = "pack.schema.northwind", schema_version = 1, load_order = 1,
                bindings = new[] { binding },
            } }, new EquipmentAbilityContentValidationContext
            {
                KnownTraitIds = content.Traits.Keys.ToHashSet(), KnownSkillDefinitions = content.Skills,
                KnownStatusIds = EquipmentAbilityStatusDeclarationCatalog.CollectExternalStatusDeclarations(content.Traits.Values, content.Skills.Values),
            });
            _test.Eq(result.Success, fault is "valid_clear" or "valid_timed",
                $"temporary defense schema should fail closed for {fault}: {string.Join(" | ", result.Errors)}");
        }
    }

    private void TestMembersAndThresholds(ContentSnapshot content)
    {
        _test.True(content.GearSets.TryGetValue(SetId, out var set), "production snapshot should contain Northwind Traveler");
        if (set == null) return;
        _test.Eq(set.MemberItemIds.Count, 10, "set should publish ten members");
        _test.Eq(set.MemberItemIds.Distinct().Count(), 10, "members must be distinct");
        _test.True(set.Thresholds.Select(t => t.RequiredPieceCount).SequenceEqual(new[] { 2, 3, 6, 9, 10 }),
            "threshold progression should be 2/3/6/9/10");
        _test.Eq(set.MemberItemIds.Sum(id => content.Items[id].BuyPrice), 114000, "ten prices should retain their budget");
        _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "acquisition should use rank 12");
        var equipment = new EquipmentState();
        for (int i = 0; i < set.MemberItemIds.Count; i++)
        {
            StringName id = set.MemberItemIds[i];
            ItemDefinition item = content.Items[id];
            StringName slot = item.GetEquipmentSlotIdsTyped()[0];
            _test.True(equipment.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                EquipmentInstanceState.CreateInstance(id, "northwind_threshold:" + id)), "member should equip in its authored slot");
            var summary = GearSetEvaluationService.Evaluate(equipment, content.Items, content.GearSets)
                .ActiveSets.Single(s => s.GearSetId == SetId);
            _test.Eq(summary.EquippedPieceCount, i + 1, "each distinct intact member should count once");
            foreach (var threshold in summary.Thresholds)
                _test.Eq(threshold.IsActive, i + 1 >= threshold.RequiredPieceCount,
                    "threshold should activate exactly at its authored piece count");
        }
        equipment.GetEquippedInstance("head").current_durability = 0;
        var broken = GearSetEvaluationService.Evaluate(equipment, content.Items, content.GearSets)
            .ActiveSets.Single(s => s.GearSetId == SetId);
        _test.Eq(broken.EquippedPieceCount, 9, "broken member should stop counting");
        _test.False(broken.Thresholds.Single(t => t.RequiredPieceCount == 10).IsActive, "broken member should deactivate ten pieces");
        using var f = new CombatFixture(content);
        _test.Eq(f.Actor.GetMovePointCapacity(), 4, "shoe +1 and two-piece +2 must share a maximum group");
        _test.Eq(f.Actor.GetSaveBonusByAbilityTyped("agility"), 2, "ring save bonus must follow saving ability rather than effect save tag");
        foreach (StringName terrain in new StringName[] { "snow", "mud", "shallow_water" })
        {
            f.State.GetCell(new(4, 4)).SetBaseTerrain(terrain);
            _test.Eq(f.Runtime._movement_service.GetMoveCostForUnitStep(f.Actor, new(5, 4), new(4, 4)), 1,
                "two-piece terrain exemption should reach the production movement cost consumer");
        }
        AddStatus(f.Actor, "slow");
        _test.True(f.Runtime._movement_service.GetMoveCostForUnitStep(f.Actor, new(5, 4), new(4, 4)) > 1,
            "terrain exemption must preserve the independent slow surcharge");
        f.Actor.EraseStatusEffect("slow");
        f.State.GetCell(new(4, 4)).SetBaseTerrain("land");
        foreach (int level in new[] { 1, 5, 10, 12, 17, 20 })
        {
            f.Actor.CharacterLevel = level;
            _test.True(f.Entries().Any(e => e.EntryRef.SkillId == new StringName("gear_set_northwind_freedom")),
                $"equipment action should be projected at character level {level}, independently of acquisition rank");
        }
        f.Remove("badge");
        _test.False(f.Entries().Any(e => e.EntryRef.SkillId == new StringName("gear_set_northwind_freedom")),
            "removing mandatory badge should remove full-set action");
        _test.True(f.Entries().Any(e => e.EntryRef.SkillId == new StringName("gear_set_northwind_step")),
            "nine-piece action should remain available at nine pieces");
    }

    private void TestWindBladeAndRing(ContentSnapshot content)
    {
        using (var f = new CombatFixture(content))
        {
            var command = f.Unit("equipment_northwind_wind_blade", f.Enemy);
            for (int i = 0; i < 3; i++)
            {
                f.Begin();
                long activation = f.State.PredeterminedRolls.BeginNormalActivation(f.Actor.unit_id);
                var option = new BattlePredeterminedRollOption("fixed:northwind_blade", "blade save", 1, true, "", true)
                    { Range = 8, DurationTu = 360, RemainingUses = 1 };
                _test.True(BattlePredeterminedRollRules.TryAssign(f.State, f.Actor, f.Enemy,
                    new(option.OptionId, PredeterminedCheckKind.SavingThrow), activation, option, "", "", "", 0, null, out _),
                    "fixture should fix the blade save to natural one");
                AssertPreviewPure(f, command);
                int hp = f.Enemy.GetCurrentHp();
                using (f.Runtime.IssueCommand(command)) { }
                _test.Eq(hp - f.Enemy.GetCurrentHp(), 18, "failed-save blade should execute fixed maximum 3D6 without weapon frost burst");
            }
            f.Begin();
            _test.False(f.Runtime.PreviewCommand(command).allowed, "daily blade budget must reject a fourth use");
            f.CycleEquipment();
            _test.False(f.Runtime.PreviewCommand(command).allowed, "unequip/re-equip must not refund daily uses");
        }
        using (var f = new CombatFixture(content))
        {
            var attack = WeaponAbilityCommandTestSupport.BuildBasicAttackCommand(f.Actor, f.Enemy);
            for (int i = 0; i < 4; i++)
            {
                f.Begin();
                attack.SetEquipmentMeleeAugment("", "northwind_ring_frost", 1);
                if (i == 3)
                {
                    _test.False(f.Runtime.PreviewCommand(attack).allowed, "fourth explicitly selected frost segment should be unavailable");
                    attack.SetEquipmentMeleeAugment("", "", 0);
                }
                AssertPreviewPure(f, attack);
                int hp = f.Enemy.GetCurrentHp();
                using (f.Runtime.IssueCommand(attack)) { }
                _test.Eq(hp - f.Enemy.GetCurrentHp(), i < 3 ? 10 : 4,
                    "ring should add one 1D6 freeze packet for exactly three melee hits per battle");
            }
            f.CycleEquipment(); f.Begin();
            attack.SetEquipmentMeleeAugment("", "northwind_ring_frost", 1);
            _test.False(f.Runtime.PreviewCommand(attack).allowed, "re-equipping ring must not refund its selected burst allowance");
            attack.SetEquipmentMeleeAugment("", "", 0);
            int after = f.Enemy.GetCurrentHp();
            using (f.Runtime.IssueCommand(attack)) { }
            _test.Eq(after - f.Enemy.GetCurrentHp(), 4, "reprojection must not refill the spent frost ring budget");
        }
    }

    private void TestPreparationAndProtection(ContentSnapshot content)
    {
        using (var f = new CombatFixture(content))
        {
            int move = f.Actor.GetCurrentMovePoints();
            var tailwind = f.Unit("equipment_northwind_tailwind", f.Actor);
            AssertPreviewPure(f, tailwind);
            using (f.Runtime.IssueCommand(tailwind)) { }
            _test.Eq(f.Actor.GetCurrentMovePoints(), move, "preparation must not refill current move points");
            _test.Eq(f.Actor.GetMovePointCapacity(), 4, "preparation must wait for a normal activation");
            _test.True(f.Actor.HasTakenActionThisTurnTyped(), "preparation must retain the ordinary action movement lock");
            f.Runtime.OnEquipmentActivationEnded(f.Actor); f.Begin();
            _test.Eq(f.Actor.GetMovePointCapacity(), 5, "next normal activation should receive exactly +1 prepared capacity");
            f.Runtime.OnEquipmentActivationEnded(f.Actor); f.Begin();
            _test.Eq(f.Actor.GetMovePointCapacity(), 4, "preparation should be consumed after one normal activation");
            _test.False(f.Runtime.PreviewCommand(tailwind).allowed, "shoe action must remain spent for the battle");
        }
        using (var f = new CombatFixture(content))
        {
            var guard = f.Unit("equipment_northwind_ice_guard", f.Ally);
            AssertPreviewPure(f, guard);
            int now = f.State.timeline.current_tu;
            using (f.Runtime.IssueCommand(guard)) { }
            var hp = f.Ally.GetTemporaryHitPointStateTyped(now);
            _test.Eq(hp.Remaining, 30, "guard should grant fifteen percent of the selected ally's 200 maximum HP");
            _test.Eq(hp.ExpiresTu, now + 120, "guard temporary HP should expire at an absolute TU");
            _test.Eq(f.Actor.GetTemporaryHitPointStateTyped(now).Remaining, 0, "selected-target protection must not give the caster temporary HP");
            _test.Eq(f.Ally.GetStatusEffect("northwind_ice_guard")?.armor_class_bonus_per_stack ?? 0, 2,
                "selected ally should receive AC +2 through the actual equipment action");
            f.Remove("necklace");
            _test.False(f.Ally.HasStatusEffect("northwind_ice_guard"), "removing necklace must clear its sourced AC contribution");
            _test.Eq(f.Ally.GetTemporaryHitPointStateTyped(now).Remaining, 0, "removing necklace must clear sourced temporary HP");
        }
    }

    private void TestActiveMovement(ContentSnapshot content)
    {
        using (var f = new CombatFixture(content))
        {
            var retreat = f.Unit("gear_set_northwind_following_step", f.Enemy);
            retreat.source_retreat_direction = Vector2I.Left;
            int moves = f.Actor.GetCurrentMovePoints();
            var preview = f.Runtime.PreviewCommand(retreat);
            _test.True(preview?.allowed == true, "six-piece retreat should be a real legal granted command");
            _test.Eq(preview?.SourceRetreatPathTyped.Count ?? 0, 4, "retreat preview should include origin plus three steps");
            AssertPreviewPure(f, retreat);
            using (f.Runtime.IssueCommand(retreat)) { }
            _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(2, 4), "retreat should commit three canonical ground steps");
            _test.Eq(f.Actor.GetCurrentMovePoints(), moves, "retreat must not charge ordinary movement points");
            _test.Eq(f.Actor.GetCurrentAp(), 5, "retreat should charge one AP");
        }
        using (var f = new CombatFixture(content))
        {
            var blink = f.Ground("gear_set_northwind_step", new(5, 1));
            AssertPreviewPure(f, blink);
            using (f.Runtime.IssueCommand(blink)) { }
            _test.Eq(f.Actor.GetAnchorCoord(), new Vector2I(5, 1), "nine-piece active blink should commit the selected legal landing");
            f.Begin();
            var second = f.Ground("gear_set_northwind_step", new(5, 4));
            using (f.Runtime.IssueCommand(second)) { }
            f.Begin();
            _test.False(f.Runtime.PreviewCommand(blink).allowed, "third active blink must be rejected by the battle set budget");
            f.CycleEquipment(); f.Begin();
            _test.False(f.Runtime.PreviewCommand(blink).allowed, "cycling source anchors must not refund the two blinks");
        }
    }

    private void TestCleanseAndUsage(ContentSnapshot content)
    {
        using (var protectedFixture = new CombatFixture(content))
        {
            protectedFixture.Actor.SetStatusEffect(new BattleStatusEffectState
                { status_id = "rooted", source_unit_id = "northwind_enemy", duration = 300, stacks = 1, undispellable = true });
            AddStatus(protectedFixture.Actor, "slow");
            var cleanseProtected = protectedFixture.Unit("gear_set_northwind_break_free", protectedFixture.Actor);
            AssertPreviewPure(protectedFixture, cleanseProtected);
            using (protectedFixture.Runtime.IssueCommand(cleanseProtected)) { }
            _test.True(protectedFixture.Actor.HasStatusEffect("rooted"), "active cleanse must preserve protected rooted contribution");
            _test.False(protectedFixture.Actor.HasStatusEffect("slow"), "protected rooted must not prevent cleansing the separate slow status");
        }
        using var f = new CombatFixture(content);
        var cleanse = f.Unit("gear_set_northwind_break_free", f.Actor);
        for (int i = 0; i < 2; i++)
        {
            f.Begin();
            AddStatus(f.Actor, "rooted"); AddStatus(f.Actor, "pinned"); AddStatus(f.Actor, "slow");
            AddStatus(f.Actor, "frightened");
            AssertPreviewPure(f, cleanse);
            using (f.Runtime.IssueCommand(cleanse)) { }
            foreach (StringName status in new StringName[] { "rooted", "pinned", "slow" })
                _test.False(f.Actor.HasStatusEffect(status), "active cleanse should remove the exact movement controls");
            _test.True(f.Actor.HasStatusEffect("frightened"), "cleanse must preserve unrelated control");
        }
        f.Begin(); AddStatus(f.Actor, "rooted");
        _test.False(f.Runtime.PreviewCommand(cleanse).allowed, "third cleanse must be rejected");
        f.CycleEquipment(); f.Begin();
        _test.False(f.Runtime.PreviewCommand(cleanse).allowed, "cycling equipment must not refund the set battle budget");
        _test.True(f.Actor.HasStatusEffect("rooted"), "rejected cleanse must leave control intact");
    }

    private void TestTeamFreedom(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        AddStatus(f.Actor, "rooted"); AddStatus(f.Ally, "slow");
        var freedom = f.Unit("gear_set_northwind_freedom", f.Actor);
        int actorMove = f.Actor.GetCurrentMovePoints(); int allyMove = f.Ally.GetCurrentMovePoints();
        BattleEquipmentDefenseRuntime.OnGrantedSkill(new BattleEquipmentAbilityGrantedSkillUsedContext
        {
            SourceUnit = f.Actor, TargetUnit = f.Actor, BattleState = f.State, IsPreview = true,
            BindingId = "binding.gear_set.northwind_traveler.10.bonus", SkillId = "gear_set_northwind_freedom",
        }, f.Runtime.GetGridService());
        _test.True(f.Actor.HasStatusEffect("rooted"), "non-detached preview must not cleanse live caster");
        _test.Eq(f.Actor.EquipmentDefenseState.TimedGrants.Count, 0, "non-detached preview must not create a live grant");
        AssertPreviewPure(f, freedom);
        using (f.Runtime.IssueCommand(freedom)) { }
        _test.True(f.Ally.EquipmentDefenseState.TimedGrants.Values
            .Single(g => g.StatusId == new StringName("northwind_freedom")).SourceBound,
            "production freedom must opt into source-bound grant lifetime");
        _test.False(f.Actor.HasStatusEffect("rooted"), "freedom must cleanse caster");
        _test.False(f.Ally.HasStatusEffect("slow"), "freedom must cleanse snapshot ally");
        _test.Eq(f.Actor.GetMovePointCapacity(), 5, "freedom adds one capacity over the normal four");
        _test.Eq(f.Ally.GetMovePointCapacity(), 3, "freedom adds one capacity to the ordinary ally");
        _test.Eq(f.Actor.GetCurrentMovePoints(), actorMove, "freedom must not refill caster movement");
        _test.Eq(f.Ally.GetCurrentMovePoints(), allyMove, "freedom must not refill ally movement");
        foreach (StringName status in new StringName[] { "rooted", "pinned", "slow" })
        {
            var effect = TestSkillDefinitionProjection.BuildEffect("status", statusId: status, durationTu: 60);
            _test.False(BattleStatusApplicationRules.CanApply(f.Actor, effect), "caster exact status immunity should use canonical application rules");
            _test.False(BattleStatusApplicationRules.CanApply(f.Ally, effect), "ally exact status immunity should use canonical application rules");
            _test.True(BattleStatusApplicationRules.CanApply(f.FarAlly, effect), "out-of-range allies must not receive freedom");
        }
        _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Actor), "freedom should grant caster canonical opportunity immunity");
        _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally), "freedom should grant ally canonical opportunity immunity");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.FarAlly), "freedom should not grant out-of-range opportunity immunity");
        var stun = TestSkillDefinitionProjection.BuildEffect("status", statusId: "stunned", durationTu: 60);
        _test.True(BattleStatusApplicationRules.CanApply(f.Actor, stun), "freedom must not grant blanket control immunity");
        BattleUnitState detached = f.Ally.DuplicateForPreview();
        detached.EquipmentDefenseState.TimedGrants.Clear();
        _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally), "detached clone grant removal must not mutate live ally");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(detached), "detached clone should own its mutable grant collection");
        f.Ally.SetAnchorCoord(new(1, 1)); f.FarAlly.SetAnchorCoord(new(5, 5));
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(f.Ally.GetMovePointCapacity(), 3, "snapshot recipient keeps freedom after leaving radius");
        _test.Eq(f.FarAlly.GetMovePointCapacity(), 2, "later entrants must not receive the snapshot buff");
        EquipmentState full = f.Actor.GetEquipmentView().DuplicateState();
        IReadOnlyList<StringName> sourceLossChanged = f.Remove("head");
        _test.True(sourceLossChanged.Contains(f.Ally.unit_id),
            "equipment projection refresh must return the remote recipient changed by source loss");
        _test.Eq(f.Actor.GetMovePointCapacity(), 4, "losing ten pieces must remove caster freedom contribution");
        _test.Eq(f.Ally.GetMovePointCapacity(), 2, "losing ten pieces must remove remote recipient contribution");
        var root = TestSkillDefinitionProjection.BuildEffect("status", statusId: "rooted", durationTu: 60);
        _test.True(BattleStatusApplicationRules.CanApply(f.Ally, root), "source removal must clear precise status immunity");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally), "source loss should remove opportunity immunity");
        f.Actor.SetEquipmentView(full); f.Runtime._unit_factory.RefreshEquipmentProjection(f.Actor);
        f.Runtime.ReconcileEquipmentTemporalState(); f.Begin();
        _test.False(f.Runtime.PreviewCommand(freedom).allowed, "full re-equip must not refund the spent daily freedom budget");
    }

    private void TestEscortAndDeparture(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        AddStatus(f.Ally, "pinned");
        var escort = f.Unit("equipment_northwind_wolf_escort", f.Ally);
        int ap = f.Actor.GetCurrentAp();
        _test.False(f.Runtime.PreviewCommand(f.Unit("equipment_northwind_wolf_escort", f.Actor)).allowed,
            "escort should reject self target when include_source is false");
        _test.Eq(f.Actor.GetCurrentAp(), ap, "rejected self-target preview must not consume AP");
        int moves = f.Ally.GetCurrentMovePoints();
        AssertPreviewPure(f, escort);
        using (f.Runtime.IssueCommand(escort)) { }
        _test.True(f.Ally.EquipmentDefenseState.TimedGrants.Values
            .Single(g => g.StatusId == new StringName("northwind_wolf_escort")).SourceBound,
            "production escort must opt into source-bound grant lifetime");
        _test.False(f.Ally.HasStatusEffect("pinned"), "escort must cleanse the selected friend");
        _test.Eq(f.Ally.GetMovePointCapacity(), 5, "escort should grant selected ally temporary +3 capacity");
        _test.Eq(f.Actor.GetMovePointCapacity(), 4, "escort must not also buff caster");
        _test.Eq(f.Ally.GetCurrentMovePoints(), moves, "escort must not refill current movement");
        f.Begin();
        using (f.Runtime.IssueCommand(f.Unit("gear_set_northwind_freedom", f.Actor))) { }
        _test.Eq(f.Ally.GetMovePointCapacity(), 5, "escort +3 and freedom +1 should select highest in shared group");
        f.Begin();
        var signal = f.Unit("equipment_northwind_departure", f.Actor);
        using (f.Runtime.IssueCommand(signal)) { }
        _test.Eq(f.Actor.GetStatusEffect("northwind_departure_self")?.attack_roll_bonus ?? 0, 1,
            "signal should grant caster the stated attack benefit");
        _test.True(f.Ally.EquipmentDefenseState.TimedGrants.Values.Any(g => g.StatusId == new StringName("northwind_departure")),
            "signal should grant nearby ally a timed rally");
        f.State.timeline.current_tu += 120;
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(f.Ally.GetMovePointCapacity(), 3, "escort expires at 120 TU while 240 TU freedom remains");
        f.State.timeline.current_tu += 120;
        using var expiryBatch = new BattleEventBatch();
        BattleEquipmentDefenseRuntime.ExpireTimedGrants(f.State, expiryBatch);
        _test.Eq(f.Ally.GetMovePointCapacity(), 2,
            "expiry-only pass must immediately remove movement capacity at exact 240 TU");
        _test.True(expiryBatch.ChangedUnitIdsTyped.Contains(f.Ally.unit_id),
            "expiry-only pass must publish the remote recipient whose timed defense expired");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally), "expiry-only pass must remove opportunity immunity at exact 240 TU");
        var root = TestSkillDefinitionProjection.BuildEffect("status", statusId: "rooted", durationTu: 60);
        _test.True(BattleStatusApplicationRules.CanApply(f.Ally, root), "expiry-only pass must remove precise status immunity before timeline status phase");
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(f.Ally.GetMovePointCapacity(), 2, "freedom must expire at 240 TU");
    }

    private void TestSourceBoundDefenseEndsBeforeReactionRootSettles(ContentSnapshot content)
    {
        foreach (bool escort in new[] { false, true })
        foreach (bool summonRemoval in new[] { false, true })
        {
            using var f = new CombatFixture(content);
            StringName skillId = escort ? "equipment_northwind_wolf_escort" : "gear_set_northwind_freedom";
            using (f.Runtime.IssueCommand(f.Unit(skillId, escort ? f.Ally : f.Actor))) { }
            _test.Eq(f.Ally.GetMovePointCapacity(), escort ? 5 : 3,
                "production source-bound skill must grant the intended recipient movement capacity");
            var root = TestSkillDefinitionProjection.BuildEffect("status", statusId: "rooted", durationTu: 60);
            var context = DamageResolutionContext.Empty().WithBattleState(f.State);
            if (!escort)
            {
                f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Ally, new[] { root }, context);
                _test.False(f.Ally.HasStatusEffect("rooted"), "live freedom source must block actual status application");
                _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally),
                    "live freedom source must grant opportunity immunity before defeat");
            }
            using var batch = new BattleEventBatch();
            using var boundary = f.Runtime.BeginReactionBoundary(batch);
            RemoveDefenseSource(f, batch, summonRemoval);
            AssertSourceBoundDefenseRemoved(f, batch, root, context,
                summonRemoval ? "summon removal inside reaction root" : "defeat inside reaction root");
            boundary.Complete();
        }
        // Summon expiry/removal also runs without an existing attack root; its explicit
        // batch must receive remote recipient changes rather than relying on a current root.
        using (var f = new CombatFixture(content))
        {
            using (f.Runtime.IssueCommand(f.Unit("gear_set_northwind_freedom", f.Actor))) { }
            using var batch = new BattleEventBatch();
            RemoveDefenseSource(f, batch, summonRemoval: true);
            var root = TestSkillDefinitionProjection.BuildEffect("status", statusId: "rooted", durationTu: 60);
            AssertSourceBoundDefenseRemoved(f, batch, root, DamageResolutionContext.Empty().WithBattleState(f.State),
                "standalone summon removal");
        }
    }

    private static void RemoveDefenseSource(CombatFixture f, BattleEventBatch batch, bool summonRemoval)
    {
        if (summonRemoval)
        {
            f.Actor.SummonState.IsSummoned = true;
            f.Actor.SummonState.IsTemporary = true;
            f.Runtime.RemoveSummonedUnitFromBattle(f.Actor, batch);
        }
        else
        {
            f.Actor.MarkDead();
            f.Runtime.HandleUnitDefeatedByRuntimeEffect(f.Actor, f.Enemy, batch, "",
                new BattleDefeatHandlingOptions(collectLoot: false));
        }
    }

    private void TestFatalDamageImmediatelyRevokesDefense(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        using (f.Runtime.IssueCommand(f.Unit("gear_set_northwind_freedom", f.Actor))) { }
        using var batch = new BattleEventBatch();
        using var boundary = f.Runtime.BeginReactionBoundary(batch);
        var context = DamageResolutionContext.Empty().WithBattleState(f.State)
            .WithDamageApplicationHookContext(batch, BattleEffectOrigin.PlayerCommand());
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Actor, new[] { LethalSourceDamage() }, context);
        _test.False(f.Actor.IsAlive(), "canonical damage must actually kill the defense source");
        var root = TestSkillDefinitionProjection.BuildEffect("status", statusId: "rooted", durationTu: 60);
        AssertSourceBoundDefenseRemoved(f, batch, root, context,
            "fatal damage before the runtime defeat hook");
        boundary.Complete();
    }

    private void TestDetachedFatalDamageRevokesOnlyDetachedDefense(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        using (f.Runtime.IssueCommand(f.Unit("gear_set_northwind_freedom", f.Actor))) { }
        var mutationContext = new BattleAiContext
            { state = f.State, unit_state = f.Actor, grid_service = f.Runtime.GetGridService() };
        mutationContext.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition>(content.Skills));
        var before = BattleAiMutationSnapshot.Capture(mutationContext);
        var working = BattleDamagePreviewWorkingSet.CreateDetached(f.Enemy, f.Actor, f.State);
        using var batch = new BattleEventBatch();
        var context = DamageResolutionContext.Empty().WithBattleState(working.BattleState)
            .WithDamageApplicationHookContext(batch, BattleEffectOrigin.PlayerCommand());
        BattleDamagePreviewResult result = f.Runtime.GetDamageResolver()
            .PreviewDamageEffectOnWorkingSetTyped(working, LethalSourceDamage(), context);
        _test.True(result.StableLethal, "detached canonical damage preview must kill its source projection");
        var recipient = working.BattleState.GetUnit(f.Ally.unit_id);
        _test.Eq(recipient.GetMovePointCapacity(), 2,
            "fatal detached source must immediately remove detached recipient movement capacity");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(recipient),
            "fatal detached source must immediately remove detached opportunity immunity");
        var root = TestSkillDefinitionProjection.BuildEffect("status", statusId: "rooted", durationTu: 60);
        _test.True(BattleStatusApplicationRules.CanApply(recipient, root),
            "fatal detached source must remove detached precise status immunity");
        f.Runtime.GetDamageResolver().ResolveEffects(working.SourcePreview, recipient, new[] { root },
            context.WithDetachedPreviewMode());
        _test.True(recipient.HasStatusEffect("rooted"),
            "the next detached effect must actually apply rooted after source death");
        _test.Eq(before.CompareCurrentState(mutationContext).Count, 0,
            "detached fatal source cleanup and subsequent status must preserve all live battle state");
        _test.Eq(f.Ally.GetMovePointCapacity(), 3, "live freedom movement must survive detached source death");
        _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally),
            "live freedom opportunity immunity must survive detached source death");
    }

    private void TestDefenseSourceObservationAndEquipmentLoss(ContentSnapshot content)
    {
        foreach (bool removeFromRoster in new[] { true, false })
        {
            using var f = new CombatFixture(content);
            using (f.Runtime.IssueCommand(f.Unit("gear_set_northwind_freedom", f.Actor))) { }
            var detached = BattleDetachedPreviewState.Create(f.State);
            var source = detached.GetUnit(f.Actor.unit_id);
            var recipient = detached.GetUnit(f.Ally.unit_id);
            if (removeFromRoster)
                detached.State.RemoveUnit(source.unit_id);
            else
            {
                source.SetEquipmentView(new EquipmentState());
                f.Runtime._unit_factory.RefreshEquipmentProjection(source);
            }
            BattleEquipmentDefenseRuntime.Reconcile(detached.State,
                f.Runtime._equipment_ability_runtime_service, f.Runtime.GetGridService());
            _test.Eq(recipient.GetMovePointCapacity(), removeFromRoster ? 3 : 2,
                "observation cropping preserves known movement grants; visible source equipment loss revokes them");
            _test.Eq(BattleEquipmentDefenseRules.OpportunityImmune(recipient), removeFromRoster,
                "observation cropping preserves known immunity; visible source equipment loss revokes it");
            var root = TestSkillDefinitionProjection.BuildEffect("status", statusId: "rooted", durationTu: 60);
            f.Runtime.GetDamageResolver().ResolveEffects(detached.GetUnit(f.Enemy.unit_id), recipient, new[] { root },
                DamageResolutionContext.Empty().WithBattleState(detached.State).WithDetachedPreviewMode());
            _test.Eq(recipient.HasStatusEffect("rooted"), !removeFromRoster,
                "actual detached status application must distinguish missing observation from confirmed source loss");
            _test.Eq(f.Ally.GetMovePointCapacity(), 3, "detached source changes must preserve live movement capacity");
            _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally),
                "detached source changes must preserve live opportunity immunity");
        }
    }

    private void TestSourceLossPreservesOtherSourceInSameGroup(ContentSnapshot content)
    {
        using var f = new CombatFixture(content);
        using (f.Runtime.IssueCommand(f.Unit("gear_set_northwind_freedom", f.Actor))) { }
        // Retain a real member-backed equipment projection when admitting the second
        // source; an ordinary bare test ally has no member/template content to project.
        var secondSource = f.Actor.DuplicateForPreview();
        secondSource.unit_id = "northwind_second_source";
        secondSource.SetAnchorCoord(new(5, 6));
        BattleReactionBudgetRules.InitializeUnitForAdmission(f.State, secondSource);
        f.State.SetUnit(secondSource);
        f.State.ally_unit_ids.Add(secondSource.unit_id);
        _test.True(f.Runtime.GetGridService().PlaceUnit(f.State, secondSource, new(5, 6), true),
            "second member-backed defense source must be admitted on its legal tile");
        f.Runtime._unit_factory.RefreshEquipmentProjection(secondSource);
        f.Runtime.OnEquipmentTemporalGrantedSkill(new BattleEquipmentAbilityGrantedSkillUsedContext
        {
            SourceUnit = secondSource, TargetUnit = secondSource, BattleState = f.State,
            BindingId = "binding.gear_set.northwind_traveler.10.bonus", SkillId = "gear_set_northwind_freedom",
        });
        var survivingGrant = f.Ally.EquipmentDefenseState.TimedGrants.Single(g =>
            g.Value.SourceUnitId == secondSource.unit_id && g.Value.StatusId == new StringName("northwind_freedom"));
        f.Ally.EquipmentDefenseState.TimedGrants[survivingGrant.Key] = survivingGrant.Value with
        {
            SourceUnitId = secondSource.unit_id, MovementCapacityBonus = 2,
            OpportunityAttackImmunity = false, StatusImmunityIds = Array.Empty<StringName>(),
        };
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(f.Ally.GetMovePointCapacity(), 4, "same replacement group must select the strongest live capacity grant");
        _test.True(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally),
            "the first source still owns its distinct immunity contribution before death");
        using var batch = new BattleEventBatch();
        using var boundary = f.Runtime.BeginReactionBoundary(batch);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Actor, new[] { LethalSourceDamage() },
            DamageResolutionContext.Empty().WithBattleState(f.State)
                .WithDamageApplicationHookContext(batch, BattleEffectOrigin.PlayerCommand()));
        _test.False(f.Actor.IsAlive(), "first source must actually die in the shared-group scenario");
        _test.Eq(f.Ally.GetMovePointCapacity(), 4,
            "source death must preserve another living source's capacity in the same replacement group");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally),
            "surviving same-group capacity must not keep the dead source's distinct immunity");
        var root = TestSkillDefinitionProjection.BuildEffect("status", statusId: "rooted", durationTu: 60);
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Ally, new[] { root },
            DamageResolutionContext.Empty().WithBattleState(f.State));
        _test.True(f.Ally.HasStatusEffect("rooted"),
            "surviving same-group capacity must not block status after the immune source dies");
        boundary.Complete();
    }

    private void TestDefenseRevocationPreservesGrantedLockedMovement(ContentSnapshot content)
    {
        foreach (string loss in new[] { "death", "expiry", "equipment_loss" })
        {
            using var f = new CombatFixture(content);
            using (f.Runtime.IssueCommand(f.Unit("gear_set_northwind_freedom", f.Actor))) { }
            // Bonus free movement is allowed above ordinary capacity for this turn.
            f.Ally.SetCurrentMovePoints(7);
            f.Ally.GrantLockedMovePointsThisTurnTyped();
            _test.Eq(f.Ally.GetMovePointCapacity(), 3, "freedom must be active before revoking its capacity");
            using var batch = new BattleEventBatch();
            if (loss == "death")
                RemoveDefenseSource(f, batch, summonRemoval: false);
            else if (loss == "expiry")
            {
                f.State.timeline.current_tu += 240;
                BattleEquipmentDefenseRuntime.ExpireTimedGrants(f.State, batch);
            }
            else
                f.Remove("head");
            _test.Eq(f.Ally.GetMovePointCapacity(), 2, loss + " must revoke the temporary capacity");
            _test.Eq(f.Ally.GetCurrentMovePoints(), 7,
                loss + " must preserve separately granted over-capacity free movement");
            _test.True(f.Ally.CanUseLockedMovePointsThisTurnTyped(),
                loss + " must preserve permission to spend separately granted locked movement");
            f.Runtime.ReconcileEquipmentTemporalState();
            _test.Eq(f.Ally.GetCurrentMovePoints(), 7,
                loss + " reconciliation must also preserve separately granted over-capacity movement");
        }
    }

    private static CombatEffectDefinition LethalSourceDamage() => TestSkillDefinitionProjection.BuildEffect(
        "damage", effectTargetTeamFilter: "enemy", power: 10000, damageTag: "physical_slash");

    private void AssertSourceBoundDefenseRemoved(CombatFixture f, BattleEventBatch batch,
        CombatEffectDefinition root, DamageResolutionContext context, string path)
    {
        // Do not reconcile here: subsequent effects in this same root must already see
        // the source loss, before command/root completion can repair stale grants.
        _test.Eq(f.Ally.GetMovePointCapacity(), 2, path + " must immediately remove remote movement capacity");
        _test.False(BattleEquipmentDefenseRules.OpportunityImmune(f.Ally),
            path + " must immediately remove remote opportunity immunity");
        _test.True(BattleStatusApplicationRules.CanApply(f.Ally, root),
            path + " must immediately remove remote rooted immunity");
        _test.True(batch.ChangedUnitIdsTyped.Contains(f.Ally.unit_id),
            path + " must publish the surviving recipient as changed");
        f.Runtime.GetDamageResolver().ResolveEffects(f.Enemy, f.Ally, new[] { root }, context);
        _test.True(f.Ally.HasStatusEffect("rooted"),
            path + " must let the next actual effect in the root apply rooted");
    }

    private void TestUnboundSnapshotLifetime(ContentSnapshot content)
    {
        using var f = new CombatFixture(content, "iron_bulwark_set");
        var wall = f.Unit("equipment_iron_bulwark_shield_wall", f.Actor);
        AssertPreviewPure(f, wall);
        using (f.Runtime.IssueCommand(wall)) { }
        var grant = f.Ally.EquipmentDefenseState.TimedGrants.Values
            .Single(g => g.StatusId == new StringName("iron_bulwark_shield_wall"));
        _test.False(grant.SourceBound, "existing shield wall must keep the default independent snapshot lifetime");
        f.Remove("ring_1");
        f.Ally.SetAnchorCoord(new(1, 1));
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.True(f.Ally.EquipmentDefenseState.TimedGrants.Values
            .Any(g => g.StatusId == new StringName("iron_bulwark_shield_wall")),
            "source-independent snapshot must survive unequipping and leaving the original radius");
        using (var batch = new BattleEventBatch())
        using (var boundary = f.Runtime.BeginReactionBoundary(batch))
        {
            RemoveDefenseSource(f, batch, summonRemoval: false);
            _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(f.State, f.Ally, f.Runtime.GetGridService()), 1,
                "source-independent snapshot must retain its AC immediately after source death inside a root");
            boundary.Complete();
        }
        f.State.timeline.current_tu = grant.ExpiresAtTu - 1;
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(f.State, f.Ally, f.Runtime.GetGridService()), 1,
            "source-independent snapshot must retain its AC through the TU before expiry");
        f.State.timeline.current_tu = grant.ExpiresAtTu;
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(BattleEquipmentDefenseRules.ArmorClassBonus(f.State, f.Ally, f.Runtime.GetGridService()), 0,
            "source-independent snapshot still expires at its absolute deadline");
    }

    private void AssertPreviewPure(CombatFixture f, BattleCommand command)
    {
        var context = new BattleAiContext { state = f.State, unit_state = f.Actor, grid_service = f.Runtime.GetGridService() };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition>(f.Content.Skills));
        var before = BattleAiMutationSnapshot.Capture(context);
        BattlePreview preview = f.Runtime.PreviewCommand(command);
        _test.True(preview?.allowed == true, "production granted command should preview as legal: "
            + string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>()));
        f.Runtime.PreviewCommand(command);
        var diff = before.CompareCurrentState(context);
        _test.Eq(diff.Count, 0, "repeated canonical preview must preserve real state and budgets: " + string.Join(" | ", diff));
    }

    private static void AddStatus(BattleUnitState target, StringName status) => target.SetStatusEffect(new BattleStatusEffectState
        { status_id = status, source_unit_id = "northwind_enemy", duration = 300, stacks = 1, power = 1 });

    private sealed class CombatFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters = new();
        internal readonly ContentSnapshot Content;
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Actor;
        internal readonly BattleUnitState Enemy;
        internal readonly BattleUnitState Ally;
        internal readonly BattleUnitState FarAlly;

        internal CombatFixture(ContentSnapshot content, StringName setId = default)
        {
            Content = content;
            var party = new PartyState();
            var member = new PartyMemberState { member_id = "northwind_actor", display_name = "Northwind",
                progression = new UnitProgress { unit_id = "northwind_actor", character_level = 20 }, equipment_state = new() };
            foreach (StringName id in content.GearSets[setId == default ? SetId : setId].MemberItemIds)
            {
                var item = content.Items[id]; var slot = item.GetEquipmentSlotIdsTyped()[0];
                member.equipment_state.SetEquippedEntry(slot, id, item.GetFinalOccupiedSlotIdsTyped(slot),
                    EquipmentInstanceState.CreateInstance(id, "northwind:" + id));
            }
            party.SetMemberState(member); party.active_member_ids.Add(member.member_id); party.leader_member_id = member.member_id;
            _characters.setup(party, content.Skills, content.Professions, content.Achievements, content.Items,
                content.Quests, content.Traits, null, new ProgressionIdentityCatalogData(), content.GearSets);
            Runtime.setup(_characters, content.Skills, item_defs: content.Items, trait_defs: content.Traits,
                equipment_ability_bindings: content.EquipmentAbilityBindings, basic_attack_skill_id: "basic_attack");
            BattleTestFixture.ConfigureDamageResolverForTests(Runtime, new FixedRollDamageResolver());
            BattleTestFixture.ConfigureHitResolverForTests(Runtime, new FixedHitResolver(15));
            Actor = Runtime._unit_factory.BuildAllyUnits(party, null).Single();
            Actor.SetAnchorCoord(new(5, 4)); Actor.faction_id = "player"; Actor.control_mode = "manual";
            Actor.attribute_snapshot.SetValue("hp_max", 300); Actor.SetCurrentHp(300);
            BonusStepRuntimeFixture.EnsureCombatAttributes(Actor);
            Actor.SetNaturalWeaponProjectionTyped("northwind_test_weapon", "physical_slash", 1,
                new WeaponDice { dice_count = 1, dice_sides = 4 }, "natural");
            WeaponAbilityCommandTestSupport.PrimeBasicAttack(Actor);
            Enemy = BattleTestFixture.BuildUnit("northwind_enemy", "enemy", new(6, 4), currentHp: 1000);
            Ally = BattleTestFixture.BuildUnit("northwind_ally", "player", new(5, 5), currentHp: 200);
            FarAlly = BattleTestFixture.BuildUnit("northwind_far_ally", "player", new(10, 8), currentHp: 200);
            foreach (var unit in new[] { Enemy, Ally, FarAlly })
            { BonusStepRuntimeFixture.EnsureCombatAttributes(unit); unit.attribute_snapshot.SetValue("armor_class", 10); }
            Ally.attribute_snapshot.SetValue("hp_max", 200); FarAlly.attribute_snapshot.SetValue("hp_max", 200);
            Ally.SetCurrentMovePoints(1); FarAlly.SetCurrentMovePoints(1);
            State = BattleTestFixture.BuildFlatState("northwind_runtime", new(14, 12));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Actor, Ally, FarAlly }, new[] { Enemy });
            Runtime.SetupStateForTests(State); Begin();
        }
        internal void Begin()
        {
            Actor.ResetTurnStateForTurnStartTyped(); Actor.ResetPerTurnCharges(); Actor.SetCurrentAp(6);
            Actor.SetCurrentStamina(100); Actor.SetCurrentMovePoints(2);
            State.PhaseKind = BattlePhaseKind.UnitActing; State.active_unit_id = Actor.unit_id;
            Runtime.OnEquipmentActivationStarted(Actor); Runtime.OnEquipmentActivationAccepted(Actor);
        }
        internal IReadOnlyList<BattleAvailableSkillEntry> Entries() => new BattleSkillAvailabilityService(
            Content.Skills, Content.EquipmentAbilityBindings, Content.Items).BuildView(new BattleSkillAvailabilityQuery
            { User = Actor, IncludeKnownSkills = true, IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection, BattleState = State, WorldStep = 0 }).SkillEntries;
        internal BattleAvailableSkillEntry Entry(StringName id) => Entries().Single(e => e.EntryRef.SkillId == id);
        internal BattleCommand Unit(StringName id, BattleUnitState target) => WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(Actor, target, Entry(id), id);
        internal BattleCommand Ground(StringName id, Vector2I target) => new()
            { CommandKind = BattleCommandKind.Skill, unit_id = Actor.unit_id, skill_entry_id = Entry(id).EntryRef.SkillEntryId,
                skill_id = id, target_coord = target };
        internal IReadOnlyList<StringName> Remove(StringName slot)
        {
            var equipment = Actor.GetEquipmentView().DuplicateState(); equipment.ClearSlot(slot); Actor.SetEquipmentView(equipment);
            return Runtime._unit_factory.RefreshEquipmentProjection(Actor);
        }
        internal void CycleEquipment()
        {
            EquipmentState original = Actor.GetEquipmentView().DuplicateState();
            Actor.SetEquipmentView(new EquipmentState()); Runtime._unit_factory.RefreshEquipmentProjection(Actor); Runtime.ReconcileEquipmentTemporalState();
            Actor.SetEquipmentView(original); Runtime._unit_factory.RefreshEquipmentProjection(Actor); Runtime.ReconcileEquipmentTemporalState();
        }
        public void Dispose() { BattleTestFixture.DisposeBattleFixture(Runtime, State); _characters.Dispose(); }
    }
}
