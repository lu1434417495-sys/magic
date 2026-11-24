using System;
using System.Linq;
using System.Collections.Generic;
using Godot;

public partial class run_eternal_apprentice_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            TestBaseAndThresholds(snapshot);
            TestKnowledgeReplacement(snapshot);
            TestPageAndUsageContracts(snapshot);
            TestRecoveryValidation(snapshot);
            TestModeCrossReferences(snapshot);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Eternal Apprentice v2 production content regression")); }
    }

    private void TestBaseAndThresholds(ContentSnapshot snapshot)
    {
        var set = snapshot.GearSets["eternal_apprentice_set"];
        var members = set.MemberItemIds.Select(id => snapshot.Items[id]).ToArray();
        _test.Eq(members.Length, 10, "Ten members.");
        _test.Eq(members.Select(x => x.ItemId).Distinct().Count(), 10, "Distinct members.");
        _test.Eq(members.Sum(x => x.BuyPrice), 114000, "Approved price.");
        foreach (var expected in new[] { (Id: "armor_ac_bonus", Value: 7), (Id: "hp_max", Value: 40),
            (Id: "mp_max", Value: 80), (Id: "move_point_capacity_bonus", Value: 2) })
            _test.Eq(members.SelectMany(x => x.AttributeModifiers).Where(x => x.AttributeId == expected.Id && x.Mode == "flat").Sum(x => x.Value),
                expected.Value, "Ten-piece fixed base: " + expected.Id);
        _test.True(members.Where(x => x.ItemId == "armor_eternal_apprentice_head" || x.ItemId == "armor_eternal_apprentice_body")
            .All(x => x.MaxDexBonus == 6), "Head and body dexterity caps.");
        _test.Eq(members.SelectMany(x => x.EquipmentSlotIds).Distinct().Count(), 10, "Ten distinct slots.");
        _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "Highest single profession rank twelve acquisition.");
        _test.True(set.Thresholds.Select(x => x.RequiredPieceCount).SequenceEqual(new[] { 3, 6, 9, 10 }), "Thresholds.");
        _test.True(set.Thresholds.All(x => x.MandatoryMemberItemIds.Count == 0), "No obsolete nine-piece book requirement.");
        var equipment = new EquipmentState();
        foreach (StringName id in set.MemberItemIds)
        {
            var item = snapshot.Items[id];
            equipment.SetEquippedEntry(item.EquipmentSlotIds[0], id, item.GetEquipmentSlotIdsTyped(),
                EquipmentInstanceState.CreateInstance(id, "content-test:" + id));
        }
        var derived = GearSetEvaluationService.Evaluate(equipment, snapshot.Items, snapshot.GearSets);
        _test.Eq(derived.AttributeModifiers.Where(x => x.AttributeId == "mp_max").Sum(x => x.Value), 20, "Six pieces add twenty MP, for one hundred total.");
        _test.Eq(derived.ActiveSets.Single(x => x.GearSetId == set.GearSetId).EquippedPieceCount, 10, "Ten actual unique pieces contribute.");
        var hands = snapshot.EquipmentAbilityBindings["binding.equipment.eternal_apprentice.hands"].GetProfiles<EquipmentSpellModifierDefinition>().Single();
        var necklace = snapshot.EquipmentAbilityBindings["binding.equipment.eternal_apprentice.necklace"].GetProfiles<EquipmentSpellModifierDefinition>().Single();
        var three = snapshot.EquipmentAbilityBindings["binding.gear_set.eternal_apprentice.3"].GetProfiles<EquipmentSpellModifierDefinition>().Single();
        _test.Eq(hands.AttackBonus + three.AttackBonus, 3, "Total spell attack bonus.");
        _test.Eq(necklace.DynamicSaveDcBonus + three.DynamicSaveDcBonus, 3, "Total spell DC bonus.");
        _test.Eq(snapshot.EquipmentAbilityBindings["binding.gear_set.eternal_apprentice.6"].GetProfiles<EquipmentSpellModifierDefinition>().Single().MpCostReductionPercent, 20, "Six-piece MP discount.");
        _test.Eq(snapshot.EquipmentAbilityBindings["binding.gear_set.eternal_apprentice.10"].GetProfiles<EquipmentSpellModifierDefinition>().Single().DamagePercentBonus, 20, "Full-set spell damage.");
        var confusion = snapshot.Skills["equipment_eternal_apprentice_inspiration"].CombatProfile.EffectDefinitions.Single();
        _test.True(confusion.ForcedWeaponConfusion && confusion.ForcedWeaponConfusionActivationDamageMaxTriggers == 0,
            "Necklace uses pure confusion without activation damage.");
        _test.True(snapshot.EquipmentAbilityBindings["binding.equipment.eternal_apprentice.badge"].GetProfiles<EquipmentTemporaryHitPointDefinition>().Single().SourceBound,
            "The v2 badge explicitly opts its temporary HP into source-bound cleanup.");
    }

    private void TestKnowledgeReplacement(ContentSnapshot snapshot)
    {
        var bindings = snapshot.EquipmentAbilityBindings;
        var bonuses = new[] { "head", "hands", "cloak" }.SelectMany(id =>
            bindings["binding.equipment.eternal_apprentice." + id].GetProfiles<EquipmentExplorationModifierDefinition>().Select(modifier => new AbilityCheckEquipmentBonus
            {
                ModifierId = modifier.ModifierId, BindingId = bindings["binding.equipment.eternal_apprentice." + id].BindingId,
                CheckKind = AbilityCheckService.Parse(modifier.CheckKind), Bonus = modifier.Bonus,
                ReplacementGroupId = modifier.ReplacementGroupId, EnvironmentTag = modifier.EnvironmentTag,
            })).ToList();
        int Bonus(AbilityCheckKind kind) => AbilityCheckService.GetAppliedEquipmentBonuses(kind, bonuses, Array.Empty<StringName>()).Sum(x => x.Bonus);
        _test.Eq(Bonus(AbilityCheckKind.Arcana), 5, "Hat beats hands without stacking.");
        _test.Eq(Bonus(AbilityCheckKind.Nature), 3, "Cloak nature.");
        bonuses.AddRange(bindings["binding.gear_set.eternal_apprentice.3"].GetProfiles<EquipmentExplorationModifierDefinition>().Select(modifier => new AbilityCheckEquipmentBonus
        {
            ModifierId = modifier.ModifierId, BindingId = "binding.gear_set.eternal_apprentice.3",
            CheckKind = AbilityCheckService.Parse(modifier.CheckKind), Bonus = modifier.Bonus,
            ReplacementGroupId = modifier.ReplacementGroupId, EnvironmentTag = modifier.EnvironmentTag,
        }));
        _test.Eq(Bonus(AbilityCheckKind.Arcana), 5, "Three-piece knowledge does not add to the hat.");
        _test.Eq(Bonus(AbilityCheckKind.Nature), 4, "Three-piece nature upgrades the cloak.");
        _test.Eq(Bonus(AbilityCheckKind.Religion), 4, "Three-piece religion upgrades the cloak.");
    }

    private void TestPageAndUsageContracts(ContentSnapshot snapshot)
    {
        var bindings = snapshot.EquipmentAbilityBindings;
        var binding = bindings["binding.equipment.eternal_apprentice.ring_1"];
        var ring = binding.GetProfiles<EquipmentTemporarySkillProfileDefinition>().Single();
        _test.Eq(ring.ObservationRadius, 6, "Ring radius.");
        _test.Eq(ring.ObservationCapacity, 4, "Ring keeps four observations.");
        _test.Eq(ring.Actions.Count(x => x.Kind == EquipmentTemporarySkillActionKind.Copy), 6, "Six observed spell sources.");
        _test.Eq(ring.Actions.Count(x => x.Kind == EquipmentTemporarySkillActionKind.Study), 3, "Three fixed tool sources.");
        _test.True(ring.Actions.All(x => x.MaxUses == 1 && x.DurationTu == 300), "Every page authorizes one cast for 300 TU.");
        _test.True(ring.Actions.Where(x => x.Kind == EquipmentTemporarySkillActionKind.Copy).All(x => x.Level == 3 && x.UpgradedLevel == 5
            && x.UpgradedMaxUses == 1 && x.UpgradedDurationTu == 300 && x.UpgradeRequiredTraitId == "gear_set.eternal_apprentice.10"), "Observed-level caps.");
        _test.True(ring.Actions.Where(x => x.Kind == EquipmentTemporarySkillActionKind.Study).All(x => x.Level == 5), "Predefined tools are fixed at five.");
        _test.True(bindings["binding.gear_set.eternal_apprentice.9"].GrantedActions.Count == 0, "Nine-piece bonus has no obsolete study or review actions.");
        foreach (var grant in binding.GrantedActions)
        {
            var skill = snapshot.Skills[grant.SkillId];
            _test.True(skill.LearnSource == "internal" && skill.CombatProfile.ApCost == 0 && skill.CombatProfile.MpCost == 0
                && skill.CombatProfile.EffectDefinitions.Count == 0, "Preparation is an internal zero-cost access command.");
        }
        foreach (var contract in new[]
        {
            (Id: "ring_1", Count: 9, Period: EquipmentAbilityUsagePeriodKind.PerWorldDay, Uses: 1),
            (Id: "ring_2", Count: 3, Period: EquipmentAbilityUsagePeriodKind.PerBattle, Uses: 1),
            (Id: "trinket", Count: 1, Period: EquipmentAbilityUsagePeriodKind.PerWorldDay, Uses: 1),
            (Id: "necklace", Count: 1, Period: EquipmentAbilityUsagePeriodKind.PerWorldDay, Uses: 2),
            (Id: "badge", Count: 1, Period: EquipmentAbilityUsagePeriodKind.PerBattle, Uses: 1),
        })
        {
            var grants = bindings["binding.equipment.eternal_apprentice." + contract.Id].GrantedActions;
            _test.Eq(grants.Count, contract.Count, "Action count: " + contract.Id);
            _test.True(grants.All(x => x.UsageOwnerKind == EquipmentAbilityUsageOwnerKind.EquipmentInstance
                && x.UsagePeriodKind == contract.Period && x.MaxUsesPerPeriod == contract.Uses), "Usage contract: " + contract.Id);
            _test.Eq(grants.Select(x => x.UsageGroupId).Distinct().Count(), 1, "Alternatives share quota: " + contract.Id);
        }
    }

    private void TestModeCrossReferences(ContentSnapshot snapshot)
    {
        var binding = snapshot.EquipmentAbilityBindings["binding.equipment.eternal_apprentice.ring_1"];
        var original = binding.GetProfiles<EquipmentTemporarySkillProfileDefinition>().Single();
        IReadOnlyList<string> Validate(string setId, string requiredTrait, StringName sourceTrait)
        {
            var profile = new EquipmentTemporarySkillProfileDefinition
            {
                ProfileId = original.ProfileId, ObservationRadius = original.ObservationRadius,
                ObservationCapacity = original.ObservationCapacity, AllowedSkillIds = original.AllowedSkillIds,
                Actions = original.Actions, ModeGearSetId = setId, ModeRequiredTraitId = requiredTrait,
                ModeUsageId = original.ModeUsageId, ModeMaxPages = original.ModeMaxPages,
            };
            var candidate = binding with { TraitId = sourceTrait, Profiles = binding.Profiles.With(profile) };
            return GearSetContentRegistry.ValidateTemporarySkillModeReferences(snapshot.GearSets, snapshot.Items,
                new Dictionary<StringName, EquipmentAbilityBindingDefinition> { [candidate.BindingId] = candidate });
        }
        _test.Eq(Validate("eternal_apprentice_set", "gear_set.eternal_apprentice.10", binding.TraitId).Count, 0,
            "Real ring mode resolves its own full-set threshold and member source.");
        _test.True(Validate("missing.set", "gear_set.eternal_apprentice.10", binding.TraitId)
            .Any(error => error.Contains("mode_gear_set_id", StringComparison.Ordinal)),
            "A nonempty unknown mode set is rejected by the complete content graph.");
        _test.True(Validate("eternal_apprentice_set", "gear_set.eternal_apprentice.3", binding.TraitId)
            .Any(error => error.Contains("full-piece threshold", StringComparison.Ordinal)),
            "A known trait from the same set's lower threshold cannot authorize full-set mode.");
        _test.True(Validate("eternal_apprentice_set", "equipment.eternal_apprentice.ring_1", binding.TraitId)
            .Any(error => error.Contains("full-piece threshold", StringComparison.Ordinal)),
            "A known single-item trait cannot authorize full-set mode.");
        _test.True(Validate("eternal_apprentice_set", "gear_set.eternal_apprentice.10", "gear_set.eternal_apprentice.10")
            .Any(error => error.Contains("fixed trait on a member item", StringComparison.Ordinal)),
            "The page source must be an actual fixed member-item trait.");
    }

    private void TestRecoveryValidation(ContentSnapshot snapshot)
    {
        var book = snapshot.EquipmentAbilityBindings["binding.equipment.eternal_apprentice.trinket"].GetProfiles<EquipmentGrantedResourceRecoveryDefinition>().Single();
        var heal = snapshot.EquipmentAbilityBindings["binding.equipment.eternal_apprentice.ring_2"].GetProfiles<EquipmentGrantedResourceRecoveryDefinition>().Single();
        _test.Eq(book.ResolveMpAmount(503, 1, true), 100, "Percentage recovery rounds down.");
        _test.Eq(book.ResolveMpAmount(503, 500, true), 3, "MP recovery is capped by missing MP.");
        _test.Eq(book.ResolveMpAmount(503, 1, false), 0, "Recovery cannot establish a locked MP resource.");
        _test.Eq(heal.ResolveHpAmount(503, 1), 100, "HP recovery rounds down.");
        _test.Eq(heal.ResolveHpAmount(503, 0), 0, "Recovery never revives.");
        foreach (var recovery in new[]
        {
            new EquipmentGrantedResourceRecoveryImportModel { granted_action_id = "test.recover", mp_amount = 1, mp_max_percent = 20 },
            new EquipmentGrantedResourceRecoveryImportModel { granted_action_id = "test.recover", hp_max_percent = 101 },
            new EquipmentGrantedResourceRecoveryImportModel { granted_action_id = "test.recover" },
        })
        {
            var binding = new EquipmentAbilityBindingImportModel
            {
                binding_id = "test.recovery",
                granted_actions = new[] { new EquipmentGrantedActionImportModel
                { granted_action_id = "test.recover", skill_id = "equipment_eternal_apprentice_read_mp", max_uses_per_period = 1 } },
                granted_resource_recoveries = new[] { recovery },
            };
            var errors = new List<string>();
            EquipmentAbilityBindingValidator.ValidateGrantedResourceRecoveries(binding,
                new EquipmentAbilityContentValidationContext { KnownSkillDefinitions = snapshot.Skills }, errors);
            _test.True(errors.Any(x => x.Contains("EQA_GRANTED_RESOURCE_RECOVERY_INVALID", StringComparison.Ordinal)), "Ambiguous, unbounded or empty recovery formula is rejected.");
        }
    }
}
