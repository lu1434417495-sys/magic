using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleHudDamagePreviewSummary(
    bool HasDamage,
    int MinDamage,
    int MaxDamage,
    string SummaryText
)
{
    internal static BattleHudDamagePreviewSummary Empty => new(false, 0, 0, "");
}

internal sealed record BattleHudFatePreviewFacts(
    string SummaryText,
    string TooltipText,
    IReadOnlyList<BattleHudFateBadgeSnapshot> Badges
)
{
    internal static BattleHudFatePreviewFacts Empty { get; } =
        new("", "", Array.Empty<BattleHudFateBadgeSnapshot>());
}

internal static class BattleHudSkillPreviewProjector
{
    internal static IReadOnlyList<StringName> BuildEquipmentPreviewParticipantUnitIds(
        BattleState state,
        BattlePreview preview
    )
    {
        var result = new List<StringName>();
        if (preview?.allowed != true)
            return result.AsReadOnly();
        var seen = new HashSet<StringName>();
        foreach (
            BattleEquipmentAbilityActionPreviewResult action
            in preview?.EquipmentAbilityPreviewTyped.Actions
                ?? Array.Empty<BattleEquipmentAbilityActionPreviewResult>()
        )
        {
            if (action?.Supported != true || action.Applied != true)
                continue;
            if (action.ActionKind == new StringName("coordinated_weapon_attacks"))
            {
                foreach (
                    BattleCoordinatedWeaponAttackPreview attack
                    in action.CoordinatedWeaponAttacks
                        ?? Array.Empty<BattleCoordinatedWeaponAttackPreview>()
                )
                {
                    StringName actorUnitId = BattleHudFormatting.NormalizeStringName(attack?.ActorUnitId);
                    if (!BattleHudFormatting.IsEmpty(actorUnitId) && seen.Add(actorUnitId))
                        result.Add(actorUnitId);
                }
            }
            foreach (
                BattlePreparedMovementPreview preparation
                in action.PreparedMovements ?? Array.Empty<BattlePreparedMovementPreview>()
            )
            {
                BattleUnitState recipient = state?.GetUnit(
                    preparation?.TargetUnitId ?? new StringName("")
                );
                if (
                    recipient?.IsAlive() == true
                    && BattleObservationRules.IsKnownToPlayer(state, recipient)
                    && seen.Add(recipient.unit_id)
                )
                    result.Add(recipient.unit_id);
            }
        }
        return result.AsReadOnly();
    }

    internal static IReadOnlyList<int> BuildStageSuccessRates(AttackPreviewData preview)
    {
        var result = new List<int>();
        foreach (AttackPreviewStage stage in preview?.Stages ?? new List<AttackPreviewStage>())
            result.Add(stage.SuccessRatePercent);
        return result.AsReadOnly();
    }

    internal static AttackPreviewData BuildSelectedSkillHitPreview(
        BattlePreview selectedSkillPreview
    )
    {
        if (selectedSkillPreview == null)
            return null;
        if (selectedSkillPreview?.special_profile_preview_facts != null)
        {
            BattleSpecialProfilePreviewFacts facts =
                selectedSkillPreview.special_profile_preview_facts;
            MeteorSwarmPreviewFacts meteorFacts = facts as MeteorSwarmPreviewFacts;
            string summaryText = selectedSkillPreview.hit_preview?.SummaryText;
            if (string.IsNullOrEmpty(summaryText))
            {
                summaryText =
                    $"陨星雨影响 {meteorFacts?.impact_count ?? selectedSkillPreview.TargetCoordsTyped.Count} 格、预计波及 {meteorFacts?.expected_target_count ?? selectedSkillPreview.TargetUnitIdsTyped.Count} 个单位。";
            }
            var hitPreview = new AttackPreviewData
            {
                SummaryText = summaryText,
                Source = "special_profile_preview_facts",
            };
            hitPreview.SetAttackRollModifierBreakdown(
                facts.GetAttackRollModifierBreakdown()
            );
            return hitPreview;
        }
        if (
            selectedSkillPreview != null
            && selectedSkillPreview.hit_preview != null
            && !selectedSkillPreview.hit_preview.IsEmpty
        )
            return selectedSkillPreview.hit_preview;
        return null;
    }

    internal static BattleHudDamagePreviewSummary BuildSelectedSkillDamagePreview(
        BattlePreview selectedSkillPreview
    )
    {
        BattleSkillDamagePreview? damagePreview =
            selectedSkillPreview?.DamagePreviewTyped;
        if (
            !damagePreview.HasValue
            || (!damagePreview.Value.HasDamage && !damagePreview.Value.HasResourceTransfer)
        )
            return BattleHudDamagePreviewSummary.Empty;
        BattleSkillDamagePreview value = damagePreview.Value;
        return new BattleHudDamagePreviewSummary(
            true,
            value.MinDamage,
            value.MaxDamage,
            value.SummaryText
        );
    }

    internal static BattlePresentationPayload BuildSelectedSkillSaveBranchPreview(
        BattlePreview selectedSkillPreview
    ) => BattlePresentationPayload.FromSaveBranch(selectedSkillPreview?.SaveBranchPreviewTyped);

    internal static bool SaveBranchReplacesDamagePreview(BattlePreview preview)
    {
        StringName kind = preview?.SaveBranchPreviewTyped?.Kind ?? "";
        return kind == new StringName("execute")
            || kind == new StringName("graded_save_execute");
    }

    internal static BattleHudFatePreviewFacts BuildSelectedSkillFatePreview(
        BattlePreview selectedSkillPreview
    )
    {
        BattleFatePreviewData fatePreview = selectedSkillPreview?.FatePreviewTyped;
        if (fatePreview?.ForceHitNoCrit == true)
            return BuildForceHitNoCritFatePreview();
        if (fatePreview?.UsesFateAttack == true)
            return BuildStandardFatePreview(fatePreview);
        if (selectedSkillPreview?.hit_preview?.ForceHitNoCrit == true)
            return BuildForceHitNoCritFatePreview();
        return BattleHudFatePreviewFacts.Empty;
    }

    internal static string BuildSelectedSkillPreviewTooltip(
        AttackPreviewData hitPreview,
        BattleHudFatePreviewFacts fatePreview,
        BattleHudDamagePreviewSummary damagePreview,
        BattlePresentationPayload saveBranchPreview,
        BattleShieldPreviewData shieldPreview,
        BattleEquipmentDurabilityPreviewData equipmentDurabilityPreview,
        BattleForcedMovePreviewData forcedMovePreview,
        BattlePositionSwapPreviewData positionSwapPreview,
        BattleRangedWeaponReactionPreviewData rangedWeaponReactionPreview,
        IReadOnlyList<BattleStatusContributionPreviewData> statusContributionPreviews
    )
    {
        var sections = new List<string>();
        string saveBranchText = saveBranchPreview?.SummaryText ?? "";
        if (!string.IsNullOrEmpty(saveBranchText))
            sections.Add(saveBranchText);
        string hitText = hitPreview?.SummaryText ?? "";
        if (!string.IsNullOrEmpty(hitText))
            sections.Add(hitText);
        string damageText = damagePreview.SummaryText;
        if (!string.IsNullOrEmpty(damageText))
            sections.Add(damageText);
        string shieldText = shieldPreview?.SummaryText ?? "";
        if (!string.IsNullOrEmpty(shieldText))
            sections.Add(shieldText);
        string equipmentDurabilityText = equipmentDurabilityPreview?.SummaryText ?? "";
        if (!string.IsNullOrEmpty(equipmentDurabilityText))
            sections.Add(equipmentDurabilityText);
        string forcedMoveText = forcedMovePreview?.SummaryText ?? "";
        if (!string.IsNullOrEmpty(forcedMoveText))
            sections.Add(forcedMoveText);
        string positionSwapText = positionSwapPreview?.SummaryText ?? "";
        if (!string.IsNullOrEmpty(positionSwapText))
            sections.Add(positionSwapText);
        string rangedWeaponReactionText = rangedWeaponReactionPreview?.SummaryText ?? "";
        if (!string.IsNullOrEmpty(rangedWeaponReactionText))
            sections.Add(rangedWeaponReactionText);
        foreach (
            BattleStatusContributionPreviewData statusPreview
            in statusContributionPreviews ?? Array.Empty<BattleStatusContributionPreviewData>()
        )
        {
            if (!string.IsNullOrEmpty(statusPreview?.SummaryText))
                sections.Add(statusPreview.SummaryText);
        }
        string fateTooltip = fatePreview?.TooltipText ?? "";
        if (!string.IsNullOrEmpty(fateTooltip))
            sections.Add(fateTooltip);
        return string.Join("\n\n", sections);
    }

    internal static string BuildSelectedSkillHitBadgeText(AttackPreviewData hitPreview)
    {
        if (hitPreview == null)
            return "";
        int successRate = hitPreview.SuccessRatePercent;
        if (successRate <= 0 && hitPreview.Stages.Count > 0)
            successRate = hitPreview.Stages[0].SuccessRatePercent;
        if (successRate <= 0)
            return "";
        return $"命中 {Mathf.Clamp(successRate, 0, 100)}%"
            + (hitPreview.TerrainAttackDisadvantageTyped != null ? " · 沙尘干扰" : "");
    }

    internal static string BuildHitBreakdownText(AttackPreviewData hitPreview)
    {
        if (hitPreview == null || hitPreview.IsEmpty)
            return "";
        if (
            BattleHitResolver.TryGetHitBreakdown(hitPreview, out BattleHitBreakdownInfo breakdown)
            && !string.IsNullOrEmpty(breakdown.SummaryText)
        )
        {
            return breakdown.SummaryText;
        }
        if (hitPreview.ForceHitNoCrit)
            return "命中拆解：必定命中（禁暴击）";

        var parts = new List<string>();
        bool mentionsDisadvantage = false;
        foreach (
            BattleAttackRollModifierSpec spec
            in hitPreview.AttackRollModifierBreakdownTyped
                ?? Array.Empty<BattleAttackRollModifierSpec>()
        )
        {
            if (spec == null)
                continue;
            string label = !string.IsNullOrWhiteSpace(spec.label)
                ? spec.label
                : "";
            if (spec.AppliesToKind == BattleAttackRollModifierApplyTarget.AttackDisadvantage)
            {
                parts.Add(string.IsNullOrEmpty(label) ? "攻击劣势" : $"{label}（劣势）");
                mentionsDisadvantage = true;
            }
            else if (spec.AppliesToKind == BattleAttackRollModifierApplyTarget.AttackAdvantage)
            {
                parts.Add(string.IsNullOrEmpty(label) ? "攻击优势" : $"{label}（优势）");
            }
            else if (
                spec.AppliesToKind == BattleAttackRollModifierApplyTarget.AttackRoll
                && spec.modifier_delta != 0
            )
            {
                string signed = spec.modifier_delta > 0
                    ? $"+{spec.modifier_delta}"
                    : spec.modifier_delta.ToString();
                parts.Add(string.IsNullOrEmpty(label) ? $"修正 {signed}" : $"{label} {signed}");
            }
        }
        if (hitPreview.TerrainAttackDisadvantageTyped?.IsValid == true && !mentionsDisadvantage)
        {
            parts.Add("沙尘劣势");
            mentionsDisadvantage = true;
        }
        if (hitPreview.FatePreview?.IsDisadvantage == true && !mentionsDisadvantage)
            parts.Add("攻击劣势");
        if (hitPreview.Stages != null && hitPreview.Stages.Count > 0)
        {
            AttackPreviewStage stage = hitPreview.Stages[0];
            if (stage.DisplayRequiredRoll > 0)
            {
                if (stage.RequiredRoll <= 2)
                    parts.Add($"需骰 ≥{stage.DisplayRequiredRoll}（天然1失手）");
                else if (stage.RequiredRoll > 20)
                    parts.Add("需骰 20（仅天然20）");
                else
                    parts.Add($"需骰 ≥{stage.DisplayRequiredRoll}");
            }
        }
        return parts.Count > 0 ? $"命中拆解：{string.Join(" · ", parts)}" : "";
    }

    private static BattleHudFatePreviewFacts BuildStandardFatePreview(
        BattleFatePreviewData fatePreview
    )
    {
        if (fatePreview == null || !fatePreview.UsesFateAttack)
            return BattleHudFatePreviewFacts.Empty;

        bool isDisadvantage = fatePreview.IsDisadvantage;
        int critGateDie = Mathf.Max(fatePreview.CritGateDie, 1);
        int fumbleLowEnd = Mathf.Max(fatePreview.FumbleLowEnd, 1);
        int critThreshold = Mathf.Clamp(fatePreview.CritThreshold, 1, 20);
        bool critLocked = fatePreview.CritLocked;
        bool mercyActive = fatePreview.MercyActive;
        var badges = new List<BattleHudFateBadgeSnapshot>
        {
            new(
                isDisadvantage ? "劣势" : "未陷劣势",
                isDisadvantage ? new StringName("warning") : new StringName("calm"),
                $"当前命中与命运骰按{(isDisadvantage ? "劣势取低" : "正常单骰")}口径结算。"
            ),
        };
        var detailLines = new List<string>
        {
            "命运判定概览",
            $"状态：{(isDisadvantage ? "劣势中" : "未陷劣势")}",
        };
        if (critLocked)
        {
            badges.Add(
                new BattleHudFateBadgeSnapshot(
                    "禁暴击",
                    new StringName("warning"),
                    "当前暴击已被锁定，不会触发暴击门或高位大成功。"
                )
            );
            detailLines.Add("暴击：已封锁");
        }
        else
        {
            badges.Add(
                new BattleHudFateBadgeSnapshot(
                    $"暴击门 d{critGateDie}",
                    new StringName("gate"),
                    $"命运暴击门尺寸：d{critGateDie}。"
                )
            );
            detailLines.Add($"暴击门：d{critGateDie}");
        }
        if (fatePreview.DefenderCriticalDowngradeBasisPoints > 0)
        {
            string downgrade =
                $"目标有 {fatePreview.DefenderCriticalDowngradeBasisPoints / 100.0:0.##}% 概率将暴击降为普通命中";
            badges.Add(
                new BattleHudFateBadgeSnapshot("暴击抵御", new StringName("warning"), downgrade)
            );
            detailLines.Add(downgrade);
        }
        badges.Add(
            new BattleHudFateBadgeSnapshot(
                fumbleLowEnd <= 1 ? "大失败 1" : $"大失败 1-{fumbleLowEnd}",
                new StringName("danger"),
                $"当前大失败区间：1-{fumbleLowEnd}。"
            )
        );
        detailLines.Add($"大失败：1-{fumbleLowEnd}");
        if (!critLocked && critGateDie == 20)
        {
            string highThreatText = $"高位大成功 {critThreshold}-20";
            badges.Add(
                new BattleHudFateBadgeSnapshot(
                    highThreatText,
                    new StringName("high_threat"),
                    $"当前高位大成功区间：{critThreshold}-20。"
                )
            );
            detailLines.Add(highThreatText);
        }
        if (mercyActive)
        {
            badges.Add(
                new BattleHudFateBadgeSnapshot(
                    "命运的怜悯",
                    new StringName("mercy"),
                    "幸运值极低且处于劣势时，暴击门仅额外放大一档。"
                )
            );
            detailLines.Add("命运的怜悯：已生效");
        }

        return new BattleHudFatePreviewFacts(
            BuildFatePreviewSummaryText(badges),
            string.Join("\n", detailLines),
            badges
        );
    }

    private static BattleHudFatePreviewFacts BuildForceHitNoCritFatePreview()
    {
        var badges = new List<BattleHudFateBadgeSnapshot>
        {
            new("必定命中", new StringName("calm"), "这次攻击不会再进行命中骰判定，直接视为命中。"),
            new("禁暴击", new StringName("warning"), "这次攻击不会触发暴击。"),
            new("摆幅压低", new StringName("gate"), "这次攻击的命运摆幅已被压低，不再展示标准暴击/大失败区间。"),
        };
        return new BattleHudFatePreviewFacts(
            BuildFatePreviewSummaryText(badges),
            "命运判定概览\n状态：强制命中\n暴击：已封锁\n说明：这次攻击不再走标准命中/暴击/大失败骰。",
            badges
        );
    }

    internal static string BuildInvalidTargetReason(
        IBattleHudContext context,
        BattleState battleState,
        BattleUnitState activeUnit,
        StringName selectedSkillId,
        StringName selectedVariantId,
        Vector2I hoverCoord,
        BattleCellState hoverCell,
        BattleUnitState hoveredUnit
    )
    {
        if (battleState == null || activeUnit == null || BattleHudFormatting.IsEmpty(selectedSkillId))
            return "";

        SkillDefinition skillDef = BattleHudFormatting.GetSkillDefinition(
            BattleHudFormatting.GetSkillDefinitions(context),
            selectedSkillId
        );
        CombatSkillDefinition profile = skillDef?.CombatProfile;
        if (profile == null)
            return "目标不可选";

        CombatCastVariantDefinition variant = null;
        if (!BattleHudFormatting.IsEmpty(selectedVariantId) && profile.CastVariants != null)
        {
            foreach (CombatCastVariantDefinition candidate in profile.CastVariants)
            {
                if (candidate != null && candidate.VariantId == selectedVariantId)
                {
                    variant = candidate;
                    break;
                }
            }
        }

        BattleTargetMode targetMode = variant?.TargetModeKind ?? BattleTargetMode.Unknown;
        if (targetMode == BattleTargetMode.Unknown)
            targetMode = profile.TargetModeKind;
        BattleTargetFilter targetFilter = profile.TargetFilterKind;
        int effectiveRange = BattleRangeService.GetEffectiveSkillRange(
            activeUnit,
            skillDef,
            context?.GetSkillCatalog()
        );

        bool isSelfOnly =
            profile.TargetSelectionModeKind == BattleTargetSelectionMode.Self
            || targetFilter == BattleTargetFilter.Self
            || profile.TargetMode == new StringName("self");
        if (isSelfOnly)
        {
            if (!activeUnit.OccupiesCoord(hoverCoord))
                return "只能以自身为目标";
            return "目标不可选";
        }

        if (targetMode == BattleTargetMode.Unit)
        {
            if (hoveredUnit == null)
            {
                BattleUnitState deadOccupant = FindDeadUnitAtCoord(battleState, hoverCoord);
                if (deadOccupant != null)
                    return "目标已阵亡";
                return "需要选中单位";
            }
            if (!hoveredUnit.IsAlive())
                return "目标已阵亡";

            if (
                hoveredUnit.unit_id == activeUnit.unit_id
                && targetFilter == BattleTargetFilter.Enemy
            )
            {
                return "不能以自身为目标";
            }
            if (
                !BattleTargetTeamRules.IsUnitValidForFilter(
                    activeUnit,
                    hoveredUnit,
                    profile.TargetTeamFilter
                )
            )
            {
                return targetFilter switch
                {
                    BattleTargetFilter.Enemy => "目标不可选（需敌方目标）",
                    BattleTargetFilter.Ally => "目标不可选（需友方目标）",
                    BattleTargetFilter.Self => "只能以自身为目标",
                    _ => "目标阵营不符合要求",
                };
            }

            int distance = BattleGridDistanceService.GetDistanceBetweenUnits(
                activeUnit,
                hoveredUnit
            );
            if (effectiveRange > 0 && distance > effectiveRange)
                return $"超出射程（距离 {distance} / 射程 {effectiveRange} 格）";

            using var grid = new BattleGridService();
            if (
                BattleBarrierBoundaryRules.BlocksProjectedEffectBetween(
                    battleState,
                    grid,
                    activeUnit.GetAnchorCoord(),
                    hoveredUnit.GetAnchorCoord(),
                    Array.Empty<StringName>()
                )
            )
            {
                return "被屏障阻挡";
            }
            if (
                profile.RequiresLos
                && !BattleSkillLineOfSightRules.HasClearTargetLine(
                    battleState,
                    grid,
                    activeUnit,
                    hoveredUnit
                )
            )
            {
                return "视线受阻";
            }
            return "目标不可选";
        }

        if (targetMode == BattleTargetMode.Ground)
        {
            if (hoverCell == null)
                return "无效地格";

            int distance = BattleGridDistanceService.GetDistanceFromUnitToCoord(
                activeUnit,
                hoverCoord
            );
            if (effectiveRange > 0 && distance > effectiveRange)
                return $"超出射程（距离 {distance} / 射程 {effectiveRange} 格）";

            if (BattleRangeService.IsGroundRelocationSkill(skillDef))
            {
                if (hoveredUnit != null && hoveredUnit.unit_id != activeUnit.unit_id)
                    return "格位被占用";
                if (!hoverCell.passable)
                    return "目标格不可通行";
            }

            using var grid = new BattleGridService();
            if (
                BattleBarrierBoundaryRules.BlocksProjectedEffectBetween(
                    battleState,
                    grid,
                    activeUnit.GetAnchorCoord(),
                    hoverCoord,
                    Array.Empty<StringName>()
                )
            )
            {
                return "被屏障阻挡";
            }
            return "目标格不可选";
        }

        return "目标不可选";
    }

    private static BattleUnitState FindDeadUnitAtCoord(BattleState battleState, Vector2I coord)
    {
        if (battleState == null)
            return null;
        foreach (BattleUnitState unit in battleState.Units())
        {
            if (unit != null && !unit.IsAlive() && unit.OccupiesCoord(coord))
                return unit;
        }
        return null;
    }

    private static string BuildFatePreviewSummaryText(
        IEnumerable<BattleHudFateBadgeSnapshot> badges
    )
    {
        var parts = new List<string>();
        foreach (
            BattleHudFateBadgeSnapshot badge
            in badges ?? Array.Empty<BattleHudFateBadgeSnapshot>()
        )
            parts.Add(badge?.Text ?? "");
        return string.Join("  ·  ", parts);
    }
}
