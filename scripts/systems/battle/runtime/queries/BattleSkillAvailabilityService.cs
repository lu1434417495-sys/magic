using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

internal enum BattleSkillAvailabilityConsumer
{
    ManualSelection,
    PreviewExecution,
    Hud,
    TextSnapshot,
    AiPlanning,
    AiScoring,
    ScopedAutoCast,
}

internal sealed class BattleSkillAvailabilityQuery
{
    internal BattleUnitState User { get; init; }
    internal BattleSkillAvailabilityConsumer Consumer { get; init; }
    internal bool IncludeKnownSkills { get; init; } = true;
    internal bool IncludeEquipmentSkills { get; init; } = false;
    internal bool IncludeScopedAutoCast { get; init; } = false;
    internal bool IncludeTemporarySkills { get; init; } = true;
    internal int WorldStep { get; init; } = -1;
    internal BattleState BattleState { get; init; }
}

internal sealed class BattleAvailableSkillEntry
{
    internal BattleEquipmentResourceActionView BattleResourceAction { get; init; }
    internal bool IsTemporaryPreparation { get; init; }
    internal StringName TemporaryGrantId { get; init; } = "";
    internal int TemporaryRemainingUses { get; init; }
    internal int TemporaryExpiresAtTu { get; init; }
    internal string TemporaryOriginLabel { get; init; } = "";
    internal BattleSkillEntryRef EntryRef { get; init; }
    internal SkillDefinition SkillDefinition { get; init; }
    internal int SkillLevel { get; init; }
    internal bool IsSelectable { get; init; } = true;
    internal StringName DisabledReason { get; init; } = "";
    internal IReadOnlyList<StringName> SuppressedSourceKeys { get; init; } =
        System.Array.Empty<StringName>();
    internal StringName EquipmentBindingId { get; init; } = "";
    internal StringName EquipmentGrantedActionId { get; init; } = "";
    internal StringName EquipmentUsageGroupId { get; init; } = "";
    internal StringName EquipmentGearSetId { get; init; } = "";
    internal EquipmentAbilityUsageOwnerKind EquipmentUsageOwnerKind { get; init; } =
        EquipmentAbilityUsageOwnerKind.EquipmentInstance;
    internal EquipmentAbilityUsagePeriodKind EquipmentUsagePeriodKind { get; init; } =
        EquipmentAbilityUsagePeriodKind.None;
    internal int EquipmentMaxUsesPerPeriod { get; init; }
}

internal sealed class BattleSkillAvailabilityView
{
    private static readonly IReadOnlyList<BattleAvailableSkillEntry> EmptyEntries =
        System.Array.Empty<BattleAvailableSkillEntry>();
    private readonly Dictionary<StringName, BattleAvailableSkillEntry> _entriesById;

    internal BattleSkillAvailabilityView(IReadOnlyList<BattleAvailableSkillEntry> skillEntries)
    {
        SkillEntries = skillEntries ?? EmptyEntries;
        _entriesById = new Dictionary<StringName, BattleAvailableSkillEntry>(SkillEntries.Count);
        foreach (BattleAvailableSkillEntry entry in SkillEntries)
        {
            if (entry == null || IsEmpty(entry.EntryRef.SkillEntryId))
            {
                continue;
            }
            _entriesById[entry.EntryRef.SkillEntryId] = entry;
        }
    }

    internal IReadOnlyList<BattleAvailableSkillEntry> SkillEntries { get; }

    internal bool TryResolveSkillEntry(
        StringName skillEntryId,
        out BattleAvailableSkillEntry entry
    )
    {
        StringName normalized = NormalizeStringName(skillEntryId);
        return TryResolveNormalizedSkillEntry(normalized, out entry);
    }

    internal bool TryResolveNormalizedSkillEntry(
        StringName normalizedSkillEntryId,
        out BattleAvailableSkillEntry entry
    )
    {
        entry = null;
        return normalizedSkillEntryId != null
            && _entriesById.TryGetValue(normalizedSkillEntryId, out entry);
    }

    private static StringName NormalizeStringName(StringName value) =>
        ProgressionDataUtils.to_string_name(value);

    private static bool IsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());
}

internal sealed class BattleSkillAccessResult
{
    internal bool Allowed { get; init; }
    internal BattleAvailableSkillEntry Entry { get; init; }
    internal StringName ErrorCode { get; init; } = "";
    internal string Message { get; init; } = "";

    internal static BattleSkillAccessResult Allow(BattleAvailableSkillEntry entry) =>
        new() { Allowed = true, Entry = entry };

    internal static BattleSkillAccessResult Deny(StringName errorCode, string message) =>
        new()
        {
            Allowed = false,
            ErrorCode = errorCode,
            Message = message ?? "",
        };
}

internal sealed class BattleSkillAvailabilityService
{
    internal const string SkillEntryDisabledMessage = "技能入口当前不可用。";

    internal static string GetSkillEntryDisabledMessage(
        StringName reason,
        BattleAvailableSkillEntry entry = null
    )
    {
        string resourceName = !string.IsNullOrWhiteSpace(entry?.BattleResourceAction?.Profile?.DisplayName)
            ? entry.BattleResourceAction.Profile.DisplayName.Trim()
            : "战斗资源";
        string actionName = !string.IsNullOrWhiteSpace(entry?.SkillDefinition?.DisplayName)
            ? entry.SkillDefinition.DisplayName.Trim()
            : $"{resourceName}动作";
        return reason?.ToString() switch
        {
            "stored_spell_energy_unavailable" => "尚未储存法术能量，或能量已消散。",
            "equipment_form_inactive" => "当前未处于可结束的形态。",
            "temporary_skill_not_observed" => "本场尚未亲眼观察到这个法术。",
            "temporary_skill_already_learned" => "已经掌握该书目等级，无需研习。",
            "temporary_skill_review_requires_mastery" => "全部书目达到研习等级后才能温故。",
            "temporary_skill_grant_already_active" => "已有一页，请先使用、弃置或等待到期。",
            "temporary_skill_requires_full_set_mode" => "预置工具仅供开战满套模式使用。",
            "temporary_skill_instance_occupied" => "该戒指本战已被满套模式占用，不能调用日额度。",
            "temporary_skill_allowance_exhausted" => "本模式的页额度已经用完。",
            "temporary_skill_expired" => "临时法术已经到期。",
            "temporary_skill_source_lost" => "临时法术的装备来源已失效。",
            "equipment_mp_recovery_unavailable" => "法力未解锁或当前法力已满。",
            "equipment_resource_recovery_unavailable" => "当前没有可恢复的已解锁资源。",
            "equipment_resource_tier_missing" => "尚未达到该动作所需的套装件数。",
            "equipment_resource_uninitialized" => "战斗资源尚未初始化。",
            "equipment_resource_insufficient" => $"{resourceName}不足。",
            "equipment_resource_full" => $"{resourceName}已满。",
            "equipment_resource_cooldown" => $"{actionName}仍在冷却。",
            "equipment_resource_form_active" => "强化形态已经生效。",
            "equipment_resource_move_prepared" => "已有移动准备或正在生效。",
            "equipment_resource_guard_no_improvement" => $"{actionName}无法改善当前临时生命。",
            "equipment_resource_stale" => $"{resourceName}费用或档位已改变，请重新选择动作。",
            "equipment_resource_auto_cast" => $"{actionName}不支持自动或延迟施放。",
            "equipment_movement_followup_unavailable" => "当前没有可用的侧步或连猎机会。",
            _ => SkillEntryDisabledMessage,
        };
    }

    private static readonly IReadOnlyDictionary<StringName, SkillDefinition> EmptySkillDefinitions =
        new ReadOnlyDictionary<StringName, SkillDefinition>(
            new Dictionary<StringName, SkillDefinition>()
        );
    private static readonly IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> EmptyEquipmentAbilityBindings =
        new ReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>(
            new Dictionary<StringName, EquipmentAbilityBindingDefinition>()
        );
    private static readonly IReadOnlyDictionary<StringName, ItemDefinition> EmptyItemDefinitions =
        new ReadOnlyDictionary<StringName, ItemDefinition>(
            new Dictionary<StringName, ItemDefinition>()
        );

    private readonly ISkillCatalog _skillCatalog;
    private readonly IReadOnlyDictionary<StringName, SkillDefinition> _skillDefinitions;
    private readonly IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> _equipmentAbilityBindings;
    private readonly IReadOnlyDictionary<StringName, ItemDefinition> _itemDefinitions;

    internal BattleSkillAvailabilityService(
        ISkillCatalog skillCatalog,
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null
    )
    {
        _skillCatalog = skillCatalog;
        _skillDefinitions = skillDefinitions ?? EmptySkillDefinitions;
        _equipmentAbilityBindings = equipmentAbilityBindings
            ?? EmptyEquipmentAbilityBindings;
        _itemDefinitions = itemDefinitions ?? EmptyItemDefinitions;
    }

    internal BattleSkillAvailabilityService(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings = null,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions = null
    )
        : this(null, skillDefinitions, equipmentAbilityBindings, itemDefinitions) { }

    internal BattleSkillAvailabilityView BuildView(BattleSkillAvailabilityQuery query)
    {
        var entries = new List<BattleAvailableSkillEntry>();
        BattleUnitState user = query?.User;
        if (user == null)
        {
            return new BattleSkillAvailabilityView(entries);
        }

        if (query == null || query.IncludeKnownSkills)
        {
            AddKnownSkillEntries(user, entries);
        }
        if (query?.IncludeEquipmentSkills == true)
        {
            AddEquipmentSkillEntries(user, entries, query.WorldStep, query.BattleState);
        }
        if (query?.IncludeTemporarySkills != false && query?.Consumer != BattleSkillAvailabilityConsumer.ScopedAutoCast)
            AddTemporarySkillEntries(user, entries, query?.BattleState?.timeline?.current_tu ?? 0);
        if (query?.Consumer is BattleSkillAvailabilityConsumer.AiPlanning or BattleSkillAvailabilityConsumer.AiScoring)
            entries.RemoveAll(entry => _equipmentAbilityBindings.TryGetValue(entry.EquipmentBindingId, out var binding)
                && System.Linq.Enumerable.Any(binding.GetProfiles<EquipmentSpatialProfileDefinition>(), profile =>
                    profile.Kind == EquipmentSpatialProfileKind.ReactionBlink
                    && profile.ActivationSkillId == entry.SkillDefinition.SkillId));

        return new BattleSkillAvailabilityView(entries);
    }

    internal bool TryGetSkillEntryBySlot(
        BattleSkillAvailabilityQuery query,
        int slotIndex,
        out BattleAvailableSkillEntry entry
    )
    {
        entry = null;
        if (slotIndex < 0)
        {
            return false;
        }
        BattleSkillAvailabilityView view = BuildView(query);
        if (slotIndex >= view.SkillEntries.Count)
        {
            return false;
        }
        entry = view.SkillEntries[slotIndex];
        return entry != null;
    }

    internal bool TryResolveSkillEntry(
        BattleSkillAvailabilityQuery query,
        StringName skillEntryId,
        out BattleAvailableSkillEntry entry
    )
    {
        BattleSkillAvailabilityView view = BuildView(query);
        return view.TryResolveSkillEntry(skillEntryId, out entry);
    }

    internal int ResolveSkillEntryLevel(
        BattleSkillAvailabilityQuery query,
        StringName skillEntryId,
        int fallback = 0
    )
    {
        return TryResolveSkillEntry(query, skillEntryId, out BattleAvailableSkillEntry entry)
            ? entry.SkillLevel
            : fallback;
    }

    internal BattleSkillAccessResult ValidateSkillCommandEntryAccess(
        BattleState battleState,
        BattleCommand command,
        BattleSkillAvailabilityConsumer consumer,
        int worldStep
    )
    {
        if (command == null)
        {
            return BattleSkillAccessResult.Deny("missing_command", "技能命令无效。");
        }
        if (
            battleState == null
            || !battleState.TryResolveUnitReadOnly(command.unit_id, out BattleUnitState unit)
        )
        {
            return BattleSkillAccessResult.Deny("missing_unit", "当前单位无效。");
        }
        if (
            !TryValidateSkillCommandIdentity(
                command,
                out StringName normalizedEntryId,
                out StringName normalizedSkillId,
                out BattleSkillAccessResult identityFailure
            )
        )
        {
            return identityFailure;
        }
        BattleSkillAvailabilityView availabilityView = BuildView(
            new BattleSkillAvailabilityQuery
            {
                User = unit,
                Consumer = consumer,
                IncludeKnownSkills = true,
                IncludeEquipmentSkills = true,
                WorldStep = worldStep,
                BattleState = battleState,
            }
        );
        return ValidateNormalizedSkillCommandEntryAccess(
            availabilityView,
            command,
            consumer,
            normalizedEntryId,
            normalizedSkillId
        );
    }

    internal static BattleSkillAccessResult ValidateNormalizedSkillCommandEntryAccess(
        BattleSkillAvailabilityView availabilityView,
        BattleCommand command,
        BattleSkillAvailabilityConsumer consumer,
        StringName normalizedEntryId,
        StringName normalizedSkillId
    )
    {
        BattleSkillAccessResult result = ValidateNormalizedSkillEntryAccess(
            availabilityView,
            normalizedEntryId,
            normalizedSkillId
        );
        if (result.Allowed && result.Entry?.BattleResourceAction is { } resource)
        {
            if (command.GetBattleResourceStamp() is { } commandStamp && commandStamp != resource.Stamp)
                return BattleSkillAccessResult.Deny(
                    "equipment_resource_stale",
                    GetSkillEntryDisabledMessage("equipment_resource_stale", result.Entry)
                );
            if (consumer == BattleSkillAvailabilityConsumer.ScopedAutoCast)
                return BattleSkillAccessResult.Deny(
                    "equipment_resource_auto_cast",
                    GetSkillEntryDisabledMessage("equipment_resource_auto_cast", result.Entry)
                );
        }
        return result;
    }

    internal int ResolveSkillCommandEntryLevel(
        BattleState battleState,
        BattleCommand command,
        BattleSkillAvailabilityConsumer consumer,
        int worldStep,
        int fallback = 0
    )
    {
        BattleSkillAccessResult accessResult = ValidateSkillCommandEntryAccess(
            battleState,
            command,
            consumer,
            worldStep
        );
        return accessResult.Allowed && accessResult.Entry != null
            ? accessResult.Entry.SkillLevel
            : fallback;
    }

    internal BattleSkillAccessResult ValidateSkillEntryAccess(
        BattleSkillAvailabilityQuery query,
        StringName skillEntryId,
        StringName expectedSkillId
    )
    {
        if (
            !TryValidateSkillEntryIdentity(
                skillEntryId,
                expectedSkillId,
                out StringName normalizedEntryId,
                out StringName normalizedSkillId,
                out BattleSkillAccessResult identityFailure
            )
        )
        {
            return identityFailure;
        }
        return ValidateNormalizedSkillEntryAccess(
            BuildView(query),
            normalizedEntryId,
            normalizedSkillId
        );
    }

    internal static bool TryValidateSkillCommandIdentity(
        BattleCommand command,
        out StringName normalizedEntryId,
        out StringName normalizedSkillId,
        out BattleSkillAccessResult failure
    )
    {
        if (command == null)
        {
            normalizedEntryId = "";
            normalizedSkillId = "";
            failure = BattleSkillAccessResult.Deny("missing_command", "技能命令无效。");
            return false;
        }
        return TryValidateSkillEntryIdentity(
            command.skill_entry_id,
            command.skill_id,
            out normalizedEntryId,
            out normalizedSkillId,
            out failure
        );
    }

    private static bool TryValidateSkillEntryIdentity(
        StringName skillEntryId,
        StringName expectedSkillId,
        out StringName normalizedEntryId,
        out StringName normalizedSkillId,
        out BattleSkillAccessResult failure
    )
    {
        normalizedEntryId = NormalizeStringName(skillEntryId);
        normalizedSkillId = NormalizeStringName(expectedSkillId);
        if (IsEmpty(normalizedEntryId))
        {
            failure = BattleSkillAccessResult.Deny(
                "missing_skill_entry_id",
                "技能入口无效。"
            );
            return false;
        }
        if (IsEmpty(normalizedSkillId))
        {
            failure = BattleSkillAccessResult.Deny("missing_skill_id", "技能无效。");
            return false;
        }
        failure = null;
        return true;
    }

    private static BattleSkillAccessResult ValidateNormalizedSkillEntryAccess(
        BattleSkillAvailabilityView view,
        StringName normalizedEntryId,
        StringName normalizedSkillId
    )
    {
        if (
            view == null
            || !view.TryResolveNormalizedSkillEntry(
                normalizedEntryId,
                out BattleAvailableSkillEntry entry
            )
        )
        {
            return BattleSkillAccessResult.Deny(
                "stale_skill_entry_id",
                "技能入口已失效。"
            );
        }
        if (entry.EntryRef.SkillId != normalizedSkillId)
        {
            return BattleSkillAccessResult.Deny(
                "skill_entry_mismatch",
                "技能入口与技能不匹配。"
            );
        }
        if (!entry.IsSelectable)
        {
            return BattleSkillAccessResult.Deny(
                IsEmpty(entry.DisabledReason) ? "skill_entry_disabled" : entry.DisabledReason,
                GetSkillEntryDisabledMessage(entry.DisabledReason, entry)
            );
        }
        return BattleSkillAccessResult.Allow(entry);
    }

    private void AddKnownSkillEntries(
        BattleUnitState user,
        List<BattleAvailableSkillEntry> entries
    )
    {
        BattleKnownActiveSkillReadView knownActiveSkills =
            user.GetKnownActiveSkillsViewTyped();
        if (knownActiveSkills.Count == 0)
        {
            return;
        }

        var seenSkillIds = new HashSet<StringName>();
        foreach (StringName rawSkillId in knownActiveSkills)
        {
            StringName skillId = NormalizeStringName(rawSkillId);
            if (IsEmpty(skillId) || !seenSkillIds.Add(skillId))
            {
                continue;
            }
            TryGetSkillDefinition(skillId, out SkillDefinition skillDefinition);
            entries.Add(
                new BattleAvailableSkillEntry
                {
                    EntryRef = new BattleSkillEntryRef(
                        BattleSkillEntryIds.KnownSkill(skillId),
                        skillId,
                        BattleSkillEntrySourceKind.KnownSkill,
                        ""
                    ),
                    SkillDefinition = skillDefinition,
                    SkillLevel = ResolveKnownSkillLevel(user, skillId),
                    IsSelectable = true,
                    DisabledReason = "",
                    SuppressedSourceKeys = System.Array.Empty<StringName>(),
                }
            );
        }
    }

    private void AddEquipmentSkillEntries(
        BattleUnitState user,
        List<BattleAvailableSkillEntry> entries,
        int worldStep,
        BattleState battleState
    )
    {
        BattleEquipmentAbilitySourceListReadView sources =
            user?.GetEquipmentAbilitySourcesReadViewTyped()
            ?? new BattleEquipmentAbilitySourceListReadView(
                null
            );
        if (
            !sources.IsPresent
            || _equipmentAbilityBindings == null
            || _equipmentAbilityBindings.Count == 0
        )
        {
            return;
        }

        var seenEntryIds = new HashSet<StringName>();
        foreach (
            BattleEquipmentAbilitySourceReadView source in sources
        )
        {
            if (source?.AbilityIds == null)
            {
                continue;
            }

            foreach (StringName rawBindingId in source.AbilityIds)
            {
                StringName bindingId = NormalizeStringName(rawBindingId);
                if (
                    IsEmpty(bindingId)
                    || !_equipmentAbilityBindings.TryGetValue(
                        bindingId,
                        out EquipmentAbilityBindingDefinition binding
                    )
                    || binding?.GrantedActions == null
                )
                {
                    continue;
                }

                foreach (EquipmentGrantedActionDefinition grant in binding.GrantedActions)
                {
                    if (grant == null || grant.GrantedKind != EquipmentGrantedActionKind.Skill)
                    {
                        continue;
                    }
                    StringName skillId = NormalizeStringName(grant.SkillId);
                    if (IsEmpty(skillId) || !TryGetSkillDefinition(skillId, out SkillDefinition skillDefinition))
                    {
                        continue;
                    }
                    if (
                        skillDefinition.SkillTypeKind != SkillTypeKind.Active
                        || !skillDefinition.CanUseInCombat()
                    )
                    {
                        continue;
                    }
                    StringName entryId = BattleSkillEntryIds.EquipmentSkill(
                        binding.BindingId,
                        source.SourceEquipmentInstanceId,
                        source.EffectiveInstanceKey,
                        grant.GrantedActionId,
                        skillId
                    );
                    if (IsEmpty(entryId) || !seenEntryIds.Add(entryId))
                    {
                        continue;
                    }
                    bool preparation = BattleTemporarySkillRules.TryGetPreparation(binding, grant.GrantedActionId, out var temporaryProfile, out _);
                    bool fullSetPreparation = preparation && battleState?.GetTemporarySkillMode(user, temporaryProfile) == BattleTemporarySkillMode.FullSetBattle;
                    StringName disabledReason = "";
                    bool isSelectable = preparation || EquipmentAbilityUsageRuntime.IsAvailableForGrant(
                        user,
                        source,
                        binding,
                        grant,
                        worldStep,
                        battleState,
                        _equipmentAbilityBindings,
                        _itemDefinitions,
                        out disabledReason
                    );
                    if (isSelectable) isSelectable = BattleEquipmentDefenseActivationRules.CanPrepare(user, binding, source, skillId,
                        battleState?.timeline?.current_tu ?? 0, out disabledReason);
                    if (isSelectable) isSelectable = BattleTemporarySkillRules.CanPrepare(user, source, binding, grant,
                        battleState?.timeline?.current_tu ?? 0, out disabledReason, battleState, worldStep);
                    if (isSelectable && System.Linq.Enumerable.Any(binding.GetProfiles<EquipmentGrantedResourceRecoveryDefinition>(), p => p.GrantedActionId == grant.GrantedActionId)
                        && !System.Linq.Enumerable.Any(binding.GetProfiles<EquipmentGrantedResourceRecoveryDefinition>(), p => p.GrantedActionId == grant.GrantedActionId
                            && (p.ResolveHpAmount(user.attribute_snapshot?.GetValue("hp_max") ?? 0, user.GetCurrentHp()) > 0
                                || p.ResolveMpAmount(user.attribute_snapshot?.GetValue("mp_max") ?? 0, user.GetCurrentMp(), user.HasCombatResourceUnlocked("mp")) > 0)))
                    { isSelectable = false; disabledReason = "equipment_resource_recovery_unavailable"; }
                    if (
                        isSelectable
                        && EquipmentAbilityUsageRuntime.GetPerBattleCooldownRemainingTu(
                            user,
                            source,
                            grant,
                            battleState
                        ) > 0
                    )
                    {
                        isSelectable = false;
                        disabledReason = "equipment_skill_cooldown_active";
                    }
                    if (isSelectable)
                        isSelectable = BattleEquipmentSummonAvailabilityRules.CanUse(
                            user,
                            source,
                            binding,
                            grant,
                            battleState,
                            out disabledReason
                        );
                    var resourceAction = BattleEquipmentResourceRules.ResolveAction(battleState, user, binding, grant.GrantedActionId);
                    if (isSelectable && resourceAction != null && !resourceAction.IsSelectable)
                    { isSelectable = false; disabledReason = resourceAction.DisabledReason; }
                    if (isSelectable) isSelectable = BattleEquipmentMovementFollowupRules.CanUse(battleState, user, skillId, out disabledReason);
                    entryId = BattleEquipmentMovementFollowupRules.StampEntryId(battleState, user, skillId, entryId);
                    entries.Add(
                        new BattleAvailableSkillEntry
                        {
                            EntryRef = new BattleSkillEntryRef(
                                entryId,
                                skillId,
                                BattleSkillEntrySourceKind.EquipmentSkill,
                                source.SourceEquipmentInstanceId,
                                source.EffectiveInstanceKey
                            ),
                            SkillDefinition = skillDefinition,
                            SkillLevel = ResolveEquipmentGrantedSkillLevel(
                                user,
                                skillId,
                                grant.SkillLevel
                            ),
                            IsSelectable = isSelectable,
                            DisabledReason = disabledReason,
                            SuppressedSourceKeys = System.Array.Empty<StringName>(),
                            EquipmentBindingId = binding.BindingId,
                            BattleResourceAction = resourceAction,
                            IsTemporaryPreparation = preparation,
                            EquipmentGrantedActionId = grant.GrantedActionId,
                            EquipmentUsageGroupId = fullSetPreparation ? temporaryProfile.ModeUsageId : grant.UsageGroupId,
                            EquipmentGearSetId = fullSetPreparation ? temporaryProfile.ModeGearSetId : source.GearSetId,
                            EquipmentUsageOwnerKind = fullSetPreparation ? EquipmentAbilityUsageOwnerKind.GearSetBattle : grant.UsageOwnerKind,
                            EquipmentUsagePeriodKind = fullSetPreparation ? EquipmentAbilityUsagePeriodKind.PerBattle : grant.UsagePeriodKind,
                            EquipmentMaxUsesPerPeriod = fullSetPreparation ? temporaryProfile.ModeMaxPages : grant.MaxUsesPerPeriod,
                        }
                    );
                }
            }
        }
    }

    private bool TryGetSkillDefinition(StringName skillId, out SkillDefinition skillDefinition)
    {
        skillDefinition = null;
        if (IsEmpty(skillId))
        {
            return false;
        }
        if (_skillCatalog != null && _skillCatalog.TryGetSkillDefinition(skillId, out skillDefinition))
        {
            return true;
        }
        return _skillDefinitions != null
            && _skillDefinitions.TryGetValue(skillId, out skillDefinition);
    }

    private void AddTemporarySkillEntries(BattleUnitState user, List<BattleAvailableSkillEntry> entries, int now)
    {
        foreach (var grant in user.TemporarySkills.Grants)
        {
            if (!TryGetSkillDefinition(grant.SkillId, out var skill)) continue;
            bool allowed = BattleTemporarySkillRules.CanUseGrant(user, grant, _equipmentAbilityBindings, now, out var reason);
            entries.Add(new BattleAvailableSkillEntry
            {
                EntryRef = new(BattleSkillEntryIds.TemporaryStudy(grant.GrantId, grant.SkillId), grant.SkillId,
                    BattleSkillEntrySourceKind.TemporaryStudy, grant.SourceEquipmentInstanceId, grant.SourceEffectiveInstanceKey),
                SkillDefinition = skill, SkillLevel = grant.SkillLevel, IsSelectable = allowed, DisabledReason = reason,
                TemporaryGrantId = grant.GrantId, TemporaryRemainingUses = grant.RemainingUses,
                TemporaryExpiresAtTu = grant.ExpiresAtTu, TemporaryOriginLabel = grant.OriginLabel,
            });
        }
    }

    private static int ResolveKnownSkillLevel(BattleUnitState user, StringName skillId)
    {
        if (user == null || IsEmpty(skillId))
        {
            return 0;
        }
        int explicitLevel = user.GetKnownSkillLevelTyped(skillId, int.MinValue);
        if (explicitLevel != int.MinValue)
        {
            return explicitLevel;
        }
        return user.KnowsActiveSkill(skillId) ? 1 : 0;
    }

    private static int ResolveEquipmentGrantedSkillLevel(
        BattleUnitState user,
        StringName skillId,
        int grantSkillLevel
    )
    {
        int learnedSkillLevel = ResolveKnownSkillLevel(user, skillId);
        return Mathf.Max(Mathf.Max(grantSkillLevel, 1), learnedSkillLevel);
    }

    private static StringName NormalizeStringName(StringName value) =>
        ProgressionDataUtils.to_string_name(value);

    private static bool IsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());
}
