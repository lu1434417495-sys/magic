using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal static class BattleHudGearSetProjector
{
    internal static BattleHudGearSetHudSnapshot Build(
        IBattleHudContext context,
        BattleState battleState,
        BattleUnitState activeUnit,
        BattleUnitState focusUnit,
        string resourceSummary,
        BattleHudBonusStepSnapshot bonusStepDock,
        BattlePreparedMovementView preparedMovementDock
    )
    {
        IReadOnlyList<BattleHudGearSetSummarySnapshot> focusGearSets =
            BattleHudBoardInfoProjector.BuildGearSetSummaries(context, focusUnit);
        BattleHudEquipmentMeleeStatusSnapshot meleeStatus =
            BattleHudBoardInfoProjector.BuildEquipmentMeleeStatus(
                context,
                battleState,
                activeUnit,
                resourceSummary
            );
        IReadOnlyList<BattleHudGearSetStatusChipSnapshot> statusChips =
            BuildActiveUnitStatusChips(context, battleState, activeUnit, resourceSummary, meleeStatus);

        IBattleSelectionReadView selectionReadView = context?.GetBattleSelectionReadView();
        bool hasSelectionProjection = selectionReadView != null;
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
            context?.GetEquipmentAbilityBindings();
        IReadOnlyDictionary<StringName, TraitDefinition> traits =
            context?.GetTraitDefinitions();
        IReadOnlyDictionary<StringName, SkillDefinition> skills =
            BattleHudFormatting.GetSkillDefinitions(context);

        BattleHudGearSetCastModifiersSnapshot castModifiers = hasSelectionProjection
            ? BuildCastModifiers(selectionReadView, bindings, traits, skills, meleeStatus)
            : BattleHudGearSetCastModifiersSnapshot.Empty;

        IReadOnlyList<BattlePredeterminedRollOption> predeterminedRolls =
            context?.GetPredeterminedRollOptions()
            ?? Array.Empty<BattlePredeterminedRollOption>();
        BattleHudGearSetTacticalActionsSnapshot tacticalActions = BuildTacticalActions(
            bonusStepDock ?? BattleHudBonusStepSnapshot.Empty,
            preparedMovementDock ?? BattlePreparedMovementView.Empty,
            predeterminedRolls
        );

        return new BattleHudGearSetHudSnapshot(
            focusGearSets,
            statusChips,
            meleeStatus,
            castModifiers,
            tacticalActions,
            hasSelectionProjection
        );
    }

    internal static BattleEquipmentRangedAugmentSelectionSnapshot EnrichRangedAugmentSelection(
        BattleEquipmentRangedAugmentSelectionSnapshot selection,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        if (selection == null || !selection.IsValid || selection.Option == null)
            return selection ?? BattleEquipmentRangedAugmentSelectionSnapshot.Empty;

        BattleEquipmentRangedAugmentOptionSnapshot option = selection.Option;
        EquipmentRangedModifierDefinition definition = FindRangedModifierDefinition(
            bindings,
            option.ModifierId
        );
        BattleEquipmentRangedAugmentOptionSnapshot enrichedOption = option.IsBurst
            ? EnrichRangedBurstOption(selection, option, definition)
            : EnrichRangedVolleyOption(selection, option, definition);
        return selection with { Option = enrichedOption };
    }

    internal static BattleEquipmentMeleeSelectionSnapshot EnrichMeleeSelection(
        BattleEquipmentMeleeSelectionSnapshot selection,
        BattleHudEquipmentMeleeStatusSnapshot status,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        if (selection == null)
            return BattleEquipmentMeleeSelectionSnapshot.Empty;
        status ??= BattleHudEquipmentMeleeStatusSnapshot.Hidden;
        if (!selection.IsVisible && !status.Visible)
            return selection;

        (EquipmentChargeProfileDefinition chargeDef, string chargeTraitLabel) =
            FindChargeProfileDefinition(bindings, traits, selection.PoolId);
        (EquipmentMeleeBurstDefinition burstDef, string burstTraitLabel) =
            FindMeleeBurstDefinition(bindings, traits, selection.BurstModifierId);

        string chargeDamageLabel = BattleHudFormatting.FormatDamageTag(chargeDef?.DischargeDamageTag ?? new StringName(""));
        string chargeName = !string.IsNullOrEmpty(chargeTraitLabel)
            ? chargeTraitLabel
            : !string.IsNullOrEmpty(chargeDamageLabel)
                ? $"{chargeDamageLabel}充能"
                : "充能";
        string dischargeVerb = !string.IsNullOrEmpty(chargeDamageLabel)
            ? $"{chargeDamageLabel}释放"
            : "充能释放";

        int avail = Math.Max(selection.AvailableCharges, status.AvailableCharges);
        int pending = Math.Max(selection.PendingCharges, status.PendingCharges);
        string chargeStatusText = !string.IsNullOrEmpty(selection.ChargeStatusText)
            ? selection.ChargeStatusText
            : $"{chargeName} {selection.AvailableCharges} 可用 · {selection.PendingCharges} 待成熟";
        string chargeTooltipText = !string.IsNullOrEmpty(selection.ChargeTooltipText)
            ? selection.ChargeTooltipText
            : $"当前可释放 {avail} 次；{pending} 层将在下一次自身行动开始时成熟。"
                + (status.PreparedMoveBonus > 0
                    ? $" 装备移动加成 +{status.PreparedMoveBonus} 将在下一次自身行动开始时生效。"
                    : "")
                + (status.ActiveMoveBonus > 0
                    ? $" 当前装备移动加成 +{status.ActiveMoveBonus} 已生效。"
                    : "");
        string dischargeButtonText = !string.IsNullOrEmpty(selection.DischargeButtonText)
            ? selection.DischargeButtonText
            : selection.DischargeSelected
                ? $"[已选] 本次攻击{dischargeVerb}"
                : $"本次攻击{dischargeVerb}";
        string dischargeTooltipText = !string.IsNullOrEmpty(selection.DischargeTooltipText)
            ? selection.DischargeTooltipText
            : selection.AvailableCharges > 0
                ? $"仅当首个实际主段造成 HP 伤害且目标在结算后仍存活时消耗 1 次{chargeName}。当前 {selection.AvailableCharges}，待成熟 {selection.PendingCharges}。"
                : $"当前没有已成熟{chargeName}；待成熟 {selection.PendingCharges}。";

        string burstDamageLabel = BattleHudFormatting.FormatDamageTag(burstDef?.DamageTag ?? new StringName(""));
        string burstLabel = !string.IsNullOrEmpty(selection.BurstLabel)
            ? selection.BurstLabel
            : !string.IsNullOrEmpty(burstTraitLabel)
                ? burstTraitLabel
                : !string.IsNullOrEmpty(burstDamageLabel)
                    ? $"{burstDamageLabel}追击"
                    : "追加段数";
        int maxBurstSegments = selection.MaxBurstSegments > 0
            ? selection.MaxBurstSegments
            : Math.Max(burstDef?.MaxUses ?? 0, Math.Max(selection.BurstRemaining, 0));
        string burstTooltipText = !string.IsNullOrEmpty(selection.BurstTooltipText)
            ? selection.BurstTooltipText
            : $"选择本次近战武器攻击追加的{burstLabel}段数；剩余 {selection.BurstRemaining} 段。";

        return selection with
        {
            ChargeStatusText = chargeStatusText,
            ChargeTooltipText = chargeTooltipText,
            DischargeButtonText = dischargeButtonText,
            DischargeTooltipText = dischargeTooltipText,
            BurstLabel = burstLabel,
            BurstTooltipText = burstTooltipText,
            MaxBurstSegments = maxBurstSegments,
        };
    }

    internal static BattleEquipmentSpellOptionSnapshot EnrichSpellOption(
        BattleEquipmentSpellOptionSnapshot option,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        if (option == null)
            return BattleEquipmentSpellOptionSnapshot.None;

        BattlePreparedSpellOptionSnapshot prepared = option.Prepared ?? BattlePreparedSpellOptionSnapshot.None;
        if (prepared.IsValid && string.IsNullOrEmpty(prepared.DisplayName))
        {
            (_, string preparedTraitName) = FindSpellModifierDefinition(bindings, traits, prepared.ModifierId);
            if (!string.IsNullOrEmpty(preparedTraitName))
                prepared = prepared with { DisplayName = preparedTraitName };
        }

        if (!option.IsValid)
            return option with { Prepared = prepared };

        (EquipmentSpellModifierDefinition def, string traitName) =
            FindSpellModifierDefinition(bindings, traits, option.ModifierId);
        string tagLabel = def != null && !BattleHudFormatting.IsEmpty(def.DamageTag)
            ? BattleHudFormatting.FormatDamageTag(def.DamageTag)
            : "";
        string displayName = !string.IsNullOrEmpty(option.DisplayName)
            ? option.DisplayName
            : !string.IsNullOrEmpty(traitName)
                ? traitName
                : !string.IsNullOrEmpty(tagLabel)
                    ? $"{tagLabel}强化"
                    : "法术强化";
        string damageTagLabel = !string.IsNullOrEmpty(option.DamageTagLabel)
            ? option.DamageTagLabel
            : !string.IsNullOrEmpty(tagLabel)
                ? $"{tagLabel}伤害"
                : "法术伤害";
        return option with
        {
            DisplayName = displayName,
            DamageTagLabel = damageTagLabel,
            Prepared = prepared,
        };
    }

    internal static BattleEquipmentInsightSelection EnrichInsightSelection(
        BattleEquipmentInsightSelection selection,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        if (selection == null)
            return BattleEquipmentInsightSelection.Empty;
        if (!string.IsNullOrEmpty(selection.LabelPrefix) && !string.IsNullOrEmpty(selection.AutoOptionLabel))
            return selection;
        string prefix = !string.IsNullOrEmpty(selection.LabelPrefix)
            ? selection.LabelPrefix
            : ResolveMindReadDisplayLabel(bindings, skills);
        return selection with
        {
            LabelPrefix = prefix,
            AutoOptionLabel = !string.IsNullOrEmpty(selection.AutoOptionLabel)
                ? selection.AutoOptionLabel
                : $"{prefix}：自动选择本次目标",
        };
    }

    internal static BattleHudGearSetTacticalActionsSnapshot BuildTacticalActions(
        BattleHudBonusStepSnapshot bonusStep,
        BattlePreparedMovementView preparedMovement,
        IReadOnlyList<BattlePredeterminedRollOption> predeterminedRolls
    )
    {
        IReadOnlyList<BattlePredeterminedRollOption> options =
            predeterminedRolls ?? Array.Empty<BattlePredeterminedRollOption>();
        string label = ResolvePredeterminedRollDisplayName(options);
        bool hasAvailable = options.Any(option => option?.IsAvailable == true);
        string buttonLabel = hasAvailable ? $"{label} · 0 AP" : $"{label} · 暂不可用";
        string subtitle = $"选择独立{label}槽、检定类别和目标 · 0 AP / 0 MP";
        string tooltip = BuildPredeterminedRollSummary(options, label);
        return new BattleHudGearSetTacticalActionsSnapshot(
            bonusStep ?? BattleHudBonusStepSnapshot.Empty,
            preparedMovement ?? BattlePreparedMovementView.Empty,
            options,
            buttonLabel,
            label,
            subtitle,
            tooltip
        );
    }

    internal static string ResolvePredeterminedRollDisplayName(
        IReadOnlyList<BattlePredeterminedRollOption> options
    )
    {
        if (options != null)
        {
            foreach (BattlePredeterminedRollOption option in options)
            {
                if (!string.IsNullOrWhiteSpace(option?.DisplayName))
                    return option.DisplayName.Trim();
            }
        }
        return "预置检定";
    }

    internal static string BuildPredeterminedRollSummary(
        IReadOnlyList<BattlePredeterminedRollOption> options,
        string displayLabel = ""
    )
    {
        string label = !string.IsNullOrWhiteSpace(displayLabel)
            ? displayLabel.Trim()
            : ResolvePredeterminedRollDisplayName(options);
        if (options == null || options.Count == 0)
            return $"当前没有可用{label}槽。";
        var lines = new List<string>
        {
            "免费准备 · 每次自身正常行动限一次 · 不推进 TU",
        };
        foreach (BattlePredeterminedRollOption option in options)
        {
            if (option == null)
                continue;
            string optionName = !string.IsNullOrWhiteSpace(option.DisplayName)
                ? option.DisplayName.Trim()
                : label;
            lines.Add(
                $"自然骰 {option.NaturalRoll} · {optionName} · "
                + (option.IsAvailable ? "可用" : option.UnavailableReason)
            );
        }
        return string.Join("\n", lines);
    }

    private static BattleHudGearSetCastModifiersSnapshot BuildCastModifiers(
        IBattleSelectionReadView selectionReadView,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traits,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        BattleHudEquipmentMeleeStatusSnapshot meleeStatus
    )
    {
        BattleEquipmentSpellOptionSnapshot spell = EnrichSpellOption(
            selectionReadView.GetSelectedEquipmentSpellOption(),
            bindings,
            traits
        );
        BattleEquipmentMeleeSelectionSnapshot melee = EnrichMeleeSelection(
            selectionReadView.GetSelectedEquipmentMeleeSelection(),
            meleeStatus,
            bindings,
            traits
        );
        BattleEquipmentRangedAugmentSelectionSnapshot ranged = EnrichRangedAugmentSelection(
            selectionReadView.GetSelectedEquipmentRangedAugmentSelection(),
            bindings
        );
        BattleHuntCaptureSelectionSnapshot huntCapture =
            selectionReadView.GetHuntCaptureSelection() ?? BattleHuntCaptureSelectionSnapshot.Empty;
        BattleEquipmentInsightSelection insight = EnrichInsightSelection(
            selectionReadView.GetEquipmentInsightSelection(),
            bindings,
            skills
        );
        return new BattleHudGearSetCastModifiersSnapshot(
            spell,
            melee,
            ranged,
            huntCapture,
            insight
        );
    }

    private static IReadOnlyList<BattleHudGearSetStatusChipSnapshot> BuildActiveUnitStatusChips(
        IBattleHudContext context,
        BattleState battleState,
        BattleUnitState activeUnit,
        string resourceSummary,
        BattleHudEquipmentMeleeStatusSnapshot meleeStatus
    )
    {
        var chips = new List<BattleHudGearSetStatusChipSnapshot>();
        if (activeUnit == null)
            return chips.AsReadOnly();

        string huntSummary = BattleEquipmentHuntPresentation.Summary(battleState, activeUnit);
        if (!string.IsNullOrEmpty(huntSummary))
            chips.Add(new("", "hunt", huntSummary, huntSummary, huntSummary));

        string defenseSummary = BattleEquipmentDefensePresentation.BuildShortSummary(battleState, activeUnit);
        string defenseDetail = BattleEquipmentDefensePresentation.BuildSummary(battleState, activeUnit);
        if (!string.IsNullOrEmpty(defenseSummary))
            chips.Add(new("", "defense", defenseSummary, defenseDetail, defenseDetail));

        if (!string.IsNullOrEmpty(resourceSummary))
            chips.Add(new("", "battle_resource", resourceSummary, resourceSummary, resourceSummary));

        if (meleeStatus.AvailableCharges > 0 || meleeStatus.PendingCharges > 0)
        {
            string chargeText = $"充能 {meleeStatus.AvailableCharges} 可用 · {meleeStatus.PendingCharges} 待成熟";
            chips.Add(new("", "charge", chargeText, chargeText, chargeText));
        }
        if (meleeStatus.PreparedMoveBonus > 0)
        {
            string moveText = $"装备移动 +{meleeStatus.PreparedMoveBonus} 待生效";
            chips.Add(new("", "movement", moveText, moveText, moveText));
        }
        if (meleeStatus.ActiveMoveBonus > 0)
        {
            string moveText = $"装备移动 +{meleeStatus.ActiveMoveBonus} 已生效";
            chips.Add(new("", "movement", moveText, moveText, moveText));
        }

        BattleEquipmentRuntimeStatusSnapshot runtimeStatus =
            context?.QueryEquipmentRuntimeStatus(activeUnit)
            ?? BattleEquipmentRuntimeStatusSnapshot.Empty;
        if (runtimeStatus.HasInsightCapability)
        {
            string text = runtimeStatus.ObservableInsightCount > 0
                ? $"可观察洞见 {runtimeStatus.ObservableInsightCount} · 最近 {runtimeStatus.NearestInsightExpiryRemainingTu} TU"
                : "可观察洞见 0";
            chips.Add(new("", "insight", text, text, text));
        }
        if (runtimeStatus.RitualRemainingTu > 0)
        {
            string text = $"深渊仪式余 {runtimeStatus.RitualRemainingTu} TU · 准备授权余 {runtimeStatus.PreparationAuthorizationsRemaining} 次";
            chips.Add(new("", "ritual", text, text, text));
        }
        if (runtimeStatus.PersistentHpMaxPenalty > 0)
        {
            string text = $"深渊余痕：生命上限 -{runtimeStatus.PersistentHpMaxPenalty}（至城镇长休）";
            chips.Add(new("", "penalty", text, text, text));
        }
        return chips.AsReadOnly();
    }

    private static BattleEquipmentRangedAugmentOptionSnapshot EnrichRangedBurstOption(
        BattleEquipmentRangedAugmentSelectionSnapshot selection,
        BattleEquipmentRangedAugmentOptionSnapshot option,
        EquipmentRangedModifierDefinition definition
    )
    {
        StringName damageTag = !BattleHudFormatting.IsEmpty(option.BurstDamageTag)
            ? option.BurstDamageTag
            : definition?.BurstDamageTag ?? new StringName("");
        string damageLabel = BattleHudFormatting.FormatDamageTag(damageTag);
        string bonusDice = FormatDice(option.BurstBonusDice);
        string damageSuffix = string.IsNullOrEmpty(damageLabel) ? "附加" : damageLabel;
        string displayName = !string.IsNullOrEmpty(option.DisplayName)
            ? option.DisplayName
            : !string.IsNullOrWhiteSpace(definition?.VolleyDisplayLabel)
                ? definition.VolleyDisplayLabel.Trim()
                : "远程爆发";
        string summary = !string.IsNullOrEmpty(option.SummaryText)
            ? option.SummaryText
            : $"额外{option.BurstWeaponDiceCopies}份主武器骰+{bonusDice}{damageSuffix} · 剩余 {option.RemainingUses}/战";
        string tooltip = !string.IsNullOrEmpty(option.TooltipText)
            ? option.TooltipText
            : summary + (string.IsNullOrEmpty(option.UnavailableReason) ? "" : $"\n{option.UnavailableReason}");
        string offLabel = !string.IsNullOrEmpty(option.OffButtonLabel)
            ? option.OffButtonLabel
            : selection.SelectedMode == BattleEquipmentRangedAugmentMode.None
                ? "[当前] 不发动"
                : "不发动";
        string burstLabel = !string.IsNullOrEmpty(option.BurstButtonLabel)
            ? option.BurstButtonLabel
            : (selection.SelectedMode == BattleEquipmentRangedAugmentMode.Burst ? "[当前] " : "") + displayName;
        return option with
        {
            DisplayName = displayName,
            BurstDamageTag = damageTag,
            SummaryText = summary,
            TooltipText = tooltip,
            OffButtonLabel = offLabel,
            BurstButtonLabel = burstLabel,
        };
    }

    private static BattleEquipmentRangedAugmentOptionSnapshot EnrichRangedVolleyOption(
        BattleEquipmentRangedAugmentSelectionSnapshot selection,
        BattleEquipmentRangedAugmentOptionSnapshot option,
        EquipmentRangedModifierDefinition definition
    )
    {
        string displayName = !string.IsNullOrEmpty(option.DisplayName)
            ? option.DisplayName
            : !string.IsNullOrWhiteSpace(definition?.VolleyDisplayLabel)
                ? definition.VolleyDisplayLabel.Trim()
                : "远程强化";
        string markLabel = !string.IsNullOrEmpty(option.MarkDisplayLabel)
            ? option.MarkDisplayLabel
            : !string.IsNullOrWhiteSpace(definition?.MarkDisplayLabel)
                ? definition.MarkDisplayLabel.Trim()
                : "首击附伤";
        StringName bonusTag = !BattleHudFormatting.IsEmpty(option.BonusDamageTag)
            ? option.BonusDamageTag
            : definition?.BonusDamageTag ?? new StringName("");
        string damageLabel = BattleHudFormatting.FormatDamageTag(bonusTag);
        string damageText = string.IsNullOrEmpty(damageLabel) ? "附加" : damageLabel;
        string firstHitDice = FormatDice(option.FirstHitBonusDice);
        string focusDice = FormatDice(option.CurrentFocusDice);
        string scatterDice = FormatDice(option.CurrentScatterDice);
        int bonusPercent = Math.Max(option.MainDirectDamageMultiplierPercent - 100, 0);
        int additionalTargetLimit = Math.Min(Math.Max(option.AdditionalTargetLimit, 0), 2);
        string tierLabel = option.Enhanced ? "强化" : "常规";
        string summary = !string.IsNullOrEmpty(option.SummaryText)
            ? option.SummaryText
            : $"+{bonusPercent}% · {markLabel} {firstHitDice} · 剩余 {option.RemainingUses}/战 · {tierLabel}";
        string tooltip = !string.IsNullOrEmpty(option.TooltipText)
            ? option.TooltipText
            : $"{displayName}：远程直伤 +{bonusPercent}%，{markLabel} {firstHitDice}，剩余 {option.RemainingUses}/战。\n"
                + $"集火：{focusDice} {damageText}；散射：锚点与至多 {additionalTargetLimit} 名次目标各 {scatterDice} {damageText}（半径 {option.ScatterRadius} 格）。"
                + (option.Enhanced ? "当前强化档位已生效。" : "当前使用常规档位。")
                + (string.IsNullOrEmpty(option.UnavailableReason) ? "" : $"\n{option.UnavailableReason}");
        string offLabel = !string.IsNullOrEmpty(option.OffButtonLabel)
            ? option.OffButtonLabel
            : selection.SelectedMode == BattleEquipmentRangedAugmentMode.None
                ? "[当前] 不发动"
                : "不发动";
        string focusLabel = !string.IsNullOrEmpty(option.FocusButtonLabel)
            ? option.FocusButtonLabel
            : (selection.SelectedMode == BattleEquipmentRangedAugmentMode.Focus ? "[当前] " : "") + $"集火 {focusDice}";
        string scatterLabel = !string.IsNullOrEmpty(option.ScatterButtonLabel)
            ? option.ScatterButtonLabel
            : (selection.SelectedMode == BattleEquipmentRangedAugmentMode.Scatter ? "[当前] " : "") + $"散射 {scatterDice}/目标";
        string confirmLabel = !string.IsNullOrEmpty(option.ConfirmButtonLabel)
            ? option.ConfirmButtonLabel
            : $"确认散射 ({selection.AdditionalTargetUnitIds.Count}/{additionalTargetLimit})";
        return option with
        {
            DisplayName = displayName,
            MarkDisplayLabel = markLabel,
            BonusDamageTag = bonusTag,
            SummaryText = summary,
            TooltipText = tooltip,
            OffButtonLabel = offLabel,
            FocusButtonLabel = focusLabel,
            ScatterButtonLabel = scatterLabel,
            ConfirmButtonLabel = confirmLabel,
        };
    }

    private static EquipmentRangedModifierDefinition FindRangedModifierDefinition(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        StringName modifierId
    )
    {
        if (bindings == null || BattleHudFormatting.IsEmpty(modifierId))
            return null;
        foreach (EquipmentAbilityBindingDefinition binding in bindings.Values)
        {
            if (binding == null)
                continue;
            foreach (EquipmentRangedModifierDefinition def in binding.GetProfiles<EquipmentRangedModifierDefinition>())
            {
                if (def != null && def.ModifierId == modifierId)
                    return def;
            }
        }
        return null;
    }

    private static (EquipmentChargeProfileDefinition, string) FindChargeProfileDefinition(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traits,
        StringName poolId
    )
    {
        if (bindings == null || BattleHudFormatting.IsEmpty(poolId))
            return (null, "");
        foreach (EquipmentAbilityBindingDefinition binding in bindings.Values)
        {
            if (binding == null)
                continue;
            foreach (EquipmentChargeProfileDefinition def in binding.GetProfiles<EquipmentChargeProfileDefinition>())
            {
                if (def != null && def.PoolId == poolId)
                    return (def, ResolveTraitDisplayName(binding.TraitId, traits));
            }
        }
        return (null, "");
    }

    private static (EquipmentMeleeBurstDefinition, string) FindMeleeBurstDefinition(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traits,
        StringName modifierId
    )
    {
        if (bindings == null || BattleHudFormatting.IsEmpty(modifierId))
            return (null, "");
        foreach (EquipmentAbilityBindingDefinition binding in bindings.Values)
        {
            if (binding == null)
                continue;
            foreach (EquipmentMeleeBurstDefinition def in binding.GetProfiles<EquipmentMeleeBurstDefinition>())
            {
                if (def != null && def.ModifierId == modifierId)
                    return (def, ResolveTraitDisplayName(binding.TraitId, traits));
            }
        }
        return (null, "");
    }

    private static (EquipmentSpellModifierDefinition, string) FindSpellModifierDefinition(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, TraitDefinition> traits,
        StringName modifierId
    )
    {
        if (bindings == null || BattleHudFormatting.IsEmpty(modifierId))
            return (null, "");
        foreach (EquipmentAbilityBindingDefinition binding in bindings.Values)
        {
            if (binding == null)
                continue;
            foreach (EquipmentSpellModifierDefinition def in binding.GetProfiles<EquipmentSpellModifierDefinition>())
            {
                if (def != null && def.ModifierId == modifierId)
                    return (def, ResolveTraitDisplayName(binding.TraitId, traits));
            }
        }
        return (null, "");
    }

    private static string ResolveMindReadDisplayLabel(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        IReadOnlyDictionary<StringName, SkillDefinition> skills
    )
    {
        if (bindings != null && skills != null)
        {
            foreach (EquipmentAbilityBindingDefinition binding in bindings.Values)
            {
                if (binding == null)
                    continue;
                foreach (EquipmentMindReadProfileDefinition profile in binding.GetProfiles<EquipmentMindReadProfileDefinition>())
                {
                    if (profile != null && !BattleHudFormatting.IsEmpty(profile.ActivationSkillId))
                    {
                        SkillDefinition skill = BattleHudFormatting.GetSkillDefinition(skills, profile.ActivationSkillId);
                        if (!string.IsNullOrWhiteSpace(skill?.DisplayName))
                            return skill.DisplayName.Trim();
                    }
                }
            }
        }
        return "目标洞察";
    }

    private static string ResolveTraitDisplayName(
        StringName traitId,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        if (traits != null
            && !BattleHudFormatting.IsEmpty(traitId)
            && traits.TryGetValue(traitId, out TraitDefinition trait)
            && !string.IsNullOrWhiteSpace(trait?.DisplayName))
        {
            return trait.DisplayName.Trim();
        }
        return "";
    }

    internal static string FormatDice(DiceExpressionDefinition dice)
    {
        if (dice == null || dice.Terms == null || dice.Terms.Count == 0)
            return "0";
        var parts = new List<string>();
        foreach (DiceExpressionTermDefinition term in dice.Terms)
        {
            if (term != null && term.DiceCount > 0 && term.DiceSides > 0)
                parts.Add($"{term.DiceCount}D{term.DiceSides}");
        }
        if (dice.FlatBonus > 0)
            parts.Add($"+{dice.FlatBonus}");
        return parts.Count == 0 ? "0" : string.Join("", parts);
    }
}
