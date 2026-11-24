using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_void_walker_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "void_walker_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        try
        {
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameContentCatalog catalog = session.GetContentCatalogTyped();
            IReadOnlyDictionary<StringName, ItemDefinition> items = catalog.GetItemDefsTyped();
            IReadOnlyDictionary<StringName, GearSetDefinition> sets =
                catalog.GetGearSetDefinitionsTyped();
            IReadOnlyDictionary<StringName, SkillDefinition> skills =
                catalog.GetSkillDefinitionsTyped();
            IReadOnlyDictionary<StringName, TraitDefinition> traits =
                catalog.GetTraitDefsTyped();
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
                catalog.GetEquipmentAbilityBindingDefinitionsTyped();

            _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "production snapshot publishes the Void Walker set");
            if (set == null)
                return;

            _test.Eq(set.MemberItemIds.Count, 10, "Void Walker has ten explicit members");
            _test.Eq(set.MemberItemIds.Distinct().Count(), 10, "Void Walker member ids are unique");
            _test.Eq(set.UsageAnchorItemId, new StringName("acc_void_walker_trinket"), "the trinket owns set usage");
            _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "acquisition begins at highest profession rank twelve");
            _test.Eq(string.Join(",", set.Thresholds.Select(value => value.RequiredPieceCount)), "3,5,7,10", "threshold ladder is 3/5/7/10");

            int buyPrice = 0;
            int sellPrice = 0;
            foreach (StringName memberItemId in set.MemberItemIds)
            {
                _test.True(items.TryGetValue(memberItemId, out ItemDefinition item), $"member {memberItemId} resolves to production item content");
                if (item == null)
                    continue;
                _test.True(item.Tags.Contains(new StringName("world_unique_equipment")), $"member {memberItemId} is world unique");
                _test.Eq(item.TraitRollGroups.Count, 0, $"member {memberItemId} has no random trait roll group");
                buyPrice += item.BuyPrice;
                sellPrice += item.SellPrice;
            }
            _test.Eq(buyPrice, 118000, "ten-piece buy-price budget is exact");
            _test.Eq(sellPrice, 59000, "ten-piece base sell-price budget is exact");
            int willpowerSaveBonus = set.MemberItemIds
                .SelectMany(itemId => items[itemId].TraitIds)
                .Where(traits.ContainsKey)
                .SelectMany(traitId => traits[traitId].SaveBonusEntries)
                .Where(entry => entry.SaveAbility == "willpower")
                .Sum(entry => entry.Bonus);
            _test.Eq(willpowerSaveBonus, 4, "hood and ring grant exactly four willpower save bonus");

            StringName[] requiredSkillIds =
            {
                "equipment_void_walker_toggle_evasion",
                "equipment_void_walker_absorb_spell",
                "equipment_void_walker_release_force",
                "equipment_void_walker_distortion_touch",
                "equipment_void_walker_void_step",
                "equipment_void_walker_void_veil",
                "equipment_void_walker_void_gaze",
                "equipment_void_walker_void_devour",
                "equipment_void_walker_void_touch",
                "equipment_void_walker_void_black_hole",
                "equipment_void_walker_void_incarnation",
                "equipment_void_walker_end_void_incarnation",
            };
            foreach (StringName skillId in requiredSkillIds)
                _test.True(skills.ContainsKey(skillId), $"production skill {skillId} is published");
            _test.Eq(skills["equipment_void_walker_void_touch"].CombatProfile.CastVariants.Count, 3, "Void Touch publishes attack/spell/move choices");
            CombatEffectDefinition releaseEffect = skills["equipment_void_walker_release_force"]
                .CombatProfile.EffectDefinitions.Single();
            _test.Eq(releaseEffect.Power, 0, "stored force release publishes the required zero-power sentinel damage effect");
            CombatEffectDefinition[] authoredForceDamage = new[]
                {
                    "equipment_void_walker_release_force",
                    "equipment_void_walker_distortion_touch",
                    "equipment_void_walker_void_gaze",
                    "equipment_void_walker_void_black_hole",
                }
                .SelectMany(skillId => skills[skillId].CombatProfile.EffectDefinitions)
                .Concat(
                    skills["equipment_void_walker_void_touch"].CombatProfile.CastVariants
                        .SelectMany(variant => variant.EffectDefinitions)
                )
                .Where(effect => effect.EffectKind == BattleEffectKind.Damage)
                .ToArray();
            _test.Eq(authoredForceDamage.Length, 7, "all seven Void Walker force damage effects are published");
            _test.True(
                authoredForceDamage.All(effect =>
                    effect.EffectCategories.Contains(new StringName("force_effect"))
                ),
                "every authored force damage effect carries the required force_effect category"
            );

            EquipmentAbilityBindingDefinition set3 = RequireBinding(bindings, "binding.gear_set.void_walker.3.reality_anchor");
            EquipmentAbilityBindingDefinition set5 = RequireBinding(bindings, "binding.gear_set.void_walker.5.void_evasion");
            EquipmentAbilityBindingDefinition set7 = RequireBinding(bindings, "binding.gear_set.void_walker.7.phase_walker");
            EquipmentAbilityBindingDefinition set10 = RequireBinding(bindings, "binding.gear_set.void_walker.10.void_incarnation");
            EquipmentAbilityBindingDefinition body = RequireBinding(bindings, "binding.equipment.void_walker.body");
            EquipmentAbilityBindingDefinition badge = RequireBinding(bindings, "binding.equipment.void_walker.badge");
            if (body != null)
            {
                EquipmentSpellAbsorptionProfileDefinition absorption = body.GetProfiles<EquipmentSpellAbsorptionProfileDefinition>().Single();
                _test.Eq(absorption.Capacity, 60, "robe absorbs at most sixty damage from one eligible packet");
                _test.Eq(absorption.UsagePeriod, new StringName("per_world_day"), "robe profile identifies the same world-day allowance as its prepare action");
            }
            if (set3 != null)
            {
                _test.Eq(set3.GetProfiles<EquipmentSpellModifierDefinition>().Single().DynamicSaveDcBonus, 2, "three pieces grant normal-spell DC plus two");
                EquipmentSpatialProfileDefinition anchor = set3.GetProfiles<EquipmentSpatialProfileDefinition>().Single();
                _test.True(
                    anchor.Kind == EquipmentSpatialProfileKind.ForcedTeleportImmunity,
                    "three pieces publish enemy forced-teleport and banishment immunity"
                );
                TraitDefinition anchorTrait = traits["gear_set.void_walker.3.reality_anchor"];
                TraitDamageResistanceEntryDefinition forceResistance =
                    anchorTrait.DamageResistanceEntries.Single();
                _test.Eq(forceResistance.DamageTag, new StringName("force"), "three pieces resist force damage");
                _test.Eq(forceResistance.MitigationTier, new StringName("half"), "three pieces halve force damage");
            }
            if (set5 != null)
            {
                EquipmentSpatialProfileDefinition profile = set5.GetProfiles<EquipmentSpatialProfileDefinition>().Single();
                _test.True(profile.Kind == EquipmentSpatialProfileKind.ReactionBlink, "five pieces publish reaction blink");
                _test.Eq(profile.Radius, 2, "reaction blink searches radius two");
                _test.Eq(profile.UsesPerBattle, 2, "reaction blink has two battle uses");
                _test.Eq(profile.ActivationSkillId, new StringName("equipment_void_walker_toggle_evasion"), "reaction blink exposes the player toggle skill");
                _test.True(set5.GrantedActions.Any(action => action.SkillId == "equipment_void_walker_toggle_evasion"), "five pieces grant the unlimited toggle action");
            }
            if (set7 != null)
            {
                _test.Eq(set7.GetProfiles<EquipmentSpellModifierDefinition>().Single().MpCostReductionPercent, 20, "seven pieces reduce normal-spell MP cost by twenty percent");
                EquipmentSpatialProfileDefinition phase = set7.GetProfiles<EquipmentSpatialProfileDefinition>().Single();
                _test.True(phase.Kind == EquipmentSpatialProfileKind.Phase, "seven pieces publish phase");
                _test.Eq(phase.DurationTu, 60, "phase lasts sixty TU");
                _test.Eq(phase.CooldownTu, 120, "phase cooldown is one hundred twenty TU");
            }
            if (set10 != null)
            {
                EquipmentSpatialProfileDefinition empowerment = set10.GetProfiles<EquipmentSpatialProfileDefinition>().Single(value => value.Kind == EquipmentSpatialProfileKind.SpellEmpowerment);
                EquipmentSpatialProfileDefinition form = set10.GetProfiles<EquipmentSpatialProfileDefinition>().Single(value => value.Kind == EquipmentSpatialProfileKind.Form);
                _test.Eq(empowerment.DurationTu, 60, "teleport spell empowerment expires after sixty TU");
                _test.Eq(empowerment.DamagePercent, 30, "teleport spell empowerment grants thirty percent damage");
                _test.Eq(form.DurationTu, 300, "Void Incarnation lasts three hundred TU");
                _test.Eq(form.CheckIntervalTu, 120, "Void Incarnation checks at one-hundred-twenty-TU intervals");
                _test.Eq(form.SaveDc, 15, "Void Incarnation madness check uses DC fifteen");
                _test.Eq(form.StatusId, new StringName("madness"), "failed form checks apply canonical madness");
            }
            if (badge != null)
            {
                EquipmentSpatialProfileDefinition echo = badge.GetProfiles<EquipmentSpatialProfileDefinition>().Single();
                _test.True(echo.Kind == EquipmentSpatialProfileKind.TeleportAura, "badge publishes the teleport-completion aura");
                _test.Eq(echo.DurationTu, 60, "badge force shelter lasts sixty TU");
                _test.Eq(echo.CooldownTu, 120, "badge force shelter cooldown is one hundred twenty TU");
                _test.Eq(echo.Radius, 2, "badge force shelter reaches radius two");
            }

            _test.Eq(session.GetContentCatalogTyped().GetWorldUniqueGearSetIdsTyped().Count(id => id == SetId), 1, "new-world unique registration contains Void Walker exactly once");
            TestProductionThresholdProjection(GameSessionTestFactory.GetProcessSnapshot());
            TestRankGate(items, sets);
        }
        catch (Exception ex)
        {
            _test.Fail(ex.ToString());
        }
        finally
        {
            try
            {
                session?.Dispose();
            }
            catch (Exception ex)
            {
                _test.Fail($"session cleanup failed: {ex}");
            }
            RequestTestExit(_test.Finish("Void Walker content regression"));
        }
    }

    private EquipmentAbilityBindingDefinition RequireBinding(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        StringName bindingId
    )
    {
        _test.True(bindings.TryGetValue(bindingId, out EquipmentAbilityBindingDefinition binding), $"production binding {bindingId} is published");
        return binding;
    }

    private void TestProductionThresholdProjection(ContentSnapshot content)
    {
        var party = new PartyState();
        var member = new PartyMemberState
        {
            member_id = "void_threshold_hero",
            display_name = "Void Threshold Hero",
            progression = new UnitProgress
            {
                unit_id = "void_threshold_hero",
                display_name = "Void Threshold Hero",
                character_level = 20,
            },
            equipment_state = new EquipmentState(),
        };
        party.SetMemberState(member);
        party.active_member_ids.Add(member.member_id);
        party.leader_member_id = member.member_id;
        party.main_character_member_id = member.member_id;

        CharacterManagementModule characters = null;
        BattleUnitState unit = null;
        try
        {
            characters = new CharacterManagementModule();
            characters.setup(
                party,
                content.Skills,
                content.Professions,
                content.Achievements,
                content.Items,
                content.Quests,
                content.Traits,
                null,
                new ProgressionIdentityCatalogData(),
                content.GearSets
            );
            unit = BattleTestFixture.BuildUnit(member.member_id, "player", new Vector2I(1, 1));
            unit.source_member_id = member.member_id;

            var cases = new[]
            {
                new ThresholdProjectionCase(
                    3,
                    "gear_set.void_walker.3.reality_anchor",
                    "binding.gear_set.void_walker.3.reality_anchor",
                    Array.Empty<StringName>()
                ),
                new ThresholdProjectionCase(
                    5,
                    "gear_set.void_walker.5.void_evasion",
                    "binding.gear_set.void_walker.5.void_evasion",
                    new StringName[] { "equipment_void_walker_toggle_evasion" }
                ),
                new ThresholdProjectionCase(
                    7,
                    "gear_set.void_walker.7.phase_walker",
                    "binding.gear_set.void_walker.7.phase_walker",
                    Array.Empty<StringName>()
                ),
                new ThresholdProjectionCase(
                    10,
                    "gear_set.void_walker.10.void_incarnation",
                    "binding.gear_set.void_walker.10.void_incarnation",
                    new StringName[]
                    {
                        "equipment_void_walker_void_incarnation",
                        "equipment_void_walker_end_void_incarnation",
                    }
                ),
            };

            GearSetDefinition set = content.GearSets[SetId];
            foreach (ThresholdProjectionCase projectionCase in cases)
            {
                member.equipment_state = BuildThresholdEquipment(
                    content,
                    set,
                    projectionCase.RequiredPieceCount - 1,
                    $"before_{projectionCase.RequiredPieceCount}"
                );
                ApplyProductionEquipmentProjection(
                    characters,
                    unit,
                    member,
                    content
                );
                AssertThresholdProjection(
                    unit,
                    content,
                    projectionCase,
                    expectedActive: false,
                    $"{projectionCase.RequiredPieceCount - 1} pieces"
                );

                EquipSetMember(
                    member.equipment_state,
                    content,
                    set.MemberItemIds[projectionCase.RequiredPieceCount - 1],
                    $"at_{projectionCase.RequiredPieceCount}"
                );
                ApplyProductionEquipmentProjection(
                    characters,
                    unit,
                    member,
                    content
                );
                AssertThresholdProjection(
                    unit,
                    content,
                    projectionCase,
                    expectedActive: true,
                    $"{projectionCase.RequiredPieceCount} pieces"
                );

                ItemDefinition removedItem = content.Items[
                    set.MemberItemIds[projectionCase.RequiredPieceCount - 1]
                ];
                member.equipment_state.ClearEntrySlot(removedItem.EquipmentSlotIds[0]);
                ApplyProductionEquipmentProjection(
                    characters,
                    unit,
                    member,
                    content
                );
                AssertThresholdProjection(
                    unit,
                    content,
                    projectionCase,
                    expectedActive: false,
                    $"after removing one piece from {projectionCase.RequiredPieceCount}"
                );
            }
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(unit);
            characters?.Dispose();
        }
    }

    private void AssertThresholdProjection(
        BattleUnitState unit,
        ContentSnapshot content,
        ThresholdProjectionCase projectionCase,
        bool expectedActive,
        string stateLabel
    )
    {
        GearSetEvaluationSnapshot evaluation = GearSetEvaluationService.Evaluate(
            unit.GetEquipmentView(),
            content.Items,
            content.GearSets
        );
        bool hasTrait = evaluation.DerivedTraitInstances.Any(value =>
            value.TraitId == projectionCase.TraitId
        );
        bool hasBinding = unit.GetEquipmentAbilitySourcesReadViewTyped().Any(source =>
            source?.AbilityIds?.Contains(projectionCase.BindingId) == true
        );
        BattleSkillAvailabilityView availability = new BattleSkillAvailabilityService(
            content.Skills,
            content.EquipmentAbilityBindings,
            content.Items
        ).BuildView(new BattleSkillAvailabilityQuery
        {
            User = unit,
            IncludeKnownSkills = false,
            IncludeEquipmentSkills = true,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
        });
        StringName[] authoredGrantedSkillIds = content.EquipmentAbilityBindings[
            projectionCase.BindingId
        ].GrantedActions
            .Where(action => action.GrantedKind == EquipmentGrantedActionKind.Skill)
            .Select(action => action.SkillId)
            .ToArray();

        _test.Eq(
            hasTrait,
            expectedActive,
            $"{stateLabel}: threshold trait {projectionCase.TraitId} activation"
        );
        _test.Eq(
            hasBinding,
            expectedActive,
            $"{stateLabel}: production binding {projectionCase.BindingId} projection"
        );
        _test.True(
            authoredGrantedSkillIds.SequenceEqual(projectionCase.GrantedSkillIds),
            $"{projectionCase.BindingId}: production granted-skill contract matches the threshold table"
        );
        foreach (StringName skillId in projectionCase.GrantedSkillIds)
        {
            _test.Eq(
                availability.SkillEntries.Any(entry =>
                    entry?.EntryRef.SkillId == skillId
                    && entry.EquipmentBindingId == projectionCase.BindingId
                ),
                expectedActive,
                $"{stateLabel}: granted skill {skillId} availability"
            );
        }
    }

    private static void ApplyProductionEquipmentProjection(
        CharacterManagementModule characters,
        BattleUnitState unit,
        PartyMemberState member,
        ContentSnapshot content
    )
    {
        unit.SetEquipmentView(member.equipment_state);
        characters.BuildEffectiveTraitProjectionForEquipmentView(
            member.member_id,
            member.equipment_state
        ).ApplyTo(unit);
        BattleEquipmentAbilityProjectionResult projection =
            BattleEquipmentAbilityProjectionService.ProjectPlayerPersistent(
                unit,
                content.EquipmentAbilityBindings,
                content.Traits,
                content.Items,
                content.GearSets
            );
        unit.ReplaceEquipmentAbilityProjectionTyped(
            projection.Sources,
            projection.TemporalProgressModifiers,
            projection.CognitionCeilingModifiers
        );
    }

    private static EquipmentState BuildThresholdEquipment(
        ContentSnapshot content,
        GearSetDefinition set,
        int pieceCount,
        string label
    )
    {
        var equipment = new EquipmentState();
        for (int index = 0; index < pieceCount; index++)
            EquipSetMember(equipment, content, set.MemberItemIds[index], label);
        return equipment;
    }

    private static void EquipSetMember(
        EquipmentState equipment,
        ContentSnapshot content,
        StringName itemId,
        string label
    )
    {
        ItemDefinition item = content.Items[itemId];
        EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
            itemId,
            $"void_threshold_{label}_{itemId}"
        );
        instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
        instance.current_durability = 200;
        equipment.SetEquippedEntry(
            item.EquipmentSlotIds[0],
            itemId,
            item.GetEquipmentSlotIdsTyped(),
            instance
        );
    }

    private sealed record ThresholdProjectionCase(
        int RequiredPieceCount,
        StringName TraitId,
        StringName BindingId,
        IReadOnlyList<StringName> GrantedSkillIds
    );

    private void TestRankGate(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, GearSetDefinition> sets
    )
    {
        var progress = new UnitProgress { unit_id = "hero", display_name = "Hero", character_level = 20 };
        var profession = new UnitProfessionProgress { profession_id = "mage", rank = 11 };
        progress.SetProfessionProgress(profession);
        var member = new PartyMemberState { member_id = "hero", display_name = "Hero", progression = progress };
        var party = new PartyState { leader_member_id = "hero", main_character_member_id = "hero" };
        party.SetMemberState(member);
        StringName itemId = "acc_void_walker_trinket";
        _test.True(items.ContainsKey(itemId), "rank-gated probe item exists");
        WorldUniqueEquipmentAcquisitionGateResult blocked = WorldUniqueEquipmentAcquisitionRules.Evaluate(itemId, party, sets);
        _test.False(blocked.Satisfied, "rank eleven cannot acquire Void Walker");
        _test.Eq(blocked.RequiredHighestProfessionRank, 12, "gate reports rank twelve");
        profession.rank = 12;
        _test.True(WorldUniqueEquipmentAcquisitionRules.Evaluate(itemId, party, sets).Satisfied, "rank twelve can acquire Void Walker");
    }
}
