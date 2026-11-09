using System;
using System.Linq;
using Godot;

public partial class run_lightbringer_healing_rules_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            FormulaFreezesWillpowerAndCapsActualHealing();
            DirectSpellBonusRejectsOtherOrigins();
            CleanseUsesPriorityProtectionAndWholeSourceKind();
            ExactCleanseRemovesAllListedContributions();
            BoundedHealingPrioritizesFearAndSharesTheFrozenSet();
            RevivalChecksFootprintAndKeepsBattleUsage();
            CommandPreviewAndFutureTimelineAgree();
            CreatureRequirementsMatchAnyTagOnce();
            SchemaRejectsMisplacedFieldsAndFreezesCollections();
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        finally { RequestTestExit(_test.Finish("Lightbringer healing rules regression")); }
    }

    private static CombatEffectDefinition Effect(CombatEffectDef fixture) =>
        CombatEffectDefinition.FromDiagnosticFixture(fixture, "lightbringer_healing_probe");

    private void FormulaFreezesWillpowerAndCapsActualHealing()
    {
        var source = BattleTestFixture.BuildUnit("source", "player", Vector2I.Zero);
        var target = BattleTestFixture.BuildUnit("target", "player", Vector2I.One, currentHp: 101);
        target.SetCurrentHp(1);
        source.attribute_snapshot.SetValue("willpower_modifier", 20);
        source.EquipmentSpellCast = new BattleEquipmentSpellCast { FrozenWillpowerModifier = BattleHealingRules.CaptureWillpowerModifier(source) };
        source.attribute_snapshot.SetValue("willpower_modifier", -5);
        using var authored = new CombatEffectDef { effect_type = "heal", heal_max_hp_percent = 20, heal_willpower_modifier_coefficient = 2 };
        var effect = Effect(authored);
        _test.Eq(BattleHealingRules.ResolveScaledHealing(source, target, effect), 36, "HP percentage floors before clamped frozen W contribution.");
        using var resolver = new BattleDamageResolver();
        var result = resolver.ResolveEffects(source, target, new[] { effect });
        _test.Eq(target.GetCurrentHp(), 37, "Actual execution uses the submitted W even after source modifier changes.");
        _test.Eq(result.Healing, 36, "Resolution records actual healing.");
        target.SetCurrentHp(100);
        result = resolver.ResolveEffects(source, target, new[] { effect });
        _test.Eq(result.Healing, 1, "Healing evidence truncates to missing HP.");
        target.SetCurrentHp(0);
        resolver.ResolveEffects(source, target, new[] { effect });
        _test.False(target.IsAlive(), "An ordinary heal never revives an ally killed by an earlier chained reaction.");
        source.EquipmentSpellCast = null;
        _test.Eq(BattleHealingRules.ResolveScaledHealing(source, target, effect), 20, "Negative W clamps to zero.");
    }

    private void DirectSpellBonusRejectsOtherOrigins()
    {
        var source = BattleTestFixture.BuildUnit("caster", "player", Vector2I.Zero);
        var target = BattleTestFixture.BuildUnit("recipient", "player", Vector2I.One);
        var modifier = new EquipmentSpellModifierDefinition { ModifierId = "test", DirectHealPercentBonus = 25 };
        source.EquipmentSpellCast = new BattleEquipmentSpellCast { SkillId = "test_heal", IsSpell = true,
            Sources = new[] { new BattleEquipmentSpellSource(modifier, "binding", "instance", "effective") } };
        using var resolver = new BattleDamageResolver();
        using var authored = new CombatEffectDef { effect_type = "heal", power = 50 };
        var heal = Effect(authored);
        var direct = DamageResolutionContext.ForSkill("test_heal").WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
        target.SetCurrentHp(1);
        resolver.ResolveEffects(source, target, new[] { heal }, direct);
        _test.Eq(target.GetCurrentHp(), 63, "Normal active direct heal receives twenty-five-percent bonus with source-floor rounding.");
        target.SetCurrentHp(1);
        resolver.ResolveEffects(source, target, new[] { heal }, direct.WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction));
        _test.Eq(target.GetCurrentHp(), 51, "Equipment reaction cannot borrow an in-flight spell bonus.");
        source.EquipmentSpellCast.IsEquipmentTriggered = true;
        target.SetCurrentHp(1);
        resolver.ResolveEffects(source, target, new[] { heal }, direct);
        _test.Eq(target.GetCurrentHp(), 51, "Equipment-granted skill excludes the ordinary-spell bonus.");
        source.EquipmentSpellCast.IsEquipmentTriggered = false;
        target.SetStatusEffect(new BattleStatusEffectState { status_id = "healing_lock", heal_multiplier_percent = 0 });
        target.SetCurrentHp(1);
        resolver.ResolveEffects(source, target, new[] { heal }, direct);
        _test.Eq(target.GetCurrentHp(), 1, "Canonical hundred-percent healing suppression still wins.");
        var clone = source.EquipmentSpellCast.Clone();
        _test.Eq(clone.DirectHealBonus(), 25, "Detached cast clone preserves direct-heal profile.");
    }

    private void CleanseUsesPriorityProtectionAndWholeSourceKind()
    {
        var source = BattleTestFixture.BuildUnit("source", "player", Vector2I.Zero);
        var target = BattleTestFixture.BuildUnit("target", "player", Vector2I.One);
        target.SetStatusEffect(new BattleStatusEffectState { status_id = "frightened", undispellable = true, duration = 120 });
        var poison = new BattleStatusEffectState { status_id = "poisoned", duration = 120 };
        poison.SetSourceContributionTyped(new BattleStatusSourceContributionState { Identity = BattleStatusSourceIdentity.Skill("a", "poison_a"), Stacks = 1, DurationTu = 120 });
        poison.SetSourceContributionTyped(new BattleStatusSourceContributionState { Identity = BattleStatusSourceIdentity.Skill("b", "poison_b"), Stacks = 1, DurationTu = 120 });
        target.SetStatusEffect(poison);
        target.SetStatusEffect(new BattleStatusEffectState { status_id = "blind", duration = 120 });
        target.SetStatusEffect(new BattleStatusEffectState { status_id = "petrified", duration = 120 });
        using var authored = new CombatEffectDef { effect_type = "cleanse_harmful", cleanse_max_status_kinds = 1,
            cleanse_allowed_status_ids = new() { "petrified", "frightened", "poisoned", "blind" } };
        var cleanse = Effect(authored);
        _test.True(BattleHealingRules.SelectCleanseStatuses(target, cleanse).SequenceEqual(new StringName[] { "poisoned" }), "Selection skips protected kinds and takes first eligible kind in authored order.");
        using var resolver = new BattleDamageResolver();
        var result = resolver.ResolveEffects(source, target, new[] { cleanse });
        _test.False(target.HasStatusEffect("poisoned"), "Selected kind removes both poison source contributions.");
        _test.True(target.HasStatusEffect("frightened") && target.HasStatusEffect("petrified") && target.HasStatusEffect("blind"), "Protected and second eligible kinds remain.");
        _test.True(result.RemovedStatusEffectIds.Contains(new StringName("poisoned")), "Resolution reports the actual cleansed kind.");
    }

    private void ExactCleanseRemovesAllListedContributions()
    {
        var source = BattleTestFixture.BuildUnit("source", "player", Vector2I.Zero);
        var target = BattleTestFixture.BuildUnit("target", "player", Vector2I.One);
        foreach (string id in new[] { "frightened", "poisoned", "blind", "marked" })
        {
            var status = new BattleStatusEffectState { status_id = id, undispellable = true, duration = 120, stacks = 1 };
            status.SetSourceContributionTyped(new() { Identity = BattleStatusSourceIdentity.Skill("a", "a"), Stacks = 1, DurationTu = 120 });
            status.SetSourceContributionTyped(new() { Identity = BattleStatusSourceIdentity.Skill("b", "b"), Stacks = 1, DurationTu = 120 });
            target.SetStatusEffect(status);
        }
        using var authored = new CombatEffectDef { effect_type = "cleanse_harmful", cleanse_exact_status_ids = true,
            cleanse_allowed_status_ids = new() { "frightened", "poisoned", "blind" } };
        using var resolver = new BattleDamageResolver();
        var result = resolver.ResolveEffects(source, target, new[] { Effect(authored) });
        _test.Eq(result.RemovedStatusEffectIds.Count, 3, "Exact cleanse reports every listed status kind.");
        _test.False(target.HasStatusEffect("frightened") || target.HasStatusEffect("poisoned") || target.HasStatusEffect("blind"), "Exact cleanse removes protected aggregate kinds and all their sources.");
        _test.True(target.HasStatusEffect("marked"), "Exact cleanse preserves unlisted status kinds.");
        using var malformed = new CombatEffectDef { effect_type = "cleanse_harmful", cleanse_exact_status_ids = true, cleanse_max_status_kinds = 1 };
        _test.True(TestSkillDefinitionProjection.ValidateSyntheticEffectFixture(malformed, "exact_cleanse_schema").Any(e => e.Contains("cleanse_exact_status_ids")), "Exact mode requires explicit ids and rejects a legacy kind limit.");
    }

    private void BoundedHealingPrioritizesFearAndSharesTheFrozenSet()
    {
        var source = BattleTestFixture.BuildUnit("source", "player", Vector2I.Zero);
        var candidates = Enumerable.Range(0, 6).Select(i => BattleTestFixture.BuildUnit("ally_" + i, "player", new Vector2I(i, 1))).ToArray();
        for (int i = 0; i < candidates.Length; i++)
        {
            candidates[i].attribute_snapshot.SetValue("hp_max", 100);
            candidates[i].SetCurrentHp(i < 4 ? (i + 1) * 10 : 100);
        }
        candidates[5].SetStatusEffect(new() { status_id = "frightened", duration = 120, stacks = 1, undispellable = true });
        using var healFixture = new CombatEffectDef { effect_type = "heal", heal_max_hp_percent = 20,
            effect_target_team_filter = "ally", max_affected_targets = 4, target_order = "frightened_then_lowest_hp_percent_then_unit_id" };
        using var cleanseFixture = new CombatEffectDef { effect_type = "cleanse_harmful", cleanse_exact_status_ids = true,
            cleanse_allowed_status_ids = new() { "frightened" }, effect_target_team_filter = "ally", max_affected_targets = 4,
            target_order = "frightened_then_lowest_hp_percent_then_unit_id" };
        var heal = Effect(healFixture); var cleanse = Effect(cleanseFixture); var effects = new[] { heal, cleanse };
        var skill = TestSkillDefinitionProjection.BuildSkill("fear_priority", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("fear_priority", effects: effects));
        var plan = BattleSkillTargetPlanRules.BuildUnitEffectTargetPlan(source, skill, effects, candidates);
        var expected = new StringName[] { "ally_5", "ally_0", "ally_1", "ally_2" };
        _test.True(plan[heal].Select(u => u.unit_id).SequenceEqual(expected), "Full-health frightened ally wins priority, then exact HP ratio and ordinal id fill four slots.");
        _test.True(plan[cleanse].Select(u => u.unit_id).SequenceEqual(expected), "Healing and exact cleanse share the same frozen useful set.");
        candidates[0].SetCurrentHp(90);
        _test.True(plan[heal].Select(u => u.unit_id).SequenceEqual(expected), "Frozen membership does not change as healing alters HP order.");
        var readPlan = BattleSkillTargetPlanRules.BuildUnitEffectTargetPlan(new BattleUnitReadView(source), skill, effects,
            candidates.Select(u => new BattleUnitReadView(u)).ToArray());
        _test.True(readPlan[heal].Select(u => u.UnitId).SequenceEqual(readPlan[cleanse].Select(u => u.UnitId)), "Read-view preview uses the same group selector.");
        using var smallHeal = new CombatEffectDef { effect_type = "heal", heal_max_hp_percent = 15 };
        candidates[0].attribute_snapshot.SetValue("hp_max", 1);
        _test.Eq(BattleHealingRules.ResolveScaledHealing(source, candidates[0], Effect(smallHeal)), 1, "Small max-HP percentage retains raw minimum one.");
    }

    private void RevivalChecksFootprintAndKeepsBattleUsage()
    {
        var source = BattleTestFixture.BuildUnit("source", "player", Vector2I.Zero);
        var target = BattleTestFixture.BuildUnit("fallen", "player", new Vector2I(2, 2));
        target.SetBodySizeCategory("large");
        var enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new Vector2I(6, 6));
        using var fixture = BattleTestFixture.CreateFlatBattle("revival_probe", new Vector2I(8, 8), new[] { source, target }, new[] { enemy });
        target.SetCurrentHp(0);
        target.SetPerBattleChargeTyped("preserved_usage", 3);
        target.SetActionProgressTyped(250);
        fixture.State.timeline.ready_unit_ids.Add(target.unit_id);
        using var authored = new CombatEffectDef { effect_type = "heal_fatal", heal_fatal_dead_only = true, base_heal = 1 };
        var revive = Effect(authored);
        using var resolver = new BattleDamageResolver();
        var context = DamageResolutionContext.ForSkill("revive").WithBattleState(fixture.State);
        var otherFootprintCell = target.GetOccupiedCoordsReadViewTyped().Last();
        _test.True(otherFootprintCell != target.GetAnchorCoord(), "Large unit fixture covers a non-anchor footprint cell.");
        fixture.State.GetCell(otherFootprintCell).occupant_unit_id = enemy.unit_id;
        _test.False(BattleRevivalRules.CanRevive(fixture.State, target), "Occupied non-anchor footprint cell prevents revival.");
        resolver.ResolveEffects(source, target, new[] { revive }, context);
        _test.False(target.IsAlive(), "Failed footprint validation cannot restore HP.");
        fixture.State.GetCell(otherFootprintCell).occupant_unit_id = "";
        resolver.ResolveEffects(source, target, new[] { revive }, context);
        _test.Eq(target.GetCurrentHp(), 1, "Successful revival restores exactly one HP.");
        _test.Eq(target.GetCurrentAp(), 0, "Revival clears current AP.");
        _test.Eq(target.GetCurrentMovePoints(), 0, "Revival clears current movement.");
        _test.Eq(target.GetActionProgressTyped(), 0, "Normal future timeline starts from zero progress.");
        _test.False(fixture.State.timeline.ready_unit_ids.Contains(target.unit_id), "Stale ready slots are removed.");
        _test.Eq(target.GetPerBattleChargeTyped("preserved_usage"), 3, "Revival preserves battle usage.");
        _test.True(target.GetOccupiedCoordsReadViewTyped().All(c => fixture.State.GetCell(c).occupant_unit_id == target.unit_id), "Revival restores the full occupied footprint.");
        _test.False(BattleEffectTargetRequirementRules.IsSatisfied(revive, target), "Dead-only revival rejects living targets.");
        resolver.ResolveEffects(source, target, new[] { revive }, context);
        _test.Eq(target.GetCurrentHp(), 1, "Dead-only mode cannot heal a living target.");
    }

    private void CommandPreviewAndFutureTimelineAgree()
    {
        var source = BattleTestFixture.BuildUnit("caster", "player", new Vector2I(1, 1), currentAp: 3);
        source.control_mode = "manual";
        source.attribute_snapshot.SetValue("willpower_modifier", 4);
        var target = BattleTestFixture.BuildUnit("fallen", "player", new Vector2I(2, 1));
        target.control_mode = "manual";
        var enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new Vector2I(6, 6));
        using var healDef = new CombatEffectDef { effect_type = "heal", heal_max_hp_percent = 20, heal_willpower_modifier_coefficient = 2 };
        using var reviveDef = new CombatEffectDef { effect_type = "heal_fatal", heal_fatal_dead_only = true, base_heal = 1 };
        var heal = TestSkillDefinitionProjection.BuildSkill("test_healing_command", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("test_healing_command", effects: new[] { Effect(healDef) }, targetTeamFilter: "ally", rangeValue: 1, apCost: 1));
        var revive = TestSkillDefinitionProjection.BuildSkill("test_revival_command", combatProfile:
            TestSkillDefinitionProjection.BuildCombatProfile("test_revival_command", effects: new[] { Effect(reviveDef) }, targetTeamFilter: "ally", rangeValue: 1, apCost: 1));
        using var fixture = BattleTestFixture.CreateFlatBattle("healing_commands", new Vector2I(8, 8), new[] { source, target }, new[] { enemy });
        fixture.Runtime.setup(skill_definitions: new System.Collections.Generic.Dictionary<StringName, SkillDefinition>
            { [heal.SkillId] = heal, [revive.SkillId] = revive });
        fixture.Runtime.SetupStateForTests(fixture.State);
        source.SetKnownActiveSkillIds(new[] { heal.SkillId, revive.SkillId });
        source.SetKnownSkillLevelTyped(heal.SkillId, 1);
        source.SetKnownSkillLevelTyped(revive.SkillId, 1);
        fixture.State.active_unit_id = source.unit_id;
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        target.SetCurrentHp(1);
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = source.unit_id,
            skill_id = heal.SkillId, skill_entry_id = BattleSkillEntryIds.KnownSkill(heal.SkillId), target_unit_id = target.unit_id };
        var preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, $"Healing preview is legal: {string.Join(" | ", preview.LogLinesTyped)}");
        _test.Eq(preview.HealingPreviews.Single().MinimumHealing, 28, "Command preview uses the canonical max-HP plus W formula.");
        using (var batch = fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(target.GetCurrentHp(), 29, "Actual command agrees with its healing preview.");
        source.SetCurrentAp(3);
        fixture.State.active_unit_id = source.unit_id;
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        command.skill_id = revive.SkillId;
        command.skill_entry_id = BattleSkillEntryIds.KnownSkill(revive.SkillId);
        _test.False(fixture.Runtime.PreviewCommand(command).allowed, "Revival command rejects living ally before AP spending.");
        target.SetPendingCast(new BattlePendingCastState { SourceUnitId = target.unit_id, SkillId = heal.SkillId,
            RemainingCastProgress = 10000, BaseCastingTimeTu = 100 });
        using (var deathBatch = new BattleEventBatch())
        {
            var lethalDamage = fixture.Runtime.GetDamageResolver().ResolveEffects(enemy, target,
                new[] { TestSkillDefinitionProjection.BuildEffect("damage", power: 100, damageTag: "psychic") },
                DamageResolutionContext.ForSkill("fatal_probe").WithBattleState(fixture.State));
            _test.Eq(lethalDamage.Diagnostics?.Length ?? 0, 0, "Lethal fixture has a valid typed damage tag.");
            _test.Eq(lethalDamage.HpDamage, 29, "Lethal fixture removes the healed target's actual remaining HP.");
            fixture.Runtime.HandleUnitDefeatedByRuntimeEffect(target, enemy, deathBatch, "",
                new BattleDefeatHandlingOptions(collectLoot: false));
        }
        _test.False(target.IsAlive(), "Canonical damage and defeat handling killed the casting ally.");
        _test.False(target.HasPendingCast(), "Death cancels pending cast immediately before same-window revival.");
        if (target.IsAlive()) return; // Preserve the causal death assertion instead of throwing on an empty revival preview.
        preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, $"Dead roster member is legal: {string.Join(" | ", preview.LogLinesTyped)}");
        _test.True(preview.HealingPreviews.Single().Revives, "Revival preview reports restored life.");
        BattleAiContext aiContext = fixture.Runtime._prepare_ai_context_for_decision(source);
        fixture.Runtime._bind_ai_helper_services_for_decision(source, aiContext);
        BattleAiDecision aiDecision = null;
        try
        {
            var before = BattleAiMutationSnapshot.Capture(aiContext);
            aiDecision = new BattleAiUnitSkillCandidateEvaluator().Evaluate(new UseUnitSkillActionDefinition(
                "revive_candidate", "", BattleAiActionIntent.Survival, new[] { revive.SkillId },
                "nearest_ally", 1, 0, false, 0, 1, "target_unit"), aiContext);
            _test.True(aiDecision?.command != null, "AI candidate evaluator reaches the dead-target canonical preview and produces a revival command.");
            if (aiDecision?.command != null) _test.Eq(aiDecision.command.target_unit_id, target.unit_id, "AI chooses the eligible dead ally.");
            _test.True(before.MatchesCurrentState(aiContext), "Revival AI evaluation leaves source, target, occupancy and usage unchanged.");
        }
        finally
        {
            aiDecision?.ClearOwnedRuntimeReferences();
            aiContext.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
        using (var batch = fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(target.GetCurrentHp(), 1, "Command path revives to one HP.");
        _test.False(target.HasPendingCast(), "Revival does not restore the pre-death pending cast.");
        _test.Eq(target.GetCurrentAp(), 0, "Command path grants no immediate AP.");
        source.SetActionProgressTyped(0); source.SetActionThresholdTyped(1000);
        enemy.SetActionProgressTyped(0); enemy.SetActionThresholdTyped(1000);
        target.SetActionThresholdTyped(BattleTimeRules.TuGranularity);
        fixture.State.active_unit_id = "";
        fixture.State.PhaseKind = BattlePhaseKind.TimelineRunning;
        using (var batch = fixture.Runtime.advance(1)) { }
        _test.Eq(fixture.State.active_unit_id, target.unit_id, "Restored unit rejoins the next normal future timeline activation.");
        _test.True(target.GetCurrentAp() > 0, "Normal turn activation restores AP.");
        _test.False(fixture.State.timeline.ready_unit_ids.Contains(target.unit_id), "Activated restored unit has no duplicate ready slot.");
    }

    private void CreatureRequirementsMatchAnyTagOnce()
    {
        var target = BattleTestFixture.BuildUnit("dual", "enemy", Vector2I.One);
        target.ReplaceCreatureTypeTagsTyped(new StringName[] { "undead", "fiend" });
        using var authored = new CombatEffectDef { effect_type = "damage", power = 1, damage_tag = "psychic",
            required_target_creature_type_tags = new() { "undead", "fiend" } };
        var effect = Effect(authored);
        _test.True(BattleEffectTargetRequirementRules.IsSatisfied(effect, target), "Any required creature type is sufficient.");
        var source = BattleTestFixture.BuildUnit("source", "player", Vector2I.Zero);
        using var resolver = new BattleDamageResolver();
        int before = target.GetCurrentHp();
        var damageResult = resolver.ResolveEffects(source, target, new[] { effect });
        _test.Eq(damageResult.Diagnostics?.Length ?? 0, 0, "Creature-type probe uses a valid direct damage effect.");
        _test.Eq(target.GetCurrentHp(), before - 1, "A dual-tag creature resolves the effect once.");
        target.ReplaceCreatureTypeTagsTyped(new StringName[] { "humanoid" });
        _test.False(BattleEffectTargetRequirementRules.IsSatisfied(effect, target), "Other enemy creature types are excluded.");
    }

    private void SchemaRejectsMisplacedFieldsAndFreezesCollections()
    {
        using var wrong = new CombatEffectDef { effect_type = "damage", heal_max_hp_percent = 20, heal_willpower_modifier_coefficient = 2 };
        var errors = TestSkillDefinitionProjection.ValidateSyntheticEffectFixture(wrong, "heal_schema");
        _test.True(errors.Any(e => e.Contains("heal_willpower_modifier_coefficient")), "Heal formula rejects a damage effect.");
        using var clean = new CombatEffectDef { effect_type = "cleanse_harmful", cleanse_max_status_kinds = 1,
            cleanse_allowed_status_ids = new() { "frightened", "poisoned", "blind" } };
        var projected = Effect(clean);
        clean.cleanse_allowed_status_ids.Clear();
        _test.Eq(projected.CleanseAllowedStatusIds.Count, 3, "Immutable projection owns a defensive copy of ordered cleanse ids.");
        using var badRevive = new CombatEffectDef { effect_type = "heal", heal_fatal_dead_only = true, power = 1 };
        _test.True(TestSkillDefinitionProjection.ValidateSyntheticEffectFixture(badRevive, "revive_schema").Any(e => e.Contains("heal_fatal_dead_only")), "Dead-only field rejects ordinary heal.");
    }
}
