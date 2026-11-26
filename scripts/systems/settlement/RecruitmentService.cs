using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record RecruitmentMutationResult(
    bool Success,
    string Message,
    StringName MemberId,
    bool AssignedToActiveRoster
)
{
    internal static RecruitmentMutationResult Failure(string message) =>
        new(false, message ?? "招募失败。", "", false);
}

internal static class RecruitmentAccessPolicy
{
    internal static bool IsActuallyAtSettlement(
        Vector2I origin,
        Vector2I footprintSize,
        Vector2I playerCoord,
        bool settlementEntryActive,
        Vector2I settlementEntryTargetCoord
    ) => ContainsCoord(origin, footprintSize, playerCoord)
        || (
            settlementEntryActive
            && ContainsCoord(origin, footprintSize, settlementEntryTargetCoord)
        );

    private static bool ContainsCoord(Vector2I origin, Vector2I size, Vector2I coord)
    {
        int width = Math.Max(size.X, 1);
        int height = Math.Max(size.Y, 1);
        return coord.X >= origin.X
            && coord.Y >= origin.Y
            && coord.X < origin.X + width
            && coord.Y < origin.Y + height;
    }
}

internal sealed class RecruitmentService
{
    internal const string InteractionScriptId = "service_recruit_companion";
    internal const string ActionId = "recruitment:hire";

    internal SettlementServiceMetadata BuildServiceMetadata(
        IReadOnlyDictionary<StringName, RecruitmentCandidateDefinition> candidates,
        PartyState party,
        StringName worldGenerationId
    )
    {
        RecruitmentCandidateDefinition candidate = ResolveAvailableCandidate(
            candidates,
            worldGenerationId
        );
        if (candidate == null)
            return new SettlementServiceMetadata("无候选", false, "当前没有可招募的队友");
        if (party?.HasMemberState(candidate.MemberId) == true)
            return new SettlementServiceMetadata(
                $"{candidate.CostGold} 金",
                false,
                $"{candidate.DisplayName} 已在队伍中"
            );
        return new SettlementServiceMetadata($"{candidate.CostGold} 金", true);
    }

    internal SettlementServiceWindowData BuildWindowData(
        StringName settlementId,
        StringName actionId,
        string settlementDisplayName,
        StringName facilityId,
        string facilityName,
        StringName npcId,
        string npcName,
        string serviceType,
        string feedbackText,
        IReadOnlyDictionary<StringName, RecruitmentCandidateDefinition> candidates,
        PartyState party,
        StringName worldGenerationId,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ItemDefinition> items
    )
    {
        int gold = party?.GetGold() ?? 0;
        var entries = new List<SettlementServiceWindowEntryData>();
        foreach (
            RecruitmentCandidateDefinition candidate in (candidates?.Values
                ?? Array.Empty<RecruitmentCandidateDefinition>()).OrderBy(
                value => value.CandidateId.ToString(),
                StringComparer.Ordinal
            )
        )
        {
            if (!candidate.IsAvailableInWorld(worldGenerationId))
                continue;
            bool alreadyRecruited = party?.HasMemberState(candidate.MemberId) == true;
            bool canAfford = gold >= candidate.CostGold;
            bool enabled = !alreadyRecruited && canAfford;
            string disabledReason = alreadyRecruited
                ? "该候选人已经加入队伍。"
                : !canAfford
                    ? $"还需 {candidate.CostGold - gold} 金。"
                    : "";
            entries.Add(
                new SettlementServiceWindowEntryData(
                    candidate.CandidateId,
                    candidate.DisplayName,
                    candidate.SummaryText,
                    BuildCandidateDetails(candidate, skills, items),
                    alreadyRecruited ? "已入队" : canAfford ? "可招募" : "金币不足",
                    $"{candidate.CostGold} 金",
                    enabled,
                    disabledReason,
                    new SettlementRecruitmentSelectionData(candidate.CandidateId)
                )
            );
        }

        return new SettlementServiceWindowData(
            settlementId,
            actionId,
            SettlementPanelKind.Recruitment,
            $"{Fallback(settlementDisplayName, "据点")} · 队友招募",
            $"{Fallback(facilityName, "佣兵工会")} · {Fallback(npcName, "招募官")}  |  金币：{gold}",
            "候选人会携带已列出的技能和装备入队；当前上阵未满四人时直接上阵，否则进入替补。",
            feedbackText ?? "",
            new SettlementServiceWindowLabelsData(
                "确认招募",
                "返回据点",
                "候选人",
                "招募说明",
                "候选状态",
                "招募费用",
                "能力与装备",
                "成员",
                "暂无候选人",
                "—",
                "当前世界没有可招募的候选人。"
            ),
            false,
            InteractionScriptId,
            facilityId,
            facilityName,
            npcId,
            npcName,
            serviceType,
            entries,
            Array.Empty<SettlementMemberOptionData>(),
            "",
            "",
            null
        );
    }

    internal RecruitmentMutationResult Recruit(
        RecruitmentCandidateDefinition candidate,
        PartyState party,
        StringName worldGenerationId,
        int worldStep,
        ProgressionIdentityCatalogData identityCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ProfessionDefinition> professions,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        Func<StringName> equipmentInstanceIdAllocator
    )
    {
        if (candidate == null || party == null)
            return RecruitmentMutationResult.Failure("招募失败：候选人与队伍数据不完整。");
        if (!candidate.IsAvailableInWorld(worldGenerationId))
            return RecruitmentMutationResult.Failure("该候选人不属于当前世界。");
        if (party.HasMemberState(candidate.MemberId))
            return RecruitmentMutationResult.Failure("该候选人已经加入队伍。");
        if (!party.CanAfford(candidate.CostGold))
            return RecruitmentMutationResult.Failure("金币不足，无法完成招募。");
        if (
            !TryBuildMember(
                candidate,
                worldStep,
                identityCatalog,
                skills,
                professions,
                items,
                equipmentInstanceIdAllocator,
                out PartyMemberState member,
                out string failure
            )
        )
        {
            return RecruitmentMutationResult.Failure(failure);
        }

        if (!party.SpendGold(candidate.CostGold))
            return RecruitmentMutationResult.Failure("金币不足，无法完成招募。");
        party.SetMemberState(member);
        bool assignedActive = party.active_member_ids.Count < PartyRosterRules.MaxActiveMemberCount;
        if (assignedActive)
            party.active_member_ids.Add(candidate.MemberId);
        else
            party.reserve_member_ids.Add(candidate.MemberId);
        return new RecruitmentMutationResult(
            true,
            assignedActive
                ? $"{candidate.DisplayName} 已加入队伍并进入上阵编组。"
                : $"{candidate.DisplayName} 已加入队伍并进入替补编组。",
            candidate.MemberId,
            assignedActive
        );
    }

    private static bool TryBuildMember(
        RecruitmentCandidateDefinition candidate,
        int worldStep,
        ProgressionIdentityCatalogData identityCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ProfessionDefinition> professions,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        Func<StringName> equipmentInstanceIdAllocator,
        out PartyMemberState member,
        out string failure
    )
    {
        member = null;
        failure = "招募失败：候选人配置无效。";
        if (
            identityCatalog == null
            || skills == null
            || professions == null
            || items == null
            || equipmentInstanceIdAllocator == null
        )
        {
            return false;
        }

        var candidateMember = new PartyMemberState
        {
            member_id = candidate.MemberId,
            display_name = candidate.DisplayName,
            faction_id = candidate.FactionId,
            portrait_id = candidate.PortraitId,
            control_mode = candidate.ControlMode,
            progression = new UnitProgress
            {
                unit_id = candidate.MemberId,
                display_name = candidate.DisplayName,
                character_level = 0,
                unit_base_attributes = new UnitBaseAttributes(),
            },
        };
        candidateMember.SetIdentity(candidate.RaceId, candidate.SubraceId);
        candidateMember.SetOriginId(candidate.OriginId);
        candidateMember.SetVersatilityPick(candidate.VersatilityPick);
        candidateMember.SetAgeProjection(
            candidate.AgeYears,
            candidate.AgeYears,
            0,
            0
        );
        candidateMember.SetAgeStageProjection(
            candidate.AgeProfileId,
            candidate.NaturalAgeStageId,
            candidate.EffectiveAgeStageId,
            "",
            ""
        );
        candidateMember.SetBodySizeCategory(candidate.BodySizeCategory);
        candidateMember.SetActiveStageAdvancementModifierIds(Array.Empty<StringName>());
        candidateMember.ClearBloodline();
        candidateMember.ClearAscension();
        candidateMember.SetCurrentMp(candidate.CurrentMp);
        foreach (KeyValuePair<StringName, int> attribute in candidate.BaseAttributes)
            candidateMember.progression.unit_base_attributes.SetAttributeValue(
                attribute.Key,
                attribute.Value
            );
        candidateMember.progression.unit_base_attributes.SetAttributeValue(
            AttributeService.ToStringName(AttributeIdKind.MpMax),
            candidate.CurrentMp
        );
        candidateMember.progression.unit_base_attributes.SetAttributeValue(
            "storage_space",
            candidate.StorageSpace
        );
        foreach (StringName skillId in candidate.SkillIds)
        {
            if (!skills.ContainsKey(skillId))
            {
                failure = $"招募失败：候选人的技能 {skillId} 不存在。";
                return false;
            }
            candidateMember.progression.SetSkillProgress(
                new UnitSkillProgress
                {
                    skill_id = skillId,
                    is_learned = true,
                    is_core = false,
                    granted_source_type = UnitSkillProgress.ToStringName(
                        UnitSkillGrantSourceType.Player
                    ),
                    granted_source_id = "recruitment",
                }
            );
        }
        if (
            !CharacterCreationService.InitializeCreationGrowth(
                candidateMember,
                identityCatalog,
                Math.Max(worldStep, 0),
                skills
            )
        )
        {
            failure = "招募失败：候选人的种族成长配置无效。";
            return false;
        }
        IReadOnlyList<string> identityErrors =
            IdentityPayloadValidator.ValidateMemberIdentityTyped(
                candidateMember,
                identityCatalog
            );
        if (identityErrors.Count > 0)
        {
            failure = $"招募失败：候选人的身份配置无效（{identityErrors[0]}）。";
            return false;
        }
        CharacterCreationService.InitializeBirthHealth(candidateMember, identityCatalog);
        var progressionService = new ProgressionService();
        progressionService.SetupDefinitions(
            candidateMember.progression,
            skills,
            professions
        );
        progressionService.RefreshRuntimeState();

        foreach (RecruitmentEquipmentDefinition equipment in candidate.Equipment)
        {
            if (
                !items.TryGetValue(equipment.ItemId, out ItemDefinition item)
                || item == null
                || !item.IsEquipment()
            )
            {
                failure = $"招募失败：候选人的装备 {equipment.ItemId} 不存在。";
                return false;
            }
            StringName instanceId = equipmentInstanceIdAllocator();
            if (instanceId == (StringName)"")
            {
                failure = "招募失败：无法分配装备实例。";
                return false;
            }
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                equipment.ItemId,
                instanceId
            );
            if (
                !candidateMember.equipment_state.SetEquippedEntry(
                    equipment.SlotId,
                    equipment.ItemId,
                    item.GetFinalOccupiedSlotIdsTyped(equipment.SlotId),
                    instance
                )
            )
            {
                failure = $"招募失败：无法装备 {item.DisplayName}。";
                return false;
            }
        }
        member = candidateMember;
        return true;
    }

    private static RecruitmentCandidateDefinition ResolveAvailableCandidate(
        IReadOnlyDictionary<StringName, RecruitmentCandidateDefinition> candidates,
        StringName worldGenerationId
    ) => (candidates?.Values ?? Array.Empty<RecruitmentCandidateDefinition>())
        .Where(candidate => candidate.IsAvailableInWorld(worldGenerationId))
        .OrderBy(candidate => candidate.CandidateId.ToString(), StringComparer.Ordinal)
        .FirstOrDefault();

    private static string BuildCandidateDetails(
        RecruitmentCandidateDefinition candidate,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ItemDefinition> items
    )
    {
        string skillText = string.Join(
            "、",
            candidate.SkillIds.Select(skillId =>
                skills != null && skills.TryGetValue(skillId, out SkillDefinition skill)
                    ? skill.DisplayName
                    : skillId.ToString()
            )
        );
        string equipmentText = string.Join(
            "、",
            candidate.Equipment.Select(equipment =>
                items != null && items.TryGetValue(equipment.ItemId, out ItemDefinition item)
                    ? item.DisplayName
                    : equipment.ItemId.ToString()
            )
        );
        string attributeText = string.Join(
            "，",
            candidate.BaseAttributes.OrderBy(
                pair => pair.Key.ToString(),
                StringComparer.Ordinal
            ).Select(pair => $"{AttributeLabel(pair.Key)} {pair.Value}")
        );
        return $"{candidate.DetailsText}\n能力：{attributeText}\n技能：{skillText}\n装备：{equipmentText}";
    }

    private static string AttributeLabel(StringName attributeId) =>
        attributeId.ToString() switch
        {
            "strength" => "力量",
            "agility" => "敏捷",
            "constitution" => "体质",
            "perception" => "感知",
            "intelligence" => "智力",
            "willpower" => "意志",
            _ => attributeId.ToString(),
        };

    private static string Fallback(string value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}
