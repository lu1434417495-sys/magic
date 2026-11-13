using System;
using System.Linq;
using Godot;

public partial class run_lightbringer_healing_preview_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            HealingAndCleanseReachTheHoverOverlay();
            MixedGroupPreviewListsFourDistinctRecipients();
            DomainPreviewAndAiUseOnlyMarginalProtection();
            NormalHealingSpellAndEquipmentHealingUseSeparateBonuses();
            RevivalPreviewShowsOneHpAndNormalWait();
            RevivalUsesTheFormalSelectionAndSubmitPath();
        }
        catch (Exception ex) { _test.Fail($"Lightbringer healing presentation regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Lightbringer healing preview presentation regression"));
    }

    private void HealingAndCleanseReachTheHoverOverlay()
    {
        using var fixture = new LightbringerHealingPreviewFixture();
        BattlePreview preview = fixture.Preview("candle_heal", fixture.Ally);
        BattleHoverSnapshot hover = fixture.Hover("candle_heal", fixture.Ally.GetAnchorCoord(), preview);
        int expected = preview.HealingPreviews.Where(entry => entry.TargetUnitId == fixture.Ally.unit_id).Sum(entry => entry.MinimumHealing);
        _test.True(expected > 0, "Production candle healing computes an effective healing fact.");
        _test.Eq(hover.HealingMin, expected, "Hover copies canonical effective healing without recalculating the formula.");
        _test.True(hover.HealingText.Contains("净化") && hover.HealingText.Contains("中毒"), "Hover names the actually cleansable poison.");
        _test.True(hover.HealingText.Contains("目盲") && !hover.HealingText.Contains("受保护"), "Exact cleanse preview removes listed blind even when ordinary dispelling is forbidden.");
        using var previewLease = BattlePreviewProjection.BuildLease(preview);
        var rows = previewLease.Value["healing_previews"].AsGodotArray();
        _test.Eq(rows.Count, preview.HealingPreviews.Count, "The Godot boundary projection carries every typed healing and cleanse fact.");
        BattleHoverPreviewOverlay overlay = Overlay();
        try
        {
            overlay.ApplyPreview(hover);
            _test.True(overlay.GetNode<Label>("HoverLayout/HealingPreviewLabel").Text.Contains("有效治疗"),
                "The actual native overlay renders healing separately from damage.");
            _test.Eq((int)overlay.GetNode<ProgressBar>("HoverLayout/TargetHpStack/TargetHpLossBar").Value,
                fixture.Ally.GetCurrentHp() + expected, "The HP preview segment shows the healing gain.");
            _test.True(overlay.GetNode<Label>("HoverLayout/TargetHpLabel").Text.Contains("治疗后"), "The HP label explains its healing projection.");
            _test.Eq(fixture.Ally.GetCurrentHp(), 20, "Hover projection and UI rendering do not mutate real HP.");
        }
        finally { Root.RemoveChild(overlay); overlay.Free(); }
    }

    private void MixedGroupPreviewListsFourDistinctRecipients()
    {
        using var fixture = new LightbringerHealingPreviewFixture();
        BattlePreview preview = fixture.Preview("burst_exalted", fixture.Source.GetAnchorCoord());
        BattleHoverSnapshot hover = fixture.Hover("burst_exalted", fixture.Source.GetAnchorCoord(), preview);
        _test.True(hover.HealingText.Contains("4 名友方"), "Group heal and cleanse facts aggregate into four recipient rows.");
        foreach (BattleUnitState ally in fixture.Allies.Take(4))
            _test.True(hover.HealingText.Contains(ally.display_name), "The frozen friendly recipient is visible by name.");
        _test.False(hover.HealingText.Contains(fixture.Allies[4].display_name), "The fifth ally is absent from the projected recipient list.");
        _test.False(hover.HealingText.Contains(fixture.Enemy.display_name), "The enemy damage target is not listed as a healing recipient.");
        _test.True(preview.DamagePreviewTyped?.HasDamage == true, "The mixed command retains its independent damage preview.");
        _test.Eq(hover.TargetUnit?.UnitId ?? new StringName(""), fixture.Source.unit_id,
            "Hovering the burst origin keeps the actual caster as the inspected unit.");
        _test.Eq(hover.TargetUnit?.HpCurrent ?? -1, 200,
            "The inspected full-health caster's HP comes from canonical state, not a missing per-target effect row.");
        _test.Eq(hover.HealingMax, 0, "Four other friendly healing rows do not become healing for the full-health caster.");
        BattleHoverPreviewOverlay overlay = Overlay();
        try
        {
            overlay.ApplyPreview(hover);
            _test.Eq(overlay.GetNode<Label>("HoverLayout/TargetHpLabel").Text, "HP 200/200",
                "Native overlay labels the full-health caster correctly while displaying mixed group effects.");
            _test.Eq((int)overlay.GetNode<ProgressBar>("HoverLayout/TargetHpStack/TargetHpBar").Value, 200,
                "Enemy damage preview does not subtract from the friendly caster's HP bar.");
            _test.Eq((int)overlay.GetNode<ProgressBar>("HoverLayout/TargetHpStack/TargetHpLossBar").Value, 200,
                "Group healing does not create a false gain segment for the unselected caster.");
            _test.Eq(fixture.Source.GetCurrentHp(), 200, "Rendering the mixed preview leaves the caster's real HP unchanged.");
        }
        finally { Root.RemoveChild(overlay); overlay.Free(); }
    }

    private void DomainPreviewAndAiUseOnlyMarginalProtection()
    {
        using var fixture = new LightbringerHealingPreviewFixture();
        var command = fixture.Command("domain", fixture.Source.GetAnchorCoord());
        var preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed && preview.EquipmentAuraActivation != null, "Effectless domain exposes conditional numeric aura preview.");
        var facts = preview.EquipmentAuraActivation;
        if (facts == null) return;
        _test.Eq(facts.DurationTu, 300, "Domain preview projects the authored duration.");
        var fire = facts.Benefits.Single(b => b.TargetUnitId == fixture.Ally.unit_id && b.DamageTag == "fire");
        _test.Eq(fire.PreviousReduction, 3, "Canonical preview includes the existing permanent DR3.");
        _test.Eq(fire.ActivatedReduction, 6, "Canonical preview replaces it with DR6 rather than adding nine.");
        _test.Eq(fire.PreviousDamageAt100 - fire.ActivatedDamageAt100, 3, "Generic direct damage gains only three additional protection.");
        var poison = facts.Benefits.Single(b => b.TargetUnitId == fixture.Ally.unit_id && b.DamageTag == "poison");
        _test.True(poison.ActivatedDamageAt100 < fire.ActivatedDamageAt100, "Poison half is independent from direct DR.");
        _test.True(facts.Benefits.Any(b => b.TargetUnitId == fixture.Ally.unit_id && b.SaveTag == "frightened" && b.ActivatedSaveBonus - b.PreviousSaveBonus == 2), "Mental save improvement reaches typed preview.");
        _test.False(fixture.Source.HasStatusEffect("lightbringer_domain"), "Preview does not activate the canonical domain.");
        _test.Eq(preview.HealingPreviews.Count, 0, "Independent domain has no healing preview.");
        var skill = fixture.Skills["equipment_lightbringer_domain"];
        var affordance = new BattleAiSkillAffordanceClassifier().ClassifySkill(skill, 1, null, fixture.Source, fixture.Snapshot.EquipmentAbilityBindings);
        _test.True(affordance.HasActionFamily("use_ground_skill") && !affordance.HasActionFamily("use_unit_skill"), "Effectless ground activation remains in its canonical action family.");
        var context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Source);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, context);
        BattleAiDecision decision = null;
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            var score = context.BuildSkillScoreInputTyped(skill, command, preview, skill.CombatProfile.EffectDefinitions);
            _test.True(score.estimated_incoming_attack_damage_relief > 0, "AI values marginal protection against a known next poison attack.");
            decision = new BattleAiGroundSkillActionEvaluator().Evaluate(new UseGroundSkillActionDefinition(
                "domain_candidate", "", BattleAiActionIntent.Survival, new StringName[] { skill.SkillId },
                1, false, false, 0, 0, 0, false, 0, 0, 0, 0, "target_coord"), context);
            _test.True(decision?.command != null && decision.command.skill_id == skill.SkillId, "Effectless domain reaches canonical preview and becomes an AI candidate when protection has value.");
            _test.True(before.MatchesCurrentState(context), "Aura projection and AI evaluation preserve canonical state and usage.");
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void NormalHealingSpellAndEquipmentHealingUseSeparateBonuses()
    {
        using var fixture = new LightbringerHealingPreviewFixture();
        fixture.Source.SetUnlockedCombatResourceIds(new StringName[] { "mp" });
        fixture.Source.SetCurrentMp(200);
        fixture.Ally.SetStatusEffect(new() { status_id = "healing_reduction", stacks = 1, duration = 120, heal_multiplier_percent = 50 });
        var command = fixture.Command("normal_heal", fixture.Ally);
        var preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, $"Normal active healing remains legal with the full production set: {string.Join(" | ", preview.LogLinesTyped)}");
        if (!preview.allowed) return;
        _test.Eq(preview.HealingPreviews.Single().MinimumHealing, 60, "Base96 becomes120 via normal-spell25 percent, then target50 percent becomes60.");
        var context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Source);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, context);
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            var skill = fixture.Skills[LightbringerHealingPreviewFixture.NormalHealSkillId];
            var score = context.BuildSkillScoreInputTyped(skill, command, preview, skill.CombatProfile.EffectDefinitions);
            _test.Eq(score.estimated_healing, 60, "AI uses the same one-time source amplification and target reduction.");
            _test.Eq(score.mp_cost, 34, "AI uses the canonical40-to34 MP quote.");
            _test.True(before.MatchesCurrentState(context), "Normal spell scoring does not consume MP or change health.");
        }
        finally { context.ClearRuntimeBindings(); fixture.Runtime._runtime_services.ClearRuntimeBindings(); }
        int beforeMp = fixture.Source.GetCurrentMp();
        using (var batch = fixture.Runtime.IssueCommand(command)) { }
        _test.Eq(fixture.Ally.GetCurrentHp(), 80, "Execution agrees with the60 HP preview.");
        _test.Eq(beforeMp - fixture.Source.GetCurrentMp(), 34, "Execution pays exactly the canonical discounted MP quote.");
    }

    private void RevivalPreviewShowsOneHpAndNormalWait()
    {
        using var fixture = new LightbringerHealingPreviewFixture();
        int hpBefore = fixture.Fallen.GetCurrentHp();
        int apBefore = fixture.Fallen.GetCurrentAp();
        int moveBefore = fixture.Fallen.GetCurrentMovePoints();
        int progressBefore = fixture.Fallen.GetActionProgressTyped();
        BattlePreview preview = fixture.Preview("revive", fixture.Fallen);
        BattleHealingPreviewEntry revival = preview.HealingPreviews.SingleOrDefault(
            entry => entry.TargetUnitId == fixture.Fallen.unit_id);
        _test.True(revival != null && revival.Revives,
            "Canonical healing facts recognize the roster corpse even though healing calculations use detached units.");
        _test.Eq(revival?.MinimumHealing ?? -1, 1, "Canonical revival minimum is one HP.");
        _test.Eq(revival?.MaximumHealing ?? -1, 1, "Canonical revival maximum is one HP.");
        int threshold = fixture.Fallen.GetActionThresholdTyped();
        _test.Eq(revival?.ReviveRecoveryDelayTu ?? -1,
            threshold > 0 ? threshold : BattleUnitState.DefaultActionThreshold,
            "Canonical revival facts preserve the corpse's normal action threshold.");
        BattleHoverSnapshot hover = fixture.Hover("revive", fixture.Fallen.GetAnchorCoord(), preview);
        _test.Eq(hover.TargetUnit?.UnitId.ToString() ?? "", fixture.Fallen.unit_id.ToString(),
            "The healing target fact supplies the selected corpse to the hover presentation.");
        _test.True(hover.Revives && hover.HealingMax == 1, "The actual revival preview projects revival at one HP.");
        _test.True(hover.ReviveRecoveryDelayTu > 0 && hover.HealingText.Contains("正常等待（行动阈值"),
            "The preview explains the normal action-clock wait.");
        BattleHoverPreviewOverlay overlay = Overlay();
        try
        {
            overlay.ApplyPreview(hover);
            string text = overlay.GetNode<Label>("HoverLayout/TargetHpLabel").Text;
            _test.True(text.Contains("复起后 1") && text.Contains("正常等待（行动阈值"), "The native HP row shows one-HP revival and its nominal normal-action threshold.");
            _test.False(fixture.Fallen.IsAlive(), "Revival preview leaves the dead unit unchanged.");
            _test.Eq(fixture.Fallen.GetCurrentHp(), hpBefore, "Revival preview preserves canonical corpse HP.");
            _test.Eq(fixture.Fallen.GetCurrentAp(), apBefore, "Revival preview preserves canonical corpse AP.");
            _test.Eq(fixture.Fallen.GetCurrentMovePoints(), moveBefore, "Revival preview preserves canonical corpse movement.");
            _test.Eq(fixture.Fallen.GetActionProgressTyped(), progressBefore, "Revival preview preserves canonical corpse action progress.");
        }
        finally { Root.RemoveChild(overlay); overlay.Free(); }
    }

    private BattleHoverPreviewOverlay Overlay()
    {
        var overlay = new BattleHoverPreviewOverlay();
        Root.AddChild(overlay); overlay._Ready();
        return overlay;
    }

    private void RevivalUsesTheFormalSelectionAndSubmitPath()
    {
        using var fixture = new LightbringerHealingPreviewFixture();
        var port = new LightbringerHealingSelectionPort(fixture);
        using var selection = new GameRuntimeBattleSelection();
        selection.Setup(port);
        _test.True(port.Select(selection, "touch").Ok, "A normal equipment healing entry is selectable.");
        _test.False(selection.GetSelectedBattleSkillValidTargetCoordsSnapshotPlain().Contains(fixture.Fallen.GetAnchorCoord()),
            "Ordinary healing never exposes dead targets as valid cells.");
        _test.True(port.Select(selection, "revive").Ok, "A synthetic known revival skill remains selectable after v2 removes production revival.");
        var coords = selection.GetSelectedBattleSkillValidTargetCoordsSnapshotPlain();
        _test.True(coords.Contains(fixture.Fallen.GetAnchorCoord()), "The formal selection projects the valid corpse cell.");
        _test.False(coords.Contains(fixture.Ally.GetAnchorCoord()), "The dead-only revival does not offer a living ally.");
        BattlePreview preview = selection.PreviewSelectedBattleSkillAtCoord(fixture.Fallen.GetAnchorCoord());
        _test.True(preview?.allowed == true && preview.HealingPreviews.Any(entry => entry.Revives),
            "Coordinate hover resolves the corpse through the selected entry and canonical preview.");
        using var adapter = new BattleHudAdapter();
        adapter.SetupRuntimeContext(port);
        _test.True(adapter.BuildRevivalTargetBadges(LightbringerHealingPreviewFixture.RevivalSkillId, coords)
            .TryGetValue(fixture.Fallen.GetAnchorCoord(), out string badge) && badge.Contains("可复起"),
            "The selected corpse cell has a readable production target badge.");
        selection.AttemptBattleMoveTo(fixture.Fallen.GetAnchorCoord());
        _test.Eq(port.IssuedCommands, 1, "Clicking the valid corpse cell submits one actual command.");
        _test.True(fixture.Fallen.IsAlive() && fixture.Fallen.GetCurrentHp() == 1,
            "The selection-produced command completes the actual one-HP revival.");
        _test.Eq(fixture.Fallen.GetCurrentAp(), 0, "Revival grants no immediate AP.");
        _test.Eq(fixture.Fallen.GetCurrentMovePoints(), 0, "Revival grants no immediate movement.");
    }
}
