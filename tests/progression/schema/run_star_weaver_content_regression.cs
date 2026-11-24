using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_star_weaver_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            TestStrictAbilityValidation();
            GearSetDefinition set = snapshot.GearSets["star_weaver_11_set"];
            ItemDefinition[] members = set.MemberItemIds.Select(id => snapshot.Items[id]).ToArray();
            _test.Eq(members.Length, 10, "Production snapshot publishes ten members.");
            _test.Eq(members.Select(x => x.ItemId).Distinct().Count(), 10, "Member ids are unique.");
            _test.Eq(members.SelectMany(x => x.EquipmentSlotIds).Distinct().Count(), 10,
                "The set occupies ten distinct non-weapon slots.");
            _test.Eq(members.Sum(x => x.BuyPrice), 120000, "Approved buy-price total.");
            _test.Eq(members.Sum(x => x.SellPrice), 60000, "Approved sell-price total.");
            AssertFlatTotal(members, "armor_ac_bonus", 8);
            AssertFlatTotal(members, "hp_max", 50);
            AssertFlatTotal(members, "mp_max", 100);
            AssertFlatTotal(members, "attack_bonus", 1);
            AssertFlatTotal(members, "move_point_capacity_bonus", 2);
            _test.True(set.Thresholds.Select(x => x.RequiredPieceCount).SequenceEqual(new[] { 3, 6, 9, 10 }),
                "Approved 3/6/9/10 threshold topology.");
            _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12,
                "Acquisition begins at highest profession rank 12.");
            _test.Eq(members.Single(x => x.ItemId == "armor_star_weaver_head_11").MaxDexBonus, 6,
                "The crown is light armor.");
            _test.Eq(members.Single(x => x.ItemId == "armor_star_weaver_body_11").MaxDexBonus, 6,
                "The robe is light armor.");
            TestPredeterminedRollProfiles(snapshot);
            TestSpellAndAuraTotals(snapshot);
            TestExplorationChecks(snapshot);
            TestGrantedSkills(snapshot);
            TestFatalProtection(snapshot);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Star Weaver production content regression"));
    }

    private void AssertFlatTotal(IEnumerable<ItemDefinition> members, string attributeId, int expected) =>
        _test.Eq(
            members.SelectMany(x => x.AttributeModifiers)
                .Where(x => x.AttributeId == attributeId && x.Mode == "flat")
                .Sum(x => x.Value),
            expected,
            $"Approved fixed total: {attributeId}."
        );

    private void TestStrictAbilityValidation()
    {
        EquipmentAbilityBindingImportModel invalidRolls = PredeterminedBinding(
            "binding.test.star_weaver.invalid_rolls",
            "gear_set_threshold",
            new EquipmentPredeterminedRollProfileImportModel
            {
                kind = "pool",
                profile_id = "invalid_rolls",
                pool_id = "test_pool",
                display_name = "test",
                priority = 1,
                range = 8,
                duration_tu = 360,
                slots = new[]
                {
                    new EquipmentPredeterminedRollSlotImportModel
                    {
                        slot_id = "zero",
                        natural_roll = 0,
                    },
                    new EquipmentPredeterminedRollSlotImportModel
                    {
                        slot_id = "twenty_one",
                        natural_roll = 21,
                    },
                },
                allow_enemy_save = true,
            }
        );
        IReadOnlyList<string> rollErrors = Validate(invalidRolls);
        _test.Eq(
            rollErrors.Count(error => error.Contains(
                "EQA_PREDETERMINED_ROLL_NATURAL_ROLL_INVALID",
                StringComparison.Ordinal
            )),
            2,
            "Strict validator rejects both d20 values outside 1..20."
        );

        EquipmentAbilityBindingImportModel duplicateSlots = PredeterminedBinding(
            "binding.test.star_weaver.duplicate_slots",
            "gear_set_threshold",
            new EquipmentPredeterminedRollProfileImportModel
            {
                kind = "pool",
                profile_id = "duplicate_slots",
                pool_id = "test_pool",
                display_name = "test",
                priority = 1,
                range = 8,
                duration_tu = 360,
                slots = new[]
                {
                    new EquipmentPredeterminedRollSlotImportModel
                    {
                        slot_id = "same",
                        natural_roll = 1,
                    },
                    new EquipmentPredeterminedRollSlotImportModel
                    {
                        slot_id = "same",
                        natural_roll = 20,
                    },
                },
                allow_enemy_save = true,
            }
        );
        _test.True(
            ContainsError(Validate(duplicateSlots), "EQA_PREDETERMINED_ROLL_DUPLICATE_SLOT_ID"),
            "Strict validator rejects duplicate pool slot ids even when d20 values differ."
        );

        EquipmentAbilityBindingImportModel fixedWithoutDailyUsage = PredeterminedBinding(
            "binding.test.star_weaver.fixed_usage",
            "equipment_fixed",
            new EquipmentPredeterminedRollProfileImportModel
            {
                kind = "fixed",
                profile_id = "fixed_usage",
                pool_id = "fixed_pool",
                display_name = "test",
                priority = 1,
                range = 8,
                duration_tu = 360,
                natural_roll = 20,
                slots = Array.Empty<EquipmentPredeterminedRollSlotImportModel>(),
            }
        );
        _test.True(
            ContainsError(
                Validate(fixedWithoutDailyUsage),
                "EQA_PREDETERMINED_ROLL_FIXED_USAGE_INVALID"
            ),
            "Strict validator rejects a fixed d20 grant without persistent daily usage."
        );

        var wrongFatalReference = new EquipmentAbilityBindingImportModel
        {
            binding_id = "binding.test.star_weaver.wrong_fatal_reference",
            trait_id = "trait.test.star_weaver",
            override_mode = "add",
            allowed_source_kinds = new[] { "gear_set_threshold" },
            fatal_intercepts = new[]
            {
                new EquipmentFatalInterceptImportModel
                {
                    intercept_id = "existing_fatal",
                    resolution_order = 10,
                    protection_priority = 100,
                    usage_period_kind = "per_world_day",
                    max_attempts_per_period = 1,
                    consume_on_attempt = false,
                    recovery_kind = "max_hp_percent",
                    recovery_minimum_hp = 30,
                    recovery_percent_basis_points = 3500,
                },
            },
            temporary_hit_points = new[]
            {
                new EquipmentTemporaryHitPointImportModel
                {
                    profile_id = "wrong_fatal_reference",
                    trigger = "fatal_intercept",
                    radius = 0,
                    max_targets = 1,
                    trigger_self_only = true,
                    minimum = 40,
                    maximum = 40,
                    duration_tu = 360,
                    replacement_group_id = "global_temporary_hit_points",
                    priority = 100,
                    fatal_intercept_id = "missing_fatal",
                },
            },
        };
        _test.True(
            ContainsError(Validate(wrongFatalReference), "EQA_TEMPORARY_HP_INVALID"),
            "Strict validator rejects fatal temporary HP that names no intercept in its binding."
        );
    }

    private static EquipmentAbilityBindingImportModel PredeterminedBinding(
        string bindingId,
        string sourceKind,
        EquipmentPredeterminedRollProfileImportModel profile
    ) => new()
    {
        binding_id = bindingId,
        trait_id = "trait.test.star_weaver",
        override_mode = "add",
        allowed_source_kinds = new[] { sourceKind },
        predetermined_roll_profiles = new[] { profile },
    };

    private static IReadOnlyList<string> Validate(
        EquipmentAbilityBindingImportModel binding
    )
    {
        var validator = new EquipmentAbilityBindingValidator(
            EquipmentAbilityBuiltInHandlerSpecs.BuildConditionSpecs(),
            EquipmentAbilityBuiltInHandlerSpecs.BuildActionSpecs(),
            EquipmentAbilityBuiltInHandlerSpecs.BuildTriggerTimingSpecs()
        );
        var errors = new List<string>();
        validator.ValidateBinding(
            binding,
            new EquipmentAbilityContentValidationContext
            {
                KnownTraitIds = new HashSet<StringName> { "trait.test.star_weaver" },
                KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
                WindupSkillIds = new HashSet<StringName>(),
                KnownStatusIds = new HashSet<StringName>(),
            },
            new Dictionary<StringName, EquipmentAbilityBindingDefinition>(),
            errors
        );
        return errors;
    }

    private static bool ContainsError(IEnumerable<string> errors, string code) =>
        errors.Any(error => (error ?? "").Contains(code, StringComparison.Ordinal));

    private void TestPredeterminedRollProfiles(ContentSnapshot snapshot)
    {
        EquipmentPredeterminedRollProfileDefinition six = Profile(snapshot,
            "binding.gear_set.star_weaver_11.6.foresee_future", EquipmentPredeterminedRollProfileKind.Pool);
        EquipmentPredeterminedRollProfileDefinition nine = Profile(snapshot,
            "binding.gear_set.star_weaver_11.9.northern_array", EquipmentPredeterminedRollProfileKind.Recovery);
        EquipmentPredeterminedRollProfileDefinition ten = Profile(snapshot,
            "binding.gear_set.star_weaver_11.10.fate_veil", EquipmentPredeterminedRollProfileKind.Pool);
        EquipmentPredeterminedRollProfileDefinition mirror = Profile(snapshot,
            "binding.equipment.star_weaver_11.trinket", EquipmentPredeterminedRollProfileKind.Fixed);

        _test.True(six.Slots.Select(x => x.SlotId.ToString()).SequenceEqual(
            new[] { "adverse_a", "middle", "favorable", "excellent_a" }),
            "Six-piece pool has four stable slot ids.");
        _test.True(six.Slots.Select(x => x.NaturalRoll).SequenceEqual(new[] { 3, 8, 15, 19 }),
            "Six-piece pool preserves approved values.");
        _test.True(ten.Slots.Select(x => x.SlotId.ToString()).SequenceEqual(
            new[] { "adverse_a", "middle", "favorable", "excellent_a", "adverse_b", "excellent_b" }),
            "Ten-piece pool upgrades four stable slots and appends two distinct ids.");
        _test.True(ten.Slots.Select(x => x.NaturalRoll).SequenceEqual(new[] { 1, 15, 18, 20, 1, 20 }),
            "Ten-piece pool preserves duplicate d20 values under distinct slot ids.");
        _test.Eq(six.PoolId, ten.PoolId, "Six and ten pieces address one battle pool.");
        _test.Eq(nine.PoolId, ten.PoolId, "Nine-piece recovery binds to the same pool.");
        _test.Eq(nine.MpRecovery, 10, "Each eligible set omen redeems ten MP.");
        _test.Eq(mirror.NaturalRoll, 20, "Mirror grants a fixed natural 20.");
        _test.Eq(mirror.Range, 8, "Mirror preparation range.");
        _test.Eq(mirror.DurationTu, 360, "Mirror omen duration.");
        _test.False(mirror.AllowEnemySave, "Mirror cannot target an enemy save.");
        _test.Eq(mirror.UsagePeriodKind, EquipmentAbilityUsagePeriodKind.PerWorldDay,
            "Mirror uses persistent world-day usage.");
        _test.Eq(mirror.MaxUsesPerPeriod, 2, "Mirror provides two distinct daily grants.");
    }

    private void TestSpellAndAuraTotals(ContentSnapshot snapshot)
    {
        EquipmentAbilityBindingDefinition body = Binding(snapshot, "binding.equipment.star_weaver_11.body");
        EquipmentAbilityBindingDefinition hands = Binding(snapshot, "binding.equipment.star_weaver_11.hands");
        EquipmentAbilityBindingDefinition three = Binding(snapshot, "binding.gear_set.star_weaver_11.3.starlight_glimmer");
        EquipmentAbilityBindingDefinition six = Binding(snapshot, "binding.gear_set.star_weaver_11.6.foresee_future");
        EquipmentAbilityBindingDefinition nine = Binding(snapshot, "binding.gear_set.star_weaver_11.9.northern_array");
        EquipmentAbilityBindingDefinition ten = Binding(snapshot, "binding.gear_set.star_weaver_11.10.fate_veil");
        _test.Eq(body.GetProfiles<EquipmentSpellModifierDefinition>().Single().DynamicSaveDcBonus, 2, "Robe dynamic spell DC.");
        _test.Eq(hands.GetProfiles<EquipmentSpellModifierDefinition>().Single().AttackBonus, 2, "Bracers spell attack bonus.");
        _test.Eq(three.GetProfiles<EquipmentSpellModifierDefinition>().Single().AttackBonus, 2, "Three-piece spell attack bonus.");
        _test.Eq(three.GetProfiles<EquipmentSpellModifierDefinition>().Single().DynamicSaveDcBonus, 2, "Three-piece dynamic spell DC.");
        _test.Eq(six.GetProfiles<EquipmentSpellModifierDefinition>().Single().DamagePercentBonus, 30, "Six-piece spell damage tier.");
        _test.Eq(ten.GetProfiles<EquipmentSpellModifierDefinition>().Single().DamagePercentBonus, 50, "Ten-piece replacement spell damage tier.");
        _test.Eq(nine.GetProfiles<EquipmentSpellModifierDefinition>().Single().MpCostReductionPercent, 30, "Nine-piece spell MP reduction.");
        _test.Eq(nine.GetProfiles<EquipmentCheckAuraDefinition>().Single().SaveBonus, 3, "Nine-piece save aura.");
        _test.Eq(Binding(snapshot, "binding.equipment.star_weaver_11.ring_2").GetProfiles<EquipmentCheckAuraDefinition>().Single().SaveBonus,
            2, "Galaxy ring grants all six saves.");
        EquipmentControlSaveBonusDefenseDefinition boots = Binding(
            snapshot,
            "binding.equipment.star_weaver_11.feet"
        ).GetProfiles<EquipmentDefenseProfileDefinition>().OfType<EquipmentControlSaveBonusDefenseDefinition>().Single();
        _test.True(boots.Bonus == 3 && boots.ForcedMove && boots.Prone,
            "Star-step boots grant +3 only to forced-move and prone saves.");
    }

    private void TestExplorationChecks(ContentSnapshot snapshot)
    {
        var equipment = new EquipmentState();
        const string instanceId = "star_weaver_necklace_test_instance";
        equipment.SetEquippedEntry(
            "necklace",
            "acc_star_weaver_11_necklace",
            new[] { new StringName("necklace") },
            EquipmentInstanceState.CreateInstance("acc_star_weaver_11_necklace", instanceId)
        );
        var traits = new[]
        {
            new BattleEffectiveTraitInstanceState
            {
                trait_id = "equipment.star_weaver_11.necklace",
                effective_instance_key = $"{instanceId}:equipment.star_weaver_11.necklace",
                source_type = "equipment_fixed",
                source_id = instanceId,
            },
        };
        EquipmentExplorationModifierSnapshot modifiers =
            EquipmentExplorationModifierResolver.Resolve(
                new BattleEffectiveTraitProjection(traits),
                equipment,
                snapshot.EquipmentAbilityBindings,
                snapshot.Traits,
                snapshot.Items
            );
        AbilityCheckResult survival = AbilityCheckService.Resolve(
            AbilityCheckKind.Survival,
            12,
            new AttributeSnapshot(),
            modifiers.AbilityCheckBonuses,
            Array.Empty<StringName>(),
            new FixedRoller(10)
        );
        AbilityCheckResult medicine = AbilityCheckService.Resolve(
            AbilityCheckKind.Medicine,
            12,
            new AttributeSnapshot(),
            modifiers.AbilityCheckBonuses,
            Array.Empty<StringName>(),
            new FixedRoller(10)
        );
        _test.True(survival.IsValid && survival.EquipmentBonus == 3
            && survival.AttributeModifierId == AttributeService.PERCEPTION_MODIFIER,
            "Production necklace contributes +3 to a real perception-based Survival check.");
        _test.True(medicine.IsValid && medicine.EquipmentBonus == 4
            && medicine.AttributeModifierId == AttributeService.PERCEPTION_MODIFIER,
            "Production necklace contributes +4 to a real perception-based Medicine check.");
    }

    private void TestGrantedSkills(ContentSnapshot snapshot)
    {
        StringName[] cleansedStatuses = Binding(
            snapshot,
            "binding.equipment.star_weaver_11.necklace"
        ).Reactions.Single().Actions
            .Select(action => action.PayloadDefinition)
            .OfType<ClearStatusActionPayloadDefinition>()
            .Select(payload => payload.StatusId)
            .ToArray();
        _test.True(cleansedStatuses.SequenceEqual(
            new StringName[] { "frightened", "madness", "blind" }),
            "Northern Light cleanses only the three approved canonical statuses.");
        var expected = new Dictionary<string, (int Ap, int Range)>
        {
            ["equipment_star_weaver_11_star_step"] = (1, 8),
            ["equipment_star_weaver_11_northern_light"] = (1, 6),
            ["equipment_star_weaver_11_meteor_fall"] = (2, 8),
            ["equipment_star_weaver_11_galaxy_gravity"] = (2, 8),
            ["equipment_star_weaver_11_starlight_shelter"] = (1, 0),
        };
        foreach (var pair in expected)
        {
            SkillDefinition skill = snapshot.Skills[pair.Key];
            _test.Eq(skill.CombatProfile.ApCost, pair.Value.Ap, $"Approved AP cost: {pair.Key}.");
            _test.Eq(skill.CombatProfile.MpCost, 0, $"Equipment action costs no MP: {pair.Key}.");
            _test.Eq(skill.CombatProfile.RangeValue, pair.Value.Range, $"Approved range: {pair.Key}.");
        }
        CombatEffectDefinition heal = snapshot.Skills["equipment_star_weaver_11_northern_light"]
            .CombatProfile.EffectDefinitions.Single();
        _test.Eq(heal.DiceCount, 6, "Northern Light rolls six healing dice.");
        _test.Eq(heal.DiceSides, 8, "Northern Light uses d8 healing dice.");
        _test.Eq(heal.Power, 20, "Northern Light adds twenty flat healing.");
        CombatEffectDefinition meteor = snapshot.Skills["equipment_star_weaver_11_meteor_fall"]
            .CombatProfile.EffectDefinitions.Single();
        _test.Eq(meteor.DiceCount, 10, "Meteor Fall rolls ten dice.");
        _test.Eq(meteor.DiceSides, 6, "Meteor Fall uses d6 damage dice.");
        _test.Eq(meteor.SaveDc, 22, "Meteor Fall has fixed DC 22.");
        _test.Eq(meteor.SaveFailureStatusId, "prone", "Meteor Fall uses the same failed save for prone.");
    }

    private void TestFatalProtection(ContentSnapshot snapshot)
    {
        EquipmentAbilityBindingDefinition ten = Binding(snapshot, "binding.gear_set.star_weaver_11.10.fate_veil");
        EquipmentFatalInterceptDefinition fatal = ten.FatalIntercepts.Single();
        _test.Eq(fatal.RecoveryKind, EquipmentFatalInterceptRecoveryKind.MaxHpPercent,
            "Fate Veil uses percent recovery.");
        _test.Eq(fatal.RecoveryPercentBasisPoints, 3500, "Fate Veil restores thirty-five percent.");
        _test.Eq(fatal.RecoveryMinimumHp, 30, "Fate Veil restores at least thirty HP.");
        EquipmentTemporaryHitPointDefinition temporary = ten.GetProfiles<EquipmentTemporaryHitPointDefinition>().Single();
        _test.Eq(temporary.Trigger, EquipmentTemporaryHitPointTriggerKind.FatalIntercept,
            "Temporary HP is tied to successful fatal interception.");
        _test.Eq(temporary.FatalInterceptId, fatal.InterceptId, "Temporary HP names the exact fatal rule.");
        _test.Eq(temporary.Minimum, 40, "Fatal protection grants forty temporary HP.");
        _test.Eq(temporary.Maximum, 40, "Fatal protection does not scale above forty temporary HP.");
        _test.Eq(temporary.DurationTu, 360, "Fatal temporary HP lasts 360 TU.");
    }

    private static EquipmentAbilityBindingDefinition Binding(ContentSnapshot snapshot, string id) =>
        snapshot.EquipmentAbilityBindings[id];

    private static EquipmentPredeterminedRollProfileDefinition Profile(
        ContentSnapshot snapshot,
        string bindingId,
        EquipmentPredeterminedRollProfileKind kind
    ) => Binding(snapshot, bindingId).GetProfiles<EquipmentPredeterminedRollProfileDefinition>().Single(x => x.Kind == kind);

    private sealed class FixedRoller : IAbilityCheckD20Roller
    {
        private readonly int _value;

        internal FixedRoller(int value) => _value = value;

        public int RollD20() => _value;
    }
}
