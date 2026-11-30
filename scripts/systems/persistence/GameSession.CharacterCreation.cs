using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

// Partial slice of GameSession — new-game character/party defaults + starting skill/weapon grants.
// Pure physical split: same class, no behavior change. See GameSession.cs.
public partial class GameSession
{
    private Func<IReadOnlyList<StringName>, StringName> _randomStartingSkillSelectorForTests;
    private Func<SkillDefinition, bool> _randomStartingSkillCandidateFilterForTests;

    internal void SetRandomStartingSkillSelectorForTests(
        Func<IReadOnlyList<StringName>, StringName> selector
    )
    {
        _randomStartingSkillSelectorForTests = selector;
    }

    internal void SetRandomStartingSkillCandidateFilterForTests(
        Func<SkillDefinition, bool> filter
    )
    {
        _randomStartingSkillCandidateFilterForTests = filter;
    }

    private int ApplyCharacterCreationPayloadToMainCharacter(GDictionary payload)
    {
        if (payload == null || payload.Count == 0)
            return (int)Error.Ok;
        if (_party_state == null)
        {
            throw new InvalidOperationException(
                "GameSession cannot apply character creation payload without party state."
            );
        }

        StringName mainMemberId = _party_state.GetResolvedMainCharacterMemberId();
        if (mainMemberId == "")
        {
            throw new InvalidOperationException(
                "GameSession cannot apply character creation payload without a resolvable main character."
            );
        }

        PartyMemberState memberState = _party_state.GetMemberState(mainMemberId);
        UnitProgress progression = memberState?.progression as UnitProgress;
        if (memberState == null || progression == null || progression.unit_base_attributes == null)
        {
            throw new InvalidOperationException(
                $"GameSession cannot apply character creation payload because main character {mainMemberId} is incomplete."
            );
        }

        if (
            !CharacterCreationService.ApplyCharacterCreationPayloadToMemberForIdentityCatalog(
                memberState,
                payload,
                GetProgressionIdentityCatalogTyped(),
                new CharacterCreationOptions(bakeRerollLuck: payload.ContainsKey("reroll_count")),
                ReadPlainInt(_worldData, WorldRuntimeSaveSchema.WorldStep, 0)
            )
        )
        {
            PushSessionError(
                "session.character_creation.invalid_payload",
                $"GameSession rejected invalid character creation payload for main character {mainMemberId}.",
                StringifyPlainContext(
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["member_id"] = mainMemberId,
                    },
                    "GameSession.character_creation.invalid_payload"
                )
            );
            return (int)Error.InvalidData;
        }

        RevokeOrphanRacialSkills(_party_state);
        BackfillRacialGrantedSkills(_party_state);
        return (int)Error.Ok;
    }

    private static string StringifyPlainContext(
        IReadOnlyDictionary<string, object> context,
        string reason
    )
    {
        string ownerId = string.IsNullOrWhiteSpace(reason)
            ? "GameSession.json_context"
            : reason;
        using GodotProjectionLease<GDictionary> contextLease =
            RuntimePlainPayload.ProjectDictionaryLease(
                context ?? new Dictionary<string, object>(StringComparer.Ordinal),
                ownerId,
                LifetimeDomain.Request,
                ownerId
            );
        return Json.Stringify(contextLease.Value);
    }

    private void ApplyCharacterCreationIdentityPayload(
        PartyMemberState member_state,
        GDictionary payload
    )
    {
        if (member_state == null || payload == null)
            return;
        member_state.SetIdentity(
            ReadPayloadStringName(payload, "race_id", member_state.race_id, false),
            ReadPayloadStringName(payload, "subrace_id", member_state.subrace_id, false)
        );
        member_state.SetAgeProjection(
            ReadPayloadNonnegativeInt(payload, "age_years", member_state.age_years),
            member_state.biological_age_years,
            member_state.astral_memory_years,
            ReadPayloadNonnegativeInt(
                payload,
                "birth_at_world_step",
                member_state.birth_at_world_step
            )
        );
        member_state.SetAgeStageProjection(
            ReadPayloadStringName(payload, "age_profile_id", member_state.age_profile_id, false),
            ReadPayloadStringName(
                payload,
                "natural_age_stage_id",
                member_state.natural_age_stage_id,
                false
            ),
            ReadPayloadStringName(
                payload,
                "effective_age_stage_id",
                member_state.effective_age_stage_id,
                false
            ),
            ReadPayloadStringName(
                payload,
                "effective_age_stage_source_type",
                member_state.effective_age_stage_source_type,
                true
            ),
            ReadPayloadStringName(
                payload,
                "effective_age_stage_source_id",
                member_state.effective_age_stage_source_id,
                true
            )
        );
        member_state.SetBodySizeCategory(
            ReadPayloadStringName(payload, "body_size_category", member_state.body_size_category, false)
        );
        member_state.SetVersatilityPick(
            ReadPayloadStringName(payload, "versatility_pick", member_state.versatility_pick, true)
        );
        if (
            payload.ContainsKey("active_stage_advancement_modifier_ids")
            && HasArray(payload, "active_stage_advancement_modifier_ids")
        )
        {
            using Godot.Collections.Array modifierIdsPayload =
                payload["active_stage_advancement_modifier_ids"].AsGodotArray();
            member_state.SetActiveStageAdvancementModifierIds(
                new StringNameList(modifierIdsPayload)
            );
        }
        member_state.SetBloodline(
            ReadPayloadStringName(payload, "bloodline_id", member_state.bloodline_id, true),
            ReadPayloadStringName(
                payload,
                "bloodline_stage_id",
                member_state.bloodline_stage_id,
                true
            )
        );
        StringName ascensionId = ReadPayloadStringName(
            payload,
            "ascension_id",
            member_state.ascension_id,
            true
        );
        StringName ascensionStageId = ReadPayloadStringName(
            payload,
            "ascension_stage_id",
            member_state.ascension_stage_id,
            true
        );
        int ascensionStartedAtWorldStep =
            payload.ContainsKey("ascension_started_at_world_step")
            && HasInt(payload, "ascension_started_at_world_step")
                ? Mathf.Max(
                payload["ascension_started_at_world_step"].AsInt32(),
                -1
            )
                : member_state.ascension_started_at_world_step;
        StringName originalRaceIdBeforeAscension = ReadPayloadStringName(
            payload,
            "original_race_id_before_ascension",
            member_state.original_race_id_before_ascension,
            true
        );
        member_state.SetAscension(
            ascensionId,
            ascensionStageId,
            ascensionStartedAtWorldStep,
            originalRaceIdBeforeAscension
        );
        member_state.SetAgeProjection(
            member_state.age_years,
            ReadPayloadNonnegativeInt(
                payload,
                "biological_age_years",
                member_state.biological_age_years
            ),
            ReadPayloadNonnegativeInt(
                payload,
                "astral_memory_years",
                member_state.astral_memory_years
            ),
            member_state.birth_at_world_step
        );
        RefreshMemberBodySizeFromIdentity(member_state);
    }

    private bool RefreshMemberBodySizeFromIdentity(PartyMemberState member_state)
    {
        StringName category = ResolveBodySizeCategoryForMember(member_state);
        if (category == "")
            return false;
        int resolvedBodySize = BodySizeContentRules.GetBodySizeForCategory(category);
        if (
            member_state.body_size_category == category
            && member_state.body_size == resolvedBodySize
        )
            return false;
        return member_state.SetBodySizeCategory(category);
    }

    private StringName ResolveBodySizeCategoryForMember(PartyMemberState member_state)
    {
        if (member_state == null)
            return "";
        ContentSnapshot snapshot = RequireContentSnapshot();
        IReadOnlyDictionary<StringName, AscensionStageDefinition> ascensionStageDefs =
            snapshot.AscensionStages;
        ascensionStageDefs.TryGetValue(
            member_state.ascension_stage_id,
            out AscensionStageDefinition ascensionStageDef
        );
        if (
            ascensionStageDef != null
            && ascensionStageDef.BodySizeCategoryOverride != ""
            && BodySizeContentRules.IsValidBodySizeCategory(
                ascensionStageDef.BodySizeCategoryOverride
            )
        )
        {
            return ascensionStageDef.BodySizeCategoryOverride;
        }
        IReadOnlyDictionary<StringName, SubraceDefinition> subraceDefs =
            snapshot.Subraces;
        subraceDefs.TryGetValue(member_state.subrace_id, out SubraceDefinition subraceDef);
        if (
            subraceDef != null
            && subraceDef.BodySizeCategoryOverride != ""
            && BodySizeContentRules.IsValidBodySizeCategory(subraceDef.BodySizeCategoryOverride)
        )
        {
            return subraceDef.BodySizeCategoryOverride;
        }
        IReadOnlyDictionary<StringName, RaceDefinition> raceDefs =
            snapshot.Races;
        raceDefs.TryGetValue(member_state.race_id, out RaceDefinition raceDef);
        if (
            raceDef != null
            && BodySizeContentRules.IsValidBodySizeCategory(raceDef.BodySizeCategory)
        )
            return raceDef.BodySizeCategory;
        return "";
    }

    private StringName ReadPayloadStringName(
        GDictionary payload,
        string field_name,
        StringName fallback,
        bool allow_empty
    )
    {
        if (payload == null || !payload.ContainsKey(field_name))
            return fallback;
        if (!HasString(payload, field_name))
            return fallback;
        StringName parsed = GetStringName(payload, field_name);
        if (parsed == "" && !allow_empty)
            return fallback;
        return parsed;
    }

    private int ReadPayloadNonnegativeInt(GDictionary payload, string field_name, int fallback)
    {
        if (
            payload == null
            || !payload.ContainsKey(field_name)
            || !HasInt(payload, field_name)
        )
            return fallback;
        return Mathf.Max(payload[field_name].AsInt32(), 0);
    }

    private PartyState CreateDefaultPartyState()
    {
        NewGamePartyDefinition partyDefinition = GetGameplayConfigurationTyped()?.NewGameParty
            ?? throw new InvalidOperationException("New-game party configuration is unavailable.");
        var partyState = new PartyState();
        partyState.gold = partyDefinition.Gold;
        foreach (NewGameMemberDefinition memberDefinition in partyDefinition.Members)
            partyState.SetMemberState(BuildDefaultMemberState(memberDefinition));
        partyState.leader_member_id = partyDefinition.LeaderMemberId;
        partyState.main_character_member_id = partyDefinition.MainCharacterMemberId;
        partyState.active_member_ids = new StringNameList(partyDefinition.ActiveMemberIds);
        partyState.reserve_member_ids = new StringNameList(partyDefinition.ReserveMemberIds);
        return partyState;
    }

    private PartyMemberState BuildDefaultMemberState(NewGameMemberDefinition definition)
    {
        var memberState = new PartyMemberState
        {
            member_id = definition.MemberId,
            display_name = definition.DisplayName,
            faction_id = definition.FactionId,
            portrait_id = definition.PortraitId,
            control_mode = definition.ControlMode,
        };
        memberState.SetCurrentMp(definition.CurrentMp);
        memberState.SetIdentity(definition.RaceId, definition.SubraceId);
        memberState.SetAgeProjection(definition.AgeYears, definition.AgeYears, 0, 0);
        memberState.SetAgeStageProjection(
            definition.AgeProfileId,
            definition.NaturalAgeStageId,
            definition.EffectiveAgeStageId,
            "",
            ""
        );
        memberState.SetBodySizeCategory(definition.BodySizeCategory);
        var identityCatalog = GetProgressionIdentityCatalogTyped();
        var originId = CharacterCreationIdentityOptionService.ChooseOriginId(
            identityCatalog, definition.RaceId, "");
        memberState.SetOriginId(originId);
        memberState.SetVersatilityPick(
            originId != "" && identityCatalog.OriginDefs[originId].AllowsAttributeChoice
                ? new StringName("strength") : new StringName(""));
        memberState.SetActiveStageAdvancementModifierIds(Array.Empty<StringName>());
        memberState.ClearBloodline();
        memberState.ClearAscension();

        var progression = new UnitProgress
        {
            unit_id = definition.MemberId,
            display_name = definition.DisplayName,
            character_level = 0,
        };

        var unitBaseAttributes = new UnitBaseAttributes();
        foreach (KeyValuePair<StringName, int> attribute in definition.BaseAttributes)
            unitBaseAttributes.SetAttributeValue(attribute.Key, attribute.Value);
        unitBaseAttributes.SetAttributeValue(
            AttributeService.ToStringName(AttributeIdKind.MpMax),
            definition.CurrentMp
        );
        unitBaseAttributes.SetAttributeValue("storage_space", definition.StorageSpace);
        progression.unit_base_attributes = unitBaseAttributes;

        foreach (StringName startingSkillId in definition.StartingSkillIds)
        {
            var starterSkill = new UnitSkillProgress
            {
                skill_id = startingSkillId,
                is_learned = true,
                is_core = false,
                granted_source_type = UnitSkillProgress.ToStringName(
                    UnitSkillGrantSourceType.Player
                ),
                granted_source_id = "character_creation",
            };
            progression.SetSkillProgress(starterSkill);
        }

        memberState.progression = progression;
        return memberState;
    }

    private int FinalizeNewPartyCharacterCreation(SealedNewGameSubmission submission)
    {
        if (_party_state == null)
            return (int)Error.InvalidData;

        ProgressionIdentityCatalogData identityCatalog = GetProgressionIdentityCatalogTyped();
        var skillDefinitions = GetRandomStartSkillDefinitions();
        var randomStartingSkillSupport = new RandomStartingSkillResourceSupportService(skillDefinitions);
        int currentWorldStep = ReadPlainInt(_worldData, WorldRuntimeSaveSchema.WorldStep, 0);
        foreach (PartyMemberState memberState in _party_state.GetMemberStates())
        {
            if (memberState?.progression?.unit_base_attributes == null)
                return RejectStartingLoadout(memberState, "incomplete_member");
            if (!CharacterCreationService.InitializeCreationGrowth(memberState, identityCatalog, currentWorldStep, skillDefinitions))
                return RejectStartingLoadout(memberState, "invalid_growth_identity");

            AttributeSourceContext attributeContext =
                CharacterCreationService.BuildCreationAttributeContext(memberState, identityCatalog);
            CharacterCreationService.InitializeBirthHealth(memberState, identityCatalog);
            var attributeService = new AttributeService();
            attributeService.SetupContext(attributeContext);
            AttributeSnapshot creationAttributes = attributeService.GetSnapshot();

            if (!TryGrantRandomStartingBookSkill(
                memberState.progression,
                creationAttributes,
                out SkillDefinition randomStartingSkillDefinition,
                submission,
                memberState.member_id
            ))
            {
                return RejectStartingLoadout(memberState, "no_eligible_starting_skill");
            }

            randomStartingSkillSupport.ApplyManaSupport(
                memberState,
                randomStartingSkillDefinition,
                attributeContext
            );
            RefreshProgressionRuntimeState(memberState.progression);

            EquipStartingWeaponForSkill(memberState, randomStartingSkillDefinition);
            EquipStartingItem(
                memberState,
                GetGameplayConfigurationTyped().NewGameParty.StartingBodyArmorItemId,
                EquipmentSlotKind.Body
            );
            if (memberState.StartingBoon != null
                && !GrantStartingBoonSupportWeapon(memberState, submission.Boon))
                return RejectStartingLoadout(memberState, "starting_boon_support_weapon");
            // Flat boon HP stays in the trait source, never baked into base health.
            attributeService.InvalidateSnapshot();
            memberState.SetCurrentHp(attributeService.GetTotalValue("hp_max"));
            memberState.SetCurrentAura(attributeService.GetTotalValue("aura_max"));
        }
        return (int)Error.Ok;
    }

    private int RejectStartingLoadout(PartyMemberState memberState, string reason)
    {
        PushSessionError(
            "session.character_creation.starting_loadout_failed",
            $"GameSession could not create a starting loadout for {memberState?.member_id}.",
            StringifyPlainContext(
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["member_id"] = memberState?.member_id ?? new StringName(),
                    ["reason"] = reason ?? "unknown",
                },
                "GameSession.character_creation.starting_loadout_failed"
            )
        );
        return (int)Error.InvalidData;
    }

    private bool TryGrantRandomStartingBookSkill(
        UnitProgress progression,
        AttributeSnapshot creationAttributes,
        out SkillDefinition selectedSkillDefinition,
        SealedNewGameSubmission submission,
        StringName memberId
    )
    {
        selectedSkillDefinition = null;
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
            GetRandomStartSkillDefinitions();
        if (progression == null || skillDefinitions.Count == 0)
            return false;

        List<StringName> eligibleSkillIds = new();
        foreach (StringName skillId in GetSortedSkillDefinitionIds(skillDefinitions))
        {
            SkillDefinition skillDefinition = skillDefinitions.TryGetValue(
                skillId,
                out SkillDefinition resolvedSkillDefinition
            )
                ? resolvedSkillDefinition
                : null;
            if (!StartingSkillEligibilityRules.IsEligible(
                skillDefinition,
                progression,
                creationAttributes
            ))
                continue;
            if (
                _randomStartingSkillCandidateFilterForTests != null
                && !_randomStartingSkillCandidateFilterForTests(skillDefinition)
            )
                continue;
            eligibleSkillIds.Add(skillId);
        }

        if (eligibleSkillIds.Count == 0)
            return false;

        if (!submission.StartingSkills.TryGetValue(memberId, out StringName selectedSkillId))
        {
            selectedSkillId = SelectRandomStartingSkillId(eligibleSkillIds);
            if (selectedSkillId != "")
                submission.StartingSkills.Add(memberId, selectedSkillId);
        }
        if (!eligibleSkillIds.Contains(selectedSkillId))
            return false;
        if (selectedSkillId == "")
            return false;
        selectedSkillDefinition = skillDefinitions.TryGetValue(
            selectedSkillId,
            out SkillDefinition resolvedSelectedSkillDefinition
        )
            ? resolvedSelectedSkillDefinition
            : null;
        if (selectedSkillDefinition == null)
            return false;

        UnitSkillProgress skillProgress = progression.GetSkillProgress(selectedSkillId);
        if (skillProgress == null)
        {
            skillProgress = new UnitSkillProgress();
            skillProgress.skill_id = selectedSkillId;
        }

        skillProgress.is_learned = true;
        skillProgress.granted_source_type = UnitSkillProgress.ToStringName(
            UnitSkillGrantSourceType.Player
        );
        skillProgress.granted_source_id = "";
        skillProgress.skill_level = StartingSkillEligibilityRules.ResolveInitialLevel(
            selectedSkillDefinition,
            progression
        );
        skillProgress.current_mastery = 0;
        skillProgress.total_mastery_earned = 0;
        progression.SetSkillProgress(skillProgress);
        PracticeGrowthService.BindLearnedMethod(progression, selectedSkillDefinition);
        return true;
    }

    private StringName SelectRandomStartingSkillId(List<StringName> eligibleSkillIds)
    {
        if (eligibleSkillIds == null || eligibleSkillIds.Count == 0)
            return "";
        if (_randomStartingSkillSelectorForTests != null)
        {
            StringName selectedSkillId = _randomStartingSkillSelectorForTests(eligibleSkillIds);
            return eligibleSkillIds.Contains(selectedSkillId) ? selectedSkillId : new StringName();
        }
        return eligibleSkillIds[TrueRandomSeedService.RandiRange(0, eligibleSkillIds.Count - 1)];
    }

    private void EquipStartingWeaponForSkill(
        PartyMemberState member_state,
        SkillDefinition skillDefinition
    )
    {
        StringName itemId = ResolveStartingWeaponItemIdForSkill(skillDefinition);
        EquipStartingItem(member_state, itemId, EquipmentSlotKind.MainHand);
    }

    private void EquipStartingItem(
        PartyMemberState memberState,
        StringName itemId,
        EquipmentSlotKind slotKind
    )
    {
        if (memberState?.equipment_state == null)
            return;
        // 起始装备的引用和槽位由配置跨域校验保证有效。
        ItemDefinition itemDefinition = GetItemDefsTyped()[itemId];
        StringName instanceId = AllocateEquipmentInstanceId();
        if (instanceId == "")
        {
            throw new InvalidOperationException(
                $"Could not allocate an equipment instance id for the starting equipment {itemId}."
            );
        }
        EquipmentInstanceState equipmentInstance = EquipmentInstanceState.CreateInstance(
            itemId,
            instanceId
        );
        StringName slotId = EquipmentRules.ToStringName(slotKind);
        IReadOnlyList<StringName> occupiedSlots = itemDefinition.GetFinalOccupiedSlotIdsTyped(slotId);
        if (!memberState.equipment_state.SetEquippedEntry(
            slotId,
            itemId,
            occupiedSlots,
            equipmentInstance
        ))
            throw new InvalidOperationException($"Could not equip starting item {itemId} in {slotId}.");
    }

    private StringName ResolveStartingWeaponItemIdForSkill(SkillDefinition skillDefinition)
    {
        // 与 CreateDefaultPartyState 同一份配置，处理方式必须一致：那边是 ?? throw，
        // 这边返回 "" 会让新角色空手开局。
        NewGamePartyDefinition partyDefinition =
            GetGameplayConfigurationTyped()?.NewGameParty
            ?? throw new InvalidOperationException(
                "New-game party configuration is unavailable."
            );
        var candidates = new List<StringName>();
        foreach (NewGameStartingWeaponRuleDefinition rule in partyDefinition.StartingWeaponRules)
        {
            if (SkillHasAnyTag(skillDefinition, rule.RequiredSkillTagsAny))
                candidates.Add(rule.ItemId);
        }
        candidates.Add(partyDefinition.StartingWeaponFallbackItemId);
        return FirstValidStartingWeaponItemId(candidates);
    }

    private static bool SkillHasAnyTag(
        SkillDefinition skillDefinition,
        IReadOnlyList<StringName> tagIds
    )
    {
        if (skillDefinition == null)
            return false;
        foreach (StringName tagId in tagIds)
        {
            if (skillDefinition.HasTag(tagId))
                return true;
        }
        return false;
    }

    private StringName FirstValidStartingWeaponItemId(IEnumerable<StringName> candidates)
    {
        foreach (StringName itemId in candidates)
        {
            if (itemId == "")
                continue;
            if (
                GetItemDefsTyped().TryGetValue(itemId, out ItemDefinition itemDefinition)
                && itemDefinition.IsWeapon()
            )
                return itemId;
        }
        // 候选列表末尾始终是 starting_weapon_fallback_item_id，而
        // GameplayConfigurationCrossDomainValidator 已保证它存在且是武器。
        throw new InvalidOperationException(
            "No starting weapon candidate resolved to a registered weapon item."
        );
    }

    private void RefreshProgressionRuntimeState(UnitProgress progression)
    {
        if (progression == null)
            return;
        var progressionService = new ProgressionService();
        progressionService.SetupDefinitions(
            progression,
            GetRandomStartSkillDefinitions(),
            GetProfessionDefsTyped()
        );
        progressionService.RefreshRuntimeState();
    }

    private IReadOnlyDictionary<StringName, SkillDefinition> GetRandomStartSkillDefinitions()
    {
        return GetSkillDefinitionsTyped();
    }

    private static List<StringName> GetSortedSkillDefinitionIds(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions
    )
    {
        var sortedSkillIds = new List<StringName>(skillDefinitions?.Keys ?? Array.Empty<StringName>());
        sortedSkillIds.Sort((left, right) => string.CompareOrdinal(left.ToString(), right.ToString()));
        return sortedSkillIds;
    }

    public int ResolveRandomStartSkillInitialLevel(SkillDefinition skillDefinition)
    {
        return StartingSkillEligibilityRules.ResolveInitialLevel(skillDefinition);
    }
}
