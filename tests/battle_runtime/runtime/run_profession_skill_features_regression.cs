using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_profession_skill_features_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            var content = GameSessionTestFactory.GetProcessSnapshot();
            CheckQuotesAndPayment(content);
            CheckEquipmentEntryKeepsFullPrice(content);
            CheckSaveResolution(content);
            CheckProjectionCloneAndCodec(content);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Profession skill features regression"));
    }

    private void CheckQuotesAndPayment(ContentSnapshot content)
    {
        var skill = TestSkillDefinitionProjection.BuildSkill("profession_cost_probe", tags: new StringName[] { "melee" },
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("profession_cost_probe", apCost: 1, staminaCost: 30));
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill });
            var unit = Unit();
            var state = BattleTestFixture.BuildFlatState("profession_cost", new(8, 8));
            BattleTestFixture.InstallUnits(state, new[] { unit }, Array.Empty<BattleUnitState>());
            runtime.SetupStateForTests(state);
            unit.SetKnownActiveSkillIds(new[] { skill.SkillId });
            unit.SetKnownSkillLevelTyped(skill.SkillId, 1);
            int[] expected = { 30, 29, 27, 26, 24, 23 };
            for (int rank = 0; rank <= 20; rank++)
            {
                var progress = Progress(rank, skill.SkillId);
                unit.SetProfessionFeaturesTyped(ProfessionRankFeatureRules.Resolve(progress, content.Professions), progress);
                int quote = runtime._get_effective_skill_resource_costs(unit, skill).StaminaCost;
                _test.Eq(quote, expected[rank / 4], $"Rank {rank}: formal startup quote uses the active profession tier.");
                _test.Eq(runtime._skill_turn_resolver.GetEffectiveSkillResourceCosts((BattleUnitReadView)unit, skill).StaminaCost,
                    quote, "Read-only preview quotes match the execution owner.");
            }
            unit.SetCurrentStamina(23); unit.SetCurrentAp(2);
            _test.Eq(runtime.GetSkillCastBlockReason(unit, skill), BattleSkillCastBlockReasonKind.None,
                "A character with only the discounted stamina amount may legally cast.");
            var transaction = runtime._skill_turn_resolver.BuildSkillCostTransaction(unit, skill);
            _test.Eq(transaction.StaminaCost, 23, "Transaction stores the actual discounted amount.");
            _test.Eq(runtime._skill_turn_resolver.BuildSkillCostTransaction(unit, skill, 7).StaminaCost, 30,
                "Additional stamina is added after the startup discount.");
            _test.True(runtime._skill_turn_resolver.ConsumeSkillCosts(unit, skill), "Formal cost consumption succeeds.");
            _test.Eq(unit.GetCurrentStamina(), 0, "Payment deducts exactly the quote.");
            _test.Eq(unit.GetCurrentAp(), 1, "The discount does not reduce AP.");
            runtime._skill_turn_resolver.RefundSkillCostTransaction(unit, transaction, PendingCastRefundPolicy.HalfResources);
            _test.Eq(unit.GetCurrentStamina(), 11, "Cancellation refunds half of actual payment, not the original thirty.");
            unit.CurrentSkillProgressionEligibility = SkillProgressionEligibility.Ineligible;
            _test.Eq(runtime._get_effective_skill_resource_costs(unit, skill).StaminaCost, 30,
                "Temporary/equipment entries do not inherit learned-core efficiency.");
            unit.CurrentSkillProgressionEligibility = SkillProgressionEligibility.Eligible;
            var wrongOwner = Progress(20, skill.SkillId, "another_profession");
            unit.SetProfessionFeaturesTyped(ProfessionRankFeatureRules.Resolve(Progress(20), content.Professions), wrongOwner);
            _test.Eq(runtime._get_effective_skill_resource_costs(unit, skill).StaminaCost, 30, "Another profession's core does not benefit.");
            var proper = Progress(20, skill.SkillId);
            unit.SetProfessionFeaturesTyped(ProfessionRankFeatureRules.Resolve(proper, content.Professions), proper);
            foreach (int cost in new[] { 0, 1, 5, 10, 20, 30, 50 })
            {
                var raw = new CombatSkillResourceCosts(1, 0, cost, 0, 0);
                _test.Eq(BattleProfessionSkillRules.ApplyStartupDiscount(unit, skill, raw).StaminaCost,
                    cost == 0 ? 0 : Math.Max(1, (cost * 75 + 99) / 100), "Startup rounding and positive minimum.");
                _test.Eq(BattleProfessionSkillRules.ApplyStartupDiscount(unit, skill, raw with { ApCost = 0 }).StaminaCost,
                    cost, "Zero-AP actions do not receive the discount.");
            }
        }
        finally { runtime.Dispose(); }
    }

    private void CheckSaveResolution(ContentSnapshot content)
    {
        var unit = Unit();
        unit.SetProfessionFeaturesTyped(ProfessionRankFeatureRules.Resolve(Progress(20), content.Professions));
        foreach (StringName tag in new StringName[] { "frightened", "dragon_frightful_presence", "charm", "poison" })
        {
            var effect = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: 4,
                saveAbility: "willpower", saveDc: 14, saveTag: tag);
            int bonus = tag == "poison" ? 0 : 4;
            _test.Eq(BattleSaveResolver.ResolveSaveResult(null, unit, effect, BattleSaveContext.WithSaveRollOverride(10)).Bonus,
                bonus, "Only approved mental save tags receive the profession bonus.");
            _test.Eq(BattleSaveResolver.EstimateSaveSuccessProbabilityResult(null, unit, effect).Bonus,
                bonus, "Canonical probability preview consumes the same save contribution.");
        }
        var fear = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "fire", power: 4,
            saveAbility: "willpower", saveDc: 14, saveTag: "frightened");
        unit.SetStatusEffect(new BattleStatusEffectState { status_id = "save_peer", duration = -1, stacks = 1, save_bonus = 2 });
        unit.ReplaceSaveTagBonusesTyped(new Dictionary<StringName, int> { ["frightened"] = 2 });
        _test.Eq(BattleSaveResolver.ResolveSaveResult(null, unit, fear, BattleSaveContext.WithSaveRollOverride(10)).Bonus,
            4, "Existing positive status and trait contributions aggregate before profession highest-only comparison.");
        unit.ReplaceSaveTagBonusesTyped(new Dictionary<StringName, int> { ["frightened"] = 6 });
        _test.Eq(BattleSaveResolver.ResolveSaveResult(null, unit, fear, BattleSaveContext.WithSaveRollOverride(10)).Bonus,
            8, "A stronger existing aggregate is preserved.");
        unit.ReplaceSaveTagBonusesTyped(new Dictionary<StringName, int> { ["frightened"] = -2 });
        _test.Eq(BattleSaveResolver.ResolveSaveResult(null, unit, fear, BattleSaveContext.WithSaveRollOverride(10)).Bonus,
            2, "Highest-only profession comparison does not erase a negative penalty.");
    }

    private void CheckEquipmentEntryKeepsFullPrice(ContentSnapshot content)
    {
        var damage = TestSkillDefinitionProjection.BuildEffect("damage", damageTag: "physical_slash", power: 5);
        var skill = TestSkillDefinitionProjection.BuildSkill("profession_shared_entry", tags: new StringName[] { "melee" },
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("profession_shared_entry", effects: new[] { damage },
                apCost: 1, staminaCost: 30, rangeValue: 3, attackResolutionMode: "direct_effect"));
        var binding = new EquipmentAbilityBindingDefinition
        {
            BindingId = "profession_entry_binding",
            GrantedActions = new[] { new EquipmentGrantedActionDefinition
            {
                GrantedActionId = "shared_action", GrantedKind = EquipmentGrantedActionKind.Skill,
                SkillId = skill.SkillId, SkillLevel = 1,
            } },
        };
        var skills = new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill };
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition> { [binding.BindingId] = binding };
        var actor = Unit();
        var enemy = BattleTestFixture.BuildUnit("entry_target", "enemy", new(2, 1), currentHp: 100);
        using var fixture = BattleTestFixture.CreateFlatBattle("profession_entry", new(6, 6), new[] { actor }, new[] { enemy });
        fixture.Runtime.setup(skill_definitions: skills, equipment_ability_bindings: bindings);
        fixture.Runtime.SetupStateForTests(fixture.State);
        actor.SetKnownActiveSkillIds(new[] { skill.SkillId }); actor.SetKnownSkillLevelTyped(skill.SkillId, 1);
        var progress = Progress(20, skill.SkillId);
        actor.SetProfessionFeaturesTyped(ProfessionRankFeatureRules.Resolve(progress, content.Professions), progress);
        actor.ReplaceEquipmentAbilityProjectionTyped(new[] { new BattleEquipmentAbilitySourceState
        {
            EffectiveInstanceKey = "entry_probe", SourceEquipmentInstanceId = "entry_probe", EquipmentDefId = "entry_probe",
            SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment, AbilityIds = new() { binding.BindingId },
        } }, Array.Empty<BattleTemporalProgressModifierState>());
        var entries = new BattleSkillAvailabilityService(skills, bindings).BuildView(new BattleSkillAvailabilityQuery
        {
            User = actor, BattleState = fixture.State, IncludeEquipmentSkills = true,
        });
        var known = entries.SkillEntries.Single(e => e.EntryRef.SourceKind == BattleSkillEntrySourceKind.KnownSkill);
        var equipped = entries.SkillEntries.Single(e => e.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill);
        BattleCommand Command(BattleAvailableSkillEntry entry)
        {
            var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id,
                skill_id = skill.SkillId, skill_entry_id = entry.EntryRef.SkillEntryId,
                target_unit_id = enemy.unit_id, target_coord = enemy.GetAnchorCoord() };
            command.AddTargetUnitId(enemy.unit_id); return command;
        }
        actor.SetCurrentStamina(23);
        _test.Eq(fixture.Runtime.GetBattleSkillEntryCastBlockMessage(actor, known), "", "Known core entry remains affordable at23 stamina.");
        _test.True(fixture.Runtime.GetBattleSkillEntryCastBlockMessage(actor, equipped) != "", "Equipment entry of the same learned core still requires30.");
        var equipmentCommand = Command(equipped);
        var preview = fixture.Runtime.PreviewCommand(equipmentCommand);
        try { _test.False(preview.allowed, "Formal equipment command preview cannot borrow learned-core efficiency."); }
        finally { BattleTestFixture.DisposeBattlePreview(preview); }
        _test.True(actor.ProfessionStartupDiscountEligible, "Entry quotation does not mutate the live command scope.");
        actor.SetCurrentStamina(30); actor.SetCurrentAp(2);
        using (var result = fixture.Runtime.IssueCommand(equipmentCommand))
            _test.Eq(actor.GetCurrentStamina(), 0, "Actual equipment entry pays full30 even when its skill is a learned profession core.");
        _test.True(actor.ProfessionStartupDiscountEligible, "Equipment execution restores the ordinary command scope.");
        actor.SetCurrentStamina(30); actor.SetCurrentAp(2);
        var knownCommand = Command(known);
        using (var result = fixture.Runtime.IssueCommand(knownCommand))
            _test.Eq(actor.GetCurrentStamina(), 7, "The same skill through its known entry pays23 on the next command.");
        var passive = TestSkillDefinitionProjection.BuildSkill("profession_passive_probe", skillType: "passive", tags: new StringName[] { "melee" },
            combatProfile: skill.CombatProfile);
        _test.Eq(BattleProfessionSkillRules.ApplyStartupDiscount(actor, passive, new(1, 0, 30, 0, 0)).StaminaCost, 30,
            "Passive definitions with a diagnostic combat profile cannot receive startup efficiency.");
    }

    private void CheckProjectionCloneAndCodec(ContentSnapshot content)
    {
        var progress = Progress(20, "core_probe");
        var unit = Unit();
        unit.SetProfessionFeaturesTyped(ProfessionRankFeatureRules.Resolve(progress, content.Professions), progress);
        unit.ProfessionDefenseNextEligibleTu = 80;
        unit.ProfessionDeathSequence = 2;
        unit.UsedProfessionRecoveryFeatureIds.Add("warrior:unyielding");
        var clone = unit.DuplicateForPreview();
        clone.ProfessionDefenseNextEligibleTu = 160;
        clone.UsedProfessionRecoveryFeatureIds.Clear();
        _test.Eq(unit.ProfessionDefenseNextEligibleTu, 80, "Detached preview does not modify the live defense clock.");
        _test.Eq(unit.UsedProfessionRecoveryFeatureIds.Count, 1, "Detached preview owns an independent recovery ledger.");
        using var payload = unit.ToDictionaryLease(LifetimeDomain.Request, "profession-feature-roundtrip");
        var restored = BattleUnitState.FromDictionary(payload.Value);
        _test.True(restored != null, "Current strict unit codec accepts the new profession state.");
        if (restored == null) return;
        _test.Eq(restored.ProfessionFeatures.Count, 5, "Codec restores every effective profession feature.");
        _test.Eq(restored.ProfessionDefenseNextEligibleTu, 80, "Codec preserves the shared defense deadline.");
        _test.Eq(restored.ProfessionDeathSequence, 2L, "Codec preserves death identity within a root.");
        _test.True(restored.UsedProfessionRecoveryFeatureIds.Contains("warrior:unyielding"), "Codec cannot renew spent recovery.");
        _test.Eq(restored.ProfessionCoreAssignments["core_probe"], new StringName("warrior"), "Codec preserves exact core ownership.");
        restored.SetProfessionFeaturesTyped(Array.Empty<ActiveProfessionFeature>(), progress);
        restored.SetProfessionFeaturesTyped(ProfessionRankFeatureRules.Resolve(progress, content.Professions), progress);
        _test.Eq(restored.ProfessionDefenseNextEligibleTu, 80, "Profession refresh preserves per-battle deadlines.");
        _test.Eq(restored.UsedProfessionRecoveryFeatureIds.Count, 1, "Profession refresh preserves per-battle usage.");
        var freshBattle = Unit();
        freshBattle.SetProfessionFeaturesTyped(ProfessionRankFeatureRules.Resolve(progress, content.Professions), progress);
        _test.Eq(freshBattle.ProfessionDefenseNextEligibleTu, 0, "A newly constructed battle starts with an available defense.");
        _test.Eq(freshBattle.UsedProfessionRecoveryFeatureIds.Count, 0, "A new battle renews the recovery allowance.");
    }

    private static UnitProgress Progress(int rank, StringName skill = default, StringName owner = default)
    {
        var progress = new UnitProgress();
        var profession = new UnitProfessionProgress { profession_id = owner == null || owner == "" ? new StringName("warrior") : owner, rank = rank };
        if (skill != null && skill != "")
        {
            progress.SetSkillProgress(new UnitSkillProgress { skill_id = skill, is_learned = true, is_core = true, skill_level = 1 });
            profession.core_skill_ids.Add(skill);
        }
        progress.SetProfessionProgress(profession);
        return progress;
    }

    private static BattleUnitState Unit()
    {
        var unit = BattleTestFixture.BuildUnit("profession_actor", "player", new(1, 1), currentHp: 100);
        unit.attribute_snapshot.SetValue("hp_max", 100);
        unit.attribute_snapshot.SetValue("stamina_max", 100);
        unit.attribute_snapshot.SetValue("willpower", 10);
        unit.SetCurrentStamina(100); unit.SetCurrentAp(2);
        return unit;
    }
}
