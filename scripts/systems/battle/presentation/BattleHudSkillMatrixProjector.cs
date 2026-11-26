using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleHudSelectionInfo(
    StringName SelectionMode,
    bool IsMultiUnit,
    int MinTargetCount,
    int MaxTargetCount,
    bool ConfirmReady,
    bool AutoCastReady
);

internal readonly record struct BattleHudSkillSlotState(
    string FooterText,
    bool IsDisabled,
    int Cooldown,
    string DisabledReason
);

internal static class BattleHudSkillMatrixProjector
{
    private const int SkillGridSize = 20;
    private static readonly StringName TargetSelectionMultiUnit = "multi_unit";
    private static readonly StringName ProjectileCurrentWeapon = "current_weapon";
    private static readonly StringName TagBasic = "basic";
    private static readonly StringName TagWeapon = "weapon";
    private static readonly StringName TagEquipment = "equipment";
    private static readonly StringName TagHeal = "heal";
    private static readonly StringName TagSupport = "support";
    private static readonly StringName TagBuff = "buff";
    private static readonly StringName TagCleanse = "cleanse";
    private static readonly StringName TagSurvival = "survival";
    private static readonly StringName TagMobility = "mobility";
    private static readonly StringName TagDefense = "defense";
    private static readonly StringName TagDodge = "dodge";
    private static readonly StringName TagStealth = "stealth";
    private static readonly StringName TagGuard = "guard";
    private static readonly StringName TagControl = "control";
    private static readonly StringName TagDebuff = "debuff";
    private static readonly StringName TagSeal = "seal";
    private static readonly StringName TagTerrain = "terrain";
    private static readonly StringName TagMark = "mark";
    private static readonly StringName TagIllusion = "illusion";
    private static readonly StringName TagOutput = "output";
    private static readonly StringName TagDamage = "damage";
    private static readonly StringName TagAoe = "aoe";

    // Semantic slot accent palette (no string-hash randomization).
    private static readonly Color AccentAttackDamage = new(0.90f, 0.44f, 0.28f, 1.0f);
    private static readonly Color AccentWeaponBasic = new(0.92f, 0.68f, 0.34f, 1.0f);
    private static readonly Color AccentHealSupport = new(0.28f, 0.78f, 0.58f, 1.0f);
    private static readonly Color AccentControlStatus = new(0.66f, 0.46f, 0.90f, 1.0f);
    private static readonly Color AccentMobilityDefense = new(0.38f, 0.72f, 0.92f, 1.0f);
    private static readonly Color AccentEquipmentGold = new(0.86f, 0.69f, 0.36f, 1.0f);
    private static readonly Color AccentTemporaryGold = new(0.95f, 0.78f, 0.42f, 1.0f);

    internal static string BuildSkillTitle(
        string selectedSkillName,
        string selectedSkillVariantName
    )
    {
        if (string.IsNullOrEmpty(selectedSkillName))
            return "技能矩阵";
        if (string.IsNullOrEmpty(selectedSkillVariantName))
            return selectedSkillName;
        return $"{selectedSkillName} · {selectedSkillVariantName}";
    }

    internal static string BuildSkillSubtitle(
        IBattleHudContext context,
        BattleUnitState activeUnit,
        string selectedSkillName,
        string selectedSkillVariantName,
        int selectedCount,
        int requiredCount,
        BattleHudSelectionInfo selectionInfo,
        AttackPreviewData hitPreview,
        BattleHudDamagePreviewSummary damagePreview,
        BattlePresentationPayload saveBranchPreview
    )
    {
        if (activeUnit == null)
            return "无可行动单位";
        if (string.IsNullOrEmpty(selectedSkillName))
            return $"当前单位 {BattleHudFormatting.FormatUnitName(activeUnit, "单位")}  ·  已装备技能 {BuildSkillAvailabilityView(context, activeUnit).SkillEntries.Count}";
        string title = BuildSkillTitle(selectedSkillName, selectedSkillVariantName);
        if (selectionInfo.IsMultiUnit)
        {
            int minTargetCount = selectionInfo.MinTargetCount;
            int maxTargetCount = selectionInfo.MaxTargetCount > 0
                ? selectionInfo.MaxTargetCount
                : Mathf.Max(requiredCount, 1);
            if (selectedCount <= 0)
                return $"当前技能 {title}  ·  左键逐个点选目标单位";
            if (selectedCount < minTargetCount)
                return $"当前技能 {title}  ·  已锁定 {selectedCount} 个目标，仍未达到最少 {minTargetCount} 个，继续点选";
            if (selectedCount < maxTargetCount)
                return $"当前技能 {title}  ·  已锁定 {selectedCount} 个目标，最少 {minTargetCount} / 最多 {maxTargetCount} 个，已满足最小数量，可点击自己或空地确认；继续点选将自动施放";
            return $"当前技能 {title}  ·  已锁定 {selectedCount} 个目标，已达到上限 {maxTargetCount} 个，将自动施放";
        }

        var previewParts = new List<string>();
        string saveBranchText = saveBranchPreview.SummaryText;
        if (!string.IsNullOrEmpty(saveBranchText))
            previewParts.Add(saveBranchText);
        string hitPreviewText = hitPreview?.SummaryText ?? "";
        if (!string.IsNullOrEmpty(hitPreviewText))
            previewParts.Add(hitPreviewText);
        string damagePreviewText = damagePreview.SummaryText;
        if (!string.IsNullOrEmpty(damagePreviewText))
            previewParts.Add(damagePreviewText);
        if (previewParts.Count > 0)
            return $"当前技能 {title}  ·  {string.Join("  ·  ", previewParts)}";
        if (requiredCount <= 1)
            return $"当前技能 {title}  ·  左键选择目标格释放";
        return $"当前技能 {title}  ·  选点 {selectedCount}/{requiredCount}";
    }

    internal static IReadOnlyList<BattleHudSkillSlotSnapshot> BuildSkillSlots(
        BattleHudAdapter adapter,
        IBattleHudContext context,
        BattleUnitState activeUnit,
        StringName selectedSkillEntryId
    )
    {
        var skillSlots = new List<BattleHudSkillSlotSnapshot>();
        if (activeUnit != null)
        {
            BattleSkillAvailabilityView availabilityView = BuildSkillAvailabilityView(
                context,
                activeUnit
            );
            // Preserve every canonical slot index for category filtering and scrolling.
            int count = availabilityView.SkillEntries.Count;
            for (int index = 0; index < count; index++)
            {
                BattleAvailableSkillEntry entry = availabilityView.SkillEntries[index];
                if (entry == null)
                    continue;
                StringName skillId = entry.EntryRef.SkillId;
                SkillDefinition skillDefinition = entry.SkillDefinition;
                string displayName = GetSkillDisplayName(skillDefinition, skillId);
                displayName = BattleHudAdapter.SpatialSkillDisplayName(
                    activeUnit,
                    skillId,
                    displayName
                );
                string iconKey = GetSkillIconKey(skillDefinition);
                BattleHudSkillCategory skillCategory = ClassifySkillCategory(
                    entry,
                    skillDefinition
                );
                Color accentColor = BuildSemanticSkillAccentColor(
                    skillCategory,
                    skillDefinition,
                    entry.SkillLevel
                );
                BattleHudSkillSlotState slotState = BuildSkillSlotState(
                    context,
                    activeUnit,
                    skillDefinition,
                    skillId,
                    entry.SkillLevel,
                    entry
                );
                if (!entry.IsSelectable && !slotState.IsDisabled)
                    slotState = DisabledSkillSlot(
                        "不可用",
                        slotState.Cooldown,
                        BattleSkillAvailabilityService.GetSkillEntryDisabledMessage(
                            entry.DisabledReason,
                            entry
                        )
                    );
                slotState = BattleHudAdapter.ApplyBattleResourceSlotState(
                    slotState,
                    entry.BattleResourceAction
                );
                string description =
                    skillDefinition != null ? skillDefinition.Description.StripEdges() : "";
                BattleHudTemporarySkillPreparationSnapshot preparation =
                    BuildTemporarySkillPreparation(context, activeUnit, entry);
                if (preparation != null)
                    description += "\n" + preparation.SummaryText;
                BattleHudSkillTooltipSnapshot tooltip = BuildSkillTooltip(
                    adapter,
                    context,
                    activeUnit,
                    skillDefinition,
                    entry
                );
                CombatSkillResourceCosts slotCosts = tooltip?.Costs
                    ?? GetEffectiveSkillCosts(
                        context,
                        activeUnit,
                        skillDefinition,
                        entry.SkillLevel,
                        entry
                    );
                string compactCostText = BattleHudFormatting.FormatCompactSkillCost(
                    slotCosts,
                    entry.BattleResourceAction
                );
                string remainingUsesText = BuildRemainingUsesText(tooltip);
                BattleHudSkillDisabledCategory disabledCategory = ClassifyDisabledCategory(
                    slotState,
                    entry,
                    tooltip
                );
                skillSlots.Add(
                    new BattleHudSkillSlotSnapshot(
                        index,
                        false,
                        entry.EntryRef.SkillEntryId.ToString(),
                        skillId.ToString(),
                        FormatSkillEntrySourceKind(entry.EntryRef.SourceKind),
                        FormatSkillEntrySourceLabelKey(entry.EntryRef.SourceKind),
                        entry.SkillLevel,
                        entry.EntryRef.SourceKind != BattleSkillEntrySourceKind.KnownSkill,
                        entry.SuppressedSourceKeys,
                        displayName,
                        BuildSkillShortName(displayName),
                        description,
                        iconKey,
                        slotState.FooterText,
                        entry.EntryRef.SkillEntryId == selectedSkillEntryId,
                        slotState.IsDisabled,
                        accentColor,
                        accentColor.Darkened(0.48f),
                        accentColor.Lightened(0.16f),
                        slotState.Cooldown,
                        slotState.DisabledReason,
                        tooltip,
                        compactCostText,
                        remainingUsesText,
                        disabledCategory,
                        skillCategory
                    )
                );
            }
        }

        for (int index = skillSlots.Count; index < SkillGridSize; index++)
            skillSlots.Add(new BattleHudSkillSlotSnapshot(index, true));
        return skillSlots.AsReadOnly();
    }

    internal static BattleHudTemporarySkillSnapshot BuildTemporarySkillTooltip(
        IBattleHudContext context,
        BattleAvailableSkillEntry entry,
        BattleUnitState unit = null
    ) =>
        entry?.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy
            ? new(
                entry.TemporaryOriginLabel,
                entry.TemporaryRemainingUses,
                entry.TemporaryExpiresAtTu,
                unit?.unit_id.ToString() ?? "",
                entry.TemporaryGrantId.ToString(),
                unit != null
                    && context?.CanDiscardTemporarySkill(unit.unit_id, entry.TemporaryGrantId)
                        == true
            )
            : null;

    internal static BattleHudEquipmentSkillUsageSnapshot BuildEquipmentSkillUsage(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        BattleState battle,
        int worldStep,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        if (
            entry?.EntryRef == null
            || entry.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill
            || !EquipmentAbilityUsagePeriodKinds.IsLimited(entry.EquipmentUsagePeriodKind)
            || entry.EquipmentMaxUsesPerPeriod <= 0
        )
            return null;

        int used = -1;
        StringName usageId = EquipmentAbilityUsageRuntime.ResolveGrantedUsageAbilityId(entry);
        if (entry.EquipmentUsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle)
        {
            BattleEquipmentUsageOwnerKey owner = EquipmentAbilityUsageRuntime.ResolveOwner(
                unit,
                entry
            );
            if (battle != null && owner.IsValid && usageId != "")
                used = battle.GetEquipmentPeriodUses(owner, usageId);
        }
        else
        {
            int period = EquipmentAbilityUsageRuntime.ResolvePeriodIndex(
                entry.EquipmentUsagePeriodKind,
                worldStep
            );
            EquipmentInstanceState instance = EquipmentAbilityUsageRuntime.FindEquipmentInstance(
                unit,
                entry.EntryRef.SourceEquipmentInstanceId
            );
            if (period >= 0 && instance != null && usageId != "")
                used = EquipmentAbilityUsageRuntime.GetUsedCount(
                    instance,
                    usageId,
                    entry.EquipmentUsagePeriodKind,
                    period
                );
        }
        int matchingGrants = 0;
        if (bindings != null && entry.EquipmentUsageGroupId != "")
            foreach (EquipmentAbilityBindingDefinition binding in bindings.Values)
                foreach (EquipmentGrantedActionDefinition grant in binding.GrantedActions)
                    if (grant.UsageGroupId == entry.EquipmentUsageGroupId)
                        matchingGrants++;
        return new BattleHudEquipmentSkillUsageSnapshot(
            entry.EquipmentUsagePeriodKind,
            used < 0 ? -1 : Math.Max(entry.EquipmentMaxUsesPerPeriod - used, 0),
            entry.EquipmentMaxUsesPerPeriod,
            matchingGrants > 1
        );
    }

    internal static BattleHudSelectionInfo BuildSkillTargetSelectionInfo(
        IBattleHudContext context,
        BattleState battleState,
        BattleUnitState activeUnit,
        StringName selectedSkillId,
        int selectedCount
    )
    {
        var defaultInfo = new BattleHudSelectionInfo(
            new StringName("single_unit"),
            false,
            1,
            Mathf.Max(selectedCount, 1),
            false,
            false
        );
        if (battleState == null || activeUnit == null || BattleHudFormatting.IsEmpty(selectedSkillId))
            return defaultInfo;
        SkillDefinition skillDefinition = BattleHudFormatting.GetSkillDefinition(
            BattleHudFormatting.GetSkillDefinitions(context),
            selectedSkillId
        );
        if (skillDefinition?.CombatProfile == null)
            return defaultInfo;

        CombatSkillDefinition combatProfile = skillDefinition.CombatProfile;
        int skillLevel = GetUnitSkillLevel(activeUnit, skillDefinition.SkillId);
        StringName selectionMode = combatProfile.TargetSelectionMode;
        if (BattleHudFormatting.IsEmpty(selectionMode))
            selectionMode = "single_unit";
        int minTargetCount = Mathf.Max(combatProfile.MinTargetCount, 1);
        SkillEffectiveCombatDefinition effectiveDefinition = GetEffectiveCombatDefinition(
            context,
            skillDefinition,
            skillLevel
        );
        int maxTargetCount = Mathf.Max(effectiveDefinition.MaxTargetCount, minTargetCount);
        bool isMultiUnit = selectionMode == TargetSelectionMultiUnit;
        bool confirmReady =
            isMultiUnit && selectedCount >= minTargetCount && selectedCount < maxTargetCount;
        bool autoCastReady = isMultiUnit && selectedCount >= maxTargetCount;
        return new BattleHudSelectionInfo(
            selectionMode,
            isMultiUnit,
            minTargetCount,
            maxTargetCount,
            confirmReady,
            autoCastReady
        );
    }

    internal static int GetSwitchableSkillOptionCount(
        IBattleHudContext context,
        BattleUnitState activeUnit,
        StringName selectedSkillId
    )
    {
        if (activeUnit == null || BattleHudFormatting.IsEmpty(selectedSkillId))
            return 0;
        SkillDefinition skillDefinition = BattleHudFormatting.GetSkillDefinition(
            BattleHudFormatting.GetSkillDefinitions(context),
            selectedSkillId
        );
        if (skillDefinition?.CombatProfile == null)
            return 0;
        if (skillDefinition.CombatProfile.Windup != null)
            return BattleWindupRules.GetMaxTier(activeUnit, skillDefinition);
        int skillLevel = GetUnitSkillLevel(activeUnit, skillDefinition.SkillId);
        return GetEffectiveCombatDefinition(context, skillDefinition, skillLevel)
            .UnlockedCastVariants.Count;
    }

    internal static string GetSkillIconKey(SkillDefinition skillDefinition) =>
        skillDefinition?.IconId?.ToString() ?? "";

    private static BattleHudSkillTooltipSnapshot BuildSkillTooltip(
        BattleHudAdapter adapter,
        IBattleHudContext context,
        BattleUnitState unit,
        SkillDefinition definition,
        BattleAvailableSkillEntry entry
    )
    {
        if (definition?.CombatProfile == null)
            return null;
        int level = entry.SkillLevel;
        BattleHudTemporarySkillPreparationSnapshot preparation = BuildTemporarySkillPreparation(
            context,
            unit,
            entry
        );
        SkillEffectiveCombatDefinition effective = GetEffectiveCombatDefinition(
            context,
            definition,
            level
        );
        CombatSkillResourceCosts costs = GetEffectiveSkillCosts(
            context,
            unit,
            definition,
            level,
            entry
        );
        int range = BattleRangeService.GetEffectiveSkillRange(
            unit,
            definition,
            level,
            context?.GetSkillCatalog()
        );
        if (entry.BattleResourceAction is { } resource)
        {
            costs = costs with
            {
                CooldownTu = Math.Max(costs.CooldownTu, resource.Action.CooldownTu),
            };
            if (resource.Action.Kind == EquipmentBattleResourceActionKind.TemporaryHitPoints)
                range = resource.GuardRange;
        }
        int castingTimeTu = effective.CastingTimeTu;
        if (castingTimeTu > 0)
        {
            int reduction =
                context?.GetEquipmentSpellCastingReductionTu(
                    unit,
                    definition,
                    CollectTooltipSpellEffects(effective)
                ) ?? 0;
            castingTimeTu = Math.Max(castingTimeTu - reduction, 1);
            castingTimeTu = Math.Max(1, BattlePracticeAffixRules.ApplyTimelineTempoModifiers(
                unit, definition, castingTimeTu, 0).CastingTu);
        }
        var tooltipContext = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["range"] = range,
            ["ap"] = costs.ApCost,
            ["mp"] = costs.MpCost,
            ["stamina"] = costs.StaminaCost,
            ["aura"] = costs.AuraCost,
            ["cooldown"] = costs.CooldownTu,
            ["con_mod"] = unit?.attribute_snapshot?.GetValue("constitution_modifier") ?? 0,
            ["will_mod"] = unit?.attribute_snapshot?.GetValue("willpower_modifier") ?? 0,
        };
        string levelEffect =
            (preparation == null ? "" : preparation.SummaryText + "\n\n")
            + adapter.BuildBattleResourceTooltip(unit, entry.BattleResourceAction)
            + SkillLevelDescriptionFormatter.BuildLevelDescriptionTyped(
                definition,
                level,
                tooltipContext
            );
        bool needsFallback = string.IsNullOrWhiteSpace(levelEffect);
        string fallbackDescription = needsFallback
            ? definition.Description.StripEdges()
            : "";
        string structuredEffectSummary = needsFallback
            ? BuildStructuredEffectSummary(unit, definition, effective, range)
            : "";
        string castTimingLabel = BuildCastTimingLabel(unit, definition, level, castingTimeTu);
        return new BattleHudSkillTooltipSnapshot(
            costs,
            range,
            castingTimeTu,
            levelEffect,
            effective.MpCostPerTargetSlot > 0 || effective.StaminaCostPerTargetSlot > 0,
            entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy
                ? null
                : BuildSkillMastery(context, unit, definition),
            BuildEquipmentSkillUsage(
                unit,
                entry,
                context?.GetBattleState(),
                context?.GetBattleWorldStep() ?? -1,
                context?.GetEquipmentAbilityBindings()
            ),
            BuildTemporarySkillTooltip(context, entry, unit),
            preparation,
            fallbackDescription,
            structuredEffectSummary,
            castTimingLabel
        );
    }

    private static string BuildCastTimingLabel(
        BattleUnitState unit,
        SkillDefinition definition,
        int skillLevel,
        int castingTimeTu
    )
    {
        CombatWindupDefinition windup = definition?.CombatProfile?.Windup;
        if (windup != null)
        {
            int maxTier = ResolveWindupMaxTier(unit, windup, skillLevel);
            if (unit != null)
            {
                int strengthModifier =
                    unit.attribute_snapshot?.GetValue("strength_modifier") ?? 0;
                int tuPerTier = BattleWindupRules.GetTuPerTier(strengthModifier);
                int maxTu = maxTier * tuPerTier;
                return maxTier <= 1
                    ? $"蓄力 1 档（{tuPerTier} TU）"
                    : $"蓄力 1–{maxTier} 档（{tuPerTier}–{maxTu} TU）";
            }
            return maxTier <= 1 ? "蓄力 1 档" : $"蓄力 1–{maxTier} 档";
        }
        if (castingTimeTu > 0)
            return $"读条 {castingTimeTu} TU";
        return "即时施放";
    }

    private static int ResolveWindupMaxTier(
        BattleUnitState unit,
        CombatWindupDefinition windup,
        int skillLevel
    )
    {
        int skillCap = windup.GetSkillTierCap(skillLevel);
        int naturalCap = unit != null ? BattleWindupRules.GetNaturalMaxTier(unit) : skillCap;
        int maxTier = skillCap > 0 && naturalCap > 0
            ? Math.Min(naturalCap, skillCap)
            : Math.Max(naturalCap, skillCap);
        return Math.Max(maxTier, 1);
    }

    private static string BuildStructuredEffectSummary(
        BattleUnitState unit,
        SkillDefinition definition,
        SkillEffectiveCombatDefinition effective,
        int range
    )
    {
        CombatSkillDefinition profile = definition?.CombatProfile;
        if (profile == null)
            return "";
        var lines = new List<string>();

        string targetLine = BuildTargetAndRangeSummary(profile, effective, range);
        if (!string.IsNullOrEmpty(targetLine))
            lines.Add(targetLine);

        if (effective.AttackRollBonus != 0)
        {
            string sign = effective.AttackRollBonus > 0 ? "+" : "";
            lines.Add($"命中修正：攻击检定 {sign}{effective.AttackRollBonus}");
        }

        if (profile.Windup is CombatWindupDefinition windup)
        {
            int maxTier = ResolveWindupMaxTier(unit, windup, effective.SkillLevel);
            int baseMult = windup.GetBaseWeaponDiceMultiplier(effective.SkillLevel);
            var windupParts = new List<string> { $"基础 {baseMult}W" };
            if (windup.WeaponDicePerTier > 0)
                windupParts.Add($"每档 +{windup.WeaponDicePerTier}W");
            if (windup.StaminaCostPerTier > 0)
                windupParts.Add($"每档 +{windup.StaminaCostPerTier} 体力");
            if (unit != null)
            {
                int strengthMod = unit.attribute_snapshot?.GetValue("strength_modifier") ?? 0;
                windupParts.Add($"每档 +{BattleWindupRules.GetTuPerTier(strengthMod)} TU");
            }
            string tierRange = maxTier <= 1 ? "1 档" : $"1–{maxTier} 档";
            lines.Add($"蓄力：{tierRange}（{string.Join("，", windupParts)}）");
        }

        var unlockedEffects = CollectUnlockedSummaryEffects(profile, effective);
        var seenEffectLines = new HashSet<string>(StringComparer.Ordinal);
        foreach (CombatEffectDefinition effect in unlockedEffects)
        {
            string line = FormatStructuredEffectLine(effect, effective.SkillLevel);
            if (!string.IsNullOrEmpty(line) && seenEffectLines.Add(line))
                lines.Add(line);
        }

        string requirementLine = BuildEquipmentRequirementSummary(profile);
        if (!string.IsNullOrEmpty(requirementLine))
            lines.Add(requirementLine);

        return string.Join("\n", lines);
    }

    private static string BuildTargetAndRangeSummary(
        CombatSkillDefinition profile,
        SkillEffectiveCombatDefinition effective,
        int range
    )
    {
        var parts = new List<string>();
        string areaLabel = BattleHudFormatting.FormatAreaPattern(
            effective.AreaPattern,
            effective.AreaValue
        );
        string filterLabel = BattleHudFormatting.FormatTargetFilter(profile.TargetFilterKind);
        if (profile.TargetModeKind == BattleTargetMode.Ground)
        {
            parts.Add(string.IsNullOrEmpty(areaLabel) ? "目标：地面" : $"目标：地面（{areaLabel}）");
        }
        else if (profile.TargetSelectionModeKind == BattleTargetSelectionMode.MultiUnit)
        {
            int maxTargets = Math.Max(effective.MaxTargetCount, Math.Max(profile.MinTargetCount, 1));
            string teamText = string.IsNullOrEmpty(filterLabel) ? "单位" : filterLabel;
            parts.Add($"目标：{teamText}（至多 {maxTargets} 名）");
        }
        else if (
            profile.TargetSelectionModeKind == BattleTargetSelectionMode.Self
            || profile.TargetFilterKind == BattleTargetFilter.Self
        )
        {
            parts.Add(
                string.IsNullOrEmpty(areaLabel) || areaLabel == "单体" || areaLabel == "自身"
                    ? "目标：自身"
                    : $"目标：自身周围（{areaLabel}）"
            );
        }
        else
        {
            string teamText = string.IsNullOrEmpty(filterLabel) ? "单位" : filterLabel;
            string scopeText = string.IsNullOrEmpty(areaLabel) ? "单体" : areaLabel;
            parts.Add($"目标：{teamText}{scopeText}");
        }

        parts.Add(range <= 0 ? "射程：自身/近身" : $"射程：{range} 格");
        if (profile.RequiresLos)
            parts.Add("需视线");
        return string.Join(" · ", parts);
    }

    private static List<CombatEffectDefinition> CollectUnlockedSummaryEffects(
        CombatSkillDefinition profile,
        SkillEffectiveCombatDefinition effective
    )
    {
        var effects = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effect in
            profile.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect != null && effect.IsUnlockedAtSkillLevel(effective.SkillLevel))
                effects.Add(effect);
        }
        if (effects.Count == 0 && effective.UnlockedCastVariants.Count > 0)
        {
            foreach (
                CombatEffectDefinition effect in
                effective.UnlockedCastVariants[0]?.EffectDefinitions
                    ?? Array.Empty<CombatEffectDefinition>()
            )
            {
                if (effect != null && effect.IsUnlockedAtSkillLevel(effective.SkillLevel))
                    effects.Add(effect);
            }
        }
        return effects;
    }

    private static string FormatStructuredEffectLine(CombatEffectDefinition effect, int skillLevel)
    {
        if (effect == null)
            return "";
        switch (effect.EffectKind)
        {
            case BattleEffectKind.Damage:
            case BattleEffectKind.ChainDamage:
                return FormatDamageEffectSummary(effect);
            case BattleEffectKind.Status:
            case BattleEffectKind.ApplyStatus:
                return FormatStatusEffectSummary(effect);
            case BattleEffectKind.Heal:
            case BattleEffectKind.HealFatal:
                return FormatHealEffectSummary(effect, skillLevel);
            case BattleEffectKind.Shield:
                return FormatShieldEffectSummary(effect);
            case BattleEffectKind.StaminaRestore:
                return FormatStaminaRestoreSummary(effect);
            case BattleEffectKind.ForcedMove:
                return FormatForcedMoveSummary(effect);
            case BattleEffectKind.CleanseHarmful:
                return "净化：移除目标减益状态";
            case BattleEffectKind.DispelMagic:
                return "驱散：移除目标魔法状态";
            case BattleEffectKind.EraseStatus:
                return "解除：清除指定状态";
            case BattleEffectKind.FixedRepeatAttack:
                return effect.FixedAttackCount > 1
                    ? $"连击：连续攻击 {effect.FixedAttackCount} 次"
                    : "连击：追加武器攻击";
            case BattleEffectKind.RepeatAttackUntilFail:
                return "连击：命中后可连续追击直至失手";
            case BattleEffectKind.Execute:
            case BattleEffectKind.GradedSaveExecute:
                return FormatExecuteEffectSummary(effect);
            case BattleEffectKind.Terrain:
            case BattleEffectKind.TerrainEffect:
            case BattleEffectKind.TerrainReplace:
            case BattleEffectKind.TerrainReplaceTo:
                return effect.DurationTu > 0
                    ? $"地形：改变地形或生成持续场（{effect.DurationTu} TU）"
                    : "地形：改变目标地格地形";
            case BattleEffectKind.Height:
            case BattleEffectKind.HeightDelta:
                return effect.HeightDelta != 0
                    ? $"地形：地格高度 {(effect.HeightDelta > 0 ? "+" : "")}{effect.HeightDelta}"
                    : "";
            default:
                return "";
        }
    }

    private static string FormatDamageEffectSummary(CombatEffectDefinition effect)
    {
        var diceParts = new List<string>();
        if (effect.AddWeaponDice)
        {
            int mult = Math.Max(effect.WeaponDiceMultiplier, 1);
            diceParts.Add(mult > 1 ? $"{mult}W 武器骰" : "武器骰");
        }
        string skillDice = FormatDiceExpression(effect.DiceCount, effect.DiceSides, effect.DiceBonus);
        if (!string.IsNullOrEmpty(skillDice))
            diceParts.Add(skillDice);
        else if (effect.Power > 0 && !effect.AddWeaponDice)
            diceParts.Add($"{effect.Power}");

        string tagLabel = effect.UseWeaponPhysicalDamageTag
            ? "武器物理"
            : BattleHudFormatting.FormatDamageTag(effect.DamageTag);
        if (string.IsNullOrEmpty(tagLabel) && effect.DamageTags.Count > 0)
            tagLabel = BattleHudFormatting.FormatDamageTag(effect.DamageTags[0]);

        string amountText = diceParts.Count > 0 ? string.Join(" + ", diceParts) : "基础";
        string text = $"伤害：{amountText} {tagLabel}伤害".Replace("  ", " ");
        if (effect.DamageRatioPercent > 0 && effect.DamageRatioPercent != 100)
            text += $"（{effect.DamageRatioPercent}%倍率）";

        if (effect.ExtraDamageSegments != null && effect.ExtraDamageSegments.Count > 0)
        {
            var extraParts = new List<string>();
            foreach (CombatDamageSegmentDefinition segment in effect.ExtraDamageSegments)
            {
                if (segment == null)
                    continue;
                string segDice = FormatDiceExpression(
                    segment.DiceCount,
                    segment.DiceSides,
                    segment.DiceBonus
                );
                if (string.IsNullOrEmpty(segDice) && segment.Power > 0)
                    segDice = segment.Power.ToString();
                string segTag = BattleHudFormatting.FormatDamageTag(segment.DamageTag);
                if (!string.IsNullOrEmpty(segDice))
                    extraParts.Add($"{segDice}{segTag}");
            }
            if (extraParts.Count > 0)
                text += $" + {string.Join(" + ", extraParts)}";
        }

        string saveText = FormatSaveSummary(effect, includePartialNote: true);
        if (!string.IsNullOrEmpty(saveText))
            text += $"（{saveText}）";
        return text;
    }

    private static string FormatStatusEffectSummary(CombatEffectDefinition effect)
    {
        StringName statusId = !BattleHudFormatting.IsEmpty(effect.StatusId)
            ? effect.StatusId
            : effect.SaveFailureStatusId;
        string statusName = BattleHudFormatting.FormatStatusDisplayName(
            statusId,
            effect.DisplayName
        );
        if (string.IsNullOrEmpty(statusName))
            return "";
        string durationText = effect.DurationTu > 0 ? $" {effect.DurationTu} TU" : "";
        string saveText = FormatSaveSummary(effect, includePartialNote: false);
        string suffix = string.IsNullOrEmpty(saveText) ? "" : $"（{saveText}）";
        return $"状态：附加「{statusName}」{durationText}{suffix}";
    }

    private static string FormatHealEffectSummary(CombatEffectDefinition effect, int skillLevel)
    {
        string dice = FormatDiceExpression(effect.DiceCount, effect.DiceSides, effect.DiceBonus);
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(dice))
            parts.Add(dice);
        else if (effect.BaseHeal > 0)
            parts.Add($"{effect.BaseHeal + Math.Max(skillLevel, 0) * Math.Max(effect.HealPerLevel, 0)} 点");
        if (effect.HealMissingHpPercent > 0)
            parts.Add($"已损生命 {effect.HealMissingHpPercent}%");
        if (effect.HealMaxHpPercent > 0)
            parts.Add($"最大生命 {effect.HealMaxHpPercent}%");
        if (effect.HealToHpPercentFloor > 0)
            parts.Add($"回复至至少 {effect.HealToHpPercentFloor}% 生命");
        if (effect.EffectKind == BattleEffectKind.HealFatal)
            parts.Add("可复苏倒地目标");
        return parts.Count > 0 ? $"治疗：{string.Join("，", parts)}" : "治疗：恢复目标生命";
    }

    private static string FormatShieldEffectSummary(CombatEffectDefinition effect)
    {
        string dice = FormatDiceExpression(effect.DiceCount, effect.DiceSides, effect.DiceBonus);
        string valueText = !string.IsNullOrEmpty(dice)
            ? dice
            : effect.Power > 0
                ? $"{effect.Power} 点"
                : "防护";
        string duration = effect.DurationTu > 0 ? $"（{effect.DurationTu} TU）" : "";
        return $"护盾：获得 {valueText} 护盾{duration}";
    }

    private static string FormatStaminaRestoreSummary(CombatEffectDefinition effect)
    {
        string dice = FormatDiceExpression(effect.DiceCount, effect.DiceSides, effect.DiceBonus);
        string valueText = !string.IsNullOrEmpty(dice)
            ? dice
            : effect.Power > 0
                ? $"{effect.Power} 点"
                : "一定量";
        return $"恢复：回复 {valueText} 体力";
    }

    private static string FormatForcedMoveSummary(CombatEffectDefinition effect)
    {
        string modeLabel = BattleHudFormatting.FormatForcedMoveMode(effect.ForcedMoveModeKind);
        string distanceText = effect.ForcedMoveDistance > 0 ? $" {effect.ForcedMoveDistance} 格" : "";
        string saveText = FormatSaveSummary(effect, includePartialNote: false);
        string suffix = string.IsNullOrEmpty(saveText) ? "" : $"（{saveText}）";
        return $"位移：{modeLabel}{distanceText}{suffix}";
    }

    private static string FormatExecuteEffectSummary(CombatEffectDefinition effect)
    {
        string saveText = FormatSaveSummary(effect, includePartialNote: false);
        return string.IsNullOrEmpty(saveText) ? "斩杀：触发即死判定" : $"斩杀：{saveText}";
    }

    private static string FormatSaveSummary(CombatEffectDefinition effect, bool includePartialNote)
    {
        string ability = BattleHudFormatting.FormatSaveAbility(effect.SaveAbility);
        string tag = BattleHudFormatting.FormatSaveTag(effect.SaveTag);
        if (string.IsNullOrEmpty(ability) && string.IsNullOrEmpty(tag))
            return "";
        string dcText = effect.SaveDcModeKind == BattleSaveDcMode.CasterSpell
            ? "施法 DC"
            : effect.SaveDc > 0
                ? $"DC{effect.SaveDc}"
                : "";
        string head = !string.IsNullOrEmpty(ability) ? $"{ability}豁免" : "豁免";
        if (!string.IsNullOrEmpty(dcText))
            head += $" {dcText}";
        if (!string.IsNullOrEmpty(tag) && tag != ability)
            head += $"·{tag}";
        if (includePartialNote && effect.SavePartialOnSuccess)
            head += "，成功减半";
        return head;
    }

    private static string FormatDiceExpression(int diceCount, int diceSides, int diceBonus)
    {
        if (diceCount <= 0 || diceSides <= 0)
            return "";
        string text = $"{diceCount}D{diceSides}";
        if (diceBonus > 0)
            text += $"+{diceBonus}";
        else if (diceBonus < 0)
            text += diceBonus.ToString();
        return text;
    }

    private static string BuildEquipmentRequirementSummary(CombatSkillDefinition profile)
    {
        var reqs = new List<string>();
        if (profile.RequiresHeavyWeapon)
            reqs.Add("需重型武器");
        if (profile.RequiresEquippedShield)
            reqs.Add("需装备盾牌");
        if (profile.RequiredWeaponFamilies != null && profile.RequiredWeaponFamilies.Count > 0)
        {
            var families = new List<string>();
            foreach (StringName family in profile.RequiredWeaponFamilies)
            {
                string label = BattleHudFormatting.FormatWeaponFamily(family);
                if (!string.IsNullOrEmpty(label))
                    families.Add(label);
            }
            if (families.Count > 0)
                reqs.Add($"限定武器：{string.Join("/", families)}");
        }
        return reqs.Count > 0 ? $"条件：{string.Join(" · ", reqs)}" : "";
    }

    private static string BuildRemainingUsesText(BattleHudSkillTooltipSnapshot tooltip)
    {
        if (tooltip == null)
            return "";
        if (tooltip.TemporarySkill != null)
            return $"剩{Math.Max(tooltip.TemporarySkill.RemainingUses, 0)}次";
        if (
            tooltip.TemporaryPreparation != null
            && tooltip.TemporaryPreparation.MaximumPages > 0
            && tooltip.TemporaryPreparation.RemainingPages >= 0
        )
            return $"{tooltip.TemporaryPreparation.RemainingPages}/{tooltip.TemporaryPreparation.MaximumPages}页";
        if (tooltip.Usage != null && tooltip.Usage.Maximum > 0 && tooltip.Usage.Remaining >= 0)
            return $"{tooltip.Usage.Remaining}/{tooltip.Usage.Maximum}次";
        return "";
    }

    private static BattleHudSkillDisabledCategory ClassifyDisabledCategory(
        BattleHudSkillSlotState slotState,
        BattleAvailableSkillEntry entry,
        BattleHudSkillTooltipSnapshot tooltip
    )
    {
        if (!slotState.IsDisabled)
            return BattleHudSkillDisabledCategory.None;
        string reason = slotState.DisabledReason ?? "";
        StringName entryReason = entry?.DisabledReason ?? new StringName("");

        if (
            slotState.Cooldown > 0
            || entryReason == new StringName("equipment_skill_cooldown_active")
            || entryReason == new StringName("equipment_resource_cooldown")
            || reason.Contains("冷却", StringComparison.Ordinal)
        )
            return BattleHudSkillDisabledCategory.Cooldown;

        if (IsExplicitUsesExhaustedReason(entryReason, reason))
            return BattleHudSkillDisabledCategory.UsesExhausted;

        if (IsInsufficientResourceReason(entryReason, reason))
            return BattleHudSkillDisabledCategory.InsufficientResource;

        if (
            (tooltip?.TemporarySkill != null && tooltip.TemporarySkill.RemainingUses <= 0)
            || (tooltip?.Usage != null && tooltip.Usage.Maximum > 0 && tooltip.Usage.Remaining == 0)
        )
            return BattleHudSkillDisabledCategory.UsesExhausted;

        return BattleHudSkillDisabledCategory.ConditionNotMet;
    }

    private static bool IsExplicitUsesExhaustedReason(
        StringName entryReason,
        string reason
    )
    {
        string code = entryReason?.ToString() ?? "";
        if (
            code == "equipment_skill_usage_exhausted"
            || code == "equipment_skill_turn_use_exhausted"
            || code == "temporary_skill_allowance_exhausted"
            || code == "temporary_skill_expired"
        )
            return true;
        return reason.Contains("次数已用尽", StringComparison.Ordinal)
            || reason.Contains("已用尽", StringComparison.Ordinal)
            || reason.Contains("已用完", StringComparison.Ordinal)
            || reason.Contains("已经用完", StringComparison.Ordinal)
            || reason.Contains("本回合无法再次使用", StringComparison.Ordinal)
            || reason.Contains("已经到期", StringComparison.Ordinal);
    }

    private static bool IsInsufficientResourceReason(StringName entryReason, string reason)
    {
        if (entryReason == new StringName("equipment_resource_insufficient"))
            return true;
        return reason.Contains("AP不足", StringComparison.Ordinal)
            || reason.Contains("AP 不足", StringComparison.Ordinal)
            || reason.Contains("MP不足", StringComparison.Ordinal)
            || reason.Contains("MP 不足", StringComparison.Ordinal)
            || reason.Contains("法力不足", StringComparison.Ordinal)
            || reason.Contains("魔力不足", StringComparison.Ordinal)
            || reason.Contains("体力不足", StringComparison.Ordinal)
            || reason.Contains("斗气不足", StringComparison.Ordinal)
            || reason.Contains("压力不足", StringComparison.Ordinal)
            || reason.Contains("生命不足", StringComparison.Ordinal)
            || reason.Contains("资源不足", StringComparison.Ordinal);
    }

    private static BattleHudTemporarySkillPreparationSnapshot BuildTemporarySkillPreparation(
        IBattleHudContext context,
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    )
    {
        var bindings = context?.GetEquipmentAbilityBindings();
        if (
            unit == null
            || entry?.EntryRef.SourceKind != BattleSkillEntrySourceKind.EquipmentSkill
            || bindings == null
            || !bindings.TryGetValue(entry.EquipmentBindingId, out var binding)
            || !BattleTemporarySkillRules.TryGetPreparation(
                binding,
                entry.EquipmentGrantedActionId,
                out _,
                out var action
            )
        )
            return null;
        bool upgraded =
            entry.EquipmentUsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
            && action.UpgradeRequiredTraitId != "";
        int level = upgraded ? action.UpgradedLevel : action.Level;
        bool observed = true;
        if (action.Kind == EquipmentTemporarySkillActionKind.Copy)
        {
            var observation = unit.TemporarySkills.FindObservation(action.SkillId);
            observed = observation != null;
            if (observed)
                level = Math.Min(level, observation.Level);
        }
        int recovery = 0;
        foreach (var resource in binding.GetProfiles<EquipmentGrantedResourceRecoveryDefinition>())
            if (resource.GrantedActionId == action.GrantedActionId)
                recovery += resource.MpAmount;
        SkillDefinition target = BattleHudFormatting.GetSkillDefinition(
            BattleHudFormatting.GetSkillDefinitions(context),
            action.SkillId
        );
        return new(
            action.Kind,
            target?.DisplayName ?? action.SkillId.ToString(),
            level,
            observed,
            1,
            action.DurationTu,
            recovery,
            entry.EquipmentUsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
                ? "满套：本战"
                : "戒指：今日",
            BuildEquipmentSkillUsage(
                unit,
                entry,
                context?.GetBattleState(),
                context?.GetBattleWorldStep() ?? -1,
                bindings
            )?.Remaining ?? -1,
            entry.EquipmentMaxUsesPerPeriod
        );
    }

    private static IReadOnlyList<CombatEffectDefinition> CollectTooltipSpellEffects(
        SkillEffectiveCombatDefinition effective
    )
    {
        var result = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effect
            in effective?.CombatProfile?.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect?.IsUnlockedAtSkillLevel(effective.SkillLevel) == true)
                result.Add(effect);
        }
        foreach (
            CombatCastVariantDefinition variant
            in effective?.UnlockedCastVariants ?? Array.Empty<CombatCastVariantDefinition>()
        )
        {
            foreach (
                CombatEffectDefinition effect
                in variant?.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>()
            )
            {
                if (effect?.IsUnlockedAtSkillLevel(effective.SkillLevel) == true)
                    result.Add(effect);
            }
        }
        return result;
    }

    private static BattleHudSkillMasterySnapshot BuildSkillMastery(
        IBattleHudContext context,
        BattleUnitState unit,
        SkillDefinition definition
    )
    {
        UnitProgress progression = BattleHudFormatting.GetPartyMemberState(
            context,
            unit?.source_member_id
        )?.progression;
        UnitSkillProgress progress = progression?.GetSkillProgress(definition.SkillId);
        if (progress?.is_learned != true)
            return null;
        int maxLevel = SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(
            definition,
            progress,
            progression
        );
        int required = progress.skill_level >= maxLevel
            ? 0
            : definition.GetMasteryRequiredForLevel(progress.skill_level);
        return new BattleHudSkillMasterySnapshot(
            progress.current_mastery,
            required,
            progress.skill_level,
            maxLevel
        );
    }

    private static BattleSkillAvailabilityView BuildSkillAvailabilityView(
        IBattleHudContext context,
        BattleUnitState activeUnit
    )
    {
        BattleSkillAvailabilityService service = new(
            context?.GetSkillCatalog(),
            BattleHudFormatting.GetSkillDefinitions(context),
            context?.GetEquipmentAbilityBindings(),
            BattleHudFormatting.GetItemDefinitions(context)
        );
        return service.BuildView(
            new BattleSkillAvailabilityQuery
            {
                User = activeUnit,
                Consumer = BattleSkillAvailabilityConsumer.Hud,
                IncludeEquipmentSkills = true,
                WorldStep = context?.GetBattleWorldStep() ?? -1,
                BattleState = context?.GetBattleState(),
            }
        );
    }

    private static BattleHudSkillSlotState BuildSkillSlotState(
        IBattleHudContext context,
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        StringName skillId,
        int skillLevel,
        BattleAvailableSkillEntry entry = null
    )
    {
        CombatSkillResourceCosts costs = GetEffectiveSkillCosts(
            context,
            activeUnit,
            skillDefinition,
            skillLevel,
            entry
        );
        int apCost = costs.ApCost;
        int mpCost = costs.MpCost;
        int staminaCost = costs.StaminaCost;
        int auraCost = costs.AuraCost;
        int cooldown = BattlePracticeAffixRules.IsAuraActivationSkill(skillDefinition)
            ? BattlePracticeAffixRules.GetAuraActivationCooldown(activeUnit, context?.GetBattleState()?.timeline?.current_tu ?? 0)
            : activeUnit?.GetCooldownTyped(skillId, 0) ?? 0;

        // Skill slots only ever hold active combat skills — BattleUnitFactory
        // builds known_active_skill_ids with a SkillTypeKind.Active &&
        // CanUseInCombat() filter, so passives/weapon trainings never reach here
        // and every slot has a combat profile. Battle runtime is the
        // single source of truth for cast-gating
        // (cooldown, AP/MP/ST/AU, weapon family/type, required shield/melee
        // weapon, status locks), so mirror its verdict instead of re-deriving
        // any of it. Target validity is excluded — it can only be known once the
        // player picks a target.
        if (activeUnit != null && skillDefinition != null && context != null)
        {
            using var observationGrid = new BattleGridService();
            string castBlockReason = BattleEquipmentStealthRules.GetBlockReason(
                context.GetBattleState(),
                observationGrid,
                activeUnit,
                skillId
            );
            if (string.IsNullOrEmpty(castBlockReason))
                castBlockReason = entry == null
                    ? context.GetBattleSkillCastBlockMessage(activeUnit, skillId)
                    : context.GetBattleSkillEntryCastBlockMessage(activeUnit, entry);
            if (!string.IsNullOrEmpty(castBlockReason))
                return DisabledSkillSlot(
                    cooldown > 0 ? $"CD {cooldown}" : "不可用",
                    cooldown,
                    castBlockReason
                );
        }

        return EnabledSkillSlot(apCost, mpCost, staminaCost, auraCost, cooldown);
    }

    private static BattleHudSkillSlotState EnabledSkillSlot(
        int apCost,
        int mpCost,
        int staminaCost,
        int auraCost,
        int cooldown
    ) => new(BuildSkillFooter(apCost, mpCost, staminaCost, auraCost, cooldown), false, cooldown, "");

    private static BattleHudSkillSlotState DisabledSkillSlot(
        string footerText,
        int cooldown,
        string reason
    ) => new(footerText, true, cooldown, reason);

    private static string BuildSkillFooter(
        int apCost,
        int mpCost,
        int staminaCost,
        int auraCost,
        int cooldown
    )
    {
        if (cooldown > 0)
            return $"CD {cooldown}";
        List<string> parts = BattleHudFormatting.FormatSkillCostParts(
            new CombatSkillResourceCosts(apCost, mpCost, staminaCost, auraCost, 0)
        );
        return parts.Count > 0 ? string.Join(" ", parts) : "READY";
    }

    private static CombatSkillResourceCosts GetEffectiveSkillCosts(
        IBattleHudContext context,
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        int skillLevel,
        BattleAvailableSkillEntry entry = null
    )
    {
        if (skillDefinition?.CombatProfile == null)
            return CombatSkillResourceCosts.Zero;
        if (BattlePracticeAffixRules.IsAuraActivationSkill(skillDefinition))
            return BattlePracticeAffixRules.ResolveAuraActivationCosts(activeUnit);
        CombatSkillResourceCosts costs = GetEffectiveCombatDefinition(
            context,
            skillDefinition,
            skillLevel
        ).GetResourceCostsForTargetSlots(1);
        costs = costs with
        {
            ApCost = BattleEquipmentStealthRules.ApCost(
                activeUnit,
                skillDefinition.SkillId,
                costs.ApCost
            ),
        };
        costs = costs with
        {
            ApCost = BattleEquipmentRetargetRules.ApCost(
                context?.GetBattleState(),
                activeUnit,
                skillDefinition.SkillId,
                costs.ApCost
            ),
        };
        BattleEquipmentSpellCast cast = context?.CaptureHudEquipmentSpellCast(
            activeUnit,
            skillDefinition,
            CollectTooltipSpellEffects(
                GetEffectiveCombatDefinition(context, skillDefinition, skillLevel)
            ),
            entry
        );
        if (cast != null)
            costs = costs with { MpCost = cast.MpCost(costs.MpCost) };
        CombatDirectionalPiercingDefinition piercing =
            skillDefinition.CombatProfile.DirectionalPiercing;
        if (activeUnit != null && piercing != null)
            costs = costs with
            {
                StaminaCost = BattleDirectionalPiercingRules.CalculateStaminaCost(
                    piercing,
                    BattleRangeService.GetEffectiveSkillRange(
                        activeUnit,
                        skillDefinition,
                        context?.GetSkillCatalog()
                    ),
                    activeUnit.attribute_snapshot?.GetValue(new StringName("strength_modifier"))
                        ?? 0
                ),
            };
        if (entry == null || entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.KnownSkill)
            costs = BattleProfessionSkillRules.ApplyStartupDiscount(activeUnit, skillDefinition, costs);
        return BattlePracticeAffixRules.ApplyPracticeCostModifiers(activeUnit, skillDefinition, costs);
    }

    private static SkillEffectiveCombatDefinition GetEffectiveCombatDefinition(
        IBattleHudContext context,
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        if (skillDefinition?.CombatProfile == null)
            return SkillEffectiveCombatDefinition.BuildMissing(skillLevel);
        ISkillCatalog skillCatalog = context?.GetSkillCatalog();
        if (skillCatalog != null && !BattleHudFormatting.IsEmpty(skillDefinition.SkillId))
            return skillCatalog.GetEffectiveCombatDefinition(skillDefinition.SkillId, skillLevel);
        return SkillEffectiveCombatDefinition.BuildUncached(skillDefinition, skillLevel);
    }

    private static int GetUnitSkillLevel(BattleUnitState activeUnit, StringName skillId)
    {
        if (activeUnit == null || BattleHudFormatting.IsEmpty(skillId))
            return 0;
        if (activeUnit.HasKnownSkillLevelTyped(skillId))
            return activeUnit.GetKnownSkillLevelTyped(skillId);
        return activeUnit.KnowsActiveSkill(skillId) ? 1 : 0;
    }

    private static string FormatSkillEntrySourceKind(BattleSkillEntrySourceKind sourceKind) =>
        sourceKind switch
        {
            BattleSkillEntrySourceKind.KnownSkill => "known_skill",
            BattleSkillEntrySourceKind.EquipmentSkill => "equipment_skill",
            BattleSkillEntrySourceKind.ScopedAutoCast => "scoped_auto_cast",
            BattleSkillEntrySourceKind.TemporaryStudy => "temporary_study",
            _ => "",
        };

    private static string FormatSkillEntrySourceLabelKey(BattleSkillEntrySourceKind sourceKind) =>
        sourceKind switch
        {
            BattleSkillEntrySourceKind.KnownSkill => "skill_source.known",
            BattleSkillEntrySourceKind.EquipmentSkill => "skill_source.equipment",
            BattleSkillEntrySourceKind.ScopedAutoCast => "skill_source.scoped_auto_cast",
            BattleSkillEntrySourceKind.TemporaryStudy => "skill_source.temporary_study",
            _ => "",
        };

    internal static BattleHudSkillCategory ClassifySkillCategory(
        BattleAvailableSkillEntry entry,
        SkillDefinition skillDefinition
    )
    {
        if (entry == null)
            return BattleHudSkillCategory.Profession;

        BattleSkillEntrySourceKind sourceKind = entry.EntryRef.SourceKind;
        if (
            sourceKind == BattleSkillEntrySourceKind.TemporaryStudy
            || sourceKind == BattleSkillEntrySourceKind.ScopedAutoCast
        )
            return BattleHudSkillCategory.Temporary;

        if (sourceKind == BattleSkillEntrySourceKind.EquipmentSkill)
            return BattleHudSkillCategory.Equipment;

        if (skillDefinition == null)
            return BattleHudSkillCategory.Profession;

        if (skillDefinition.HasTag(TagBasic))
            return BattleHudSkillCategory.Weapon;

        bool hasLearnedOrIdentitySource =
            skillDefinition.LearnSourceKind is SkillLearnSourceKind.Book
                or SkillLearnSourceKind.Profession
                or SkillLearnSourceKind.Player
                or SkillLearnSourceKind.Race
                or SkillLearnSourceKind.Subrace
                or SkillLearnSourceKind.Ascension
                or SkillLearnSourceKind.Bloodline;

        if (!hasLearnedOrIdentitySource)
        {
            if (skillDefinition.HasTag(TagWeapon))
                return BattleHudSkillCategory.Weapon;

            CombatSkillDefinition profile = skillDefinition.CombatProfile;
            if (profile != null && (HasWeaponRequirement(profile) || UsesWeaponAttackProfile(profile)))
                return BattleHudSkillCategory.Weapon;

            if (skillDefinition.HasTag(TagEquipment))
                return BattleHudSkillCategory.Equipment;
        }

        return BattleHudSkillCategory.Profession;
    }

    private static bool HasWeaponRequirement(CombatSkillDefinition profile)
    {
        if (profile == null)
            return false;
        return profile.RequiresHeavyWeapon
            || profile.RequiresEquippedShield
            || (profile.RequiredWeaponFamilies != null && profile.RequiredWeaponFamilies.Count > 0)
            || (profile.RequiredWeaponTypeIds != null && profile.RequiredWeaponTypeIds.Count > 0);
    }

    private static bool UsesWeaponAttackProfile(CombatSkillDefinition profile)
    {
        if (profile == null)
            return false;
        if (profile.ProjectileKind == ProjectileCurrentWeapon)
            return true;
        foreach (
            CombatEffectDefinition effect in
            profile.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect != null && (effect.AddWeaponDice || effect.UseWeaponPhysicalDamageTag))
                return true;
        }
        return false;
    }

    internal static Color BuildSemanticSkillAccentColor(
        BattleHudSkillCategory category,
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        if (category == BattleHudSkillCategory.Temporary)
            return AccentTemporaryGold;
        if (category == BattleHudSkillCategory.Equipment)
            return AccentEquipmentGold;

        CombatSkillDefinition profile = skillDefinition?.CombatProfile;
        if (profile != null)
        {
            bool hasDamage = false;
            bool hasHealOrShield = false;
            bool hasMobility = false;
            bool hasControlOrTerrain = false;
            bool hasStatus = false;

            IEnumerable<CombatEffectDefinition> effects = CollectAccentEffects(profile, skillLevel);
            foreach (CombatEffectDefinition effect in effects)
            {
                if (effect == null)
                    continue;
                switch (effect.EffectKind)
                {
                    case BattleEffectKind.Damage:
                    case BattleEffectKind.ChainDamage:
                    case BattleEffectKind.Execute:
                    case BattleEffectKind.GradedSaveExecute:
                    case BattleEffectKind.FixedRepeatAttack:
                    case BattleEffectKind.RepeatAttackUntilFail:
                    case BattleEffectKind.PathStepAoe:
                    case BattleEffectKind.EquipmentDurabilityDamage:
                        hasDamage = true;
                        break;
                    case BattleEffectKind.Heal:
                    case BattleEffectKind.HealFatal:
                    case BattleEffectKind.Shield:
                    case BattleEffectKind.LayeredBarrier:
                    case BattleEffectKind.StaminaRestore:
                    case BattleEffectKind.CleanseHarmful:
                        hasHealOrShield = true;
                        break;
                    case BattleEffectKind.Charge:
                    case BattleEffectKind.SourceRetreat:
                    case BattleEffectKind.VaultBehindTarget:
                    case BattleEffectKind.PositionSwap:
                        hasMobility = true;
                        break;
                    case BattleEffectKind.ForcedMove:
                        if (IsSelfMobilityForcedMove(effect.ForcedMoveModeKind, profile.TargetFilterKind))
                            hasMobility = true;
                        else
                            hasControlOrTerrain = true;
                        break;
                    case BattleEffectKind.Status:
                    case BattleEffectKind.ApplyStatus:
                        hasStatus = true;
                        break;
                    case BattleEffectKind.EraseStatus:
                    case BattleEffectKind.DispelMagic:
                    case BattleEffectKind.Terrain:
                    case BattleEffectKind.TerrainReplace:
                    case BattleEffectKind.TerrainReplaceTo:
                    case BattleEffectKind.Height:
                    case BattleEffectKind.HeightDelta:
                    case BattleEffectKind.TerrainEffect:
                    case BattleEffectKind.AdvanceStatusTicks:
                        hasControlOrTerrain = true;
                        break;
                }
            }

            bool targetsAllyOrSelf =
                profile.TargetFilterKind is BattleTargetFilter.Ally or BattleTargetFilter.Self
                || profile.TargetSelectionModeKind == BattleTargetSelectionMode.Self;

            if (hasHealOrShield && (!hasDamage || targetsAllyOrSelf))
                return AccentHealSupport;

            if (hasMobility && !hasDamage)
                return AccentMobilityDefense;

            if ((hasControlOrTerrain || hasStatus) && !hasDamage)
            {
                if (targetsAllyOrSelf)
                {
                    if (
                        skillDefinition != null
                        && (
                            skillDefinition.HasTag(TagDefense)
                            || skillDefinition.HasTag(TagGuard)
                            || skillDefinition.HasTag(TagMobility)
                            || skillDefinition.HasTag(TagDodge)
                            || skillDefinition.HasTag(TagStealth)
                        )
                    )
                        return AccentMobilityDefense;
                    return AccentHealSupport;
                }
                return AccentControlStatus;
            }

            if (hasDamage)
                return category == BattleHudSkillCategory.Weapon
                    ? AccentWeaponBasic
                    : AccentAttackDamage;
        }

        if (skillDefinition != null)
        {
            if (
                skillDefinition.HasTag(TagHeal)
                || skillDefinition.HasTag(TagSupport)
                || skillDefinition.HasTag(TagBuff)
                || skillDefinition.HasTag(TagCleanse)
                || skillDefinition.HasTag(TagSurvival)
            )
                return AccentHealSupport;

            if (
                skillDefinition.HasTag(TagMobility)
                || skillDefinition.HasTag(TagDefense)
                || skillDefinition.HasTag(TagDodge)
                || skillDefinition.HasTag(TagStealth)
                || skillDefinition.HasTag(TagGuard)
            )
                return AccentMobilityDefense;

            if (
                skillDefinition.HasTag(TagControl)
                || skillDefinition.HasTag(TagDebuff)
                || skillDefinition.HasTag(TagSeal)
                || skillDefinition.HasTag(TagTerrain)
                || skillDefinition.HasTag(TagMark)
                || skillDefinition.HasTag(TagIllusion)
            )
                return AccentControlStatus;

            if (
                skillDefinition.HasTag(TagOutput)
                || skillDefinition.HasTag(TagDamage)
                || skillDefinition.HasTag(TagAoe)
            )
                return category == BattleHudSkillCategory.Weapon
                    ? AccentWeaponBasic
                    : AccentAttackDamage;
        }

        return category == BattleHudSkillCategory.Weapon
            ? AccentWeaponBasic
            : AccentAttackDamage;
    }

    private static List<CombatEffectDefinition> CollectAccentEffects(
        CombatSkillDefinition profile,
        int skillLevel
    )
    {
        var result = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effect in
            profile.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect != null && effect.IsUnlockedAtSkillLevel(skillLevel))
                result.Add(effect);
        }
        if (result.Count == 0 && profile.CastVariants != null)
        {
            foreach (CombatCastVariantDefinition variant in profile.CastVariants)
            {
                if (variant?.EffectDefinitions == null)
                    continue;
                foreach (CombatEffectDefinition effect in variant.EffectDefinitions)
                {
                    if (effect != null && effect.IsUnlockedAtSkillLevel(skillLevel))
                        result.Add(effect);
                }
                if (result.Count > 0)
                    break;
            }
        }
        return result;
    }

    private static bool IsSelfMobilityForcedMove(
        BattleForcedMoveMode mode,
        BattleTargetFilter targetFilter
    )
    {
        if (targetFilter == BattleTargetFilter.Self)
            return true;
        return mode is BattleForcedMoveMode.Jump
            or BattleForcedMoveMode.Blink
            or BattleForcedMoveMode.Evasive
            or BattleForcedMoveMode.Retreat
            or BattleForcedMoveMode.Reposition
            or BattleForcedMoveMode.GrappleAscent;
    }

    private static string BuildSkillShortName(string displayName) =>
        string.IsNullOrEmpty(displayName)
            ? "--"
            : displayName.Substring(0, Math.Min(displayName.Length, 2));

    private static string GetSkillDisplayName(SkillDefinition skillDefinition, StringName skillId) =>
        skillDefinition != null && !string.IsNullOrEmpty(skillDefinition.DisplayName)
            ? skillDefinition.DisplayName
            : skillId.ToString();
}
